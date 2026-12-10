# cuda/ILCudaTensor/ILCudaTensor.vbproj

- RootNamespace : Microsoft.VisualBasic.Computing.ILCuda
- AssemblyName  : Microsoft.VisualBasic.Computing.ILCuda.GPUTensor
- TargetFramework: net10.0
- Source files  : 14
- Existing Title: GPU Tensor Types and CUDA Kernels for the ILCuda Runtime
- Existing Desc : A GPU tensor extension for sciBASIC#: device-resident dense and CSR sparse tensor storage with host/device caches, hand-written single and double precision CUDA kernels for GEMM, softmax, convolution, pooling and sparse SpMM, plus a CUDA backend for the machine learning tensor compute interface.
- Existing Tags : scibasic;cuda;gpu-tensor;fp32;csr;deep-learning;gpgpu;matmul

## Namespaces
- GPUTensor  [files: 13]

## Public types
- Class PoolFactors (GPUTensor\CellPooling.vb)
- Class PooledStats (GPUTensor\CellPooling.vb)
- Module CellPooling (GPUTensor\CellPooling.vb)
- Class CopulaResult (GPUTensor\CellSynthesis.vb)
- Class BisectResult (GPUTensor\CellSynthesis.vb)
- Module CellSynthesis (GPUTensor\CellSynthesis.vb)
- Enum Precision (GPUTensor\CudaTensor.vb)
- Class CudaTensor (GPUTensor\CudaTensor.vb) - <see cref="tfCompute.ITensorCompute"/> 的 CUDA GPU 实现（全 double 精度）。
- Class CudaTensorF (GPUTensor\CudaTensorF.vb) - <see cref="tfCompute.ITensorComputeF"/> 的 CUDA GPU 实现（单精度 float32）。
- Module DoubleKernels (GPUTensor\DoubleKernels.vb) - 待反编译为 CUDA 的双精度逐元素函数（本身不会被托管调用）。
- Module DoubleKernelRegistry (GPUTensor\DoubleKernels.vb) - 把 <see cref="DoubleKernels"/> 里的方法逐个翻译成 CUDA 内核并注册到编译单元。 必须在 <c>CudaEngine.TryCreate</c> 之前调用。
- Module FloatKernels (GPUTensor\FloatKernels.vb) - 待反编译为 CUDA 的单精度（float32）逐元素函数（本身不会被托管调用）。
- Module FloatKernelRegistry (GPUTensor\FloatKernels.vb) - 把 <see cref="FloatKernels"/> 里的方法逐个翻译成 CUDA 内核并注册到编译单元。 必须在 <c>CudaEngine.TryCreate</c> 之前调用。 与 <see cref="DoubleKernelRegistry"/> 的三段式结构保持一致：
- Module NamespaceDoc (GPUTensor\NamespaceDoc.vb) - Device resident tensor types for the ILCuda framework: dense CudaTensor and sparse CSR storage, host/device buffer caches and the tensor kernel entry points.
- Module TensorKernelNames (GPUTensor\TensorKernels.vb)
- Class NamespaceDoc (NamespaceDoc.vb) - ILCudaTensor extends the ILCuda compute framework with device resident tensor types and ready to use CUDA tensor kernels for dense and sparse tensors.

