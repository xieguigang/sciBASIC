Namespace ZstdSharp.Unsafe
    '********************************
    '     *  Compression internals structs *
    '     ********************************
    Public Structure ZSTD_match_t
        ' Offset sumtype code for the match, using ZSTD_storeSeq() format 
        Public off As UInteger
        ' Raw length of match 
        Public len As UInteger
    End Structure
End Namespace
