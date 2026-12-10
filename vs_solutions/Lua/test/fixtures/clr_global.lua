local result = {}

local assembly = clr.assembly("Lua.TestAssembly.dll")
result.assemblyName = assembly.name

local Demo = clr.type("Lua.TestAssembly.Demo", "Lua.TestAssembly.dll")
result.typeName = Demo.name
result.typeFullName = Demo.fullName

Demo.DefaultName = "changed"
Demo.SetDefaultName("static")
result.staticField = Demo.DefaultName
result.staticMethod = Demo.SharedAdd(20, 22)

local demo = clr.new(Demo, "lua")
result.constructed = type(demo) == "userdata"
result.name = demo.Name
result.upperName = demo.UpperName
result.toString = tostring(demo)

demo.Name = "renamed"
result.setName = demo.Name

demo[1] = "ALPHA"
result.indexer = demo[1]
result.indexerRead = demo[2]
result.count = demo:Count()
result.values = table.concat(demo:Values(), ",")

result.addInteger = demo:Add(2, 3)
result.addDouble = demo:Add(1.5, 2.5)
result.addString = demo:Add("a", "b")
result.sumArray = demo:Sum({ 1, 2, 3 })
result.sumEnumerable = demo:SumList({ 4, 5, 6 })

local colors = clr.enum(clr.type("Lua.TestAssembly.Color", "Lua.TestAssembly.dll"))
result.enumGreen = colors.Green
result.enumNumeric = demo:ReceiveColor(colors.Blue)
result.enumName = demo:ReceiveColor("Red")

local callbackValue = 0
local callbackResult = demo:Callback(function(value) callbackValue = value end)
result.callback = callbackResult .. ":" .. callbackValue
result.task = demo:DoubleAsync(21)

local ok, err = pcall(function() demo:throw("boom") end)
result.exceptionCaught = not ok
local errorInfo = nil
if not ok then errorInfo = clr.exceptions(err) end
result.exceptionMessage = errorInfo ~= nil and errorInfo.message == "boom"
result.exceptionType = errorInfo ~= nil and errorInfo.originalType == "System.InvalidOperationException"

local raw = clr.unwrap(demo)
result.unwrappedType = raw.type
result.rewrapped = type(clr.wrap(raw)) == "userdata"

local openBox = clr.type("Lua.TestAssembly.Box`1", "Lua.TestAssembly.dll")
local intBoxType = clr.generic(openBox, clr.type("System.Int32"))
local box = clr.new(intBoxType, 99)
result.genericValue = box.Value
result.genericEcho = box:Echo(7)

local Selective = clr.type("Lua.TestAssembly.Selective", "Lua.TestAssembly.dll")
local selectiveMembers = clr.members(Selective)
local selective = clr.new(Selective)
selective.shown = "yes"
result.attributeShown = selective.shown
result.attributeHidden = selective.hidden == nil
result.attributeMembers = selectiveMembers.properties.hidden == nil and
                          selectiveMembers.properties.shown == true

return result
