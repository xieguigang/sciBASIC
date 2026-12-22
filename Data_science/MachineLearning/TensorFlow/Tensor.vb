#Region "Microsoft.VisualBasic::46b02d96ffa5162d8f706ddc7951d8c8, Data_science\MachineLearning\TensorFlow\Tensor.vb"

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

    '   Total Lines: 1065
    '    Code Lines: 533 (50.05%)
    ' Comment Lines: 366 (34.37%)
    '    - Xml Docs: 95.08%
    ' 
    '   Blank Lines: 166 (15.59%)
    '     File Size: 35.15 KB


    ' Class Tensor
    ' 
    '     Properties: computeKernel, Data, DeviceEpoch, Dimensions, Gradient
    '                 IsVariable, Length, Rank, Shape, TotalLength
    '                 Version
    ' 
    '     Constructor: (+5 Overloads) Sub New
    ' 
    '     Function: (+2 Overloads) Apply, BroadcastedAddition, Clone, DimsEqual, ElementwiseMultiply
    '               Filled, From2DArray, Get1DInd, GetColumn, GetFlatIndex
    '               GetIndices, GetRow, GetValue, HeInit, Identity
    '               L2Norm, MatMul, (+2 Overloads) Mean, MultAll, Ones
    '               Random, RandomNormal, Range, Reshape, Scalar
    '               Sum, To2DArray, To2DArrayDouble, ToArray, ToDoubleArray
    '               ToString, TotalSum, ToTensorF, Transpose, Variable
    '               (+2 Overloads) Wrap, XavierInit, Zeros
    ' 
    '     Sub: Dispose, Finalize, InvalidateAllDeviceCaches, MarkHostModified, Print
    '          SetValue, UpdateDimProds
    ' 
    '     Operators: (+2 Overloads) -, (+2 Overloads) *, /, (+2 Overloads) +
    ' 
    ' /********************************************************************************/

#End Region

Imports std = System.Math

''' <summary>
''' 张量类 - GNN中所有数值计算的基础数据结构
''' 支持多维数组的存储和基本数学运算
''' </summary>
Public Class Tensor : Implements ICloneable, IDisposable

#Region "私有字段"

    ''' <summary>
    ''' 底层数据数组
    ''' </summary>
    Private _Data As Double()

    ''' <summary>
    ''' 张量的形状（各维度大小）
    ''' </summary>
    Private _Shape As Integer()

    ''' <summary>
    ''' 维度乘积数组，用于快速计算多维索引
    ''' dimProds(i) = dims(0) * dims(1) * ... * dims(i-1)
    ''' </summary>
    Private _DimProds As Integer()

    ''' <summary>
    ''' 是否已释放资源
    ''' </summary>
    Private _disposed As Boolean = False

    ''' <summary>
    ''' 数据版本号：任何原地写入（索引器 setter / SetValue）都会自增，
    ''' 供设备端后端判断其缓存的显存副本是否已经失效。
    ''' </summary>
    Friend _version As Long = 0

    ''' <summary>
    ''' 按行切分的 jagged 视图缓存（供矩阵乘后端使用）。
    ''' 
    ''' 为什么需要：<c>SIMDTensor.MatMul</c> 每次调用都会把一个稠密矩阵整体摊成
    ''' jagged 数组；对 H×H 的权重矩阵，一份约 <c>H²×8</c> 字节（H≈8000 时约 500 MB）。
    ''' 推理时权重是常量，每次重新摊开会让"一次前向"产生数十 GB 的临时分配，
    ''' 进而把 GC 暂停推到墙钟的 5% 以上。
    ''' 
    ''' 缓存以 <see cref="_version"/> 作为失效依据：任何原地写入都会让版本号自增，
    ''' 下次取视图时自动重建，因此数值语义与逐次重建完全一致。
    ''' </summary>
    Private _rowView As Double()() = Nothing
    Private _rowViewVersion As Long = -1
    Private _rowViewRows As Integer = 0
    Private _rowViewCols As Integer = 0

#End Region

#Region "计算后端"

    ''' <summary>
    ''' 当前生效的张量计算后端（策略模式）。
    ''' </summary>
    ''' <remarks>
    ''' 默认是 SIMD 加速的 CPU 实现（<see cref="Compute.SIMDTensor.Default"/>）。
    ''' 通过 <c>SIMDTensor.Register()</c> 或 <c>ILCuda.GPUTensor.CudaTensor.Register()</c>
    ''' 可以在运行时切换到其它后端（例如 CUDA GPU），下游调用方无需任何改动。
    ''' </remarks>
    Public Shared Property computeKernel As Compute.ITensorCompute = Compute.SIMDTensor.Default

    ''' <summary>切换计算后端时使用的同步根对象</summary>
    Public Shared ReadOnly SyncRoot As New Object()

    ''' <summary>
    ''' 全局的设备端缓存纪元号。
    ''' </summary>
    ''' <remarks>
    ''' 后端（例如 CUDA）会把张量的主机数据上传到显存并做 LRU 缓存，缓存键是
    ''' "主机数组引用 + <see cref="Version"/>"。当调用方<b>绕过</b> Tensor 的索引器 /
    ''' <c>SetValue</c>，直接就地修改了底层 <c>Double()</c> 数组（典型例子是 CNN 的
    ''' 训练器直接改写权重数组）时，张量自身无从感知，显存副本会一直停留在旧值上，
    ''' 导致后续计算静默使用过期数据。
    '''
    ''' 这类调用方在修改完成之后必须调用一次 <see cref="InvalidateAllDeviceCaches"/>，
    ''' 让所有张量的缓存副本失效（<see cref="Version"/> 会随之改变）。
    ''' </remarks>
    Private Shared _deviceEpoch As Long = 0

    ''' <summary>当前的全局设备端缓存纪元号</summary>
    Public Shared ReadOnly Property DeviceEpoch As Long
        Get
            Return System.Threading.Interlocked.Read(_deviceEpoch)
        End Get
    End Property

    ''' <summary>
    ''' 让所有张量的设备端缓存副本失效。
    ''' </summary>
    ''' <remarks>
    ''' 仅在"绕过 Tensor 的索引器直接就地修改底层数组"之后需要调用；
    ''' 通过索引器 / <c>SetValue</c> 的写入会自动使该张量自身的缓存失效，无需调用本方法。
    ''' </remarks>
    Public Shared Sub InvalidateAllDeviceCaches()
        System.Threading.Interlocked.Increment(_deviceEpoch)
    End Sub

