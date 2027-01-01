Namespace ZstdSharp.Unsafe
    Public Structure ZSTD_frameHeader
        '*< if == ZSTD_CONTENTSIZE_UNKNOWN, it means this field is not available. 0 means "empty" 
        Public frameContentSize As ULong
        '*< can be very large, up to <= frameContentSize 
        Public windowSize As ULong
        Public blockSizeMax As UInteger
        '*< if == ZSTD_skippableFrame, frameContentSize is the size of skippable content 
        Public frameType As ZSTD_frameType_e
        Public headerSize As UInteger
        '*< for ZSTD_skippableFrame, contains the skippable magic variant [0-15] 
        Public dictID As UInteger
        Public checksumFlag As UInteger
        Public _reserved1 As UInteger
        Public _reserved2 As UInteger
    End Structure
End Namespace
