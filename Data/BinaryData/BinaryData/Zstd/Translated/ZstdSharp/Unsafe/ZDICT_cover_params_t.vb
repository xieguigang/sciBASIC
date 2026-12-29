Namespace ZstdSharp.Unsafe
    '! ZDICT_cover_params_t:
    '     *  k and d are the only required parameters.
    '     *  For others, value 0 means default.
    '     
    Public Structure ZDICT_cover_params_t
        ' Segment size : constraint: 0 < k : Reasonable range [16, 2048+] 
        Public k As UInteger
        ' dmer size : constraint: 0 < d <= k : Reasonable range [6, 16] 
        Public d As UInteger
        ' Number of steps : Only used for optimization : 0 means default (40) : Higher means more parameters checked 
        Public steps As UInteger
        ' Number of threads : constraint: 0 < nbThreads : 1 means single-threaded : Only used for optimization : Ignored if ZSTD_MULTITHREAD is not defined 
        Public nbThreads As UInteger
        ' Percentage of samples used for training: Only used for optimization : the first nbSamples * splitPoint samples will be used to training, the last nbSamples * (1 - splitPoint) samples will be used for testing, 0 means default (1.0), 1.0 when all samples are used for both training and testing 
        Public splitPoint As Double
        ' Train dictionaries to shrink in size starting from the minimum size and selects the smallest dictionary that is shrinkDictMaxRegression% worse than the largest dictionary. 0 means no shrinking and 1 means shrinking  
        Public shrinkDict As UInteger
        ' Sets shrinkDictMaxRegression so that a smaller dictionary can be at worse shrinkDictMaxRegression% worse than the max dict size dictionary. 
        Public shrinkDictMaxRegression As UInteger
        Public zParams As ZDICT_params_t
    End Structure
End Namespace
