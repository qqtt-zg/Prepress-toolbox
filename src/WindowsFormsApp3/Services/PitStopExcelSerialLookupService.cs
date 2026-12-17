using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using OfficeOpenXml;
using WindowsFormsApp3.Models;

namespace WindowsFormsApp3.Services
{
    /// <summary>
    /// 从 Excel 对照表解析出的单款订单记录。
    /// </summary>
    internal sealed class PitStopExcelSerialRow
    {
        public int RowNumber { get; set; }
        public List<int> AllRowNumbers { get; } = new List<int>();
        public string FileKey { get; set; }
        public string RawFileName { get; set; }
        public string SerialRangeText { get; set; }
        public string SpecText { get; set; }
        public SizeF? FinishedSize { get; set; }
        public int? Quantity { get; set; }
    }

    /// <summary>
    /// 已加载到流水号助手中的 Excel 对照表实例，负责按文件名匹配、回写表格已读标记及「已读款数（如 1/27）」去重登记。
    /// </summary>
    internal sealed class PitStopExcelSerialWorkbook
    {
        private readonly Dictionary<string, PitStopExcelSerialRow> _rowsByKey;
        private readonly HashSet<string> _readStyleKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        public PitStopExcelSerialWorkbook(
            string filePath,
            string sheetName,
            int headerRowNumber,
            string matchedFileNameColumn,
            string matchedSerialColumn,
            string matchedSpecColumn,
            string matchedQuantityColumn,
            int markColumnIndex,
            string matchedMarkColumn,
            Dictionary<string, PitStopExcelSerialRow> rowsByKey,
            IEnumerable<string> initialReadKeys = null)
        {
            FilePath = filePath ?? "";
            FileName = Path.GetFileName(FilePath);
            SheetName = sheetName ?? "";
            HeaderRowNumber = Math.Max(1, headerRowNumber);
            MatchedFileNameColumn = matchedFileNameColumn ?? "";
            MatchedSerialColumn = matchedSerialColumn ?? "";
            MatchedSpecColumn = matchedSpecColumn ?? "";
            MatchedQuantityColumn = matchedQuantityColumn ?? "";
            MarkColumnIndex = Math.Max(0, markColumnIndex);
            MatchedMarkColumn = matchedMarkColumn ?? "";
            _rowsByKey = rowsByKey ?? new Dictionary<string, PitStopExcelSerialRow>(StringComparer.OrdinalIgnoreCase);
            if (initialReadKeys != null)
            {
                foreach (string key in initialReadKeys)
                {
                    if (!string.IsNullOrEmpty(key) && _rowsByKey.ContainsKey(key))
                        _readStyleKeys.Add(key);
                }
            }
            InitialRestoredReadCount = _readStyleKeys.Count;
        }

        public string FilePath { get; }
        public string FileName { get; }
        public string SheetName { get; }
        public int HeaderRowNumber { get; }
        public string MatchedFileNameColumn { get; }
        public string MatchedSerialColumn { get; }
        public string MatchedSpecColumn { get; }
        public string MatchedQuantityColumn { get; }
        public int MarkColumnIndex { get; private set; }
        public string MatchedMarkColumn { get; private set; }
        /// <summary>打开表格时从 Excel 已读标记列直接恢复的款数。</summary>
        public int InitialRestoredReadCount { get; }
        /// <summary>是否存在尚未成功回写到 Excel 磁盘文件的进度变更（常见于文件正被 Excel 打开占用）。</summary>
        public bool HasPendingDiskSync { get; set; }
        public string LastDiskSyncError { get; set; }

        public IEnumerable<PitStopExcelSerialRow> AllRows => _rowsByKey.Values;

        internal void UpdateMarkColumn(int columnIndex, string headerName)
        {
            MarkColumnIndex = Math.Max(0, columnIndex);
            MatchedMarkColumn = headerName ?? "";
        }

        /// <summary>表中去重后的总款数（如 27 款）。</summary>
        public int TotalStyles => _rowsByKey.Count;

        /// <summary>已成功读取并登记的去重款数（读取同款不累加）。</summary>
        public int ReadStyleCount => _readStyleKeys.Count;

        public bool IsAllRead => TotalStyles > 0 && ReadStyleCount >= TotalStyles;

