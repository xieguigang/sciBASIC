import stdlib from "../../../../.nuget/net10.0/stdlib.dll"
import stdio from "../../../../.nuget/net10.0/stdio.dll"

-- ============================================================================
--  MNIST CNN demo — the lua twin of mnist_cnn.vb / .js
--
--  The whole "build network -> train -> evaluate" pipeline lives in
--  ml.cnnTrainTable, so this script only orchestrates the two passes:
--
--      1) CPU (SIMD) baseline
--      2) register the CUDA tensor backend and run the same configuration
--      3) print the actual backend of every tensor operator of the network
--      4) compare loss / accuracy / elapsed time between the two backends
--
--  Run:
--      lua.exe mnist_cnn.lua --mnist-data=<MNIST dir>
-- ============================================================================

local clr = require("clr")
local Path = clr.type("System.IO.Path")
local scriptDir = Path.GetDirectoryName(arg[0])
local function here(name) return Path.Combine(scriptDir, name) end

local function option(name)
  for i = 1, #arg do
    local value = string.match(arg[i], "^%-%-" .. name .. "=(.*)$")

    if value then return value end
  end

  return nil
end

-- numbers in their shortest round-trip form (the "R" format of .NET)
local function num(v)
  if v == math.floor(v) and math.abs(v) < 1.0E15 then return string.format("%d", v) end

  for precision = 15, 17 do
    local text = string.format("%." .. precision .. "g", v)

    if tonumber(text) == v then return text end
  end

  return string.format("%.17g", v)
end

local function percent(v) return string.format("%.2f%%", v * 100) end

local mnistDir = option("mnist-data")
local imagesFile = mnistDir and Path.Combine(mnistDir, "train-images-idx3-ubyte")
local labelsFile = mnistDir and Path.Combine(mnistDir, "train-labels-idx1-ubyte")
local passes = 2
local samples = 120
local seed = 12345
local dataset

-- ---------------------------------------------------------------------------
-- 0) dataset: the real MNIST files when available, the synthetic one otherwise
-- ---------------------------------------------------------------------------
if mnistDir and clr.type("System.IO.File").Exists(imagesFile) and clr.type("System.IO.File").Exists(labelsFile) then
  print("[data] mnist: " .. imagesFile)
  dataset = stdio.read.mnist(imagesFile, labelsFile, samples)
else
  print("[data] no mnist dataset given (--mnist-data=<dir>), using the synthetic digit set")
  dataset = stdlib.ml.syntheticDigits(12, seed)
end

-- ---------------------------------------------------------------------------
-- 1) environment probe
-- ---------------------------------------------------------------------------
print()
print("=== 1) environment probe ===")
print("    default backend = " .. stdlib.ml.backendName())
print(string.format("    random seed     = %d (weight init)", seed))
print(string.format("    dataset         = %d samples x %d pixels", dataset.nsamples, dataset.nfeatures))
print(string.format("    training config = %d passes x %d images", passes, samples))

-- ---------------------------------------------------------------------------
-- 2) CPU (SIMD) baseline
-- ---------------------------------------------------------------------------
print()
print("=== 2) CPU(SIMD) training + evaluation ===")

local cpuResult = stdlib.ml.cnnTrainTable(dataset, "class", seed, passes, samples, false)

print(string.format("    backend=%s  loss=%s  correct=%d/%d (%s)  elapsed=%.3fs",
  cpuResult.backend, num(cpuResult.loss), cpuResult.correct, cpuResult.total,
  percent(cpuResult.accuracy), cpuResult.seconds))

-- ---------------------------------------------------------------------------
-- 3) register the CUDA compute engine
-- ---------------------------------------------------------------------------
print()
print("=== 3) register the CUDA compute engine ===")

local gpuEnabled = stdlib.ml.useCuda()

