import stdlib from "../../../../.nuget/net10.0/stdlib.dll"
import stdio from "../../../../.nuget/net10.0/stdio.dll"

-- ============================================================================
--  TF-IDF document distance tutorial — the lua twin of tfidf.vb / tfidf.js
--
--  Build a TF-IDF vectorizer over a handful of short documents, compute the
--  pairwise squared Euclidean distance between the document vectors, and
--  render the resulting distance matrix as a heatmap.
-- ============================================================================

local clr = require("clr")
local Path = clr.type("System.IO.Path")
local scriptDir = Path.GetDirectoryName(arg[0])
local function here(name) return Path.Combine(scriptDir, name) end

-- ---------------------------------------------------------------------------
-- 1) a small in-memory corpus; each element is one document
-- ---------------------------------------------------------------------------
local docs = {
  "knowledge building needs innovative environments are better at helping their inhabitants explore the adjacent possible",
  "As a basis for evaluating explanations, creative knowledge building weight of evidence is a poor substitute for the first two criteria listed above.",
  "A public idea database makes every passing idea visible to everyone else in the organization and do creative work.",
  "questioning and various disturbances initiate cycles of innovation and creative organization knowledge.",
  "We need some way to ensure knowledge to spread among environments that any notes that are dropped are dropped."
}

-- ---------------------------------------------------------------------------
-- 2) TF-IDF distance table (rows / columns are doc_1 .. doc_N)
-- ---------------------------------------------------------------------------
local dist = stdlib.nlp.tfidfTable(docs)
local matrix = stdlib.table.matrix(dist)

print(string.format("vocabulary: %d terms, documents: %d",
  #stdlib.nlp.vocabulary(docs), dist.nsamples))

local rowNames = stdlib.table.rowNames(dist)

for i = 1, #matrix do
  local line = {}

  for j = 1, #matrix[i] do
    line[j] = string.format("%9.4f ", matrix[i][j])
  end

  print(rowNames[i] .. " " .. table.concat(line))
end

-- ---------------------------------------------------------------------------
-- 3) render the distance matrix as a heatmap
--
--    heatmap(matrix, rowLabels, colLabels, title, palette, showValues, theme, size)
-- ---------------------------------------------------------------------------
local heatmap = stdlib.plot.heatmap(
  matrix,
  rowNames, stdlib.table.featureNames(dist),
  "TF-IDF Document Distance Heatmap",
  "plasma", false, "light", "1200,800")

print("plot: " .. stdlib.plot.save(heatmap, here("tfidf-heatmap.png")))

-- ---------------------------------------------------------------------------
-- 4) export the distance matrix through the standard table writer
-- ---------------------------------------------------------------------------
print("csv : " .. stdio.write.csv(dist, here("tfidf-distance.csv")))

print("done: tfidf-heatmap.png")
print("done: tfidf-distance.csv")
