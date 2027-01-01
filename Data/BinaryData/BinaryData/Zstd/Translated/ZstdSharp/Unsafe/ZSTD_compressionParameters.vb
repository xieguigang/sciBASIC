Namespace ZstdSharp.Unsafe
    Public Structure ZSTD_compressionParameters
        '*< largest match distance : larger == more compression, more memory needed during decompression 
        Public windowLog As UInteger
        '*< fully searched segment : larger == more compression, slower, more memory (useless for fast) 
        Public chainLog As UInteger
        '*< dispatch table : larger == faster, more memory 
        Public hashLog As UInteger
        '*< nb of searches : larger == more compression, slower 
        Public searchLog As UInteger
        '*< match length searched : larger == faster decompression, sometimes less compression 
        Public minMatch As UInteger
        '*< acceptable match size for optimal parser (only) : larger == more compression, slower 
        Public targetLength As UInteger
        '*< see ZSTD_strategy definition above 
        Public strategy As ZSTD_strategy
        Public Sub New(windowLog As UInteger, chainLog As UInteger, hashLog As UInteger, searchLog As UInteger, minMatch As UInteger, targetLength As UInteger, strategy As ZSTD_strategy)
            Me.windowLog = windowLog
            Me.chainLog = chainLog
            Me.hashLog = hashLog
            Me.searchLog = searchLog
            Me.minMatch = minMatch
            Me.targetLength = targetLength
            Me.strategy = strategy
        End Sub
    End Structure
End Namespace
