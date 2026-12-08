Imports System

Module Program
    Sub Main()
        ' Deliberate syntax error: the As clause has no type name.
        Dim value As = 1
        Console.WriteLine(value)
    End Sub
End Module
