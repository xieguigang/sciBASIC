import stdlib from "../../../../.nuget/net10.0/stdlib.dll"
import stdio from "../../../../.nuget/net10.0/stdio.dll"

-- ============================================================================
--  Ensemble learning tutorial — the lua twin of ensemble.vb / ensemble.js
--
--  bezdekIris.csv -> NumericTable -> train / test split
--   -> ensemble.voting / bagging / stacking (classification)
--   -> ensemble.boruta feature selection
--   -> model bundle (manifest + csv) -> md report
--
--  The three integrators answer the same question in different ways:
--      voting   : several different algorithms vote (soft voting = mean posterior)
--      bagging  : one algorithm, trained on bootstrap resamples of the samples
--      stacking : base models feed out-of-fold predictions to a meta learner
-- ============================================================================

local clr = require("clr")
local Path = clr.type("System.IO.Path")
local scriptDir = Path.GetDirectoryName(arg[0])
local function here(name) return Path.Combine(scriptDir, name) end

local function list(values, format)
  local out = {}

  for i = 1, #values do
    out[i] = format and format(values[i]) or tostring(values[i])
  end

  return table.concat(out, ", ")
end

local file = here("../../data/bezdekIris.csv")

-- ---------------------------------------------------------------------------
-- 1. load the iris table; the species name lives in the row names
-- ---------------------------------------------------------------------------
local dataset = stdio.read.csv(file, {"D1", "D2", "D3", "D4"})
local names = stdlib.table.rowNames(dataset)
local species, labels, keep = {}, {}, {}

