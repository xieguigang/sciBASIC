-- stdlib 集成学习 / pytorch 模块的冒烟测试（Lua 宿主）
import stdlib from "stdlib.dll"

local train = stdlib.ml.gaussianClusters(50, 8, 2024)

print("== table ==")
print(string.format("samples=%d features=%d labels=%s",
  train.nsamples, train.nfeatures, table.concat(stdlib.table.labelNames(train), ",")))

print("== ensemble.voting ==")
local vote = stdlib.ensemble.voting(train, "class", {"bayes", "svm"})
print(tostring(vote))
print(string.format("accuracy=%.3f", stdlib.ensemble.accuracy(vote, train)))

print("== ensemble.bagging ==")
local bag = stdlib.ensemble.bagging(train, "class", "svm", 8)
print(tostring(bag))

print("== ensemble.boruta ==")
local found = stdlib.ensemble.boruta(train, "class", 8, 20)
print(tostring(found))
print("selected=" .. table.concat(found.selected, ","))

print("== torch ==")
local net = stdlib.torch.sequential({
  stdlib.torch.linear(8, 16), stdlib.torch.relu(), stdlib.torch.linear(16, 3)
})
print(tostring(net))

local report = stdlib.torch.train(net, train, "class", 40, 24, 0.01)
print(tostring(report))

local batch = stdlib.torch.predictTable(net, train)
print(string.format("predicted[0]=%.1f (truth=%.1f)", batch[0], stdlib.table.label(train, "class")[0]))
