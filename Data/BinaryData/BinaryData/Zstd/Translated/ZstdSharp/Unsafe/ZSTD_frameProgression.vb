Namespace ZstdSharp.Unsafe
    Public Structure ZSTD_frameProgression
        ' nb input bytes read and buffered 
        Public ingested As ULong
        ' nb input bytes actually compressed 
        Public consumed As ULong
        ' nb of compressed bytes generated and buffered 
        Public produced As ULong
        ' nb of compressed bytes flushed : not provided; can be tracked from caller side 
        Public flushed As ULong
        ' MT only : latest started job nb 
        Public currentJobID As UInteger
        ' MT only : nb of workers actively compressing at probe time 
        Public nbActiveWorkers As UInteger
    End Structure
End Namespace
