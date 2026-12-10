Imports System.Runtime.CompilerServices
Imports Microsoft.VisualBasic.Linq
Imports Microsoft.VisualBasic.Serialization.JSON
Imports any = Microsoft.VisualBasic.Scripting

Public Module cast

    <Extension>
    Public Function as_string(x As Array) As String()
        Return x.AsObjectEnumerator.Select(Function(o) any.ToString(o)).ToArray
    End Function

    <Extension>
    Public Function json_str(Of T)(x As T, Optional indent As Boolean = False) As String
        Return x.GetJson(indent:=indent)
    End Function

    ''' <summary>
    ''' 按**运行时类型**把对象序列化为 JSON 文本。
    ''' <para>
    ''' 与上面的泛型版本相比，这个重载不需要调用方给出类型参数，因此
    ''' 无法做泛型推断的脚本宿主（Lua）也能直接调用：``stdlib.cast.json_str(obj)``。
    ''' </para>
    ''' </summary>
    ''' <param name="x">任意对象</param>
    ''' <param name="indent">是否缩进输出</param>
    Public Function json_str(x As Object, Optional indent As Boolean = False) As String
        Return JsonContract.GetObjectJson(x, indent:=indent)
    End Function

    Public Function parse_json(Of T)(json_str As String) As T
        Return json_str.LoadJSON(Of T)
    End Function

End Module
