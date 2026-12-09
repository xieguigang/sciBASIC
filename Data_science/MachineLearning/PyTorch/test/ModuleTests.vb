Imports System.IO
Imports Microsoft.VisualBasic.ApplicationServices.Debugging
Imports Microsoft.VisualBasic.MachineLearning.PyTorch
Imports Microsoft.VisualBasic.MachineLearning.PyTorch.autograd
Imports Microsoft.VisualBasic.MachineLearning.PyTorch.nn
Imports Microsoft.VisualBasic.MachineLearning.PyTorch.PT
Imports Microsoft.VisualBasic.MachineLearning.TensorFlow
Imports std = System.Math

Namespace Tests

    ''' <summary>模块命名、<c>state_dict</c> 装载、Dropout 模式与梯度累加。</summary>
    Public Module ModuleTests

        Public Sub Run()
            Call Console.WriteLine("== nn.Module 与 state_dict")

            Call TestNaming()
            Call TestLoadStateDict()
            Call TestDropoutModes()
            Call TestGradientAccumulation()
        End Sub

        Friend Function BuildModel() As Sequential
            Call Torch.ManualSeed(2026)

            Return New Sequential(New Linear(4, 8), New ReLU(), New Linear(8, 2))
        End Function

        Private Sub TestNaming()
            Try
                Dim model As Sequential = BuildModel()
                Dim names As String() = model.NamedParameters().Select(Function(p) p.Name).ToArray()
                Dim shapes As String() = model.NamedParameters().Select(Function(p) Fixtures.ShapeText(p.Value.Shape)).ToArray()
                Dim state As PtStateDict = model.StateDict()

                Call DebugAudit.AreEqual("0.weight,0.bias,2.weight,2.bias", String.Join(",", names),
                                         "参数命名应当与 torch 的 nn.Sequential 一致")
                Call DebugAudit.AreEqual("8,4|8|2,8|2", String.Join("|", shapes),
                                         "参数形状应当与 torch 一致（Linear.weight 为 [out, in]）")
                Call DebugAudit.AreEqual(4, state.Count, "state_dict 应当包含 4 个张量")
                Call DebugAudit.AreEqual(PtElementType.Float32, state.ElementTypes("0.weight"),
                                         "参数默认按 float32 落盘")
                Call DebugAudit.Test(state("0.weight").IsVariable, "可训练参数应当带 requires_grad 标记")

                Dim batch As Variable = model.Forward(Fixtures.MakeVariable({5, 4}, 51, requiresGrad:=False))
                Dim vector As Variable = model.Forward(Fixtures.MakeVariable({4}, 52, requiresGrad:=False))

                Call DebugAudit.AreEqual("5,2", Fixtures.ShapeText(batch.Shape), "批量输入应当得到 [batch, out]")
                Call DebugAudit.AreEqual("2", Fixtures.ShapeText(vector.Shape), "一维输入应当得到 [out]")

                Call DebugAudit.Mark("[module] naming", String.Join(",", names))
                Call Console.WriteLine($"  [ok] 参数命名 / 形状 / 前向")
            Catch ex As Exception
                Call DebugAudit.Test(False, $"模块命名测试异常 {ex.GetType().Name}: {ex.Message}")
                Call Console.WriteLine($"  [fail] {ex.Message}")
            End Try
        End Sub

        Private Sub TestLoadStateDict()
            Try
                Dim model As Sequential = BuildModel()
                Dim state As PtStateDict = model.StateDict()
                Dim snapshot As New PtStateDict()

                ' state_dict 与参数共享存储，先做一份深拷贝作为期望值
                For Each entry As PtTensorEntry In state.Entries
                    Call snapshot.Add(entry.Name, New Tensor(entry.Value.Data, entry.Value.Shape),
                                      entry.ElementType, entry.RequiresGrad)
                Next

                Dim expected As Double() = CType(state("2.bias").Data.Clone(), Double())
                Dim target As Parameter = model.NamedParameters().
                    First(Function(p) p.Name = "2.bias").Value

                Call Array.Fill(target.Data.Data, 0.0)
                Call target.Data.MarkHostModified()

                Dim report As PtLoadReport = model.LoadStateDict(snapshot)

                Call DebugAudit.Test(report.IsPerfectMatch, "完整 state_dict 装载后应当完全匹配")
                Call DebugAudit.AreEqual(4, report.LoadedCount, "应当装载 4 个张量")
                Call DebugAudit.AreEqual(0.0, Fixtures.MaxAbsDifference(expected, target.Data.Data),
                                         "装载后参数数值应当恢复")

                ' strict = False：缺失键只记录，不抛异常
                Dim partialState As PtStateDict = model.StateDict()

                Call partialState.Remove("2.bias")

                Dim relaxed As PtLoadReport = model.LoadStateDict(partialState, strict:=False)

                Call DebugAudit.AreEqual("2.bias", String.Join(",", relaxed.MissingKeys),
                                         "缺失键应当被记录到报告中")
                Call DebugAudit.Test(Not relaxed.IsPerfectMatch, "缺失键时不应报告完全匹配")
                Call DebugAudit.AreEqual(3, relaxed.LoadedCount, "其余 3 个张量仍应装载")

                ' strict = True：缺失键必须抛异常
                Dim missingThrown As Boolean = False

                Try
                    Call model.LoadStateDict(partialState, strict:=True)
                Catch ex As InvalidDataException
                    missingThrown = True
                End Try

                Call DebugAudit.Test(missingThrown, "strict 模式下缺失键应当抛出 InvalidDataException")

                ' 形状不匹配：无论 strict 与否都必须报错
                Dim mismatched As New PtStateDict()

                For Each item As NamedParameter In model.NamedParameters()
                    Dim shape As Integer() = item.Value.Shape

                    If item.Name = "0.weight" Then
                        shape = {8, 5}
                    End If

                    Call mismatched.Add(item.Name, Tensor.Zeros(shape), PtElementType.Float32, True)
                Next

                Dim shapeThrown As Boolean = False

                Try
                    Call model.LoadStateDict(mismatched, strict:=False)
                Catch ex As InvalidDataException
                    shapeThrown = True
                End Try

                Call DebugAudit.Test(shapeThrown, "形状不匹配应当抛出 InvalidDataException")

                Call DebugAudit.Mark("[module] load_state_dict", relaxed.ToString())
                Call Console.WriteLine($"  [ok] load_state_dict（strict / 非 strict / 形状校验）")
            Catch ex As Exception
                Call DebugAudit.Test(False, $"state_dict 装载测试异常 {ex.GetType().Name}: {ex.Message}")
                Call Console.WriteLine($"  [fail] {ex.Message}")
            End Try
        End Sub

        Private Sub TestDropoutModes()
            Try
                Call Torch.ManualSeed(7)

                Dim dropout As New Dropout(0.5)
                Dim x As Variable = Fixtures.MakeVariable({20, 10}, 53, requiresGrad:=False)

                Call dropout.Eval()

                Dim evalA As Double() = dropout.Forward(x).Data.Data
                Dim evalB As Double() = dropout.Forward(x).Data.Data

                Call DebugAudit.AreEqual(0.0, Fixtures.MaxAbsDifference(evalA, evalB),
                                         "推理模式下 Dropout 应当原样返回（两次结果相同）")
                Call DebugAudit.AreEqual(0.0, Fixtures.MaxAbsDifference(evalA, x.Data.Data),
                                         "推理模式下不应修改数值")

                Call dropout.Train()

                Dim trained As Double() = dropout.Forward(x).Data.Data
                Dim zeros As Integer = trained.Count(Function(value) value = 0.0)
                Dim kept As Double() = trained.Where(Function(value) value <> 0.0).ToArray()

                Call DebugAudit.Test(zeros > 0, "训练模式下 Dropout 应当把部分元素置零")
                Call DebugAudit.Test(zeros < trained.Length, "训练模式下不应把所有元素置零")
                Call DebugAudit.Test(kept.All(Function(value) std.Abs(value) <= 2.0 + 1.0E-09),
                                     "保留的元素应当按 1/(1-p) 放大")

                Call Console.WriteLine($"  [ok] Dropout（置零 {zeros}/{trained.Length}）")
            Catch ex As Exception
                Call DebugAudit.Test(False, $"Dropout 测试异常 {ex.GetType().Name}: {ex.Message}")
                Call Console.WriteLine($"  [fail] {ex.Message}")
            End Try
        End Sub

        Private Sub TestGradientAccumulation()
            Try
                Dim model As Sequential = BuildModel()
                Dim x As Variable = Fixtures.MakeVariable({4, 4}, 54, requiresGrad:=False)
                Dim labels As Integer() = {0, 1, 0, 1}
                Dim criterion As New CrossEntropyLoss()
                Dim head As Parameter = model.NamedParameters().First().Value

                Dim first As Variable = criterion.Compute(model.Forward(x), labels)
                Call first.Backward()

                Dim once As Double() = CType(head.Gradient.Data.Clone(), Double())

                Dim second As Variable = criterion.Compute(model.Forward(x), labels)
                Call second.Backward()

                Dim twice As Double() = head.Gradient.Data
                Dim doubled(once.Length - 1) As Double

                For i As Integer = 0 To once.Length - 1
                    doubled(i) = once(i) * 2.0
                Next

                Call DebugAudit.Test(Fixtures.MaxAbsDifference(doubled, twice) < 1.0E-09,
                                     "未调用 ZeroGrad 时梯度应当累加")

                Call model.ZeroGrad()

                Call DebugAudit.Test(Not head.HasGradient, "ZeroGrad 应当清空参数梯度")
                Call DebugAudit.Test(model.Parameters().All(Function(p) Not p.HasGradient),
                                     "ZeroGrad 应当清空全部参数梯度")

                Call Console.WriteLine("  [ok] 梯度累加 / ZeroGrad")
            Catch ex As Exception
                Call DebugAudit.Test(False, $"梯度累加测试异常 {ex.GetType().Name}: {ex.Message}")
                Call Console.WriteLine($"  [fail] {ex.Message}")
            End Try
        End Sub

    End Module

End Namespace
