Namespace SVM

    Public Module Script

        Public Function getKernel(name As String) As KernelType
            If name Is Nothing Then
                Return KernelType.RBF
            End If

            Select Case name.ToLower
                Case "linear" : Return KernelType.LINEAR
                Case "poly", "polynomial" : Return KernelType.POLY
                Case "sigmoid" : Return KernelType.SIGMOID
                Case "rbf", "radial" : Return KernelType.RBF

                Case Else
                    Call $"unknown kernel type '{name}', use the RBF kernel as default.".warning
                    Return KernelType.RBF
            End Select
        End Function
    End Module
End Namespace