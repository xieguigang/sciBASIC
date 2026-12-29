Namespace ZstdSharp.Unsafe
    Public Structure rawSeq
        ' Offset of sequence 
        Public offset As UInteger
        ' Length of literals prior to match 
        Public litLength As UInteger
        ' Raw length of match 
        Public matchLength As UInteger
    End Structure
End Namespace
