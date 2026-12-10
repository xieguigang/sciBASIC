import stdlib from "../../../../.nuget/net10.0/stdlib.dll"
import stdio from "../../../../.nuget/net10.0/stdio.dll"

-- ============================================================================
--  KMeans + PCA tutorial — the lua twin of kmeans.vb / kmeans.js
--
--      read.csv -> cluster.kmeans -> dimreduce.pcaScore
--          -> plot.scatter -> write.csv
--
--  Lua has no ``here()`` sugar, so the script directory is resolved once from
--  ``arg[0]`` (the path this script was started with).
-- ============================================================================

local clr = require("clr")
local Path = clr.type("System.IO.Path")
local scriptDir = Path.GetDirectoryName(arg[0])
local function here(name) return Path.Combine(scriptDir, name) end

local function join(values, sep)
  local out = {}
  for i = 1, #values do out[i] = tostring(values[i]) end
  return table.concat(out, sep)
end

local file = here("../../data/bezdekIris.csv")
local k = 3

-- ---------------------------------------------------------------------------
-- 1. load the unified 2D table object (NumericTable) directly from the csv file
--
--    the columns whitelist loads only the four numeric feature columns D1..D4
-- ---------------------------------------------------------------------------
local dataset = stdio.read.csv(file, {"D1", "D2", "D3", "D4"})

print(string.format("load table: %d samples x %d features", dataset.nsamples, dataset.nfeatures))

-- ---------------------------------------------------------------------------
-- 2. run the KMeans clustering
--
--    the cluster ids are written into the label column ``cluster`` of the table
-- ---------------------------------------------------------------------------
local clustered = stdlib.cluster.kmeans(dataset, k)
local labels = stdlib.table.classLabels(clustered)

print("kmeans cluster sizes: " .. join(stdlib.cluster.clusterSizes(labels), ", "))

-- ---------------------------------------------------------------------------
-- 3. run PCA on the clustered table and take the score matrix
-- ---------------------------------------------------------------------------
local score = stdlib.dimreduce.pcaScore(clustered, 2)
local pc1 = stdlib.table.feature(score, "PC1")
local pc2 = stdlib.table.feature(score, "PC2")

local classId = {}
for i = 1, #labels do classId[i] = tostring(labels[i]) end

-- ---------------------------------------------------------------------------
-- 4. scatter the PCA scores, coloured by the kmeans cluster id
--
--    optional parameters are passed positionally in lua:
--    scatter(x, y, classId, title, subtitle, xLabel, yLabel, theme, size, dpi)
-- ---------------------------------------------------------------------------
local figure = stdlib.plot.scatter(
  pc1, pc2, classId,
  "PCA group of bezdek-Iris",
  "PCA score scatter with 3 iris species colors",
  "PC1", "PC2", "nature", "1200,800")

print("plot: " .. stdlib.plot.save(figure, here("bezdekIris-pca-groups.png")))

-- ---------------------------------------------------------------------------
-- 5. export the clustering result table as a csv file
-- ---------------------------------------------------------------------------
print("csv : " .. stdio.write.csv(clustered, here("bezdekIris-kmeans.csv")))

print("done: bezdekIris-pca-groups.png")
print("done: bezdekIris-kmeans.csv")
