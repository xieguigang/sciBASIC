Namespace ZstdSharp.Unsafe
    Public Structure ZSTD_seqSymbol
        Public nextState As UShort
        Public nbAdditionalBits As Byte
        Public nbBits As Byte
        Public baseValue As UInteger
        Public Sub New(nextState As UShort, nbAdditionalBits As Byte, nbBits As Byte, baseValue As UInteger)
            Me.nextState = nextState
            Me.nbAdditionalBits = nbAdditionalBits
            Me.nbBits = nbBits
            Me.baseValue = baseValue
        End Sub
    End Structure
End Namespace
