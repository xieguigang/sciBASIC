' ---------------------------------------------------------------------------
'  Math/GpuPrecision.vb
'
'  bf16 / fp16 与单精度浮点的 GPU 转换封装（以及 CPU 参考实现）。
'  内核：Kernels\ai_accel.cu 的 ilcudaCast* 系列。
' ---------------------------------------------------------------------------

Imports Microsoft.VisualBasic.Computing.ILCuda.Precision
Imports Microsoft.VisualBasic.Computing.ILCuda.Runtime

Namespace Math

    ''' <summary>bf16 / fp16 转换（GPU 核 + CPU 回退）。</summary>
    Public Module GpuPrecision

        ''' <summary>FP32 -> bf16。</summary>
        Public Function CastF32ToBf16(engine As CudaEngine, values As Single()) As BFloat16()
            If values Is Nothing Then Throw New ArgumentNullException(NameOf(values))
            If values.Length = 0 Then Return New BFloat16() {}

            If Not CanUse(engine, KernelNames.CastF32ToBf16, values.Length) Then
                Return CastF32ToBf16Cpu(values)
            End If

            Using src As New DeviceBuffer(Of Single)(values.Length),
                  dst As New DeviceBuffer(Of BFloat16)(values.Length)

                src.Write(values)
                engine.GetKernel(KernelNames.CastF32ToBf16).Launch1D(
                    values.Length, 256, 0, src, dst, values.Length)

                Return dst.Read()
            End Using
        End Function

        ''' <summary>bf16 -> FP32。</summary>
        Public Function CastBf16ToF32(engine As CudaEngine, values As BFloat16()) As Single()
            If values Is Nothing Then Throw New ArgumentNullException(NameOf(values))
            If values.Length = 0 Then Return New Single() {}

            If Not CanUse(engine, KernelNames.CastBf16ToF32, values.Length) Then
                Return CastBf16ToF32Cpu(values)
            End If

            Using src As New DeviceBuffer(Of BFloat16)(values.Length),
                  dst As New DeviceBuffer(Of Single)(values.Length)

                src.Write(values)
                engine.GetKernel(KernelNames.CastBf16ToF32).Launch1D(
                    values.Length, 256, 0, src, dst, values.Length)

                Return dst.Read()
            End Using
        End Function

        ''' <summary>FP32 -> fp16。</summary>
        Public Function CastF32ToF16(engine As CudaEngine, values As Single()) As Float16()
            If values Is Nothing Then Throw New ArgumentNullException(NameOf(values))
            If values.Length = 0 Then Return New Float16() {}

            If Not CanUse(engine, KernelNames.CastF32ToF16, values.Length) Then
                Return CastF32ToF16Cpu(values)
            End If

            Using src As New DeviceBuffer(Of Single)(values.Length),
                  dst As New DeviceBuffer(Of Float16)(values.Length)

                src.Write(values)
                engine.GetKernel(KernelNames.CastF32ToF16).Launch1D(
                    values.Length, 256, 0, src, dst, values.Length)

                Return dst.Read()
            End Using
        End Function

        ''' <summary>fp16 -> FP32。</summary>
        Public Function CastF16ToF32(engine As CudaEngine, values As Float16()) As Single()
            If values Is Nothing Then Throw New ArgumentNullException(NameOf(values))
            If values.Length = 0 Then Return New Single() {}

            If Not CanUse(engine, KernelNames.CastF16ToF32, values.Length) Then
                Return CastF16ToF32Cpu(values)
            End If

            Using src As New DeviceBuffer(Of Float16)(values.Length),
                  dst As New DeviceBuffer(Of Single)(values.Length)

                src.Write(values)
                engine.GetKernel(KernelNames.CastF16ToF32).Launch1D(
                    values.Length, 256, 0, src, dst, values.Length)

                Return dst.Read()
            End Using
        End Function

        ' ---- CPU 参考实现 ----

        Public Function CastF32ToBf16Cpu(values As Single()) As BFloat16()
            Dim result(values.Length - 1) As BFloat16

            For i As Integer = 0 To values.Length - 1
                result(i) = BFloat16.FromSingle(values(i))
            Next

            Return result
        End Function

        Public Function CastBf16ToF32Cpu(values As BFloat16()) As Single()
            Dim result(values.Length - 1) As Single

            For i As Integer = 0 To values.Length - 1
                result(i) = values(i).ToSingle()
            Next

            Return result
        End Function

        Public Function CastF32ToF16Cpu(values As Single()) As Float16()
            Dim result(values.Length - 1) As Float16

            For i As Integer = 0 To values.Length - 1
                result(i) = Float16.FromSingle(values(i))
            Next

            Return result
        End Function

        Public Function CastF16ToF32Cpu(values As Float16()) As Single()
            Dim result(values.Length - 1) As Single

            For i As Integer = 0 To values.Length - 1
                result(i) = values(i).ToSingle()
            Next

            Return result
        End Function

        Private Function CanUse(engine As CudaEngine, kernelName As String, count As Integer) As Boolean
            If engine Is Nothing OrElse count <= 0 Then Return False

            Dim kernel As CudaKernel = Nothing
            Return engine.TryGetKernel(kernelName, kernel)
        End Function

    End Module

End Namespace