#End Region

#Region "属性"

    ''' <summary>
    ''' 张量的形状（各维度大小）
    ''' </summary>
    Public ReadOnly Property Shape As Integer()
        Get
            Return _Shape
        End Get
    End Property

    ''' <summary>
    ''' 底层数据数组
    ''' Underlying data array
    ''' </summary>
    ''' <remarks>
    ''' 存储张量数据的一维数组（行优先顺序）
    ''' </remarks>
    Public ReadOnly Property Data As Double()
        Get
            Return _Data
        End Get
    End Property

    ''' <summary>
    ''' 张量的维度数
    ''' </summary>
    Public ReadOnly Property Rank As Integer
        Get
            Return _Shape.Length
        End Get
    End Property

    ''' <summary>
    ''' 张量中元素的总数
    ''' </summary>
    Public ReadOnly Property Length As Integer
        Get
            Return _Data.Length
        End Get
    End Property

    ''' <summary>
    ''' 张量中元素的总数（兼容旧版本）
    ''' </summary>
    Public ReadOnly Property TotalLength As Integer
        Get
            Return _Data.Length
        End Get
    End Property

    ''' <summary>
    ''' 张量的维度数组（兼容旧版本）
    ''' </summary>
    Public ReadOnly Property Dimensions As Integer()
        Get
            Return _Shape
        End Get
    End Property

    ''' <summary>
    ''' 是否为变量（可训练）
    ''' Whether this is a variable (trainable)
    ''' </summary>
    Public Property IsVariable As Boolean = False

    ''' <summary>
    ''' 梯度（用于反向传播）
    ''' Gradient for backpropagation
    ''' </summary>
    Public Property Gradient As Tensor

    ''' <summary>
    ''' 数据版本号（只读）。任何原地写入都会使其自增，供设备端缓存判断失效。
    ''' </summary>
    ''' <remarks>
    ''' 返回值 = 本实例自身的写入计数 + <see cref="DeviceEpoch"/>。
    ''' 加上全局纪元是为了覆盖"绕过 Tensor 直接就地修改底层数组"的场景
    ''' （见 <see cref="InvalidateAllDeviceCaches"/>）。
    ''' </remarks>
    Public ReadOnly Property Version As Long
        Get
            Return _version + DeviceEpoch
        End Get
    End Property

    ''' <summary>
    ''' 取按行切分的 jagged 视图，供矩阵乘后端使用；结果按 <see cref="_version"/> 缓存。
    ''' 
    ''' 推理时权重矩阵是常量，缓存命中后每次乘法都不再复制；
    ''' 一旦张量被原地写入（索引器 / "InvalidateHostCache"），版本号变化导致缓存失效并重建，
    ''' 因此与"每次重新展开"的结果逐位一致。
    ''' </summary>
    ''' <param name="rows">行数（必须与 <see cref="Shape"/> 一致）</param>
    ''' <param name="cols">列数（必须与 <see cref="Shape"/> 一致）</param>
    ''' <returns>长度为 <paramref name="rows"/> 的数组，每行是一个独立副本</returns>
    Friend Function GetRowView(rows As Integer, cols As Integer) As Double()()
        Dim version As Long = _version

        SyncLock Me
            If _rowView IsNot Nothing AndAlso _rowViewVersion = version AndAlso
               _rowViewRows = rows AndAlso _rowViewCols = cols Then
                Return _rowView
            End If

            Dim jagged(rows - 1)() As Double

            For i As Integer = 0 To rows - 1
                Dim row(cols - 1) As Double

                Call Array.Copy(Data, i * cols, row, 0, cols)
                jagged(i) = row
            Next

            _rowView = jagged
            _rowViewVersion = version
            _rowViewRows = rows
            _rowViewCols = cols

            Return jagged
        End SyncLock
    End Function

    ''' <summary>
    ''' 声明本张量的主机数据已被**绕过索引器**就地修改过，从而让设备端缓存副本失效。
    ''' </summary>
    ''' <remarks>
    ''' 适用于"零拷贝视图 + 外部直接改写底层 <c>Double()</c>"的场景。
    ''' 与全局的 <see cref="InvalidateAllDeviceCaches"/> 相比，本方法只失效<b>当前这一个</b>张量，
    ''' 粒度更细，也不会把其它张量的缓存一并冲掉。
    ''' </remarks>
    Public Sub MarkHostModified()
        System.Threading.Interlocked.Increment(_version)
    End Sub

#End Region

