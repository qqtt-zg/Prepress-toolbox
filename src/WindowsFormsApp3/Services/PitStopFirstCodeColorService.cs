using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using iText.IO.Font.Otf;
using iText.IO.Source;
using iText.Kernel.Font;
using iText.Kernel.Geom;
using iText.Kernel.Pdf;
using iText.Kernel.Pdf.Canvas.Parser;
using iText.Kernel.Pdf.Canvas.Parser.Data;
using iText.Kernel.Pdf.Canvas.Parser.Listener;
using WindowsFormsApp3.Utils;
using Path = System.IO.Path;
using PdfRectangle = iText.Kernel.Geom.Rectangle;

namespace WindowsFormsApp3.Services
{
    internal enum PitStopFirstCodeColorStatus
    {
        Success,
        NotFoundInProductArea,
        InvalidInput,
        Failed
    }

    internal sealed class PitStopFirstCodeColorResult
    {
        public PitStopFirstCodeColorStatus Status { get; set; }
        public string MatchedText { get; set; }
        public int MatchedCount { get; set; }
        public bool IncludedPrefix { get; set; }
        public string Message { get; set; }
    }

    /// <summary>
    /// 直接改写 PDF 成品正文区中首个流水号的颜色为固定专色「PitStop」（备用显示色 C0 M88 Y0 K0），
    /// 完全不受各文件不同 CMYK ICC 配置文件影响，严格按前缀开关控制改色范围，绝不误改说明区。
    /// </summary>
    internal static class PitStopFirstCodeColorService
    {
        // 固定专色名：PitStop（备用色为 C0 M88 Y0 K0 洋红，彻底避开不同文件 ICC 名称不一致的问题）
        internal const string SpotColorName = "PitStop";

        internal static PitStopFirstCodeColorResult RecolorFirstCode(
            string pdfPath,
            int pageNumber,
            string firstCode,
            string activePrefix,
            RectangleF bodyRegion,
            RectangleF instructionRegion,
            IEnumerable<string> instructionAnchors = null,
            CancellationToken cancellationToken = default,
            string outputPath = null,
            string fallbackCanvasCode = null)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (string.IsNullOrWhiteSpace(pdfPath) || !File.Exists(pdfPath))
            {
                return new PitStopFirstCodeColorResult
                {
                    Status = PitStopFirstCodeColorStatus.InvalidInput,
                    Message = "目标 PDF 文件不存在。"
                };
            }

            string cleanCode = firstCode?.Trim();
            if (string.IsNullOrWhiteSpace(cleanCode))
            {
                return new PitStopFirstCodeColorResult
                {
                    Status = PitStopFirstCodeColorStatus.InvalidInput,
                    Message = "当前未识别出可标色的首码。"
                };
            }

            string finalTargetPath = string.IsNullOrWhiteSpace(outputPath) ? pdfPath : outputPath;
            string targetDir = Path.GetDirectoryName(finalTargetPath);
            if (!string.IsNullOrEmpty(targetDir))
                Directory.CreateDirectory(targetDir);

            string tempPath = BuildSiblingTempPath(finalTargetPath);
            try
            {
                // 优先采用 PDF 增量更新（UseAppendMode）：大文件高精图/多页面零重压缩，速度从数秒降至几十毫秒；
                // 若遇极少数结构畸形或加密标记不支持增量写入的 PDF，自动回退常规全量重写。
                PitStopFirstCodeColorResult result;
                try
                {
                    result = ExecuteRecolorWrite(pdfPath, tempPath, pageNumber, cleanCode, activePrefix,
                        bodyRegion, instructionRegion, instructionAnchors, useAppendMode: true, cancellationToken,
                        fallbackCanvasCode);
                }
                catch (Exception appendEx) when (!(appendEx is OperationCanceledException))
                {
                    TryDeleteQuietly(tempPath);
                    LogHelper.Debug($"PitStop 首码标色增量模式回退全量写入（{pdfPath}）：{appendEx.Message}");
                    result = ExecuteRecolorWrite(pdfPath, tempPath, pageNumber, cleanCode, activePrefix,
                        bodyRegion, instructionRegion, instructionAnchors, useAppendMode: false, cancellationToken,
                        fallbackCanvasCode);
                }

                if (result.Status != PitStopFirstCodeColorStatus.Success)
                {
                    TryDeleteQuietly(tempPath);
                    return result;
                }

                ReplaceFileAtomically(tempPath, finalTargetPath);
                return result;
            }
            catch (OperationCanceledException)
            {
                TryDeleteQuietly(tempPath);
                throw;
            }
            catch (Exception ex)
            {
                TryDeleteQuietly(tempPath);
                LogHelper.Error($"PitStop 首码标色失败：{pdfPath}", ex);
                return new PitStopFirstCodeColorResult
                {
                    Status = PitStopFirstCodeColorStatus.Failed,
                    Message = $"首码标色失败：{ex.Message}"
                };
            }
        }

        private static PitStopFirstCodeColorResult ExecuteRecolorWrite(
            string pdfPath,
            string tempPath,
            int pageNumber,
            string cleanCode,
            string activePrefix,
            RectangleF bodyRegion,
            RectangleF instructionRegion,
            IEnumerable<string> instructionAnchors,
            bool useAppendMode,
            CancellationToken cancellationToken,
            string fallbackCanvasCode)
        {
            // 以共享只读流打开原文件，即使 Acrobat 正打开着原文件也能在后台直接完成增量标色
            using (var inputStream = new FileStream(pdfPath, FileMode.Open, FileAccess.Read,
                FileShare.ReadWrite | FileShare.Delete))
            using (var reader = new PdfReader(inputStream))
            using (var writer = new PdfWriter(tempPath))
            using (var document = useAppendMode
                ? new PdfDocument(reader, writer, new StampingProperties().UseAppendMode())
                : new PdfDocument(reader, writer))
            {
                int totalPages = document.GetNumberOfPages();
                if (pageNumber < 1 || pageNumber > totalPages)
                {
                    return new PitStopFirstCodeColorResult
                    {
                        Status = PitStopFirstCodeColorStatus.InvalidInput,
                        Message = $"页码超出范围（第 {pageNumber} / {totalPages} 页）。"
                    };
                }

                var page = document.GetPage(pageNumber);
                return ProcessPage(page, cleanCode, activePrefix, bodyRegion, instructionRegion,
                    instructionAnchors, cancellationToken, fallbackCanvasCode);
            }
        }

