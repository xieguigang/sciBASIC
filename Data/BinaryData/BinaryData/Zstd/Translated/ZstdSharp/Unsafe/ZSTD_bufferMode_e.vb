Namespace ZstdSharp.Unsafe
    ' Controls whether the input/output buffer is buffered or stable. 
    Public Enum ZSTD_bufferMode_e
        ' Buffer the input/output 
        ZSTD_bm_buffered = 0
        ' ZSTD_inBuffer/ZSTD_outBuffer is stable 
        ZSTD_bm_stable = 1
    End Enum
End Namespace
