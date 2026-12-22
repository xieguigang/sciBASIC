// ---------------------------------------------------------------------------
// ai_accel.cu —— AlphaFold3 / Transformer 推理加速内核集
//
// 由 NVRTC 运行时编译（无 #include，全部使用设备内置函数与内联 PTX）。
// 命名统一以 ilcuda 开头，避免与框架其他内核在合并编译单元中重名。
//
// 提供：
//   1. bf16 / fp16 单精度互转（IEEE RN-even，bf16 与 CUDA __float2bfloat16 一致）
//   2. 批量 GEMM（float / double 分块）与 Tensor Core BF16/FP16 GEMM（mma.sync）
//   3. Flash / memory-efficient Attention 前向（在线 softmax，支持 bias 与 causal）
//   4. 融合 LayerNorm（可仿射、fastVariance）与融合 SwiGLU
//   5. 高维 transpose / pad / take(axis) / take_along_axis / gather_flat /
//      scatter_set2d / scatter_add_flat（float / double / 原始 16 位）
//   6. 批量小矩阵对称特征分解（Jacobi eigh，n<=8）与 3x3 SVD（单边 Jacobi）
// ---------------------------------------------------------------------------

#define AI_NEG_BIG (-3.402823466e+38f)

// ===========================================================================
// 0. 标量辅助：类型转换、打包
// ===========================================================================

__device__ __forceinline__ float ai_to_float(float v) { return v; }
__device__ __forceinline__ double ai_to_double(double v) { return v; }

__device__ __forceinline__ void ai_store(float* p, float v) { *p = v; }
__device__ __forceinline__ void ai_store(double* p, double v) { *p = v; }

__device__ __forceinline__ float ai_bf16_bits_to_float(unsigned short h) {
    unsigned int u = ((unsigned int)h) << 16;
    return __uint_as_float(u);
}

__device__ __forceinline__ unsigned short ai_float_to_bf16_bits(float f) {
    unsigned int u = __float_as_uint(f);
    unsigned int lsb = (u >> 16) & 1u;
    u += 0x7FFFu + lsb;
    return (unsigned short)(u >> 16);
}

__device__ __forceinline__ float ai_to_float(unsigned short h) {
    return ai_bf16_bits_to_float(h);
}

__device__ __forceinline__ unsigned short ai_f32_to_half_bits(float f) {
    unsigned int u = __float_as_uint(f);
    unsigned int sign = (u >> 16) & 0x8000u;
    unsigned int exp = (u >> 23) & 0xFFu;
    unsigned int mant = u & 0x7FFFFFu;
    unsigned int half;

    if (exp == 0xFFu) {
        if (mant == 0u) half = sign | 0x7C00u;
        else half = sign | 0x7E00u | (mant >> 13);
    } else {
        int unbiased = (int)exp - 127;
        if (unbiased > 15) {
            half = sign | 0x7C00u;
        } else if (unbiased >= -14) {
            unsigned int m = mant | 0x800000u;
            unsigned int halfMant = m >> 13;
            unsigned int roundBit = (m >> 12) & 1u;
            unsigned int sticky = m & 0xFFFu;
            if (roundBit && (sticky || (halfMant & 1u))) halfMant++;
            unsigned int halfExp = (unsigned int)(unbiased + 15);
            if (halfMant >= 0x800u) { halfMant = 0u; halfExp++; }
            if (halfExp >= 31u) half = sign | 0x7C00u;
            else half = sign | (halfExp << 10) | (halfMant & 0x3FFu);
        } else if (unbiased >= -24) {
            unsigned int m = mant | 0x800000u;
            int shift = -unbiased - 1;
            unsigned int halfMant = m >> shift;
            unsigned int roundBit = (m >> (shift - 1)) & 1u;
            unsigned int sticky = m & ((1u << (shift - 1)) - 1u);
            if (roundBit && (sticky || (halfMant & 1u))) halfMant++;
            if (halfMant >= 0x400u) half = sign | 0x0400u;
            else half = sign | (halfMant & 0x3FFu);
        } else {
            half = sign;
        }
    }

    return (unsigned short)half;
}

__device__ __forceinline__ float ai_f16_bits_to_float(unsigned short h) {
    unsigned int sign = ((unsigned int)(h & 0x8000u)) << 16;
    unsigned int exp = (h >> 10) & 0x1Fu;
    unsigned int mant = h & 0x3FFu;
    unsigned int bits;

    if (exp == 31u) {
        bits = sign | 0x7F800000u | (mant << 13);
    } else if (exp == 0u) {
        if (mant == 0u) {
            bits = sign;
        } else {
            int k = 0;
            unsigned int m = mant;
            while ((m & 0x400u) == 0u) { m <<= 1; k++; }
            unsigned int sExp = (unsigned int)(113 - k);
            unsigned int sMant = (m & 0x3FFu) << 13;
            bits = sign | (sExp << 23) | sMant;
        }
    } else {
        bits = sign | ((exp + 112u) << 23) | (mant << 13);
    }

    return __uint_as_float(bits);
}

__device__ __forceinline__ void ai_store(unsigned short* p, float v) {
    *p = ai_float_to_bf16_bits(v);
}

// ===========================================================================
// 1. bf16 / fp16 批量转换
// ===========================================================================

extern "C" __global__ void ilcudaCastF32ToBf16Kernel(const float* __restrict__ in,
                                                     unsigned short* __restrict__ out,
                                                     int n) {
    for (int i = blockIdx.x * blockDim.x + threadIdx.x; i < n; i += blockDim.x * gridDim.x) {
        out[i] = ai_float_to_bf16_bits(in[i]);
    }
}

extern "C" __global__ void ilcudaCastBf16ToF32Kernel(const unsigned short* __restrict__ in,
                                                     float* __restrict__ out,
                                                     int n) {
    for (int i = blockIdx.x * blockDim.x + threadIdx.x; i < n; i += blockDim.x * gridDim.x) {
        out[i] = ai_bf16_bits_to_float(in[i]);
    }
}