        private static PitStopFirstCodeColorResult ProcessPage(
            PdfPage page,
            string cleanCode,
            string activePrefix,
            RectangleF bodyRegion,
            RectangleF instructionRegion,
            IEnumerable<string> instructionAnchors,
            CancellationToken token,
            string fallbackCanvasCode)
        {
            var crop = page.GetCropBox() ?? page.GetMediaBox();
            if (crop == null || crop.GetWidth() <= 0 || crop.GetHeight() <= 0)
            {
                return new PitStopFirstCodeColorResult
                {
                    Status = PitStopFirstCodeColorStatus.Failed,
                    Message = "PDF 可见页面尺寸无效。"
                };
            }

            int rotation = page.GetRotation();
            var locator = new FirstCodeLocatorProcessor(crop, rotation, token);
            locator.ProcessPageContent(page);
            token.ThrowIfCancellationRequested();

            if (locator.Fragments.Count == 0)
            {
                return new PitStopFirstCodeColorResult
                {
                    Status = PitStopFirstCodeColorStatus.NotFoundInProductArea,
                    Message = "本页未读到可编辑文字层（可能已转曲），无法直接改色。"
                };
            }

            var lines = BuildLogicalLines(locator.Fragments, token);
            var productLines = SelectProductLines(lines, bodyRegion, instructionRegion, instructionAnchors);
            if (productLines.Count == 0)
            {
                return new PitStopFirstCodeColorResult
                {
                    Status = PitStopFirstCodeColorStatus.NotFoundInProductArea,
                    Message = "成品正文区未检出可编辑文字（可能已转曲或被说明区遮挡）。"
                };
            }

            // 按当前前缀开关决定匹配目标：开启前缀时优先匹配「前缀 + 首码」，未印前缀时兜底匹配纯首码；关闭时严格只匹配纯首码。
            string cleanPrefix = activePrefix ?? "";
            bool wantsPrefix = !string.IsNullOrWhiteSpace(cleanPrefix);
            var targetGlyphs = new HashSet<GlyphRef>();
            string matchedBaseCode = cleanCode;
            bool usedFallbackCanvasCode = false;
            int matchCount = MatchCodeInProductLines(productLines, cleanCode, cleanPrefix, wantsPrefix,
                targetGlyphs, out bool matchedWithPrefix);

            // 若操作员已确认放行「正文实印码 ≠ 说明首码」的歧义稿件，画布上实际存在的占位文本为 fallbackCanvasCode，按其标色以便 PitStop 动作整串替换。
            string cleanFallback = fallbackCanvasCode?.Trim();
            if (matchCount == 0 && !string.IsNullOrWhiteSpace(cleanFallback) &&
                !string.Equals(cleanFallback, cleanCode, StringComparison.OrdinalIgnoreCase))
            {
                matchCount = MatchCodeInProductLines(productLines, cleanFallback, cleanPrefix, wantsPrefix,
                    targetGlyphs, out matchedWithPrefix);
                if (matchCount > 0)
                {
                    matchedBaseCode = cleanFallback;
                    usedFallbackCanvasCode = true;
                }
            }

            if (targetGlyphs.Count == 0)
            {
                return new PitStopFirstCodeColorResult
                {
                    Status = PitStopFirstCodeColorStatus.NotFoundInProductArea,
                    Message = $"成品正文区未找到可改色文字「{cleanCode}」（可能已转曲或为占位空白）。"
                };
            }

            // 将命中的 Glyph 按「所在流实例」分组，区分主页面流与 Form XObject 流
            var planByStreamInstance = BuildRewritePlan(targetGlyphs);

            // 若某个 Form XObject 在同一页被引用多次且仅其中部分引用在成品正文区，克隆独立副本避免误改说明区
            var formCloneRenames = CloneSharedFormsIfNeeded(page, locator, planByStreamInstance);

            // 构造文档级共享的专色色彩空间：[/Separation /PitStop /DeviceCMYK <C0 M88 Y0 K0 插值函数>]
            var spotColorSpace = CreatePitStopSpotColorSpace(page.GetDocument());

            int recoloredOps = 0;
            // 1. 重写页面主内容流（若命中主内容流文字，或需要把某次 Do 指向克隆后的 Form）
            planByStreamInstance.TryGetValue(StreamInstanceId.PageRoot, out var pageOpPlan);
            if ((pageOpPlan != null && pageOpPlan.Count > 0) || formCloneRenames.Count > 0)
            {
                string pageSpotCsName = (pageOpPlan != null && pageOpPlan.Count > 0)
                    ? EnsureSpotColorSpaceResource(page.GetResources(), spotColorSpace)
                    : null;
                byte[] pageBytes = page.GetContentBytes();
                var recolorer = new ContentStreamRecolorer(pageOpPlan, formCloneRenames, pageSpotCsName, token);
                byte[] updated = recolorer.Rewrite(pageBytes, page.GetResources());
                recoloredOps += recolorer.RecoloredOperatorCount;
                ReplacePageContentStream(page, updated);
            }

            // 2. 重写命中的 Form XObject 内容流
            var processedFormStreams = new HashSet<PdfStream>(ReferenceEqualityComparer<PdfStream>.Instance);
            foreach (var kv in planByStreamInstance)
            {
                if (kv.Key.IsPageRoot || kv.Value.Count == 0)
                    continue;

                PdfStream targetFormStream = locator.ResolveTargetFormStream(kv.Key);
                if (targetFormStream == null || !processedFormStreams.Add(targetFormStream))
                    continue;

                var formResourcesDict = targetFormStream.GetAsDictionary(PdfName.Resources);
                PdfResources formResources;
                if (formResourcesDict != null)
                {
                    formResources = new PdfResources(formResourcesDict);
                }
                else
                {
                    // Form 自身未带 Resources 时优先往页面 Resources 注册，确保子流继承可用
                    formResources = page.GetResources();
                }
                string formSpotCsName = EnsureSpotColorSpaceResource(formResources, spotColorSpace);
                byte[] formBytes = targetFormStream.GetBytes(true);
                var recolorer = new ContentStreamRecolorer(kv.Value, null, formSpotCsName, token);
                byte[] updated = recolorer.Rewrite(formBytes, formResources);
                recoloredOps += recolorer.RecoloredOperatorCount;
                targetFormStream.SetData(updated);
                targetFormStream.SetModified();
                if (formResourcesDict == null)
                    page.GetPdfObject().SetModified();
            }

            if (recoloredOps == 0)
            {
                return new PitStopFirstCodeColorResult
                {
                    Status = PitStopFirstCodeColorStatus.NotFoundInProductArea,
                    Message = $"未能改写成品区「{cleanCode}」的文字颜色。"
                };
            }

            string matchedDisplay = matchedWithPrefix ? (cleanPrefix + matchedBaseCode) : matchedBaseCode;
            string suffix = wantsPrefix && !matchedWithPrefix ? "（正文未印前缀，已标首码）" : "";
            string countHint = matchCount > 1 ? $"（共 {matchCount} 处）" : "";
            string targetKind = usedFallbackCanvasCode ? "正文占位码" : "正文";
            return new PitStopFirstCodeColorResult
            {
                Status = PitStopFirstCodeColorStatus.Success,
                MatchedText = matchedDisplay,
                MatchedCount = matchCount,
                IncludedPrefix = matchedWithPrefix,
                Message = $"✓ 已将{targetKind}「{matchedDisplay}」标为专色 {SpotColorName}{countHint}{suffix}"
            };
        }

        private static int MatchCodeInProductLines(
            List<LogicalLine> productLines,
            string targetCode,
            string cleanPrefix,
            bool wantsPrefix,
            HashSet<GlyphRef> targetGlyphs,
            out bool matchedWithPrefix)
        {
            matchedWithPrefix = false;
            int matchCount = 0;

            if (wantsPrefix)
            {
                matchCount = CollectMatchesInLines(productLines, cleanPrefix + targetCode, targetGlyphs);
                if (matchCount > 0)
                {
                    matchedWithPrefix = true;
                }
                else
                {
                    // 兼容前缀与首码被拆成同一水平行带上的两个独立文本片段
                    var stitched = StitchSameRowLines(productLines);
                    matchCount = CollectMatchesInLines(stitched, cleanPrefix + targetCode, targetGlyphs);
                    if (matchCount > 0)
                        matchedWithPrefix = true;
                }
            }

            if (matchCount == 0)
            {
                matchCount = CollectMatchesInLines(productLines, targetCode, targetGlyphs);
                if (matchCount == 0)
                {
                    var stitched = StitchSameRowLines(productLines);
                    matchCount = CollectMatchesInLines(stitched, targetCode, targetGlyphs);
                }
            }

            return matchCount;
        }

        private static PdfArray CreatePitStopSpotColorSpace(PdfDocument document)
        {
            // Type 2 指数插值着色函数：tint=0 -> C0 M0 Y0 K0；tint=1 -> C0 M88 Y0 K0
            var tintFunction = new PdfDictionary();
            tintFunction.Put(PdfName.FunctionType, new PdfNumber(2));
            tintFunction.Put(PdfName.Domain, new PdfArray(new float[] { 0f, 1f }));
            tintFunction.Put(PdfName.C0, new PdfArray(new float[] { 0f, 0f, 0f, 0f }));
            tintFunction.Put(PdfName.C1, new PdfArray(new float[] { 0f, 0.88f, 0f, 0f }));
            tintFunction.Put(PdfName.N, new PdfNumber(1));
            tintFunction.MakeIndirect(document);

            var colorSpace = new PdfArray();
            colorSpace.Add(PdfName.Separation);
            colorSpace.Add(new PdfName(SpotColorName));
            colorSpace.Add(PdfName.DeviceCMYK);
            colorSpace.Add(tintFunction);
            colorSpace.MakeIndirect(document);
            return colorSpace;
        }

