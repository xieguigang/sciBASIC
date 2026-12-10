Option Strict On
Imports System.IO
Imports Lua.TestAssembly
Imports Microsoft.VisualBasic.ApplicationServices.Debugging
Imports Microsoft.VisualBasic.ApplicationServices.VM.Lua.Runtime
Imports Microsoft.VisualBasic.ApplicationServices.VM.Lua.Runtime.Interop

Module Program

    Private ReadOnly Property FixtureRoot As String
        Get
            Return System.IO.Path.Combine(AppContext.BaseDirectory, "fixtures")
        End Get
    End Property

    Public Function Main(args As String()) As Integer
        Call DebugAudit.Reset()
        DebugAudit.MaxEvents = 4096
        DebugAudit.ThrowOnFailure = False
        Call DebugAudit.Mark("lua-self-test", AppContext.BaseDirectory)

        Call RunCase("basic-syntax", Sub() TestBasicSyntax())
        Call RunCase("standard-libraries", Sub() TestStandardLibraries())
        Call RunCase("require", Sub() TestRequire())
        Call RunCase("clr-global", Sub() TestClrGlobal())
        Call RunCase("clr-import", Sub() TestClrImport())
        Call RunCase("host-api", Sub() TestHostApi())
        Call RunCase("host-assembly-resolver", Sub() TestHostAssemblyResolver())

        Dim report As String = System.IO.Path.Combine(AppContext.BaseDirectory, "lua-test-report.json")
        Call DebugAudit.SaveReport(report)
        Call Console.WriteLine(DebugAudit.Dump())
        Call Console.WriteLine("report: " & report)
        Return DebugAudit.FailureCount
    End Function

    Private Sub RunCase(name As String, code As Action)
        Call DebugAudit.Mark(name, "start")
        Try
            Call code()
        Catch ex As Exception
            Call DebugAudit.Test(False, name & " failed with exception: " & ex.ToString())
        End Try
    End Sub

    ' ===================== fixtures =====================

    Private Function LoadFixture(fileName As String) As LuaTable
        Dim path As String = System.IO.Path.Combine(FixtureRoot, fileName)
        Dim engine As Interpreter = NewEngine()
        Dim source As String = File.ReadAllText(path)
        Dim chunk As LuaValue = engine.Load(source, "@" & fileName)
        Dim values As LuaValue() = Evaluator.InvokeCallable(engine.State, chunk, Array.Empty(Of LuaValue)())
        Dim result As LuaValue = Metamethods.First(values)
        Call DebugAudit.Test(result.Kind = LuaValueKind.TableValue, fileName & " did not return a table")
        If result.Kind <> LuaValueKind.TableValue Then Return New LuaTable()
        Return result.AsTable
    End Function

    Private Function NewEngine() As Interpreter
        Dim engine As New Interpreter()
        engine.State.BaseDirectory = AppContext.BaseDirectory
        engine.State.AddSearchPath(AppContext.BaseDirectory)
        LuaInterop.AddAssemblySearchPath(AppContext.BaseDirectory)
        Return engine
    End Function

    Private Function Field(table As LuaTable, name As String) As LuaValue
        If table Is Nothing Then Return LuaValue.Nil
        Return table.RawGet(LuaValue.FromString(name))
    End Function

    Private Function TextOf(value As LuaValue) As String
        Dim host As Object = LuaInterop.Unwrap(value)
        Return If(host, "").ToString()
    End Function

    Private Function BoolOf(value As LuaValue) As Boolean
        Return value.Truthy()
    End Function

    Private Function LongOf(value As LuaValue) As Long
        If value.IsNumber Then Return value.AsInteger
        Dim parsed As Long = 0
        If Long.TryParse(TextOf(value), parsed) Then Return parsed
        Return 0L
    End Function

    Private Function DoubleOf(value As LuaValue) As Double
        If value.IsNumber Then Return value.AsDouble
        Dim parsed As Double = 0
        If Double.TryParse(TextOf(value), parsed) Then Return parsed
        Return 0.0R
    End Function

    Private Sub CheckBool(table As LuaTable, name As String, Optional message As String = Nothing)
        Call DebugAudit.Test(BoolOf(Field(table, name)), If(message, name & " should be true"))
    End Sub

    Private Sub CheckLong(table As LuaTable, name As String, expected As Long)
        Call DebugAudit.AreEqual(expected, LongOf(Field(table, name)), name)
    End Sub

    Private Sub CheckText(table As LuaTable, name As String, expected As String)
        Call DebugAudit.AreEqual(expected, TextOf(Field(table, name)), name)
    End Sub

    ' ===================== language / library coverage =====================

    Private Sub TestBasicSyntax()
        Dim result As LuaTable = LoadFixture("basic.lua")
        Call CheckLong(result, "integer", 10L)
        Call DebugAudit.AreEqual(3.5R, DoubleOf(Field(result, "float")), "float division")
        Call CheckLong(result, "power", 8L)
        Call CheckLong(result, "floor", 7L)
        Call CheckText(result, "stringValue", "LUA:42")
        Call CheckLong(result, "byteLength", 5L)
        Call CheckLong(result, "closure1", 2L)
        Call CheckLong(result, "closure2", 7L)
    End Sub

    Private Sub TestStandardLibraries()
        Dim result As LuaTable = LoadFixture("basic.lua")
        Call CheckLong(result, "tableLength", 4L)
        Call CheckLong(result, "tableSum", 80L)
        Call CheckText(result, "concat", "a-b-c")
        Call CheckLong(result, "metatable", 5L)
        Call CheckBool(result, "coroutine")
        Call CheckBool(result, "pcall")
        Call CheckLong(result, "utf8Length", 5L)
        Call CheckText(result, "sorted", "1,2,3")
    End Sub

    Private Sub TestRequire()
        Dim result As LuaTable = LoadFixture("require.lua")
        Call CheckText(result, "clrType", "table")
        Call CheckText(result, "loaderType", "function")
        Call CheckText(result, "assemblyType", "table")
        Call CheckBool(result, "hasDemo")
        Call CheckBool(result, "hasNamespace")
        Call CheckBool(result, "cached")
    End Sub

    ' ===================== CLR interop coverage =====================

    Private Sub TestClrGlobal()
        Dim result As LuaTable = LoadFixture("clr_global.lua")
        Call CheckText(result, "assemblyName", "Lua.TestAssembly")
        Call CheckText(result, "typeName", "Demo")
        Call CheckText(result, "typeFullName", "Lua.TestAssembly.Demo")
        Call CheckText(result, "staticField", "static")
        Call CheckLong(result, "staticMethod", 42L)
        Call CheckBool(result, "constructed")
        Call CheckText(result, "name", "lua")
        Call CheckText(result, "upperName", "LUA")
        Call CheckText(result, "toString", "Demo:lua")
        Call CheckText(result, "setName", "renamed")
        Call CheckText(result, "indexer", "ALPHA")
        Call CheckText(result, "indexerRead", "beta")
        Call CheckLong(result, "count", 3L)
        Call CheckText(result, "values", "ALPHA,beta,gamma")
        Call CheckLong(result, "addInteger", 5L)
        Call DebugAudit.AreEqual(4.0R, DoubleOf(Field(result, "addDouble")), "double overload")
        Call CheckText(result, "addString", "ab")
        Call CheckLong(result, "sumArray", 6L)
        Call CheckLong(result, "sumEnumerable", 15L)
        Call CheckLong(result, "enumGreen", 2L)
        Call CheckText(result, "enumNumeric", "Blue")
        Call CheckText(result, "enumName", "Red")
        Call CheckText(result, "callback", "callback ok:21")
        Call CheckLong(result, "task", 42L)
        Call CheckBool(result, "exceptionCaught")
        Call CheckBool(result, "exceptionMessage")
        Call CheckBool(result, "exceptionType")
        Call CheckText(result, "unwrappedType", "Lua.TestAssembly.Demo")
        Call CheckBool(result, "rewrapped")
        Call CheckLong(result, "genericValue", 99L)
        Call CheckLong(result, "genericEcho", 7L)
        Call CheckText(result, "attributeShown", "yes")
        Call CheckBool(result, "attributeHidden")
        Call CheckBool(result, "attributeMembers")
    End Sub

    Private Sub TestClrImport()
        Dim result As LuaTable = LoadFixture("clr_import.lua")
        Call CheckBool(result, "namespaceTypes")
        Call CheckBool(result, "sameType")
        Call CheckText(result, "typeName", "Demo")
        Call CheckText(result, "staticField", "shared")
        Call CheckLong(result, "staticCall", 17L)
        Call CheckBool(result, "constructed")
        Call CheckText(result, "property", "imported")
        Call CheckLong(result, "enumValue", 2L)
        Call CheckBool(result, "selective")
    End Sub

    Private Sub TestHostApi()
        Dim engine As Interpreter = NewEngine()
        Dim demo As New Demo("host")
        Call engine.Register("host", demo)

        Dim wrapped As LuaValue = LuaInterop.Wrap(engine.State, demo)
        Dim wrappedAgain As LuaValue = LuaInterop.Wrap(engine.State, demo)
        Call DebugAudit.Test(LuaValue.SameValue(wrapped, wrappedAgain), "reference identity should be stable")
        Call DebugAudit.AreEqual(CType(demo, Object), LuaInterop.Unwrap(wrapped), "unwrap should return the CLR target")

        Dim values As LuaValue() = engine.Evaluate(
            "return host.Name .. ':' .. host:Add(3, 4) .. ':' .. host.UpperName",
            "=[host-api]")
        Dim skipped As LuaValue() = engine.Evaluate(
            "local ok, err = pcall(function() return host:throw('api') end); return ok, err",
            "=[host-error]")
        Call DebugAudit.Test(values IsNot Nothing AndAlso values.Length > 0, "registered host value was not visible")
        If values IsNot Nothing AndAlso values.Length > 0 Then
            Call DebugAudit.AreEqual("host:7:HOST", TextOf(values(0)), "registered host call")
        End If
        Call DebugAudit.Test(skipped IsNot Nothing AndAlso skipped.Length >= 2, "pcall did not capture the host exception")
        If skipped IsNot Nothing AndAlso skipped.Length >= 2 Then
            Call DebugAudit.AreEqual(False, BoolOf(skipped(0)), "host exception should propagate as a Lua error")
            If skipped(1).Kind = LuaValueKind.TableValue Then
                Call DebugAudit.AreEqual("api", TextOf(Field(skipped(1).AsTable, "message")), "host CLR exception message")
            Else
                Call DebugAudit.Test(False, "host CLR exception did not carry an error table")
            End If
        End If

        Dim threw As Boolean = False
        Try
            Call engine.Evaluate("local d = clr.new(clr.type('Lua.TestAssembly.Demo'), 'x'); d:throw('boom')", "=[host-callback]")
        Catch ex As LuaError
            threw = True
            Call DebugAudit.Test(TypeOf LuaInterop.ToHostException(ex) Is InvalidOperationException,
                                 "OriginalException should be an InvalidOperationException")
        End Try
        Call DebugAudit.Test(threw, "CLR exception should reach the host as LuaError")
    End Sub

    Private Sub TestHostAssemblyResolver()
        Dim engine As Interpreter = NewEngine()
        engine.State.ResolveAssembly =
            Function(name As String) As Object
                If String.Equals(name, "callback.dll", StringComparison.OrdinalIgnoreCase) Then
                    Return GetType(Demo).Assembly
                End If
                Return Nothing
            End Function

        Dim assemblyValue As LuaValue = LuaInterop.LoadAssembly(engine.State, "callback.dll")
        Call DebugAudit.Test(assemblyValue.Kind = LuaValueKind.TableValue, "host resolver did not supply the assembly")
        If assemblyValue.Kind = LuaValueKind.TableValue Then
            Call DebugAudit.AreEqual("Lua.TestAssembly", TextOf(Field(assemblyValue.AsTable, "name")), "resolved assembly name")
        End If

        Dim typeValue As LuaValue = LuaInterop.ImportType(engine.State, "Lua.TestAssembly.Point")
        Call DebugAudit.Test(typeValue.Kind = LuaValueKind.UserDataValue, "ImportType did not return a proxy")
        If typeValue.Kind = LuaValueKind.UserDataValue AndAlso typeValue.AsUserData IsNot Nothing Then
            Dim typeProxy As LuaType = TryCast(typeValue.AsUserData, LuaType)
            Call DebugAudit.Test(typeProxy IsNot Nothing, "ImportType did not return LuaType")
        End If
    End Sub

End Module