extern "C" __global__ void ilcudaCastF32ToF16Kernel(const float* __restrict__ in,
                                                    unsigned short* __restrict__ out,
                                                    int n) {
    for (int i = blockIdx.x * blockDim.x + threadIdx.x; i < n; i += blockDim.x * gridDim.x) {
        out[i] = ai_f32_to_half_bits(in[i]);
    }
}

extern "C" __global__ void ilcudaCastF16ToF32Kernel(const unsigned short* __restrict__ in,
                                                    float* __restrict__ out,
                                                    int n) {
    for (int i = blockIdx.x * blockDim.x + threadIdx.x; i < n; i += blockDim.x * gridDim.x) {
        out[i] = ai_f16_bits_to_float(in[i]);
    }
}

// ===========================================================================
// 2. 批量 GEMM
// ===========================================================================

#define AI_GEMM_TILE 16

template <typename T>
__device__ __forceinline__ void ai_batched_gemm_body(const T* __restrict__ A,
                                                     const T* __restrict__ B,
                                                     T* __restrict__ C,
                                                     int batch, int m, int n, int k,
                                                     int strideA, int strideB, int strideC) {
    __shared__ T aTile[AI_GEMM_TILE][AI_GEMM_TILE];
    __shared__ T bTile[AI_GEMM_TILE][AI_GEMM_TILE];

    const int tilesM = (m + AI_GEMM_TILE - 1) / AI_GEMM_TILE;
    const int batchIdx = blockIdx.y / tilesM;
    const int tileRow = blockIdx.y - batchIdx * tilesM;

    if (batchIdx >= batch) return;

    const int row = tileRow * AI_GEMM_TILE + threadIdx.y;
    const int col = blockIdx.x * AI_GEMM_TILE + threadIdx.x;

    const T* a = A + (size_t)batchIdx * (size_t)strideA;
    const T* b = B + (size_t)batchIdx * (size_t)strideB;
    T* c = C + (size_t)batchIdx * (size_t)strideC;

    T acc = (T)0;
    const int nTiles = (k + AI_GEMM_TILE - 1) / AI_GEMM_TILE;

    for (int t = 0; t < nTiles; ++t) {
        const int pa = t * AI_GEMM_TILE + threadIdx.x;
        const int pb = t * AI_GEMM_TILE + threadIdx.y;

        aTile[threadIdx.y][threadIdx.x] =
            (row < m && pa < k) ? a[(size_t)row * (size_t)k + (size_t)pa] : (T)0;
        bTile[threadIdx.y][threadIdx.x] =
            (pb < k && col < n) ? b[(size_t)pb * (size_t)n + (size_t)col] : (T)0;

        __syncthreads();

        #pragma unroll
        for (int q = 0; q < AI_GEMM_TILE; ++q) {
            acc += aTile[threadIdx.y][q] * bTile[q][threadIdx.x];
        }

        __syncthreads();
    }

    if (row < m && col < n) {
        c[(size_t)row * (size_t)n + (size_t)col] = acc;
    }
}

extern "C" __global__ void ilcudaBatchedGemmF32Kernel(const float* __restrict__ A,
                                                      const float* __restrict__ B,
                                                      float* __restrict__ C,
                                                      int batch, int m, int n, int k,
                                                      int strideA, int strideB, int strideC) {
    ai_batched_gemm_body<float>(A, B, C, batch, m, n, k, strideA, strideB, strideC);
}

extern "C" __global__ void ilcudaBatchedGemmF64Kernel(const double* __restrict__ A,
                                                      const double* __restrict__ B,
                                                      double* __restrict__ C,
                                                      int batch, int m, int n, int k,
                                                      int strideA, int strideB, int strideC) {
    ai_batched_gemm_body<double>(A, B, C, batch, m, n, k, strideA, strideB, strideC);
}

// ---------------------------------------------------------------------------
// Tensor Core GEMM（BF16 / FP16，mma.sync.aligned.m16n8k16.row.col）
// 一个 warp 计算一个 16 x 8 输出 tile，K 以 16 为步长推进。
// 对 M/N/K 非整数倍尺寸的边界补 0；输入按行主序 [m x k]、[k x n]，输出 F32。
// ---------------------------------------------------------------------------

#if defined(__CUDA_ARCH__) && __CUDA_ARCH__ >= 800

__device__ __forceinline__ void ai_mma_m16n8k16_bf16(float& c0, float& c1, float& c2, float& c3,
                                                     unsigned int a0, unsigned int a1,
                                                     unsigned int a2, unsigned int a3,
                                                     unsigned int b0, unsigned int b1) {
    asm volatile(
        "mma.sync.aligned.m16n8k16.row.col.f32.bf16.bf16.f32 "
        "{%0,%1,%2,%3}, {%4,%5,%6,%7}, {%8,%9}, {%0,%1,%2,%3};\n"
        : "+f"(c0), "+f"(c1), "+f"(c2), "+f"(c3)
        : "r"(a0), "r"(a1), "r"(a2), "r"(a3), "r"(b0), "r"(b1));
}

__device__ __forceinline__ void ai_mma_m16n8k16_f16(float& c0, float& c1, float& c2, float& c3,
                                                    unsigned int a0, unsigned int a1,
                                                    unsigned int a2, unsigned int a3,
                                                    unsigned int b0, unsigned int b1) {
    asm volatile(
        "mma.sync.aligned.m16n8k16.row.col.f32.f16.f16.f32 "
        "{%0,%1,%2,%3}, {%4,%5,%6,%7}, {%8,%9}, {%0,%1,%2,%3};\n"
        : "+f"(c0), "+f"(c1), "+f"(c2), "+f"(c3)
        : "r"(a0), "r"(a1), "r"(a2), "r"(a3), "r"(b0), "r"(b1));
}

