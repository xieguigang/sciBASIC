import stdlib from "../../../../.nuget/net10.0/stdlib.dll"
local x = stdlib.stats.runif(5, 0.8, 0.9)
print("x = " .. stdlib.cast.json_str(x))
local r = stdlib.stats.ttest(x)
print("t = " .. stdlib.cast.json_str(r))
