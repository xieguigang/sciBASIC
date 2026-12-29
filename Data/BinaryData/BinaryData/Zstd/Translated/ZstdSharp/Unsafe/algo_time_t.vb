Namespace ZstdSharp.Unsafe
    Public Structure algo_time_t
        Public tableTime As UInteger
        Public decode256Time As UInteger
        Public Sub New(tableTime As UInteger, decode256Time As UInteger)
            Me.tableTime = tableTime
            Me.decode256Time = decode256Time
        End Sub
    End Structure
End Namespace