#else

__device__ __forceinline__ void ai_mma_m16n8k16_bf16(float& c0, float& c1, float& c2, float& c3,
                                                     unsigned int a0, unsigned int a1,
                                                     unsigned int a2, unsigned int a3,
                                                     unsigned int b0, unsigned int b1) {
    c0 = c1 = c2 = c3 = 0.0f;
}

__device__ __forceinline__ void ai_mma_m16n8k16_f16(float& c0, float& c1, float& c2, float& c3,
                                                    unsigned int a0, unsigned int a1,
                                                    unsigned int a2, unsigned int a3,
                                                    unsigned int b0, unsigned int b1) {
    c0 = c1 = c2 = c3 = 0.0f;
}

#endif

__device__ __forceinline__ unsigned int ai_pack_u16(unsigned short lo, unsigned short hi) {
    return (unsigned int)lo | (((unsigned int)hi) << 16);
}

__device__ __forceinline__ unsigned short ai_load_u16(const unsigned short* p, int row, int col,
                                                      int rows, int cols) {
    if (row < 0 || row >= rows || col < 0 || col >= cols) return (unsigned short)0;
    return p[(size_t)row * (size_t)cols + (size_t)col];
}

template <int MODE>
__device__ __forceinline__ void ai_gemm_mma_body(const unsigned short* __restrict__ A,
                                                 const unsigned short* __restrict__ B,
                                                 float* __restrict__ C,
                                                 int batch, int m, int n, int k,
                                                 int strideA, int strideB, int strideC) {
    const int tilesM = (m + 15) / 16;
    const int batchIdx = blockIdx.y / tilesM;
    const int tileRow = blockIdx.y - batchIdx * tilesM;
    if (batchIdx >= batch) return;

    const int lane = threadIdx.x & 31;
    const int group = lane >> 2;        // 0..7
    const int tidg = lane & 3;          // 0..3
    const int rowBase = tileRow * 16;
    const int colBase = blockIdx.x * 8;

    const unsigned short* a = A + (size_t)batchIdx * (size_t)strideA;
    const unsigned short* b = B + (size_t)batchIdx * (size_t)strideB;
    float* c = C + (size_t)batchIdx * (size_t)strideC;

    float c0 = 0.0f, c1 = 0.0f, c2 = 0.0f, c3 = 0.0f;

    for (int kk = 0; kk < k; kk += 16) {
        const int r0 = rowBase + group;
        const int r1 = rowBase + group + 8;
        const int kc0 = kk + tidg * 2;
        const int kc1 = kk + tidg * 2 + 8;

        unsigned int a0 = ai_pack_u16(ai_load_u16(a, r0, kc0, m, k), ai_load_u16(a, r0, kc0 + 1, m, k));
        unsigned int a1 = ai_pack_u16(ai_load_u16(a, r1, kc0, m, k), ai_load_u16(a, r1, kc0 + 1, m, k));
        unsigned int a2 = ai_pack_u16(ai_load_u16(a, r0, kc1, m, k), ai_load_u16(a, r0, kc1 + 1, m, k));
        unsigned int a3 = ai_pack_u16(ai_load_u16(a, r1, kc1, m, k), ai_load_u16(a, r1, kc1 + 1, m, k));

        const int bn = colBase + group;
        const int bk0 = kk + tidg * 2;
        const int bk1 = kk + tidg * 2 + 8;

        unsigned int b0 = ai_pack_u16(ai_load_u16(b, bk0, bn, k, n), ai_load_u16(b, bk0 + 1, bn, k, n));
        unsigned int b1 = ai_pack_u16(ai_load_u16(b, bk1, bn, k, n), ai_load_u16(b, bk1 + 1, bn, k, n));

        if (MODE == 0) {
            ai_mma_m16n8k16_bf16(c0, c1, c2, c3, a0, a1, a2, a3, b0, b1);
        } else {
            ai_mma_m16n8k16_f16(c0, c1, c2, c3, a0, a1, a2, a3, b0, b1);
        }
    }

    const int r0 = rowBase + group;
    const int r1 = rowBase + group + 8;
    const int col0 = colBase + tidg * 2;
    const int col1 = col0 + 1;

    if (r0 < m && col0 < n) c[(size_t)r0 * (size_t)n + (size_t)col0] = c0;
    if (r0 < m && col1 < n) c[(size_t)r0 * (size_t)n + (size_t)col1] = c1;
    if (r1 < m && col0 < n) c[(size_t)r1 * (size_t)n + (size_t)col0] = c2;
    if (r1 < m && col1 < n) c[(size_t)r1 * (size_t)n + (size_t)col1] = c3;
}

extern "C" __global__ void ilcudaBatchedGemmBf16Kernel(const unsigned short* __restrict__ A,
                                                       const unsigned short* __restrict__ B,
                                                       float* __restrict__ C,
                                                       int batch, int m, int n, int k,
                                                       int strideA, int strideB, int strideC) {
    ai_gemm_mma_body<0>(A, B, C, batch, m, n, k, strideA, strideB, strideC);
}

extern "C" __global__ void ilcudaBatchedGemmFp16Kernel(const unsigned short* __restrict__ A,
                                                       const unsigned short* __restrict__ B,
                                                       float* __restrict__ C,
                                                       int batch, int m, int n, int k,
                                                       int strideA, int strideB, int strideC) {
    ai_gemm_mma_body<1>(A, B, C, batch, m, n, k, strideA, strideB, strideC);
}

// ===========================================================================
// 3. Flash / memory-efficient Attention 前向
//    Q: [BH, Nq, D]，K: [BH, Nk, D]，V: [BH, Nk, Dv]，bias: [BH, Nq, Nk]（可选加法）
//    O: [BH, Nq, Dv]（F32 输出），LSE: [BH, Nq]（可选，自然对数）
//    一个 block 负责一行 query，blockDim.x = 128，每线程最多负责 4 个特征维。
// ===========================================================================

