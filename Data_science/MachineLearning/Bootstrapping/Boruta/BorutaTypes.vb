#Region "Microsoft.VisualBasic::Boruta::Types"

    ' Boruta all-relevant feature selection for sciBASIC#.
    ' Copyright (c) 2026 sciBASIC.NET Foundation, GPL3 Licensed.

#End Region

Imports System

Namespace Boruta

    ''' <summary>
    ''' The kind of the target variable used by the Boruta feature selector.
    ''' </summary>
    Public Enum BorutaTask
        ''' <summary>
        ''' Infer the task from the label vector: at most three distinct
        ''' integer-like values are treated as classification, otherwise regression.
        ''' </summary>
        Auto
        ''' <summary>
        ''' Classification. Two or three classes are supported by the underlying
        ''' random forest implementation.
        ''' </summary>
        Classification
        ''' <summary>
        ''' Regression on continuous target values.
        ''' </summary>
        Regression
    End Enum

    ''' <summary>
    ''' The statistical decision made for one original feature.
    ''' </summary>
    Public Enum BorutaDecision
        ''' <summary>
        ''' The feature performs significantly better than the shadow features.
        ''' </summary>
        Confirmed
        ''' <summary>
        ''' The feature can not be distinguished from shadow features yet.
        ''' </summary>
        Tentative
        ''' <summary>
        ''' The feature performs significantly worse than the shadow features.
        ''' </summary>
        Rejected
    End Enum

    ''' <summary>
    ''' Default values shared by the Boruta algorithm implementation.
    ''' </summary>
    Friend Module BorutaDefaults

        ''' <summary>Significance level of the binomial tests.</summary>
        Friend Const Alpha As Double = 0.05R

        ''' <summary>Maximum number of Boruta iterations.</summary>
        Friend Const MaxIter As Integer = 100

        ''' <summary>Number of single-tree forests sampled per iteration.</summary>
        Friend Const Estimators As Integer = 50

        ''' <summary>Tolerance used when a standard deviation is treated as zero.</summary>
        Friend Const Epsilon As Double = 0.000000000001R

    End Module

End Namespace
