import stdlib from "stdlib.dll"
local train = stdlib.ml.gaussianClusters(40, 8, 2024)
print(type(train) .. " nsamples=" .. tostring(train.nsamples) .. " nfeatures=" .. tostring(train.nfeatures))
local t2 = stdlib.table.columns(train, {"x_1", "x_2"})
print("projected=" .. tostring(t2.nfeatures))
local vote = stdlib.ensemble.voting(t2, "class", {"bayes"})
print("accuracy=" .. tostring(stdlib.ensemble.accuracy(vote, t2)))