        public string ProgressText => $"{ReadStyleCount}/{TotalStyles}";

        public bool TryLookup(string pdfPathOrFileName, out PitStopExcelSerialRow row)
        {
            row = null;
            string key = PitStopExcelSerialLookupService.NormalizeFileKey(pdfPathOrFileName);
            if (string.IsNullOrEmpty(key))
                return false;
            return _rowsByKey.TryGetValue(key, out row);
        }

        /// <summary>
        /// 登记某一款已完成读取。若为首次读取该款返回 true（计数 +1）；同款重复读取返回 false（计数不变）。
        /// </summary>
        public bool RegisterStyleRead(PitStopExcelSerialRow row)
        {
            if (row == null || string.IsNullOrEmpty(row.FileKey) || !_rowsByKey.ContainsKey(row.FileKey))
                return false;
            return _readStyleKeys.Add(row.FileKey);
        }

        public bool IsStyleRead(PitStopExcelSerialRow row) =>
            row != null && !string.IsNullOrEmpty(row.FileKey) && _readStyleKeys.Contains(row.FileKey);

        public void ResetReadProgress() => _readStyleKeys.Clear();

        /// <summary>在用户调整列名配置并重新载入同一张表时，保留仍然有效的已读款数进度。</summary>
        public void RestoreReadKeysFrom(PitStopExcelSerialWorkbook previous)
        {
            if (previous == null)
                return;
            foreach (string key in previous._readStyleKeys)
            {
                if (_rowsByKey.ContainsKey(key))
                    _readStyleKeys.Add(key);
            }
        }
    }

    internal sealed class PitStopExcelLoadResult
    {
        public bool Success { get; set; }
        public PitStopExcelSerialWorkbook Workbook { get; set; }
        public string ErrorMessage { get; set; }
    }

    /// <summary>
    /// 负责按默认别名或用户自定义列名读取 Excel（.xlsx/.xlsm）订单表，为流水号助手提供
    /// 文件名 → 计划跟踪号（流水号范围）、规格型号（成品尺寸）与采购数量查询。
    /// </summary>
    internal static class PitStopExcelSerialLookupService
    {
        internal static readonly string[] DefaultFileNameHeaders =
        {
            "重命名后文件名", "文件名", "PDF文件名", "输出文件名", "新文件名", "原PDF文件名"
        };

        internal static readonly string[] DefaultSerialHeaders =
        {
            "计划跟踪号", "流水号范围", "流水号", "序列号范围", "序列号", "号段"
        };

        internal static readonly string[] DefaultSpecHeaders =
        {
            "规格型号", "成品尺寸", "尺寸", "规格"
        };

        internal static readonly string[] DefaultQuantityHeaders =
        {
            "采购数量", "订单数量", "数量", "张数"
        };

        internal const string DefaultMarkColumnHeader = "流水号进度";
        internal const string DefaultReadMarkValue = "已读";

        internal static readonly string[] DefaultMarkHeaders =
        {
            "流水号进度", "已读标记", "读取进度", "读取状态", "流水号标记", "已读"
        };

        private static readonly object DiskWriteSyncRoot = new object();
        private static readonly char[] HeaderSeparators = { ',', '，', ';', '；', '|', '\r', '\n' };

        public static bool IsSupportedExcelExtension(string path)
        {
            if (string.IsNullOrWhiteSpace(path))
                return false;
            string ext = Path.GetExtension(path);
            return string.Equals(ext, ".xlsx", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(ext, ".xlsm", StringComparison.OrdinalIgnoreCase);
        }

        public static bool IsAnyExcelExtension(string path)
        {
            if (string.IsNullOrWhiteSpace(path))
                return false;
            string ext = Path.GetExtension(path);
            return IsSupportedExcelExtension(path) ||
                string.Equals(ext, ".xls", StringComparison.OrdinalIgnoreCase);
        }

        public static PitStopExcelLoadResult LoadWorkbook(string filePath, PitStopSerialOptions options = null)
        {
            if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath))
            {
                return new PitStopExcelLoadResult
                {
                    Success = false,
                    ErrorMessage = "Excel 文件不存在，请重新选择。"
                };
            }

