' /********************************************************************************/
'  ND 高维运行时测试：算子 / 广播 / 索引 / 规约 / einsum / 归一化与激活
'
'  按仓库约定使用 DebugAudit 记录断言并生成报告；同时覆盖 Tensor 与 TensorF。
' /********************************************************************************/

Imports Microsoft.VisualBasic.ApplicationServices.Debugging
Imports Microsoft.VisualBasic.MachineLearning.TensorFlow
Imports ND = Microsoft.VisualBasic.MachineLearning.TensorFlow.ND
Imports std = System.Math

Namespace suites

    Module NDRuntimeTests

        Private Const TolD As Double = 1.0E-9
        Private Const TolF As Double = 1.0E-5

        Sub Run()
            Call DebugAudit.Mark("nd runtime tests started")

            Call TestShapeHelpers()
            Call TestOpsDouble()
            Call TestNNDouble()
            Call TestEinsumDouble()
            Call TestOpsSingle()
            Call TestNNSingle()
            Call TestEinsumSingle()
            Call TestErrors()
        End Sub

#Region "工具"

        Private Function SeqData(count As Integer) As Double()
            Dim d(count - 1) As Double

            For i As Integer = 0 To count - 1
                d(i) = i
            Next

            Return d
        End Function

        Private Function MakeTensor(data As Double(), ParamArray shape As Integer()) As Tensor
            Return New Tensor(data, shape)
        End Function

        Private Function MakeTensorF(data As Double(), ParamArray shape As Integer()) As TensorF
            Return TensorF.FromDoubles(data, shape)
        End Function

        Private Function CloseEnough(actual As Double(), expected As Double(), Optional tol As Double = TolD) As Boolean
            If actual Is Nothing OrElse expected Is Nothing Then Return False
            If actual.Length <> expected.Length Then Return False

            For i As Integer = 0 To actual.Length - 1
                Dim a As Double = actual(i)
                Dim e As Double = expected(i)

                If Double.IsNaN(a) OrElse Double.IsInfinity(a) Then Return False

                Dim scale As Double = std.Max(1.0, std.Max(std.Abs(a), std.Abs(e)))

                If std.Abs(a - e) > tol * scale Then
                    Return False
                End If
            Next

            Return True
        End Function

        Private Sub AssertClose(name As String, actual As Double(), expected As Double(), Optional tol As Double = TolD)
            Dim ok As Boolean = CloseEnough(actual, expected, tol)

            If Not ok Then
                Dim msg As String = name
                Dim n As Integer = std.Min(actual.Length, expected.Length)

                For i As Integer = 0 To n - 1
                    If std.Abs(actual(i) - expected(i)) > tol * std.Max(1.0, std.Max(std.Abs(actual(i)), std.Abs(expected(i)))) Then
                        msg &= $" (first mismatch @{i}: actual={actual(i):G6}, expected={expected(i):G6})"
                        Exit For
                    End If
                Next

                If actual.Length <> expected.Length Then
                    msg &= $" (length {actual.Length} vs {expected.Length})"
                End If

                Call DebugAudit.Test(False, msg)
            Else
                Call DebugAudit.Test(True, name)
            End If
        End Sub

        Private Sub AssertTrue(name As String, condition As Boolean)
            Call DebugAudit.Test(condition, name)
        End Sub

        Private Function At3(t As Tensor, i As Integer, j As Integer, k As Integer) As Double
            Dim s As Integer() = t.Shape
            Return t.Data(i * s(1) * s(2) + j * s(2) + k)
        End Function

#End Region

