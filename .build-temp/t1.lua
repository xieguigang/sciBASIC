import stdlib from "stdlib.dll"
local train = stdlib.ml.gaussianClusters(50, 8, 2024)
print("train type: " .. type(train))
print("nsamples: " .. tostring(train.nsamples))
print("table module: " .. type(stdlib.table))
print("labelNames fn: " .. type(stdlib.table.labelNames))
local names = stdlib.table.labelNames(train)
print("labels: " .. tostring(names))
