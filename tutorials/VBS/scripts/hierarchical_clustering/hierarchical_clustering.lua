import stdlib from "../../../../.nuget/net10.0/stdlib.dll"
import stdio from "../../../../.nuget/net10.0/stdio.dll"

-- ---------------------------------------------------------------------------
-- Hierarchical clustering demo — the lua twin of hierarchical_clustering.vb / .js
--
--   feature table -> cluster.distanceMatrix -> cluster.hca / cluster.hcut
--    -> compare with the real species -> PCA scatter -> export csv
-- ---------------------------------------------------------------------------

local clr = require("clr")
local Path = clr.type("System.IO.Path")
local scriptDir = Path.GetDirectoryName(arg[0])
local function here(name) return Path.Combine(scriptDir, name) end

-- numbers in their shortest round-trip form, integers without ".0"
local function num(v)
  if v == math.floor(v) and math.abs(v) < 1.0E15 then return string.format("%d", v) end

  for precision = 15, 17 do
    local text = string.format("%." .. precision .. "g", v)

    if tonumber(text) == v then return text end
  end

  return string.format("%.17g", v)
end

local function join(values, sep)
  local out = {}
  for i = 1, #values do out[i] = tostring(values[i]) end
  return table.concat(out, sep)
end

local function joinNumbers(values, sep)
  local out = {}
  for i = 1, #values do out[i] = num(values[i]) end
  return table.concat(out, sep)
end

local file = here("../../data/bezdekIris.csv")
local k = 3

-- ---------------------------------------------------------------------------
-- 1. load the iris dataset as the unified 2D table format
-- ---------------------------------------------------------------------------
local dataset = stdio.read.csv(file, {"D1", "D2", "D3", "D4"})

-- The first column of the iris file is the species name (with duplicates), but
-- hierarchical clustering requires unique sample names, so the species is
-- mapped to a numeric label column and the row names are rewritten.
local species = stdlib.table.rowNames(dataset)
local spNames, sp = {}, {}

for i = 1, #species do
  local name = species[i]
  local index

  for j = 1, #spNames do
    if spNames[j] == name then index = j break end
  end

  if index == nil then
    spNames[#spNames + 1] = name
    index = #spNames
  end

  sp[i] = index
end

stdlib.table.setLabel(dataset, "species", sp)
stdlib.table.uniqueRowNames(dataset, "sample_")

print(string.format("dataset: %d samples x %d features, %d species",
  dataset.nsamples, dataset.nfeatures, #spNames))

-- ---------------------------------------------------------------------------
-- 2. feature table -> symmetric distance matrix table (Euclidean by default)
-- ---------------------------------------------------------------------------
local dist = stdlib.cluster.distanceMatrix(dataset)

print(string.format("distance matrix: %d x %d (square matrix)", dist.nsamples, dist.nfeatures))

-- ---------------------------------------------------------------------------
-- 3. hierarchical clustering
--
--    + hca()  returns the root node of the dendrogram
--    + hcut() cuts the dendrogram into the requested number of clusters
-- ---------------------------------------------------------------------------
local tree = stdlib.cluster.hca(dist)
local flat = stdlib.cluster.hcut(dist, k)
local labels = stdlib.table.classLabels(flat)

print(string.format("dendrogram: leafs = %d", stdlib.cluster.leafCount(tree)))
print(string.format("hcut(k := %d) cluster sizes: %s", k,
  join(stdlib.cluster.clusterSizes(labels), ", ")))

-- cut the dendrogram by a distance threshold
local byThreshold = stdlib.cluster.hcutByDistance(dist, 3.0)
local thresholdNumber = #stdlib.cluster.clusterSizes(stdlib.table.classLabels(byThreshold))

print(string.format("hcut(threshold := 3.0) -> %d clusters", thresholdNumber))

-- ---------------------------------------------------------------------------
-- 4. compare the clusters with the real species (cross tabulation)
-- ---------------------------------------------------------------------------
local cross = stdlib.cluster.crossTable(stdlib.table.classLabelAt(dataset, 0), labels)
local crossValues = stdlib.table.matrix(cross)

for i = 1, cross.nsamples do
  print(string.format("  %s: %s", spNames[i], joinNumbers(crossValues[i], ", ")))
end

-- ---------------------------------------------------------------------------
-- 5. PCA on the feature table, scatter coloured by the cluster id
-- ---------------------------------------------------------------------------
local score = stdlib.dimreduce.pcaScore(dataset, 2)
local classId = {}

for i = 1, #labels do
  classId[i] = "cluster " .. labels[i]
end

local figure = stdlib.plot.scatter(
  stdlib.table.feature(score, "PC1"), stdlib.table.feature(score, "PC2"), classId,
  "Hierarchical clustering of bezdek-Iris",
  string.format("average linkage + hcut(k := %d)", k),
  "PC1", "PC2", "nature", "1200,800")

print("plot: " .. stdlib.plot.save(figure, here("bezdekIris-hclust.png")))

-- ---------------------------------------------------------------------------
-- 6. export the cluster ids together with the original table
-- ---------------------------------------------------------------------------
stdlib.table.setClassLabel(dataset, "cluster", labels)
print("csv : " .. stdio.write.csv(dataset, here("bezdekIris-hclust.csv")))

print("done: bezdekIris-hclust.png")
print("done: bezdekIris-hclust.csv")
