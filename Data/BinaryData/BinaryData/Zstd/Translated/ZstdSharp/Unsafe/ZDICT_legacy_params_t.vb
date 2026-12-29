Namespace ZstdSharp.Unsafe
    Public Structure ZDICT_legacy_params_t
        ' 0 means default; larger => select more => larger dictionary 
        Public selectivityLevel As UInteger
        Public zParams As ZDICT_params_t
    End Structure
End Namespace