#define AI_ATTN_BLOCK 128
#define AI_ATTN_MAX_D_PER_THREAD 4

template <typename T>
__device__ __forceinline__ void ai_flash_attention_body(const T* __restrict__ Q,
                                                        const T* __restrict__ K,
                                                        const T* __restrict__ V,
                                                        const float* __restrict__ bias,
                                                        float* __restrict__ O,
                                                        float* __restrict__ LSE,
                                                        int Nq, int Nk, int D, int Dv,
                                                        float scale, int hasBias, int causal) {
    __shared__ float red[AI_ATTN_BLOCK];
    __shared__ float shS;

    const int bh = blockIdx.y;
    const int q = blockIdx.x;
    if (q >= Nq) return;

    const int tid = threadIdx.x;

    const T* qrow = Q + ((size_t)bh * (size_t)Nq + (size_t)q) * (size_t)D;
    float qreg[AI_ATTN_MAX_D_PER_THREAD];

    #pragma unroll
    for (int j = 0; j < AI_ATTN_MAX_D_PER_THREAD; ++j) {
        const int d = tid + j * AI_ATTN_BLOCK;
        qreg[j] = (d < D) ? ai_to_float(qrow[d]) : 0.0f;
    }

    float acc[AI_ATTN_MAX_D_PER_THREAD];
    #pragma unroll
    for (int j = 0; j < AI_ATTN_MAX_D_PER_THREAD; ++j) acc[j] = 0.0f;

    float m_i = AI_NEG_BIG;
    float l_i = 0.0f;

    const T* kbase = K + (size_t)bh * (size_t)Nk * (size_t)D;
    const T* vbase = V + (size_t)bh * (size_t)Nk * (size_t)Dv;

    for (int kk = 0; kk < Nk; ++kk) {
        if (causal && kk > q) break;

        const T* krow = kbase + (size_t)kk * (size_t)D;
        float part = 0.0f;

        #pragma unroll
        for (int j = 0; j < AI_ATTN_MAX_D_PER_THREAD; ++j) {
            const int d = tid + j * AI_ATTN_BLOCK;
            if (d < D) part += qreg[j] * ai_to_float(krow[d]);
        }

        red[tid] = part;
        __syncthreads();

        for (int s = AI_ATTN_BLOCK / 2; s > 0; s >>= 1) {
            if (tid < s) red[tid] += red[tid + s];
            __syncthreads();
        }

        if (tid == 0) {
            float sVal = red[0] * scale;
            if (hasBias) sVal += bias[((size_t)bh * (size_t)Nq + (size_t)q) * (size_t)Nk + (size_t)kk];
            shS = sVal;
        }

        __syncthreads();

        const float sVal = shS;
        const float m_new = fmaxf(m_i, sVal);
        float alpha;
        float p;

        if (m_new <= AI_NEG_BIG * 0.5f) {
            alpha = 0.0f;
            p = 0.0f;
        } else {
            alpha = (m_i <= AI_NEG_BIG * 0.5f) ? 0.0f : expf(m_i - m_new);
            p = expf(sVal - m_new);
        }

        l_i = l_i * alpha + p;

        const T* vrow = vbase + (size_t)kk * (size_t)Dv;

        #pragma unroll
        for (int j = 0; j < AI_ATTN_MAX_D_PER_THREAD; ++j) {
            const int d = tid + j * AI_ATTN_BLOCK;
            if (d < Dv) acc[j] = acc[j] * alpha + p * ai_to_float(vrow[d]);
        }

        m_i = m_new;
        __syncthreads();
    }

    const float inv_l = (l_i > 0.0f) ? (1.0f / l_i) : 0.0f;
    float* orow = O + ((size_t)bh * (size_t)Nq + (size_t)q) * (size_t)Dv;

    #pragma unroll
    for (int j = 0; j < AI_ATTN_MAX_D_PER_THREAD; ++j) {
        const int d = tid + j * AI_ATTN_BLOCK;
        if (d < Dv) orow[d] = acc[j] * inv_l;
    }

    if (tid == 0 && LSE != NULL) {
        LSE[(size_t)bh * (size_t)Nq + (size_t)q] = (l_i > 0.0f) ? (m_i + logf(l_i)) : AI_NEG_BIG;
    }
}

extern "C" __global__ void ilcudaFlashAttentionF32Kernel(const float* Q, const float* K,
                                                         const float* V, const float* bias,
                                                         float* O, float* LSE,
                                                         int Nq, int Nk, int D, int Dv,
                                                         float scale, int hasBias, int causal) {
    ai_flash_attention_body<float>(Q, K, V, bias, O, LSE, Nq, Nk, D, Dv, scale, hasBias, causal);
}

extern "C" __global__ void ilcudaFlashAttentionBf16Kernel(const unsigned short* Q,
                                                          const unsigned short* K,
                                                          const unsigned short* V,
                                                          const float* bias,
                                                          float* O, float* LSE,
                                                          int Nq, int Nk, int D, int Dv,
                                                          float scale, int hasBias, int causal) {
    ai_flash_attention_body<unsigned short>(Q, K, V, bias, O, LSE, Nq, Nk, D, Dv, scale, hasBias, causal);
}

// ===========================================================================
// 4. 融合 LayerNorm 与 SwiGLU
// ===========================================================================

#define AI_NORM_BLOCK 256

