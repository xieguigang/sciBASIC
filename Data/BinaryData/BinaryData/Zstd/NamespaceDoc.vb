Option Strict On
Option Explicit On

Namespace Zstd

    ''' <summary>
    ''' # Zstandard（Zstd）压缩编解码
    '''
    ''' 本命名空间为 sciBASIC# 提供 RFC 8878 标准 Zstandard frame 的压缩与解压能力，
    ''' 底层为本项目内的纯托管 VB.NET 实现（由 ZstdSharp 的 zstd v1.6.0 源码移植而来），
    ''' 不依赖任何第三方 NuGet 包，也不加载任何原生动态库。
    '''
    ''' ## 核心类型
    ''' - <see cref="Zstd"/>：一次性压缩 / 解压、长度查询、魔数识别与合法性检查；
    ''' - <see cref="ZstdOutputStream"/>：边写边压缩，输出标准 zstd frame；
    ''' - <see cref="ZstdInputStream"/>：边读边解压，支持拼接 frame。
    '''
    ''' ## 设计取舍
    ''' Zstd 是 LZ77 + FSE / Huffman 熵编码的现代 codec，完整实现包含序列执行、
    ''' 有限状态熵解码、Huffman 树重建、词典与帧头等大量边界条件。与其它 codec
    ''' 一样，这里选择成熟的纯托管实现作为底座，再套一层符合本项目风格的 VB API，
    ''' 既保持「零原生依赖」，又避免重复造轮子带来的正确性风险。
    '''
    ''' ## 与其它 codec 的关系
    ''' - LZ4：追求极致解压速度，无熵编码；
    ''' - LZMA：追求极高压缩率，解压较慢；
    ''' - Zstd：窗口可调、压缩率与速度均衡，适合通用场景。
    ''' </summary>
    Friend Module NamespaceDoc
    End Module
End Namespace
