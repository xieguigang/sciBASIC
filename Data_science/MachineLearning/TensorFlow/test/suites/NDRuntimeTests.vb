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
                             New Double() {1, 3, 6, 4, 9, 15})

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

            ' ---- reshape / expand_dims / squeeze / broadcast_to ----
            Dim rs As Tensor = ND.Ops.reshape(p, -1)
            Call AssertTrue("ops.reshape -1 shape [6]",
                            ND.NDShape.ShapeEquals(rs.Shape, New Integer() {6}))
            Dim ed As Tensor = ND.Ops.expand_dims(p, 1)
            Call AssertTrue("ops.expand_dims shape [2,1,3]",
                            ND.NDShape.ShapeEquals(ed.Shape, New Integer() {2, 1, 3}))
            Dim sq As Tensor = ND.Ops.squeeze(ed, 1)
            Call AssertTrue("ops.squeeze restores [2,3]",
                            ND.NDShape.ShapeEquals(sq.Shape, New Integer() {2, 3}))
            Dim bt As Tensor = ND.Ops.broadcast_to(MakeTensor(New Double() {1, 2}, 1, 2), New Integer() {3, 2})
            Call AssertClose("ops.broadcast_to values", bt.Data, New Double() {1, 2, 1, 2, 1, 2})

            ' ---- norm ----
            Dim vec34 As Tensor = MakeTensor(New Double() {3, 4}, 2)
            Call AssertClose("ops.norm vector", ND.Ops.norm(vec34).Data, New Double() {5.0})
            Dim rowsNorm As Tensor = ND.Ops.norm(MakeTensor(New Double() {3, 4, 6, 8}, 2, 2), 1)
            Call AssertClose("ops.norm axis=1", rowsNorm.Data, New Double() {5.0, 10.0})
        End Sub

#End Region

#Region "Double NN"

        Private Sub TestNNDouble()
            ' ---- softmax / log_softmax ----
            Dim x As Tensor = MakeTensor(New Double() {1, 2, 3, 1, 1, 1}, 2, 3)
            Dim sm As Tensor = ND.NN.softmax(x, -1)
            Dim denom0 As Double = std.Exp(1) + std.Exp(2) + std.Exp(3)
            Dim expSm As Double() = { _
                std.Exp(1) / denom0, std.Exp(2) / denom0, std.Exp(3) / denom0,
                1.0 / 3.0, 1.0 / 3.0, 1.0 / 3.0
            }
            Call AssertClose("nn.softmax values", sm.Data, expSm)

            Dim lsm As Tensor = ND.NN.log_softmax(x, -1)
            Dim expLsm(5) As Double

            For i As Integer = 0 To 5
                expLsm(i) = std.Log(expSm(i))
            Next

            Call AssertClose("nn.log_softmax values", lsm.Data, expLsm)

            ' ---- layer_norm ----
            Dim lx As Tensor = MakeTensor(New Double() {1, 2, 3, 10, 10, 10}, 2, 3)
            Dim ln As Tensor = ND.NN.layer_norm(lx, -1, 1.0E-5, fastVariance:=False)
            Dim invStd As Double = 1.0 / std.Sqrt(2.0 / 3.0 + 1.0E-5)
            Dim expLn As Double() = {-invStd, 0.0, invStd, 0.0, 0.0, 0.0}
            Call AssertClose("nn.layer_norm values", ln.Data, expLn)

            Dim gamma As Tensor = MakeTensor(New Double() {2, 2, 2}, 3)
            Dim beta As Tensor = MakeTensor(New Double() {5, 5, 5}, 3)
            Dim lnAff As Tensor = ND.NN.layer_norm(lx, gamma, beta, -1)
            Dim expLnAff(5) As Double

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
            Dim expSw As Double() = {0.0, 1.0 / (1.0 + std.Exp(-1.0))}
            Call AssertClose("nn.swish values", sw.Data, expSw)

            Dim ge As Tensor = ND.NN.gelu(z)
            Dim expGe1 As Double = 0.5 * (1.0 + std.Tanh(std.Sqrt(2.0 / std.PI) * (1.0 + 0.044715)))
            Call AssertClose("nn.gelu values", ge.Data, New Double() {0.0, expGe1})

            Dim gluIn As Tensor = MakeTensor(New Double() {0, 0, 2, 3}, 2, 2)
            Dim gluOut As Tensor = ND.NN.glu(gluIn, 0)
            Call AssertClose("nn.glu values", gluOut.Data, New Double() {1.0, 1.5})

            Dim swigluOut As Tensor = ND.NN.swiglu(gluIn, 0)
            Dim sig0 As Double = 1.0 / (1.0 + std.Exp(0.0))
            Call AssertClose("nn.swiglu values", swigluOut.Data, New Double() {0.0, 0.0}, 1.0E-12)
            ' 用非零的 a 再验证一次
            Dim swi2 As Tensor = MakeTensor(New Double() {1.0, 1.0, 2.0, 3.0}, 2, 2)
            Dim swiOut As Tensor = ND.NN.swiglu(swi2, 0)
            Dim swish1 As Double = 1.0 / (1.0 + std.Exp(-1.0))
            Call AssertClose("nn.swiglu non-zero a", swiOut.Data, New Double() {2.0 * swish1, 3.0 * swish1})

            ' ---- one_hot ----
            Dim idx As Tensor = MakeTensor(New Double() {0, 2, 5}, 3)
            Dim oh As Tensor = ND.NN.one_hot(idx, 3, -1)
            Call AssertTrue("nn.one_hot shape [3,3]",
                            ND.NDShape.ShapeEquals(oh.Shape, New Integer() {3, 3}))
            Call AssertClose("nn.one_hot values", oh.Data,
                             New Double() {1, 0, 0, 0, 0, 1, 0, 0, 0})

            Dim oh0 As Tensor = ND.NN.one_hot(MakeTensor(New Double() {0, 2}, 2), 3, 0)
            Call AssertTrue("nn.one_hot axis=0 shape [3,2]",
                            ND.NDShape.ShapeEquals(oh0.Shape, New Integer() {3, 2}))
            Call AssertClose("nn.one_hot axis=0 values", oh0.Data,
                             New Double() {1, 0, 0, 0, 0, 1})

            ' ---- masked_mean ----
            Dim mask As Tensor = MakeTensor(New Double() {1, 0, 1}, 1, 3)
            Dim val As Tensor = MakeTensor(New Double() {1, 2, 3, 4, 5, 6}, 2, 3)
            Dim mm As Tensor = ND.NN.masked_mean(mask, val, New Integer() {1}, keepdims:=False)
            Call AssertClose("nn.masked_mean values", mm.Data, New Double() {2, 5})
        End Sub

