Option Strict On

Imports System

Namespace Runtime.Interop

    ''' <summary>
    ''' Renames a CLR member for Lua access. Without this attribute member names are
    ''' matched exactly (no implicit PascalCase/camelCase mapping).
    ''' </summary>
    <AttributeUsage(AttributeTargets.Property Or AttributeTargets.Field Or
                    AttributeTargets.Method Or AttributeTargets.Constructor Or
                    AttributeTargets.Class Or AttributeTargets.Struct,
                    AllowMultiple:=False, Inherited:=True)>
    Public NotInheritable Class LuaNameAttribute
        Inherits Attribute

        ''' <summary>The Lua-visible member name.</summary>
        Public ReadOnly Property Name As String

        Public Sub New(name As String)
            Me.Name = name
        End Sub

    End Class

    ''' <summary>Hides a CLR member from Lua while keeping it available to host code.</summary>
    <AttributeUsage(AttributeTargets.Property Or AttributeTargets.Field Or
                    AttributeTargets.Method Or AttributeTargets.Constructor Or
                    AttributeTargets.Class Or AttributeTargets.Struct,
                    AllowMultiple:=False, Inherited:=True)>
    Public NotInheritable Class LuaIgnoreAttribute
        Inherits Attribute
    End Class

    ''' <summary>
    ''' Opts one member into Lua access. As soon as any member of a type carries this
    ''' attribute the type switches to whitelist mode; only marked members stay visible
    ''' unless <see cref="LuaInterop.ExplicitOnly"/> is disabled and no marked member exists.
    ''' </summary>
    <AttributeUsage(AttributeTargets.Property Or AttributeTargets.Field Or
                    AttributeTargets.Method Or AttributeTargets.Constructor,
                    AllowMultiple:=False, Inherited:=True)>
    Public NotInheritable Class LuaExposeAttribute
        Inherits Attribute
    End Class

End Namespace
