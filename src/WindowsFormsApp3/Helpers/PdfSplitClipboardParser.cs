using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using WindowsFormsApp3.Services;

namespace WindowsFormsApp3.Helpers
{
    /// <summary>
    /// PDF拆分数据剪贴板解析工具
    /// 负责解析从Excel、WPS、记事本或网页等复制的表格文本并转为拆分项列表
    /// </summary>
    public static class PdfSplitClipboardParser
    {
        private static readonly string[] KnownHeaderKeywords = new[]
        {
            "文件名", "文件名称", "名称", "filename", "file",
            "页数", "页码", "页面", "总页数", "p数", "pagecount", "pages", "page",
            "序号", "索引", "index", "order", "订单号", "数量", "qty"
        };

        /// <summary>
        /// 解析剪贴板文本为拆分文件信息列表
        /// </summary>
        /// <param name="clipboardText">剪贴板文本内容</param>
        /// <param name="defaultBaseFileName">默认文件名基准（若用户只复制了纯数字页数列表）</param>
        /// <returns>拆分文件项列表</returns>
        public static List<SplitFileInfo> Parse(string clipboardText, string defaultBaseFileName = null)
        {
            var result = new List<SplitFileInfo>();
            if (string.IsNullOrWhiteSpace(clipboardText))
            {
                return result;
            }

            var lines = clipboardText.Split(new[] { "\r\n", "\r", "\n" }, StringSplitOptions.RemoveEmptyEntries);
            if (lines.Length == 0)
            {
                return result;
            }

            string baseName = "拆分文件";
            if (!string.IsNullOrWhiteSpace(defaultBaseFileName))
            {
                baseName = Path.GetFileNameWithoutExtension(defaultBaseFileName);
            }

            int startLine = 0;
            // 检查第一行是否为表头
            if (lines.Length > 0 && IsHeaderLine(lines[0]))
            {
                startLine = 1;
            }

            int autoIndex = 1;
            for (int i = startLine; i < lines.Length; i++)
            {
                string line = lines[i].Trim();
                if (string.IsNullOrEmpty(line))
                    continue;

                var columns = SplitLine(line);
                if (columns.Count == 0)
                    continue;

                string fileName = null;
                int pageCount = 0;

                if (columns.Count == 1)
                {
                    // 单列情况：优先判断是否为纯数字（页数）
                    string col0 = columns[0].Trim();
                    if (int.TryParse(col0, out int pc) && pc > 0)
                    {
                        pageCount = pc;
                        fileName = $"{baseName}_{autoIndex:D2}.pdf";
                    }
                    else
                    {
                        // 非纯数字，尝试提取其中数值作为页数，其余部分或原值作为文件名
                        var numMatch = Regex.Match(col0, @"\d+");
                        if (numMatch.Success && int.TryParse(numMatch.Value, out int extractedPc) && extractedPc > 0)
                        {
                            pageCount = extractedPc;
                            fileName = col0;
                        }
                        else
                        {
                            // 无法识别数字，作为文件名，页数默认为1
                            fileName = col0;
                            pageCount = 1;
                        }
                    }
                }
                else
                {
                    // 双列及以上情况：查找哪个是页数数字列
                    string col0 = columns[0].Trim();
                    string col1 = columns[1].Trim();

                    bool col0IsNum = int.TryParse(col0, out int num0) && num0 > 0;
                    bool col1IsNum = int.TryParse(col1, out int num1) && num1 > 0;

                    if (col1IsNum && !col0IsNum)
                    {
                        // 常见模式：A列为文件名，B列为页数
                        fileName = col0;
                        pageCount = num1;
                    }
                    else if (col0IsNum && !col1IsNum)
                    {
                        // 倒置模式：A列为页数，B列为文件名
                        fileName = col1;
                        pageCount = num0;
                    }
                    else if (col1IsNum && col0IsNum)
                    {
                        // 两列都是数字：检查是否为 序号 + 文件名(或页数)
                        if (num0 == autoIndex && columns.Count >= 3)
                        {
                            // 列0是序号，查看列1和列2
                            string col2 = columns[2].Trim();
                            if (int.TryParse(col2, out int num2) && num2 > 0)
                            {
                                fileName = col1;
                                pageCount = num2;
                            }
                            else
                            {
                                fileName = col2;
                                pageCount = num1;
                            }
                        }
                        else
                        {
                            // 默认第一列为文件名（数字编号），第二列为页数
                            fileName = col0;
                            pageCount = num1;
                        }
                    }
                    else
                    {
                        // 两列都不是纯数字，尝试在某列中正则提取数字
                        var match1 = Regex.Match(col1, @"\d+");
                        if (match1.Success && int.TryParse(match1.Value, out int p1) && p1 > 0)
                        {
                            fileName = col0;
                            pageCount = p1;
                        }
                        else
                        {
                            var match0 = Regex.Match(col0, @"\d+");
                            if (match0.Success && int.TryParse(match0.Value, out int p0) && p0 > 0)
                            {
                                fileName = col1;
                                pageCount = p0;
                            }
                            else
                            {
                                fileName = col0;
                                pageCount = 1;
                            }
                        }
                    }
                }

                if (pageCount <= 0)
                    pageCount = 1;

                if (string.IsNullOrWhiteSpace(fileName))
                {
                    fileName = $"{baseName}_{autoIndex:D2}.pdf";
                }

                // 规范化文件名扩展名
                if (!fileName.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase))
                {
                    fileName += ".pdf";
                }

                result.Add(new SplitFileInfo
                {
                    FileName = fileName,
                    PageCount = pageCount
                });

                autoIndex++;
            }