#End Region

#Region "Double Einsum"

        Private Sub TestEinsumDouble()
            ' ---- ikc,jkc->ijc (TriangleMultiplication outgoing) ----
            Dim nI As Integer = 2, nJ As Integer = 2, nK As Integer = 3, Cn As Integer = 2
            Dim dataA((nI * nK * Cn) - 1) As Double
            Dim dataB((nJ * nK * Cn) - 1) As Double

            For i As Integer = 0 To nI - 1
                For k As Integer = 0 To nK - 1
                    For c As Integer = 0 To Cn - 1
                        dataA((i * nK + k) * Cn + c) = 1.0 + i * 2.0 + k * 0.5 + c * 0.25
                    Next
                Next
            Next

            For j As Integer = 0 To nJ - 1
                For k As Integer = 0 To nK - 1
                    For c As Integer = 0 To Cn - 1
                        dataB((j * nK + k) * Cn + c) = 0.5 + j * 1.5 + k * 0.3 + c * 0.4
                    Next
                Next
            Next

            Dim tA As Tensor = MakeTensor(dataA, nI, nK, Cn)
            Dim tB As Tensor = MakeTensor(dataB, nJ, nK, Cn)
            Dim r As Tensor = ND.Einsum.einsum("ikc,jkc->ijc", tA, tB)
            Call AssertTrue("einsum ikc,jkc->ijc shape [nI,nJ,tC]",
                            ND.NDShape.ShapeEquals(r.Shape, New Integer() {nI, nJ, Cn}))
            Dim exp((nI * nJ * Cn) - 1) As Double

            For i As Integer = 0 To nI - 1
                For j As Integer = 0 To nJ - 1
                    For c As Integer = 0 To Cn - 1
                        Dim s As Double = 0.0

                        For k As Integer = 0 To nK - 1
                            s += dataA((i * nK + k) * Cn + c) * dataB((j * nK + k) * Cn + c)
                        Next

                        exp((i * nJ + j) * Cn + c) = s
                    Next
                Next
            Next

            Call AssertClose("einsum ikc,jkc->ijc values", r.Data, exp)

            ' ---- kjc,kic->ijc (TriangleMultiplication incoming) ----
            Dim dataKJ((nK * nJ * Cn) - 1) As Double
            Dim dataKI((nK * nI * Cn) - 1) As Double

            For k As Integer = 0 To nK - 1
                For j As Integer = 0 To nJ - 1
                    For c As Integer = 0 To Cn - 1
                        dataKJ((k * nJ + j) * Cn + c) = 1.0 + k * 0.7 + j * 1.3 + c * 0.2
                    Next
                Next
            Next

            For k As Integer = 0 To nK - 1
                For i As Integer = 0 To nI - 1
                    For c As Integer = 0 To Cn - 1
                        dataKI((k * nI + i) * Cn + c) = 0.3 + k * 0.9 + i * 1.1 + c * 0.5
                    Next
                Next
            Next

            Dim r2 As Tensor = ND.Einsum.einsum("kjc,kic->ijc", MakeTensor(dataKJ, nK, nJ, Cn), MakeTensor(dataKI, nK, nI, Cn))
            Dim exp2((nI * nJ * Cn) - 1) As Double

            For i As Integer = 0 To nI - 1
                For j As Integer = 0 To nJ - 1
                    For c As Integer = 0 To Cn - 1
                        Dim s As Double = 0.0

                        For k As Integer = 0 To nK - 1
                            s += dataKJ((k * nJ + j) * Cn + c) * dataKI((k * nI + i) * Cn + c)
                        Next

                        exp2((i * nJ + j) * Cn + c) = s
                    Next
                Next
            Next

            Call AssertClose("einsum kjc,kic->ijc values", r2.Data, exp2)

            ' ---- ...qhc,...khc->...hqk (diffusion attention logits，含省略号广播) ----
            TestAttentionLogitsDouble()

            ' ---- ...hqk,...khc->...qhc (diffusion attention 加权和) ----
            TestAttentionOutputDouble()

            ' ---- hqk,bkhc->bqhc (MSAAttention 输出投影) ----
            TestMsaValueProjectionDouble()

            ' ---- abc,ade,cef->bdf (OuterProductMean) ----
            TestOuterProductMeanDouble()

            ' ---- abc,adc->bdc (OuterProductMean norm) ----
            Dim normA As Tensor = MakeTensor(New Double() {1, 0, 1, 1, 2, 3, 0, 1}, 2, 2, 2)
            Dim normB As Tensor = MakeTensor(New Double() {1, 2, 0, 3, 4, 5, 1, 1, 2, 2, 3, 4}, 2, 3, 2)
            Dim rNorm As Tensor = ND.Einsum.einsum("abc,adc->bdc", normA, normB)
            Call AssertTrue("einsum abc,adc->bdc shape [2,3,2]",
                            ND.NDShape.ShapeEquals(rNorm.Shape, New Integer() {2, 3, 2}))
            Dim expNorm(11) As Double

            For b As Integer = 0 To 1
                For d As Integer = 0 To 2
                    For c As Integer = 0 To 1
                        Dim s As Double = 0.0

                        For a As Integer = 0 To 1
                            s += normA((a * 2 + b) * 2 + c) * normB((a * 3 + d) * 2 + c)
                        Next

                        expNorm((b * 3 + d) * 2 + c) = s
                    Next
                Next
            Next

            Call AssertClose("einsum abc,adc->bdc values", rNorm.Data, expNorm)

            ' ---- ij,j->i ----
            Dim mat As Tensor = MakeTensor(New Double() {1, 2, 3, 4, 5, 6}, 2, 3)
            Dim vec As Tensor = MakeTensor(New Double() {10, 20, 30}, 3)
            Call AssertClose("einsum ij,j->i", ND.Einsum.einsum("ij,j->i", mat, vec).Data,
                             New Double() {140, 320})

            ' ---- ij->ji ----
            Call AssertClose("einsum ij->ji", ND.Einsum.einsum("ij->ji", mat).Data,
                             New Double() {1, 4, 2, 5, 3, 6})

            ' ---- 隐式输出 ij,jk ----
            Dim mat2 As Tensor = MakeTensor(New Double() {1, 2, 3, 4, 5, 6}, 3, 2)
            Dim imp As Tensor = ND.Einsum.einsum("ij,jk", mat, mat2)
            Call AssertTrue("einsum implicit output shape [2,2]",
                            ND.NDShape.ShapeEquals(imp.Shape, New Integer() {2, 2}))
            Call AssertClose("einsum implicit output values", imp.Data,
                             New Double() {22, 28, 49, 64})

            ' ---- ij,ij->i (按批量求内积) ----
            Dim rDot As Tensor = ND.Einsum.einsum("ij,ij->i", mat, mat)
            Call AssertClose("einsum ij,ij->i values", rDot.Data, New Double() {14, 77})

            ' ---- 省略号广播：tA[1,2,3] × tB[4,3,5] ----
            TestEllipsisBroadcastDouble()
        End Sub

        Private Sub TestAttentionLogitsDouble()
            Dim Bn As Integer = 2, Qn As Integer = 2, Hn As Integer = 2, Dn As Integer = 2, Kn As Integer = 3
            Dim qData((Bn * Qn * Hn * Dn) - 1) As Double
            Dim kData((Bn * Kn * Hn * Dn) - 1) As Double

            For b As Integer = 0 To Bn - 1
                For q As Integer = 0 To Qn - 1
                    For h As Integer = 0 To Hn - 1
                        For d As Integer = 0 To Dn - 1
                            qData((((b * Qn + q) * Hn + h) * Dn) + d) = 0.5 + b * 0.3 + q * 0.7 + h * 0.2 + d * 1.1
                        Next
                    Next
                Next
            Next

            For b As Integer = 0 To Bn - 1
                For k As Integer = 0 To Kn - 1
                    For h As Integer = 0 To Hn - 1
                        For d As Integer = 0 To Dn - 1
                            kData((((b * Kn + k) * Hn + h) * Dn) + d) = 0.4 + b * 0.6 + k * 0.5 + h * 0.9 + d * 0.8
                        Next
                    Next
                Next
            Next

            Dim tq As Tensor = MakeTensor(qData, Bn, Qn, Hn, Dn)
            Dim tk As Tensor = MakeTensor(kData, Bn, Kn, Hn, Dn)
            Dim logits As Tensor = ND.Einsum.einsum("...qhc,...khc->...hqk", tq, tk)
            Call AssertTrue("einsum ...qhc,...khc->...hqk shape",
                            ND.NDShape.ShapeEquals(logits.Shape, New Integer() {Bn, Hn, Qn, Kn}))
            Dim exp((Bn * Hn * Qn * Kn) - 1) As Double

            For b As Integer = 0 To Bn - 1
                For h As Integer = 0 To Hn - 1
                    For qIdx As Integer = 0 To Qn - 1
                        For kIdx As Integer = 0 To Kn - 1
                            Dim s As Double = 0.0

                            For d As Integer = 0 To Dn - 1
                                Dim qv As Double = qData((((b * Qn + qIdx) * Hn + h) * Dn) + d)
                                Dim kv As Double = kData((((b * Kn + kIdx) * Hn + h) * Dn) + d)
                                s += qv * kv
                            Next

                            exp((((b * Hn + h) * Qn + qIdx) * Kn) + kIdx) = s
                        Next
                    Next
                Next
            Next

            Call AssertClose("einsum ...qhc,...khc->...hqk values", logits.Data, exp)
        End Sub

        Private Sub TestAttentionOutputDouble()
            Dim Bn As Integer = 2, Hn As Integer = 2, Qn As Integer = 2, Kn As Integer = 3, Cn As Integer = 2
            Dim wData((Bn * Hn * Qn * Kn) - 1) As Double
            Dim vData((Bn * Kn * Hn * Cn) - 1) As Double

            For i As Integer = 0 To wData.Length - 1
                wData(i) = 0.1 + i * 0.05
            Next

            For i As Integer = 0 To vData.Length - 1
                vData(i) = 0.2 + i * 0.03
            Next

            Dim weights As Tensor = MakeTensor(wData, Bn, Hn, Qn, Kn)
            Dim v As Tensor = MakeTensor(vData, Bn, Kn, Hn, Cn)
            Dim out As Tensor = ND.Einsum.einsum("...hqk,...khc->...qhc", weights, v)
            Call AssertTrue("einsum ...hqk,...khc->...qhc shape",
                            ND.NDShape.ShapeEquals(out.Shape, New Integer() {Bn, Qn, Hn, Cn}))
            Dim exp((Bn * Qn * Hn * Cn) - 1) As Double

            For b As Integer = 0 To Bn - 1
                For q As Integer = 0 To Qn - 1
                    For h As Integer = 0 To Hn - 1
                        For c As Integer = 0 To Cn - 1
                            Dim s As Double = 0.0

                            For k As Integer = 0 To Kn - 1
                                s += wData((((b * Hn + h) * Qn + q) * Kn) + k) * vData((((b * Kn + k) * Hn + h) * Cn) + c)
                            Next

                            exp((((b * Qn + q) * Hn + h) * Cn) + c) = s
                        Next
                    Next
                Next
            Next

            Call AssertClose("einsum ...hqk,...khc->...qhc values", out.Data, exp)
        End Sub

        Private Sub TestMsaValueProjectionDouble()
            Dim Hn As Integer = 2, Qn As Integer = 2, Kn As Integer = 3, Bn As Integer = 2, Cn As Integer = 2
            Dim aData((Hn * Qn * Kn) - 1) As Double
            Dim bData((Bn * Kn * Hn * Cn) - 1) As Double

            For i As Integer = 0 To aData.Length - 1
                aData(i) = 0.3 + i * 0.07
            Next

            For i As Integer = 0 To bData.Length - 1
                bData(i) = 0.5 + i * 0.02
            Next

            Dim tA As Tensor = MakeTensor(aData, Hn, Qn, Kn)
            Dim tB As Tensor = MakeTensor(bData, Bn, Kn, Hn, Cn)
            Dim out As Tensor = ND.Einsum.einsum("hqk,bkhc->bqhc", tA, tB)
            Call AssertTrue("einsum hqk,bkhc->bqhc shape",
                            ND.NDShape.ShapeEquals(out.Shape, New Integer() {Bn, Qn, Hn, Cn}))
            Dim exp((Bn * Qn * Hn * Cn) - 1) As Double

            For b As Integer = 0 To Bn - 1
                For q As Integer = 0 To Qn - 1
                    For h As Integer = 0 To Hn - 1
                        For c As Integer = 0 To Cn - 1
                            Dim s As Double = 0.0

                            For k As Integer = 0 To Kn - 1
                                Dim av As Double = aData((h * Qn + q) * Kn + k)
                                Dim bv As Double = bData((((b * Kn + k) * Hn + h) * Cn) + c)
                                s += av * bv
                            Next

                            exp((((b * Qn + q) * Hn + h) * Cn) + c) = s
                        Next
                    Next
                Next
            Next

            Call AssertClose("einsum hqk,bkhc->bqhc values", out.Data, exp)
        End Sub

        Private Sub TestOuterProductMeanDouble()
            Dim An As Integer = 2, Bn As Integer = 2, Cn As Integer = 2
            Dim Dn As Integer = 3, En As Integer = 2, Fn As Integer = 3
            Dim aData((An * Bn * Cn) - 1) As Double
            Dim bData((An * Dn * En) - 1) As Double
            Dim cData((Cn * En * Fn) - 1) As Double

            For i As Integer = 0 To aData.Length - 1
                aData(i) = 0.2 + i * 0.05
            Next

            For i As Integer = 0 To bData.Length - 1
                bData(i) = 0.3 + i * 0.04
            Next

            For i As Integer = 0 To cData.Length - 1
                cData(i) = 0.1 + i * 0.03
            Next

            Dim tA As Tensor = MakeTensor(aData, An, Bn, Cn)
            Dim tB As Tensor = MakeTensor(bData, An, Dn, En)
            Dim tC As Tensor = MakeTensor(cData, Cn, En, Fn)
            Dim out As Tensor = ND.Einsum.einsum("abc,ade,cef->bdf", tA, tB, tC)
            Call AssertTrue("einsum abc,ade,cef->bdf shape",
                            ND.NDShape.ShapeEquals(out.Shape, New Integer() {Bn, Dn, Fn}))
            Dim exp((Bn * Dn * Fn) - 1) As Double

            For b As Integer = 0 To Bn - 1
                For d As Integer = 0 To Dn - 1
                    For f As Integer = 0 To Fn - 1
                        Dim s As Double = 0.0

                        For a As Integer = 0 To An - 1
                            For c As Integer = 0 To Cn - 1
                                For e As Integer = 0 To En - 1
                                    Dim av As Double = aData((a * Bn + b) * Cn + c)
                                    Dim bv As Double = bData((a * Dn + d) * En + e)
                                    Dim cv As Double = cData((c * En + e) * Fn + f)
                                    s += av * bv * cv
                                Next
                            Next
                        Next

                        exp((b * Dn + d) * Fn + f) = s
                    Next
                Next
            Next

            Call AssertClose("einsum abc,ade,cef->bdf values", out.Data, exp)
        End Sub

        Private Sub TestEllipsisBroadcastDouble()
            Dim aData As Double() = {1, 2, 3, 4, 5, 6}   ' [1, 2, 3]
            Dim bData(4 * 3 * 5 - 1) As Double

            For i As Integer = 0 To bData.Length - 1
                bData(i) = 0.5 + i * 0.1
            Next

            Dim tA As Tensor = MakeTensor(aData, 1, 2, 3)
            Dim tB As Tensor = MakeTensor(bData, 4, 3, 5)
            Dim out As Tensor = ND.Einsum.einsum("...ij,...jk->...ik", tA, tB)
            Call AssertTrue("einsum ellipsis broadcast shape [4,2,5]",
                            ND.NDShape.ShapeEquals(out.Shape, New Integer() {4, 2, 5}))
            Dim exp((4 * 2 * 5) - 1) As Double

            For b As Integer = 0 To 3
                For i As Integer = 0 To 1
                    For k As Integer = 0 To 4
                        Dim s As Double = 0.0

                        For j As Integer = 0 To 2
                            Dim av As Double = aData((0 * 2 + i) * 3 + j)
                            Dim bv As Double = bData((b * 3 + j) * 5 + k)
                            s += av * bv
                        Next

                        exp((b * 2 + i) * 5 + k) = s
                    Next
                Next
            Next

            Call AssertClose("einsum ellipsis broadcast values", out.Data, exp)
        End Sub

