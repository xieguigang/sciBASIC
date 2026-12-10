import stdlib from "../../../../.nuget/net10.0/stdlib.dll"
import stdio from "../../../../.nuget/net10.0/stdio.dll"

-- ---------------------------------------------------------------------------
-- Linear regression demo — the lua twin of linear_regression.vb / .js
--
--   synthetic dataset -> NumericTable -> fit.linear / fit.poly
--    -> prediction + residual written back as label columns
--    -> plot.scatter -> stdio.write.csv -> report.render
--
-- The script only uses the two standard libraries (stdlib / stdio), so every
-- analysis, plotting and reporting call below is a single standard api entry.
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

-- print numbers the way the .NET side does: integers without ".0", and floats
-- in the shortest round-trip form (the "R" format of .NET)
local function num(v)
  if v == math.floor(v) and math.abs(v) < 1.0E15 then return string.format("%d", v) end

  for precision = 15, 17 do
    local text = string.format("%." .. precision .. "g", v)

    if tonumber(text) == v then return text end
  end

  return string.format("%.17g", v)
end

-- ---------------------------------------------------------------------------
-- 1. build a noisy linear dataset: y = 2x + 3 + noise
--
--    the noise is a deterministic sawtooth function so that every run produces
--    exactly the same fitting result
-- ---------------------------------------------------------------------------
local n = 100
local features, y = {}, {}

for i = 0, n - 1 do
  local x = i * 0.1
  local noise = ((i % 7) - 3) * 0.1

  features[#features + 1] = {x}
  y[#y + 1] = 2.0 * x + 3.0 + noise
end

local dataset = stdlib.table.fromRows(stdlib.table.names("sample", n), features, {"x"})

stdlib.table.setLabel(dataset, "y", y)

print(string.format("dataset: %d samples x %d feature", dataset.nsamples, dataset.nfeatures))

-- ---------------------------------------------------------------------------
-- 2. fit a linear model and a quadratic model for comparison
-- ---------------------------------------------------------------------------
local model = stdlib.fit.linear(dataset, "y")

print(string.format("linear fit  : y = %s * x + %s", num(model.slope), num(model.intercept)))
print(string.format("R2 = %s, RMSE = %s", num(model.r2), num(model.rmse)))

local quad = stdlib.fit.poly(dataset, 2, "y")
print(string.format("poly fit(2) : R2 = %s, RMSE = %s", num(quad.r2), num(quad.rmse)))

-- ---------------------------------------------------------------------------
-- 3. write the prediction and the residual back into the label matrix
-- ---------------------------------------------------------------------------
local result = stdlib.fit.setPrediction(stdlib.table.clone(dataset), model, true, "y")

print("prediction labels: " .. join(stdlib.table.labelNames(result), ", "))

local observed = stdlib.table.label(result, "y")
local predicted = stdlib.table.label(result, "prediction")
local residual = stdlib.table.label(result, "residual")

print(string.format("first row: y = %s, prediction = %s, residual = %s",
  num(observed[1]), num(predicted[1]), num(residual[1])))

-- ---------------------------------------------------------------------------
-- 4. draw the observed scatter points together with the fitted line
-- ---------------------------------------------------------------------------
local lineSize = 50
local xs, ys, classId = {}, {}, {}
local xValues = stdlib.table.feature(dataset, "x")

for i = 1, dataset.nsamples do
  xs[#xs + 1] = xValues[i]
  ys[#ys + 1] = y[i]
  classId[#classId + 1] = "observed"
end

for i = 0, lineSize - 1 do
  local px = i * 0.2

  xs[#xs + 1] = px
  ys[#ys + 1] = model:GetY(px)
  classId[#classId + 1] = "fitted"
end

local figure = stdlib.plot.scatter(
  xs, ys, classId,
  "Linear regression of a synthetic dataset",
  string.format("y = %s * x + %s, R2 = %s", num(model.slope), num(model.intercept), num(model.r2)),
  "x", "y", "nature", "1200,800")

print("plot: " .. stdlib.plot.save(figure, here("linear-regression.png")))

-- ---------------------------------------------------------------------------
-- 5. export the result table and a formatted data report
-- ---------------------------------------------------------------------------
print("csv : " .. stdio.write.csv(result, here("linear-regression.csv")))

local doc = stdlib.report.document("Linear regression report", "sciBASIC standard library")

doc:add(stdlib.report.heading("1. Synthetic dataset"))
doc:add(stdlib.report.paragraph(string.format(
  "The dataset contains %d samples of one feature column x and the label y = 2x + 3 + noise.", dataset.nsamples)))

doc:add(stdlib.report.heading("2. Fitted models"))
doc:add(stdlib.report.table({"model", "R2", "RMSE"}, {
  {"linear", string.format("%.6f", model.r2), string.format("%.6f", model.rmse)},
  {"poly(2)", string.format("%.6f", quad.r2), string.format("%.6f", quad.rmse)}
}))

doc:add(stdlib.report.heading("3. Observation and fitted line"))
doc:add(stdlib.report.image(here("linear-regression.png"), "linear regression"))

doc:add(stdlib.report.heading("4. First 5 prediction rows"))
doc:add(stdlib.report.tableOf(stdlib.table.slice(result, 0, 5)))

print("md  : " .. doc:save(here("linear-regression.md")))
print("html: " .. doc:save(here("linear-regression.html")))
print("docx: " .. doc:save(here("linear-regression.docx")))
print("pdf : " .. doc:save(here("linear-regression.pdf")))
print("rtf : " .. doc:save(here("linear-regression.rtf")))
print("xps : " .. doc:save(here("linear-regression.oxps")))

print("done: linear-regression")
