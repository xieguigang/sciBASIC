import stdlib from "../../../../.nuget/net10.0/stdlib.dll"

-- ============================================================================
--  GPGPU tutorial (lua edition) — the counterpart of cuda.vb / cuda.js
--
--  The vbs and njs versions of this demo translate *script functions* into
--  CUDA kernels (VB.NET: IL -> AST -> .cu; JavaScript: JS AST -> .cu). The Lua
--  host has neither an IL nor a JS AST to translate, so this edition shows the
--  parts of the generic `cuda` module that do not depend on the language of the
--  kernel:
--
--      1) probe the CUDA driver / device
--      2) open a device session and stage a matrix through device memory
--      3) compute the same distance matrix on the CPU as the reference
--
--  When you need custom kernels, use cuda.vb or cuda.js — the standard library
--  api is otherwise the same (cuda.compile / cuda.launch1D / cuda.launch2D).
-- ============================================================================

-- numbers in their shortest round-trip form, integers without ".0"
local function num(v)
  if v == math.floor(v) and math.abs(v) < 1.0E15 then return string.format("%d", v) end

  for precision = 15, 17 do
    local text = string.format("%." .. precision .. "g", v)

    if tonumber(text) == v then return text end
  end

  return string.format("%.17g", v)
end

-- ---------------------------------------------------------------------------
-- 1) probe the CUDA environment
-- ---------------------------------------------------------------------------
print("=== 1) CUDA environment probe ===")

local available = stdlib.cuda.available()

print("  available = " .. tostring(available))

if available then
  print("  device    = " .. stdlib.cuda.deviceName())

  for _, line in ipairs(stdlib.cuda.diagnostics()) do
    print("  " .. line)
  end
else
  print("  device    = <no CUDA driver / device found, the CPU reference below still runs>")
end

-- ---------------------------------------------------------------------------
-- 2) stage a matrix through device memory (no kernel needed)
-- ---------------------------------------------------------------------------
local rows, cols = 16, 16
local matrix = stdlib.cuda.makeMatrix(rows, cols, 42)

print()
print("=== 2) GPU data staging (device buffer round-trip) ===")

if available then
  local session = stdlib.cuda.createEngine()
  local buffer = stdlib.cuda.buffer(matrix)
  local back = stdlib.cuda.read(buffer)
  local error = 0

  for i = 1, #matrix do
    error = math.max(error, math.abs(matrix[i] - back[i]))
  end

  print("  session   = " .. tostring(session))
  print(string.format("  staged %d float(s), read back %d, max abs error = %s",
    #matrix, #back, num(error)))
else
  print("  skipped: no CUDA device")
end

-- ---------------------------------------------------------------------------
-- 3) CPU reference: Euclidean distance matrix of the staged matrix
--
--    This is exactly the value the `DistanceCell` kernel of cuda.vb computes on
--    the GPU (d = ||x_i||^2 + ||x_j||^2 - 2 * x_i . x_j).
-- ---------------------------------------------------------------------------
print()
print("=== 3) CPU reference: Euclidean distance matrix (first 4 x 4) ===")

local n = #matrix / cols
local distance = {}

for i = 0, n - 1 do
  distance[i] = {}

  for j = 0, n - 1 do
    local sum = 0

    for k = 0, cols - 1 do
      local delta = matrix[i * cols + k + 1] - matrix[j * cols + k + 1]

      sum = sum + delta * delta
    end

    distance[i][j] = math.sqrt(sum)
  end
end

for i = 0, 3 do
  local line = {}

  for j = 0, 3 do
    line[#line + 1] = string.format("%10.4f", distance[i][j])
  end

  print("  " .. table.concat(line))
end

print()
print("  note: custom CUDA kernels need IL (vbs) or JS AST (njs) translation;")
print("        see cuda.vb / cuda.js for the kernel-authoring demo.")

print("done: cuda")