        private static string EnsureSpotColorSpaceResource(PdfResources resources, PdfArray spotColorSpace)
        {
            var csDict = resources.GetResource(PdfName.ColorSpace);
            if (csDict == null)
            {
                csDict = new PdfDictionary();
                resources.GetPdfObject().Put(PdfName.ColorSpace, csDict);
            }

            foreach (var existingKey in csDict.KeySet())
            {
                var arr = csDict.GetAsArray(existingKey);
                if (arr != null && arr.Size() >= 2 &&
                    PdfName.Separation.Equals(arr.GetAsName(0)) &&
                    string.Equals(arr.GetAsName(1)?.GetValue(), SpotColorName, StringComparison.Ordinal))
                {
                    return existingKey.GetValue();
                }
            }

            string candidate = "CS_PitStop";
            int seq = 1;
            while (csDict.ContainsKey(new PdfName(candidate)))
            {
                candidate = $"CS_PitStop{seq++}";
            }

            csDict.Put(new PdfName(candidate), spotColorSpace);
            csDict.SetModified();
            resources.SetModified();
            return candidate;
        }

        private static Dictionary<StreamInstanceId, Dictionary<int, OpRecolorPlan>> BuildRewritePlan(
            HashSet<GlyphRef> targetGlyphs)
        {
            var plan = new Dictionary<StreamInstanceId, Dictionary<int, OpRecolorPlan>>();
            foreach (var g in targetGlyphs)
            {
                if (!plan.TryGetValue(g.StreamId, out var opMap))
                {
                    opMap = new Dictionary<int, OpRecolorPlan>();
                    plan[g.StreamId] = opMap;
                }

                if (!opMap.TryGetValue(g.OpIndex, out var opPlan))
                {
                    opPlan = new OpRecolorPlan();
                    opMap[g.OpIndex] = opPlan;
                }

                opPlan.MarkGlyph(g.ArrayElementIndex, g.GlyphIndex);
            }
            return plan;
        }

        private static Dictionary<int, PdfName> CloneSharedFormsIfNeeded(
            PdfPage page,
            FirstCodeLocatorProcessor locator,
            Dictionary<StreamInstanceId, Dictionary<int, OpRecolorPlan>> planByStreamInstance)
        {
            var renames = new Dictionary<int, PdfName>();
            // 仅处理页面根流直接 Do 调用的共享 Form XObject
            var streamUsageCounts = new Dictionary<PdfStream, int>(ReferenceEqualityComparer<PdfStream>.Instance);
            foreach (var formCall in locator.FormCalls)
            {
                streamUsageCounts.TryGetValue(formCall.FormStream, out int count);
                streamUsageCounts[formCall.FormStream] = count + 1;
            }

            var pageResources = page.GetResources();
            var xobjects = pageResources.GetResource(PdfName.XObject);
            int cloneSeq = 1;

            foreach (var formCall in locator.FormCalls)
            {
                if (!formCall.ParentStreamId.IsPageRoot)
                    continue;
                if (!planByStreamInstance.ContainsKey(formCall.InstanceId))
                    continue;
                if (!streamUsageCounts.TryGetValue(formCall.FormStream, out int usageCount) || usageCount <= 1)
                    continue;

                // 同一个 Form XObject 在页面上出现多次时，为命中的这次 Do 克隆独立流，避免顺带把说明区也改色
                var cloned = new PdfStream(formCall.FormStream.GetBytes(true));
                cloned.SetCompressionLevel(CompressionConstants.DEFAULT_COMPRESSION);
                foreach (var key in formCall.FormStream.KeySet())
                {
                    if (!PdfName.Length.Equals(key) && !PdfName.Filter.Equals(key) && !PdfName.DecodeParms.Equals(key))
                        cloned.Put(key, formCall.FormStream.Get(key));
                }
                cloned.MakeIndirect(page.GetDocument());
                PdfName newName;
                do
                {
                    newName = new PdfName($"PitStopM88Form{cloneSeq++}");
                }
                while (xobjects != null && xobjects.ContainsKey(newName));

                pageResources.GetPdfObject().Put(PdfName.XObject, xobjects ?? (xobjects = new PdfDictionary()));
                xobjects.Put(newName, cloned);
                xobjects.SetModified();
                pageResources.SetModified();
                page.GetPdfObject().SetModified();
                renames[formCall.ParentDoOpIndex] = newName;
                locator.OverrideTargetFormStream(formCall.InstanceId, cloned);
            }

            return renames;
        }

        private static void ReplacePageContentStream(PdfPage page, byte[] newContentBytes)
        {
            var newStream = new PdfStream(newContentBytes);
            newStream.SetCompressionLevel(CompressionConstants.DEFAULT_COMPRESSION);
            newStream.MakeIndirect(page.GetDocument());
            page.GetPdfObject().Put(PdfName.Contents, newStream);
            page.GetPdfObject().SetModified();
        }

        private static int CollectMatchesInLines(
            IReadOnlyList<LogicalLine> lines,
            string expectedText,
            HashSet<GlyphRef> targetGlyphs)
        {
            if (lines == null || lines.Count == 0 || string.IsNullOrWhiteSpace(expectedText))
                return 0;

            string pattern = BuildFlexibleWhitespacePattern(expectedText);
            if (string.IsNullOrEmpty(pattern))
                return 0;

            int totalMatches = 0;

            foreach (var line in lines)
            {
                if (line.Chars.Count == 0)
                    continue;

                // 保留行内空格以维护词边界（防止 "S/N: A0001 TAIL" 变成 "A0001TAIL" 导致右边界失败）
                var normBuilder = new StringBuilder(line.Chars.Count);
                for (int i = 0; i < line.Chars.Count; i++)
                {
                    normBuilder.Append(NormalizeChar(line.Chars[i].Char));
                }

                string normLine = normBuilder.ToString();
                var matches = Regex.Matches(normLine, pattern,
                    RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(200));
                foreach (Match match in matches)
                {
                    if (!match.Success || match.Length <= 0)
                        continue;

                    int startCharIdx = match.Index;
                    int endCharIdx = match.Index + match.Length - 1;
                    // 去掉命中两端的空白字符，只给可见字符及中间空格标色
                    while (startCharIdx <= endCharIdx && char.IsWhiteSpace(normLine[startCharIdx]))
                        startCharIdx++;
                    while (endCharIdx >= startCharIdx && char.IsWhiteSpace(normLine[endCharIdx]))
                        endCharIdx--;
                    if (endCharIdx < startCharIdx)
                        continue;

                    totalMatches++;
                    for (int ci = startCharIdx; ci <= endCharIdx; ci++)
                    {
                        var ch = line.Chars[ci];
                        if (ch.Glyph.HasValue)
                            targetGlyphs.Add(ch.Glyph.Value);
                    }
                }
            }

            return totalMatches;
        }

        private static string BuildFlexibleWhitespacePattern(string expectedText)
        {
            // 对期望字符串归一化并拆分：空白及标点（如 ":" / "-" / "/"）两侧允许 PDF 提取后出现任意数量空白
            string trimmed = expectedText.Trim();
            if (trimmed.Length == 0)
                return "";

            var tokens = new List<string>();
            var sb = new StringBuilder();
            bool pendingFlexSpace = false;
            char firstVisible = '\0';
            char lastVisible = '\0';

            foreach (char raw in trimmed)
            {
                char ch = NormalizeChar(raw);
                if (char.IsWhiteSpace(ch))
                {
                    pendingFlexSpace = true;
                    continue;
                }

                if (firstVisible == '\0')
                    firstVisible = ch;
                lastVisible = ch;

                if (pendingFlexSpace && sb.Length > 0)
                    sb.Append(@"\s*");
                pendingFlexSpace = false;

                sb.Append(Regex.Escape(ch.ToString()));
                // 标签符号（冒号/斜杠/点号/连字符）后面允许可选空白（如 "S/N:A0001" 匹配 "S/N: A0001"）
                if (ch == ':' || ch == '/' || ch == '.' || ch == '-')
                    pendingFlexSpace = true;
            }

            if (sb.Length == 0)
                return "";

            string leftBoundary = IsAsciiAlphaNum(firstVisible) ? "(?<![A-Z0-9])" : "";
            string rightBoundary = IsAsciiAlphaNum(lastVisible) ? "(?![A-Z0-9])" : "";
            return leftBoundary + sb + rightBoundary;
        }

        private static bool IsAsciiAlphaNum(char c) =>
            (c >= '0' && c <= '9') || (c >= 'A' && c <= 'Z') || (c >= 'a' && c <= 'z');

