Imports System.Runtime.CompilerServices
Imports Microsoft.VisualBasic.Linq

Namespace ComponentModel.DataSourceModel

    Public Class ProfileMatrix

        ReadOnly counts As New Dictionary(Of String, Dictionary(Of String, Integer))

        Public ReadOnly Property names As IEnumerable(Of String)
            <MethodImpl(MethodImplOptions.AggressiveInlining)>
            Get
                Return counts.Keys
            End Get
        End Property

        Public ReadOnly Property terms As IEnumerable(Of String)
            <MethodImpl(MethodImplOptions.AggressiveInlining)>
            Get
                Return counts.Values _
                    .Select(Function(a) a.Keys) _
                    .IteratesALL _
                    .Distinct
            End Get
        End Property

        Default Public ReadOnly Property Item(name As String) As Dictionary(Of String, Integer)
            <MethodImpl(MethodImplOptions.AggressiveInlining)>
            Get
                Return counts.TryGetValue(name)
            End Get
        End Property

        <MethodImpl(MethodImplOptions.AggressiveInlining)>
        Public Sub Add(name As String, counts As Dictionary(Of String, Integer))
            Me.counts(name) = counts
        End Sub

        <MethodImpl(MethodImplOptions.AggressiveInlining)>
        Public Function HasKey(name As String) As Boolean
            Return counts.ContainsKey(name)
        End Function

        <MethodImpl(MethodImplOptions.AggressiveInlining)>
        Public Function TryGetValue(name As String, ByRef val As Dictionary(Of String, Integer)) As Boolean
            Return counts.TryGetValue(name, val)
        End Function

        Public Overrides Function ToString() As String
            Return $"{counts.Count} profiles with {terms.Count} terms"
        End Function
    End Class
End Namespace