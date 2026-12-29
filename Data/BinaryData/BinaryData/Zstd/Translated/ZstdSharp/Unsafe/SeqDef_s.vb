Namespace ZstdSharp.Unsafe
    '**********************************************
    '     *  Sequences *
    '     **********************************************
    Public Structure SeqDef_s
        ' offBase == Offset + ZSTD_REP_NUM, or repcode 1,2,3 
        Public offBase As UInteger
        Public litLength As UShort
        ' mlBase == matchLength - MINMATCH 
        Public mlBase As UShort
    End Structure
End Namespace