#Region "索引器"

    ''' <summary>
    ''' 获取或设置指定索引处的元素值（一维访问）
    ''' </summary>
    Default Public Property Item(index As Integer) As Double
        Get
            Return _Data(index)
        End Get
        Set
            _Data(index) = Value
            System.Threading.Interlocked.Increment(_version)
        End Set
    End Property

    ''' <summary>
    ''' 获取或设置指定位置处的元素值（二维访问）
    ''' </summary>
    Default Public Property Item(row As Integer, col As Integer) As Double
        Get
            Return _Data(row * _Shape(1) + col)
        End Get
        Set
            _Data(row * _Shape(1) + col) = Value
            System.Threading.Interlocked.Increment(_version)
        End Set
    End Property

    ''' <summary>
    ''' 获取或设置指定位置处的元素值（三维访问）
    ''' </summary>
    ''' <param name="row">第0维索引（通常对应行/高）</param>
    ''' <param name="col">第1维索引（通常对应列/宽）</param>
    ''' <param name="depth">第2维索引（通常对应深度/通道）</param>
    Default Public Property Item(row As Integer, col As Integer, depth As Integer) As Double
        ' 计算一维数组索引：
        ' row * Shape[1] * Shape[2]：跳过前 row 个平面，每个平面有 Shape[1]*Shape[2] 个元素
        ' col * Shape[2]：在当前平面中，跳过前 col 行，每行有 Shape[2] 个元素
        ' depth：当前行内的具体位置
        Get
            Return _Data(row * _Shape(1) * _Shape(2) + col * _Shape(2) + depth)
        End Get
        Set
            _Data(row * _Shape(1) * _Shape(2) + col * _Shape(2) + depth) = Value
            System.Threading.Interlocked.Increment(_version)
        End Set
    End Property

    ''' <summary>
    ''' 获取或设置指定位置处的元素值（多维数组索引访问）
    ''' 支持任意维度的索引访问
    ''' </summary>
    Default Public Property Item(indexes As Integer()) As Double
        Get
            Dim ind = Get1DInd(indexes)
            Return _Data(ind)
        End Get
        Set
            Dim ind = Get1DInd(indexes)
            _Data(ind) = Value
            System.Threading.Interlocked.Increment(_version)
        End Set
    End Property

#End Region

#Region "构造函数"

    ''' <summary>
    ''' 创建一个空的张量（形状为 {0}、不含数据）。
    ''' </summary>
    ''' <remarks>
    ''' 该重载的唯一用途是给反射式反序列化（<c>Activator.CreateInstance</c>，见
    ''' <c>Microsoft.VisualBasic.Serialization.BinaryDumping</c> 的 <c>ObjectInputStream</c>）
    ''' 提供一个真正的无参构造函数：实例化之后由反序列化流程直接填充字段，
    ''' 因此这里只做能够安全通过 <see cref="UpdateDimProds"/> 的最小初始化。
    ''' </remarks>
    Public Sub New()
        Me._Shape = New Integer() {0}
        _Data = New Double() {}

        ' 初始化维度乘积数组
        Call UpdateDimProds()
    End Sub

    ''' <summary>
    ''' 形状各维的乘积，用 64 位计算并校验单个数组的容量上限。
    ''' </summary>
    ''' <param name="shape">张量形状</param>
    ''' <returns>元素总数（&lt;= <see cref="Integer.MaxValue"/>）</returns>
    ''' <remarks>
    ''' 原来用 <c>shape.Aggregate(1, Function(a, b) a * b)</c> 的 Int32 累乘：
    ''' 64k 个基因、64k 个基因的 <c>[N, N]</c> 张量元素数是 3.6e9，
    ''' 会在构造阶段静默溢出（得到负数或错误长度）。这里改为显式 64 位累乘，
    ''' 超限时抛出带形状信息的异常，由调用方改用稀疏表示或降低规模。
    ''' </remarks>
    Friend Shared Function ShapeSize(shape As Integer()) As Integer
        Dim total As Long = 1

        If shape IsNot Nothing Then
            For Each size As Integer In shape
                total *= size

                If total > Integer.MaxValue Then
                    Throw New ArgumentOutOfRangeException(
                        NameOf(shape),
                        $"张量形状 [{String.Join(",", shape)}] 共 {total} 个元素，" &
                        $"超过单个数组的容量上限 {Integer.MaxValue}；请改用稀疏表示或降低规模")
                End If
            Next
        End If

        Return CInt(total)
    End Function

    ''' <summary>
    ''' 矩阵乘结果 <c>rows × cols</c> 的元素数（64 位校验）。
    ''' </summary>
    ''' <param name="rows">输出行数</param>
    ''' <param name="cols">输出列数</param>
    ''' <returns>元素总数（&lt;= <see cref="Integer.MaxValue"/>）</returns>
    ''' <remarks>
    ''' 与 <see cref="ShapeSize"/> 同因：<c>m * n - 1</c> 用 Int32 计算，
    ''' 在 <c>[60273, 60273]</c> 这类"全基因组 × 全基因组"的分数矩阵上会直接抛
    ''' <c>OverflowException</c>，且掩盖了"这个规模本就不该构造稠密矩阵"的事实。
    ''' 这里给出可操作的错误信息，而不是让底层数组分配失败。
    ''' </remarks>
    Friend Shared Function MatrixSize(rows As Integer, cols As Integer) As Integer
        Dim total As Long = CLng(rows) * cols

        If total > Integer.MaxValue Then
            Throw New NotSupportedException(
                $"矩阵乘结果 [{rows} × {cols}] 共 {total} 个元素，超过单个数组的容量上限 " &
                $"{Integer.MaxValue}；请改用稀疏 / 分块实现或降低规模（例如启用稀疏注意力）")
        End If

        Return CInt(total)
    End Function

    ''' <summary>
    ''' 创建指定形状的张量，并用零初始化
    ''' </summary>
    ''' <param name="shape">张量的形状</param>
    Public Sub New(ParamArray shape As Integer())
        Me._Shape = CType(shape.Clone(), Integer())
        Dim totalSize = ShapeSize(shape)
        _Data = New Double(totalSize - 1) {}

        ' 初始化维度乘积数组
        Call UpdateDimProds()
    End Sub

    ''' <summary>
    ''' 使用指定数据创建张量
    ''' </summary>
    ''' <param name="data">初始数据</param>
    ''' <param name="shape">张量形状</param>
    Public Sub New(data As Double(), ParamArray shape As Integer())
        Me._Shape = CType(shape.Clone(), Integer())
        _Data = DirectCast(data.Clone(), Double())

        Dim expectedSize = ShapeSize(shape)
        If data.Length <> expectedSize Then
            Throw New ArgumentException($"Data length {data.Length} does not match shape {String.Join(",", shape)}")
        End If

        ' 初始化维度乘积数组
        Call UpdateDimProds()
    End Sub

    ''' <summary>
    ''' 使用指定数据创建张量（Single版本，兼容旧代码）
    ''' </summary>
    ''' <param name="data">初始数据</param>
    ''' <param name="shape">张量形状</param>
    Public Sub New(data As Single(), ParamArray shape As Integer())
        Me._Shape = CType(shape.Clone(), Integer())
        _Data = (From f As Single In data Select CDbl(f)).ToArray()

        Dim expectedSize = ShapeSize(shape)
        If data.Length <> expectedSize Then
            Throw New ArgumentException($"Data length {data.Length} does not match shape {String.Join(",", shape)}")
        End If

        ' 初始化维度乘积数组
        Call UpdateDimProds()
    End Sub

    ''' <summary>
    ''' 从二维数组创建张量
    ''' Create tensor from 2D array
    ''' </summary>
    Public Sub New(data As Double(,))
        Dim rows = data.GetLength(0)
        Dim cols = data.GetLength(1)
        _Shape = New Integer() {rows, cols}
        _Data = New Double(rows * cols - 1) {}

        For i = 0 To rows - 1
            For j = 0 To cols - 1
                _Data(i * cols + j) = data(i, j)
            Next
        Next

        ' 初始化维度乘积数组
        Call UpdateDimProds()
    End Sub

