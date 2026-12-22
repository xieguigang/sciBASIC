#Region "Microsoft.VisualBasic::e05880fb03771d3f2bde9cee16d7b9c5, Data_science\Mathematica\Math\Math\Spline\PrincipalCurve.vb"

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

    '   Total Lines: 260
    '    Code Lines: 177 (68.08%)
    ' Comment Lines: 34 (13.08%)
    '    - Xml Docs: 17.65%
    ' 
    '   Blank Lines: 49 (18.85%)
    '     File Size: 10.45 KB


    '     Class PrincipalCurve
    ' 
    '         Properties: CurvePoints
    ' 
    '         Constructor: (+1 Overloads) Sub New
    ' 
    '         Function: CalculateReconstructionError, Fit, InitializeCurve, ProjectDataToCurve
    ' 
    '         Sub: Fit, ReconstructCurve, SmoothCurve
    '         Class ProjectionInfo
    ' 
    '             Properties: CurveParameter, DataPoint, Distance, ProjectionPoint
    ' 
    '             Constructor: (+1 Overloads) Sub New
    ' 
    ' 
    ' 
    ' 
    ' /********************************************************************************/

#End Region

Imports Microsoft.VisualBasic.Imaging
Imports Microsoft.VisualBasic.Imaging.Math2D
Imports gaussDist = Microsoft.VisualBasic.Math.Distributions.Gaussian
Imports std = System.Math

