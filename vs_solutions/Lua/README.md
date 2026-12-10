# Microsoft.VisualBasic.ApplicationServices.VM.Lua

An embeddable Lua interpreter for sciBASIC#, with a CLR interop host that exposes .NET objects to scripts.

## Features

- hand written lexer, AST and recursive descent parser for the Lua grammar
- evaluator with closures, varargs, tables, metatables and source positions in error messages
- standard runtime libraries including Lua string patterns, table and math functions
- CLR interop bridge with assembly resolution, `import` / `require` of .NET assemblies and overload aware argument conversion
- callable wrappers that marshal Lua values to .NET objects, properties and methods