#End Region

#Region "私有辅助方法"

    ''' <summary>
    ''' 更新维度乘积数组
    ''' 用于快速计算多维索引到一维索引的转换
    ''' </summary>
    Private Sub UpdateDimProds()
        _DimProds = New Integer(_Shape.Length - 1) {}
        _DimProds(0) = 1

        For i = 1 To _Shape.Length - 1
            _DimProds(i) = _DimProds(i - 1) * _Shape(i - 1)
        Next
    End Sub

    ''' <summary>
    ''' 将多维索引转换为一维索引（来自旧版本）
    ''' </summary>
    ''' <param name="indexes">多维索引数组</param>
    ''' <returns>一维数组索引</returns>
    Private Function Get1DInd(ParamArray indexes As Integer()) As Integer
        If indexes.Length <> _Shape.Length Then
            Throw New ArgumentException($"Expected {_Shape.Length} indices, got {indexes.Length}")
        End If

        Dim ind = indexes(0)

        For i = 1 To indexes.Length - 1
            ind += _DimProds(i) * indexes(i)
        Next

        If ind < 0 OrElse ind >= _Data.Length Then
            Throw New IndexOutOfRangeException($"Index {ind} out of bounds for tensor with {_Data.Length} elements")
        End If

        Return ind
    End Function

    ''' <summary>
    ''' 计算数组所有元素的乘积（来自旧版本）
    ''' </summary>
    ''' <param name="array">整数数组</param>
    ''' <returns>所有元素的乘积</returns>
    Private Shared Function MultAll(array As Integer()) As Integer
        Dim mul = 1

        For i = 0 To array.Length - 1
            mul *= array(i)
        Next

        Return mul
    End Function

    ''' <summary>
    ''' 比较两个张量的维度是否相等（来自旧版本）
    ''' </summary>
    ''' <param name="t1">第一个张量</param>
    ''' <param name="t2">第二个张量</param>
    ''' <returns>如果维度相等返回True，否则返回False</returns>
    Private Shared Function DimsEqual(t1 As Tensor, t2 As Tensor) As Boolean
        If t1._Shape.Length <> t2._Shape.Length Then
            Return False
        End If

        For i = 0 To t1._Shape.Length - 1
            If t1._Shape(i) <> t2._Shape(i) Then
                Return False
            End If
        Next

        Return True
    End Function

    ''' <summary>
    ''' 广播加法（来自旧版本）
    ''' 当两个向量进行加法时，生成一个矩阵，其中每个元素是两个向量对应元素的和
    ''' </summary>
    ''' <param name="t1">第一个张量（行向量）</param>
    ''' <param name="t2">第二个张量（列向量）</param>
    ''' <returns>广播加法结果矩阵</returns>
    Private Shared Function BroadcastedAddition(t1 As Tensor, t2 As Tensor) As Tensor
        Dim dim1 = t1._Data.Length
        Dim dim2 = t2._Data.Length
        Dim t As New Tensor(New Integer() {dim1, dim2})
        Dim ind = New Integer() {0, 0}

        While ind(0) < dim1
            ind(1) = 0

            While ind(1) < dim2
                t(ind) = t1._Data(ind(0)) + t2._Data(ind(1))
                ind(1) += 1
            End While

            ind(0) += 1
        End While

        Return t
    End Function

#End Region

#Region "静态工厂方法"

    ''' <summary>
    ''' 直接使用给定的数据数组创建张量（<b>不做数据拷贝</b>）。
    ''' </summary>
    ''' <remarks>
    ''' 与 <c>New(data, shape)</c> 的区别在于本方法<b>不会克隆</b> <paramref name="data"/>：
    ''' 张量与调用方共享同一份底层存储，任一侧的就地修改都会立刻反映到另一侧，
    ''' 因此它适合"把已有的 <c>Double()</c> 缓冲区包装成张量视图"的场景
    ''' （例如 CNN 把 <c>DataBlock</c> 的权重数组交给张量算子参与计算）。
    ''' 需要独立副本时请使用构造函数。
    ''' </remarks>
    ''' <param name="data">底层数据数组，长度必须与 <paramref name="shape"/> 的乘积一致</param>
    ''' <param name="shape">张量形状</param>
    Public Shared Function Wrap(data As Double(), ParamArray shape As Integer()) As Tensor
        If data Is Nothing Then
            Throw New ArgumentNullException(NameOf(data))
        End If

        Dim expectedSize = ShapeSize(shape)

        If data.Length <> expectedSize Then
            Throw New ArgumentException($"Data length {data.Length} does not match shape {String.Join(",", shape)}")
        End If

        Dim t As New Tensor()
        t._Data = data
        t._Shape = CType(shape.Clone(), Integer())

        ' 初始化维度乘积数组
        Call t.UpdateDimProds()

        Return t
    End Function

    ''' <summary>
    ''' 用已有张量的底层存储与指定形状再创建一个张量视图（零拷贝 reshape）。
    ''' </summary>
    ''' <remarks>
    ''' 元素总数必须保持不变，否则抛 <see cref="ArgumentException"/>。
    ''' </remarks>
    Public Shared Function Wrap(source As Tensor, ParamArray shape As Integer()) As Tensor
        If source Is Nothing Then
            Throw New ArgumentNullException(NameOf(source))
        End If

        Return Wrap(source.Data, shape)
    End Function

    ''' <summary>
    ''' 从二维数组创建张量
    ''' </summary>
    Public Shared Function From2DArray(array As Single(,)) As Tensor
        Dim rows = array.GetLength(0)
        Dim cols = array.GetLength(1)
        Dim result = New Tensor(rows, cols)
        For i = 0 To rows - 1
            For j = 0 To cols - 1
                result(i, j) = array(i, j)
            Next
        Next
        Return result
    End Function

    ''' <summary>
    ''' 创建填充指定值的张量
    ''' </summary>
    Public Shared Function Filled(shape As Integer(), value As Single) As Tensor
        Dim tensor = New Tensor(shape)
        Array.Fill(tensor._Data, value)
        Return tensor
    End Function

    ''' <summary>
    ''' 创建单位矩阵
    ''' </summary>
    Public Shared Function Identity(size As Integer) As Tensor
        Dim result = New Tensor(size, size)
        For i = 0 To size - 1
            result(i, i) = 1.0F
        Next
        Return result
    End Function

    ''' <summary>
    ''' 创建随机张量（均匀分布）
    ''' </summary>
    ''' <remarks>
    ''' RandomUniform
    ''' </remarks>
    Public Shared Function Random(shape As Integer(), Optional min As Single = -1.0F, Optional max As Single = 1.0F, Optional seed As Integer? = Nothing) As Tensor
        Dim lRandom = If(seed.HasValue, New Random(seed.Value), New Random())
        Dim tensor = New Tensor(shape)
        For i = 0 To tensor.Length - 1
            tensor._Data(i) = CSng((lRandom.NextDouble() * (max - min) + min))
        Next
        Return tensor
    End Function

    ''' <summary>
    ''' 创建随机张量（正态分布，Xavier初始化）
    ''' 用于神经网络权重初始化，有助于梯度流动
    ''' </summary>
    Public Shared Function RandomNormal(shape As Integer(), Optional mean As Single = 0.0F, Optional stdDev As Single = 1.0F, Optional seed As Integer? = Nothing) As Tensor
        Dim tensor = New Tensor(shape)
        Dim data As Double() = tensor._Data
        Dim length As Integer = tensor.Length
        Dim sd As Double = stdDev
        Dim mu As Double = mean

        ' 小张量保持原有的逐元素序列，避免改变既有单元测试的确定性数值；
        ' 代谢模型的 W/U/通量头动辄上亿元素，串行 Box-Muller（log+sin）会占用数十秒，
        ' 这里分块并行初始化（每块独立 RNG，给定 seed 时结果同样可复现）。
        If length < 65536 Then
            Dim random = If(seed.HasValue, New Random(seed.Value), New Random())

            For i = 0 To length - 1
                Dim u1 As Double = 1.0 - random.NextDouble()
                Dim u2 As Double = 1.0 - random.NextDouble()
                Dim randStdNormal = std.Sqrt(-2.0 * std.Log(u1)) * std.Sin(2.0 * std.PI * u2)
                data(i) = CSng(mu + sd * randStdNormal)
            Next
        Else
            Dim baseSeed As Integer = If(seed.HasValue, seed.Value, Environment.TickCount)
            ' 固定分块数（与 CPU 核数无关），保证同一 seed 在不同机器上也能复现
            Dim chunks As Integer = std.Min(length, 1024)
            Dim chunkSize As Integer = (length + chunks - 1) \ chunks

            Call System.Threading.Tasks.Parallel.For(0, chunks,
                Sub(c As Integer)
                    Dim start As Integer = c * chunkSize
                    Dim ends As Integer = std.Min(length, start + chunkSize)
                    Dim rng As New Random(baseSeed + c * 7919)

                    For i As Integer = start To ends - 1
                        Dim u1 As Double = 1.0 - rng.NextDouble()
                        Dim u2 As Double = 1.0 - rng.NextDouble()
                        Dim randStdNormal = std.Sqrt(-2.0 * std.Log(u1)) * std.Sin(2.0 * std.PI * u2)
                        data(i) = mu + sd * randStdNormal
                    Next
                End Sub)

            Call tensor.MarkHostModified()
        End If

        Return tensor
    End Function

    ''' <summary>
    ''' 创建整数范围张量
    ''' Create integer range tensor
    ''' </summary>
    Public Shared Function Range(start As Integer, [end] As Integer, Optional [step] As Integer = 1) As Tensor
        Dim count As Integer = ([end] - start + [step] - 1) / [step]
        Dim tensor = New Tensor(New Integer() {count})

        For i = 0 To count - 1
            tensor._Data(i) = start + i * [step]
        Next

        Return tensor
    End Function

    ''' <summary>
    ''' Xavier初始化 - 适用于sigmoid/tanh激活函数
    ''' </summary>
    Public Shared Function XavierInit(fanIn As Integer, fanOut As Integer, Optional seed As Integer? = Nothing) As Tensor
        Dim stdDev As Single = std.Sqrt(2.0 / (fanIn + fanOut))
        Return RandomNormal(New Integer() {fanIn, fanOut}, 0.0F, stdDev, seed)
    End Function

    ''' <summary>
    ''' He初始化 - 适用于ReLU激活函数
    ''' </summary>
    Public Shared Function HeInit(fanIn As Integer, fanOut As Integer, Optional seed As Integer? = Nothing) As Tensor
        Dim stdDev As Single = std.Sqrt(2.0 / fanIn)
        Return RandomNormal(New Integer() {fanIn, fanOut}, 0.0F, stdDev, seed)
    End Function

    ''' <summary>
    ''' 创建标量张量
    ''' Create scalar tensor
    ''' </summary>
    Public Shared Function Scalar(value As Double) As Tensor
        Dim tensor = New Tensor(New Integer() {1})
        tensor._Data(0) = value
        Return tensor
    End Function

    ''' <summary>
    ''' 创建全零张量
    ''' Create zero tensor
    ''' </summary>
    Public Shared Function Zeros(shape As Integer()) As Tensor
        Return New Tensor(shape)
    End Function

    ''' <summary>
    ''' 创建全一张量
    ''' Create ones tensor
    ''' </summary>
    Public Shared Function Ones(shape As Integer()) As Tensor
        Dim tensor = New Tensor(shape)
        Array.Fill(tensor._Data, 1.0)
        Return tensor
    End Function

