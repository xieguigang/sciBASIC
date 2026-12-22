Imports Microsoft.VisualBasic.ApplicationServices.Report

''' <summary>
''' Reusable helper returning a representative Block() report covering every
''' supported block type. Requires Core.vbproj (Microsoft.VisualBasic.ApplicationServices.Report).
''' </summary>
Public Module ReportBlocks

    ''' <summary>Build a complete sample report.</summary>
    ''' <param name="imagePath">Path to a local PNG/JPEG for binary renderers (may be a missing path for placeholder testing).</param>
    Public Function Build(Optional imagePath As String = "./chart.png") As Block()
        Return {
            New Block With {.type = "heading", .level = 1, .content = "实验数据分析报告"},
            New Block With {.type = "paragraph", .content = "本报告由 Block 内容块模型生成，可渲染为多种文档格式。"},
            New Block With {.type = "heading", .level = 2, .content = "1. 方法"},
            New Block With {
                .type = "code",
                .language = "vbnet",
                .content = "Dim blocks As Block() = ReportBlocks.Build()" & vbCrLf &
                           "Call blocks.ToHtml(title:=""Report"")"
            },
            New Block With {.type = "blockquote", .content = "内容与版式分离：同一组 Block 可以输出 HTML、DOCX、PDF、RTF 与 XPS。"},
            New Block With {.type = "list", .ordered = True, .items = {"构造内容块数组", "选择目标渲染器", "调用 Render 与 Save"}},
            New Block With {.type = "tasklist", .items = {"检查内容块字段", "验证输出文件"}, .checked = {True, False}},
            New Block With {
                .type = "table",
                .headers = {"样本", "数值", "说明"},
                .alignments = {"left", "right", "left"},
                .rows = {
                    New String() {"S1", "12.5", "对照组"},
                    New String() {"S2", "31.0", "处理组"}
                }
            },
            New Block With {.type = "image", .url = imagePath, .alt = "图 1 结果示意图"},
            New Block With {.type = "link", .url = "https://github.com/xieguigang/sciBASIC", .alt = "sciBASIC", .title = "项目主页"},
            New Block With {.type = "math", .content = "E = mc^2"},
            New Block With {.type = "footnote", .id = "1", .content = "脚注内容。"},
            New Block With {.type = "deflist", .terms = {"Block"}, .definitions = {"格式无关的 markdown 内容块"}},
            New Block With {.type = "hr"},
            New Block With {.type = "heading", .level = 2, .content = "2. 结论"},
            New Block With {.type = "paragraph", .content = "报告生成完成。"}
        }
    End Function

End Module