template <typename T>
__device__ __forceinline__ void ai_layernorm_body(const T* __restrict__ x,
                                                  const T* __restrict__ scale,
                                                  const T* __restrict__ offset,
                                                  T* __restrict__ y,
                                                  int cols, float eps, int fastVariance) {
    __shared__ float red[AI_NORM_BLOCK];

    const int row = blockIdx.x;
    const int tid = threadIdx.x;
    const T* xrow = x + (size_t)row * (size_t)cols;
    T* yrow = y + (size_t)row * (size_t)cols;

    float sum = 0.0f;
    float sumsq = 0.0f;

    for (int j = tid; j < cols; j += AI_NORM_BLOCK) {
        const float v = ai_to_float(xrow[j]);
        sum += v;
        sumsq += v * v;
    }

    red[tid] = sum;
    __syncthreads();

    for (int s = AI_NORM_BLOCK / 2; s > 0; s >>= 1) {
        if (tid < s) red[tid] += red[tid + s];
        __syncthreads();
    }

    const float mean = red[0] / (float)cols;
    __syncthreads();

    float variance;

    if (fastVariance) {
        red[tid] = sumsq;
        __syncthreads();

        for (int s = AI_NORM_BLOCK / 2; s > 0; s >>= 1) {
            if (tid < s) red[tid] += red[tid + s];
            __syncthreads();
        }

        variance = red[0] / (float)cols - mean * mean;
        if (variance < 0.0f) variance = 0.0f;
    } else {
        float acc = 0.0f;

        for (int j = tid; j < cols; j += AI_NORM_BLOCK) {
            const float d = ai_to_float(xrow[j]) - mean;
            acc += d * d;
        }

        red[tid] = acc;
        __syncthreads();

        for (int s = AI_NORM_BLOCK / 2; s > 0; s >>= 1) {
            if (tid < s) red[tid] += red[tid + s];
            __syncthreads();
        }

        variance = red[0] / (float)cols;
    }

    const float inv = 1.0f / sqrtf(variance + eps);

    for (int j = tid; j < cols; j += AI_NORM_BLOCK) {
        float v = (ai_to_float(xrow[j]) - mean) * inv;
        if (scale != NULL) v *= ai_to_float(scale[j]);
        if (offset != NULL) v += ai_to_float(offset[j]);
        ai_store(yrow + j, v);
    }
}

extern "C" __global__ void ilcudaLayerNormF32Kernel(const float* __restrict__ x,
                                                    const float* __restrict__ scale,
                                                    const float* __restrict__ offset,
                                                    float* __restrict__ y,
                                                    int cols, float eps, int fastVariance) {
    ai_layernorm_body<float>(x, scale, offset, y, cols, eps, fastVariance);
}

extern "C" __global__ void ilcudaLayerNormBf16Kernel(const unsigned short* __restrict__ x,
                                                     const unsigned short* __restrict__ scale,
                                                     const unsigned short* __restrict__ offset,
                                                     unsigned short* __restrict__ y,
                                                     int cols, float eps, int fastVariance) {
    ai_layernorm_body<unsigned short>(x, scale, offset, y, cols, eps, fastVariance);
}

template <typename T>
__device__ __forceinline__ void ai_swiglu_body(const T* __restrict__ x,
                                               T* __restrict__ y,
                                               int rows, int half) {
    const size_t total = (size_t)rows * (size_t)half;
    const size_t stride = (size_t)blockDim.x * (size_t)gridDim.x;

    for (size_t i = (size_t)blockIdx.x * (size_t)blockDim.x + (size_t)threadIdx.x;
         i < total; i += stride) {
        const size_t r = i / (size_t)half;
        const int j = (int)(i - r * (size_t)half);
        const T* row = x + r * (size_t)2 * (size_t)half;

        const float a = ai_to_float(row[j]);
        const float b = ai_to_float(row[half + j]);
        const float sw = a / (1.0f + expf(-a));
        ai_store(y + i, sw * b);
    }
}

extern "C" __global__ void ilcudaSwiGluF32Kernel(const float* __restrict__ x,
                                                 float* __restrict__ y,
                                                 int rows, int half) {
    ai_swiglu_body<float>(x, y, rows, half);
}

extern "C" __global__ void ilcudaSwiGluBf16Kernel(const unsigned short* __restrict__ x,
                                                  unsigned short* __restrict__ y,
                                                  int rows, int half) {
    ai_swiglu_body<unsigned short>(x, y, rows, half);
}

// ===========================================================================
// 5. 高维索引内核
// ===========================================================================

// ---- 5.1 任意置换 transpose（meta: rank, outShape[r], srcStrideForOutAxis[r]）----

template <typename T>
__device__ __forceinline__ void ai_transpose_nd_body(const T* __restrict__ in,
                                                     T* __restrict__ out,
                                                     const int* __restrict__ meta,
                                                     int total) {
    const int rank = meta[0];
    const int* outShape = meta + 1;
    const int* srcStride = meta + 1 + rank;

    for (int i = blockIdx.x * blockDim.x + threadIdx.x; i < total; i += blockDim.x * gridDim.x) {
        int rest = i;
        size_t srcOff = 0;

        for (int d = rank - 1; d >= 0; --d) {
            const int dimSize = outShape[d];
            const int coord = rest % dimSize;
            rest /= dimSize;
            srcOff += (size_t)coord * (size_t)srcStride[d];
        }

        out[i] = in[srcOff];
    }
}

extern "C" __global__ void ilcudaTransposeNdF32Kernel(const float* in, float* out,
                                                      const int* meta, int total) {
    ai_transpose_nd_body<float>(in, out, meta, total);
}

extern "C" __global__ void ilcudaTransposeNdF64Kernel(const double* in, double* out,
                                                      const int* meta, int total) {
    ai_transpose_nd_body<double>(in, out, meta, total);
}

extern "C" __global__ void ilcudaTransposeNdU16Kernel(const unsigned short* in, unsigned short* out,
                                                      const int* meta, int total) {
    ai_transpose_nd_body<unsigned short>(in, out, meta, total);
}

// ---- 5.2 高维常量填充（meta: rank, outShape[r], srcShape[r], before[r], srcStride[r]）----

