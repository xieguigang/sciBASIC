Namespace ZstdSharp.Unsafe
    '-*************************************
    '     * Acceleration
    '     **************************************
    Public Structure FASTCOVER_accel_t
        ' Percentage of training samples used for ZDICT_finalizeDictionary 
        Public finalize As UInteger
        ' Number of dmer skipped between each dmer counted in computeFrequency 
        Public skip As UInteger
        Public Sub New(finalize As UInteger, skip As UInteger)
            Me.finalize = finalize
            Me.skip = skip
        End Sub
    End Structure
End Namespace
