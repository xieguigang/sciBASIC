Imports Microsoft.VisualBasic.ApplicationServices.VM.Lua.Language

Namespace AST

    Public MustInherit Class AstNode
        Public Property Position As SourcePosition

        Protected Sub New(Optional position As SourcePosition = Nothing)
            Me.Position = position
        End Sub
    End Class

    Public MustInherit Class Expression
        Inherits AstNode

        Protected Sub New(Optional position As SourcePosition = Nothing)
            MyBase.New(position)
        End Sub
    End Class

    Public MustInherit Class Statement
        Inherits AstNode

        Protected Sub New(Optional position As SourcePosition = Nothing)
            MyBase.New(position)
        End Sub
    End Class

    Public NotInheritable Class Chunk
        Inherits AstNode

        Public Property Body As List(Of Statement)
        Public Property IsMainChunk As Boolean

        Public Sub New(body As List(Of Statement), Optional isMainChunk As Boolean = True,
                       Optional position As SourcePosition = Nothing)
            MyBase.New(position)
            Me.Body = body
            Me.IsMainChunk = isMainChunk
        End Sub
    End Class

    Public NotInheritable Class Block
        Inherits AstNode

        Public Property Statements As List(Of Statement)

        Public Sub New(Optional statements As List(Of Statement) = Nothing, Optional position As SourcePosition = Nothing)
            MyBase.New(position)
            Me.Statements = If(statements, New List(Of Statement)())
        End Sub
    End Class

    ' ---------------- expressions ----------------

    Public NotInheritable Class NilLiteral
        Inherits Expression

        Public Sub New(Optional position As SourcePosition = Nothing)
            MyBase.New(position)
        End Sub
    End Class

    Public NotInheritable Class BooleanLiteral
        Inherits Expression

        Public Property Value As Boolean

        Public Sub New(value As Boolean, Optional position As SourcePosition = Nothing)
            MyBase.New(position)
            Me.Value = value
        End Sub
    End Class

    Public NotInheritable Class IntegerLiteral
        Inherits Expression

        Public Property Value As Long

        Public Sub New(value As Long, Optional position As SourcePosition = Nothing)
            MyBase.New(position)
            Me.Value = value
        End Sub
    End Class

    Public NotInheritable Class FloatLiteral
        Inherits Expression

        Public Property Value As Double

        Public Sub New(value As Double, Optional position As SourcePosition = Nothing)
            MyBase.New(position)
            Me.Value = value
        End Sub
    End Class

    Public NotInheritable Class StringLiteral
        Inherits Expression

        Public Property Value As Byte()

        Public Sub New(value As Byte(), Optional position As SourcePosition = Nothing)
            MyBase.New(position)
            Me.Value = value
        End Sub
    End Class

    Public NotInheritable Class VarargExpression
        Inherits Expression

        Public Sub New(Optional position As SourcePosition = Nothing)
            MyBase.New(position)
        End Sub
    End Class

    Public NotInheritable Class Identifier
        Inherits Expression

        Public Property Name As String

        Public Sub New(name As String, Optional position As SourcePosition = Nothing)
            MyBase.New(position)
            Me.Name = name
        End Sub
    End Class

    Public Enum TableFieldKind
        Positional
        Keyed
        Record
    End Enum

    Public NotInheritable Class TableField
        Public Property Kind As TableFieldKind
        Public Property Key As Expression
        Public Property Value As Expression

        Public Sub New(kind As TableFieldKind, value As Expression, Optional key As Expression = Nothing)
            Me.Kind = kind
            Me.Value = value
            Me.Key = key
        End Sub
    End Class

    Public NotInheritable Class TableConstructor
        Inherits Expression

        Public Property Fields As List(Of TableField)

        Public Sub New(fields As List(Of TableField), Optional position As SourcePosition = Nothing)
            MyBase.New(position)
            Me.Fields = fields
        End Sub
    End Class

    Public NotInheritable Class FunctionExpression
        Inherits Expression

        Public Property Parameters As List(Of String)
        Public Property IsVararg As Boolean
        Public Property Body As Block

        Public Sub New(parameters As List(Of String), isVararg As Boolean, body As Block,
                       Optional position As SourcePosition = Nothing)
            MyBase.New(position)
            Me.Parameters = parameters
            Me.IsVararg = isVararg
            Me.Body = body
        End Sub
    End Class

    Public NotInheritable Class BinaryExpression
        Inherits Expression

        Public Property Op As String
        Public Property Left As Expression
        Public Property Right As Expression

        Public Sub New(operatorText As String, left As Expression, right As Expression,
                       Optional position As SourcePosition = Nothing)
            MyBase.New(position)
            Me.Op = operatorText
            Me.Left = left
            Me.Right = right
        End Sub
    End Class

    Public NotInheritable Class UnaryExpression
        Inherits Expression

        Public Property Op As String
        Public Property Operand As Expression

        Public Sub New(operatorText As String, operand As Expression, Optional position As SourcePosition = Nothing)
            MyBase.New(position)
            Me.Op = operatorText
            Me.Operand = operand
        End Sub
    End Class

    Public NotInheritable Class MemberExpression
        Inherits Expression

        Public Property Target As Expression
        Public Property Name As String
        Public Property Separator As String

        Public Sub New(target As Expression, name As String, separator As String,
                       Optional position As SourcePosition = Nothing)
            MyBase.New(position)
            Me.Target = target
            Me.Name = name
            Me.Separator = separator
        End Sub
    End Class

    Public NotInheritable Class IndexExpression
        Inherits Expression

        Public Property Target As Expression
        Public Property Key As Expression

        Public Sub New(target As Expression, key As Expression, Optional position As SourcePosition = Nothing)
            MyBase.New(position)
            Me.Target = target
            Me.Key = key
        End Sub
    End Class

    Public NotInheritable Class CallExpression
        Inherits Expression

        Public Property Callee As Expression
        Public Property Arguments As List(Of Expression)
        Public Property MethodName As String

        Public Sub New(callee As Expression, arguments As List(Of Expression),
                       Optional methodName As String = Nothing,
                       Optional position As SourcePosition = Nothing)
            MyBase.New(position)
            Me.Callee = callee
            Me.Arguments = arguments
            Me.MethodName = methodName
        End Sub
    End Class

    Public NotInheritable Class ParenthesizedExpression
        Inherits Expression

        Public Property Value As Expression

        Public Sub New(value As Expression, Optional position As SourcePosition = Nothing)
            MyBase.New(position)
            Me.Value = value
        End Sub
    End Class

    ' ---------------- statements ----------------

    Public NotInheritable Class AssignmentStatement
        Inherits Statement

        Public Property Targets As List(Of Expression)
        Public Property Values As List(Of Expression)

        Public Sub New(targets As List(Of Expression), values As List(Of Expression),
                       Optional position As SourcePosition = Nothing)
            MyBase.New(position)
            Me.Targets = targets
            Me.Values = values
        End Sub
    End Class

    Public NotInheritable Class LocalStatement
        Inherits Statement

        Public Property Names As List(Of String)
        Public Property Attributes As List(Of String)
        Public Property Values As List(Of Expression)

        Public Sub New(names As List(Of String), values As List(Of Expression),
                       Optional attributes As List(Of String) = Nothing,
                       Optional position As SourcePosition = Nothing)
            MyBase.New(position)
            Me.Names = names
            Me.Values = values
            Me.Attributes = If(attributes, New List(Of String)())
        End Sub
    End Class

    Public NotInheritable Class CallStatement
        Inherits Statement

        Public Property Expression As CallExpression

        Public Sub New(callExpression As CallExpression, Optional position As SourcePosition = Nothing)
            MyBase.New(position)
            Me.Expression = callExpression
        End Sub
    End Class

    Public NotInheritable Class DoStatement
        Inherits Statement

        Public Property Body As Block

        Public Sub New(body As Block, Optional position As SourcePosition = Nothing)
            MyBase.New(position)
            Me.Body = body
        End Sub
    End Class

    Public NotInheritable Class IfClause
        Public Property Condition As Expression
        Public Property Body As Block

        Public Sub New(condition As Expression, body As Block)
            Me.Condition = condition
            Me.Body = body
        End Sub
    End Class

    Public NotInheritable Class IfStatement
        Inherits Statement

        Public Property Clauses As List(Of IfClause)
        Public Property ElseBody As Block

        Public Sub New(clauses As List(Of IfClause), elseBody As Block, Optional position As SourcePosition = Nothing)
            MyBase.New(position)
            Me.Clauses = clauses
            Me.ElseBody = elseBody
        End Sub
    End Class

    Public NotInheritable Class WhileStatement
        Inherits Statement

        Public Property Condition As Expression
        Public Property Body As Block

        Public Sub New(condition As Expression, body As Block, Optional position As SourcePosition = Nothing)
            MyBase.New(position)
            Me.Condition = condition
            Me.Body = body
        End Sub
    End Class

    Public NotInheritable Class RepeatStatement
        Inherits Statement

        Public Property Body As Block
        Public Property Condition As Expression

        Public Sub New(body As Block, condition As Expression, Optional position As SourcePosition = Nothing)
            MyBase.New(position)
            Me.Body = body
            Me.Condition = condition
        End Sub
    End Class

    Public NotInheritable Class NumericForStatement
        Inherits Statement

        Public Property Name As String
        Public Property Start As Expression
        Public Property Finish As Expression
        Public Property StepValue As Expression
        Public Property Body As Block

        Public Sub New(name As String, start As Expression, finish As Expression, stepValue As Expression,
                       body As Block, Optional position As SourcePosition = Nothing)
            MyBase.New(position)
            Me.Name = name
            Me.Start = start
            Me.Finish = finish
            Me.StepValue = stepValue
            Me.Body = body
        End Sub
    End Class

    Public NotInheritable Class GenericForStatement
        Inherits Statement

        Public Property Names As List(Of String)
        Public Property Iterators As List(Of Expression)
        Public Property Body As Block

        Public Sub New(names As List(Of String), iterators As List(Of Expression), body As Block,
                       Optional position As SourcePosition = Nothing)
            MyBase.New(position)
            Me.Names = names
            Me.Iterators = iterators
            Me.Body = body
        End Sub
    End Class

    Public NotInheritable Class FunctionStatement
        Inherits Statement

        Public Property Name As Expression
        Public Property Parameters As List(Of String)
        Public Property IsVararg As Boolean
        Public Property Body As Block

        Public Sub New(name As Expression, parameters As List(Of String), isVararg As Boolean, body As Block,
                       Optional position As SourcePosition = Nothing)
            MyBase.New(position)
            Me.Name = name
            Me.Parameters = parameters
            Me.IsVararg = isVararg
            Me.Body = body
        End Sub
    End Class

    Public NotInheritable Class LocalFunctionStatement
        Inherits Statement

        Public Property Name As String
        Public Property Parameters As List(Of String)
        Public Property IsVararg As Boolean
        Public Property Body As Block

        Public Sub New(name As String, parameters As List(Of String), isVararg As Boolean, body As Block,
                       Optional position As SourcePosition = Nothing)
            MyBase.New(position)
            Me.Name = name
            Me.Parameters = parameters
            Me.IsVararg = isVararg
            Me.Body = body
        End Sub
    End Class

    Public NotInheritable Class ReturnStatement
        Inherits Statement

        Public Property Values As List(Of Expression)

        Public Sub New(values As List(Of Expression), Optional position As SourcePosition = Nothing)
            MyBase.New(position)
            Me.Values = values
        End Sub
    End Class

    Public NotInheritable Class BreakStatement
        Inherits Statement

        Public Sub New(Optional position As SourcePosition = Nothing)
            MyBase.New(position)
        End Sub
    End Class

    Public NotInheritable Class GotoStatement
        Inherits Statement

        Public Property Label As String

        Public Sub New(label As String, Optional position As SourcePosition = Nothing)
            MyBase.New(position)
            Me.Label = label
        End Sub
    End Class

    Public NotInheritable Class LabelStatement
        Inherits Statement

        Public Property Name As String

        Public Sub New(name As String, Optional position As SourcePosition = Nothing)
            MyBase.New(position)
            Me.Name = name
        End Sub
    End Class

    ''' <summary>
    ''' Non-standard top-level CLR import: import Namespace.Name as alias from "assembly.dll".
    ''' The runtime first tries a namespace, then a type with the same dotted name.
    ''' </summary>
    Public NotInheritable Class ImportStatement
        Inherits Statement

        Public Property Name As String
        Public Property AliasName As String
        Public Property Specifier As String

        Public Sub New(name As String, [alias] As String, specifier As String,
                       Optional position As SourcePosition = Nothing)
            MyBase.New(position)
            Me.Name = name
            Me.AliasName = [alias]
            Me.Specifier = specifier
        End Sub
    End Class

End Namespace
