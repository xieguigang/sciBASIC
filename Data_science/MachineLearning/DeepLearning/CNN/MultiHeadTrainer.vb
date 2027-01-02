#Region "Microsoft.VisualBasic::multi-head-cnn-trainer, Data_science\MachineLearning\DeepLearning\CNN\MultiHeadTrainer.vb"

' Training loop for MultiHeadNetwork. Layers are trained through the standard TrainerAlgorithm
' optimizers: flat per-sample targets are split by MultiHeadNetwork.backward(Double()).

Imports Microsoft.VisualBasic.MachineLearning.CNN.data
Imports Microsoft.VisualBasic.MachineLearning.CNN.layers
Imports Microsoft.VisualBasic.MachineLearning.CNN.trainers

Namespace CNN

    ''' <summary>
    ''' Epoch-based trainer for a <see cref="MultiHeadNetwork"/>.
    ''' </summary>
    ''' <remarks>
    ''' Input features are written through <c>DataBlock.addImageData</c>, which subtracts 0.5.
    ''' <see cref="InputShift"/> adds the same constant back so that zero-padded one-hot inputs
    ''' remain centered at zero (identical to the convention used by <c>CnnBranch</c>).
    ''' </remarks>
    Public Class MultiHeadTrainer

        ''' <summary>The network being trained.</summary>
        Public ReadOnly Property Network As MultiHeadNetwork

        ''' <summary>The optimizer attached to the network.</summary>
        Public ReadOnly Property Solver As TrainerAlgorithm

        ''' <summary>Constant added to every input feature to cancel <c>addImageData</c>'s -0.5 shift.</summary>
        Public Property InputShift As Double = 0.5

        ''' <summary>Per-epoch mean loss recorded during the last <see cref="Train"/> call.</summary>
        Public ReadOnly Property LossHistory As IReadOnlyList(Of Double)
            Get
                Return history
            End Get
        End Property

        Private ReadOnly history As New List(Of Double)

        ''' <summary>Creates a trainer for the given shared-trunk network.</summary>
        Public Sub New(network As MultiHeadNetwork, solver As TrainerAlgorithm)
            If network Is Nothing Then Throw New ArgumentNullException(NameOf(network))
            If solver Is Nothing Then Throw New ArgumentNullException(NameOf(solver))

            Me.Network = network
            Me.Solver = solver
            Call solver.SetKernel(network)
        End Sub

        ''' <summary>
        ''' Trains the network for up to <paramref name="epochs"/> epochs.
        ''' </summary>
        ''' <param name="images">Flat input tensors, one per sample.</param>
        ''' <param name="targets">Concatenated target vectors of length <see cref="MultiHeadNetwork.TotalOutputDimension"/>.</param>
        ''' <param name="epochs">Number of epochs.</param>
        ''' <param name="seed">Random seed used for Fisher-Yates shuffling.</param>
        ''' <param name="log">Optional progress callback.</param>
        ''' <returns>Mean loss of every epoch.</returns>
        Public Function Train(images As Double()(),
                              targets As Double()(),
                              Optional epochs As Integer = 10,
                              Optional seed As Integer = 42,
                              Optional log As Action(Of String) = Nothing) As Double()
            If images Is Nothing OrElse images.Length = 0 Then
                Throw New ArgumentException("training images cannot be empty", NameOf(images))
            End If
            If targets Is Nothing OrElse targets.Length <> images.Length Then
                Throw New ArgumentException("image count and target count differ", NameOf(targets))
            End If

            Dim width As Integer = Network.TotalOutputDimension

            For i As Integer = 0 To targets.Length - 1
                If targets(i) Is Nothing OrElse targets(i).Length <> width Then
                    Throw New ArgumentException($"target {i} has length {If(targets(i) Is Nothing, 0, targets(i).Length)}, expected {width}")
                End If
            Next

            Call history.Clear()

            Dim input As InputLayer = Network.input
            Dim block As New DataBlock(input.dims.x, input.dims.y, input.out_depth, 0)
            Dim random As New Random(seed)
            Dim order As Integer() = Enumerable.Range(0, images.Length).ToArray()

            For epoch As Integer = 1 To epochs
                For i As Integer = order.Length - 1 To 1 Step -1
                    Dim j As Integer = random.Next(i + 1)
                    Dim tmp As Integer = order(i)

                    order(i) = order(j)
                    order(j) = tmp
                Next

                Dim loss As Double = 0
                Dim watch As Diagnostics.Stopwatch = Diagnostics.Stopwatch.StartNew()

                For k As Integer = 0 To order.Length - 1
                    Dim index As Integer = order(k)
                    Dim feature As Double() = images(index)
                    Dim shifted As Double() = New Double(feature.Length - 1) {}

                    For x As Integer = 0 To feature.Length - 1
                        shifted(x) = feature(x) + InputShift
                    Next

                    Call block.addImageData(shifted, 1.0)
                    loss += Solver.train(block, targets(index), Nothing).Loss
                Next

                watch.Stop()

                Dim mean As Double = loss / order.Length

                Call history.Add(mean)
                Call log?.Invoke($"[multi-head] epoch {epoch}/{epochs} loss={mean:G6} n={order.Length} {watch.ElapsedMilliseconds} ms")
            Next

            Return history.ToArray()
        End Function
    End Class

End Namespace

#End Region
