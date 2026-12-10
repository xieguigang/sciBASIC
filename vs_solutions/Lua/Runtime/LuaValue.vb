Imports System.Collections.Generic
Imports System.Globalization
Imports System.Runtime.CompilerServices

Namespace Runtime

    Public Enum LuaValueKind
        Nil
        Bool
        Int
        Float
        Str
        TableValue
        FunctionValue
        ThreadValue
        UserDataValue
    End Enum

    ''' <summary>Tagged union for every Lua value.</summary>
    Public Structure LuaValue
        Public ReadOnly Kind As LuaValueKind

        Private m_boolean As Boolean
        Private m_integer As Long
        Private m_number As Double
        Private m_string As LuaString
        Private m_table As LuaTable
        Private m_callable As ILuaCallable
        Private m_thread As LuaThread
        Private m_userData As LuaUserData

        Public Shared ReadOnly Property Nil As LuaValue
            Get
                Return New LuaValue(LuaValueKind.Nil)
            End Get
        End Property

        Private Sub New(kind As LuaValueKind)
            Me.Kind = kind
            m_boolean = False
            m_integer = 0
            m_number = 0
            m_string = Nothing
            m_table = Nothing
            m_callable = Nothing
            m_thread = Nothing
            m_userData = Nothing
        End Sub

        Public Shared Function FromNil() As LuaValue
            Return Nil
        End Function

        Public Shared Function FromBoolean(value As Boolean) As LuaValue
            Dim result As New LuaValue(LuaValueKind.Bool)
            result.m_boolean = value
            Return result
        End Function

        Public Shared Function FromInteger(value As Long) As LuaValue
            Dim result As New LuaValue(LuaValueKind.Int)
            result.m_integer = value
            Return result
        End Function

        Public Shared Function FromNumber(value As Double) As LuaValue
            Dim result As New LuaValue(LuaValueKind.Float)
            result.m_number = value
            Return result
        End Function

        Public Shared Function FromString(value As String) As LuaValue
            Dim result As New LuaValue(LuaValueKind.Str)
            result.m_string = LuaString.FromText(value)
            Return result
        End Function

        Public Shared Function FromString(value As Byte()) As LuaValue
            Dim result As New LuaValue(LuaValueKind.Str)
            result.m_string = LuaString.FromBytes(value)
            Return result
        End Function

        Public Shared Function FromString(value As LuaString) As LuaValue
            Dim result As New LuaValue(LuaValueKind.Str)
            result.m_string = value
            Return result
        End Function

        Public Shared Function FromTable(value As LuaTable) As LuaValue
            Dim result As New LuaValue(LuaValueKind.TableValue)
            result.m_table = value
            Return result
        End Function

        Public Shared Function FromCallable(value As ILuaCallable) As LuaValue
            Dim result As New LuaValue(LuaValueKind.FunctionValue)
            result.m_callable = value
            Return result
        End Function

        Public Shared Function FromNative(name As String, handler As LuaNativeFunction.NativeHandler) As LuaValue
            Return FromCallable(New LuaNativeFunction(name, handler))
        End Function

        Public Shared Function FromNative(name As String, handler As Func(Of LuaState, LuaValue(), LuaValue)) As LuaValue
            Return FromCallable(New LuaNativeFunction(name,
                Function(state As LuaState, arguments As LuaValue()) As LuaValue()
                    Return New LuaValue() {handler(state, arguments)}
                End Function))
        End Function

        Public Shared Function FromThread(value As LuaThread) As LuaValue
            Dim result As New LuaValue(LuaValueKind.ThreadValue)
            result.m_thread = value
            Return result
        End Function

        Public Shared Function FromUserData(value As LuaUserData) As LuaValue
            Dim result As New LuaValue(LuaValueKind.UserDataValue)
            result.m_userData = value
            Return result
        End Function

        ''' <summary>Converts a host value to Lua, keeping CLR proxying to the interop layer.</summary>
        Public Shared Function FromObject(value As Object) As LuaValue
            If value Is Nothing Then Return Nil
            If TypeOf value Is LuaValue Then Return DirectCast(value, LuaValue)
            If TypeOf value Is LuaString Then Return FromString(DirectCast(value, LuaString))
            If TypeOf value Is String Then Return FromString(DirectCast(value, String))
            If TypeOf value Is Boolean Then Return FromBoolean(DirectCast(value, Boolean))
            If TypeOf value Is SByte OrElse TypeOf value Is Byte OrElse
               TypeOf value Is Short OrElse TypeOf value Is UShort OrElse
               TypeOf value Is Integer OrElse TypeOf value Is UInteger OrElse
               TypeOf value Is Long Then Return FromInteger(Convert.ToInt64(value, CultureInfo.InvariantCulture))
            If TypeOf value Is ULong Then
                Dim ul = DirectCast(value, ULong)
                If ul <= Long.MaxValue Then Return FromInteger(CLng(ul))
                Return FromNumber(CDbl(ul))
            End If
            If TypeOf value Is Single OrElse TypeOf value Is Double OrElse TypeOf value Is Decimal Then
                Return FromNumber(Convert.ToDouble(value, CultureInfo.InvariantCulture))
            End If
            If TypeOf value Is LuaTable Then Return FromTable(DirectCast(value, LuaTable))
            If TypeOf value Is ILuaCallable Then Return FromCallable(DirectCast(value, ILuaCallable))
            If TypeOf value Is LuaThread Then Return FromThread(DirectCast(value, LuaThread))
            If TypeOf value Is LuaUserData Then Return FromUserData(DirectCast(value, LuaUserData))
            Return FromString(value.ToString())
        End Function

        Public ReadOnly Property AsBoolean As Boolean
            Get
                Return m_boolean
            End Get
        End Property

        Public ReadOnly Property AsInteger As Long
            Get
                If Kind = LuaValueKind.Float Then Return CLng(Math.Truncate(m_number))
                Return m_integer
            End Get
        End Property

        Public ReadOnly Property AsDouble As Double
            Get
                If Kind = LuaValueKind.Int Then Return CDbl(m_integer)
                Return m_number
            End Get
        End Property

        Public ReadOnly Property AsString As LuaString
            Get
                Return m_string
            End Get
        End Property

        Public ReadOnly Property AsTable As LuaTable
            Get
                Return m_table
            End Get
        End Property

        Public ReadOnly Property AsCallable As ILuaCallable
            Get
                Return m_callable
            End Get
        End Property

        Public ReadOnly Property AsThread As LuaThread
            Get
                Return m_thread
            End Get
        End Property

        Public ReadOnly Property AsUserData As LuaUserData
            Get
                Return m_userData
            End Get
        End Property

        Public ReadOnly Property IsNil As Boolean
            Get
                Return Kind = LuaValueKind.Nil
            End Get
        End Property

        Public ReadOnly Property IsInteger As Boolean
            Get
                Return Kind = LuaValueKind.Int
            End Get
        End Property

        Public ReadOnly Property IsNumber As Boolean
            Get
                Return Kind = LuaValueKind.Int OrElse Kind = LuaValueKind.Float
            End Get
        End Property

        Public ReadOnly Property IsString As Boolean
            Get
                Return Kind = LuaValueKind.Str
            End Get
        End Property

        Public Function Truthy() As Boolean
            Return Kind <> LuaValueKind.Nil AndAlso Not (Kind = LuaValueKind.Bool AndAlso Not m_boolean)
        End Function

        Public Overrides Function ToString() As String
            Select Case Kind
                Case LuaValueKind.Nil
                    Return "nil"
                Case LuaValueKind.Bool
                    Return If(m_boolean, "true", "false")
                Case LuaValueKind.Int
                    Return m_integer.ToString(CultureInfo.InvariantCulture)
                Case LuaValueKind.Float
                    If Double.IsNaN(m_number) Then Return "nan"
                    If Double.IsPositiveInfinity(m_number) Then Return "inf"
                    If Double.IsNegativeInfinity(m_number) Then Return "-inf"
                    Return m_number.ToString("R", CultureInfo.InvariantCulture)
                Case LuaValueKind.Str
                    Return If(m_string Is Nothing, "", m_string.Text)
                Case LuaValueKind.TableValue
                    Return "table: " & System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(m_table).ToString("X", CultureInfo.InvariantCulture)
                Case LuaValueKind.FunctionValue
                    Return If(m_callable Is Nothing, "function", m_callable.ToString())
                Case LuaValueKind.ThreadValue
                    Return "thread"
                Case LuaValueKind.UserDataValue
                    Return If(m_userData Is Nothing, "userdata", m_userData.DisplayString())
                Case Else
                    Return "nil"
            End Select
        End Function

        Public Overrides Function GetHashCode() As Integer
            Select Case Kind
                Case LuaValueKind.Bool
                    Return If(m_boolean, 1, 2)
                Case LuaValueKind.Int
                    Return m_integer.GetHashCode()
                Case LuaValueKind.Float
                    If m_number = Math.Truncate(m_number) AndAlso m_number >= Long.MinValue AndAlso m_number <= Long.MaxValue Then
                        Return CLng(m_number).GetHashCode()
                    End If
                    Return m_number.GetHashCode()
                Case LuaValueKind.Str
                    Return If(m_string Is Nothing, 0, m_string.GetHashCode())
                Case LuaValueKind.TableValue
                    Return If(m_table Is Nothing, 0, System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(m_table))
                Case LuaValueKind.FunctionValue
                    Return If(m_callable Is Nothing, 0, System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(m_callable))
                Case LuaValueKind.ThreadValue
                    Return If(m_thread Is Nothing, 0, System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(m_thread))
                Case LuaValueKind.UserDataValue
                    Return If(m_userData Is Nothing, 0, System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(m_userData))
                Case Else
                    Return 0
            End Select
        End Function

        Public Overrides Function Equals(obj As Object) As Boolean
            If TypeOf obj IsNot LuaValue Then Return False
            Return SameValue(Me, DirectCast(obj, LuaValue))
        End Function

        Public Shared Function SameValue(left As LuaValue, right As LuaValue) As Boolean
            If left.Kind <> right.Kind Then
                If left.IsNumber AndAlso right.IsNumber Then Return NumberEquals(left, right)
                Return False
            End If

            Select Case left.Kind
                Case LuaValueKind.Nil
                    Return True
                Case LuaValueKind.Bool
                    Return left.m_boolean = right.m_boolean
                Case LuaValueKind.Int
                    Return left.m_integer = right.m_integer
                Case LuaValueKind.Float
                    Return left.m_number = right.m_number
                Case LuaValueKind.Str
                    Return left.m_string = right.m_string
                Case LuaValueKind.TableValue
                    Return Object.ReferenceEquals(left.m_table, right.m_table)
                Case LuaValueKind.FunctionValue
                    Return Object.ReferenceEquals(left.m_callable, right.m_callable)
                Case LuaValueKind.ThreadValue
                    Return Object.ReferenceEquals(left.m_thread, right.m_thread)
                Case LuaValueKind.UserDataValue
                    If Object.ReferenceEquals(left.m_userData, right.m_userData) Then Return True
                    If left.m_userData Is Nothing OrElse right.m_userData Is Nothing Then Return False
                    Return left.m_userData.IdentityEquals(right.m_userData)
                Case Else
                    Return False
            End Select
        End Function

        Private Shared Function NumberEquals(left As LuaValue, right As LuaValue) As Boolean
            Dim a As Double
            Dim b As Double
            If left.Kind = LuaValueKind.Int Then a = CDbl(left.m_integer) Else a = left.m_number
            If right.Kind = LuaValueKind.Int Then b = CDbl(right.m_integer) Else b = right.m_number
            Return a = b
        End Function


        Public Shared Operator =(left As LuaValue, right As LuaValue) As Boolean
            Return SameValue(left, right)
        End Operator

        Public Shared Operator <>(left As LuaValue, right As LuaValue) As Boolean
            Return Not SameValue(left, right)
        End Operator

        Public Shared Widening Operator CType(value As Boolean) As LuaValue
            Return FromBoolean(value)
        End Operator

        Public Shared Widening Operator CType(value As Long) As LuaValue
            Return FromInteger(value)
        End Operator

        Public Shared Widening Operator CType(value As Integer) As LuaValue
            Return FromInteger(CLng(value))
        End Operator

        Public Shared Widening Operator CType(value As Double) As LuaValue
            Return FromNumber(value)
        End Operator

        Public Shared Widening Operator CType(value As String) As LuaValue
            Return FromString(value)
        End Operator

        Public Shared Widening Operator CType(value As LuaString) As LuaValue
            Return FromString(value)
        End Operator

        Public Shared Widening Operator CType(value As LuaTable) As LuaValue
            Return FromTable(value)
        End Operator


        Public Shared Widening Operator CType(value As LuaThread) As LuaValue
            Return FromThread(value)
        End Operator

        Public Shared Widening Operator CType(value As LuaUserData) As LuaValue
            Return FromUserData(value)
        End Operator

        ''' <summary>Convenience conversion used by native functions that return one value.</summary>
        Public Shared Widening Operator CType(value As LuaValue) As LuaValue()
            Return New LuaValue() {value}
        End Operator
    End Structure

End Namespace
