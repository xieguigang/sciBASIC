import Lua.TestAssembly as samples from "Lua.TestAssembly.dll"
import Lua.TestAssembly.Demo as Demo from "Lua.TestAssembly.dll"

local demo = samples.Demo("imported")
local direct = Demo("direct")
Demo.DefaultName = "shared"

return {
  namespaceTypes = type(samples) == "table",
  sameType = samples.Demo == Demo,
  typeName = Demo.name,
  staticField = Demo.DefaultName,
  staticCall = Demo.SharedAdd(8, 9),
  constructed = type(demo) == "userdata" and type(direct) == "userdata",
  property = demo.Name,
  enumValue = samples.Color.Green,
  selective = type(samples.Selective) == "userdata"
}
