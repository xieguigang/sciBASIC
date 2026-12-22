' GptModel —— 把 GPT 配置、分词器与现有 decoder-only 引擎组合起来。

Imports Microsoft.VisualBasic.Data.NLP.GPT.Checkpoint
Imports Microsoft.VisualBasic.Data.NLP.GPT.Generation
Imports Microsoft.VisualBasic.Data.NLP.GPT.Tokenization
Imports Microsoft.VisualBasic.Data.NLP.GPT.Training
Imports Microsoft.VisualBasic.DeepLearning.LLM
Imports Microsoft.VisualBasic.DeepLearning.LLM.Trainer

Namespace Global.Microsoft.VisualBasic.Data.NLP.GPT

    ''' <summary>
    ''' GPT 模型门面：持有 <see cref="LLMModel"/> 与文本分词器，负责训练、生成和检查点。
    ''' </summary>
    Public Class GptModel

        Private ReadOnly _engine As LLMModel
        Private ReadOnly _config As GptConfig
        Private ReadOnly _tokenizer As GptTokenizer

        Private Sub New(engine As LLMModel, config As GptConfig, tokenizer As GptTokenizer)
            _engine = engine
            _config = config
            _tokenizer = tokenizer
        End Sub

        ''' <summary>底层 decoder-only 引擎，供高级用法与 CUDA 集成测试访问。</summary>
        Public ReadOnly Property Engine As LLMModel
            Get
                Return _engine
            End Get
        End Property

        ''' <summary>模型结构配置。创建后不应再修改该对象的属性。</summary>
        Public ReadOnly Property Config As GptConfig
            Get
                Return _config
            End Get
        End Property

        ''' <summary>与该模型绑定的分词器。</summary>
        Public ReadOnly Property Tokenizer As GptTokenizer
            Get
                Return _tokenizer
            End Get
        End Property

        ''' <summary>模型参数总数。</summary>
        Public ReadOnly Property TotalParameters As Long
            Get
                Return _engine.TotalParameters
            End Get
        End Property

        ''' <summary>
        ''' 创建新的随机初始化 GPT 模型。
        ''' </summary>
        ''' <param name="config">结构配置；需通过 <see cref="GptConfig.Validate"/>。</param>
        ''' <param name="tokenizer">词表必须能放入 <paramref name="config"/> 的输出层。</param>
        ''' <param name="weightDecay">传给引擎的权重衰减系数。</param>
        Public Shared Function Create(config As GptConfig,
                                      tokenizer As GptTokenizer,
                                      Optional weightDecay As Double = 0.01) As GptModel

            Return CreateCore(config, tokenizer, weightDecay)
        End Function

        Friend Shared Function CreateCore(config As GptConfig,
                                          tokenizer As GptTokenizer,
                                          weightDecay As Double) As GptModel

            If config Is Nothing Then Throw New ArgumentNullException(NameOf(config))
            If tokenizer Is Nothing Then Throw New ArgumentNullException(NameOf(tokenizer))
            If weightDecay < 0 OrElse Double.IsNaN(weightDecay) OrElse Double.IsInfinity(weightDecay) Then
                Throw New ArgumentOutOfRangeException(NameOf(weightDecay), "weightDecay 必须为有限非负数")
            End If

            Call config.Validate()

            If tokenizer.TotalVocabSize > config.VocabSize Then
                Throw New ArgumentException(
                    $"分词器完整词表大小 {tokenizer.TotalVocabSize} 超过模型 VocabSize {config.VocabSize}")
            End If

            Dim engineConfig = config.ToEngineConfig()
            Dim engine As New LLMModel(engineConfig, weightDecay)

            Return New GptModel(engine, config, tokenizer)
        End Function

        ''' <summary>用该模型与训练超参创建训练器。</summary>
        Public Function CreateTrainer(Optional training As TrainingConfig = Nothing) As GptTrainer
            Return New GptTrainer(Me, training)
        End Function

        ''' <summary>创建文本生成器。</summary>
        Public Function CreateGenerator() As GptGenerator
            Return New GptGenerator(Me)
        End Function

        ''' <summary>使用默认生成器完成一次 prompt → 文本生成。</summary>
        Public Function Generate(prompt As String, Optional options As GptGenerationOptions = Nothing) As GptGenerationResult
            Return New GptGenerator(Me).Generate(prompt, options)
        End Function

        ''' <summary>保存配置、权重以及（可选的）文件型分词器。</summary>
        Public Sub Save(directory As String, Optional includeTokenizer As Boolean = True)
            Call GptCheckpoint.Save(Me, directory, includeTokenizer)
        End Sub

        ''' <summary>从检查点目录恢复模型；未随检查点导出的分词器需显式传入。</summary>
        Public Shared Function Load(directory As String, Optional tokenizer As GptTokenizer = Nothing) As GptModel
            Return GptCheckpoint.Load(directory, tokenizer)
        End Function

        ''' <summary>输出模型结构摘要与参数量。</summary>
        Public Overrides Function ToString() As String
            Return $"{_config}; params={TotalParameters:N0}"
        End Function

    End Class

End Namespace
