#Region "Microsoft.VisualBasic::3c160dd335150fa9d776e486883b7074, Microsoft.VisualBasic.Core\src\Extensions\Reflection\EnumHelpers.vb"

    ' Author:
    ' 
    '       asuka (amethyst.asuka@gcmodeller.org)
    '       xie (genetics@smrucc.org)
    '       xieguigang (xie.guigang@live.com)
    ' 
    ' Copyright (c) 2018 GPL3 Licensed
    ' 
    ' 
    ' GNU GENERAL PUBLIC LICENSE (GPL3)
    ' 
    ' 
    ' This program is free software: you can redistribute it and/or modify
    ' it under the terms of the GNU General Public License as published by
    ' the Free Software Foundation, either version 3 of the License, or
    ' (at your option) any later version.
    ' 
    ' This program is distributed in the hope that it will be useful,
    ' but WITHOUT ANY WARRANTY; without even the implied warranty of
    ' MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the
    ' GNU General Public License for more details.
    ' 
    ' You should have received a copy of the GNU General Public License
    ' along with this program. If not, see <http://www.gnu.org/licenses/>.



    ' /********************************************************************************/

    ' Summaries:


    ' Code Statistics:

    '   Total Lines: 139
    '    Code Lines: 82 (58.99%)
    ' Comment Lines: 37 (26.62%)
    '    - Xml Docs: 94.59%
    ' 
    '   Blank Lines: 20 (14.39%)
    '     File Size: 5.17 KB


    ' Module EnumHelpers
    ' 
    '     Function: Description, Enums, FlagCombinationDescription, (+2 Overloads) GetAllEnumFlags
    ' 
    ' /********************************************************************************/

#End Region

Imports System.ComponentModel
Imports System.Reflection
Imports System.Collections.Concurrent
Imports System.Runtime.CompilerServices
Imports Microsoft.VisualBasic.Language
Imports Microsoft.VisualBasic.Linq
Imports Microsoft.VisualBasic.My
Imports Microsoft.VisualBasic.ComponentModel.DataSourceModel

Public Module EnumHelpers

    ''' <summary>
    ''' Get array value from the input flaged enum <paramref name="value"/>.
    ''' </summary>
    ''' <typeparam name="T"></typeparam>
    ''' <param name="value"></param>
    ''' <returns></returns>
    Public Function GetAllEnumFlags(Of T As Structure)(value As T) As T()
        Dim type As Type = GetType(T)
        Dim enumValue As [Enum] = CType(CObj(value), [Enum])
        Dim array As T() = GetAllEnumFlags(enumValue, type) _
            .Select(Function(e)
                        Return DirectCast(CObj(e), T)
                    End Function) _
            .ToArray

        Return array
    End Function

    ''' <summary>
    ''' Get array value from the input flaged enum <paramref name="enumValue"/>.
    ''' </summary>
    ''' <returns></returns>
    Public Iterator Function GetAllEnumFlags(enumValue As [Enum], type As Type) As IEnumerable(Of [Enum])
        For Each flag As [Enum] In type _
            .GetEnumValues _
            .AsObjectEnumerator _
            .Select(Function(o) CType(CObj(o), [Enum]))

            If enumValue.HasFlag(flag) Then
                Yield flag
            End If
        Next
    End Function

    ''' <summary>
    ''' Enumerate all of the enum values in the specific <see cref="System.Enum"/> type data.
    ''' (只允许枚举类型，其他的都返回空集合)
    ''' </summary>
    ''' <typeparam name="T">泛型类型约束只允许枚举类型，其他的都返回空集合</typeparam>
    ''' <returns></returns>
    Public Function Enums(Of T As Structure)() As T()
        Dim enumType As Type = GetType(T)

        If Not enumType.IsInheritsFrom(GetType([Enum])) Then
            Return Nothing
        Else
            Dim enumsCache As Dictionary(Of Type, Array) = SingletonHolder(Of Dictionary(Of Type, Array)).Instance

            If Not enumsCache.ContainsKey(enumType) Then
                enumsCache(enumType) = enumType _
                    .GetEnumValues _
                    .AsObjectEnumerator _
                    .Select(Function([enum]) DirectCast([enum], T)) _
                    .ToArray
            End If
        End If

        Dim enumValues As T() = SingletonHolder(Of Dictionary(Of Type, Array)) _
            .Instance _
            .Item(enumType)

        Return enumValues
    End Function

    Public Function ParseEnum(Of T As Structure)(str As String) As T
        Return EnumNamesAttribute.ParseEnum(Of T)(str)
    End Function

    ''' <summary>
    ''' Get the description data from a enum type value, if the target have no 
    ''' <see cref="DescriptionAttribute"></see> attribute data
    ''' then function will return the string value from the ToString() function.
    ''' </summary>
    ''' <param name="value"></param>
    ''' <param name="deli">
    ''' a delimiter string for join multiple flag enumeration value theirs enum string
    ''' </param>
    ''' <returns>
    ''' this function always returns a non-null string value:
    ''' 
    ''' for thoese enum member which it has been tagged with <see cref="DescriptionAttribute"/>, 
    ''' the description data string will returns from this function;
    ''' otherwise the string value from the enum member its toString() function will be returned.
    ''' </returns>
    ''' <remarks>
    ''' this extension function has an internal cache table for get the description
    ''' text of a given enum value.
    ''' 
    ''' the cache is a <see cref="ConcurrentDictionary(Of Object, String)"/> because the
    ''' parallel model training (for example the GeneTree per gene fitting) will call this
    ''' function from multiple threads at the same time: a plain Dictionary raises
    ''' "An item with the same key has already been added" or even corrupts its internal
    ''' state under that access pattern.
    ''' </remarks>
    <Extension>
    Public Function Description(value As [Enum], Optional deli$ = "|") As String
        Static descriptionCache As New ConcurrentDictionary(Of Object, String)

        Return descriptionCache.GetOrAdd(value, Function(key) computeDescription(key, deli))
    End Function

    ''' <summary>
    ''' 计算一个枚举值的描述文本（缓存未命中时执行）
    ''' </summary>
    Private Function computeDescription(value As [Enum], deli$) As String
        Dim type As Type = value.GetType()
        Dim s As String = value.ToString
        Dim memInfos As MemberInfo() = type.GetMember(name:=s)
        Dim result As String

        If memInfos.IsNullOrEmpty Then
            ' 当枚举类型为OR组合的时候，得到的是一个数字
            If s.IsPattern("\d+") Then
                result = FlagCombinationDescription(flag:=CLng(s), type:=type, deli:=deli)
            Else
                result = s
            End If
        Else
            result = memInfos _
                .First _
                .Description([default]:=s)
        End If

        Return result
    End Function

    Public Function FlagCombinationDescription(flag As Long, type As Type, deli$) As String
        Dim flags As New List(Of [Enum])
        Dim flagValue As Long

        For Each member In type.GetFields.Where(Function(field) field.FieldType Is type)
            flagValue = CLng(member.GetValue(Nothing))

            If flag And flagValue = flagValue Then
                flags += CType(member.GetValue(Nothing), [Enum])
            End If
        Next

        Return flags.Select(AddressOf Description).JoinBy(deli)
    End Function
End Module