        private static string NormalizeCompact(string value)
        {
            if (string.IsNullOrEmpty(value))
                return "";
            var sb = new StringBuilder(value.Length);
            foreach (char ch in value)
            {
                char mapped = NormalizeChar(ch);
                if (!char.IsWhiteSpace(mapped))
                    sb.Append(mapped);
            }
            return sb.ToString();
        }

        private static char NormalizeChar(char ch) => ch switch
        {
            '\u3000' => ' ',
            '：' => ':',
            '－' or '—' or '–' => '-',
            '／' => '/',
            >= '０' and <= '９' => (char)(ch - '０' + '0'),
            >= 'Ａ' and <= 'Ｚ' => (char)(ch - 'Ａ' + 'A'),
            >= 'ａ' and <= 'ｚ' => (char)(ch - 'ａ' + 'a'),
            _ => ch
        };

        private static List<LogicalLine> BuildLogicalLines(List<TextOpFragment> fragments, CancellationToken token)
        {
            var merged = new List<TextOpFragment>();
            var row = new List<TextOpFragment>();
            foreach (var fragment in fragments
                .OrderBy(item => item.Angle)
                .ThenBy(item => item.Cross)
                .ThenBy(item => item.Start))
            {
                token.ThrowIfCancellationRequested();
                if (row.Count > 0 && !row[0].SharesBaseline(fragment))
                {
                    AppendRow(row, merged, token);
                    row.Clear();
                }
                row.Add(fragment);
            }
            AppendRow(row, merged, token);

            return merged
                .OrderBy(item => item.Bounds.Top)
                .ThenBy(item => item.Bounds.Left)
                .Where(item => !string.IsNullOrWhiteSpace(item.Text))
                .Select(item => new LogicalLine(item.Text.Trim(), item.Bounds, item.Chars))
                .ToList();
        }

        private static void AppendRow(List<TextOpFragment> row, List<TextOpFragment> merged, CancellationToken token)
        {
            TextOpFragment last = null;
            foreach (var fragment in row.OrderBy(item => item.Start))
            {
                token.ThrowIfCancellationRequested();
                if (last == null || !last.TryAppend(fragment))
                {
                    merged.Add(fragment);
                    last = fragment;
                }
            }
        }

        private static List<LogicalLine> SelectProductLines(
            List<LogicalLine> lines,
            RectangleF bodyRegion,
            RectangleF instructionRegion,
            IEnumerable<string> instructionAnchors)
        {
            bool hasExplicitBody = !bodyRegion.IsEmpty;
            if (hasExplicitBody)
            {
                return lines.Where(line =>
                    bodyRegion.Contains(line.Bounds) &&
                    (instructionRegion.IsEmpty || !instructionRegion.Contains(line.Bounds))).ToList();
            }

            const float anchorTolerance = 0.01f;
            var split = PitStopSerialParserService.ResolveProductRegionSplit(
                lines.Select(l => (l.Text, l.Bounds)).ToList(),
                instructionAnchors);
            return split.HasSplit
                ? lines.Where(line => split.IsProduct(line.Bounds, anchorTolerance)).ToList()
                : lines;
        }

        private static List<LogicalLine> StitchSameRowLines(List<LogicalLine> productLines)
        {
            var stitched = new List<LogicalLine>();
            if (productLines == null || productLines.Count < 2)
                return stitched;

            var ordered = productLines
                .Where(line => line.Chars.Count > 0)
                .OrderBy(line => line.Bounds.Top)
                .ThenBy(line => line.Bounds.Left)
                .ToList();

            var used = new bool[ordered.Count];
            for (int i = 0; i < ordered.Count; i++)
            {
                if (used[i])
                    continue;
                used[i] = true;
                var row = new List<LogicalLine> { ordered[i] };
                float rowCenterY = (ordered[i].Bounds.Top + ordered[i].Bounds.Bottom) * 0.5f;
                float rowHeight = Math.Max(0.004f, ordered[i].Bounds.Height);

                for (int j = i + 1; j < ordered.Count; j++)
                {
                    if (used[j])
                        continue;
                    float candCenterY = (ordered[j].Bounds.Top + ordered[j].Bounds.Bottom) * 0.5f;
                    float candHeight = Math.Max(0.004f, ordered[j].Bounds.Height);
                    float maxH = Math.Max(rowHeight, candHeight);
                    if (Math.Abs(candCenterY - rowCenterY) <= maxH * 0.65f)
                    {
                        used[j] = true;
                        row.Add(ordered[j]);
                    }
                }

                if (row.Count < 2)
                    continue;

                row = row.OrderBy(line => line.Bounds.Left).ToList();
                var chars = new List<IndexedChar>();
                var textBuilder = new StringBuilder();
                float left = row[0].Bounds.Left;
                float top = row[0].Bounds.Top;
                float right = row[0].Bounds.Right;
                float bottom = row[0].Bounds.Bottom;

                for (int r = 0; r < row.Count; r++)
                {
                    if (r > 0)
                    {
                        textBuilder.Append(' ');
                        chars.Add(new IndexedChar(' ', null));
                    }
                    textBuilder.Append(row[r].Text);
                    chars.AddRange(row[r].Chars);
                    left = Math.Min(left, row[r].Bounds.Left);
                    top = Math.Min(top, row[r].Bounds.Top);
                    right = Math.Max(right, row[r].Bounds.Right);
                    bottom = Math.Max(bottom, row[r].Bounds.Bottom);
                }

                stitched.Add(new LogicalLine(textBuilder.ToString(), RectangleF.FromLTRB(left, top, right, bottom), chars));
            }

            return stitched;
        }

        private static string BuildSiblingTempPath(string targetPath)
        {
            string dir = Path.GetDirectoryName(targetPath);
            string name = Path.GetFileNameWithoutExtension(targetPath);
            return Path.Combine(dir ?? Path.GetTempPath(), $".{name}.m88.{Guid.NewGuid():N}.tmp.pdf");
        }

        private static void ReplaceFileAtomically(string tempPath, string targetPath)
        {
            if (!File.Exists(targetPath))
            {
                File.Move(tempPath, targetPath);
                return;
            }

            try
            {
                File.Replace(tempPath, targetPath, null, ignoreMetadataErrors: true);
            }
            catch (PlatformNotSupportedException)
            {
                File.Copy(tempPath, targetPath, overwrite: true);
                TryDeleteQuietly(tempPath);
            }
            catch (IOException)
            {
                // 某些网络共享目录不支持 File.Replace，回退到覆盖拷贝
                File.Copy(tempPath, targetPath, overwrite: true);
                TryDeleteQuietly(tempPath);
            }
        }