            if (string.Equals(Path.GetExtension(filePath), ".xls", StringComparison.OrdinalIgnoreCase))
            {
                return new PitStopExcelLoadResult
                {
                    Success = false,
                    ErrorMessage = "暂不支持旧版 .xls 格式，请先在 Excel 中另存为 .xlsx 后再导入。"
                };
            }

            if (!IsSupportedExcelExtension(filePath))
            {
                return new PitStopExcelLoadResult
                {
                    Success = false,
                    ErrorMessage = "仅支持导入 .xlsx / .xlsm 格式的 Excel 表格。"
                };
            }

            string[] fileCandidates = BuildCandidateHeaders(options?.ExcelFileNameColumns, DefaultFileNameHeaders);
            string[] serialCandidates = BuildCandidateHeaders(options?.ExcelSerialRangeColumns, DefaultSerialHeaders);
            string[] specCandidates = BuildCandidateHeaders(options?.ExcelSpecColumns, DefaultSpecHeaders);
            string[] qtyCandidates = BuildCandidateHeaders(options?.ExcelQuantityColumns, DefaultQuantityHeaders);

            try
            {
                ExcelPackage.LicenseContext = LicenseContext.NonCommercial;
                using var stream = new FileStream(filePath, FileMode.Open, FileAccess.Read,
                    FileShare.ReadWrite | FileShare.Delete);
                using var package = new ExcelPackage(stream);

                if (package.Workbook.Worksheets.Count == 0)
                {
                    return new PitStopExcelLoadResult
                    {
                        Success = false,
                        ErrorMessage = "该 Excel 没有任何工作表。"
                    };
                }

                foreach (var sheet in package.Workbook.Worksheets)
                {
                    if (sheet.Dimension == null)
                        continue;

                    int startRow = sheet.Dimension.Start.Row;
                    int endRow = sheet.Dimension.End.Row;
                    int startCol = sheet.Dimension.Start.Column;
                    int endCol = sheet.Dimension.End.Column;
                    int headerScanLimit = Math.Min(endRow, startRow + 9);

                    for (int r = startRow; r <= headerScanLimit; r++)
                    {
                        var headers = new Dictionary<int, string>();
                        for (int c = startCol; c <= endCol; c++)
                        {
                            string headerText = NormalizeHeader(sheet.Cells[r, c].Text);
                            if (!string.IsNullOrEmpty(headerText))
                                headers[c] = headerText;
                        }

                        if (!TryMatchColumn(headers, fileCandidates, out int fileCol, out string matchedFileHeader) ||
                            !TryMatchColumn(headers, serialCandidates, out int serialCol, out string matchedSerialHeader))
                        {
                            continue;
                        }

                        TryMatchColumn(headers, specCandidates, out int specCol, out string matchedSpecHeader);
                        TryMatchColumn(headers, qtyCandidates, out int qtyCol, out string matchedQtyHeader);
                        TryMatchColumn(headers, DefaultMarkHeaders, out int markCol, out string matchedMarkHeader);

                        var rowsByKey = new Dictionary<string, PitStopExcelSerialRow>(StringComparer.OrdinalIgnoreCase);
                        var initialReadKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                        for (int dataRow = r + 1; dataRow <= endRow; dataRow++)
                        {
                            string rawFile = (sheet.Cells[dataRow, fileCol].Text ?? "").Trim();
                            string key = NormalizeFileKey(rawFile);
                            if (string.IsNullOrEmpty(key))
                                continue;

                            string serialText = (sheet.Cells[dataRow, serialCol].Text ?? "").Trim();
                            string specText = specCol > 0 ? (sheet.Cells[dataRow, specCol].Text ?? "").Trim() : "";
                            int? quantity = qtyCol > 0 ? TryParsePositiveInt(sheet.Cells[dataRow, qtyCol].Text) : null;
                            if (markCol > 0 && IsReadMarkText(sheet.Cells[dataRow, markCol].Text))
                                initialReadKeys.Add(key);

                            var entry = new PitStopExcelSerialRow
                            {
                                RowNumber = dataRow,
                                FileKey = key,
                                RawFileName = rawFile,
                                SerialRangeText = serialText,
                                SpecText = specText,
                                FinishedSize = PitStopFinishedSizeService.FindExpectedSizeFromSpec(specText),
                                Quantity = quantity
                            };
                            entry.AllRowNumbers.Add(dataRow);

                            if (!rowsByKey.TryGetValue(key, out var existing))
                            {
                                rowsByKey[key] = entry;
                            }
                            else
                            {
                                existing.AllRowNumbers.Add(dataRow);
                                if (string.IsNullOrWhiteSpace(existing.SerialRangeText) && !string.IsNullOrWhiteSpace(entry.SerialRangeText))
                                {
                                    // 若表内存在同名重复行且前一条跟踪号为空，优先保留含流水号的那一条并合并行号
                                    entry.AllRowNumbers.Clear();
                                    entry.AllRowNumbers.AddRange(existing.AllRowNumbers);
                                    rowsByKey[key] = entry;
                                }
                            }
                        }

                        if (rowsByKey.Count == 0)
                        {
                            return new PitStopExcelLoadResult
                            {
                                Success = false,
                                ErrorMessage = $"在工作表「{sheet.Name}」中找到了「{matchedFileHeader}」和「{matchedSerialHeader}」列，但下方没有有效文件名记录。"
                            };
                        }

                        return new PitStopExcelLoadResult
                        {
                            Success = true,
                            Workbook = new PitStopExcelSerialWorkbook(
                                filePath,
                                sheet.Name,
                                r,
                                matchedFileHeader,
                                matchedSerialHeader,
                                matchedSpecHeader,
                                matchedQtyHeader,
                                markCol,
                                matchedMarkHeader,
                                rowsByKey,
                                initialReadKeys)
                        };
                    }
                }

                return new PitStopExcelLoadResult
                {
                    Success = false,
                    ErrorMessage = $"未在表格中找到所需表头列（需包含文件名列如「{fileCandidates[0]}」和流水号列如「{serialCandidates[0]}」），可在设置中自定义列名。"
                };
            }
            catch (Exception ex)
            {
                return new PitStopExcelLoadResult
                {
                    Success = false,
                    ErrorMessage = "读取 Excel 表格失败：" + ex.Message
                };
            }
        }

