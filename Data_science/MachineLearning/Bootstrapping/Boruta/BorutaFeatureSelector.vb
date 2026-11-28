#Region "Microsoft.VisualBasic::Boruta::FeatureSelector"

    ' Boruta all-relevant feature selection for sciBASIC#.
    ' Copyright (c) 2026 sciBASIC.NET Foundation, GPL3 Licensed.

#End Region

Imports System
Imports System.Collections.Generic
Imports System.Linq
Imports Microsoft.VisualBasic.MachineLearning.Bootstrapping.Ensemble
Imports RF = Microsoft.VisualBasic.MachineLearning.RandomForests
Imports randf = Microsoft.VisualBasic.Math.RandomExtensions

Namespace Boruta

    ''' <summary>
    ''' Boruta all-relevant feature selection based on random forest importance.
    ''' </summary>
    ''' <remarks>
    ''' <para>
    ''' For every iteration the values of each active column are randomly
    ''' permuted to build a shadow feature. Original and shadow columns are
    ''' concatenated and evaluated by a forest. The Z-score (mean importance
    ''' divided by its standard deviation across trees) of every original
    ''' feature is then compared with the largest shadow Z-score. Hits and
    ''' misses are accumulated and tested against a binomial distribution
    ''' <c>B(n, 0.5)</c> to produce Confirmed, Tentative and Rejected decisions.
    ''' </para>
    ''' <para>
    ''' The underlying random forest exposes only an averaged importance
    ''' vector, therefore each tree is sampled by training a separate
    ''' <see cref="RF.RanFog"/> with <c>max_tree = 1</c> and reading its
    ''' out-of-bag permutation importance.
    ''' </para>
    ''' </remarks>
    Public Class BorutaFeatureSelector

#Region "fields"

        Private ReadOnly _maxIter As Integer
        Private ReadOnly _estimators As Integer
        Private ReadOnly _alpha As Double
        Private ReadOnly _randomState As Integer?
        Private ReadOnly _requestedTask As BorutaTask
        Private ReadOnly _twoStepCorrection As Boolean
        Private ReadOnly _rng As Random

        Private _maxBranch As Integer = 256
        Private _mtry As Integer = 0
        Private _includeTentative As Boolean = False

        Private _fitted As Boolean = False
        Private _featureCount As Integer = 0
        Private _iterations As Integer = 0
        Private _resolvedTask As BorutaTask = BorutaTask.Auto
        Private _featureNames As String() = Array.Empty(Of String)()
        Private _decisions As BorutaDecision() = Array.Empty(Of BorutaDecision)()
        Private _support As Boolean() = Array.Empty(Of Boolean)()
        Private _supportWithTentative As Boolean() = Array.Empty(Of Boolean)()
        Private _ranking As Integer() = Array.Empty(Of Integer)()
        Private _zScores As Double() = Array.Empty(Of Double)()
        Private _importances As Double() = Array.Empty(Of Double)()
        Private _hits As Integer() = Array.Empty(Of Integer)()
        Private _zScoreHistory As New List(Of Double())()
        Private _shadowMaxHistory As New List(Of Double)()
        Private _shadowMeanHistory As New List(Of Double)()

#End Region

#Region "constructor"

        ''' <summary>
        ''' Create a Boruta feature selector.
        ''' </summary>
        ''' <param name="maxIter">maximum number of shadow feature iterations.</param>
        ''' <param name="nEstimators">number of single-tree forests sampled per iteration.</param>
        ''' <param name="alpha">significance level of the binomial tests.</param>
        ''' <param name="randomState">
        ''' optional seed. When supplied, the global random source used by
        ''' <see cref="RF.RanFog"/> is reseeded before fitting.
        ''' </param>
        ''' <param name="task">classification, regression, or automatic detection.</param>
        ''' <param name="twoStepCorrection">
        ''' additionally reject tentative features whose Z-score is repeatedly
        ''' below the mean shadow Z-score.
        ''' </param>
        Public Sub New(Optional maxIter As Integer = BorutaDefaults.MaxIter,
                       Optional nEstimators As Integer = BorutaDefaults.Estimators,
                       Optional alpha As Double = BorutaDefaults.Alpha,
                       Optional randomState As Integer? = Nothing,
                       Optional task As BorutaTask = BorutaTask.Auto,
                       Optional twoStepCorrection As Boolean = True)

            If maxIter < 1 Then
                Throw New ArgumentOutOfRangeException(NameOf(maxIter), "maxIter must be at least one.")
            End If
            If nEstimators < 1 Then
                Throw New ArgumentOutOfRangeException(NameOf(nEstimators), "nEstimators must be at least one.")
            End If
            If Double.IsNaN(alpha) OrElse alpha <= 0.0R OrElse alpha >= 1.0R Then
                Throw New ArgumentOutOfRangeException(NameOf(alpha), "alpha must be inside the interval (0, 1).")
            End If

            _maxIter = maxIter
            _estimators = nEstimators
            _alpha = alpha
            _randomState = randomState
            _requestedTask = task
            _twoStepCorrection = twoStepCorrection
            _rng = If(randomState.HasValue, New Random(randomState.Value), New Random())
        End Sub

#End Region

#Region "configuration"

        ''' <summary>Maximum number of Boruta iterations.</summary>
        Public ReadOnly Property MaxIterations As Integer
            Get
                Return _maxIter
            End Get
        End Property

        ''' <summary>Number of trees whose importance is sampled per iteration.</summary>
        Public ReadOnly Property Estimators As Integer
            Get
                Return _estimators
            End Get
        End Property

        ''' <summary>Significance level of the binomial decision tests.</summary>
        Public ReadOnly Property Alpha As Double
            Get
                Return _alpha
            End Get
        End Property

        ''' <summary>Significance level of the binomial decision tests.</summary>
        Public ReadOnly Property SignificanceLevel As Double
            Get
                Return _alpha
            End Get
        End Property

        ''' <summary>Seed supplied by the caller, if any.</summary>
        Public ReadOnly Property RandomState As Integer?
            Get
                Return _randomState
            End Get
        End Property

        ''' <summary>Task type requested by the caller.</summary>
        Public ReadOnly Property Task As BorutaTask
            Get
                Return _requestedTask
            End Get
        End Property

        ''' <summary>Task type actually resolved from the label vector.</summary>
        Public ReadOnly Property ResolvedTask As BorutaTask
            Get
                Return _resolvedTask
            End Get
        End Property

        ''' <summary>Whether the two-step correction is enabled.</summary>
        Public ReadOnly Property TwoStepCorrection As Boolean
            Get
                Return _twoStepCorrection
            End Get
        End Property

        ''' <summary>
        ''' Maximum number of branch nodes of each sampled tree. Lower values
        ''' speed up the search at the cost of a coarser importance estimate.
        ''' </summary>
        Public Property MaxBranch As Integer
            Get
                Return _maxBranch
            End Get
            Set(value As Integer)
                If value < 2 Then
                    Throw New ArgumentOutOfRangeException(NameOf(value), "MaxBranch must be at least two.")
                End If
                _maxBranch = value
            End Set
        End Property

        ''' <summary>
        ''' Number of features tested at each split; zero selects
        ''' <c>sqrt(2 * width)</c> automatically.
        ''' </summary>
        Public Property Mtry As Integer
            Get
                Return _mtry
            End Get
            Set(value As Integer)
                If value < 0 Then
                    Throw New ArgumentOutOfRangeException(NameOf(value), "Mtry can not be negative.")
                End If
                _mtry = value
            End Set
        End Property

        ''' <summary>
        ''' Whether <see cref="Transform(Double()())"/> keeps tentative features.
        ''' </summary>
        Public Property IncludeTentative As Boolean
            Get
                Return _includeTentative
            End Get
            Set(value As Boolean)
                _includeTentative = value
            End Set
        End Property

#End Region

#Region "results"

        ''' <summary>Whether <see cref="Fit"/> has been completed successfully.</summary>
        Public ReadOnly Property IsFitted As Boolean
            Get
                Return _fitted
            End Get
        End Property

        ''' <summary>Number of iterations actually executed.</summary>
        Public ReadOnly Property Iterations As Integer
            Get
                Return _iterations
            End Get
        End Property

        ''' <summary>Names of the original features.</summary>
        Public ReadOnly Property FeatureNames As String()
            Get
                Return DirectCast(_featureNames.Clone(), String())
            End Get
        End Property

        ''' <summary>Boolean mask of the features marked as Confirmed.</summary>
        Public ReadOnly Property Support As Boolean()
            Get
                Return DirectCast(_support.Clone(), Boolean())
            End Get
        End Property

        ''' <summary>Boolean mask of all features that were not Rejected.</summary>
        Public ReadOnly Property SupportWithTentative As Boolean()
            Get
                Return DirectCast(_supportWithTentative.Clone(), Boolean())
            End Get
        End Property

        ''' <summary>
        ''' Feature ranking: Confirmed features are one, tentative features two,
        ''' rejected features are ordered from three by decreasing importance.
        ''' </summary>
        Public ReadOnly Property Ranking As Integer()
            Get
                Return DirectCast(_ranking.Clone(), Integer())
            End Get
        End Property

        ''' <summary>Statistical decision for every original feature.</summary>
        Public ReadOnly Property Decisions As BorutaDecision()
            Get
                Return DirectCast(_decisions.Clone(), BorutaDecision())
            End Get
        End Property

        ''' <summary>Last computed Z-score of every original feature.</summary>
        Public ReadOnly Property ZScores As Double()
            Get
                Return DirectCast(_zScores.Clone(), Double())
            End Get
        End Property

        ''' <summary>Average out-of-bag permutation importance of every feature.</summary>
        Public ReadOnly Property Importances As Double()
            Get
                Return DirectCast(_importances.Clone(), Double())
            End Get
        End Property

        ''' <summary>Number of iterations in which each feature beat the shadow maximum.</summary>
        Public ReadOnly Property Hits As Integer()
            Get
                Return DirectCast(_hits.Clone(), Integer())
            End Get
        End Property

        ''' <summary>Z-score of each iteration, in chronological order.</summary>
        Public ReadOnly Property ZScoreHistory As List(Of Double())
            Get
                Return New List(Of Double())(_zScoreHistory)
            End Get
        End Property

        ''' <summary>Maximum shadow Z-score (MZSA) of every iteration.</summary>
        Public ReadOnly Property ShadowMaxZScores As Double()
            Get
                Return _shadowMaxHistory.ToArray()
            End Get
        End Property

        ''' <summary>Mean shadow Z-score of every iteration, used by the two-step correction.</summary>
        Public ReadOnly Property ShadowMeanZScores As Double()
            Get
                Return _shadowMeanHistory.ToArray()
            End Get
        End Property

#End Region

#Region "public api"

        ''' <summary>
        ''' Run the Boruta feature selection procedure.
        ''' </summary>
        ''' <param name="x">feature matrix in [sample, feature] layout.</param>
        ''' <param name="y">target vector.</param>
        ''' <param name="featureNames">optional names of the original features.</param>
        ''' <returns>the same selector instance.</returns>
        Public Function Fit(x As Double()(), y As Double(), Optional featureNames As String() = Nothing) As BorutaFeatureSelector
            Dim sampleCount As Integer = 0
            Dim featureCount As Integer = 0

            Call ValidateData(x, y, featureNames, sampleCount, featureCount)

            Dim resolved As BorutaTask = _requestedTask

            If resolved = BorutaTask.Auto Then
                resolved = If(IsClassification(y), BorutaTask.Classification, BorutaTask.Regression)
            End If

            Dim loss As RF.LF_c = RF.LF_c.Mean_Squared_Error
            Dim categoricalFeatures As Boolean = CanUseCategoricalLoss(x)
            Dim labels As Double() = PrepareLabels(y, resolved = BorutaTask.Classification, categoricalFeatures, loss)
            _resolvedTask = resolved

            _featureCount = featureCount

            If featureNames IsNot Nothing Then
                _featureNames = DirectCast(featureNames.Clone(), String())
            Else
                _featureNames = Enumerable.Range(1, featureCount).Select(Function(i) "V" & i.ToString()).ToArray()
            End If

            _decisions = New BorutaDecision(featureCount - 1) {}
            _support = New Boolean(featureCount - 1) {}
            _supportWithTentative = New Boolean(featureCount - 1) {}
            _ranking = New Integer(featureCount - 1) {}
            _zScores = New Double(featureCount - 1) {}
            _importances = New Double(featureCount - 1) {}
            _hits = New Integer(featureCount - 1) {}
            _zScoreHistory = New List(Of Double())()
            _shadowMaxHistory = New List(Of Double)()
            _shadowMeanHistory = New List(Of Double)()
            _iterations = 0
            _fitted = False

            Dim misses As Integer() = New Integer(featureCount - 1) {}
            Dim lowHits As Integer() = New Integer(featureCount - 1) {}
            Dim importanceSum As Double() = New Double(featureCount - 1) {}
            Dim importanceCount As Integer() = New Integer(featureCount - 1) {}
            Dim active As New List(Of Integer)(Enumerable.Range(0, featureCount))
            Dim mtry As Integer = If(_mtry > 0,
                                     System.Math.Min(_mtry, featureCount * 2),
                                     System.Math.Max(1, CInt(System.Math.Sqrt(featureCount * 2))))
            Dim previousMute As Boolean = Global.Microsoft.VisualBasic.VBDebugger.Mute

            If _randomState.HasValue Then
                Call randf.SetSeed(_randomState.Value)
            End If

            Global.Microsoft.VisualBasic.VBDebugger.Mute = True

            Try
                For iteration As Integer = 1 To _maxIter
                    If active.Count = 0 Then
                        Exit For
                    End If

                    Dim width As Integer = active.Count
                    Dim combined As Double()() = New Double(sampleCount - 1)() {}
                    Dim names As String() = New String(width * 2 - 1) {}

                    For i As Integer = 0 To sampleCount - 1
                        combined(i) = New Double(width * 2 - 1) {}
                    Next

                    For j As Integer = 0 To width - 1
                        Dim originalIndex As Integer = active(j)
                        Dim column As Double() = New Double(sampleCount - 1) {}

                        For i As Integer = 0 To sampleCount - 1
                            column(i) = x(i)(originalIndex)
                            combined(i)(j) = column(i)
                        Next

                        Dim shadow As Double() = DirectCast(column.Clone(), Double())
                        Call BorutaStatistics.Shuffle(shadow, _rng)

                        For i As Integer = 0 To sampleCount - 1
                            combined(i)(width + j) = shadow(i)
                        Next

                        names(j) = _featureNames(originalIndex)
                        names(width + j) = "shadow_" & _featureNames(originalIndex)
                    Next

                    Dim data As New RF.Data With {
                        .Genotype = combined,
                        .phenotype = labels,
                        .attributeNames = names,
                        .ID = Enumerable.Range(0, sampleCount).Select(Function(i) i.ToString()).ToArray()
                    }
                    Dim treeImportance As New List(Of Double())()

                    For t As Integer = 1 To _estimators
                        Dim forest As New RF.RanFog With {
                            .max_tree = 1,
                            .max_branch = _maxBranch,
                            .mtry = mtry,
                            .LF_c = loss
                        }

                        Call forest.Run(data)

                        If forest.VI IsNot Nothing AndAlso forest.VI.Length = width * 2 Then
                            treeImportance.Add(DirectCast(forest.VI.Clone(), Double()))
                        End If
                    Next

                    If treeImportance.Count = 0 Then
                        Throw New InvalidOperationException("Boruta could not obtain importance values from the random forest.")
                    End If

                    Dim treeCount As Integer = treeImportance.Count
                    Dim allZ As Double() = New Double(width * 2 - 1) {}
                    Dim allImportance As Double() = New Double(width * 2 - 1) {}

                    For j As Integer = 0 To width * 2 - 1
                        Dim perTree As Double() = New Double(treeCount - 1) {}

                        For t As Integer = 0 To treeCount - 1
                            perTree(t) = treeImportance(t)(j)
                        Next

                        allZ(j) = BorutaStatistics.ZScore(perTree)
                        allImportance(j) = BorutaStatistics.Mean(perTree)
                    Next

                    Dim shadowZ As Double() = New Double(width - 1) {}
                    Dim maxShadow As Double = Double.NegativeInfinity
                    Dim meanShadow As Double = 0.0R

                    For j As Integer = 0 To width - 1
                        shadowZ(j) = allZ(width + j)

                        If shadowZ(j) > maxShadow Then
                            maxShadow = shadowZ(j)
                        End If

                        meanShadow += shadowZ(j)
                    Next

                    meanShadow /= width

                    For a As Integer = 0 To width - 1
                        Dim originalIndex As Integer = active(a)

                        _zScores(originalIndex) = allZ(a)
                        importanceSum(originalIndex) += allImportance(a)
                        importanceCount(originalIndex) += 1

                        If allZ(a) > maxShadow Then
                            _hits(originalIndex) += 1
                        Else
                            misses(originalIndex) += 1
                        End If

                        If _twoStepCorrection AndAlso allZ(a) < meanShadow Then
                            lowHits(originalIndex) += 1
                        End If
                    Next

                    Dim threshold As Integer = BorutaStatistics.BinomialThreshold(iteration, _alpha)

                    For a As Integer = active.Count - 1 To 0 Step -1
                        Dim originalIndex As Integer = active(a)

                        If _hits(originalIndex) >= threshold Then
                            _decisions(originalIndex) = BorutaDecision.Confirmed
                            active.RemoveAt(a)
                        ElseIf misses(originalIndex) >= threshold Then
                            _decisions(originalIndex) = BorutaDecision.Rejected
                            active.RemoveAt(a)
                        ElseIf _twoStepCorrection AndAlso lowHits(originalIndex) >= threshold Then
                            _decisions(originalIndex) = BorutaDecision.Rejected
                            active.RemoveAt(a)
                        End If
                    Next

                    _zScoreHistory.Add(DirectCast(allZ.Clone(), Double()))
                    _shadowMaxHistory.Add(maxShadow)
                    _shadowMeanHistory.Add(meanShadow)
                    _iterations = iteration
                Next
            Finally
                Global.Microsoft.VisualBasic.VBDebugger.Mute = previousMute
            End Try

            For i As Integer = 0 To featureCount - 1
                If importanceCount(i) > 0 Then
                    _importances(i) = importanceSum(i) / importanceCount(i)
                End If

                _support(i) = (_decisions(i) = BorutaDecision.Confirmed)
                _supportWithTentative(i) = (_decisions(i) <> BorutaDecision.Rejected)

                Select Case _decisions(i)
                    Case BorutaDecision.Confirmed
                        _ranking(i) = 1
                    Case BorutaDecision.Tentative
                        _ranking(i) = 2
                End Select
            Next

            Dim importanceOrder As Integer() = Enumerable.Range(0, featureCount) _
                .OrderByDescending(Function(i) _importances(i)).ToArray()
            Dim nextRank As Integer = 3

            For Each i As Integer In importanceOrder
                If _decisions(i) = BorutaDecision.Rejected Then
                    _ranking(i) = nextRank
                    nextRank += 1
                End If
            Next

            _fitted = True

            Return Me
        End Function

        ''' <summary>
        ''' Keep only accepted columns of a feature matrix. By default only
        ''' Confirmed features are kept; set <see cref="IncludeTentative"/> to
        ''' keep Tentative features as well.
        ''' </summary>
        Public Function Transform(x As Double()()) As Double()()
            Return Transform(x, _includeTentative)
        End Function

        ''' <summary>
        ''' Keep only accepted columns of a feature matrix.
        ''' </summary>
        ''' <param name="x">feature matrix in [sample, feature] layout.</param>
        ''' <param name="includeTentative">whether Tentative features are kept.</param>
        Public Function Transform(x As Double()(), includeTentative As Boolean) As Double()()
            If Not _fitted Then
                Throw New InvalidOperationException("Boruta has not been fitted yet.")
            End If
            If x Is Nothing Then
                Throw New ArgumentNullException(NameOf(x))
            End If

            Dim selected As New List(Of Integer)()

            For i As Integer = 0 To _featureCount - 1
                If _decisions(i) = BorutaDecision.Confirmed OrElse
                   (includeTentative AndAlso _decisions(i) = BorutaDecision.Tentative) Then
                    selected.Add(i)
                End If
            Next

            Dim result As Double()() = New Double(x.Length - 1)() {}

            For i As Integer = 0 To x.Length - 1
                If x(i) Is Nothing OrElse x(i).Length <> _featureCount Then
                    Throw New ArgumentException($"row {i} does not have the expected width of {_featureCount} features.", NameOf(x))
                End If

                result(i) = New Double(selected.Count - 1) {}

                For j As Integer = 0 To selected.Count - 1
                    result(i)(j) = x(i)(selected(j))
                Next
            Next

            Return result
        End Function

        ''' <summary>
        ''' Fit the selector and return the filtered feature matrix.
        ''' </summary>
        Public Function FitTransform(x As Double()(),
                                     y As Double(),
                                     Optional featureNames As String() = Nothing) As Double()()
            Call Fit(x, y, featureNames)

            Return Transform(x)
        End Function

#End Region

#Region "private helpers"

        Private Shared Sub ValidateData(x As Double()(),
                                        y As Double(),
                                        featureNames As String(),
                                        ByRef sampleCount As Integer,
                                        ByRef featureCount As Integer)
            If x Is Nothing OrElse x.Length = 0 Then
                Throw New ArgumentException("the feature matrix can not be empty.", NameOf(x))
            End If
            If y Is Nothing OrElse y.Length = 0 Then
                Throw New ArgumentException("the target vector can not be empty.", NameOf(y))
            End If
            If x.Length <> y.Length Then
                Throw New ArgumentException("the number of rows in x must match the length of y.", NameOf(y))
            End If

            sampleCount = x.Length

            If x(0) Is Nothing OrElse x(0).Length = 0 Then
                Throw New ArgumentException("each row of x must contain at least one feature.", NameOf(x))
            End If

            featureCount = x(0).Length

            For i As Integer = 0 To sampleCount - 1
                If x(i) Is Nothing OrElse x(i).Length <> featureCount Then
                    Throw New ArgumentException($"row {i} has a different number of features than row 0.", NameOf(x))
                End If

                For j As Integer = 0 To featureCount - 1
                    If Double.IsNaN(x(i)(j)) OrElse Double.IsInfinity(x(i)(j)) Then
                        Throw New ArgumentException($"x({i}, {j}) is not a finite number.", NameOf(x))
                    End If
                Next

                If Double.IsNaN(y(i)) OrElse Double.IsInfinity(y(i)) Then
                    Throw New ArgumentException($"y({i}) is not a finite number.", NameOf(y))
                End If
            Next

            If featureNames IsNot Nothing AndAlso featureNames.Length <> featureCount Then
                Throw New ArgumentException("featureNames must have one entry per column of x.", NameOf(featureNames))
            End If
        End Sub

        Private Shared Function IsClassification(y As Double()) As Boolean
            Dim distinct As New SortedSet(Of Double)()

            For Each value As Double In y
                If System.Math.Abs(value - System.Math.Round(value)) > 0.000000001R Then
                    Return False
                End If

                Call distinct.Add(value)

                If distinct.Count > 3 Then
                    Return False
                End If
            Next

            Return distinct.Count >= 2
        End Function

        ''' <summary>
        ''' RanFog categorical losses use feature values as array indices, so
        ''' they are only safe for discrete features encoded as 0, 1 or 2.
        ''' </summary>
        Private Shared Function CanUseCategoricalLoss(x As Double()()) As Boolean
            For i As Integer = 0 To x.Length - 1
                For j As Integer = 0 To x(i).Length - 1
                    Dim value As Double = x(i)(j)

                    If value < 0.0R OrElse value > 2.0R OrElse
                       System.Math.Abs(value - System.Math.Round(value)) > 0.000000001R Then
                        Return False
                    End If
                Next
            Next

            Return True
        End Function

        Private Shared Function PrepareLabels(y As Double(),
                                              classification As Boolean,
                                              categoricalFeatures As Boolean,
                                              ByRef loss As RF.LF_c) As Double()
            If Not classification Then
                loss = RF.LF_c.Mean_Squared_Error
                Return DirectCast(y.Clone(), Double())
            End If

            Dim encoder As LabelEncoder = LabelEncoder.Fit(y)

            If encoder.ClassCount > 3 Then
                Throw New NotSupportedException(
                    "Boruta classification supports at most three classes because the underlying RanFog loss function is limited to three class indices.")
            End If

            Dim encoded As Integer() = encoder.Encode(y)
            Dim labels As Double() = New Double(encoded.Length - 1) {}

            For i As Integer = 0 To encoded.Length - 1
                labels(i) = encoded(i)
            Next

            loss = If(categoricalFeatures,
                      If(encoder.ClassCount = 2, RF.LF_c.Information_Gain, RF.LF_c.Gini_Index),
                      RF.LF_c.Mean_Squared_Error)

            Return labels
        End Function

#End Region

    End Class

End Namespace
