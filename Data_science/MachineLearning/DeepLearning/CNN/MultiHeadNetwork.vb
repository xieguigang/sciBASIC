#Region "Microsoft.VisualBasic::multi-head-cnn, Data_science\MachineLearning\DeepLearning\CNN\MultiHeadNetwork.vb"

' Shared-trunk / multi-head convolutional network.
' Extends ConvolutionalNN so that existing TrainerAlgorithm optimizers (SGD, Adam, AdaGrad,
' Nesterov, ...) can update every parameter block without any change to their update rules.

Imports System.Runtime.CompilerServices
Imports Microsoft.VisualBasic.ApplicationServices
Imports Microsoft.VisualBasic.MachineLearning.CNN.data
Imports Microsoft.VisualBasic.MachineLearning.CNN.layers
Imports Microsoft.VisualBasic.MachineLearning.CNN.losslayers

Namespace CNN

    ''' <summary>
    ''' One output branch attached to the shared trunk of a <see cref="MultiHeadNetwork"/>.
    ''' </summary>
    Public Class NetworkHead

        ''' <summary>Head identifier used in model manifests and logs.</summary>
        Public Property Name As String

        ''' <summary>Layers of this branch, ordered from the shared trunk activation to the loss layer.</summary>
        Public Property Layers As Layer()

        ''' <summary>The loss layer terminating this branch (typically <see cref="RegressionLayer"/>).</summary>
        Public Property Loss As LossLayer

        ''' <summary>Relative contribution of this head to the trunk gradient and reported loss.</summary>
        Public Property Weight As Double = 1.0

        ''' <summary>Width of the target vector expected by this head.</summary>
        Public ReadOnly Property OutputDimension As Integer
            Get
                Return If(Loss Is Nothing, 0, Loss.out_depth)
            End Get
        End Property

        Public Overrides Function ToString() As String
            Return $"{Name}: {Layers.Length} layer(s) -> {OutputDimension}"
        End Function
    End Class

    ''' <summary>
    ''' A convolutional network with one shared feature-extraction trunk and several independent
    ''' output heads (multi-task / mixture-of-experts with a deterministic router).
    ''' </summary>
    ''' <remarks>
    ''' <para>
    ''' The base <see cref="ConvolutionalNN"/> holds the trunk layers (including the input layer).
    ''' Each <see cref="NetworkHead"/> receives the activation produced by the last trunk layer.
    ''' </para>
    ''' <para>
    ''' Gradient fan-out: <c>Layer.backward()</c> calls <c>in_act.clearGradient()</c> before writing
    ''' gradients into the input activation. When several heads consume the same trunk activation,
    ''' running their backward passes sequentially would let each head erase the gradients of the
    ''' previous ones. <see cref="backward(Double()(), PerformanceCounter)"/> therefore snapshots and
    ''' accumulates the shared activation gradient after every head before invoking trunk backward once.
    ''' </para>
    ''' </remarks>
    Public Class MultiHeadNetwork : Inherits ConvolutionalNN

        Private ReadOnly m_heads As NetworkHead()
        Private ReadOnly m_offsets As Integer()
        Private m_trunkAct As DataBlock
        Private m_headOut As DataBlock()

        ''' <summary>All output heads in order.</summary>
        Public ReadOnly Property Heads As NetworkHead()
            Get
                Return m_heads
            End Get
        End Property

        ''' <summary>Starting index of each head inside the flat, concatenated target/output vector.</summary>
        Public ReadOnly Property HeadOutputOffsets As Integer()
            Get
                Return m_offsets
            End Get
        End Property

        ''' <summary>Total width of the concatenated output vector across all heads.</summary>
        Public ReadOnly Property TotalOutputDimension As Integer
            Get
                Return If(m_offsets.Length = 0, 0, m_offsets(m_offsets.Length - 1) + m_heads(m_heads.Length - 1).OutputDimension)
            End Get
        End Property

        ''' <summary>Number of layers in the shared trunk.</summary>
        Public ReadOnly Property TrunkLayerCount As Integer
            Get
                Return LayerNum
            End Get
        End Property

        ''' <summary>Convenience alias for the first head's loss layer.</summary>
        Public Shadows ReadOnly Property output As LossLayer
            Get
                Return m_heads(0).Loss
            End Get
        End Property

        ''' <summary>Argmax class index of the first head (provided for API compatibility).</summary>
        Public Shadows ReadOnly Property Prediction As Integer
            Get
                Dim p As Double() = m_heads(0).Loss.OutAct.Weights
                Return Array.IndexOf(p, p.Max())
            End Get
        End Property

        ''' <summary>
        ''' Creates a shared-trunk network from a trunk builder and its output heads.
        ''' </summary>
        ''' <param name="trunk">Builder that produced the trunk layers (input layer through embedding layer).</param>
        ''' <param name="heads">Output heads, each terminating in a loss layer.</param>
        Public Sub New(trunk As LayerBuilder, heads As IEnumerable(Of NetworkHead))
            MyBase.New(trunk)

            If heads Is Nothing Then
                Throw New ArgumentNullException(NameOf(heads))
            End If

            m_heads = heads.ToArray

            If m_heads.Length = 0 Then
                Throw New ArgumentException("a multi-head network requires at least one head", NameOf(heads))
            End If

            m_offsets = New Integer(m_heads.Length - 1) {}
            Dim offset As Integer = 0

            For i As Integer = 0 To m_heads.Length - 1
                If m_heads(i).Loss Is Nothing Then
                    Throw New ArgumentException($"head '{m_heads(i).Name}' has no loss layer", NameOf(heads))
                End If

                m_offsets(i) = offset
                offset += m_heads(i).OutputDimension
            Next

            m_headOut = New DataBlock(m_heads.Length - 1) {}
        End Sub

        ''' <summary>
        ''' Parameter and gradient blocks of the trunk and of every head, consumed by
        ''' <c>TrainerAlgorithm.adjustWeights</c>.
        ''' </summary>
        Public Overrides ReadOnly Property BackPropagationResult As BackPropResult()
            <MethodImpl(MethodImplOptions.AggressiveInlining)>
            Get
                Dim blocks As New List(Of BackPropResult)

                For i As Integer = 0 To LayerNum - 1
                    Call blocks.AddRange(Layer(i).BackPropagationResult)
                Next

                For Each head As NetworkHead In m_heads
                    For Each layer As Layer In head.Layers
                        Call blocks.AddRange(layer.BackPropagationResult)
                    Next

                    Call blocks.AddRange(head.Loss.BackPropagationResult)
                Next

                Return blocks.ToArray
            End Get
        End Property

        ''' <summary>
        ''' Runs the shared trunk once and then forwards its activation through every head.
        ''' </summary>
        Public Overrides Function forward(db As DataBlock, Optional training As PerformanceCounter = Nothing) As DataBlock
            Dim flag As Boolean = Not training Is Nothing
            Dim act As DataBlock = Layer(0).forward(db, flag)

            If flag Then
                Call training.Mark("[trunk/forward]" & Layer(0).ToString)
            End If

            For i As Integer = 1 To LayerNum - 1
                act = Layer(i).forward(act, flag)

                If flag Then
                    Call training.Mark("[trunk/forward]" & Layer(i).ToString)
                End If
            Next

            m_trunkAct = act

            For h As Integer = 0 To m_heads.Length - 1
                Dim head As NetworkHead = m_heads(h)
                Dim hAct As DataBlock = act

                For j As Integer = 0 To head.Layers.Length - 1
                    hAct = head.Layers(j).forward(hAct, flag)

                    If flag Then
                        Call training.Mark($"[{head.Name}/forward]{head.Layers(j)}")
                    End If
                Next

                m_headOut(h) = head.Loss.forward(hAct, flag)
            Next

            Return m_headOut(m_heads.Length - 1)
        End Function

        ''' <summary>
        ''' Backpropagates one target vector per head and accumulates all head gradients into the shared trunk.
        ''' </summary>
        ''' <param name="yHead">Target vectors, one per head in <see cref="Heads"/> order.</param>
        ''' <param name="training">Optional performance counter.</param>
        ''' <returns>Total weighted loss of each head.</returns>
        Public Overloads Function backward(yHead As Double()(), Optional training As PerformanceCounter = Nothing) As Double()
            If yHead Is Nothing OrElse yHead.Length <> m_heads.Length Then
                Throw New ArgumentException($"expected {m_heads.Length} head targets", NameOf(yHead))
            End If
            If m_trunkAct Is Nothing Then
                Throw New InvalidOperationException("call forward before backward")
            End If

            Dim flag As Boolean = Not training Is Nothing
            Dim act As DataBlock = m_trunkAct
            Dim acc As Double() = New Double(act.Weights.Length - 1) {}
            Dim losses As New List(Of Double)

            ' clear once so that residual gradients from the previous sample never leak in
            Call act.clearGradient()

            For h As Integer = 0 To m_heads.Length - 1
                Dim head As NetworkHead = m_heads(h)
                Dim weight As Double = If(head.Weight > 0, head.Weight, 0.0)
                Dim part As Double() = head.Loss.backward(yHead(h))
                Dim total As Double = 0

                For Each v As Double In part
                    total += v
                Next

                losses.Add(total * weight)

                If flag Then
                    Call training.Mark($"[{head.Name}/backward]{head.Loss}")
                End If

                For j As Integer = head.Layers.Length - 1 To 0 Step -1
                    Call head.Layers(j).backward()

                    If flag Then
                        Call training.Mark($"[{head.Name}/backward]{head.Layers(j)}")
                    End If
                Next

                ' head.Layers(0).backward() (or head.Loss.backward() when a head has no layers)
                ' has just written this head's gradient into the shared trunk activation.
                ' Snapshot it before the next head clears it.
                Dim g As Double() = act.Gradients

                For k As Integer = 0 To acc.Length - 1
                    acc(k) += g(k) * weight
                Next

                Call act.clearGradient()
            Next

            ' inject the summed fan-out gradient and backpropagate the trunk exactly once
            Call act.setGradient(acc)

            For i As Integer = LayerNum - 1 To 0 Step -1
                Call Layer(i).backward()

                If flag Then
                    Call training.Mark("[trunk/backward]" & Layer(i).ToString)
                End If
            Next

            Return losses.ToArray
        End Function

        ''' <summary>
        ''' Backpropagates a flat target vector by splitting it into per-head slices using
        ''' <see cref="HeadOutputOffsets"/>. This keeps the standard
        ''' <c>TrainerAlgorithm.train(x, y, checkpoints)</c> loop fully compatible.
        ''' </summary>
        Public Overrides Function backward(y As Double(), Optional training As PerformanceCounter = Nothing) As Double()
            If y Is Nothing OrElse y.Length <> TotalOutputDimension Then
                Throw New ArgumentException($"expected a flat target of length {TotalOutputDimension}", NameOf(y))
            End If

            Dim targets As Double()() = New Double(m_heads.Length - 1)() {}

            For h As Integer = 0 To m_heads.Length - 1
                Dim width As Integer = m_heads(h).OutputDimension

                targets(h) = New Double(width - 1) {}
                Call Array.Copy(y, m_offsets(h), targets(h), 0, width)
            Next

            Return backward(targets, training)
        End Function

        ''' <summary>Returns the concatenated output vector of all heads for the given input block.</summary>
        Public Shadows Function predict(db As DataBlock) As Double()
            Call forward(db, Nothing)

            Dim all As New List(Of Double)

            For Each o As DataBlock In m_headOut
                Call all.AddRange(o.Weights)
            Next

            Return all.ToArray
        End Function

        ''' <summary>Returns the raw output vector of one head.</summary>
        Public Function predictHead(db As DataBlock, headIndex As Integer) As Double()
            Call forward(db, Nothing)
            Return DirectCast(m_headOut(headIndex).Weights.Clone(), Double())
        End Function

        ''' <summary>Returns the raw output vectors of all heads.</summary>
        Public Function predictHeads(db As DataBlock) As Double()()
            Call forward(db, Nothing)
            Return m_headOut.Select(Function(o) DirectCast(o.Weights.Clone(), Double())).ToArray
        End Function

        Public Overrides Function ToString() As String
            Return $"MultiHead CNN: {LayerNum} trunk layers -> {m_heads.Length} heads ({TotalOutputDimension} outputs)"
        End Function
    End Class

End Namespace

#End Region
