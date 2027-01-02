Namespace ZstdSharp.Unsafe
    '-*************************************
    '     * Acceleration
    '     **************************************
    Public Structure FASTCOVER_accel_t
        ' Percentage of training samples used for ZDICT_finalizeDictionary 
        Public finalizeDictionary As UInteger
        ' Number of dmer skipped between each dmer counted in computeFrequency 
        Public skip As UInteger
        Public Sub New(finalize As UInteger, skip As UInteger)
            Me.finalizeDictionary = finalize
            Me.skip = skip
        End Sub
    End Structure
End Namespace
