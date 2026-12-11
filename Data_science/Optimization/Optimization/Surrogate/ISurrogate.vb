' /********************************************************************************/
' Microsoft.VisualBasic.Optimization
' Surrogate\ISurrogate.vb
' /********************************************************************************/

Namespace Surrogate

    Public Interface ISurrogate
        Sub Fit(x As Double()(), y As Double())
        Function Predict(x As Double()) As SurrogatePrediction
    End Interface

End Namespace