template <typename T>
__device__ __forceinline__ void ai_pad_nd_body(const T* __restrict__ in,
                                               T* __restrict__ out,
                                               const int* __restrict__ meta,
                                               int total, T value) {
    const int rank = meta[0];
    const int* outShape = meta + 1;
    const int* srcShape = outShape + rank;
    const int* before = srcShape + rank;
    const int* srcStride = before + rank;

    for (int i = blockIdx.x * blockDim.x + threadIdx.x; i < total; i += blockDim.x * gridDim.x) {
        int rest = i;
        bool inside = true;
        size_t srcOff = 0;

        for (int d = rank - 1; d >= 0; --d) {
            const int dimSize = outShape[d];
            const int coord = rest % dimSize;
            rest /= dimSize;
            const int c = coord - before[d];

            if (c < 0 || c >= srcShape[d]) {
                inside = false;
            } else {
                srcOff += (size_t)c * (size_t)srcStride[d];
            }
        }

        out[i] = inside ? in[srcOff] : value;
    }
}

extern "C" __global__ void ilcudaPadNdF32Kernel(const float* in, float* out,
                                                const int* meta, int total, float value) {
    ai_pad_nd_body<float>(in, out, meta, total, value);
}

extern "C" __global__ void ilcudaPadNdF64Kernel(const double* in, double* out,
                                                const int* meta, int total, double value) {
    ai_pad_nd_body<double>(in, out, meta, total, value);
}

extern "C" __global__ void ilcudaPadNdU16Kernel(const unsigned short* in, unsigned short* out,
                                                const int* meta, int total, unsigned short value) {
    ai_pad_nd_body<unsigned short>(in, out, meta, total, value);
}

// ---- 5.3 沿轴 take（任意形状 indices 插入 axis 位置）----
// 输出布局展开为 [outerCount][idxCount][innerCount]；idx 为 int32 设备数组

template <typename T>
__device__ __forceinline__ void ai_take_axis_body(const T* __restrict__ src,
                                                  const int* __restrict__ idx,
                                                  T* __restrict__ out,
                                                  int outerCount, int axisLen,
                                                  int idxCount, int innerCount) {
    const int total = outerCount * idxCount * innerCount;

    for (int i = blockIdx.x * blockDim.x + threadIdx.x; i < total; i += blockDim.x * gridDim.x) {
        const int inner = i % innerCount;
        const int t = i / innerCount;
        const int idxPos = t % idxCount;
        const int outer = t / idxCount;

        int iv = idx[idxPos];
        if (iv < 0) iv += axisLen;

        if (iv < 0 || iv >= axisLen) {
            out[i] = (T)0;
        } else {
            out[i] = src[((size_t)outer * (size_t)axisLen + (size_t)iv) * (size_t)innerCount + (size_t)inner];
        }
    }
}

extern "C" __global__ void ilcudaTakeAxisF32Kernel(const float* src, const int* idx, float* out,
                                                   int outerCount, int axisLen, int idxCount, int innerCount) {
    ai_take_axis_body<float>(src, idx, out, outerCount, axisLen, idxCount, innerCount);
}

extern "C" __global__ void ilcudaTakeAxisF64Kernel(const double* src, const int* idx, double* out,
                                                   int outerCount, int axisLen, int idxCount, int innerCount) {
    ai_take_axis_body<double>(src, idx, out, outerCount, axisLen, idxCount, innerCount);
}

extern "C" __global__ void ilcudaTakeAxisU16Kernel(const unsigned short* src, const int* idx,
                                                   unsigned short* out,
                                                   int outerCount, int axisLen, int idxCount, int innerCount) {
    ai_take_axis_body<unsigned short>(src, idx, out, outerCount, axisLen, idxCount, innerCount);
}

// ---- 5.4 take_along_axis（indices 与输入同形；meta: rank, shape[r], srcStride[r]）----

template <typename T>
__device__ __forceinline__ void ai_take_along_axis_body(const T* __restrict__ src,
                                                        const int* __restrict__ idx,
                                                        T* __restrict__ out,
                                                        const int* __restrict__ meta,
                                                        int axis, int total) {
    const int rank = meta[0];
    const int* shape = meta + 1;
    const int* strides = meta + 1 + rank;

    for (int i = blockIdx.x * blockDim.x + threadIdx.x; i < total; i += blockDim.x * gridDim.x) {
        int rest = i;
        int iv = idx[i];
        if (iv < 0) iv += shape[axis];

        if (iv < 0 || iv >= shape[axis]) {
            out[i] = (T)0;
        } else {
            size_t srcOff = 0;

            for (int d = rank - 1; d >= 0; --d) {
                const int dimSize = shape[d];
                const int coord = rest % dimSize;
                rest /= dimSize;
                const int c = (d == axis) ? iv : coord;
                srcOff += (size_t)c * (size_t)strides[d];
            }

            out[i] = src[srcOff];
        }
    }
}

extern "C" __global__ void ilcudaTakeAlongAxisF32Kernel(const float* src, const int* idx, float* out,
                                                        const int* meta, int axis, int total) {
    ai_take_along_axis_body<float>(src, idx, out, meta, axis, total);
}

extern "C" __global__ void ilcudaTakeAlongAxisF64Kernel(const double* src, const int* idx, double* out,
                                                        const int* meta, int axis, int total) {
    ai_take_along_axis_body<double>(src, idx, out, meta, axis, total);
}

extern "C" __global__ void ilcudaTakeAlongAxisU16Kernel(const unsigned short* src, const int* idx,
                                                        unsigned short* out,
                                                        const int* meta, int axis, int total) {
    ai_take_along_axis_body<unsigned short>(src, idx, out, meta, axis, total);
}

// ---- 5.5 扁平 gather（out[i] = src[idx[i]]）----