#End Region

#Region "Single 算子"

        Private Sub TestOpsSingle()
            ' ---- transpose / swapaxes ----
            Dim t3 As TensorF = MakeTensorF(SeqData(24), 2, 3, 4)
            Dim tr As TensorF = ND.OpsF.transpose(t3, New Integer() {1, 0, 2})
            Call AssertTrue("opsf.transpose shape [3,2,4]",
                            ND.NDShape.ShapeEquals(tr.Shape, New Integer() {3, 2, 4}))
            Dim expT(23) As Double

            For j As Integer = 0 To 2
                For i As Integer = 0 To 1
                    For k As Integer = 0 To 3
                        expT(j * 8 + i * 4 + k) = CDbl(t3.Data((i * 3 + j) * 4 + k))
                    Next
                Next
            Next

            Dim trD(tr.Length - 1) As Double

            For i As Integer = 0 To tr.Length - 1
                trD(i) = CDbl(tr.Data(i))
            Next

            Call AssertClose("opsf.transpose values", trD, expT, TolF)

            Dim m As TensorF = MakeTensorF(SeqData(6), 2, 3)
            Dim mt As TensorF = ND.OpsF.swapaxes(m, 0, 1)
            Call AssertTrue("opsf.swapaxes shape [3,2]",
                            ND.NDShape.ShapeEquals(mt.Shape, New Integer() {3, 2}))

            ' ---- broadcast add / where ----
            Dim a As TensorF = MakeTensorF(SeqData(8), 2, 1, 4)
            Dim b As TensorF = MakeTensorF(New Double() {10, 20, 30}, 3, 1)
            Dim c As TensorF = ND.OpsF.add(a, b)
            Dim expC(23) As Double

            For x As Integer = 0 To 1
                For i As Integer = 0 To 2
                    For k As Integer = 0 To 3
                        expC(x * 12 + i * 4 + k) = a.Data(x * 4 + k) + b.Data(i)
                    Next
                Next
            Next

            Dim cD(23) As Double

            For i As Integer = 0 To 23
                cD(i) = CDbl(c.Data(i))
            Next

            Call AssertClose("opsf.add broadcast values", cD, expC, TolF)

            Dim cond As TensorF = MakeTensorF(New Double() {1, 0}, 2, 1)
            Dim w As TensorF = ND.OpsF.where(cond, MakeTensorF(New Double() {5, 6, 7}, 3),
                                             MakeTensorF(New Double() {-1, -2, -3}, 3))
            Dim wD(5) As Double

            For i As Integer = 0 To 5
                wD(i) = CDbl(w.Data(i))
            Next

            Call AssertClose("opsf.where broadcast", wD, New Double() {5, 6, 7, -1, -2, -3}, TolF)

            ' ---- tile / pad / split / concat ----
            Dim ti As TensorF = MakeTensorF(New Double() {1, 2, 3, 4}, 2, 2)
            Dim tiled As TensorF = ND.OpsF.tile(ti, New Integer() {2, 3})
            Call AssertTrue("opsf.tile shape [4,6]",
                            ND.NDShape.ShapeEquals(tiled.Shape, New Integer() {4, 6}))

            Dim p As TensorF = MakeTensorF(SeqData(6), 2, 3)
            Dim padded As TensorF = ND.OpsF.pad(p, New Integer() {1, 0}, New Integer() {0, 2}, CSng(-1.0))
            Dim expPad As Double() = { _
                -1, -1, -1, -1, -1,
                0, 1, 2, -1, -1,
                3, 4, 5, -1, -1
            }
            Dim padD(14) As Double

            For i As Integer = 0 To 14
                padD(i) = CDbl(padded.Data(i))
            Next

            Call AssertClose("opsf.pad values", padD, expPad, TolF)

            Dim parts As TensorF() = ND.OpsF.split(p, 3, 1)
            Call AssertTrue("opsf.split count", parts.Length = 3)
            Dim merged As TensorF = ND.OpsF.concatenate(parts, 1)
            Dim mergedD(5) As Double

            For i As Integer = 0 To 5
                mergedD(i) = CDbl(merged.Data(i))
            Next

            Call AssertClose("opsf.concatenate round-trip", mergedD, SeqData(6), TolF)

            ' ---- take / take_along_axis / scatter ----
            Dim taken As TensorF = ND.OpsF.take(p, New Integer() {2, 0}, 1)
            Dim takenD(3) As Double

            For i As Integer = 0 To 3
                takenD(i) = CDbl(taken.Data(i))
            Next

            Call AssertClose("opsf.take axis=1", takenD, New Double() {2, 0, 5, 3}, TolF)

            Dim idx As TensorF = MakeTensorF(New Double() {2, 1, 0, 0, 2, 1}, 2, 3)
            Dim tal As TensorF = ND.OpsF.take_along_axis(p, idx, 1)
            Dim talD(5) As Double

            For i As Integer = 0 To 5
                talD(i) = CDbl(tal.Data(i))
            Next

            Call AssertClose("opsf.take_along_axis", talD, New Double() {2, 1, 0, 3, 5, 4}, TolF)

            Dim zeros As TensorF = TensorF.Zeros(New Integer() {3, 4})
            Dim scattered As TensorF = ND.OpsF.scatter_set2d(zeros, New Integer() {0, 2}, New Integer() {1, 3}, 1.0F)
            Call AssertTrue("opsf.scatter_set2d value", scattered.Data(1) = 1.0F AndAlso scattered.Data(11) = 1.0F)
            Call AssertTrue("opsf.scatter_set2d leaves input unchanged", zeros.Data(1) = 0.0F)

            ' ---- reductions ----
            Dim r3 As TensorF = MakeTensorF(SeqData(24), 2, 3, 4)
            Dim sLast As TensorF = ND.OpsF.sum(r3, -1)
            Dim expSum(5) As Double

            For x As Integer = 0 To 1
                For y As Integer = 0 To 2
                    expSum(x * 3 + y) = x * 48 + y * 16 + 6
                Next
            Next

            Dim sD(5) As Double

            For i As Integer = 0 To 5
                sD(i) = CDbl(sLast.Data(i))
            Next

            Call AssertClose("opsf.sum axis=-1 values", sD, expSum, TolF)

            Dim mean0 As TensorF = ND.OpsF.mean(r3, 0)
            Dim expMean(11) As Double

            For y As Integer = 0 To 2
                For k As Integer = 0 To 3
                    expMean(y * 4 + k) = 6.0 + y * 4 + k
                Next
            Next

            Dim mD(11) As Double

            For i As Integer = 0 To 11
                mD(i) = CDbl(mean0.Data(i))
            Next

            Call AssertClose("opsf.mean axis=0 values", mD, expMean, TolF)

            Dim argM As TensorF = ND.OpsF.argmax(r3, 2)
            Dim isThree As Boolean = True

            For i As Integer = 0 To 5
                If argM.Data(i) <> 3.0F Then isThree = False
            Next

            Call AssertTrue("opsf.argmax axis=2 values", isThree)

            Dim small As TensorF = MakeTensorF(New Double() {1, 2, 3, 4, 5, 6}, 2, 3)
            Dim cum As TensorF = ND.OpsF.cumsum(small, 1)
            Dim cumD(5) As Double

            For i As Integer = 0 To 5
                cumD(i) = CDbl(cum.Data(i))
            Next

            Call AssertClose("opsf.cumsum axis=1", cumD, New Double() {1, 3, 6, 4, 9, 15}, TolF)

            Dim vv As TensorF = MakeTensorF(New Double() {3, 1, 2}, 3)
            Dim args As TensorF = ND.OpsF.argsort(vv, 0)
            Call AssertClose("opsf.argsort",
                             New Double() {CDbl(args.Data(0)), CDbl(args.Data(1)), CDbl(args.Data(2))},
                             New Double() {1, 2, 0}, TolF)

            Dim ca As TensorF = MakeTensorF(New Double() {1, 0, 0, 0, 1, 0}, 2, 3)
            Dim cb As TensorF = MakeTensorF(New Double() {0, 0, 1}, 3)
            Dim cr As TensorF = ND.OpsF.cross(ca, cb)
            Dim crD(5) As Double

            For i As Integer = 0 To 5
                crD(i) = CDbl(cr.Data(i))
            Next

            Call AssertClose("opsf.cross values", crD, New Double() {0, -1, 0, 1, 0, 0}, TolF)

            ' ---- reshape / expand / broadcast_to ----
            Dim rs As TensorF = ND.OpsF.reshape(p, -1)
            Call AssertTrue("opsf.reshape -1 shape [6]",
                            ND.NDShape.ShapeEquals(rs.Shape, New Integer() {6}))
            Dim bt As TensorF = ND.OpsF.broadcast_to(MakeTensorF(New Double() {1, 2}, 1, 2), New Integer() {3, 2})
            Dim btD(5) As Double

            For i As Integer = 0 To 5
                btD(i) = CDbl(bt.Data(i))
            Next

            Call AssertClose("opsf.broadcast_to values", btD, New Double() {1, 2, 1, 2, 1, 2}, TolF)

            Dim vec34 As TensorF = MakeTensorF(New Double() {3, 4}, 2)
            Dim nrm As TensorF = ND.OpsF.norm(vec34)
            Call AssertClose("opsf.norm vector", New Double() {CDbl(nrm.Data(0))}, New Double() {5.0}, TolF)
        End Sub

