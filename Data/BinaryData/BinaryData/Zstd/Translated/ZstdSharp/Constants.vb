Namespace ZstdSharp
    Friend Class Constants
        'NOTE: https://docs.microsoft.com/en-us/dotnet/framework/configure-apps/file-schema/runtime/gcallowverylargeobjects-element#remarks
        'NOTE: https://github.com/dotnet/runtime/blob/v5.0.0-rtm.20519.4/src/libraries/System.Private.CoreLib/src/System/Array.cs#L27
        Public Const MaxByteArrayLength As ULong = &H7FFFFFC7
    End Class
End Namespace