        private static void TryDeleteQuietly(string path)
        {
            if (string.IsNullOrEmpty(path))
                return;
            try
            {
                if (File.Exists(path))
                    File.Delete(path);
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        #region 数据结构

        private readonly struct StreamInstanceId : IEquatable<StreamInstanceId>
        {
            public static readonly StreamInstanceId PageRoot = new StreamInstanceId(0);
            public int Value { get; }
            public bool IsPageRoot => Value == 0;

            public StreamInstanceId(int value) => Value = value;
            public bool Equals(StreamInstanceId other) => Value == other.Value;
            public override bool Equals(object obj) => obj is StreamInstanceId other && Equals(other);
            public override int GetHashCode() => Value;
        }

        private readonly struct GlyphRef : IEquatable<GlyphRef>
        {
            public StreamInstanceId StreamId { get; }
            public int OpIndex { get; }
            public int ArrayElementIndex { get; }
            public int GlyphIndex { get; }

            public GlyphRef(StreamInstanceId streamId, int opIndex, int arrayElementIndex, int glyphIndex)
            {
                StreamId = streamId;
                OpIndex = opIndex;
                ArrayElementIndex = arrayElementIndex;
                GlyphIndex = glyphIndex;
            }

            public bool Equals(GlyphRef other) =>
                StreamId.Equals(other.StreamId) &&
                OpIndex == other.OpIndex &&
                ArrayElementIndex == other.ArrayElementIndex &&
                GlyphIndex == other.GlyphIndex;

            public override bool Equals(object obj) => obj is GlyphRef other && Equals(other);

            public override int GetHashCode()
            {
                unchecked
                {
                    int hash = StreamId.GetHashCode();
                    hash = (hash * 397) ^ OpIndex;
                    hash = (hash * 397) ^ ArrayElementIndex;
                    hash = (hash * 397) ^ GlyphIndex;
                    return hash;
                }
            }
        }

        private readonly struct IndexedChar
        {
            public char Char { get; }
            public GlyphRef? Glyph { get; }

            public IndexedChar(char ch, GlyphRef? glyph)
            {
                Char = ch;
                Glyph = glyph;
            }
        }

        private sealed class LogicalLine
        {
            public string Text { get; }
            public RectangleF Bounds { get; }
            public List<IndexedChar> Chars { get; }

            public LogicalLine(string text, RectangleF bounds, List<IndexedChar> chars)
            {
                Text = text;
                Bounds = bounds;
                Chars = chars;
            }
        }

        private sealed class TextOpFragment
        {
            private readonly float _spaceWidth;

            public TextOpFragment(string text, RectangleF bounds, LineSegment baseline, Vector direction,
                float spaceWidth, List<IndexedChar> chars)
            {
                Text = text;
                Bounds = bounds;
                int angle = (int)Math.Round(Math.Atan2(direction.Get(Vector.I2), direction.Get(Vector.I1)) * 180 / Math.PI);
                Angle = angle <= -180 ? 180 : angle;
                Start = direction.Dot(baseline.GetStartPoint());
                End = direction.Dot(baseline.GetEndPoint());
                Cross = direction.Get(Vector.I1) * baseline.GetStartPoint().Get(Vector.I2) -
                    direction.Get(Vector.I2) * baseline.GetStartPoint().Get(Vector.I1);
                _spaceWidth = Math.Max(0.5f, spaceWidth);
                Chars = chars;
            }

            public string Text { get; private set; }
            public RectangleF Bounds { get; private set; }
            public int Angle { get; }
            public float Start { get; }
            public float End { get; private set; }
            public float Cross { get; }
            public List<IndexedChar> Chars { get; }

            public bool SharesBaseline(TextOpFragment next) =>
                Angle == next.Angle && Math.Abs(Cross - next.Cross) <= 0.5f;

            public bool TryAppend(TextOpFragment next)
            {
                if (Math.Abs(Start - next.Start) < 0.1f && Math.Abs(End - next.End) < 0.1f &&
                    string.Equals(Text, next.Text, StringComparison.Ordinal))
                    return true;

                float gap = next.Start - End;
                // 与 PdfRegionTextExtractor 保持同一水平分栏阈值（3 倍空格宽），避免左右分栏稿件把左侧正文表格与右侧「更改内容：」粘成同一行导致整页误判为说明区；
                // 成品正文区内若存在大字距拆分的首码，后续会由 StitchSameRowLines 在正文区内独立拼接。
                if (gap > Math.Max(_spaceWidth, next._spaceWidth) * 3f)
                    return false;

                if (gap > _spaceWidth * 0.45f && !Text.EndsWith(" ") && !next.Text.StartsWith(" "))
                {
                    Text += " ";
                    Chars.Add(new IndexedChar(' ', null));
                }

                Text += next.Text;
                Chars.AddRange(next.Chars);
                End = Math.Max(End, next.End);
                Bounds = RectangleF.Union(Bounds, next.Bounds);
                return true;
            }
        }

        private sealed class FormCallRecord
        {
            public StreamInstanceId InstanceId { get; set; }
            public StreamInstanceId ParentStreamId { get; set; }
            public int ParentDoOpIndex { get; set; }
            public PdfStream FormStream { get; set; }
        }

        private sealed class OpRecolorPlan
        {
            private readonly Dictionary<int, HashSet<int>> _glyphsByElement = new Dictionary<int, HashSet<int>>();

            public void MarkGlyph(int arrayElementIndex, int glyphIndex)
            {
                if (!_glyphsByElement.TryGetValue(arrayElementIndex, out var set))
                {
                    set = new HashSet<int>();
                    _glyphsByElement[arrayElementIndex] = set;
                }
                set.Add(glyphIndex);
            }

            public bool HasAnyForElement(int arrayElementIndex) =>
                _glyphsByElement.TryGetValue(arrayElementIndex, out var set) && set.Count > 0;

            public bool IsGlyphMarked(int arrayElementIndex, int glyphIndex) =>
                _glyphsByElement.TryGetValue(arrayElementIndex, out var set) && set.Contains(glyphIndex);

            public bool AreAllGlyphsMarked(int arrayElementIndex, int glyphCount)
            {
                if (glyphCount <= 0)
                    return false;
                if (!_glyphsByElement.TryGetValue(arrayElementIndex, out var set))
                    return false;
                for (int i = 0; i < glyphCount; i++)
                {
                    if (!set.Contains(i))
                        return false;
                }
                return true;
            }
        }

        private sealed class ReferenceEqualityComparer<T> : IEqualityComparer<T> where T : class
        {
            public static readonly ReferenceEqualityComparer<T> Instance = new ReferenceEqualityComparer<T>();
            public bool Equals(T x, T y) => ReferenceEquals(x, y);
            public int GetHashCode(T obj) => System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(obj);
        }

        #endregion

        #region Pass 1：精确扫描定位器

        private sealed class FirstCodeLocatorProcessor : PdfCanvasProcessor
        {
            private sealed class StreamContext
            {
                public StreamInstanceId Id { get; set; }
                public int NextOpIndex { get; set; }
            }

            private sealed class CaptureListener : IEventListener
            {
                public List<TextRenderInfo> CurrentOpRenderInfos { get; } = new List<TextRenderInfo>();
                public ICollection<EventType> GetSupportedEvents() => new[] { EventType.RENDER_TEXT };

                public void EventOccurred(IEventData data, EventType type)
                {
                    if (data is TextRenderInfo info)
                    {
                        info.PreserveGraphicsState();
                        CurrentOpRenderInfos.Add(info);
                    }
                }
            }

            private readonly PdfRectangle _crop;
            private readonly int _rotation;
            private readonly CancellationToken _token;
            private readonly CaptureListener _listener;
            private readonly Stack<StreamContext> _streamStack = new Stack<StreamContext>();
            private readonly Dictionary<StreamInstanceId, PdfStream> _formStreamByInstance =
                new Dictionary<StreamInstanceId, PdfStream>();
            private int _nextStreamId = 1;

            public List<TextOpFragment> Fragments { get; } = new List<TextOpFragment>();
            public List<FormCallRecord> FormCalls { get; } = new List<FormCallRecord>();

            public FirstCodeLocatorProcessor(PdfRectangle crop, int rotation, CancellationToken token)
                : this(crop, rotation, token, new CaptureListener())
            {
            }

            private FirstCodeLocatorProcessor(PdfRectangle crop, int rotation, CancellationToken token, CaptureListener listener)
                : base(listener)
            {
                _crop = crop;
                _rotation = rotation;
                _token = token;
                _listener = listener;
                _streamStack.Push(new StreamContext { Id = StreamInstanceId.PageRoot, NextOpIndex = 0 });
            }

            public PdfStream ResolveTargetFormStream(StreamInstanceId id) =>
                _formStreamByInstance.TryGetValue(id, out var stream) ? stream : null;

            public void OverrideTargetFormStream(StreamInstanceId id, PdfStream stream) =>
                _formStreamByInstance[id] = stream;

            protected override void InvokeOperator(PdfLiteral operatorLiteral, IList<PdfObject> operands)
            {
                _token.ThrowIfCancellationRequested();
                string op = operatorLiteral.ToString();
                var currentStream = _streamStack.Peek();
                int opIndex = currentStream.NextOpIndex++;

                if (op == "Do" && operands.Count >= 2 && operands[0] is PdfName xobjName)
                {
                    var xobjects = GetResources()?.GetResource(PdfName.XObject);
                    var xobjStream = xobjects?.GetAsStream(xobjName);
                    if (xobjStream != null && PdfName.Form.Equals(xobjStream.GetAsName(PdfName.Subtype)))
                    {
                        var childId = new StreamInstanceId(_nextStreamId++);
                        _formStreamByInstance[childId] = xobjStream;
                        FormCalls.Add(new FormCallRecord
                        {
                            InstanceId = childId,
                            ParentStreamId = currentStream.Id,
                            ParentDoOpIndex = opIndex,
                            FormStream = xobjStream
                        });
                        _streamStack.Push(new StreamContext { Id = childId, NextOpIndex = 0 });
                        try
                        {
                            base.InvokeOperator(operatorLiteral, operands);
                        }
                        finally
                        {
                            _streamStack.Pop();
                        }
                        return;
                    }
                }

                if (op == "Tj" || op == "TJ" || op == "'" || op == "\"")
                {
                    var font = GetGraphicsState()?.GetFont();
                    _listener.CurrentOpRenderInfos.Clear();
                    base.InvokeOperator(operatorLiteral, operands);

                    if (font == null || _listener.CurrentOpRenderInfos.Count == 0)
                        return;

                    RecordTextOpFragments(currentStream.Id, opIndex, op, operands, font, _listener.CurrentOpRenderInfos);
                    return;
                }

                base.InvokeOperator(operatorLiteral, operands);
            }

            private void RecordTextOpFragments(
                StreamInstanceId streamId,
                int opIndex,
                string op,
                IList<PdfObject> operands,
                PdfFont font,
                List<TextRenderInfo> renderInfos)
            {
                // 提取本操作符包含的所有 PdfString 及其在 TJ 数组中的元素索引（Tj/'/" 统一为元素索引 0）
                var stringEntries = new List<(int ElementIndex, PdfString Str)>();
                if (op == "TJ" && operands.Count >= 2 && operands[0] is PdfArray arr)
                {
                    for (int i = 0; i < arr.Size(); i++)
                    {
                        if (arr.Get(i) is PdfString s)
                            stringEntries.Add((i, s));
                    }
                }
                else
                {
                    PdfString s = op == "\"" && operands.Count >= 4 ? operands[2] as PdfString
                        : operands.Count >= 2 ? operands[0] as PdfString
                        : null;
                    if (s != null)
                        stringEntries.Add((0, s));
                }

                int searchFrom = 0;
                foreach (var info in renderInfos)
                {
                    var state = GetGraphicsState();
                    int mode = info.GetTextRenderMode() % 4;
                    bool fills = mode != 1 && mode != 3 && state.GetFillOpacity() > 0;
                    bool strokes = mode != 0 && mode != 3 && state.GetStrokeOpacity() > 0;
                    if (!fills && !strokes)
                        continue;

                    var infoPdfString = info.GetPdfString();
                    int matchedIdx = -1;
                    for (int k = searchFrom; k < stringEntries.Count; k++)
                    {
                        if (ReferenceEquals(stringEntries[k].Str, infoPdfString) ||
                            (infoPdfString != null && stringEntries[k].Str != null &&
                             stringEntries[k].Str.GetValueBytes().SequenceEqual(infoPdfString.GetValueBytes())))
                        {
                            matchedIdx = k;
                            break;
                        }
                    }
                    if (matchedIdx < 0)
                    {
                        if (searchFrom >= stringEntries.Count)
                            continue;
                        matchedIdx = searchFrom;
                    }
                    searchFrom = matchedIdx + 1;

                    var baseline = info.GetBaseline();
                    var direction = baseline.GetEndPoint().Subtract(baseline.GetStartPoint());
                    if (direction.Length() <= 0.01f)
                        continue;

                    var ascent = info.GetAscentLine();
                    var descent = info.GetDescentLine();
                    var corners = new[]
                    {
                        ascent.GetStartPoint(), ascent.GetEndPoint(),
                        descent.GetStartPoint(), descent.GetEndPoint()
                    }.Select(Project).ToArray();
                    var bounds = RectangleF.FromLTRB(
                        corners.Min(p => p.X), corners.Min(p => p.Y),
                        corners.Max(p => p.X), corners.Max(p => p.Y));

                    if (bounds.Left < -0.0001f || bounds.Top < -0.0001f ||
                        bounds.Right > 1.0001f || bounds.Bottom > 1.0001f)
                        continue;

                    var (elementIndex, pdfString) = stringEntries[matchedIdx];
                    var glyphLine = font.DecodeIntoGlyphLine(pdfString);
                    if (glyphLine == null || glyphLine.GetEnd() <= glyphLine.GetStart())
                        continue;

                    var chars = new List<IndexedChar>();
                    var textBuilder = new StringBuilder();
                    for (int gIdx = glyphLine.GetStart(); gIdx < glyphLine.GetEnd(); gIdx++)
                    {
                        string u = glyphLine.Get(gIdx)?.GetUnicodeString();
                        if (string.IsNullOrEmpty(u))
                            continue;
                        var glyphRef = new GlyphRef(streamId, opIndex, elementIndex, gIdx - glyphLine.GetStart());
                        foreach (char ch in u)
                        {
                            textBuilder.Append(ch);
                            chars.Add(new IndexedChar(ch, glyphRef));
                        }
                    }

                    if (textBuilder.Length == 0)
                        continue;

                    Fragments.Add(new TextOpFragment(
                        textBuilder.ToString(),
                        bounds,
                        baseline,
                        direction.Normalize(),
                        info.GetSingleSpaceWidth(),
                        chars));
                }
            }

            private PointF Project(Vector point)
            {
                float x = (point.Get(Vector.I1) - _crop.GetLeft()) / _crop.GetWidth();
                float y = (point.Get(Vector.I2) - _crop.GetBottom()) / _crop.GetHeight();
                switch (_rotation)
                {
                    case 90: return new PointF(y, x);
                    case 180: return new PointF(1 - x, y);
                    case 270: return new PointF(1 - y, 1 - x);
                    default: return new PointF(x, 1 - y);
                }
            }
        }

        #endregion

        #region Pass 2：PDF 内容流安全重写器（符合 ISO 32000 规范，绝不在 BT..ET 内插入 q/Q）

        private sealed class ColorState
        {
            public List<string> FillColorSpaceOps { get; private set; } = new List<string>();
            public string FillColorOp { get; private set; } = "0 g";
            public List<string> StrokeColorSpaceOps { get; private set; } = new List<string>();
            public string StrokeColorOp { get; private set; } = "0 G";
            public int TextRenderMode { get; set; }

            public ColorState Clone() => new ColorState
            {
                FillColorSpaceOps = new List<string>(FillColorSpaceOps),
                FillColorOp = FillColorOp,
                StrokeColorSpaceOps = new List<string>(StrokeColorSpaceOps),
                StrokeColorOp = StrokeColorOp,
                TextRenderMode = TextRenderMode
            };

            public void SetFillDirect(string opText)
            {
                FillColorSpaceOps.Clear();
                FillColorOp = opText;
            }

            public void SetFillSpace(string csOpText)
            {
                FillColorSpaceOps.Clear();
                FillColorSpaceOps.Add(csOpText);
                FillColorOp = null;
            }

            public void SetFillInCurrentSpace(string scOpText)
            {
                FillColorOp = scOpText;
            }

            public void SetStrokeDirect(string opText)
            {
                StrokeColorSpaceOps.Clear();
                StrokeColorOp = opText;
            }

            public void SetStrokeSpace(string csOpText)
            {
                StrokeColorSpaceOps.Clear();
                StrokeColorSpaceOps.Add(csOpText);
                StrokeColorOp = null;
            }

            public void SetStrokeInCurrentSpace(string scOpText)
            {
                StrokeColorOp = scOpText;
            }

            public bool NeedsStrokeColor =>
                TextRenderMode == 1 || TextRenderMode == 2 || TextRenderMode == 5 || TextRenderMode == 6;

            public void WriteRestoreFill(PdfOutputStream output)
            {
                foreach (string cs in FillColorSpaceOps)
                {
                    WriteAsciiLine(output, cs);
                }
                if (!string.IsNullOrEmpty(FillColorOp))
                {
                    WriteAsciiLine(output, FillColorOp);
                }
                else if (FillColorSpaceOps.Count == 0)
                {
                    WriteAsciiLine(output, "0 g");
                }
            }

            public void WriteRestoreStroke(PdfOutputStream output)
            {
                foreach (string cs in StrokeColorSpaceOps)
                {
                    WriteAsciiLine(output, cs);
                }
                if (!string.IsNullOrEmpty(StrokeColorOp))
                {
                    WriteAsciiLine(output, StrokeColorOp);
                }
                else if (StrokeColorSpaceOps.Count == 0)
                {
                    WriteAsciiLine(output, "0 G");
                }
            }
        }

        private sealed class ContentStreamRecolorer : PdfCanvasProcessor
        {
            private sealed class NullListener : IEventListener
            {
                public void EventOccurred(IEventData data, EventType type) { }
                // 必须声明订阅 RENDER_TEXT，iText 9 才会在 Tf 操作符执行时加载并缓存当前 PdfFont
                public ICollection<EventType> GetSupportedEvents() => new[] { EventType.RENDER_TEXT };
            }

            private readonly Dictionary<int, OpRecolorPlan> _opPlan;
            private readonly Dictionary<int, PdfName> _doFormRenames;
            private readonly string _spotColorSpaceName;
            private readonly CancellationToken _token;
            private readonly Stack<ColorState> _colorStack = new Stack<ColorState>();
            private MemoryStream _buffer;
            private PdfOutputStream _out;
            private int _nextOpIndex;

            public int RecoloredOperatorCount { get; private set; }

            public ContentStreamRecolorer(
                Dictionary<int, OpRecolorPlan> opPlan,
                Dictionary<int, PdfName> doFormRenames,
                string spotColorSpaceName,
                CancellationToken token)
                : base(new NullListener())
            {
                _opPlan = opPlan;
                _doFormRenames = doFormRenames;
                _spotColorSpaceName = spotColorSpaceName;
                _token = token;
                _colorStack.Push(new ColorState());
            }

            public byte[] Rewrite(byte[] contentBytes, PdfResources resources)
            {
                _buffer = new MemoryStream(contentBytes.Length + 512);
                _out = new PdfOutputStream(_buffer);
                _nextOpIndex = 0;
                ProcessContent(contentBytes, resources);
                _out.Flush();
                return _buffer.ToArray();
            }

            protected override void InvokeOperator(PdfLiteral operatorLiteral, IList<PdfObject> operands)
            {
                _token.ThrowIfCancellationRequested();
                string op = operatorLiteral.ToString();
                int opIndex = _nextOpIndex++;

                // 跟踪图形状态栈中的颜色与文本渲染模式（供改色后精确恢复）
                TrackColorState(op, operands);

                // Do 不递归展开子 Form（保持原引用结构，必要时仅替换成克隆后的独立 Form 名称）
                if (op == "Do")
                {
                    if (_doFormRenames != null && _doFormRenames.TryGetValue(opIndex, out var renamed))
                    {
                        _out.Write(renamed);
                        _out.WriteByte((byte)' ');
                        WriteAsciiLine(_out, "Do");
                    }
                    else
                    {
                        WriteOperatorRaw(operands, operatorLiteral);
                    }
                    return;
                }

                // 保留内联图片（BI ... ID <raw> EI），防止丢失位图/条码
                if (op == "BI" && operands.Count >= 1 && operands[0] is PdfStream inlineImage)
                {
                    WriteInlineImage(inlineImage);
                    return;
                }

                // 仅对目标命中的文字操作符进行精准改色
                if ((op == "Tj" || op == "TJ" || op == "'" || op == "\"") &&
                    _opPlan != null && _opPlan.TryGetValue(opIndex, out var plan))
                {
                    var font = GetGraphicsState()?.GetFont();
                    if (TryWriteRecoloredTextOp(op, operands, operatorLiteral, font, plan))
                    {
                        RecoloredOperatorCount++;
                        // 同步推进基类文本状态（尤其是 Tf / Tm 等不受影响，但 ' / " 会改变行距/字距）
                        base.InvokeOperator(operatorLiteral, operands);
                        return;
                    }
                }

                WriteOperatorRaw(operands, operatorLiteral);
                base.InvokeOperator(operatorLiteral, operands);
            }

            private void TrackColorState(string op, IList<PdfObject> operands)
            {
                var cur = _colorStack.Peek();
                switch (op)
                {
                    case "q":
                        _colorStack.Push(cur.Clone());
                        break;
                    case "Q":
                        if (_colorStack.Count > 1)
                            _colorStack.Pop();
                        break;
                    case "g":
                    case "rg":
                    case "k":
                        cur.SetFillDirect(SerializeOperatorToString(operands, op));
                        break;
                    case "G":
                    case "RG":
                    case "K":
                        cur.SetStrokeDirect(SerializeOperatorToString(operands, op));
                        break;
                    case "cs":
                        cur.SetFillSpace(SerializeOperatorToString(operands, op));
                        break;
                    case "CS":
                        cur.SetStrokeSpace(SerializeOperatorToString(operands, op));
                        break;
                    case "sc":
                    case "scn":
                        cur.SetFillInCurrentSpace(SerializeOperatorToString(operands, op));
                        break;
                    case "SC":
                    case "SCN":
                        cur.SetStrokeInCurrentSpace(SerializeOperatorToString(operands, op));
                        break;
                    case "Tr":
                        if (operands.Count >= 2 && operands[0] is PdfNumber num)
                            cur.TextRenderMode = num.IntValue();
                        break;
                }
            }

            private bool TryWriteRecoloredTextOp(
                string op,
                IList<PdfObject> operands,
                PdfLiteral operatorLiteral,
                PdfFont font,
                OpRecolorPlan plan)
            {
                var colorState = _colorStack.Peek();

                if (op == "TJ" && operands.Count >= 2 && operands[0] is PdfArray array)
                {
                    return WriteRecoloredTjArray(array, font, plan, colorState);
                }

                // 处理 Tj / ' / "
                PdfString pdfString = op == "\"" && operands.Count >= 4 ? operands[2] as PdfString
                    : operands.Count >= 2 ? operands[0] as PdfString
                    : null;
                if (pdfString == null)
                    return false;

                if (font == null)
                {
                    WriteWithTargetColor(() => WriteOperatorRaw(operands, operatorLiteral), colorState);
                    return true;
                }

                var glyphLine = font.DecodeIntoGlyphLine(pdfString);
                int glyphCount = glyphLine != null ? glyphLine.GetEnd() - glyphLine.GetStart() : 0;
                if (glyphCount <= 0 || plan.AreAllGlyphsMarked(0, glyphCount))
                {
                    // 整条操作符全部命中：直接原样包裹目标色（零重编码风险）
                    WriteWithTargetColor(() => WriteOperatorRaw(operands, operatorLiteral), colorState);
                    return true;
                }

                // 仅部分字符命中（例如关闭前缀开关时，(S/N: A0001) Tj 仅需改色后面的 A0001）
                if (!TrySplitGlyphRuns(font, glyphLine, plan, 0, out var runs))
                {
                    // 极端异常字体无法安全拆分子字节时，整条安全改色而不破坏字形编码
                    WriteWithTargetColor(() => WriteOperatorRaw(operands, operatorLiteral), colorState);
                    return true;
                }

                // 拆出 ' / " 的前导行距与字距操作符，再逐段输出 Tj
                if (op == "'")
                {
                    WriteAsciiLine(_out, "T*");
                }
                else if (op == "\"" && operands.Count >= 4)
                {
                    _out.Write(operands[0]);
                    WriteAsciiLine(_out, " Tw");
                    _out.Write(operands[1]);
                    WriteAsciiLine(_out, " Tc");
                    WriteAsciiLine(_out, "T*");
                }

                foreach (var run in runs)
                {
                    Action writeRun = () =>
                    {
                        _out.Write(run.EncodedString);
                        WriteAsciiLine(_out, " Tj");
                    };
                    if (run.IsMarked)
                        WriteWithTargetColor(writeRun, colorState);
                    else
                        writeRun();
                }

                return true;
            }

            private bool WriteRecoloredTjArray(PdfArray array, PdfFont font, OpRecolorPlan plan, ColorState colorState)
            {
                // 先检查是否整条 TJ 数组里所有字符串元素均完全命中
                bool allStringsMarked = true;
                bool anyStringFound = false;
                for (int i = 0; i < array.Size(); i++)
                {
                    if (!(array.Get(i) is PdfString s))
                        continue;
                    anyStringFound = true;
                    if (font == null)
                    {
                        if (!plan.HasAnyForElement(i))
                            allStringsMarked = false;
                    }
                    else
                    {
                        var gl = font.DecodeIntoGlyphLine(s);
                        int count = gl != null ? gl.GetEnd() - gl.GetStart() : 0;
                        if (count > 0 && !plan.AreAllGlyphsMarked(i, count))
                            allStringsMarked = false;
                    }
                }

                if (!anyStringFound)
                    return false;

                if (allStringsMarked)
                {
                    WriteWithTargetColor(() =>
                    {
                        _out.Write(array);
                        WriteAsciiLine(_out, " TJ");
                    }, colorState);
                    return true;
                }

                // 按“未命中组 / 命中组”顺序拆成多条连续 TJ，完整保留全部 kerning 数值微调
                var pendingItems = new PdfArray();
                bool? pendingMarked = null;

                Action flushPending = () =>
                {
                    if (pendingItems.Size() == 0)
                        return;
                    var batch = pendingItems;
                    bool isMarked = pendingMarked == true;
                    pendingItems = new PdfArray();
                    pendingMarked = null;

                    Action writeBatch = () =>
                    {
                        _out.Write(batch);
                        WriteAsciiLine(_out, " TJ");
                    };
                    if (isMarked)
                        WriteWithTargetColor(writeBatch, colorState);
                    else
                        writeBatch();
                };

                for (int i = 0; i < array.Size(); i++)
                {
                    var item = array.Get(i);
                    if (!(item is PdfString s))
                    {
                        // 数字 kerning 项直接跟在当前缓冲末尾，确保字距偏移丝毫不差
                        pendingItems.Add(item);
                        continue;
                    }

                    if (!plan.HasAnyForElement(i))
                    {
                        if (pendingMarked == true)
                            flushPending();
                        pendingMarked = false;
                        pendingItems.Add(s);
                        continue;
                    }

                    var gl = font?.DecodeIntoGlyphLine(s);
                    int count = gl != null ? gl.GetEnd() - gl.GetStart() : 0;
                    if (font == null || count <= 0 || plan.AreAllGlyphsMarked(i, count))
                    {
                        if (pendingMarked == false)
                            flushPending();
                        pendingMarked = true;
                        pendingItems.Add(s);
                        continue;
                    }

                    if (!TrySplitGlyphRuns(font, gl, plan, i, out var runs))
                    {
                        if (pendingMarked == false)
                            flushPending();
                        pendingMarked = true;
                        pendingItems.Add(s);
                        continue;
                    }

                    foreach (var run in runs)
                    {
                        if (pendingMarked.HasValue && pendingMarked.Value != run.IsMarked)
                            flushPending();
                        pendingMarked = run.IsMarked;
                        pendingItems.Add(run.EncodedString);
                    }
                }

                flushPending();
                return true;
            }

            private static bool TrySplitGlyphRuns(
                PdfFont font,
                GlyphLine glyphLine,
                OpRecolorPlan plan,
                int elementIndex,
                out List<(PdfString EncodedString, bool IsMarked)> runs)
            {
                runs = new List<(PdfString, bool)>();
                int start = glyphLine.GetStart();
                int end = glyphLine.GetEnd();
                if (end <= start)
                    return false;

                int runStart = start;
                bool currentMarked = plan.IsGlyphMarked(elementIndex, 0);

                for (int i = start + 1; i <= end; i++)
                {
                    bool nextMarked = i < end && plan.IsGlyphMarked(elementIndex, i - start);
                    if (i == end || nextMarked != currentMarked)
                    {
                        var subGlyphs = new List<Glyph>(i - runStart);
                        for (int k = runStart; k < i; k++)
                        {
                            var glyph = glyphLine.Get(k);
                            if (glyph != null)
                                subGlyphs.Add(glyph);
                        }
                        if (subGlyphs.Count == 0)
                            return false;

                        byte[] encoded = EncodeGlyphSlice(font, subGlyphs);
                        if (encoded == null || encoded.Length == 0)
                            return false;

                        var pdfStr = new PdfString(encoded);
                        // 2 字节 CID/Identity-H 字体使用十六进制字符串输出最安全，单字节字体保持常规编码
                        if (font is PdfType0Font)
                            pdfStr.SetHexWriting(true);

                        runs.Add((pdfStr, currentMarked));
                        runStart = i;
                        currentMarked = nextMarked;
                    }
                }

                return runs.Count > 0;
            }

            private static byte[] EncodeGlyphSlice(PdfFont font, List<Glyph> glyphs)
            {
                try
                {
                    var subLine = new GlyphLine(glyphs);
                    byte[] bytes = font.ConvertToBytes(subLine);
                    if (bytes != null && bytes.Length > 0)
                        return bytes;
                }
                catch
                {
                    // 部分自定义编码子集字体走原始码点回退
                }

                // 回退：直接按 Glyph 携带的 PDF 原始字符编码写回字节，避免自定义编码字体丢字
                bool isType0 = font is PdfType0Font;
                var raw = new List<byte>(glyphs.Count * (isType0 ? 2 : 1));
                foreach (var glyph in glyphs)
                {
                    int code = glyph.GetCode();
                    if (code < 0)
                        return null;
                    if (isType0 || code > 0xFF)
                    {
                        raw.Add((byte)((code >> 8) & 0xFF));
                        raw.Add((byte)(code & 0xFF));
                    }
                    else
                    {
                        raw.Add((byte)(code & 0xFF));
                    }
                }
                return raw.ToArray();
            }

            private void WriteWithTargetColor(Action writeTextAction, ColorState colorState)
            {
                if (!string.IsNullOrEmpty(_spotColorSpaceName))
                {
                    WriteAsciiLine(_out, $"/{_spotColorSpaceName} cs");
                    WriteAsciiLine(_out, "1 scn");
                    if (colorState.NeedsStrokeColor)
                    {
                        WriteAsciiLine(_out, $"/{_spotColorSpaceName} CS");
                        WriteAsciiLine(_out, "1 SCN");
                    }
                }
                else
                {
                    WriteAsciiLine(_out, "0 0.88 0 0 k");
                    if (colorState.NeedsStrokeColor)
                        WriteAsciiLine(_out, "0 0.88 0 0 K");
                }

                writeTextAction();

                colorState.WriteRestoreFill(_out);
                if (colorState.NeedsStrokeColor)
                    colorState.WriteRestoreStroke(_out);
            }

            private void WriteOperatorRaw(IList<PdfObject> operands, PdfLiteral operatorLiteral)
            {
                int argCount = operands.Count - 1;
                for (int i = 0; i < argCount; i++)
                {
                    _out.Write(operands[i]);
                    _out.WriteByte((byte)' ');
                }
                _out.Write(operatorLiteral);
                _out.WriteByte((byte)'\n');
            }

            private void WriteInlineImage(PdfStream inlineImage)
            {
                WriteAsciiLine(_out, "BI");
                foreach (var key in inlineImage.KeySet())
                {
                    _out.Write(key);
                    _out.WriteByte((byte)' ');
                    _out.Write(inlineImage.Get(key));
                    _out.WriteByte((byte)'\n');
                }
                WriteAscii(_out, "ID ");
                byte[] raw = inlineImage.GetBytes(false);
                if (raw != null && raw.Length > 0)
                    _out.Write(raw, 0, raw.Length);
                WriteAsciiLine(_out, "\nEI");
            }

            private static string SerializeOperatorToString(IList<PdfObject> operands, string op)
            {
                using (var ms = new MemoryStream(64))
                using (var os = new PdfOutputStream(ms))
                {
                    int argCount = operands.Count - 1;
                    for (int i = 0; i < argCount; i++)
                    {
                        os.Write(operands[i]);
                        os.WriteByte((byte)' ');
                    }
                    byte[] opBytes = Encoding.ASCII.GetBytes(op);
                    os.Write(opBytes, 0, opBytes.Length);
                    os.Flush();
                    return Encoding.ASCII.GetString(ms.ToArray());
                }
            }
        }

        private static void WriteAscii(PdfOutputStream output, string text)
        {
            byte[] bytes = Encoding.ASCII.GetBytes(text);
            output.Write(bytes, 0, bytes.Length);
        }

        private static void WriteAsciiLine(PdfOutputStream output, string text)
        {
            WriteAscii(output, text);
            output.WriteByte((byte)'\n');
        }

        #endregion
    }
}