template <typename T>
__device__ __forceinline__ void ai_gather_flat_body(const T* __restrict__ src,
                                                    const int* __restrict__ idx,
                                                    T* __restrict__ out,
                                                    int n, int srcLen) {
    for (int i = blockIdx.x * blockDim.x + threadIdx.x; i < n; i += blockDim.x * gridDim.x) {
        int iv = idx[i];
        if (iv < 0) iv += srcLen;

        if (iv < 0 || iv >= srcLen) {
            out[i] = (T)0;
        } else {
            out[i] = src[iv];
        }
    }
}

extern "C" __global__ void ilcudaGatherFlatF32Kernel(const float* src, const int* idx, float* out,
                                                     int n, int srcLen) {
    ai_gather_flat_body<float>(src, idx, out, n, srcLen);
}

extern "C" __global__ void ilcudaGatherFlatF64Kernel(const double* src, const int* idx, double* out,
                                                     int n, int srcLen) {
    ai_gather_flat_body<double>(src, idx, out, n, srcLen);
}

extern "C" __global__ void ilcudaGatherFlatU16Kernel(const unsigned short* src, const int* idx,
                                                     unsigned short* out, int n, int srcLen) {
    ai_gather_flat_body<unsigned short>(src, idx, out, n, srcLen);
}

// ---- 5.6 二维散射设置与扁平累加 ----

template <typename T>
__device__ __forceinline__ void ai_scatter_set2d_body(T* __restrict__ dst,
                                                      const int* __restrict__ rows,
                                                      const int* __restrict__ cols,
                                                      int n, int nRows, int nCols, T value) {
    for (int i = blockIdx.x * blockDim.x + threadIdx.x; i < n; i += blockDim.x * gridDim.x) {
        const int r = rows[i];
        const int c = cols[i];
        if (r >= 0 && r < nRows && c >= 0 && c < nCols) {
            dst[(size_t)r * (size_t)nCols + (size_t)c] = value;
        }
    }
}

extern "C" __global__ void ilcudaScatterSet2DF32Kernel(float* dst, const int* rows, const int* cols,
                                                       int n, int nRows, int nCols, float value) {
    ai_scatter_set2d_body<float>(dst, rows, cols, n, nRows, nCols, value);
}

extern "C" __global__ void ilcudaScatterSet2DF64Kernel(double* dst, const int* rows, const int* cols,
                                                       int n, int nRows, int nCols, double value) {
    ai_scatter_set2d_body<double>(dst, rows, cols, n, nRows, nCols, value);
}

extern "C" __global__ void ilcudaScatterAddFlatF32Kernel(float* dst, const int* idx,
                                                         const float* updates, int n, int dstLen) {
    for (int i = blockIdx.x * blockDim.x + threadIdx.x; i < n; i += blockDim.x * gridDim.x) {
        int iv = idx[i];
        if (iv < 0) iv += dstLen;
        if (iv >= 0 && iv < dstLen) {
            atomicAdd(&dst[iv], updates[i]);
        }
    }
}

extern "C" __global__ void ilcudaScatterAddFlatF64Kernel(double* dst, const int* idx,
                                                         const double* updates, int n, int dstLen) {
    for (int i = blockIdx.x * blockDim.x + threadIdx.x; i < n; i += blockDim.x * gridDim.x) {
        int iv = idx[i];
        if (iv < 0) iv += dstLen;
        if (iv >= 0 && iv < dstLen) {
            atomicAdd(&dst[iv], updates[i]);
        }
    }
}

// ===========================================================================
// 6. 批量小矩阵线性代数
// ===========================================================================

// ---- 6.1 对称特征分解（Jacobi，n <= 8；一个线程处理一个矩阵）----
// 输出：w[batch, n] 升序特征值；v[batch, n, n]，列 col 为 w[col] 对应的特征向量

template <typename T>
__device__ __forceinline__ void ai_eigh_sym_body(const T* __restrict__ in,
                                                 T* __restrict__ w,
                                                 T* __restrict__ v,
                                                 int n, int batch) {
    const int idx = blockIdx.x * blockDim.x + threadIdx.x;
    if (idx >= batch) return;

    double A[8][8];
    double V[8][8];
    const T* src = in + (size_t)idx * (size_t)n * (size_t)n;

    for (int i = 0; i < n; ++i) {
        for (int j = 0; j < n; ++j) {
            A[i][j] = (double)src[(size_t)i * (size_t)n + (size_t)j];
            V[i][j] = (i == j) ? 1.0 : 0.0;
        }
    }

    for (int i = 0; i < n; ++i) {
        for (int j = i + 1; j < n; ++j) {
            const double avg = 0.5 * (A[i][j] + A[j][i]);
            A[i][j] = avg;
            A[j][i] = avg;
        }
    }

    for (int sweep = 0; sweep < 64; ++sweep) {
        double off = 0.0;
        for (int p = 0; p < n - 1; ++p) {
            for (int q = p + 1; q < n; ++q) off += A[p][q] * A[p][q];
        }
        if (off <= 1.0e-30) break;

        for (int p = 0; p < n - 1; ++p) {
            for (int q = p + 1; q < n; ++q) {
                const double apq = A[p][q];
                if (fabs(apq) <= 1.0e-18) continue;

                const double app = A[p][p];
                const double aqq = A[q][q];
                const double tau = (aqq - app) / (2.0 * apq);
                const double t = ((tau >= 0.0) ? 1.0 : -1.0) / (fabs(tau) + sqrt(1.0 + tau * tau));
                const double c = 1.0 / sqrt(1.0 + t * t);
                const double s = t * c;

                A[p][p] = app - t * apq;
                A[q][q] = aqq + t * apq;
                A[p][q] = 0.0;
                A[q][p] = 0.0;

                for (int i = 0; i < n; ++i) {
                    if (i == p || i == q) continue;
                    const double aip = A[i][p];
                    const double aiq = A[i][q];
                    A[i][p] = c * aip - s * aiq;
                    A[p][i] = A[i][p];
                    A[i][q] = s * aip + c * aiq;
                    A[q][i] = A[i][q];
                }

                for (int i = 0; i < n; ++i) {
                    const double vip = V[i][p];
                    const double viq = V[i][q];
                    V[i][p] = c * vip - s * viq;
                    V[i][q] = s * vip + c * viq;
                }
            }
        }
    }

    int order[8];
    double ev[8];
    for (int i = 0; i < n; ++i) { order[i] = i; ev[i] = A[i][i]; }

    for (int i = 0; i < n - 1; ++i) {
        int minPos = i;
        for (int j = i + 1; j < n; ++j) {
            if (ev[order[j]] < ev[order[minPos]]) minPos = j;
        }
        const int tmp = order[i];
        order[i] = order[minPos];
        order[minPos] = tmp;
    }

    T* wout = w + (size_t)idx * (size_t)n;
    T* vout = v + (size_t)idx * (size_t)n * (size_t)n;

    for (int col = 0; col < n; ++col) {
        wout[col] = (T)ev[order[col]];
    }

    for (int row = 0; row < n; ++row) {
        for (int col = 0; col < n; ++col) {
            vout[(size_t)row * (size_t)n + (size_t)col] = (T)V[row][order[col]];
        }
    }
}

