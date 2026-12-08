Imports System

Module Program
    Sub Main()
        ' Deliberate semantic error: MissingType is not declared anywhere.
        Dim value As MissingType = Nothing
        Console.WriteLine(value)
    End Sub
End Module
