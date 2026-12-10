import stdlib from "../../../../.nuget/net10.0/stdlib.dll"
import stdio from "../../../../.nuget/net10.0/stdio.dll"

-- ---------------------------------------------------------------------------
-- MNIST UMAP demo — the lua twin of mnist_umap.vb / .js
--
--   read.mnist -> unified 2D table -> dimreduce.umap -> plot.scatter -> write.csv
--
-- Run:
--     lua.exe mnist_umap.lua --data=<MNIST dir>
--
-- Without a real MNIST folder the deterministic synthetic digit set of
-- ml.syntheticDigits is used instead, so the tutorial always runs.
-- ---------------------------------------------------------------------------

local clr = require("clr")
local Path = clr.type("System.IO.Path")
local scriptDir = Path.GetDirectoryName(arg[0])
local function here(name) return Path.Combine(scriptDir, name) end

-- read a "--name=value" argument from the script's command line
local function option(name)
  for i = 1, #arg do
    local value = string.match(arg[i], "^%-%-" .. name .. "=(.*)$")

    if value then return value end
  end

  return nil
end

local limit = 2000
local repoData = option("data")
local imagesFile = repoData and Path.Combine(repoData, "train-images-idx3-ubyte")
local labelsFile = repoData and Path.Combine(repoData, "train-labels-idx1-ubyte")
local dataset

if repoData and clr.type("System.IO.File").Exists(imagesFile) and clr.type("System.IO.File").Exists(labelsFile) then
  print("[data] mnist: " .. imagesFile)
  dataset = stdio.read.mnist(imagesFile, labelsFile, limit)
else
  print("[data] no mnist dataset given (--data=<dir>), using the synthetic digit set")
  dataset = stdlib.ml.syntheticDigits(30, 2024)
end

-- ---------------------------------------------------------------------------
-- 1. the handwritten digit samples as a unified 2D table object
--
--    + feature columns = p_1 .. p_784, i.e. the pixel grey levels of the image
--    + label column    = class, i.e. the digit category of every sample
-- ---------------------------------------------------------------------------
print(string.format("mnist table: %d samples x %d pixels", dataset.nsamples, dataset.nfeatures))

-- ---------------------------------------------------------------------------
-- 2. use UMAP to reduce the 784-dimensional pixel data to two dimensions
-- ---------------------------------------------------------------------------
local manifold = stdlib.dimreduce.umap(dataset, 2, 64)

print(string.format("umap embedding: %d samples x %d dims", manifold.nsamples, manifold.nfeatures))

-- ---------------------------------------------------------------------------
-- 3. plot: UMAP1/UMAP2 scatter coloured by the handwritten digit class
-- ---------------------------------------------------------------------------
local classes = stdlib.table.classLabelAt(dataset, 0)
local classId = {}

for i = 1, #classes do
  classId[i] = tostring(classes[i])
end

local figure = stdlib.plot.scatter(
  stdlib.table.feature(manifold, "dim_1"), stdlib.table.feature(manifold, "dim_2"), classId,
  "MNIST dataset UMAP embedding",
  "UMAP manifold of 2 dimensions",
  "UMAP1", "UMAP2", "nature", "1200,800")

print("plot: " .. stdlib.plot.save(figure, here("mnist-umap.png")))

-- ---------------------------------------------------------------------------
-- 4. export the embedding table as csv
-- ---------------------------------------------------------------------------
print("csv : " .. stdio.write.csv(manifold, here("mnist-umap.csv")))

print("done: mnist-umap.png")
print("done: mnist-umap.csv")
