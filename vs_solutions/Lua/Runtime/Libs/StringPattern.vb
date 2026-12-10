Option Strict On

Imports System
Imports System.Collections.Generic
Imports System.Globalization
Imports System.Text

Namespace Runtime.Libs

    ''' <summary>Lua pattern matching engine (patterns, not regular expressions).</summary>
    Public NotInheritable Class StringPattern
        Private Sub New()
        End Sub

        Public NotInheritable Class Match
            Public Property StartIndex As Integer
            Public Property EndIndex As Integer
            Public Property Captures As List(Of LuaString)

            Public ReadOnly Property FullMatch As LuaString
                Get
                    Return Nothing
                End Get
            End Property
        End Class

        Private NotInheritable Class Candidate
            Public Property Position As Integer
            Public Property Captures As List(Of LuaString)
        End Class

        Private MustInherit Class Node
            Public MustOverride Function Match(text As Byte(), position As Integer,
                                              captures As List(Of LuaString)) As List(Of Candidate)
        End Class

        Private NotInheritable Class LiteralNode
            Inherits Node
            Private ReadOnly m_value As Byte
            Public Sub New(value As Byte)
                m_value = value
            End Sub
            Public Overrides Function Match(text As Byte(), position As Integer,
                                            captures As List(Of LuaString)) As List(Of Candidate)
                If position < text.Length AndAlso text(position) = m_value Then
                    Return New List(Of Candidate) From {New Candidate With {.Position = position + 1, .Captures = CloneCaptures(captures)}}
                End If
                Return New List(Of Candidate)()
            End Function
        End Class

        Private NotInheritable Class AnyNode
            Inherits Node
            Public Overrides Function Match(text As Byte(), position As Integer,
                                            captures As List(Of LuaString)) As List(Of Candidate)
                If position < text.Length Then
                    Return New List(Of Candidate) From {New Candidate With {.Position = position + 1, .Captures = CloneCaptures(captures)}}
                End If
                Return New List(Of Candidate)()
            End Function
        End Class

        Private NotInheritable Class ClassNode
            Inherits Node
            Private ReadOnly m_set As Boolean()
            Public Sub New(setBytes As Boolean())
                m_set = setBytes
            End Sub
            Public Overrides Function Match(text As Byte(), position As Integer,
                                            captures As List(Of LuaString)) As List(Of Candidate)
                If position < text.Length AndAlso m_set(text(position)) Then
                    Return New List(Of Candidate) From {New Candidate With {.Position = position + 1, .Captures = CloneCaptures(captures)}}
                End If
                Return New List(Of Candidate)()
            End Function
        End Class

        Private NotInheritable Class FrontierNode
            Inherits Node
            Private ReadOnly m_set As Boolean()
            Public Sub New(setBytes As Boolean())
                m_set = setBytes
            End Sub
            Public Overrides Function Match(text As Byte(), position As Integer,
                                            captures As List(Of LuaString)) As List(Of Candidate)
                Dim before = position > 0 AndAlso m_set(text(position - 1))
                Dim after = position < text.Length AndAlso m_set(text(position))
                If Not before AndAlso after Then
                    Return New List(Of Candidate) From {New Candidate With {.Position = position, .Captures = CloneCaptures(captures)}}
                End If
                Return New List(Of Candidate)()
            End Function
        End Class

        Private NotInheritable Class BalancedNode
            Inherits Node
            Private ReadOnly m_open As Byte
            Private ReadOnly m_close As Byte
            Public Sub New(opening As Byte, closing As Byte)
                m_open = opening
                m_close = closing
            End Sub
            Public Overrides Function Match(text As Byte(), position As Integer,
                                            captures As List(Of LuaString)) As List(Of Candidate)
                If position >= text.Length OrElse text(position) <> m_open Then Return New List(Of Candidate)()
                Dim depth As Integer = 0
                For i = position To text.Length - 1
                    If text(i) = m_open Then depth += 1
                    If text(i) = m_close Then
                        depth -= 1
                        If depth = 0 Then
                            Return New List(Of Candidate) From {New Candidate With {.Position = i + 1, .Captures = CloneCaptures(captures)}}
                        End If
                    End If
                Next
                Return New List(Of Candidate)()
            End Function
        End Class

        Private NotInheritable Class BackrefNode
            Inherits Node
            Private ReadOnly m_index As Integer
            Public Sub New(index As Integer)
                m_index = index
            End Sub
            Public Overrides Function Match(text As Byte(), position As Integer,
                                            captures As List(Of LuaString)) As List(Of Candidate)
                If m_index <= 0 OrElse m_index > captures.Count Then Return New List(Of Candidate)()
                Dim expected = captures(m_index - 1)
                If expected Is Nothing OrElse expected.Length = 0 Then
                    Return New List(Of Candidate) From {New Candidate With {.Position = position, .Captures = CloneCaptures(captures)}}
                End If
                If position + expected.Length > text.Length Then Return New List(Of Candidate)()
                Dim data = expected.Data
                For i = 0 To data.Length - 1
                    If text(position + i) <> data(i) Then Return New List(Of Candidate)()
                Next
                Return New List(Of Candidate) From {New Candidate With {.Position = position + data.Length, .Captures = CloneCaptures(captures)}}
            End Function
        End Class

        Private NotInheritable Class CaptureNode
            Inherits Node
            Private ReadOnly m_child As Node
            Private ReadOnly m_isPosition As Boolean
            Public Sub New(child As Node, Optional isPosition As Boolean = False)
                m_child = child
                m_isPosition = isPosition
            End Sub
            Public Overrides Function Match(text As Byte(), position As Integer,
                                            captures As List(Of LuaString)) As List(Of Candidate)
                Dim result As New List(Of Candidate)()
                For Each candidate In m_child.Match(text, position, captures)
                    Dim updated = CloneCaptures(candidate.Captures)
                    If m_isPosition Then
                        updated.Add(LuaString.FromText((candidate.Position + 1).ToString(CultureInfo.InvariantCulture)))
                    Else
                        Dim length = candidate.Position - position
                        updated.Add(LuaString.FromBytes(LuaString.FromBytes(text).SubBytes(position + 1, length)))
                    End If
                    result.Add(New Candidate With {.Position = candidate.Position, .Captures = updated})
                Next
                Return result
            End Function
        End Class

        Private NotInheritable Class RepeatNode
            Inherits Node
            Private ReadOnly m_child As Node
            Private ReadOnly m_minimum As Integer
            Private ReadOnly m_maximum As Integer
            Private ReadOnly m_greedy As Boolean

            Public Sub New(child As Node, minimum As Integer, maximum As Integer, greedy As Boolean)
                m_child = child
                m_minimum = minimum
                m_maximum = maximum
                m_greedy = greedy
            End Sub

            Public Overrides Function Match(text As Byte(), position As Integer,
                                            captures As List(Of LuaString)) As List(Of Candidate)
                Dim result As New List(Of Candidate)()
                Expand(text, position, 0, captures, result)
                Return result
            End Function

            Private Sub Expand(text As Byte(), position As Integer, count As Integer,
                               captures As List(Of LuaString), result As List(Of Candidate))
                If result.Count > 10000 Then Return
                If Not m_greedy AndAlso count >= m_minimum Then
                    result.Add(New Candidate With {.Position = position, .Captures = CloneCaptures(captures)})
                End If
                If count < m_maximum Then
                    For Each nextCandidate In m_child.Match(text, position, captures)
                        If nextCandidate.Position = position Then Continue For
                        Expand(text, nextCandidate.Position, count + 1, nextCandidate.Captures, result)
                    Next
                End If
                If m_greedy AndAlso count >= m_minimum Then
                    result.Add(New Candidate With {.Position = position, .Captures = CloneCaptures(captures)})
                End If
            End Sub
        End Class

        Private NotInheritable Class SequenceNode
            Inherits Node
            Private ReadOnly m_nodes As List(Of Node)
            Public Sub New(nodes As List(Of Node))
                m_nodes = nodes
            End Sub
            Public Overrides Function Match(text As Byte(), position As Integer,
                                            captures As List(Of LuaString)) As List(Of Candidate)
                Return MatchAt(text, 0, position, captures)
            End Function

            Private Function MatchAt(text As Byte(), nodeIndex As Integer, position As Integer,
                                     captures As List(Of LuaString)) As List(Of Candidate)
                If nodeIndex >= m_nodes.Count Then
                    Return New List(Of Candidate) From {New Candidate With {.Position = position, .Captures = CloneCaptures(captures)}}
                End If
                Dim result As New List(Of Candidate)()
                For Each candidate In m_nodes(nodeIndex).Match(text, position, captures)
                    result.AddRange(MatchAt(text, nodeIndex + 1, candidate.Position, candidate.Captures))
                Next
                Return result
            End Function
        End Class

        Private Shared Function CloneCaptures(captures As List(Of LuaString)) As List(Of LuaString)
            Return If(captures Is Nothing, New List(Of LuaString)(), New List(Of LuaString)(captures))
        End Function

        Public Shared Function Find(text As Byte(), pattern As Byte(), init As Integer,
                                    Optional plain As Boolean = False) As Match
            If text Is Nothing OrElse pattern Is Nothing Then Return Nothing
            Dim start = Math.Max(0, init - 1)
            If plain Then
                If pattern.Length = 0 Then Return New Match With {.StartIndex = Math.Min(start, text.Length), .EndIndex = Math.Min(start, text.Length), .Captures = New List(Of LuaString)()}
                If pattern.Length > text.Length Then Return Nothing
                For i = start To text.Length - pattern.Length
                    Dim equal = True
                    For j = 0 To pattern.Length - 1
                        If text(i + j) <> pattern(j) Then equal = False : Exit For
                    Next
                    If equal Then Return New Match With {.StartIndex = i, .EndIndex = i + pattern.Length, .Captures = New List(Of LuaString)()}
                Next
                Return Nothing
            End If

            Dim root = Parse(pattern)
            For i = start To text.Length
                Dim candidates = root.Match(text, i, New List(Of LuaString)())
                If candidates.Count > 0 Then
                    Return New Match With {
                        .StartIndex = i,
                        .EndIndex = candidates(0).Position,
                        .Captures = candidates(0).Captures
                    }
                End If
            Next
            Return Nothing
        End Function

        Public Shared Function GMatch(text As Byte(), pattern As Byte()) As List(Of Match)
            Dim result As New List(Of Match)()
            If text Is Nothing OrElse pattern Is Nothing Then Return result
            Dim root = Parse(pattern)
            Dim position = 0
            While position <= text.Length
                Dim found As Match = Nothing
                For i = position To text.Length
                    Dim candidates = root.Match(text, i, New List(Of LuaString)())
                    If candidates.Count > 0 Then
                        found = New Match With {
                            .StartIndex = i,
                            .EndIndex = candidates(0).Position,
                            .Captures = candidates(0).Captures
                        }
                        Exit For
                    End If
                Next
                If found Is Nothing Then Exit While
                result.Add(found)
                If found.EndIndex <= position Then
                    position += 1
                Else
                    position = found.EndIndex
                End If
            End While
            Return result
        End Function

        Public Shared Function Replace(text As Byte(), pattern As Byte(), limit As Integer,
                                       replacer As Func(Of Match, String)) As String
            Dim output As New List(Of Byte)()
            Dim position = 0
            Dim count = 0
            While position <= text.Length
                If limit >= 0 AndAlso count >= limit Then Exit While
                Dim found = FindFrom(text, pattern, position)
                If found Is Nothing Then Exit While
                For i = position To found.StartIndex - 1
                    output.Add(text(i))
                Next
                output.AddRange(Encoding.UTF8.GetBytes(replacer(found)))
                count += 1
                If found.EndIndex = found.StartIndex Then
                    If found.StartIndex < text.Length Then output.Add(text(found.StartIndex))
                    position = found.StartIndex + 1
                Else
                    position = found.EndIndex
                End If
            End While
            For i = position To text.Length - 1
                output.Add(text(i))
            Next
            Return Encoding.UTF8.GetString(output.ToArray())
        End Function

        Private Shared Function FindFrom(text As Byte(), pattern As Byte(), start As Integer) As Match
            Dim root = Parse(pattern)
            For i = start To text.Length
                Dim candidates = root.Match(text, i, New List(Of LuaString)())
                If candidates.Count > 0 Then
                    Return New Match With {
                        .StartIndex = i,
                        .EndIndex = candidates(0).Position,
                        .Captures = candidates(0).Captures
                    }
                End If
            Next
            Return Nothing
        End Function

        Private Shared Function Parse(pattern As Byte()) As Node
            Dim position = 0
            Dim nodes = ParseSequence(pattern, position)
            Return New SequenceNode(nodes)
        End Function

        Private Shared Function ParseSequence(pattern As Byte(), ByRef position As Integer) As List(Of Node)
            Dim nodes As New List(Of Node)()
            While position < pattern.Length
                If pattern(position) = AscW(")"c) Then Exit While
                Dim node = ParseSingle(pattern, position)
                If node IsNot Nothing Then ApplyQuantifier(pattern, position, node, nodes)
            End While
            Return nodes
        End Function

        Private Shared Sub ApplyQuantifier(pattern As Byte(), ByRef position As Integer, node As Node, nodes As List(Of Node))
            If position >= pattern.Length Then nodes.Add(node) : Return
            Select Case pattern(position)
                Case AscW("*"c)
                    position += 1
                    nodes.Add(New RepeatNode(node, 0, Integer.MaxValue, True))
                Case AscW("+"c)
                    position += 1
                    nodes.Add(New RepeatNode(node, 1, Integer.MaxValue, True))
                Case AscW("-"c)
                    position += 1
                    nodes.Add(New RepeatNode(node, 0, Integer.MaxValue, False))
                Case AscW("?"c)
                    position += 1
                    nodes.Add(New RepeatNode(node, 0, 1, True))
                Case Else
                    nodes.Add(node)
            End Select
        End Sub

        Private Shared Function ParseSingle(pattern As Byte(), ByRef position As Integer) As Node
            Dim current = pattern(position)
            position += 1
            Select Case current
                Case AscW("."c)
                    Return New AnyNode()
                Case AscW("["c)
                    Return New ClassNode(ParseSet(pattern, position))
                Case AscW("("c)
                    If position < pattern.Length AndAlso pattern(position) = AscW(")"c) Then
                        position += 1
                        Return New CaptureNode(New SequenceNode(New List(Of Node)()), True)
                    End If
                    Dim children = ParseSequence(pattern, position)
                    If position < pattern.Length AndAlso pattern(position) = AscW(")"c) Then position += 1
                    Return New CaptureNode(New SequenceNode(children))
                Case AscW("%"c)
                    Return ParseEscape(pattern, position)
                Case Else
                    Return New LiteralNode(current)
            End Select
        End Function

        Private Shared Function ParseEscape(pattern As Byte(), ByRef position As Integer) As Node
            If position >= pattern.Length Then Return New LiteralNode(AscW("%"c))
            Dim c = pattern(position)
            position += 1
            Dim setBytes = ClassSet(c)
            If setBytes IsNot Nothing Then Return New ClassNode(setBytes)

            Select Case ChrW(c)
                Case "b"c
                    If position + 1 >= pattern.Length Then Return New LiteralNode(c)
                    Dim opening = pattern(position)
                    Dim closing = pattern(position + 1)
                    position += 2
                    Return New BalancedNode(opening, closing)
                Case "f"c
                    If position >= pattern.Length OrElse pattern(position) <> AscW("["c) Then Return New LiteralNode(c)
                    position += 1
                    Return New FrontierNode(ParseSet(pattern, position))
                Case "1"c To "9"c
                    Return New BackrefNode(AscW(ChrW(c)) - AscW("1"c) + 1)
                Case Else
                    Return New LiteralNode(c)
            End Select
        End Function

        Private Shared Function ParseSet(pattern As Byte(), ByRef position As Integer) As Boolean()
            Dim setBytes(255) As Boolean
            Dim negated = False
            If position < pattern.Length AndAlso pattern(position) = AscW("^"c) Then
                negated = True
                position += 1
            End If
            Dim first = True
            While position < pattern.Length
                If pattern(position) = AscW("]"c) AndAlso Not first Then
                    position += 1
                    Exit While
                End If
                first = False
                Dim start As Integer
                If pattern(position) = AscW("%"c) Then
                    position += 1
                    If position >= pattern.Length Then Exit While
                    Dim escapedSet = ClassSet(pattern(position))
                    If escapedSet IsNot Nothing Then
                        For i = 0 To 255
                            If escapedSet(i) Then setBytes(i) = True
                        Next
                        position += 1
                        Continue While
                    End If
                    start = pattern(position)
                    position += 1
                Else
                    start = pattern(position)
                    position += 1
                End If

                If position + 1 < pattern.Length AndAlso pattern(position) = AscW("-"c) AndAlso pattern(position + 1) <> AscW("]"c) Then
                    position += 1
                    Dim finish As Integer
                    If pattern(position) = AscW("%"c) Then
                        position += 1
                        finish = If(position < pattern.Length, pattern(position), start)
                        position += 1
                    Else
                        finish = pattern(position)
                        position += 1
                    End If
                    For i = start To finish
                        If i >= 0 AndAlso i <= 255 Then setBytes(i) = True
                    Next
                Else
                    If start >= 0 AndAlso start <= 255 Then setBytes(start) = True
                End If
            End While
            If negated Then
                For i = 0 To 255
                    setBytes(i) = Not setBytes(i)
                Next
            End If
            Return setBytes
        End Function

        Private Shared Function ClassSet(c As Byte) As Boolean()
            Dim setBytes(255) As Boolean
            Dim negate = False
            Dim original = ChrW(c)
            Dim code = original
            If original >= "A"c AndAlso original <= "Z"c Then
                negate = True
                code = Char.ToLowerInvariant(original)
            End If
            Select Case code
                Case "a"c
                    Fill(setBytes, Function(b) IsAlpha(b))
                Case "d"c
                    Fill(setBytes, Function(b) b >= AscW("0"c) AndAlso b <= AscW("9"c))
                Case "l"c
                    Fill(setBytes, Function(b) b >= AscW("a"c) AndAlso b <= AscW("z"c))
                Case "s"c
                    Fill(setBytes, Function(b) b = 32 OrElse (b >= 9 AndAlso b <= 13))
                Case "u"c
                    Fill(setBytes, Function(b) b >= AscW("A"c) AndAlso b <= AscW("Z"c))
                Case "w"c
                    Fill(setBytes, Function(b) IsAlpha(b) OrElse (b >= AscW("0"c) AndAlso b <= AscW("9"c)))
                Case "x"c
                    Fill(setBytes, Function(b) IsHexDigit(b))
                Case "p"c
                    Fill(setBytes, Function(b) b >= 33 AndAlso b <= 126 AndAlso Not IsAlpha(b) AndAlso Not (b >= AscW("0"c) AndAlso b <= AscW("9"c)))
                Case "c"c
                    Fill(setBytes, Function(b) b < 32 OrElse b = 127)
                Case "g"c
                    Fill(setBytes, Function(b) b > 32 AndAlso b < 127)
                Case Else
                    Return Nothing
            End Select
            If negate Then
                For i = 0 To 255
                    setBytes(i) = Not setBytes(i)
                Next
            End If
            Return setBytes
        End Function

        Private Shared Sub Fill(setBytes As Boolean(), predicate As Func(Of Integer, Boolean))
            For i = 0 To 255
                setBytes(i) = predicate(i)
            Next
        End Sub

        Private Shared Function IsAlpha(b As Integer) As Boolean
            Return (b >= AscW("a"c) AndAlso b <= AscW("z"c)) OrElse (b >= AscW("A"c) AndAlso b <= AscW("Z"c))
        End Function

        Private Shared Function IsHexDigit(b As Integer) As Boolean
            Return (b >= AscW("0"c) AndAlso b <= AscW("9"c)) OrElse
                   (b >= AscW("a"c) AndAlso b <= AscW("f"c)) OrElse
                   (b >= AscW("A"c) AndAlso b <= AscW("F"c))
        End Function
    End Class

End Namespace