#End Region

#Region "Single NN"

        Private Sub TestNNSingle()
            Dim x As TensorF = MakeTensorF(New Double() {1, 2, 3, 1, 1, 1}, 2, 3)
            Dim sm As TensorF = ND.NNF.softmax(x, -1)
            Dim denom0 As Double = std.Exp(1) + std.Exp(2) + std.Exp(3)
            Dim expSm As Double() = { _
                std.Exp(1) / denom0, std.Exp(2) / denom0, std.Exp(3) / denom0,
                1.0 / 3.0, 1.0 / 3.0, 1.0 / 3.0
            }
            Dim smD(5) As Double

            For i As Integer = 0 To 5
                smD(i) = CDbl(sm.Data(i))
            Next

            Call AssertClose("nnf.softmax values", smD, expSm, TolF)

            Dim lsm As TensorF = ND.NNF.log_softmax(x, -1)
            Dim lsmD(5) As Double

            For i As Integer = 0 To 5
                lsmD(i) = CDbl(lsm.Data(i))
            Next

            Dim expLsm(5) As Double

            For i As Integer = 0 To 5
                expLsm(i) = std.Log(expSm(i))
            Next

            Call AssertClose("nnf.log_softmax values", lsmD, expLsm, TolF)

            Dim lx As TensorF = MakeTensorF(New Double() {1, 2, 3, 10, 10, 10}, 2, 3)
            Dim ln As TensorF = ND.NNF.layer_norm(lx, -1, 1.0E-5, fastVariance:=False)
            Dim invStd As Double = 1.0 / std.Sqrt(2.0 / 3.0 + 1.0E-5)
            Dim lnD(5) As Double

            For i As Integer = 0 To 5
                lnD(i) = CDbl(ln.Data(i))
            Next

            Call AssertClose("nnf.layer_norm values", lnD,
                             New Double() {-invStd, 0, invStd, 0, 0, 0}, TolF)

            Dim gamma As TensorF = MakeTensorF(New Double() {2, 2, 2}, 3)
            Dim beta As TensorF = MakeTensorF(New Double() {5, 5, 5}, 3)
            Dim lnAff As TensorF = ND.NNF.layer_norm(lx, gamma, beta, -1)
            Dim lnAffD(5) As Double

            For i As Integer = 0 To 5
                lnAffD(i) = CDbl(lnAff.Data(i))
            Next

            Dim expAff(5) As Double

            For i As Integer = 0 To 5
                expAff(i) = lnD(i) * 2.0 + 5.0
            Next

            Call AssertClose("nnf.layer_norm affine", lnAffD, expAff, TolF)

            Dim sw As TensorF = ND.NNF.swish(MakeTensorF(New Double() {0, 1}, 2))
            Dim expSw As Double() = {0.0, 1.0 / (1.0 + std.Exp(-1.0))}
            Call AssertClose("nnf.swish values",
                             New Double() {CDbl(sw.Data(0)), CDbl(sw.Data(1))}, expSw, TolF)

            Dim ge As TensorF = ND.NNF.gelu(MakeTensorF(New Double() {0, 1}, 2))
            Dim expGe1 As Double = 0.5 * (1.0 + std.Tanh(std.Sqrt(2.0 / std.PI) * (1.0 + 0.044715)))
            Call AssertClose("nnf.gelu values",
                             New Double() {CDbl(ge.Data(0)), CDbl(ge.Data(1))},
                             New Double() {0.0, expGe1}, TolF)

            Dim swi2 As TensorF = MakeTensorF(New Double() {1.0, 1.0, 2.0, 3.0}, 2, 2)
            Dim swiOut As TensorF = ND.NNF.swiglu(swi2, 0)
            Dim swish1 As Double = 1.0 / (1.0 + std.Exp(-1.0))
            Call AssertClose("nnf.swiglu values",
                             New Double() {CDbl(swiOut.Data(0)), CDbl(swiOut.Data(1))},
                             New Double() {2.0 * swish1, 3.0 * swish1}, TolF)

            Dim idx As TensorF = MakeTensorF(New Double() {0, 2, 5}, 3)
            Dim oh As TensorF = ND.NNF.one_hot(idx, 3, -1)
            Dim ohD(8) As Double

            For i As Integer = 0 To 8
                ohD(i) = CDbl(oh.Data(i))
            Next

            Call AssertClose("nnf.one_hot values", ohD,
                             New Double() {1, 0, 0, 0, 0, 1, 0, 0, 0}, TolF)

            Dim mask As TensorF = MakeTensorF(New Double() {1, 0, 1}, 1, 3)
            Dim val As TensorF = MakeTensorF(New Double() {1, 2, 3, 4, 5, 6}, 2, 3)
            Dim mm As TensorF = ND.NNF.masked_mean(mask, val, New Integer() {1})
            Call AssertClose("nnf.masked_mean values",
                             New Double() {CDbl(mm.Data(0)), CDbl(mm.Data(1))},
                             New Double() {2, 5}, TolF)
        End Sub

