import stdlib from "../../../../.nuget/net10.0/stdlib.dll"

-- ============================================================================
--  t-test tutorial — the lua twin of t-test.vb / t-test.js
--
--  ``stats.runif`` 生成两组随机样本，``stats.ttest`` 分别做双样本与单样本检验；
--  结果对象用 ``cast.json_str`` 序列化后打印，方便肉眼核对。
--
--  注意：随机样本每次运行都不同，因此打印的数值与 stdout.txt 中的记录不会相同；
--  Lua 里的数组已经是普通表，所以这里用本地函数按 JSON 数组格式打印。
-- ============================================================================

local function json_array(values)
  local out = {}

  for i = 1, #values do
    out[i] = string.format("%.16g", values[i])
  end

  return "[" .. table.concat(out, ",") .. "]"
end

local x = stdlib.stats.runif(10, 0.8, 0.9)
local y = stdlib.stats.runif(10, 0, 0.5)

print("x: " .. json_array(x))
print("y: " .. json_array(y))
print("t-test(x,y): " .. stdlib.cast.json_str(stdlib.stats.ttest(x, y)))
print("t-test(x): " .. stdlib.cast.json_str(stdlib.stats.ttest(x)))
print("t-test(y): " .. stdlib.cast.json_str(stdlib.stats.ttest(y)))
