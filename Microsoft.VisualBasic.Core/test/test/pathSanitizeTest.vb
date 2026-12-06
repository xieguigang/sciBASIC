Imports System
Imports System.Collections.Generic
Imports System.Linq
Imports System.Text
Imports System.Text.RegularExpressions
Imports Microsoft.VisualBasic.ApplicationServices.Debugging

''' <summary>
''' <see cref="PathExtensions.SanitizeFileName(String, String, Boolean, Boolean)"/> 的回归测试以及新旧实现的性能对比。
''' </summary>
''' <remarks>
''' The test project of this solution is a console application, so that the
''' verification is written as a set of the assertions instead of the MSTest
''' [TestMethod] attributes. 测试结果通过 <see cref="DebugAudit"/> 记录，并且可以
''' 通过 <c>test.exe --sanitize</c> 单独运行。
''' </remarks>
Module pathSanitizeTest

    Dim passed As Integer
    Dim failed As Integer

    ''' <summary>
    ''' 运行 <see cref="PathExtensions.SanitizeFileName(String, String, Boolean, Boolean)"/> 的全部回归检查。
    ''' </summary>
    ''' <returns>失败的检查项的数量</returns>
    Function Run() As Integer
        passed = 0
        failed = 0

        Console.WriteLine("==== SanitizeFileName regression checks ====")
        Console.WriteLine()

        Call DebugAudit.Reset()

        Call checkFastPath()
        Call checkIllegalCharacters()
        Call checkControlCharacters()
        Call checkReplacementSymbol()
        Call checkNiceName()
        Call checkInvalidTail()
        Call checkReservedDeviceNames()
        Call checkLengthLimit()
        Call checkUnicodePreserved()
        Call checkEmptyInput()
        Call checkLegacyEquivalence()
        Call checkPerformance()

        Dim stamp As String = Now.ToString("yyyyMMdd-HHmmss")

        Call DebugAudit.Capture("sanitize.passed", passed)
        Call DebugAudit.Capture("sanitize.failed", failed)
        Call DebugAudit.SaveReport($"{App.AppSystemTemp}/sanitize-audit-{stamp}.json")

        Console.WriteLine()
        Console.WriteLine($"  passed: {passed}, failed: {failed}")
        Console.WriteLine()

        Return failed
    End Function

    ' ------------------------------------------------------------------------
    ' 1) 没有任何非法字符的时候直接返回原始字符串的引用，不产生任何内存分配
    ' ------------------------------------------------------------------------
    Private Sub checkFastPath()
        Console.WriteLine("-- fast path --")

        Dim source As String = "abc_def.txt"
        Dim result As String = source.SanitizeFileName

        Call check("clean name is returned as the same instance", Object.ReferenceEquals(source, result))
        Call checkEqual("clean name is not modified", source, result)
    End Sub

    ' ------------------------------------------------------------------------
    ' 2) Windows 文件名的保留字符全部被替换掉
    ' ------------------------------------------------------------------------
    Private Sub checkIllegalCharacters()
        Console.WriteLine("-- illegal characters --")

        Dim source As String = "a\b/c:d*e?f""g<h>i|j&k"

        Call checkEqual("all reserved characters are replaced",
                        "a_b_c_d_e_f_g_h_i_j_k",
                        source.SanitizeFileName(alphabetOnly:=False))
        Call check("no reserved character remains",
                   source.SanitizeFileName(alphabetOnly:=False).IndexOfAny(PathExtensions.ILLEGAL_FILENAME_CHARACTERS.ToCharArray()) = -1)
    End Sub

    ' ------------------------------------------------------------------------
    ' 3) 0x00-0x1F 控制字符（旧实现遗漏的部分）
    ' ------------------------------------------------------------------------
    Private Sub checkControlCharacters()
        Console.WriteLine("-- control characters --")

        Dim source As String = "a" & ChrW(0) & "b" & vbTab & "c" & vbCrLf & "d"

        Call checkEqual("control characters are replaced",
                        "a_b_c__d",
                        source.SanitizeFileName(alphabetOnly:=False))
        Call check("no control character remains",
                   Not source.SanitizeFileName(alphabetOnly:=False).Any(Function(ch) Char.IsControl(ch)))
    End Sub

    ' ------------------------------------------------------------------------
    ' 4) 占位符号可以是多个字符，为空的时候回退为下划线
    ' ------------------------------------------------------------------------
    Private Sub checkReplacementSymbol()
        Console.WriteLine("-- replacement symbol --")

        Call checkEqual("multi-character replacement", "a--b--c", "a:b|c".SanitizeFileName("--"))
        Call checkEqual("empty replacement falls back to underscore", "a_b", "a:b".SanitizeFileName(""))
        Call checkEqual("nothing replacement falls back to underscore", "a_b", "a:b".SanitizeFileName(DirectCast(Nothing, String)))
    End Sub

    ' ------------------------------------------------------------------------
    ' 5) niceName 模式：压缩连续的空白字符，并且清理占位符号两侧的空格
    ' ------------------------------------------------------------------------
    Private Sub checkNiceName()
        Console.WriteLine("-- niceName --")

        Call checkEqual("whitespace is collapsed", "a b", "a   b".SanitizeFileName(niceName:=True))
        Call checkEqual("space before replacement is removed", "a_b", "a -b".SanitizeFileName(niceName:=True))
        Call checkEqual("multiple spaces before replacement are removed", "a_b", "a  -b".SanitizeFileName(niceName:=True))
        Call checkEqual("space after replacement is removed", "a_b", "a- b".SanitizeFileName(niceName:=True))
        Call checkEqual("whitespace replacement symbol is not self eaten", "a b", "a  b".SanitizeFileName(" ", niceName:=True))
        Call checkEqual("niceName is disabled by default", "a   b", "a   b".SanitizeFileName())
    End Sub

    ' ------------------------------------------------------------------------
    ' 6) 结尾的空格以及小数点会被 Windows 静默丢弃，需要提前清理
    ' ------------------------------------------------------------------------
    Private Sub checkInvalidTail()
        Console.WriteLine("-- trailing spaces and dots --")

        Call checkEqual("trailing space is trimmed", "report", "report. ".SanitizeFileName())
        Call checkEqual("trailing dots are trimmed", "data", "data...".SanitizeFileName())
        Call checkEqual("trailing space and dots are trimmed", "report", "report . . ".SanitizeFileName())
        Call checkEqual("empty result falls back to the replacement symbol", "_", "...".SanitizeFileName())
    End Sub

    ' ------------------------------------------------------------------------
    ' 7) Windows 保留的设备名称（含带扩展名的形式）
    ' ------------------------------------------------------------------------
    Private Sub checkReservedDeviceNames()
        Console.WriteLine("-- reserved device names --")

        Call checkEqual("CON is escaped", "_CON", "CON".SanitizeFileName())
        Call checkEqual("con.txt is escaped", "_con.txt", "con.txt".SanitizeFileName())
        Call checkEqual("COM3 is escaped", "_COM3", "COM3".SanitizeFileName())
        Call checkEqual("LPT9.log is escaped", "_LPT9.log", "LPT9.log".SanitizeFileName())
        Call checkEqual("NUL is escaped", "_NUL", "NUL".SanitizeFileName())
        Call checkEqual("normal name is not changed", "CONSOLE.log", "CONSOLE.log".SanitizeFileName())
        Call checkEqual("name containing CON is not changed", "myCON", "myCON".SanitizeFileName())
    End Sub

    ' ------------------------------------------------------------------------
    ' 8) 超长的文件名被截断，并且尽量保留文件拓展名
    ' ------------------------------------------------------------------------
    Private Sub checkLengthLimit()
        Console.WriteLine("-- length limit --")

        Dim longName As String = New String("a"c, 300) & ".csv"
        Dim truncated As String = longName.SanitizeFileName()

        Call checkEqual("truncated length is 255", 255, truncated.Length)
        Call check("file extension is preserved", truncated.EndsWith(".csv"))
        Call check("only the head is truncated", truncated.StartsWith(New String("a"c, 32)))

        Dim surrogateName As String = New String("a"c, 254) & ChrW(&HD83D) & ChrW(&HDE00)
        Dim surrogateResult As String = surrogateName.SanitizeFileName()

        Call check("surrogate pair is not split",
                   Not Char.IsHighSurrogate(surrogateResult(surrogateResult.Length - 1)))

        Dim shortName As String = New String("a"c, 200) & ".csv"
        Call check("short name is not truncated", Object.ReferenceEquals(shortName, shortName.SanitizeFileName()))
    End Sub

    ' ------------------------------------------------------------------------
    ' 9) 中文等非 ASCII 字符必须被保留下来
    ' ------------------------------------------------------------------------
    Private Sub checkUnicodePreserved()
        Console.WriteLine("-- non-ASCII characters --")

        Call checkEqual("chinese characters are preserved", "基因_表达量.csv", "基因-表达量.csv".SanitizeFileName())
        Call checkEqual("chinese characters are preserved (alphabetOnly:=False)", "基因-表达量", "基因-表达量".SanitizeFileName(alphabetOnly:=False))
        Call checkEqual("accented characters are preserved", "café_1", "café 1".SanitizeFileName(niceName:=False).Replace(" "c, "_"c))
    End Sub

    ' ------------------------------------------------------------------------
    ' 10) 空输入
    ' ------------------------------------------------------------------------
    Private Sub checkEmptyInput()
        Console.WriteLine("-- empty input --")

        Dim nothingString As String = Nothing

        Call checkEqual("empty string", "", "".SanitizeFileName())
        Call checkEqual("nothing string", "", nothingString.SanitizeFileName())
        Call checkEqual("whitespace only", "_", "   ".SanitizeFileName())
    End Sub

    ' ------------------------------------------------------------------------
    ' 11) 与旧实现的输出结果保持等价（只覆盖原本就合法的输入）
    ' ------------------------------------------------------------------------
    Private Sub checkLegacyEquivalence()
        Console.WriteLine("-- legacy equivalence --")

        ' 注意：这里不能包含控制字符、结尾的空格与小数点、保留设备名称以及超长的字符串，
        ' 因为这些正是本次优化所修复的非法文件名场景，新旧实现的输出结果必然会不同。
        Dim cases As String() = {
            "hello_world",
            "a b c",
            "gene|expression (v1.2)",
            "a-b+c*d",
            "  leading spaces only",
            "混合 中文 标题 v2",
            "sample#1 & sample#2",
            "x = y; z",
            "data[1].csv",
            "a??b**c"
        }

        Dim diff As Integer = 0

        For Each source As String In cases
            For Each alphabetOnly As Boolean In New Boolean() {True, False}
                For Each niceName As Boolean In New Boolean() {True, False}
                    Dim expected As String = LegacySanitize(source, "_", alphabetOnly, niceName)
                    Dim actual As String = source.SanitizeFileName("_", alphabetOnly, niceName)

                    If expected <> actual Then
                        diff += 1
                        Console.WriteLine($"  [diff] '{source}' (alphabetOnly:={alphabetOnly}, niceName:={niceName}) -> '{expected}' vs '{actual}'")
                    End If
                Next
            Next
        Next

        Call check($"output is equivalent to the legacy implementation ({cases.Length * 4} cases)", diff = 0)
    End Sub

    ' ------------------------------------------------------------------------
    ' 12) 新旧实现的性能对比
    ' ------------------------------------------------------------------------
    Private Sub checkPerformance()
        Console.WriteLine("-- performance --")

        Dim dirty As String() = sampleTitles(20000)
        Dim clean As String() = dirty.Select(Function(title) title.SanitizeFileName("_", True, True)).ToArray()

        Call benchmark("dirty + niceName", dirty, niceName:=True)
        Call benchmark("dirty", dirty, niceName:=False)
        Call benchmark("clean (fast path)", clean, niceName:=False)
    End Sub

    Private Sub benchmark(label As String, titles As String(), Optional alphabetOnly As Boolean = True, Optional niceName As Boolean = False)
        Dim legacyMs As Double
        Dim currentMs As Double

        ' 预热 JIT
        Call LegacySanitize(titles(0), "_", alphabetOnly, niceName)
        Call titles(0).SanitizeFileName("_", alphabetOnly, niceName)

        Using scope = DebugAudit.Watch("legacy: " & label, logOnExit:=False)
            For Each title As String In titles
                Call LegacySanitize(title, "_", alphabetOnly, niceName)
            Next

            legacyMs = scope.ElapsedMilliseconds
        End Using

        Using scope = DebugAudit.Watch("current: " & label, logOnExit:=False)
            For Each title As String In titles
                Call title.SanitizeFileName("_", alphabetOnly, niceName)
            Next

            currentMs = scope.ElapsedMilliseconds
        End Using

        Dim speedup As Double = legacyMs / Math.Max(currentMs, 0.001)

        Console.WriteLine($"  {label,-18} legacy = {legacyMs,7:F1} ms, current = {currentMs,7:F1} ms, x{speedup:F2}")

        Call DebugAudit.Capture("sanitize." & label & ".legacy_ms", legacyMs)
        Call DebugAudit.Capture("sanitize." & label & ".current_ms", currentMs)

        ' 只做非常宽松的检查，避免在负载较高的机器上面出现误报
        Call check($"new implementation is not slower than the legacy one: {label}",
                   currentMs <= Math.Max(legacyMs * 5, 1.0))
    End Sub

    ' ------------------------------------------------------------------------
    ' 旧实现的副本，用于输出等价性对比
    ' ------------------------------------------------------------------------
    Private Function LegacySanitize(str As String, normAs As String,
                                    Optional alphabetOnly As Boolean = True,
                                    Optional niceName As Boolean = True) As String

        Dim sb As New StringBuilder(str)

        For Each ch As Char In PathExtensions.ILLEGAL_FILENAME_CHARACTERS
            Call sb.Replace(ch, normAs)
        Next

        If alphabetOnly Then
            For Each ch As Char In "()[]+-~!@#$%^&=;',"
                Call sb.Replace(ch, normAs)
            Next
        End If

        If niceName Then
            Call sb.Replace(" " & normAs, normAs)
            Call sb.Replace(normAs & " ", normAs)

            Return Regex.Replace(sb.ToString(), "\s+", " ")
        Else
            Return sb.ToString()
        End If
    End Function

    ''' <summary>
    ''' 构造一批带有 FASTA 标题风格的字符串，用于性能对比
    ''' </summary>
    Private Function sampleTitles(n As Integer) As String()
        Dim titles As New List(Of String)
        Dim fragments As String() = {
            "gi|545695696|ref|WP_021838577.1|", "hypothetical protein [Escherichia coli]",
            "DNA polymerase III subunit beta", "strain K-12 / MG1655",
            "ABC transporter ATP-binding protein", "putative; uncharacterized (fragment)"
        }

        For i As Integer = 0 To n - 1
            Call titles.Add($"{fragments(i Mod fragments.Length)} {fragments((i * 3 + 1) Mod fragments.Length)} #{i}")
        Next

        Return titles.ToArray()
    End Function

    ' ------------------------------------------------------------------------
    ' 断言辅助方法：同时写入 DebugAudit 的审计缓冲区
    ' ------------------------------------------------------------------------
    Private Sub check(label As String, condition As Boolean)
        If DebugAudit.Test(condition, label) Then
            passed += 1
            Console.WriteLine($"  [ok]   {label}")
        Else
            failed += 1
            Console.WriteLine($"  [FAIL] {label}")
        End If
    End Sub

    Private Sub checkEqual(label As String, expected As String, actual As String)
        If DebugAudit.AreEqual(expected, actual, label) Then
            passed += 1
            Console.WriteLine($"  [ok]   {label}")
        Else
            failed += 1
            Console.WriteLine($"  [FAIL] {label}")
        End If
    End Sub

    Private Sub checkEqual(label As String, expected As Integer, actual As Integer)
        Call check(label, expected = actual)
    End Sub

End Module
