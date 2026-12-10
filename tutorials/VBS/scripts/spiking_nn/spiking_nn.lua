import stdlib from "../../../../.nuget/net10.0/stdlib.dll"
import stdio from "../../../../.nuget/net10.0/stdio.dll"

-- =========================================================================
-- Spiking neural network tutorial — the lua twin of spiking_nn.vb / .js
--
--   ml.snnTrain trains a LIF network on 3 gaussian clusters and returns a
--   report object (accuracy, per epoch loss / accuracy, spike rasters), so the
--   whole training pipeline lives in the standard library.
-- =========================================================================

local clr = require("clr")
local Path = clr.type("System.IO.Path")
local scriptDir = Path.GetDirectoryName(arg[0])
local function here(name) return Path.Combine(scriptDir, name) end

-- the "{value,8:P1}" format of the vbs version: percent with 1 decimal, width 8
local function percent(v) return string.format("%.1f%%", v * 100) end
local function percent8(v) return string.format("%7.1f%%", v * 100) end

print("  Spiking Neural Network  ·  LIF + SurrogateGrad + Adam")
print()

local result = stdlib.ml.snnTrain(120, 40, 2024, 64, 30, 36)

print(string.format("  数据: 3 类 × 8 维高斯团簇（σ=0.09）, 训练 %d, 测试 %d",
  result.trainSamples, result.testSamples))
print(string.format("  网络结构: 8 → [LIF×%d β=0.85 θ=1.0] → [LIF×3], T=%d",
  result.hidden, result.timeSteps))
print("  训练配置: Adam(lr=0.002) + 梯度裁剪(1.0) + FastSigmoid 替代梯度(α=2)")
print()

-- ---- input layer spike raster (frequency coding of sample #0) ----
print("  样本 #0 的频率编码脉冲栅格（行=输入神经元, 列=时间步, █=脉冲）:")
print(result.inputRaster)
print()

-- ---- training process ----
print("  epoch |   loss   | test-acc")

local lossHistory = result.lossHistory
local accuracyHistory = result.accuracyHistory

for i = 1, #lossHistory do
  if i == 1 or i % 5 == 0 then
    print(string.format("   %4d | %8.4f | %s", i, lossHistory[i], percent8(accuracyHistory[i])))
  end
end

print()
print("  loss 曲线: " .. stdlib.ml.sparkline(lossHistory))
print("  准确率曲线: " .. stdlib.ml.sparkline(accuracyHistory))
print()
print(string.format("  [结果] 测试集准确率: %s (%.0f/%d)",
  percent(result.accuracy), math.floor(result.accuracy * result.testSamples + 0.5), result.testSamples))

-- ---- single sample inference trace ----
print()
print("  —— 单样本推理轨迹（测试样本 #0）——")
print("  输入脉冲栅格:")
print(result.inputRaster)
print()
print(result.outputRaster)

-- ---- formatted report through the standard report api ----
local doc = stdlib.report.document("Spiking neural network", "sciBASIC standard library")

doc:add(stdlib.report.heading("1. 训练配置"))
doc:add(stdlib.report.list({
  string.format("3 类 × 8 维高斯团簇（σ=0.09），训练 %d / 测试 %d 样本", result.trainSamples, result.testSamples),
  string.format("LIF×%d → LIF×3，仿真步数 T=%d，β=0.85，θ=1.0", result.hidden, result.timeSteps),
  "Adam(lr=0.002) + 梯度裁剪 1.0 + FastSigmoid 替代梯度"
}))

doc:add(stdlib.report.heading("2. 测试集准确率"))
doc:add(stdlib.report.paragraph(string.format("%s，%d 轮训练后的 loss = %.4f",
  percent(result.accuracy), result.epochs, lossHistory[#lossHistory])))

doc:add(stdlib.report.heading("3. 推理轨迹"))
doc:add(stdlib.report.code(result.inputRaster, "text"))
doc:add(stdlib.report.code(result.outputRaster, "text"))

print()
print("md  : " .. doc:save(here("spiking-nn.md")))
print("html: " .. doc:save(here("spiking-nn.html")))

print("done: spiking-nn")
