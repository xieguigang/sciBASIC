Namespace ZstdSharp.Unsafe
    ' Streaming state is used to inform allocation of the literal buffer 
    Public Enum streaming_operation
        not_streaming = 0
        is_streaming = 1
    End Enum
End Namespace