#Region "形状工具"

        Private Sub TestShapeHelpers()
            Dim bs As Integer() = ND.NDShape.BroadcastShape(New Integer() {2, 1, 4}, New Integer() {3, 1})
            Call AssertTrue("shape.broadcast [2,1,4]+[3,1] = [2,3,4]",
                            ND.NDShape.ShapeEquals(bs, New Integer() {2, 3, 4}))

            Dim st As Integer() = ND.NDShape.BroadcastStrides(New Integer() {3, 1}, New Integer() {2, 3, 4})

            Call AssertTrue("shape.broadcast_strides [3,1]->[2,3,4]",
                            st.Length = 3 AndAlso st(0) = 0 AndAlso st(1) = 1 AndAlso st(2) = 0)

            Dim st2 As Integer() = ND.NDShape.Strides(New Integer() {2, 3, 4})
            Call AssertTrue("shape.strides row-major", st2(0) = 12 AndAlso st2(1) = 4 AndAlso st2(2) = 1)

            Dim threw As Boolean = False

            Try
                Call ND.NDShape.BroadcastShape(New Integer() {2, 3}, New Integer() {4, 3})
            Catch ex As ArgumentException
                threw = True
            End Try

            Call AssertTrue("shape.incompatible broadcast throws", threw)
        End Sub

#End Region

