Namespace Runtime

    ''' <summary>
    ''' A host-issued request termination signal. Unlike a JavaScript exception this
    ''' signal is neither converted by the CLR bridge nor catchable by script code,
    ''' and it skips script <c>finally</c> blocks while unwinding to the host.
    ''' </summary>
    Public NotInheritable Class HostTerminationSignal
        Inherits Exception

        Public Sub New(Optional message As String = "script host terminated the current request")
            MyBase.New(message)
        End Sub

    End Class

End Namespace
