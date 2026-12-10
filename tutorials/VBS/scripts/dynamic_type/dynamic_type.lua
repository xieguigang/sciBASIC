import stdlib from "../../../../.nuget/net10.0/stdlib.dll"
import stdio from "../../../../.nuget/net10.0/stdio.dll"

-- ============================================================================
--  Dynamic type tutorial — the lua twin of dynamic_type.vb / dynamic_type.js
--
--  Lua variables are untyped by nature: the "dim a as integer" part of the VB
--  script has no counterpart at all, while the "let b = ..." part maps to a
--  plain reassignment. The second half is identical to the other versions:
--  the values are handed to the standard library.
-- ============================================================================

local clr = require("clr")
local Path = clr.type("System.IO.Path")
local scriptDir = Path.GetDirectoryName(arg[0])
local function here(name) return Path.Combine(scriptDir, name) end

-- print booleans the way the vbs / njs twins do (True / False)
local function fmt(value)
  if type(value) == "boolean" then return value and "True" or "False" end
  return tostring(value)
end

-- a number (the VB ``Dim a As Integer`` counterpart)
local a = 123
print("a := " .. a)

-- a dynamic variable: the runtime value may change shape at any time
local b = 456
print("b := " .. b)

-- b is a table with two fields now
b = { a = 123, b = 456 }
print("b.a := " .. b.a)
print("b.b := " .. b.b)

-- b is a boolean again
b = false
print("check boolean := " .. fmt(b))

-- ---------------------------------------------------------------------------
-- The values are ordinary numbers, so the standard library can use them
-- directly: build a one column table and compute statistics.
-- ---------------------------------------------------------------------------
local values = { a, 456, 789 }

print(string.format("stats: count = %d, sum = %g, mean = %.4f",
  #values, stdlib.stats.sum(values), stdlib.stats.mean(values)))

local dataset = stdlib.table.fromColumns({"value"}, {values}, stdlib.table.names("row", 3))

print(string.format("table: %d samples x %d feature", dataset.nsamples, dataset.nfeatures))
print("csv : " .. stdio.write.csv(dataset, here("dynamic_type.csv")))

print("done: dynamic_type")