## Notable public members
- Public Property Row As Double()
- Public Property Col As Double()
- Public Property Mat As Double()
- Public Shared Function Identity(t As Integer, g As Integer, p As Integer) As PoolFactors
- Friend Sub Validate(name As String, t As Integer, g As Integer, p As Integer)
- Public Property S0 As Double()
- Public Property S1 As Double()
- Public Property S2 As Double()
- Public Property SQ As Double()
- Public Property Measured As Integer()
- Public Property L2 As Double()
- Public Property Z As Double()
- Public Property NumZ As Double()
- Public Property SqwZ As Double()
- Public Function EffectiveRows() As Double()
- Public Const DefaultBlockSize As Integer = 256
- Public Const MinGpuElements As Long = 65536
- Public Function Pool(engine As ILCudaRuntime.CudaEngine,
- Public Function Profile(engine As ILCudaRuntime.CudaEngine,
- Public Function PoolCpu(effect As Double(), z As Double(),
- Public Function ProfileCpu(input As Double(), center As Double(), scale As Double()) As Double()
- Friend Function CanUseGpu(engine As ILCudaRuntime.CudaEngine, elements As Long, kernelName As String) As Boolean
- Public Property Quantiles As Double()
- Public Property Ordering As Integer()
- Public Property Counts As Integer()
- Public Property Shift As Double()
- Public Property Z As Double()
- Public Const DefaultBlockSize As Integer = 256
- Public Const MinGpuElements As Long = 1024
- Public Function CopulaQuantiles(engine As ILCudaRuntime.CudaEngine,
- Public Function QuantileMass(engine As ILCudaRuntime.CudaEngine,
- Public Function WilcoxonZ(engine As ILCudaRuntime.CudaEngine,
- Public Function ShiftBisect(engine As ILCudaRuntime.CudaEngine,
- Public Function Burst(engine As ILCudaRuntime.CudaEngine,
- Public Function CopulaQuantilesCpu(e0 As Double(), zl As Double(),
- Public Function QuantileMassCpu(ctrl As Single(), q As Double(), ordq As Integer(),
- Public Function WilcoxonZCpu(counts As Integer(), libs As Double(), ctrl As Single(),
- Public Function ShiftBisectCpu(ctrl As Single(), tieSum As Double(), q As Double(),
- Public Function BurstCpu(totals As Long(), libs As Double(),
- Public Function CanUseGpu(engine As ILCudaRuntime.CudaEngine, elements As Long, kernelName As String) As Boolean
- Public Sub New(keys As Double())
- Public Function Compare(a As Integer, b As Integer) As Integer Implements IComparer(Of Integer).Compare
- Public Const DefaultCacheBytes As Long = 1024L * 1024L * 1024L
- Public Const RowBlockSize As Integer = 256
- Public Const StageBlockSize As Integer = 256
- Public Shared Property MaxStageBlocks As Integer = 1024
- Public Shared Property MinGpuElements As Integer = 4096
- Public Shared Property MinGemmElements As Integer = 65536
- Public Shared Property MinSparseNnz As Integer = 65536
- Public Shared Property LastError As String
- Public Shared ReadOnly Property Current As CudaTensor
- Public Property UseFp32Gemm As Boolean = True
- Public Property UseResidentStore As Boolean = False
- Public Property UseFp64Residency As Boolean = False
- Public Sub New(elements As Integer)
- Public Sub Dispose() Implements IDisposable.Dispose
- Public Sub New(engine As ILCudaRuntime.CudaEngine, Optional cacheBytes As Long = 0)
- Public Const MaxCacheBytes As Long = 4L * 1024L * 1024L * 1024L
- Public Const MinCacheBytes As Long = 256L * 1024L * 1024L
- Public ReadOnly Property Resident As DeviceResidentStore
- ... and 372 more

## Imports
- ILCudaKernels = Microsoft.VisualBasic.Computing.ILCuda.Kernels
- ILCudaMath = Microsoft.VisualBasic.Computing.ILCuda.Math
- ILCudaRuntime = Microsoft.VisualBasic.Computing.ILCuda.Runtime
- Microsoft.VisualBasic.Computing.ILCuda.IL2Cuda
- Microsoft.VisualBasic.Computing.ILCuda.Runtime
- std = System.Math
- System.Reflection
- System.Runtime.CompilerServices
- System.Runtime.InteropServices
- tf = Microsoft.VisualBasic.MachineLearning.TensorFlow
- tfCompute = Microsoft.VisualBasic.MachineLearning.TensorFlow.Compute

## File tree
- GPUTensor\CellPooling.vb
- GPUTensor\CellSynthesis.vb
- GPUTensor\CudaTensor.vb
- GPUTensor\CudaTensorF.vb
- GPUTensor\DeviceCache.vb
- GPUTensor\DeviceResidentStore.vb
- GPUTensor\DeviceResidentStore64.vb
- GPUTensor\DeviceResidentStoreF.vb
- GPUTensor\DoubleKernels.vb
- GPUTensor\FloatKernels.vb
- GPUTensor\NamespaceDoc.vb
- GPUTensor\SparseCsrCache.vb
- GPUTensor\TensorKernels.vb
- NamespaceDoc.vb