Namespace Interpolation

    Public Class PrincipalCurve
        Private _dataPoints As List(Of Vector2D)
        Private _curvePoints As List(Of Vector2D)
        Private _bandwidth As Double
        Private _maxIterations As Integer
        Private _tolerance As Double

        ''' <summary>
        ''' 
        ''' </summary>
        ''' <param name="dataPoints">the input scatter data points</param>
        ''' <param name="bandwidth"></param>
        ''' <param name="maxIterations"></param>
        ''' <param name="tolerance"></param>
        Public Sub New(dataPoints As IEnumerable(Of Vector2D),
                  Optional bandwidth As Double = 1.0,
                  Optional maxIterations As Integer = 100,
                  Optional tolerance As Double = 0.001)
            Me._dataPoints = dataPoints.ToList()
            Me._bandwidth = bandwidth
            Me._maxIterations = maxIterations
            Me._tolerance = tolerance
            Me._curvePoints = New List(Of Vector2D)()
        End Sub

        Public Shared Function Fit(Of T As IReadOnlyPoint)(dataPoints As IEnumerable(Of T),
                  Optional bandwidth As Double = 1.0,
                  Optional maxIterations As Integer = 100,
                  Optional tolerance As Double = 0.001) As IEnumerable(Of Vector2D)

            Dim pc As New PrincipalCurve(dataPoints.Select(Function(p) New Vector2D(p)), bandwidth, maxIterations, tolerance)
            pc.Fit()
            Return pc.CurvePoints
        End Function

        ' 获取主曲线点
        Public ReadOnly Property CurvePoints As List(Of Vector2D)
            Get
                Return _curvePoints
            End Get
        End Property

        ' 初始化曲线（使用线性主成分）
        Private Function InitializeCurve() As List(Of Vector2D)
            Dim points = _dataPoints.ToArray()
            Dim n = points.Length

            ' 计算数据中心点
            Dim meanX = points.Average(Function(p) p.x)
            Dim meanY = points.Average(Function(p) p.y)
            Dim center As New Vector2D(meanX, meanY)

            ' 计算协方差矩阵
            Dim covXX = 0.0, covXY = 0.0, covYY = 0.0
            For Each p In points
                covXX += (p.x - meanX) * (p.x - meanX)
                covXY += (p.x - meanX) * (p.y - meanY)
                covYY += (p.y - meanY) * (p.y - meanY)
            Next

            covXX /= n : covXY /= n : covYY /= n

            ' 计算主成分方向（特征向量）
            Dim trace = covXX + covYY
            Dim determinant = covXX * covYY - covXY * covXY
            Dim discriminant = std.Sqrt((trace / 2) ^ 2 - determinant)

            Dim lambda1 = trace / 2 + discriminant
            Dim lambda2 = trace / 2 - discriminant

            ' 主特征向量
            Dim eigenVectorX As Double, eigenVectorY As Double
            If std.Abs(covXY) > 0.0001 Then
                eigenVectorX = lambda1 - covYY
                eigenVectorY = covXY
            Else
                eigenVectorX = 1
                eigenVectorY = 0
            End If

            Dim magnitude = std.Sqrt(eigenVectorX ^ 2 + eigenVectorY ^ 2)
            eigenVectorX /= magnitude
            eigenVectorY /= magnitude

            ' 生成初始曲线点（沿主成分方向）
            Dim stdX = std.Sqrt(covXX)
            Dim stdY = std.Sqrt(covYY)
            Dim curveLength = 3 * std.Max(stdX, stdY) ' 3倍标准差

            Dim initialCurve = New List(Of Vector2D)()
            Dim steps = 20
            For i = 0 To steps - 1
                Dim t = (i - steps / 2) * curveLength / steps
                Dim point As New Vector2D(
                center.x + t * eigenVectorX,
                center.y + t * eigenVectorY
            )
                initialCurve.Add(point)
            Next

            Return initialCurve
        End Function

        ' 主曲线拟合算法
        Public Sub Fit()
            ' 初始化曲线
            _curvePoints = InitializeCurve()

            Dim previousError As Double = Double.MaxValue
            Dim currentError As Double = 0

            For iter = 0 To _maxIterations - 1
                ' 投影步骤：将每个数据点投影到曲线上
                Dim projections = ProjectDataToCurve().ToArray

                ' 重构步骤：根据投影重新估计曲线
                ReconstructCurve(projections)

                ' 平滑曲线
                SmoothCurve()

                ' 计算重构误差
                currentError = CalculateReconstructionError(projections)

                ' 检查收敛
                If iter > 0 AndAlso std.Abs(previousError - currentError) < _tolerance Then
                    Exit For
                End If

                previousError = currentError
            Next
        End Sub

        ' 将数据点投影到曲线上
        Private Iterator Function ProjectDataToCurve() As IEnumerable(Of ProjectionInfo)
            For Each dataPoint In _dataPoints
                Dim minDistance = Double.MaxValue
                Dim closestSegmentIndex = -1
                Dim closestT As Double = 0
                Dim closestPoint As Vector2D = Nothing

                ' 找到曲线上最近的点
                For i = 0 To _curvePoints.Count - 2
                    Dim segStart = _curvePoints(i)
                    Dim segEnd = _curvePoints(i + 1)

                    ' 计算点到线段的距离和投影参数
                    Dim segmentVector = segEnd - segStart
                    Dim segmentLength = segmentVector.Length

                    If segmentLength = 0 Then Continue For

                    Dim toPoint = dataPoint - segStart
                    Dim segmentDirection = segmentVector.Normalize()

                    Dim t = (toPoint.x * segmentDirection.x + toPoint.y * segmentDirection.y) / segmentLength
                    t = std.Max(0, std.Min(1, t)) ' 限制在[0,1]范围内

                    Dim projectionPoint = segStart + t * segmentVector
                    Dim distance = dataPoint.DistanceTo(projectionPoint)

                    If distance < minDistance Then
                        minDistance = distance
                        closestSegmentIndex = i
                        closestT = t
                        closestPoint = projectionPoint
                    End If
                Next

                If closestSegmentIndex >= 0 Then
                    Yield New ProjectionInfo(
                    dataPoint, closestPoint, closestSegmentIndex + closestT, minDistance)
                End If
            Next
        End Function

        ' 根据投影重新构建曲线
        Private Sub ReconstructCurve(projections As ProjectionInfo())
            If projections.Length = 0 Then Return

            ' 按投影位置排序
            Dim sortedProjections = projections.OrderBy(Function(p) p.CurveParameter).ToList()

            ' 为每个曲线点计算加权平均
            For i = 0 To _curvePoints.Count - 1
                Dim curveParam = i ' 曲线参数化位置

                Dim totalWeight = 0.0
                Dim weightedSumX = 0.0
                Dim weightedSumY = 0.0

                For Each proj In sortedProjections
                    ' 使用高斯核计算权重（基于参数距离）
                    Dim paramDistance = std.Abs(proj.CurveParameter - curveParam)
                    Dim weight = gaussDist.StandadizedGaussianFunction(paramDistance, _bandwidth)

                    ' 也考虑数据点到当前曲线点的距离
                    Dim spatialDistance = _curvePoints(i).DistanceTo(proj.DataPoint)
                    Dim spatialWeight = gaussDist.StandadizedGaussianFunction(spatialDistance, _bandwidth * 2)

                    Dim totalWeightHere = weight * spatialWeight

                    totalWeight += totalWeightHere
                    weightedSumX += totalWeightHere * proj.DataPoint.x
                    weightedSumY += totalWeightHere * proj.DataPoint.y
                Next

                If totalWeight > 0 Then
                    _curvePoints(i) = New Vector2D(weightedSumX / totalWeight, weightedSumY / totalWeight)
                End If
            Next
        End Sub

        ' 平滑曲线（防止过拟合）
        Private Sub SmoothCurve()
            If _curvePoints.Count < 3 Then Return
            ' 保持起点不变
            Dim smoothedPoints As New List(Of Vector2D)() From {_curvePoints(0)}

            For i = 1 To _curvePoints.Count - 2
                ' 简单移动平均平滑
                Dim smoothedX = (_curvePoints(i - 1).x + _curvePoints(i).x + _curvePoints(i + 1).x) / 3
                Dim smoothedY = (_curvePoints(i - 1).y + _curvePoints(i).y + _curvePoints(i + 1).y) / 3
                smoothedPoints.Add(New Vector2D(smoothedX, smoothedY))
            Next

            smoothedPoints.Add(_curvePoints(_curvePoints.Count - 1)) ' 保持终点不变
            _curvePoints = smoothedPoints
        End Sub

        ' 计算重构误差
        Private Function CalculateReconstructionError(projections As ProjectionInfo()) As Double
            If projections.Length = 0 Then Return 0
            Return Aggregate p As ProjectionInfo In projections Into Average(p.Distance)
        End Function

        ' 投影信息辅助类
        Private Class ProjectionInfo
            Public Property DataPoint As Vector2D
            Public Property ProjectionPoint As Vector2D
            Public Property CurveParameter As Double
            Public Property Distance As Double

            Public Sub New(dataPoint As Vector2D, projectionPoint As Vector2D,
                      curveParameter As Double, distance As Double)
                Me.DataPoint = dataPoint
                Me.ProjectionPoint = projectionPoint
                Me.CurveParameter = curveParameter
                Me.Distance = distance
            End Sub
        End Class
    End Class
End Namespace