#Region "Double 算子"

        Private Sub TestOpsDouble()
            ' ---- transpose 3D ----
            Dim t3 As Tensor = MakeTensor(SeqData(24), 2, 3, 4)
            Dim tr As Tensor = ND.Ops.transpose(t3, New Integer() {1, 0, 2})
            Call AssertTrue("ops.transpose shape [2,3,4]->[3,2,4]",
                            ND.NDShape.ShapeEquals(tr.Shape, New Integer() {3, 2, 4}))

            Dim expT(23) As Double

            For j As Integer = 0 To 2
                For i As Integer = 0 To 1
                    For k As Integer = 0 To 3
                        expT(j * 8 + i * 4 + k) = At3(t3, i, j, k)
                    Next
                Next
            Next

            Call AssertClose("ops.transpose values", tr.Data, expT)

            ' ---- swapaxes ----
            Dim m As Tensor = MakeTensor(SeqData(6), 2, 3)
            Dim mt As Tensor = ND.Ops.swapaxes(m, 0, 1)
            Call AssertTrue("ops.swapaxes shape [2,3]->[3,2]",
                            ND.NDShape.ShapeEquals(mt.Shape, New Integer() {3, 2}))
            Call AssertClose("ops.swapaxes values", mt.Data, ND.Ops.transpose(m, New Integer() {1, 0}).Data)

            ' ---- broadcast add ----
            Dim a As Tensor = MakeTensor(SeqData(8), 2, 1, 4)
            Dim b As Tensor = MakeTensor(New Double() {10, 20, 30}, 3, 1)
            Dim c As Tensor = ND.Ops.add(a, b)
            Call AssertTrue("ops.add broadcast shape [2,3,4]",
                            ND.NDShape.ShapeEquals(c.Shape, New Integer() {2, 3, 4}))
            Dim expC(23) As Double

            For x As Integer = 0 To 1
                For i As Integer = 0 To 2
                    For k As Integer = 0 To 3
                        expC(x * 12 + i * 4 + k) = a.Data(x * 4 + k) + b.Data(i)
                    Next
                Next
            Next

            Call AssertClose("ops.add broadcast values", c.Data, expC)

            ' ---- where broadcast ----
            Dim cond As Tensor = MakeTensor(New Double() {1, 0}, 2, 1)
            Dim xv As Tensor = MakeTensor(New Double() {5, 6, 7}, 3)
            Dim yv As Tensor = MakeTensor(New Double() {-1, -2, -3}, 3)
            Dim w As Tensor = ND.Ops.where(cond, xv, yv)
            Call AssertClose("ops.where broadcast",
                             w.Data, New Double() {5, 6, 7, -1, -2, -3})

            ' ---- tile ----
            Dim ti As Tensor = MakeTensor(New Double() {1, 2, 3, 4}, 2, 2)
            Dim tiled As Tensor = ND.Ops.tile(ti, New Integer() {2, 3})
            Call AssertTrue("ops.tile shape [4,6]",
                            ND.NDShape.ShapeEquals(tiled.Shape, New Integer() {4, 6}))
            Dim expTile(23) As Double

            For r As Integer = 0 To 3
                For col As Integer = 0 To 5
                    expTile(r * 6 + col) = ti.Data((r Mod 2) * 2 + (col Mod 2))
                Next
            Next

            Call AssertClose("ops.tile values", tiled.Data, expTile)

            ' ---- pad ----
            Dim p As Tensor = MakeTensor(SeqData(6), 2, 3)
            Dim padded As Tensor = ND.Ops.pad(p, New Integer() {1, 0}, New Integer() {0, 2}, -1.0)
            Dim expPad As Double() = { _
                -1, -1, -1, -1, -1,
                0, 1, 2, -1, -1,
                3, 4, 5, -1, -1
            }
            Call AssertTrue("ops.pad shape [3,5]",
                            ND.NDShape.ShapeEquals(padded.Shape, New Integer() {3, 5}))
            Call AssertClose("ops.pad values", padded.Data, expPad)

            ' ---- concatenate / split / stack / append ----
            Dim parts As Tensor() = ND.Ops.split(p, 3, 1)
            Call AssertTrue("ops.split count", parts.Length = 3)
            Call AssertClose("ops.split segment0", parts(0).Data, New Double() {0, 3})
            Call AssertClose("ops.split segment1", parts(1).Data, New Double() {1, 4})
            Call AssertClose("ops.split segment2", parts(2).Data, New Double() {2, 5})

            Dim merged As Tensor = ND.Ops.concatenate(parts, 1)
            Call AssertClose("ops.concatenate round-trip", merged.Data, p.Data)

            Dim byBounds As Tensor() = ND.Ops.split(p, New Integer() {1, 2}, 1)
            Call AssertTrue("ops.split(bounds) count", byBounds.Length = 3)
            Call AssertClose("ops.split(bounds) segment2", byBounds(2).Data, New Double() {2, 5})

            Dim stacked As Tensor = ND.Ops.stack(New Tensor() {parts(0), parts(1)}, 0)
            Call AssertTrue("ops.stack shape [2,2,1]",
                            ND.NDShape.ShapeEquals(stacked.Shape, New Integer() {2, 2, 1}))
            Call AssertClose("ops.stack values", stacked.Data, New Double() {0, 3, 1, 4})

            Dim oneD As Tensor = MakeTensor(New Double() {1, 2, 3}, 3)
            Dim appended As Tensor = ND.Ops.append(oneD, 4.0)
            Call AssertClose("ops.append scalar", appended.Data, New Double() {1, 2, 3, 4})

            ' ---- take / take_along_axis / scatter_set2d ----
            Dim taken As Tensor = ND.Ops.take(p, New Integer() {2, 0}, 1)
            Call AssertClose("ops.take axis=1", taken.Data, New Double() {2, 0, 5, 3})

            Dim idx As Tensor = MakeTensor(New Double() {2, 1, 0, 0, 2, 1}, 2, 3)
            Dim tal As Tensor = ND.Ops.take_along_axis(p, idx, 1)
            Call AssertClose("ops.take_along_axis", tal.Data, New Double() {2, 1, 0, 3, 5, 4})

            Dim zeros As Tensor = Tensor.Zeros(New Integer() {3, 4})
            Dim scattered As Tensor = ND.Ops.scatter_set2d(zeros, New Integer() {0, 2}, New Integer() {1, 3}, 1.0)
            Dim expScatter(11) As Double
            expScatter(0 * 4 + 1) = 1.0
            expScatter(2 * 4 + 3) = 1.0
            Call AssertClose("ops.scatter_set2d values", scattered.Data, expScatter)
            Call AssertTrue("ops.scatter_set2d leaves input unchanged", zeros.Data(1) = 0.0)

            ' ---- reductions ----
            Dim r3 As Tensor = MakeTensor(SeqData(24), 2, 3, 4)

            Dim sLast As Tensor = ND.Ops.sum(r3, -1)
            Call AssertTrue("ops.sum axis=-1 shape [2,3]",
                            ND.NDShape.ShapeEquals(sLast.Shape, New Integer() {2, 3}))

            Dim expSum(5) As Double

            For x As Integer = 0 To 1
                For y As Integer = 0 To 2
                    expSum(x * 3 + y) = x * 48 + y * 16 + 6
                Next
            Next

            Call AssertClose("ops.sum axis=-1 values", sLast.Data, expSum)

            Dim sKeep As Tensor = ND.Ops.sum(r3, New Integer() {1, 2}, keepdims:=True)
            Call AssertTrue("ops.sum axes keepdims shape [2,1,1]",
                            ND.NDShape.ShapeEquals(sKeep.Shape, New Integer() {2, 1, 1}))
            Call AssertClose("ops.sum axes keepdims values", sKeep.Data, New Double() {66, 210})

            Dim mean0 As Tensor = ND.Ops.mean(r3, 0)
            Dim expMean(11) As Double

            For y As Integer = 0 To 2
                For k As Integer = 0 To 3
                    expMean(y * 4 + k) = 6.0 + y * 4 + k
                Next
            Next

            Call AssertClose("ops.mean axis=0 values", mean0.Data, expMean)

            Dim maxLast As Tensor = ND.Ops.max(r3, 2)
            Dim expMax(5) As Double

            For x As Integer = 0 To 1
                For y As Integer = 0 To 2
                    expMax(x * 3 + y) = x * 12 + y * 4 + 3
                Next
            Next

            Call AssertClose("ops.max axis=2 values", maxLast.Data, expMax)
            Call AssertClose("ops.argmax axis=2 values",
                             ND.Ops.argmax(r3, 2).Data, New Double() {3, 3, 3, 3, 3, 3})
            Call AssertClose("ops.argmin axis=2 values",
                             ND.Ops.argmin(r3, 2).Data, New Double() {0, 0, 0, 0, 0, 0})

            Dim small As Tensor = MakeTensor(New Double() {1, 2, 3, 4, 5, 6}, 2, 3)
            Call AssertClose("ops.prod axis=1", ND.Ops.prod(small, 1).Data, New Double() {6, 120})
            Call AssertClose("ops.sum axis=1", ND.Ops.sum(small, 1).Data, New Double() {6, 15})
            Call AssertClose("ops.cumsum axis=1", ND.Ops.cumsum(small, 1).Data,
                             New Double() {0, 1, 3, 3, 7, 12})

            Dim v As Tensor = MakeTensor(New Double() {3, 1, 2}, 3)
            Call AssertClose("ops.argsort ascending",
                             ND.Ops.argsort(v, 0).Data, New Double() {1, 2, 0})
            Call AssertClose("ops.argsort descending",
                             ND.Ops.argsort(v, 0, descending:=True).Data, New Double() {0, 2, 1})

            ' ---- cross ----
            Dim ca As Tensor = MakeTensor(New Double() {1, 0, 0, 0, 1, 0}, 2, 3)
            Dim cb As Tensor = MakeTensor(New Double() {0, 0, 1}, 3)
            Dim cr As Tensor = ND.Ops.cross(ca, cb)
            Call AssertTrue("ops.cross shape [2,3]",
                            ND.NDShape.ShapeEquals(cr.Shape, New Integer() {2, 3}))
            Call AssertClose("ops.cross values", cr.Data, New Double() {0, -1, 0, 1, 0, 0})
        End Sub