#End Region

#Region "张量操作方法"

    ''' <summary>
    ''' 克隆张量
    ''' Clone tensor
    ''' </summary>
    ''' <remarks>
    ''' <see cref="Tensor"/>
    ''' </remarks>
    Public Function Clone() As Object Implements ICloneable.Clone
        Return New Tensor(CType(_Data.Clone(), Double()), CType(_Shape.Clone(), Integer()))
    End Function

    ''' <summary>
    ''' 转换为单精度张量 <see cref="TensorF"/>。数据会被复制并逐元素窄化为 Single，
    ''' 用于把双精度生态的结果交给 CFD 求解 / 三维可视化这类内存带宽受限的下游环节。
    ''' </summary>
    ''' <returns>同形状的单精度张量</returns>
    Public Function ToTensorF() As TensorF
        Return TensorF.FromTensor(Me)
    End Function

    ''' <summary>
    ''' 重塑张量形状（来自旧版本）
    ''' 改变张量的维度结构，但不改变数据
    ''' </summary>
    ''' <param name="newDims">新的维度数组</param>
    ''' <returns>如果重塑成功返回True，否则返回False</returns>
    Public Function Reshape(newDims As Integer()) As Boolean
        If MultAll(_Shape) <> MultAll(newDims) Then
            Return False
        Else
            _Shape = CType(newDims.Clone(), Integer())
        End If

        Call UpdateDimProds()

        Return True
    End Function

    ''' <summary>
    ''' 获取指定索引的值
    ''' Get value at specified indices
    ''' </summary>
    Public Function GetValue(ParamArray indices As Integer()) As Double
        Dim flatIndex = GetFlatIndex(indices)
        Return _Data(flatIndex)
    End Function

    ''' <summary>
    ''' 设置指定索引的值
    ''' Set value at specified indices
    ''' </summary>
    Public Sub SetValue(value As Double, ParamArray indices As Integer())
        Dim flatIndex = GetFlatIndex(indices)
        _Data(flatIndex) = value
        System.Threading.Interlocked.Increment(_version)
    End Sub

    ''' <summary>
    ''' 创建变量张量
    ''' Create variable tensor
    ''' </summary>
    Public Shared Function Variable(value As Tensor) As Tensor
        Dim lVariable = CType(value.Clone(), Tensor)
        lVariable.IsVariable = True
        Return lVariable
    End Function

    ''' <summary>
    ''' 将多维索引转换为扁平索引
    ''' Convert multi-dimensional indices to flat index
    ''' </summary>
    Public Function GetFlatIndex(ParamArray indices As Integer()) As Integer
        If indices.Length <> Rank Then
            Throw New ArgumentException($"Expected {Rank} indices, got {indices.Length}")
        End If

        Dim flatIndex = 0
        Dim multiplier = 1

        For i = Rank - 1 To 0 Step -1
            If indices(i) < 0 OrElse indices(i) >= _Shape(i) Then
                Throw New IndexOutOfRangeException($"Index {indices(i)} out of bounds for dimension {i} with size {_Shape(i)}")
            End If
            flatIndex += indices(i) * multiplier
            multiplier *= _Shape(i)
        Next

        Return flatIndex
    End Function

    ''' <summary>
    ''' 将扁平索引转换为多维索引
    ''' Convert flat index to multi-dimensional indices
    ''' </summary>
    Public Function GetIndices(flatIndex As Integer) As Integer()
        Dim indices = New Integer(Rank - 1) {}
        Dim remaining = flatIndex

        For i = Rank - 1 To 0 Step -1
            indices(i) = remaining Mod _Shape(i)
            remaining = CInt(std.Floor(remaining / _Shape(i)))
        Next

        Return indices
    End Function

