Imports System.IO
Imports Microsoft.VisualBasic.ApplicationServices.Debugging
Imports Microsoft.VisualBasic.MachineLearning.PyTorch
Imports Microsoft.VisualBasic.MachineLearning.PyTorch.autograd
Imports Microsoft.VisualBasic.MachineLearning.PyTorch.nn
Imports Microsoft.VisualBasic.MachineLearning.PyTorch.PT
Imports std = System.Math

Namespace Tests

    ''' <summary><c>state_dict</c> 与 PyTorch <c>.pt</c> 归档的互操作。</summary>
    Public Module InteropTests

        Private Const KcatNetHome As String = "C:\Users\Administrator\Downloads\KcatNet-main\KcatNet-main"

        Public Sub Run()
            Call Console.WriteLine("== .pt 互操作")

            Call TestModuleRoundtrip()
            Call TestExternalArchive()
        End Sub

        Private Sub TestModuleRoundtrip()
            Dim path As String = IO.Path.Combine(
                IO.Path.GetTempPath(), $"pytorch_api_{Guid.NewGuid():N}.pt")

            Try
                Dim model As Sequential = ModuleTests.BuildModel()

                Call model.Save(path)

                Dim info As PtArchiveInfo = PtFile.ReadInfo(path)

                Call DebugAudit.AreEqual(PtFile.SerializationVersion, info.Version,
                                         "归档版本应当为 3")
                Call DebugAudit.AreEqual(4, info.StorageCount, "应当写出 4 个存储块")

                Dim reloaded As PtStateDict = PtFile.LoadStateDict(path)
                Dim expected As PtStateDict = model.StateDict()

                Call DebugAudit.AreEqual(4, reloaded.Count, "读回的张量个数应当一致")

                For Each name As String In expected.Names
                    Dim diff As Double = Fixtures.MaxAbsDifference(expected(name).Data, reloaded(name).Data)

                    Call DebugAudit.AreEqual(expected(name).Length, reloaded(name).Length,
                                             $"'{name}' 的元素个数应当一致")
                    Call DebugAudit.Test(diff <= 1.0E-06,
                                         $"'{name}' 的数值往返误差应当小于 float32 精度（max|Δ| = {diff:E3}）")
                Next

                ' 另一个模型实例读同一个归档
                Dim fresh As Sequential = ModuleTests.BuildModel()
                Dim report As PtLoadReport = fresh.LoadStateDict(reloaded)

                Call DebugAudit.Test(report.IsPerfectMatch, "新模型装载归档后应当完全匹配")
                Call DebugAudit.AreEqual(0.0,
                    Fixtures.MaxAbsDifference(
                        fresh.StateDict()("2.weight").Data,
                        reloaded("2.weight").Data),
                    "装载后权重数值应当与归档一致")

                Call DebugAudit.Mark("[interop] roundtrip", info.ToString())
                Call Console.WriteLine($"  [ok] state_dict → .pt → state_dict（{info.StorageCount} 个存储块）")

            Catch ex As Exception
                Call DebugAudit.Test(False, $"归档往返测试异常 {ex.GetType().Name}: {ex.Message}")
                Call Console.WriteLine($"  [fail] {ex.Message}")
            Finally
                If File.Exists(path) Then
                    Call File.Delete(path)
                End If
            End Try
        End Sub

        ''' <summary>
        ''' 用 KcatNet 的真实归档验证"外部 <c>.pt</c> 权重 → 同名参数"的流程；
        ''' 文件不存在时跳过（不计失败）。
        ''' </summary>
        Private Sub TestExternalArchive()
            Dim path As String = IO.Path.Combine(KcatNetHome, "RESULT", "model_KcatNet.pt")

            If Not File.Exists(path) Then
                Call Console.WriteLine($"  [skip] 外部归档不存在：{path}")
                Return
            End If

            Try
                Dim state As PtStateDict = PtFile.LoadStateDict(path)
                Dim weight As PT.PtTensorEntry = state.Entries.First(Function(e) e.Value.Rank = 2)

                Dim layer As New Linear(weight.Value.Shape(1), weight.Value.Shape(0), useBias:=False)
                Dim subset As New PtStateDict()

                Call subset.Add("weight", weight.Value, weight.ElementType, weight.RequiresGrad)

                Dim report As PtLoadReport = layer.LoadStateDict(subset)

                Call DebugAudit.Test(report.IsPerfectMatch,
                                     $"外部权重 '{weight.Name}' 应当能直接装进 Linear")
                Call DebugAudit.AreEqual(0.0,
                    Fixtures.MaxAbsDifference(weight.Value.Data, layer.Weight.Data.Data),
                    "装载后数值应当逐元素一致")

                Call DebugAudit.Mark("[interop] external", $"{state.Count} tensors, picked '{weight.Name}'")
                Call Console.WriteLine($"  [ok] 外部归档 {state.Count} 个张量，'{weight.Name}' → Linear")

            Catch ex As Exception
                Call DebugAudit.Test(False, $"外部归档测试异常 {ex.GetType().Name}: {ex.Message}")
                Call Console.WriteLine($"  [fail] {ex.Message}")
            End Try
        End Sub

    End Module

End Namespace