if gpuEnabled then
  print("    [OK] current backend = " .. stdlib.ml.backendName())
  print(string.format("    thresholds  : MinGpuElements=%d, MinGemmElements=%d",
    stdlib.ml.cudaMinGpuElements(), stdlib.ml.cudaMinGemmElements()))

  local failures = stdlib.ml.cudaKernelFailures()

  if #failures == 0 then
    print("    IL2Cuda double-precision kernels: all translated and registered successfully")
  else
    for _, failure in ipairs(failures) do
      print("    [kernel translation failed] " .. failure)
    end
  end
else
  print("    [fallback] registration failed, using the CPU this run: " .. stdlib.ml.cudaLastError())
end

-- ---------------------------------------------------------------------------
-- 4) CUDA (GPU) pass, operator backend table and CPU vs GPU comparison
-- ---------------------------------------------------------------------------
if gpuEnabled then
  print()
  print("=== 4) CUDA(GPU) training + evaluation ===")

  local gpuResult = stdlib.ml.cnnTrainTable(dataset, "class", seed, passes, samples, false)

  print(string.format("    backend=%s  loss=%s  correct=%d/%d (%s)  elapsed=%.3fs",
    gpuResult.backend, num(gpuResult.loss), gpuResult.correct, gpuResult.total,
    percent(gpuResult.accuracy), gpuResult.seconds))

  print()
  print("=== 5) actual execution backend of every tensor operator ===")

  for _, opLine in ipairs(stdlib.ml.cnnOperatorTable()) do
    print(opLine)
  end

  print()
  print("=== 6) CPU(SIMD) vs CUDA(GPU) ===")

  local lossError = math.abs(cpuResult.loss - gpuResult.loss)

  print(string.format("    %-14s%-24s%-18s%s", "backend", "loss", "accuracy", "elapsed(s)"))
  print(string.format("    %-14s%-24s%-18s%.3f", "SIMD(CPU)", num(cpuResult.loss), percent(cpuResult.accuracy), cpuResult.seconds))
  print(string.format("    %-14s%-24s%-18s%.3f", "CUDA(GPU)", num(gpuResult.loss), percent(gpuResult.accuracy), gpuResult.seconds))
  print()

  -- float32 kernels vs the SIMD double path: 1e-6 is the rounding level of this comparison
  print(string.format("    loss max abs error = %.9f   %s (tolerance 1.0E-6)",
    lossError, lossError < 1.0E-6 and "OK" or "FAIL"))
  print(string.format("    correct count      = CPU %d/%d  GPU %d/%d   %s",
    cpuResult.correct, cpuResult.total, gpuResult.correct, gpuResult.total,
    cpuResult.correct == gpuResult.correct and "OK" or "difference see above"))
  print(string.format("    elapsed ratio      = CPU %.3fs  GPU %.3fs  ratio=%.2fx",
    cpuResult.seconds, gpuResult.seconds, cpuResult.seconds / gpuResult.seconds))
else
  print()
  print("=== 4-6) skipped ===")
  print(string.format("    GPU not enabled, CPU result = loss %s, %d/%d (%s)",
    num(cpuResult.loss), cpuResult.correct, cpuResult.total, percent(cpuResult.accuracy)))
end

-- ---------------------------------------------------------------------------
-- 7) a small markdown report about the run
-- ---------------------------------------------------------------------------
local doc = stdlib.report.document("MNIST CNN backend comparison", "sciBASIC standard library")

doc:add(stdlib.report.heading("1. Configuration"))
doc:add(stdlib.report.list({
  string.format("dataset: %d samples x %d pixels", dataset.nsamples, dataset.nfeatures),
  string.format("%d training passes x %d images, weight seed %d", passes, samples, seed),
  "CUDA backend: " .. (gpuEnabled and "enabled" or "not available")
}))

doc:add(stdlib.report.heading("2. CPU baseline"))
doc:add(stdlib.report.paragraph(string.format("loss = %s, accuracy = %s, elapsed = %.3fs",
  num(cpuResult.loss), percent(cpuResult.accuracy), cpuResult.seconds)))

print()
print("md  : " .. doc:save(here("mnist-cnn.md")))
print("done: mnist-cnn")