        /// <summary>
        /// 将当前内存中全部已读款数进度回写到原 Excel 文件的「流水号进度」列（若无该列则在最右侧自动新增，不动原表其他列与公式）。
        /// 采用内存流先完成序列化再单句柄原位写回，零临时文件闪现；若文件正被 Excel 打开占用则安全返回失败而不破坏原文件。
        /// </summary>
        public static (bool Success, string ErrorMessage) SyncReadMarksToFile(PitStopExcelSerialWorkbook workbook)
        {
            if (workbook == null || string.IsNullOrWhiteSpace(workbook.FilePath) || !File.Exists(workbook.FilePath))
                return (false, "Excel 文件不存在，无法写入已读标记。");

            if (!IsSupportedExcelExtension(workbook.FilePath))
                return (false, "仅支持向 .xlsx / .xlsm 文件写入已读标记。");

            lock (DiskWriteSyncRoot)
            {
                try
                {
                    ExcelPackage.LicenseContext = LicenseContext.NonCommercial;
                    using var fileStream = new FileStream(workbook.FilePath, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
                    byte[] rawBytes;
                    using (var readCopy = new MemoryStream())
                    {
                        fileStream.CopyTo(readCopy);
                        rawBytes = readCopy.ToArray();
                    }

                    using var inStream = new MemoryStream(rawBytes);
                    using var package = new ExcelPackage(inStream);
                    var sheet = !string.IsNullOrEmpty(workbook.SheetName)
                        ? package.Workbook.Worksheets[workbook.SheetName]
                        : package.Workbook.Worksheets.FirstOrDefault();
                    if (sheet == null)
                        return (false, $"未找到工作表「{workbook.SheetName}」。");

                    int headerRow = workbook.HeaderRowNumber;
                    int startCol = sheet.Dimension?.Start.Column ?? 1;
                    int endCol = sheet.Dimension?.End.Column ?? 1;

                    var headers = new Dictionary<int, string>();
                    for (int c = startCol; c <= endCol; c++)
                    {
                        string h = NormalizeHeader(sheet.Cells[headerRow, c].Text);
                        if (!string.IsNullOrEmpty(h))
                            headers[c] = h;
                    }

                    int markCol;
                    string markHeader;
                    if (TryMatchColumn(headers, DefaultMarkHeaders, out int existingCol, out string existingHeader))
                    {
                        markCol = existingCol;
                        markHeader = existingHeader;
                    }
                    else
                    {
                        markCol = endCol + 1;
                        markHeader = DefaultMarkColumnHeader;
                        var headerCell = sheet.Cells[headerRow, markCol];
                        headerCell.Value = markHeader;
                        headerCell.Style.Font.Bold = true;
                        headerCell.Style.Font.Color.SetColor(Color.FromArgb(21, 128, 61));
                        headerCell.Style.Fill.PatternType = OfficeOpenXml.Style.ExcelFillStyle.Solid;
                        headerCell.Style.Fill.BackgroundColor.SetColor(Color.FromArgb(236, 253, 243));
                        headerCell.Style.HorizontalAlignment = OfficeOpenXml.Style.ExcelHorizontalAlignment.Center;
                        if (sheet.Column(markCol).Width < 12)
                            sheet.Column(markCol).Width = 12;
                    }

                    workbook.UpdateMarkColumn(markCol, markHeader);

                    foreach (var row in workbook.AllRows)
                    {
                        bool isRead = workbook.IsStyleRead(row);
                        var targetRows = row.AllRowNumbers.Count > 0 ? row.AllRowNumbers : new List<int> { row.RowNumber };
                        foreach (int rowNum in targetRows)
                        {
                            if (rowNum <= headerRow)
                                continue;
                            var cell = sheet.Cells[rowNum, markCol];
                            if (isRead)
                            {
                                if (!IsReadMarkText(cell.Text))
                                {
                                    cell.Value = DefaultReadMarkValue;
                                }
                                cell.Style.Font.Bold = true;
                                cell.Style.Font.Color.SetColor(Color.FromArgb(21, 128, 61));
                                cell.Style.Fill.PatternType = OfficeOpenXml.Style.ExcelFillStyle.Solid;
                                cell.Style.Fill.BackgroundColor.SetColor(Color.FromArgb(220, 252, 231));
                                cell.Style.HorizontalAlignment = OfficeOpenXml.Style.ExcelHorizontalAlignment.Center;
                            }
                            else if (!string.IsNullOrWhiteSpace(cell.Text))
                            {
                                cell.Value = null;
                                cell.Style.Fill.PatternType = OfficeOpenXml.Style.ExcelFillStyle.None;
                                cell.Style.Font.Bold = false;
                            }
                        }
                    }

                    using var outStream = new MemoryStream();
                    package.SaveAs(outStream);
                    outStream.Position = 0;

                    fileStream.SetLength(0);
                    fileStream.Position = 0;
                    outStream.WriteTo(fileStream);
                    fileStream.Flush();

                    workbook.HasPendingDiskSync = false;
                    workbook.LastDiskSyncError = null;
                    return (true, null);
                }
                catch (IOException)
                {
                    string msg = "Excel 表格正被其他程序打开占用，关闭 Excel 后将自动补写进度标记。";
                    workbook.HasPendingDiskSync = true;
                    workbook.LastDiskSyncError = msg;
                    return (false, msg);
                }
                catch (UnauthorizedAccessException)
                {
                    string msg = "Excel 表格为只读或无写入权限，仅保留本次内存进度。";
                    workbook.HasPendingDiskSync = true;
                    workbook.LastDiskSyncError = msg;
                    return (false, msg);
                }
                catch (Exception ex)
                {
                    string msg = "写入 Excel 进度标记失败：" + ex.Message;
                    workbook.HasPendingDiskSync = true;
                    workbook.LastDiskSyncError = msg;
                    return (false, msg);
                }
            }
        }

        internal static bool IsReadMarkText(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw))
                return false;
            string s = raw.Normalize(NormalizationForm.FormKC).Trim();
            if (s.Equals("已读", StringComparison.OrdinalIgnoreCase) ||
                s.Equals("已完成", StringComparison.OrdinalIgnoreCase) ||
                s.Equals("完成", StringComparison.OrdinalIgnoreCase) ||
                s.Equals("已标记", StringComparison.OrdinalIgnoreCase) ||
                s.Equals("✓", StringComparison.Ordinal) ||
                s.Equals("√", StringComparison.Ordinal) ||
                s.Equals("✔", StringComparison.Ordinal) ||
                s.Equals("是", StringComparison.Ordinal) ||
                s.Equals("Y", StringComparison.OrdinalIgnoreCase) ||
                s.Equals("YES", StringComparison.OrdinalIgnoreCase) ||
                s.Equals("TRUE", StringComparison.OrdinalIgnoreCase) ||
                s.Equals("1", StringComparison.Ordinal) ||
                s.Equals("OK", StringComparison.OrdinalIgnoreCase) ||
                s.Equals("DONE", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
            return s.StartsWith("已读", StringComparison.OrdinalIgnoreCase) ||
                   s.StartsWith("已完成", StringComparison.OrdinalIgnoreCase) ||
                   s.StartsWith("✓", StringComparison.Ordinal) ||
                   s.StartsWith("√", StringComparison.Ordinal);
        }

        internal static string NormalizeFileKey(string pathOrFileName)
        {
            if (string.IsNullOrWhiteSpace(pathOrFileName))
                return "";

            string trimmed = pathOrFileName.Trim().Trim('"');
            int slash = Math.Max(trimmed.LastIndexOf('\\'), trimmed.LastIndexOf('/'));
            string fileName = slash >= 0 ? trimmed.Substring(slash + 1).Trim() : trimmed;
            if (fileName.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase))
                fileName = fileName.Substring(0, fileName.Length - 4).TrimEnd();
            return fileName.Normalize(NormalizationForm.FormKC);
        }

