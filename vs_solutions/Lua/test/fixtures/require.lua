local clr = require("clr")
local assembly = require("Lua.TestAssembly.dll")

return {
  clrType = type(clr),
  loaderType = type(clr.load),
  assemblyType = type(assembly),
  hasDemo = type(assembly.types["Lua.TestAssembly.Demo"]) == "userdata",
  hasNamespace = type(assembly.namespaces["Lua.TestAssembly"]) == "table",
  cached = clr == require("clr")
}
