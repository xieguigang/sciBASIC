Option Strict On

Imports System
Imports System.Diagnostics
Imports System.Globalization
Imports System.IO
Imports System.Text

Namespace Runtime.Libs

    Public NotInheritable Class OSLib
        Private Sub New()
        End Sub

        Public Shared Sub Install(state As LuaState)
            Dim library As New LuaTable()

            LibHelpers.AddFunction(library, "clock",
                Function(host As LuaState, args As LuaValue()) As LuaValue()
                    Return LuaValue.FromNumber(Environment.TickCount64 / 1000.0)
                End Function)

            LibHelpers.AddFunction(library, "difftime",
                Function(host As LuaState, args As LuaValue()) As LuaValue()
                    Return LuaValue.FromNumber(RuntimeHelpers.NumberAt(args, 1) - RuntimeHelpers.NumberAt(args, 2))
                End Function)

            LibHelpers.AddFunction(library, "time",
                Function(host As LuaState, args As LuaValue()) As LuaValue()
                    Dim value = RuntimeHelpers.Argument(host, args, 1)
                    Dim moment As DateTimeOffset = DateTimeOffset.Now
                    If value.Kind = LuaValueKind.TableValue Then
                        Dim year = CInt(TableNumber(host, value, "year", moment.Year))
                        Dim month = CInt(TableNumber(host, value, "month", moment.Month))
                        Dim day = CInt(TableNumber(host, value, "day", moment.Day))
                        Dim hour = CInt(TableNumber(host, value, "hour", moment.Hour))
                        Dim minute = CInt(TableNumber(host, value, "min", moment.Minute))
                        Dim second = CInt(TableNumber(host, value, "sec", moment.Second))
                        Dim offsetMinutes = TableNumber(host, value, "isdst", If(moment.Offset = TimeSpan.Zero, 0, 1))
                        moment = New DateTimeOffset(year, month, day, hour, minute, second, moment.Offset)
                        If offsetMinutes <> 0 Then moment = moment.ToOffset(moment.Offset)
                    End If
                    Return LuaValue.FromInteger(moment.ToUnixTimeSeconds())
                End Function)

            LibHelpers.AddFunction(library, "date",
                Function(host As LuaState, args As LuaValue()) As LuaValue()
                    Dim format = RuntimeHelpers.OptionalString(args, 1, "%c")
                    Dim timestamp = If(args.Length >= 2, RuntimeHelpers.IntegerAt(args, 2), DateTimeOffset.Now.ToUnixTimeSeconds())
                    Dim moment = DateTimeOffset.FromUnixTimeSeconds(timestamp).ToLocalTime()
                    If format.StartsWith("!", StringComparison.Ordinal) Then
                        moment = DateTimeOffset.FromUnixTimeSeconds(timestamp).ToUniversalTime()
                        format = format.Substring(1)
                    End If
                    If format = "*t" OrElse format = "!*t" Then
                        Dim result As New LuaTable()
                        result.RawSet(LuaValue.FromString("year"), LuaValue.FromInteger(moment.Year))
                        result.RawSet(LuaValue.FromString("month"), LuaValue.FromInteger(moment.Month))
                        result.RawSet(LuaValue.FromString("day"), LuaValue.FromInteger(moment.Day))
                        result.RawSet(LuaValue.FromString("hour"), LuaValue.FromInteger(moment.Hour))
                        result.RawSet(LuaValue.FromString("min"), LuaValue.FromInteger(moment.Minute))
                        result.RawSet(LuaValue.FromString("sec"), LuaValue.FromInteger(moment.Second))
                        result.RawSet(LuaValue.FromString("wday"), LuaValue.FromInteger(CInt(moment.DayOfWeek) + 1))
                        result.RawSet(LuaValue.FromString("yday"), LuaValue.FromInteger(moment.DayOfYear))
                        result.RawSet(LuaValue.FromString("isdst"), LuaValue.FromBoolean(False))
                        Return LuaValue.FromTable(result)
                    End If
                    Return LuaValue.FromString(FormatDate(moment, format))
                End Function)

            LibHelpers.AddFunction(library, "getenv",
                Function(host As LuaState, args As LuaValue()) As LuaValue()
                    Dim name = RuntimeHelpers.OptionalString(args, 1)
                    Dim value = Environment.GetEnvironmentVariable(name)
                    Return If(value Is Nothing, LuaValue.Nil, LuaValue.FromString(value))
                End Function)

            LibHelpers.AddFunction(library, "remove",
                Function(host As LuaState, args As LuaValue()) As LuaValue()
                    Dim path = Resolve(host, RuntimeHelpers.StringAt(args, 1).Text)
                    Try
                        If Directory.Exists(path) Then
                            Directory.Delete(path, False)
                        Else
                            File.Delete(path)
                        End If
                        Return LibHelpers.Values(LuaValue.FromBoolean(True))
                    Catch ex As Exception
                        Return LibHelpers.Values(LuaValue.Nil, LuaValue.FromString(ex.Message))
                    End Try
                End Function)

            LibHelpers.AddFunction(library, "rename",
                Function(host As LuaState, args As LuaValue()) As LuaValue()
                    Dim source = Resolve(host, RuntimeHelpers.StringAt(args, 1).Text)
                    Dim target = Resolve(host, RuntimeHelpers.StringAt(args, 2).Text)
                    Try
                        If Directory.Exists(source) Then
                            Directory.Move(source, target)
                        Else
                            File.Move(source, target)
                        End If
                        Return LibHelpers.Values(LuaValue.FromBoolean(True))
                    Catch ex As Exception
                        Return LibHelpers.Values(LuaValue.Nil, LuaValue.FromString(ex.Message))
                    End Try
                End Function)

            LibHelpers.AddFunction(library, "tmpname",
                Function(host As LuaState, args As LuaValue()) As LuaValue()
                    Dim path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "lua_" & Guid.NewGuid().ToString("N"))
                    Return LuaValue.FromString(path)
                End Function)

            LibHelpers.AddFunction(library, "setlocale",
                Function(host As LuaState, args As LuaValue()) As LuaValue()
                    Return LuaValue.FromString("C")
                End Function)

            LibHelpers.AddFunction(library, "execute",
                Function(host As LuaState, args As LuaValue()) As LuaValue()
                    Dim command = RuntimeHelpers.StringAt(args, 1).Text
                    Try
                        Dim info As New ProcessStartInfo()
                        If System.IO.Path.DirectorySeparatorChar = "\"c Then
                            info.FileName = "cmd.exe"
                            info.Arguments = "/c " & command
                        Else
                            info.FileName = "/bin/sh"
                            info.Arguments = "-c """ & command.Replace("""", "\""") & """"
                        End If
                        info.RedirectStandardOutput = True
                        info.RedirectStandardError = True
                        info.UseShellExecute = False
                        Using childProcess = Process.Start(info)
                            If childProcess IsNot Nothing Then
                                host.IO.Output.Write(childProcess.StandardOutput.ReadToEnd())
                                host.IO.ErrorOutput.Write(childProcess.StandardError.ReadToEnd())
                                childProcess.WaitForExit()
                                Return LuaValue.FromInteger(childProcess.ExitCode)
                            End If
                        End Using
                        Return LuaValue.FromInteger(-1)
                    Catch ex As Exception
                        Return LuaValue.FromInteger(-1)
                    End Try
                End Function)

            LibHelpers.AddFunction(library, "exit",
                Function(host As LuaState, args As LuaValue()) As LuaValue()
                    Dim code = RuntimeHelpers.Argument(host, args, 1)
                    Environment.Exit(If(code.IsInteger, CInt(code.AsInteger), 0))
                    Return Array.Empty(Of LuaValue)()
                End Function)

            state.Globals.RawSet(LuaValue.FromString("os"), LuaValue.FromTable(library))
        End Sub

        Private Shared Function Resolve(state As LuaState, path As String) As String
            Return If(System.IO.Path.IsPathRooted(path), path, System.IO.Path.Combine(state.BaseDirectory, path))
        End Function

        Private Shared Function TableNumber(state As LuaState, table As LuaValue, name As String, defaultValue As Integer) As Long
            Dim value = Metamethods.GetField(state, table, LuaValue.FromString(name))
            Return If(value.IsNumber, value.AsInteger, CLng(defaultValue))
        End Function

        Private Shared Function FormatDate(moment As DateTimeOffset, format As String) As String
            Dim output As New StringBuilder()
            Dim i = 0
            While i < format.Length
                If format(i) <> "%"c OrElse i + 1 >= format.Length Then
                    output.Append(format(i))
                    i += 1
                    Continue While
                End If
                i += 1
                Select Case format(i)
                    Case "Y"c : output.Append(moment.Year.ToString("D4", CultureInfo.InvariantCulture))
                    Case "y"c : output.Append((moment.Year Mod 100).ToString("D2", CultureInfo.InvariantCulture))
                    Case "m"c : output.Append(moment.Month.ToString("D2", CultureInfo.InvariantCulture))
                    Case "d"c : output.Append(moment.Day.ToString("D2", CultureInfo.InvariantCulture))
                    Case "H"c : output.Append(moment.Hour.ToString("D2", CultureInfo.InvariantCulture))
                    Case "M"c : output.Append(moment.Minute.ToString("D2", CultureInfo.InvariantCulture))
                    Case "S"c : output.Append(moment.Second.ToString("D2", CultureInfo.InvariantCulture))
                    Case "w"c : output.Append(CInt(moment.DayOfWeek))
                    Case "j"c : output.Append(moment.DayOfYear.ToString("D3", CultureInfo.InvariantCulture))
                    Case "a"c : output.Append(moment.ToString("ddd", CultureInfo.InvariantCulture))
                    Case "A"c : output.Append(moment.ToString("dddd", CultureInfo.InvariantCulture))
                    Case "b"c : output.Append(moment.ToString("MMM", CultureInfo.InvariantCulture))
                    Case "B"c : output.Append(moment.ToString("MMMM", CultureInfo.InvariantCulture))
                    Case "x"c : output.Append(moment.ToString("d", CultureInfo.InvariantCulture))
                    Case "X"c : output.Append(moment.ToString("T", CultureInfo.InvariantCulture))
                    Case "c"c : output.Append(moment.ToString("F", CultureInfo.InvariantCulture))
                    Case "%"c : output.Append("%"c)
                    Case Else : output.Append("%"c).Append(format(i))
                End Select
                i += 1
            End While
            Return output.ToString()
        End Function
    End Class

End Namespace
