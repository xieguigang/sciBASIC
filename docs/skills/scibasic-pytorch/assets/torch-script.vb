' /********************************************************************************/
'  VBS script demo: PyTorch-compatible classifier through stdlib.torch.
'  Run with the VBS host (vs_solutions/VBS); this file is not part of any vbproj.
'
'  Input csv (row names in the first column, label column prefixed with "label:"):
'      id,D1,D2,D3,D4,label:class
'      s1,5.1,3.5,1.4,0.2,0
'      ...
'  The "label:" prefix is NumericTable.DefaultLabelPrefix; read.csv strips it, so
'  torch.train(net, table, "class") resolves the label column by the stripped name.
' /********************************************************************************/

#include "stdlib.dll"
#include "stdio.dll"

imports stdlib
imports stdio

dim table = read.csv("iris.csv")

' 4 个输入特征 -> 16 个隐单元 -> 3 个类别；训练时不要在网络末尾接 softmax
dim net = torch.sequential(
    torch.linear(4, 16), torch.relu(),
    torch.linear(16, 3)
)

dim report = torch.train(net, table, "class", epochs:=300, batchSize:=16, learningRate:=0.01)

call console.WriteLine(report)
call console.WriteLine($"samples = {report.samples}, features = {report.features}")
call console.WriteLine($"loss = {report.loss}, accuracy = {report.accuracy}")

dim label = torch.predictLabel(net, {5.1, 3.5, 1.4, 0.2})

call console.WriteLine($"predicted = {label}")

' 写出 Python torch.load 可以直接读取的 state_dict
call console.WriteLine(torch.save(net, here("iris.pt")))

' 检查检查点结构（count / names / shape(name) / dtype(name) / values(name)）
dim state = torch.load(here("iris.pt"))

call console.WriteLine($"{state.count} tensor(s), 0.weight = {join(state.shape("0.weight"))}")

' 载入到结构一致的新模型；strict:=False 时用返回值查看缺失 / 多余的键
dim restored = torch.sequential(
    torch.linear(4, 16), torch.relu(),
    torch.linear(16, 3)
)

call console.WriteLine(torch.loadInto(restored, here("iris.pt"), strict:=True))
call console.WriteLine($"restored accuracy = {torch.accuracy(restored, table, "class")}")
