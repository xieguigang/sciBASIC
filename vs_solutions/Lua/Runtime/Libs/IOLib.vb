Option Strict On

Imports System
Imports System.IO
Imports System.Text

Namespace Runtime.Libs

    Public NotInheritable Class IOLib
        Private Const InputKey As String = "__lua_io_default_input"
        Private Const OutputKey As String = "__lua_io_default_output"

        Private Sub New()
        End Sub

        Public Shared Sub Install(state As LuaState)
            Dim library As New LuaTable()
            Dim fileMethods As New LuaTable()
            Dim fileMetatable As New LuaTable()
            fileMetatable.RawSet(LuaValue.FromString("__index"), LuaValue.FromTable(fileMethods))
            fileMetatable.RawSet(LuaValue.FromString("__name"), LuaValue.FromString("FILE*"))

            AddFileMethods(fileMethods)

            LibHelpers.AddValue(library, "stdin", CreateHandle(state.IO.Input, Nothing, Nothing, "<stdin>"))
            LibHelpers.AddValue(library, "stdout", CreateHandle(Nothing, state.IO.Output, Nothing, "<stdout>"))
            LibHelpers.AddValue(library, "stderr", CreateHandle(Nothing, state.IO.ErrorOutput, Nothing, "<stderr>"))
            state.Registry.RawSet(LuaValue.FromString(InputKey), library.RawGet(LuaValue.FromString("stdin")))
            state.Registry.RawSet(LuaValue.FromString(OutputKey), library.RawGet(LuaValue.FromString("stdout")))

            LibHelpers.AddFunction(library, "input",
                Function(host As LuaState, args As LuaValue()) As LuaValue()
                    Dim value = RuntimeHelpers.Argument(host, args, 1)
                    If value.IsNil Then Return GetDefault(host, InputKey)
                    Dim handle = AsHandle(value, 1)
                    host.Registry.RawSet(LuaValue.FromString(InputKey), value)
                    Return value
                End Function)

            LibHelpers.AddFunction(library, "output",
                Function(host As LuaState, args As LuaValue()) As LuaValue()
                    Dim value = RuntimeHelpers.Argument(host, args, 1)
                    If value.IsNil Then Return GetDefault(host, OutputKey)
                    AsHandle(value, 1)
                    host.Registry.RawSet(LuaValue.FromString(OutputKey), value)
                    Return value
                End Function)

            LibHelpers.AddFunction(library, "read",
                Function(host As LuaState, args As LuaValue()) As LuaValue()
                    Return ReadValues(host, GetDefault(host, InputKey), args)
                End Function)

            LibHelpers.AddFunction(library, "write",
                Function(host As LuaState, args As LuaValue()) As LuaValue()
                    WriteValues(host, GetDefault(host, OutputKey), args)
                    Return GetDefault(host, OutputKey)
                End Function)

            LibHelpers.AddFunction(library, "close",
                Function(host As LuaState, args As LuaValue()) As LuaValue()
                    Dim value = RuntimeHelpers.Argument(host, args, 1)
                    If value.IsNil Then value = GetDefault(host, OutputKey)
                    Dim handle = AsHandle(value, 1)
                    If Not handle.IsClosed Then
                        If handle.Writer IsNot Nothing Then handle.Writer.Flush()
                        If handle.Stream IsNot Nothing Then handle.Stream.Dispose()
                        handle.IsClosed = True
                    End If
                    Return LibHelpers.Values(LuaValue.FromBoolean(True))
                End Function)

            LibHelpers.AddFunction(library, "flush",
                Function(host As LuaState, args As LuaValue()) As LuaValue()
                    Dim handle = AsHandle(GetDefault(host, OutputKey), 1)
                    If handle.Writer IsNot Nothing Then handle.Writer.Flush()
                    Return LibHelpers.Values(LuaValue.FromBoolean(True))
                End Function)

            LibHelpers.AddFunction(library, "lines",
                Function(host As LuaState, args As LuaValue()) As LuaValue()
                    Dim filename = RuntimeHelpers.OptionalString(args, 1)
                    Dim handle As LuaFileHandle
                    If String.IsNullOrEmpty(filename) Then
                        handle = AsHandle(GetDefault(host, InputKey), 1)
                    Else
                        handle = OpenFile(host, filename, "r")
                    End If
                    Return CreateLinesIterator(handle)
                End Function)

            LibHelpers.AddFunction(library, "open",
                Function(host As LuaState, args As LuaValue()) As LuaValue()
                    Dim filename = RuntimeHelpers.StringAt(args, 1).Text
                    Dim mode = RuntimeHelpers.OptionalString(args, 2, "r")
                    Try
                        Return LuaValue.FromUserData(OpenFile(host, filename, mode))
                    Catch ex As IOException
                        Return LibHelpers.Values(LuaValue.Nil, LuaValue.FromString(ex.Message))
                    Catch ex As UnauthorizedAccessException
                        Return LibHelpers.Values(LuaValue.Nil, LuaValue.FromString(ex.Message))
                    End Try
                End Function)

            LibHelpers.AddFunction(library, "tmpfile",
                Function(host As LuaState, args As LuaValue()) As LuaValue()
                    Dim path = System.IO.Path.GetTempFileName()
                    Dim stream As New FileStream(path, FileMode.Create, FileAccess.ReadWrite)
                    Return LuaValue.FromUserData(CreateHandle(New StreamReader(stream), New StreamWriter(stream), stream, path))
                End Function)

            LibHelpers.AddFunction(library, "type",
                Function(host As LuaState, args As LuaValue()) As LuaValue()
                    Dim value = RuntimeHelpers.Argument(host, args, 1)
                    If value.Kind <> LuaValueKind.UserDataValue OrElse Not TypeOf value.AsUserData Is LuaFileHandle Then Return LibHelpers.Values(LuaValue.Nil)
                    Return LuaValue.FromString(If(AsHandle(value, 1).IsClosed, "closed file", "file"))
                End Function)

            LibHelpers.AddFunction(library, "popen",
                Function(host As LuaState, args As LuaValue()) As LuaValue()
                    Return LibHelpers.Values(LuaValue.Nil, LuaValue.FromString("io.popen is not available"))
                End Function)

            state.Globals.RawSet(LuaValue.FromString("io"), LuaValue.FromTable(library))
        End Sub

        Private Shared Sub AddFileMethods(methods As LuaTable)
            LibHelpers.AddFunction(methods, "read",
                Function(host As LuaState, args As LuaValue()) As LuaValue()
                    Dim handle = AsHandle(RuntimeHelpers.Argument(host, args, 1), 1)
                    Return ReadValues(host, handle, RuntimeHelpers.SelectArguments(args, 2))
                End Function)

            LibHelpers.AddFunction(methods, "write",
                Function(host As LuaState, args As LuaValue()) As LuaValue()
                    Dim handle = AsHandle(RuntimeHelpers.Argument(host, args, 1), 1)
                    WriteValues(host, handle, RuntimeHelpers.SelectArguments(args, 2))
                    Return LuaValue.FromUserData(handle)
                End Function)

            LibHelpers.AddFunction(methods, "close",
                Function(host As LuaState, args As LuaValue()) As LuaValue()
                    Dim handle = AsHandle(RuntimeHelpers.Argument(host, args, 1), 1)
                    If Not handle.IsClosed Then
                        If handle.Writer IsNot Nothing Then handle.Writer.Flush()
                        If handle.Stream IsNot Nothing Then handle.Stream.Dispose()
                        handle.IsClosed = True
                    End If
                    Return LibHelpers.Values(LuaValue.FromBoolean(True))
                End Function)

            LibHelpers.AddFunction(methods, "flush",
                Function(host As LuaState, args As LuaValue()) As LuaValue()
                    Dim handle = AsHandle(RuntimeHelpers.Argument(host, args, 1), 1)
                    If handle.Writer IsNot Nothing Then handle.Writer.Flush()
                    Return LibHelpers.Values(LuaValue.FromBoolean(True))
                End Function)

            LibHelpers.AddFunction(methods, "lines",
                Function(host As LuaState, args As LuaValue()) As LuaValue()
                    Dim handle = AsHandle(RuntimeHelpers.Argument(host, args, 1), 1)
                    Return CreateLinesIterator(handle)
                End Function)

            LibHelpers.AddFunction(methods, "seek",
                Function(host As LuaState, args As LuaValue()) As LuaValue()
                    Dim handle = AsHandle(RuntimeHelpers.Argument(host, args, 1), 1)
                    If handle.Stream Is Nothing Then Throw LuaError.FromMessage("cannot seek on standard stream")
                    Dim origin = RuntimeHelpers.OptionalString(args, 2, "cur")
                    Dim offset = RuntimeHelpers.IntegerAt(args, 3, "integer expected")
                    Dim seekOrigin As SeekOrigin = If(origin = "set", SeekOrigin.Begin, If(origin = "end", SeekOrigin.End, SeekOrigin.Current))
                    Dim position = handle.Stream.Seek(offset, seekOrigin)
                    If handle.Writer IsNot Nothing Then handle.Writer.Flush()
                    Return LibHelpers.Values(LuaValue.FromInteger(position))
                End Function)

            LibHelpers.AddFunction(methods, "setvbuf",
                Function(host As LuaState, args As LuaValue()) As LuaValue()
                    Return LibHelpers.Values(LuaValue.FromBoolean(True))
                End Function)
        End Sub

        Private Shared Function CreateHandle(reader As TextReader, writer As TextWriter,
                                            stream As Stream, path As String) As LuaFileHandle
            Return New LuaFileHandle With {
                .Reader = reader,
                .Writer = writer,
                .Stream = stream,
                .FilePath = path,
                .Mode = If(writer Is Nothing, "r", If(reader Is Nothing, "w", "r+"))
            }
        End Function

        Private Shared Function OpenFile(state As LuaState, filename As String, mode As String) As LuaFileHandle
            Dim fullPath = If(System.IO.Path.IsPathRooted(filename), filename, System.IO.Path.Combine(state.BaseDirectory, filename))
            Dim read = mode.Contains("r") OrElse mode.Contains("+")
            Dim write = mode.Contains("w") OrElse mode.Contains("a") OrElse mode.Contains("+") OrElse mode.Contains("x")
            Dim fileMode As FileMode = If(mode.Contains("a"), FileMode.Append, If(mode.Contains("x"), FileMode.CreateNew, If(mode.Contains("w"), FileMode.Create, FileMode.Open)))
            Dim access As FileAccess = If(read AndAlso write, FileAccess.ReadWrite, If(write, FileAccess.Write, FileAccess.Read))
            Dim stream As New FileStream(fullPath, fileMode, access)
            Dim reader = If(read, New StreamReader(stream), Nothing)
            Dim writer = If(write, New StreamWriter(stream), Nothing)
            Return CreateHandle(reader, writer, stream, fullPath)
        End Function

        Private Shared Function GetDefault(state As LuaState, key As String) As LuaValue
            Return state.Registry.RawGet(LuaValue.FromString(key))
        End Function

        Private Shared Function AsHandle(value As LuaValue, index As Integer) As LuaFileHandle
            If value.Kind <> LuaValueKind.UserDataValue OrElse Not TypeOf value.AsUserData Is LuaFileHandle Then
                Throw RuntimeHelpers.ArgumentError(index, "FILE* expected")
            End If
            Dim handle = DirectCast(value.AsUserData, LuaFileHandle)
            handle.EnsureOpen()
            Return handle
        End Function

        Private Shared Function ReadValues(state As LuaState, value As LuaValue, args As LuaValue()) As LuaValue()
            Dim handle = AsHandle(value, 1)
            Dim result As New List(Of LuaValue)()
            If args.Length = 0 Then args = New LuaValue() {LuaValue.FromString("*l")}
            For Each formatValue In args
                Dim format As String
                If formatValue.IsNumber Then
                    format = formatValue.AsInteger.ToString(Globalization.CultureInfo.InvariantCulture)
                ElseIf formatValue.IsString Then
                    format = formatValue.AsString.Text
                Else
                    Throw LuaError.FromMessage("invalid read format")
                End If
                If handle.Reader Is Nothing Then Throw LuaError.FromMessage("attempt to read from a write-only file")
                If format = "*a" OrElse format = "a" Then
                    result.Add(LuaValue.FromString(handle.Reader.ReadToEnd()))
                ElseIf format = "*l" OrElse format = "l" Then
                    Dim line = handle.Reader.ReadLine()
                    result.Add(If(line Is Nothing, LuaValue.Nil, LuaValue.FromString(line)))
                ElseIf format = "*L" OrElse format = "L" Then
                    Dim line = ReadLineKeepEnd(handle.Reader)
                    result.Add(If(line Is Nothing, LuaValue.Nil, LuaValue.FromString(line)))
                ElseIf format = "*n" OrElse format = "n" Then
                    Dim number = ReadNumber(handle.Reader)
                    result.Add(If(number Is Nothing, LuaValue.Nil, number.Value))
                Else
                    Dim count As Integer
                    If Not Integer.TryParse(format, count) Then Throw LuaError.FromMessage("invalid format '" & format & "'")
                    Dim buffer As New List(Of Char)()
                    If count > 0 Then
                        Dim chars(count - 1) As Char
                        Dim read = handle.Reader.Read(chars, 0, count)
                        If read = 0 Then
                            result.Add(LuaValue.Nil)
                        Else
                            For i = 0 To read - 1
                                buffer.Add(chars(i))
                            Next
                            result.Add(LuaValue.FromString(New String(buffer.ToArray())))
                        End If
                    Else
                        result.Add(LuaValue.FromString(""))
                    End If
                End If
            Next
            Return result.ToArray()
        End Function

        Private Shared Function ReadLineKeepEnd(reader As TextReader) As String
            Dim builder As New StringBuilder()
            While True
                Dim c = reader.Read()
                If c < 0 Then Return If(builder.Length = 0, Nothing, builder.ToString())
                builder.Append(ChrW(c))
                If c = AscW(vbLf) Then Exit While
                If c = AscW(vbCr) Then
                    If reader.Peek() = AscW(vbLf) Then builder.Append(ChrW(reader.Read()))
                    Exit While
                End If
            End While
            Return builder.ToString()
        End Function

        Private Shared Function ReadNumber(reader As TextReader) As LuaValue?
            Dim builder As New StringBuilder()
            While True
                Dim c = reader.Peek()
                If c < 0 Then Exit While
                Dim character = ChrW(c)
                If Char.IsDigit(character) OrElse character = "-"c OrElse character = "+"c OrElse character = "."c OrElse
                   character = "e"c OrElse character = "E"c Then
                    builder.Append(ChrW(reader.Read()))
                Else
                    Exit While
                End If
            End While
            If builder.Length = 0 Then Return Nothing
            Return RuntimeHelpers.ToNumber(LuaValue.FromString(builder.ToString()))
        End Function

        Private Shared Sub WriteValues(state As LuaState, value As LuaValue, args As LuaValue())
            Dim handle = AsHandle(value, 1)
            If handle.Writer Is Nothing Then Throw LuaError.FromMessage("attempt to write to a read-only file")
            For Each item In args
                If Not item.IsString AndAlso Not item.IsNumber Then Throw LuaError.FromMessage("bad argument to 'write' (string or number expected)")
                handle.Writer.Write(RuntimeHelpers.ToDisplayString(state, item))
            Next
            handle.Writer.Flush()
        End Sub

        Private Shared Function CreateLinesIterator(handle As LuaFileHandle) As LuaValue
            Return LibHelpers.Native("io.lines_iter",
                Function(state As LuaState, args As LuaValue()) As LuaValue()
                    Dim line = handle.Reader.ReadLine()
                    If line Is Nothing Then Return LibHelpers.Values(LuaValue.Nil)
                    Return LibHelpers.Values(LuaValue.FromString(line))
                End Function)
        End Function
    End Class

End Namespace
