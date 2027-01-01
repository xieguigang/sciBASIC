Namespace ZstdSharp.Unsafe
    ' misc 
    Public Enum ZSTD_nextInputType_e
        ZSTDnit_frameHeader
        ZSTDnit_blockHeader
        ZSTDnit_block
        ZSTDnit_lastBlock
        ZSTDnit_checksum
        ZSTDnit_skippableFrame
    End Enum
End Namespace