extern "C" __global__ void ilcudaEighSymF32Kernel(const float* in, float* w, float* v,
                                                  int n, int batch) {
    ai_eigh_sym_body<float>(in, w, v, n, batch);
}

extern "C" __global__ void ilcudaEighSymF64Kernel(const double* in, double* w, double* v,
                                                  int n, int batch) {
    ai_eigh_sym_body<double>(in, w, v, n, batch);
}

// ---- 6.2 3x3 SVD（单边 Jacobi；输出 U 列主序? 采用行主序 U[3,3], S[3], Vt[3,3]）----
// 奇异值按降序排列；U 列归一化为左奇异向量，Vt 行 = 右奇异向量转置

template <typename T>
__device__ __forceinline__ void ai_svd3_body(const T* __restrict__ in,
                                             T* __restrict__ uout,
                                             T* __restrict__ sout,
                                             T* __restrict__ vt,
                                             int batch) {
    const int idx = blockIdx.x * blockDim.x + threadIdx.x;
    if (idx >= batch) return;

    double A[3][3];
    double V[3][3];
    const T* src = in + (size_t)idx * 9;

    for (int i = 0; i < 3; ++i) {
        for (int j = 0; j < 3; ++j) {
            A[i][j] = (double)src[i * 3 + j];
            V[i][j] = (i == j) ? 1.0 : 0.0;
        }
    }

    for (int sweep = 0; sweep < 64; ++sweep) {
        bool changed = false;

        for (int p = 0; p < 2; ++p) {
            for (int q = p + 1; q < 3; ++q) {
                double alpha = 0.0, beta = 0.0, gamma = 0.0;

                for (int i = 0; i < 3; ++i) {
                    alpha += A[i][p] * A[i][p];
                    beta += A[i][q] * A[i][q];
                    gamma += A[i][p] * A[i][q];
                }

                const double scale = sqrt(alpha * beta);
                if (scale <= 1.0e-30) continue;
                if (fabs(gamma) <= 1.0e-30 * scale) continue;

                changed = true;
                const double zeta = (beta - alpha) / (2.0 * gamma);
                const double t = ((zeta >= 0.0) ? 1.0 : -1.0) / (fabs(zeta) + sqrt(1.0 + zeta * zeta));
                const double c = 1.0 / sqrt(1.0 + t * t);
                const double s = t * c;

                for (int i = 0; i < 3; ++i) {
                    const double ap = A[i][p];
                    const double aq = A[i][q];
                    A[i][p] = c * ap - s * aq;
                    A[i][q] = s * ap + c * aq;

                    const double vp = V[i][p];
                    const double vq = V[i][q];
                    V[i][p] = c * vp - s * vq;
                    V[i][q] = s * vp + c * vq;
                }
            }
        }

        if (!changed) break;
    }

    double sigma[3];
    int perm[3];

    for (int p = 0; p < 3; ++p) {
        double n2 = 0.0;
        for (int i = 0; i < 3; ++i) n2 += A[i][p] * A[i][p];
        sigma[p] = sqrt(n2);
        perm[p] = p;
    }

    for (int i = 0; i < 2; ++i) {
        int maxPos = i;
        for (int j = i + 1; j < 3; ++j) {
            if (sigma[perm[j]] > sigma[perm[maxPos]]) maxPos = j;
        }
        const int tmp = perm[i];
        perm[i] = perm[maxPos];
        perm[maxPos] = tmp;
    }

    T* u = uout + (size_t)idx * 9;
    T* s = sout + (size_t)idx * 3;
    T* vtOut = vt + (size_t)idx * 9;

    for (int k = 0; k < 3; ++k) {
        const int p = perm[k];
        const double sig = sigma[p];
        s[k] = (T)sig;

        for (int i = 0; i < 3; ++i) {
            const double uv = (sig > 1.0e-30) ? (A[i][p] / sig) : 0.0;
            u[i * 3 + k] = (T)uv;
        }

        for (int j = 0; j < 3; ++j) {
            vtOut[k * 3 + j] = (T)V[j][p];
        }
    }
}

extern "C" __global__ void ilcudaSvd3x3F32Kernel(const float* in, float* u, float* s, float* vt,
                                                 int batch) {
    ai_svd3_body<float>(in, u, s, vt, batch);
}

extern "C" __global__ void ilcudaSvd3x3F64Kernel(const double* in, double* u, double* s, double* vt,
                                                 int batch) {
    ai_svd3_body<double>(in, u, s, vt, batch);
}
