import stdlib from "../../../../.nuget/net10.0/stdlib.dll"
import stdio from "../../../../.nuget/net10.0/stdio.dll"

-- ---------------------------------------------------------------------------
-- Word2Vec + UMAP + KMeans demo — the lua twin of word2vector.vb / .js
--
--   Rapunzel text -> nlp.word2vec -> word vector table
--    -> dimreduce.umap -> cluster.kmeans -> plot.scatter -> write.csv
--
-- Lua has no extension-method syntax, so the chained calls of the vbs version
-- (``vectors.umap()`` / ``manifold.kmeans()``) are written as the equivalent
-- standard library module calls.
-- ---------------------------------------------------------------------------

local clr = require("clr")
local Path = clr.type("System.IO.Path")
local scriptDir = Path.GetDirectoryName(arg[0])
local function here(name) return Path.Combine(scriptDir, name) end

local function join(values, sep)
  local out = {}
  for i = 1, #values do out[i] = tostring(values[i]) end
  return table.concat(out, sep)
end

local textfile = here("../../data/Rapunzel.txt")
local text = stdio.read.text(textfile)

-- ---------------------------------------------------------------------------
-- 1. train the word vectors and build them into a unified 2D table object
--
--    + row names = the word token
--    + features  = v_1 .. v_n, i.e. the word vector of each token
-- ---------------------------------------------------------------------------
local vectors = stdlib.nlp.word2vec(text, 30, "cbow", 1, 5, 1)

print(string.format("word vectors: %d tokens x %d dims", vectors.nsamples, vectors.nfeatures))

-- ---------------------------------------------------------------------------
-- 2. use UMAP to reduce the word vectors to 9 dimensions
-- ---------------------------------------------------------------------------
local manifold = stdlib.dimreduce.umap(vectors, 9, 64)

print(string.format("umap embedding: %d samples x %d dims", manifold.nsamples, manifold.nfeatures))

-- ---------------------------------------------------------------------------
-- 3. run KMeans clustering on the reduced table
-- ---------------------------------------------------------------------------
local clusters = stdlib.cluster.kmeans(manifold, 9)
local labels = stdlib.table.classLabels(clusters, "cluster")

print("kmeans cluster sizes: " .. join(stdlib.cluster.clusterSizes(labels), ", "))

-- ---------------------------------------------------------------------------
-- 4. scatter UMAP1 / UMAP2, coloured by the cluster id
--
--    the vbs version writes ``labels.as_string()`` here; in lua the cluster ids
--    are simply formatted one by one
-- ---------------------------------------------------------------------------
local classId = {}

for i = 1, #labels do
  classId[i] = tostring(labels[i])
end

local figure = stdlib.plot.scatter(
  stdlib.table.feature(manifold, "dim_1"), stdlib.table.feature(manifold, "dim_2"), classId,
  "UMAP group of Rapunzel",
  "UMAP scatter of the Rapunzel word2vector embedding result",
  "UMAP1", "UMAP2", "nature", "1200,800")

print("plot: " .. stdlib.plot.save(figure, here("rapunzel-umap-groups.png")))

-- ---------------------------------------------------------------------------
-- 5. export the clustering result table as a csv file
-- ---------------------------------------------------------------------------
print("csv : " .. stdio.write.csv(clusters, here("rapunzel-umap-groups.csv")))

print("done: rapunzel-umap-groups.png")
print("done: rapunzel-umap-groups.csv")
