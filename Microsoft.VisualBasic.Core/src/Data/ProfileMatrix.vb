Imports Microsoft.VisualBasic.Linq

Namespace ComponentModel.DataSourceModel

    Public Class ProfileMatrix

        ReadOnly counts As New Dictionary(Of String, Dictionary(Of String, Integer))

        Public ReadOnly Property names As IEnumerable(Of String)
            Get
                Return counts.Keys
            End Get
        End Property

        Public ReadOnly Property terms As IEnumerable(Of String)
            Get
                Return counts.Values _
                    .Select(Function(a) a.Keys) _
                    .IteratesALL _
                    .Distinct
            End Get
        End Property

        Default Public ReadOnly Property Item(name As String) As Dictionary(Of String, Integer)
            Get
                Return counts.TryGetValue(name)
            End Get
        End Property

        Public Sub Add(name As String, counts As Dictionary(Of String, Integer))
            Me.counts(name) = counts
        End Sub

        Public Function HasKey(name As String) As Boolean
            Return counts.ContainsKey(name)
        End Function

        Public Overrides Function ToString() As String
            Return $"{counts.Count} profiles with {terms.Count} terms"
        End Function
    End Class
End Namespace