#End Region

#Region "Double NN"

        Private Sub TestNNDouble()
            ' ---- softmax / log_softmax ----
            Dim x As Tensor = MakeTensor(New Double() {1, 2, 3, 1, 1, 1}, 2, 3)
            Dim sm As Tensor = ND.NN.softmax(x, -1)
            Dim expSm(5) As Double
            Dim denom0 As Double = std.Exp(1) + std.Exp(2) + std.Exp(3)
            expSm(0) = std.Exp(1) / denom0
            expSm(1) = std.Exp(2) / denom0
            expSm(2) = std.Exp(3) / denom0
            expSm(3) = 1.0 / 3.0
            expSm(4) = 1.0 / 3.0
            expSm(5) = 1.0 / 3.0
            Call AssertClose("nn.softmax values", sm.Data, expSm)

            Dim lsm As Tensor = ND.NN.log_softmax(x, -1)
            Dim expLsm As Double() = New Double(5) {}

            For i As Integer = 0 To 5
                expLsm(i) = std.Log(expSm(i))
            Next

            Call AssertClose("nn.log_softmax values", lsm.Data, expLsm)

            ' ---- layer_norm ----
            Dim lx As Tensor = MakeTensor(New Double() {1, 2, 3, 10, 10, 10}, 2, 3)
            Dim ln As Tensor = ND.NN.layer_norm(lx, -1, 1.0E-5, fastVariance:=False)
            Dim invStd As Double = 1.0 / std.Sqrt(2.0 / 3.0 + 1.0E-5)
            Dim expLn As Double() = { -invStd, 0, invStd, 0, 0, 0 }
            Call AssertClose("nn.layer_norm values", ln.Data, expLn)

            Dim gamma As Tensor = MakeTensor(New Double() {2, 2, 2}, 3)
            Dim beta As Tensor = MakeTensor(New Double() {5, 5, 5}, 3)
            Dim lnAff As Tensor = ND.NN.layer_norm(lx, gamma, beta, -1)
            Dim expLnAff As Double() = New Double(5) {}

            For i As Integer = 0 To 5
                expLnAff(i) = expLn(i) * 2.0 + 5.0
            Next

            Call AssertClose("nn.layer_norm affine", lnAff.Data, expLnAff)

            Dim lnFast As Tensor = ND.NN.layer_norm(lx, -1, 1.0E-5, fastVariance:=True)
            Call AssertClose("nn.layer_norm fast variance matches", lnFast.Data, expLn, 1.0E-6)

            Dim lnAxis0 As Tensor = ND.NN.layer_norm(lx, 0)
            Call AssertTrue("nn.layer_norm axis=0 shape",
                            ND.NDShape.ShapeEquals(lnAxis0.Shape, New Integer() {2, 3}))
            Call AssertClose("nn.layer_norm axis=0 column means zero",
                             New Double() { _
                                 lnAxis0.Data(0) + lnAxis0.Data(3),
                                 lnAxis0.Data(1) + lnAxis0.Data(4),
                                 lnAxis0.Data(2) + lnAxis0.Data(5)
                             },
                             New Double() {0, 0, 0}, 1.0E-8)

            ' ---- activations ----
            Dim z As Tensor = MakeTensor(New Double() {0, 1}, 2)
            Dim sw As Tensor = ND.NN.swish(z)
            Dim expSw(1) As Double
            expSw(0) = 0.0
            expSw(1) = 1.0 / (1.0 + std.Exp(-1.0))
            Call AssertClose("nn.swish values", sw.Data, expSw)

            Dim ge As Tensor = ND.NN.gelu(z)
            Dim expGe1 As Double = 0.5 * (1.0 + std.Tanh(std.Sqrt(2.0 / std.PI) * (1.0 + 0.044715)))
            Call AssertClose("nn.gelu values", ge.Data, New Double() {0.0, expGe1})

            Dim gluIn As Tensor = MakeTensor(New Double() {0, 0, 2, 3}, 2, 2)
            Dim gluOut As Tensor = ND.NN.glu(gluIn, 0)
            Dim expGlu(1) As Double
            expGlu(0) = 0.5 * 2.0
            expGlu(1) = 0.5 * 3.0
            Call AssertClose("nn.glu values", gluOut.Data, expGlu)

            Dim swi In As Object = Nothing
        End Sub

#End Region

    End Module

End Namespace