#End Region

#Region "基本数学运算 - 运算符重载"

    ''' <summary>
    ''' 张量加法（逐元素）
    ''' </summary>
    Public Shared Operator +(a As Tensor, b As Tensor) As Tensor
        ' 检查是否可以进行广播加法（来自旧版本）
        If a.Rank = 2 AndAlso b.Rank = 2 AndAlso
            (a._Shape(0) = 1 AndAlso b._Shape(1) = 1 OrElse a._Shape(1) = 1 AndAlso b._Shape(0) = 1) Then
            Return BroadcastedAddition(a, b)
        End If

        ' 普通逐元素加法
        If Not a.Shape.SequenceEqual(b.Shape) Then
            Throw New ArgumentException("张量形状必须相同才能相加")
        End If

        Return computeKernel.Add(a, b)
    End Operator

    ''' <summary>
    ''' 张量加标量（来自旧版本）
    ''' </summary>
    Public Shared Operator +(t1 As Tensor, f As Single) As Tensor
        Return computeKernel.AddScalar(t1, CDbl(f))
    End Operator

    ''' <summary>
    ''' 张量减法（逐元素）
    ''' </summary>
    Public Shared Operator -(a As Tensor, b As Tensor) As Tensor
        If Not a.Shape.SequenceEqual(b.Shape) Then
            Throw New ArgumentException("张量形状必须相同才能相减")
        End If

        Return computeKernel.Subtract(a, b)
    End Operator

    ''' <summary>
    ''' 张量减标量（来自旧版本）
    ''' </summary>
    Public Shared Operator -(t1 As Tensor, f As Single) As Tensor
        Return t1 + (-f)
    End Operator

    ''' <summary>
    ''' 张量与标量相乘
    ''' </summary>
    Public Shared Operator *(a As Tensor, scalar As Single) As Tensor
        Return computeKernel.MultiplyScalar(a, CDbl(scalar))
    End Operator

    ''' <summary>
    ''' 张量与标量相除
    ''' </summary>
    Public Shared Operator /(a As Tensor, scalar As Single) As Tensor
        Return computeKernel.DivideScalar(a, CDbl(scalar))
    End Operator

    ''' <summary>
    ''' 矩阵乘法运算符（来自旧版本）
    ''' 两个二维张量进行矩阵乘法
    ''' </summary>
    Public Shared Operator *(t1 As Tensor, t2 As Tensor) As Tensor
        ' 检查是否为二维张量
        If t1.Rank <> 2 OrElse t2.Rank <> 2 Then
            Throw New ArgumentException("矩阵乘法需要二维张量")
        End If

        ' 检查维度是否匹配
        If t1._Shape(1) <> t2._Shape(0) Then
            Throw New ArgumentException($"矩阵维度不匹配: {t1._Shape(1)} != {t2._Shape(0)}")
        End If

        Return computeKernel.MatMul(t1, t2)
    End Operator