            return result;
        }

        /// <summary>
        /// 将单行文本按分隔符切分为列
        /// 支持制表符 \t、逗号 ,、分号 ; 或多空格
        /// </summary>
        public static List<string> SplitLine(string line)
        {
            var result = new List<string>();
            if (string.IsNullOrEmpty(line))
                return result;

            // 优先检查制表符 \t（Excel、WPS复制的标准格式）
            if (line.Contains('\t'))
            {
                return line.Split('\t').Select(c => c.Trim()).ToList();
            }

            // 检查 CSV 逗号分隔
            if (line.Contains(','))
            {
                return SplitCsv(line);
            }

            // 检查分号分隔
            if (line.Contains(';'))
            {
                return line.Split(';').Select(c => c.Trim()).ToList();
            }

            // 检查多空格分隔（至少2个连续空格分隔列）
            if (Regex.IsMatch(line, @"\s{2,}"))
            {
                return Regex.Split(line, @"\s{2,}").Select(c => c.Trim()).Where(c => !string.IsNullOrEmpty(c)).ToList();
            }

            // 否则整行作为单个单元格
            result.Add(line.Trim());
            return result;
        }

        private static List<string> SplitCsv(string line)
        {
            var result = new List<string>();
            bool inQuotes = false;
            var current = new System.Text.StringBuilder();

            for (int i = 0; i < line.Length; i++)
            {
                char c = line[i];
                if (c == '"')
                {
                    if (inQuotes && i + 1 < line.Length && line[i + 1] == '"')
                    {
                        current.Append('"');
                        i++;
                    }
                    else
                    {
                        inQuotes = !inQuotes;
                    }
                }
                else if (c == ',' && !inQuotes)
                {
                    result.Add(current.ToString().Trim());
                    current.Clear();
                }
                else
                {
                    current.Append(c);
                }
            }
            result.Add(current.ToString().Trim());
            return result;
        }

        /// <summary>
        /// 判断是否为表头行
        /// </summary>
        private static bool IsHeaderLine(string line)
        {
            if (string.IsNullOrWhiteSpace(line))
                return false;

            var cols = SplitLine(line);
            if (cols.Count == 0)
                return false;

            // 如果有任何列是正整数（常见于第二列页数），则该行绝非纯文本表头行，而是实际数据
            if (cols.Any(c => int.TryParse(c.Trim(), out int n) && n > 0))
            {
                return false;
            }

            int matchedCount = 0;
            foreach (var col in cols)
            {
                string lower = col.Trim().ToLowerInvariant();
                if (KnownHeaderKeywords.Any(k => lower.Equals(k, StringComparison.OrdinalIgnoreCase) || lower.Contains(k)))
                {
                    matchedCount++;
                }
            }

            return matchedCount > 0;
        }
    }
}
