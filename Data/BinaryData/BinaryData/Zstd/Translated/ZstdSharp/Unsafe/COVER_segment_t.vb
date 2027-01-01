Namespace ZstdSharp.Unsafe
    '*
    '     * A segment is a range in the source as well as the score of the segment.
    '     
    Public Structure COVER_segment_t
        Public begin As UInteger
        Public [end] As UInteger
        Public score As UInteger
    End Structure
End Namespace
