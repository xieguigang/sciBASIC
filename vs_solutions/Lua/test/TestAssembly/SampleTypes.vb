Option Strict On

Imports System
Imports System.Collections.Generic
Imports System.Threading.Tasks
Imports Lua.Runtime.Interop

''' <summary>Sample CLR types used by the Lua interop self-test.</summary>
Public Enum Color
    Red = 1
    Green = 2
    Blue = 3
End Enum

''' <summary>A representative class with fields, properties, overloads and callbacks.</summary>
Public Class Demo

    Public Shared DefaultName As String = "shared"
    Public Shared Property SharedCount As Integer = 7

    Private ReadOnly m_values As New List(Of String)()

    Public Sub New()
        Me.New("demo")
    End Sub

    Public Sub New(name As String)
        Me.Name = name
        m_values.Add("alpha")
        m_values.Add("beta")
        m_values.Add("gamma")
        Me.Id = Guid.Parse("11111111-2222-3333-4444-555555555555")
        Me.Created = New Date(2024, 1, 2, 3, 4, 5, DateTimeKind.Utc)
    End Sub

    Public Property Name As String

    Public ReadOnly Property UpperName As String
        Get
            Return If(Name, "").ToUpperInvariant()
        End Get
    End Property

    Public Property Id As Guid
    Public Property Created As Date

    Default Public Property Item(index As Integer) As String
        Get
            Return m_values(index - 1)
        End Get
        Set(value As String)
            m_values(index - 1) = value
        End Set
    End Property

    Public Shared Function SharedAdd(left As Integer, right As Integer) As Integer
        Return left + right
    End Function

    Public Shared Sub SetDefaultName(value As String)
        DefaultName = value
    End Sub

    Public Function Add(left As Integer, right As Integer) As Integer
        Return left + right
    End Function

    Public Function Add(left As Double, right As Double) As Double
        Return left + right
    End Function

    Public Function Add(left As String, right As String) As String
        Return left & right
    End Function

    Public Function Count() As Integer
        Return m_values.Count
    End Function

    Public Function Values() As String()
        Return m_values.ToArray()
    End Function

    Public Function Sum(values As Integer()) As Integer
        Dim total As Integer = 0
        For Each value As Integer In values
            total += value
        Next
        Return total
    End Function

    Public Function SumList(values As IEnumerable(Of Integer)) As Integer
        Dim total As Integer = 0
        For Each value As Integer In values
            total += value
        Next
        Return total
    End Function

    Public Function ReceiveColor(value As Color) As String
        Return value.ToString()
    End Function

    <LuaName("throw")>
    Public Function Fail(message As String) As Integer
        Throw New InvalidOperationException(message)
    End Function

    Public Function Callback(action As Action(Of Integer)) As String
        If action Is Nothing Then Return "no callback"
        action.Invoke(21)
        Return "callback ok"
    End Function

    Public Function DoubleAsync(value As Integer) As Task(Of Integer)
        Return Task.FromResult(value * 2)
    End Function

    Public Overrides Function ToString() As String
        Return "Demo:" & If(Name, "")
    End Function

End Class

''' <summary>A tiny value-type sample with a Lua-visible alias.</summary>
<LuaName("point")>
Public Structure Point
    Public X As Integer
    Public Y As Integer

    Public Sub New(x As Integer, y As Integer)
        Me.X = x
        Me.Y = y
    End Sub

    Public Function Magnitude() As Double
        Return Math.Sqrt((X * X) + (Y * Y))
    End Function
End Structure

''' <summary>A closed/open generic sample for clr.generic.</summary>
Public Class Box(Of T)

    Public Property Value As T

    Public Sub New()
    End Sub

    Public Sub New(value As T)
        Me.Value = value
    End Sub

    Public Function Echo(input As T) As T
        Return input
    End Function

End Class

''' <summary>Exercises LuaName/LuaIgnore/LuaExpose attribute handling.</summary>
Public Class Selective

    <LuaExpose>
    Public Sub New()
    End Sub

    <LuaExpose>
    <LuaName("shown")>
    Public Property Visible As String = "visible"

    <LuaIgnore>
    Public Property Secret As String = "secret"

    Public Property Hidden As String = "hidden"

End Class