#End Region

#Region "Single Einsum"

        Private Sub TestEinsumSingle()
            ' ---- ikc,jkc->ijc ----
            Dim nI As Integer = 2, nJ As Integer = 2, nK As Integer = 3, Cn As Integer = 2
            Dim dataA((nI * nK * Cn) - 1) As Double
            Dim dataB((nJ * nK * Cn) - 1) As Double

            For i As Integer = 0 To nI - 1
                For k As Integer = 0 To nK - 1
                    For c As Integer = 0 To Cn - 1
                        dataA((i * nK + k) * Cn + c) = 1.0 + i * 2.0 + k * 0.5 + c * 0.25
                    Next
                Next
            Next

            For j As Integer = 0 To nJ - 1
                For k As Integer = 0 To nK - 1
                    For c As Integer = 0 To Cn - 1
                        dataB((j * nK + k) * Cn + c) = 0.5 + j * 1.5 + k * 0.3 + c * 0.4
                    Next
                Next
            Next

            Dim r As TensorF = ND.EinsumF.einsum("ikc,jkc->ijc",
                                                MakeTensorF(dataA, nI, nK, Cn),
                                                MakeTensorF(dataB, nJ, nK, Cn))
            Call AssertTrue("einsumf ikc,jkc->ijc shape",
                            ND.NDShape.ShapeEquals(r.Shape, New Integer() {nI, nJ, Cn}))
            Dim exp((nI * nJ * Cn) - 1) As Double

            For i As Integer = 0 To nI - 1
                For j As Integer = 0 To nJ - 1
                    For c As Integer = 0 To Cn - 1
                        Dim s As Double = 0.0

                        For k As Integer = 0 To nK - 1
                            s += dataA((i * nK + k) * Cn + c) * dataB((j * nK + k) * Cn + c)
                        Next

                        exp((i * nJ + j) * Cn + c) = s
                    Next
                Next
            Next

            Dim rD(r.Length - 1) As Double

            For i As Integer = 0 To r.Length - 1
                rD(i) = CDbl(r.Data(i))
            Next

            Call AssertClose("einsumf ikc,jkc->ijc values", rD, exp, TolF)

            ' ---- attention logits: ...qhc,...khc->...hqk ----
            Dim Bn As Integer = 2, Qn As Integer = 2, Hn As Integer = 2, Dn As Integer = 2, Kn As Integer = 3
            Dim qData((Bn * Qn * Hn * Dn) - 1) As Double
            Dim kData((Bn * Kn * Hn * Dn) - 1) As Double
            Dim expLogits((Bn * Hn * Qn * Kn) - 1) As Double

            For b As Integer = 0 To Bn - 1
                For q As Integer = 0 To Qn - 1
                    For h As Integer = 0 To Hn - 1
                        For d As Integer = 0 To Dn - 1
                            qData((((b * Qn + q) * Hn + h) * Dn) + d) = 0.5 + b * 0.3 + q * 0.7 + h * 0.2 + d * 1.1
                        Next
                    Next
                Next
            Next

            For b As Integer = 0 To Bn - 1
                For k As Integer = 0 To Kn - 1
                    For h As Integer = 0 To Hn - 1
                        For d As Integer = 0 To Dn - 1
                            kData((((b * Kn + k) * Hn + h) * Dn) + d) = 0.4 + b * 0.6 + k * 0.5 + h * 0.9 + d * 0.8
                        Next
                    Next
                Next
            Next

            For b As Integer = 0 To Bn - 1
                For h As Integer = 0 To Hn - 1
                    For q As Integer = 0 To Qn - 1
                        For k As Integer = 0 To Kn - 1
                            Dim s As Double = 0.0

                            For d As Integer = 0 To Dn - 1
                                s += qData((((b * Qn + q) * Hn + h) * Dn) + d) * kData((((b * Kn + k) * Hn + h) * Dn) + d)
                            Next

                            expLogits((((b * Hn + h) * Qn + q) * Kn) + k) = s
                        Next
                    Next
                Next
            Next

            Dim logits As TensorF = ND.EinsumF.einsum("...qhc,...khc->...hqk",
                                                     MakeTensorF(qData, Bn, Qn, Hn, Dn),
                                                     MakeTensorF(kData, Bn, Kn, Hn, Dn))
            Call AssertTrue("einsumf ...qhc,...khc->...hqk shape",
                            ND.NDShape.ShapeEquals(logits.Shape, New Integer() {Bn, Hn, Qn, Kn}))
            Dim logitsD(logits.Length - 1) As Double

            For i As Integer = 0 To logits.Length - 1
                logitsD(i) = CDbl(logits.Data(i))
            Next

            Call AssertClose("einsumf ...qhc,...khc->...hqk values", logitsD, expLogits, TolF)

            ' ---- 3-operand OuterProductMean ----
            Dim An As Integer = 2, Bn2 As Integer = 2, Cn2 As Integer = 2
            Dim D2 As Integer = 3, E2 As Integer = 2, F2 As Integer = 3
            Dim aData((An * Bn2 * Cn2) - 1) As Double
            Dim bData((An * D2 * E2) - 1) As Double
            Dim cData((Cn2 * E2 * F2) - 1) As Double

            For i As Integer = 0 To aData.Length - 1
                aData(i) = 0.2 + i * 0.05
            Next

            For i As Integer = 0 To bData.Length - 1
                bData(i) = 0.3 + i * 0.04
            Next

            For i As Integer = 0 To cData.Length - 1
                cData(i) = 0.1 + i * 0.03
            Next

            Dim out3 As TensorF = ND.EinsumF.einsum("abc,ade,cef->bdf",
                                                   MakeTensorF(aData, An, Bn2, Cn2),
                                                   MakeTensorF(bData, An, D2, E2),
                                                   MakeTensorF(cData, Cn2, E2, F2))
            Call AssertTrue("einsumf abc,ade,cef->bdf shape",
                            ND.NDShape.ShapeEquals(out3.Shape, New Integer() {Bn2, D2, F2}))
            Dim exp3((Bn2 * D2 * F2) - 1) As Double

            For b As Integer = 0 To Bn2 - 1
                For d As Integer = 0 To D2 - 1
                    For f As Integer = 0 To F2 - 1
                        Dim s As Double = 0.0

                        For a As Integer = 0 To An - 1
                            For c As Integer = 0 To Cn2 - 1
                                For e As Integer = 0 To E2 - 1
                                    s += aData((a * Bn2 + b) * Cn2 + c) *
                                         bData((a * D2 + d) * E2 + e) *
                                         cData((c * E2 + e) * F2 + f)
                                Next
                            Next
                        Next

                        exp3((b * D2 + d) * F2 + f) = s
                    Next
                Next
            Next

            Dim out3D(out3.Length - 1) As Double

            For i As Integer = 0 To out3.Length - 1
                out3D(i) = CDbl(out3.Data(i))
            Next

            Call AssertClose("einsumf abc,ade,cef->bdf values", out3D, exp3, TolF)
        End Sub

