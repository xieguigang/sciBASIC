import stdlib from "../../../../.nuget/net10.0/stdlib.dll"
import stdio from "../../../../.nuget/net10.0/stdio.dll"

-- ============================================================================
--  Tuple tutorial — the lua twin of tuple.vb / tuple.js
--
--  Lua returns several values from one call and takes several values in one
--  assignment, so a tuple is spelled `local a, b = 1, 2`; the second half is
--  identical to the other two versions: the values are handed to the standard
--  library and exported as a csv file.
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

-- Deconstruct the pair (1, 2) into two variables in a single line.
local a, b = 1, 2

print("demo test result of variable tuple deconstruct in vb:")
print("a := " .. a)
print("b := " .. b)
print("(a+b) := " .. (a + b))

-- An array literal whose elements are (key, value) pairs.
local tuples = { {"a", 123}, {"b", 456}, {"c", 789} }

-- Each item is deconstructed while iterating.
for _, item in ipairs(tuples) do
  print(string.format("%s => %.4f", item[1], item[2]))
end

-- ---------------------------------------------------------------------------
-- From language values to a standard library table:
--   row names = the tuple keys, one feature column = the tuple values
-- ---------------------------------------------------------------------------
local rowNames, values = {}, {}

for _, item in ipairs(tuples) do
  rowNames[#rowNames + 1] = item[1]
  values[#values + 1] = item[2]
end

local dataset = stdlib.table.fromColumns({"value"}, {values}, rowNames)

print(string.format("table: %d samples x %d feature, names = %s",
  dataset.nsamples, dataset.nfeatures, join(stdlib.table.rowNames(dataset), ", ")))
print(string.format("stats: sum = %g, mean = %g, median = %g",
  stdlib.stats.sum(values), stdlib.stats.mean(values), stdlib.stats.median(values)))

print("csv : " .. stdio.write.csv(dataset, here("tuple.csv")))

print("done: tuple")
