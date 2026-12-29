Namespace ZstdSharp.Unsafe
    Public Structure ldmParams_t
        ' ZSTD_ps_enable to enable LDM. ZSTD_ps_auto by default 
        Public enableLdm As ZSTD_paramSwitch_e
        ' Log size of hashTable 
        Public hashLog As UInteger
        ' Log bucket size for collision resolution, at most 8 
        Public bucketSizeLog As UInteger
        ' Minimum match length 
        Public minMatchLength As UInteger
        ' Log number of entries to skip 
        Public hashRateLog As UInteger
        ' Window log for the LDM 
        Public windowLog As UInteger
    End Structure
End Namespace