for i = 1, #names do
  local name = names[i]
  local index

  for j = 1, #species do
    if species[j] == name then index = j break end
  end

  if index == nil then
    species[#species + 1] = name
    index = #species
  end

  labels[i] = index

  -- keep versicolor + virginica, drop the trivially separable setosa
  if index >= 2 then keep[#keep + 1] = i - 1 end
end

stdlib.table.setLabel(dataset, "species", labels)

local subset = stdlib.table.rows(dataset, keep)

print(string.format("dataset: %d samples x %d features, classes: %s vs %s",
  subset.nsamples, subset.nfeatures, species[2], species[3]))

-- ---------------------------------------------------------------------------
-- 2. train / test split — every 5th sample is held out
-- ---------------------------------------------------------------------------
local trainIndex, testIndex = {}, {}

for i = 0, subset.nsamples - 1 do
  if i % 5 == 0 then
    testIndex[#testIndex + 1] = i
  else
    trainIndex[#trainIndex + 1] = i
  end
end

local train = stdlib.table.rows(subset, trainIndex)
local test = stdlib.table.rows(subset, testIndex)

print(string.format("split  : train = %d, test = %d", train.nsamples, test.nsamples))
print("classifiers: " .. list(stdlib.ensemble.classifiers()))

-- ---------------------------------------------------------------------------
-- 3. the three integrators
-- ---------------------------------------------------------------------------
local learners = {"logistic", "svm"}

local vote = stdlib.ensemble.voting(train, "species", learners)
local bag = stdlib.ensemble.bagging(train, "species", "svm", 10)
local stack = stdlib.ensemble.stacking(train, "species", learners, "logistic", 5)

print()
print("integrator  train     test      base models")

local function row(name, model)
  print(string.format("%-11s %.4f    %.4f    %d", name,
    stdlib.ensemble.accuracy(model, train, "species"),
    stdlib.ensemble.accuracy(model, test, "species"),
    model.baseModels))
end

row("voting", vote)
row("bagging", bag)
row("stacking", stack)

-- ---------------------------------------------------------------------------
-- 4. per sample prediction and the posterior of the voting model
-- ---------------------------------------------------------------------------
local truth = stdlib.table.label(test, "species")
local predicted = vote.predictTable(test)
local posterior = vote.probability(test.features[1])
local wrong = 0
local headPrediction, headTruth = {}, {}

for i = 1, #truth do
  if predicted[i] ~= truth[i] then wrong = wrong + 1 end
  if i <= 10 then
    headPrediction[i] = string.format("%.0f", predicted[i])
    headTruth[i] = string.format("%.0f", truth[i])
  end
end

print()
print(string.format("voting on the test set: %d/%d correct, %d wrong", test.nsamples - wrong, test.nsamples, wrong))
print("first 10 predictions: " .. table.concat(headPrediction, ", "))
print("first 10 truth      : " .. table.concat(headTruth, ", "))
print("classes = " .. list(vote.classes) .. ", posterior of sample #0 = " ..
  list(posterior, function(v) return string.format("%.4f", v) end))

-- ---------------------------------------------------------------------------
-- 5. Boruta feature selection
-- ---------------------------------------------------------------------------
print()
print("Boruta feature selection:")

local found = stdlib.ensemble.boruta(train, "species", 20, 20, 0.05, 42)

for i = 1, #found.featureNames do
  print(string.format("  %-6s%-12sZ = %.3f   importance = %.3f",
    found.featureNames[i], found.decisions[i], found.zScores[i], found.importances[i]))
end

print("  selected: " .. list(found.selected))

-- ---------------------------------------------------------------------------
-- 6. model bundle: save as manifest + csv, then reload
-- ---------------------------------------------------------------------------
local modelDir = stdlib.ensemble.save(vote, here("models/vote"))
local restored = stdlib.ensemble.load(modelDir)

print()
print("model bundle: " .. modelDir)
print(string.format("restored accuracy: %.4f (voting = %.4f)",
  stdlib.ensemble.accuracy(restored, test, "species"),
  stdlib.ensemble.accuracy(vote, test, "species")))

-- ---------------------------------------------------------------------------
-- 7. a small report about the run
-- ---------------------------------------------------------------------------
local doc = stdlib.report.document("Ensemble learning on bezdek-Iris", "sciBASIC standard library")

doc:add(stdlib.report.heading("1. Dataset"))
doc:add(stdlib.report.paragraph(string.format(
  "%d samples x %d features, two classes (%s vs %s); train = %d, test = %d.",
  subset.nsamples, subset.nfeatures, species[2], species[3], train.nsamples, test.nsamples)))

doc:add(stdlib.report.heading("2. Integrators"))
doc:add(stdlib.report.table({"integrator", "train accuracy", "test accuracy", "base models"}, {
  {"voting", string.format("%.4f", stdlib.ensemble.accuracy(vote, train, "species")),
    string.format("%.4f", stdlib.ensemble.accuracy(vote, test, "species")), tostring(vote.baseModels)},
  {"bagging", string.format("%.4f", stdlib.ensemble.accuracy(bag, train, "species")),
    string.format("%.4f", stdlib.ensemble.accuracy(bag, test, "species")), tostring(bag.baseModels)},
  {"stacking", string.format("%.4f", stdlib.ensemble.accuracy(stack, train, "species")),
    string.format("%.4f", stdlib.ensemble.accuracy(stack, test, "species")), tostring(stack.baseModels)}
}))

doc:add(stdlib.report.heading("3. Boruta feature selection"))

local borutaRows = {}

for i = 1, #found.featureNames do
  borutaRows[i] = {
    found.featureNames[i], found.decisions[i],
    string.format("%.3f", found.zScores[i]),
    string.format("%.3f", found.importances[i])
  }
end

doc:add(stdlib.report.table({"feature", "decision", "Z score", "importance"}, borutaRows))

doc:add(stdlib.report.heading("4. Model bundle"))
doc:add(stdlib.report.paragraph("The voting model is saved as `manifest + csv` in `" .. modelDir ..
  "` and reloads as a plain classifier."))

print("md  : " .. doc:save(here("ensemble.md")))
print("html: " .. doc:save(here("ensemble.html")))

print("done: ensemble")
