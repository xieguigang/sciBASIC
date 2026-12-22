#Region "Microsoft.VisualBasic::llvm\IR\NamespaceDoc.vb"

    ' Author:
    '
    '       xieguigang (xie.guigang@live.com)
    '
    ' Copyright (c) 2018 GPL3 Licensed

#End Region

Namespace LLVM.IR

    ''' <summary>
    ''' Language-agnostic LLVM IR abstract syntax tree. A lexer/parser for any
    ''' source language can construct <see cref="IRModule"/> objects through the
    ''' object model or <see cref="IRModuleBuilder"/>, render valid LLVM IR text
    ''' with <see cref="IRModule.ToString"/>, and compile them to native programs
    ''' through the LLVM C API interop in <see cref="LLVMCompiler"/>.
    ''' </summary>
    Module NamespaceDoc
    End Module
End Namespace
