' Licensed to the .NET Foundation under one or more agreements.
' The .NET Foundation licenses this file to you under the MIT license.

#If Not NET5_0_OR_GREATER
Namespace System.Runtime.CompilerServices
    ''' <summary>
    ''' Used to indicate to the compiler that the <c>.locals init</c> flag should not be set in method headers.
    ''' </summary>
    ''' <remarks>Internal copy of the .NET 5 attribute.</remarks>
    <AttributeUsage(AttributeTargets.[Module] Or AttributeTargets.Class Or AttributeTargets.Struct Or AttributeTargets.Interface Or AttributeTargets.Constructor Or AttributeTargets.Method Or AttributeTargets.Property Or AttributeTargets.Event, Inherited:=False)>
    Friend NotInheritable Class SkipLocalsInitAttribute
        Inherits Attribute
    End Class
End Namespace
#End If
