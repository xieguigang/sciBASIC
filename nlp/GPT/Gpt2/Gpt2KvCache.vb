' Gpt2KvCache —— 单序列 GPT-2 增量解码使用的逐层 K/V 缓存。

Namespace Global.Microsoft.VisualBasic.Data.NLP.GPT.Gpt2

    ''' <summary>
    ''' GPT-2 单序列生成的自注意力 KV Cache。
    ''' </summary>
    ''' <remarks>
    ''' 每层保存形状为 <c>[MaxSeq, EmbeddingSize]</c> 的 K 与 V（相当于把
    ''' <c>[MaxSeq, NumHeads, HeadDim]</c> 展平存放）。缓存只用于推理，
    ''' 不参与训练反向传播。调用 <see cref="Reset"/> 可从头开始新的序列。
    ''' </remarks>
    Public NotInheritable Class Gpt2KvCache

        Friend ReadOnly K As Double()()
        Friend ReadOnly V As Double()()
        Friend ReadOnly EmbeddingSize As Integer

        Private _length As Integer

        Friend Sub New(config As Gpt2Config, Optional maxSeq As Integer = 0)
            If config Is Nothing Then Throw New ArgumentNullException(NameOf(config))

            Call config.Validate()

            Dim capacity = If(maxSeq <= 0, config.ContextLength, maxSeq)

            If capacity > config.ContextLength Then
                Throw New ArgumentOutOfRangeException(NameOf(maxSeq),
                    $"KV Cache 容量 {capacity} 不能超过模型上下文长度 {config.ContextLength}")
            End If

            Me.MaxSeq = capacity
            Me.NumLayers = config.NumLayers
            Me.EmbeddingSize = config.EmbeddingSize

            ReDim K(config.NumLayers - 1)
            ReDim V(config.NumLayers - 1)

            Dim layerSize = capacity * config.EmbeddingSize

            For layer As Integer = 0 To config.NumLayers - 1
                K(layer) = New Double(layerSize - 1) {}
                V(layer) = New Double(layerSize - 1) {}
            Next
        End Sub

        ''' <summary>缓存容量（最大可容纳的 token 数）。</summary>
        Public ReadOnly Property MaxSeq As Integer

        ''' <summary>模型解码层数。</summary>
        Public ReadOnly Property NumLayers As Integer

        ''' <summary>当前已缓存的 token 数。</summary>
        Public ReadOnly Property FilledTokens As Integer
            Get
                Return _length
            End Get
        End Property

        ''' <summary>当前占用的 K/V 缓冲字节数（double 精度）。</summary>
        Public ReadOnly Property CacheBytes As Long
            Get
                Return CLng(NumLayers) * 2L * MaxSeq * EmbeddingSize * 8L
            End Get
        End Property

        Friend Property Length As Integer
            Get
                Return _length
            End Get
            Set(value As Integer)
                _length = value
            End Set
        End Property

        ''' <summary>清空已缓存的序列，保留已分配缓冲。</summary>
        Public Sub Reset()
            _length = 0
        End Sub

    End Class

End Namespace
