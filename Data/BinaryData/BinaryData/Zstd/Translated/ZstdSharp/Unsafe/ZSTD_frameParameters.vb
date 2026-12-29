Namespace ZstdSharp.Unsafe
    Public Structure ZSTD_frameParameters
        '*< 1: content size will be in frame header (when known) 
        Public contentSizeFlag As Integer
        '*< 1: generate a 32-bits checksum using XXH64 algorithm at end of frame, for error detection 
        Public checksumFlag As Integer
        '*< 1: no dictID will be saved into frame header (dictID is only useful for dictionary compression) 
        Public noDictIDFlag As Integer
    End Structure
End Namespace