#End Region

#Region "矩阵运算方法"

    ''' <summary>
    ''' 逐元素乘法（Hadamard积）
    ''' </summary>
    Public Function ElementwiseMultiply(other As Tensor) As Tensor
        If Not Shape.SequenceEqual(other.Shape) Then
            Throw New ArgumentException("张量形状必须相同")
        End If

        Return computeKernel.Multiply(Me, other)
    End Function

    ''' <summary>
    ''' 矩阵乘法（二维张量）
    ''' 这是GNN消息传递的核心运算
    ''' </summary>
    Public Function MatMul(other As Tensor) As Tensor
        If Rank <> 2 OrElse other.Rank <> 2 Then
            Throw New ArgumentException("矩阵乘法需要二维张量")
        End If

        If Shape(1) <> other.Shape(0) Then
            Throw New ArgumentException($"矩阵维度不匹配: {Shape(1)} != {other.Shape(0)}")
        End If

        Return computeKernel.MatMul(Me, other)
    End Function

    ''' <summary>
    ''' 转置
    ''' </summary>
    Public Function Transpose() As Tensor
        If Rank <> 2 Then
            Throw New ArgumentException("只支持二维张量转置")
        End If

        Return computeKernel.Transpose(Me)
    End Function

#End Region

#Region "聚合操作"

    ''' <summary>
    ''' 沿指定轴求和
    ''' </summary>
    Public Function Sum(axis As Integer) As Tensor
        ' keepdims=True 保持与旧版一致的 (1, cols) / (rows, 1) 结果形状
        Return computeKernel.Sum(Me, axis, keepdims:=True)
    End Function

    ''' <summary>
    ''' 计算所有元素的和
    ''' </summary>
    Public Function TotalSum() As Single
        Return CSng(computeKernel.SumAll(Me))
    End Function

    ''' <summary>
    ''' 计算所有元素的平均值
    ''' </summary>
    Public Function Mean() As Single
        Return CSng(computeKernel.MeanAll(Me))
    End Function

    ''' <summary>
    ''' 沿指定轴计算平均值
    ''' </summary>
    Public Function Mean(axis As Integer) As Tensor
        ' keepdims=True 保持与旧版一致的 (1, cols) / (rows, 1) 结果形状
        Return computeKernel.Mean(Me, axis, keepdims:=True)
    End Function

    ''' <summary>
    ''' 计算L2范数（欧几里得范数）
    ''' </summary>
    Public Function L2Norm() As Single
        Return CSng(computeKernel.L2Norm(Me))
    End Function

#End Region

#Region "逐元素函数"

    ''' <summary>
    ''' 对每个元素应用函数
    ''' </summary>
    Public Function Apply(func As Func(Of Single, Single)) As Tensor
        Dim result = New Tensor(Shape)
        For i = 0 To Length - 1
            result._Data(i) = func(CSng(_Data(i)))
        Next
        Return result
    End Function

    ''' <summary>
    ''' 对每个元素应用函数（Double版本）
    ''' </summary>
    Public Function Apply(func As Func(Of Double, Double)) As Tensor
        Dim result = New Tensor(Shape)
        For i = 0 To Length - 1
            result._Data(i) = func(_Data(i))
        Next
        Return result
    End Function

#End Region

#Region "数据转换方法"

    ''' <summary>
    ''' 获取原始数据数组的副本（Single版本）
    ''' </summary>
    Public Function ToArray() As Single()
        Return (From d In _Data Select CSng(d)).ToArray()
    End Function

    ''' <summary>
    ''' 获取原始数据数组的副本（Double版本）
    ''' </summary>
    Public Function ToDoubleArray() As Double()
        Return CType(_Data.Clone(), Double())
    End Function

    ''' <summary>
    ''' 转换为二维数组
    ''' </summary>
    Public Function To2DArray() As Single(,)
        If Rank <> 2 Then
            Throw New InvalidOperationException("只能将二维张量转换为二维数组")
        End If

        Dim result = New Single(Shape(0) - 1, Shape(1) - 1) {}
        For i = 0 To Shape(0) - 1
            For j = 0 To Shape(1) - 1
                result(i, j) = CSng(Me(i, j))
            Next
        Next
        Return result
    End Function

    ''' <summary>
    ''' 转换为二维数组（Double版本）
    ''' </summary>
    Public Function To2DArrayDouble() As Double(,)
        If Rank <> 2 Then
            Throw New InvalidOperationException("只能将二维张量转换为二维数组")
        End If

        Dim result = New Double(Shape(0) - 1, Shape(1) - 1) {}
        For i = 0 To Shape(0) - 1
            For j = 0 To Shape(1) - 1
                result(i, j) = Me(i, j)
            Next
        Next
        Return result
    End Function

#End Region

#Region "行列操作"

    ''' <summary>
    ''' 获取指定行
    ''' </summary>
    Public Function GetRow(rowIndex As Integer) As Tensor
        Dim result = New Tensor(1, Shape(1))
        For j = 0 To Shape(1) - 1
            result(0, j) = Me(rowIndex, j)
        Next
        Return result
    End Function

    ''' <summary>
    ''' 获取指定列
    ''' </summary>
    Public Function GetColumn(colIndex As Integer) As Tensor
        Dim result = New Tensor(Shape(0), 1)
        For i = 0 To Shape(0) - 1
            result(i, 0) = Me(i, colIndex)
        Next
        Return result
    End Function

#End Region

#Region "调试和显示"

    ''' <summary>
    ''' 打印张量内容（用于调试）
    ''' </summary>
    Public Sub Print(Optional name As String = Nothing)
        If Not Equals(name, Nothing) Then
            Console.WriteLine($"{name}:")
        End If

        If Rank = 1 Then
            Console.WriteLine($"[{String.Join(", ", _Data.Select(Function(v) v.ToString("F4")))}]")
        ElseIf Rank = 2 Then
            Console.WriteLine("[")
            For i As Integer = 0 To Shape(0) - 1
                Dim idx As Integer = i
                Dim row = Enumerable.Range(0, Shape(1)).Select(Function(j) Me(idx, j).ToString("F4"))
                Console.WriteLine($"  [{String.Join(", ", row)}]")
            Next
            Console.WriteLine("]")
        Else
            Console.WriteLine($"Tensor with shape [{String.Join(", ", Shape)}]")
        End If
    End Sub

    ''' <summary>
    ''' 转换为字符串表示
    ''' Convert to string representation
    ''' </summary>
    Public Overrides Function ToString() As String
        Return $"Tensor(shape=[{String.Join(",", _Shape)}])"
    End Function

#End Region

#Region "IDisposable 实现"

    ''' <summary>
    ''' 释放资源
    ''' Dispose resources
    ''' </summary>
    Public Sub Dispose() Implements IDisposable.Dispose
        If Not _disposed Then
            Erase _Data
            Erase _Shape
            Erase _DimProds

            If Gradient IsNot Nothing Then
                Call Gradient.Dispose()
            End If

            _disposed = True
        End If
    End Sub

    ''' <summary>
    ''' 析构函数
    ''' </summary>
    Protected Overrides Sub Finalize()
        Dispose()
    End Sub

#End Region

End Class
