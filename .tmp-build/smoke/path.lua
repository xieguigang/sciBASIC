local s = "Hello Lua"
print(s:upper())
print(s:sub(1, 5))
print(string.format("%.4f", 123))
local t = {}
print(type(t), #t)
local clr = require("clr")
local Path = clr.type("System.IO.Path")
print(Path.Combine(Path.GetDirectoryName(arg[0]), "out.txt"))