#End Region

#Region "错误处理"

        Private Sub TestErrors()
            Dim threw As Boolean = False

            Try
                Call ND.Einsum.einsum("ik,jk->ij", MakeTensor(SeqData(6), 2, 3), MakeTensor(SeqData(8), 4, 2))
            Catch ex As ArgumentException
                threw = True
            End Try

            Call AssertTrue("einsum invalid label dims throws", threw)

            threw = False

            Try
                Call ND.Einsum.einsum("ii->i", MakeTensor(SeqData(4), 2, 2))
            Catch ex As ArgumentException
                threw = True
            End Try

            Call AssertTrue("einsum repeated label in operand throws", threw)

            threw = False

            Try
                Call ND.Einsum.einsum("ij->k", MakeTensor(SeqData(4), 2, 2))
            Catch ex As ArgumentException
                threw = True
            End Try

            Call AssertTrue("einsum unknown output label throws", threw)

            threw = False

            Try
                Call ND.Ops.transpose(MakeTensor(SeqData(6), 2, 3), New Integer() {0, 0})
            Catch ex As ArgumentException
                threw = True
            End Try

            Call AssertTrue("ops.transpose duplicate axis throws", threw)

            threw = False

            Try
                Call ND.Ops.take(MakeTensor(SeqData(6), 2, 3), New Integer() {5}, 1)
            Catch ex As ArgumentOutOfRangeException
                threw = True
            End Try

            Call AssertTrue("ops.take out-of-range index throws", threw)

            threw = False

            Try
                Call ND.NN.swiglu(MakeTensor(SeqData(5), 1, 5), 1)
            Catch ex As ArgumentException
                threw = True
            End Try

            Call AssertTrue("nn.swiglu odd axis size throws", threw)
        End Sub

#End Region

    End Module

End Namespace