        private static string[] BuildCandidateHeaders(string customSpec, string[] defaults)
        {
            var list = new List<string>();
            if (!string.IsNullOrWhiteSpace(customSpec))
            {
                foreach (string part in customSpec.Split(HeaderSeparators, StringSplitOptions.RemoveEmptyEntries))
                {
                    string normalized = NormalizeHeader(part);
                    if (!string.IsNullOrEmpty(normalized) && !list.Contains(normalized, StringComparer.OrdinalIgnoreCase))
                        list.Add(normalized);
                }
            }
            foreach (string def in defaults)
            {
                string normalized = NormalizeHeader(def);
                if (!string.IsNullOrEmpty(normalized) && !list.Contains(normalized, StringComparer.OrdinalIgnoreCase))
                    list.Add(normalized);
            }
            return list.ToArray();
        }

        private static string NormalizeHeader(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw))
                return "";
            var sb = new StringBuilder(raw.Length);
            foreach (char ch in raw.Normalize(NormalizationForm.FormKC))
            {
                if (!char.IsWhiteSpace(ch))
                    sb.Append(ch);
            }
            return sb.ToString();
        }

        private static bool TryMatchColumn(
            Dictionary<int, string> headers,
            string[] candidates,
            out int columnIndex,
            out string matchedHeader)
        {
            // 先精确匹配（按候选优先级），避免“文件名”抢先匹配到“原PDF文件名”
            foreach (string candidate in candidates)
            {
                foreach (var pair in headers)
                {
                    if (string.Equals(pair.Value, candidate, StringComparison.OrdinalIgnoreCase))
                    {
                        columnIndex = pair.Key;
                        matchedHeader = pair.Value;
                        return true;
                    }
                }
            }

            // 次级包含匹配（仅针对长度 >= 3 的候选，如“重命名后文件名(含后缀)”）
            foreach (string candidate in candidates)
            {
                if (candidate.Length < 3)
                    continue;
                foreach (var pair in headers)
                {
                    if (pair.Value.IndexOf(candidate, StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        columnIndex = pair.Key;
                        matchedHeader = pair.Value;
                        return true;
                    }
                }
            }

            columnIndex = 0;
            matchedHeader = "";
            return false;
        }

        private static int? TryParsePositiveInt(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw))
                return null;
            string cleaned = raw.Normalize(NormalizationForm.FormKC).Trim().Replace(",", "");
            if (int.TryParse(cleaned, NumberStyles.Integer, CultureInfo.InvariantCulture, out int exact) && exact > 0)
                return exact;
            if (double.TryParse(cleaned, NumberStyles.Float, CultureInfo.InvariantCulture, out double dbl) &&
                dbl > 0 && Math.Abs(dbl - Math.Round(dbl)) < 1e-6)
                return (int)Math.Round(dbl);
            return null;
        }
    }
}
