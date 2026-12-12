using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using iText.Kernel.Pdf;
using Newtonsoft.Json;
using WindowsFormsApp3.Services;
using WindowsFormsApp3.Utils;

namespace WindowsFormsApp3.Helpers
{
    /// <summary>
    /// 拆分文件批量重命名规则
    /// 所有字段留空时保持原文件名不变
    /// </summary>
    /// <summary>
    /// 拆分序号插入位置
    /// </summary>
    public enum PdfSplitSequencePosition
    {
        /// <summary>
        /// 插在原文件名前（外层前缀之后）：前缀 + 序号 + 分隔符 + 原名 + 后缀
        /// </summary>
        BeforeName,

        /// <summary>
        /// 插在原文件名后（外层后缀之前）：前缀 + 原名 + 分隔符 + 序号 + 后缀
        /// </summary>
        AfterName
    }

    /// <summary>
    /// 拆分文件批量重命名规则
    /// 所有字段留空且未启用序号时保持原文件名不变
    /// </summary>
    public class PdfSplitRenameRule
    {
        /// <summary>
        /// 文件名前缀
        /// </summary>
        public string Prefix { get; set; } = string.Empty;

        /// <summary>
        /// 文件名后缀（插在 .pdf 扩展名之前）
        /// </summary>
        public string Suffix { get; set; } = string.Empty;

        /// <summary>
        /// 需要查找替换的原文字
        /// </summary>
        public string FindText { get; set; } = string.Empty;

        /// <summary>
        /// 替换后的新文字（留空表示删除 FindText）
        /// </summary>
        public string ReplaceText { get; set; } = string.Empty;

        /// <summary>
        /// 是否启用按拆分行顺序自动添加序号
        /// </summary>
        public bool SequenceEnabled { get; set; }

        /// <summary>
        /// 序号位置（原名前或原名后）
        /// </summary>
        public PdfSplitSequencePosition SequencePosition { get; set; } = PdfSplitSequencePosition.BeforeName;

        /// <summary>
        /// 序号起始数字（默认 1，最小 0）
        /// </summary>
        public int SequenceStart { get; set; } = 1;

        /// <summary>
        /// 序号位数（1=不补零，2=01，3=001）
        /// </summary>
        public int SequencePadWidth { get; set; } = 2;

        /// <summary>
        /// 序号与原文件名之间的分隔符
        /// </summary>
        public string SequenceSeparator { get; set; } = "_";

        /// <summary>
        /// 当前是否为空规则（即保留原文件名）
        /// </summary>
        public bool IsEmpty =>
            string.IsNullOrEmpty(Prefix) &&
            string.IsNullOrEmpty(Suffix) &&
            string.IsNullOrEmpty(FindText) &&
            !SequenceEnabled;
    }

    /// <summary>
    /// 合并账本记录（记录合批时的原文件名与页数，用于处理完成后自动恢复拆分清单）
    /// </summary>
    public class PdfMergeManifest
    {
        public string MergedFilePath { get; set; }
        public string MergedFileName { get; set; }
        public DateTime CreatedAt { get; set; }
        public int TotalPages { get; set; }
        public List<SplitFileInfo> Items { get; set; } = new List<SplitFileInfo>();
    }

    /// <summary>
    /// PDF 合并账本持久化与拆分重命名辅助类
    /// 采用「PDF 内嵌属性 + 本地历史记录」双保险保存合并清单
    /// </summary>
    public static class PdfMergeManifestHelper
    {
        /// <summary>
        /// 写入合并 PDF 自定义文档属性的键名
        /// </summary>
        public const string PdfMetadataKey = "PrepressMergeManifest";

        private const int MaxStoredManifests = 50;
        private static readonly object StoreLock = new object();

        /// <summary>
        /// 本地合并账本存储文件路径
        /// </summary>
        public static string DefaultStorePath => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "PrepressToolbox",
            "pdf-merge-manifests.json");

        /// <summary>
        /// 根据重命名规则计算最终输出的 PDF 文件名
        /// </summary>
        public static string ApplyRenameRule(string originalFileName, PdfSplitRenameRule rule, int fallbackIndex = 1)
        {
            string rawName = string.IsNullOrWhiteSpace(originalFileName)
                ? $"文件_{fallbackIndex:D2}"
                : originalFileName.Trim();

            string baseName = StripPdfExtension(rawName);
            if (rule != null)
            {
                if (!string.IsNullOrEmpty(rule.FindText))
                {
                    baseName = baseName.Replace(rule.FindText, rule.ReplaceText ?? string.Empty);
                }

                string prefix = rule.Prefix ?? string.Empty;
                string suffix = rule.Suffix ?? string.Empty;
                if (rule.SequenceEnabled)
                {
                    int start = Math.Max(0, rule.SequenceStart);
                    int offset = Math.Max(0, fallbackIndex - 1);
                    int padWidth = Math.Max(1, Math.Min(6, rule.SequencePadWidth));
                    string seqToken = (start + offset).ToString("D" + padWidth, CultureInfo.InvariantCulture);
                    string sep = rule.SequenceSeparator ?? string.Empty;

                    // 前缀永远在最前、后缀永远在最后；序号紧贴原文件名前侧或后侧
                    baseName = rule.SequencePosition == PdfSplitSequencePosition.AfterName
                        ? prefix + baseName + sep + seqToken + suffix
                        : prefix + seqToken + sep + baseName + suffix;
                }
                else
                {
                    baseName = prefix + baseName + suffix;
                }
            }

            string sanitized = SanitizeFileName(baseName);
            if (string.IsNullOrWhiteSpace(sanitized))
            {
                sanitized = $"文件_{fallbackIndex:D2}";
            }

            return EnsurePdfExtension(sanitized);
        }

        /// <summary>
        /// 清洗文件名中的 Windows 非法字符，避免拆分保存时抛出路径异常
        /// </summary>
        public static string SanitizeFileName(string fileName)
        {
            if (string.IsNullOrWhiteSpace(fileName))
                return string.Empty;

            char[] invalidChars = Path.GetInvalidFileNameChars();
            var chars = fileName.Trim().ToCharArray();
            for (int i = 0; i < chars.Length; i++)
            {
                if (Array.IndexOf(invalidChars, chars[i]) >= 0)
                {
                    chars[i] = '_';
                }
            }

            string cleaned = new string(chars).Trim().TrimEnd('.');
            return cleaned;
        }

        /// <summary>
        /// 确保文件名以 .pdf 结尾
        /// </summary>
        public static string EnsurePdfExtension(string fileName)
        {
            if (string.IsNullOrWhiteSpace(fileName))
                return "未命名.pdf";

            string trimmed = fileName.Trim();
            return trimmed.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase)
                ? trimmed
                : trimmed + ".pdf";
        }

        /// <summary>
        /// 去掉末尾的 .pdf 扩展名（保留文件名中其他小数点，如 90.5x54）
        /// </summary>
        public static string StripPdfExtension(string fileName)
        {
            if (string.IsNullOrWhiteSpace(fileName))
                return string.Empty;

            string trimmed = fileName.Trim();
            return trimmed.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase)
                ? trimmed.Substring(0, trimmed.Length - 4)
                : trimmed;
        }

        /// <summary>
        /// 序列化合并账本为紧凑 JSON（供嵌入 PDF 文档属性）
        /// </summary>
        public static string SerializeManifest(PdfMergeManifest manifest)
        {
            return JsonConvert.SerializeObject(manifest, Formatting.None);
        }

        /// <summary>
        /// 反序列化合并账本 JSON
        /// </summary>
        public static PdfMergeManifest DeserializeManifest(string json)
        {
            if (string.IsNullOrWhiteSpace(json))
                return null;

            try
            {
                var manifest = JsonConvert.DeserializeObject<PdfMergeManifest>(json);
                if (manifest?.Items == null || manifest.Items.Count == 0)
                    return null;
                return manifest;
            }
            catch (Exception ex)
            {
                LogHelper.Warn($"解析 PDF 合并账本失败: {ex.Message}");
                return null;
            }
        }

        /// <summary>
        /// 将合并账本保存到本地记录文件
        /// </summary>
        public static void SaveToLocalStore(PdfMergeManifest manifest, string storePath = null)
        {
            if (manifest == null || manifest.Items == null || manifest.Items.Count == 0)
                return;

            string targetPath = string.IsNullOrWhiteSpace(storePath) ? DefaultStorePath : storePath;

            lock (StoreLock)
            {
                try
                {
                    string dir = Path.GetDirectoryName(targetPath);
                    if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                    {
                        Directory.CreateDirectory(dir);
                    }

                    var all = LoadAllFromLocalStoreCore(targetPath);
                    // 移除同路径的旧记录，让最新记录排到最前
                    all.RemoveAll(m =>
                        !string.IsNullOrEmpty(m.MergedFilePath) &&
                        !string.IsNullOrEmpty(manifest.MergedFilePath) &&
                        string.Equals(m.MergedFilePath, manifest.MergedFilePath, StringComparison.OrdinalIgnoreCase));

                    all.Insert(0, manifest);
                    if (all.Count > MaxStoredManifests)
                    {
                        all = all.Take(MaxStoredManifests).ToList();
                    }

                    File.WriteAllText(targetPath, JsonConvert.SerializeObject(all, Formatting.Indented));
                }
                catch (Exception ex)
                {
                    LogHelper.Warn($"保存本地 PDF 合并账本失败: {ex.Message}");
                }
            }
        }

        /// <summary>
        /// 尝试为指定 PDF 查找对应的合并账本
        /// 查找顺序：1. PDF 自身内嵌属性 -> 2. 本地同路径记录 -> 3. 本地同文件名最近记录
        /// </summary>
        public static PdfMergeManifest TryFindManifestForPdf(string pdfPath, string storePath = null)
        {
            if (string.IsNullOrWhiteSpace(pdfPath))
                return null;

            // 1. 优先从 PDF 自身自定义属性读取（即使移动了目录或改了文件名也能识别）
            if (File.Exists(pdfPath))
            {
                var embedded = TryReadEmbeddedManifest(pdfPath);
                if (embedded != null)
                    return embedded;
            }

            // 2. 回退到本地历史账本（应对某些 PDF 编辑器保存时清空文档属性的情况）
            return TryFindManifestInLocalStore(pdfPath, storePath);
        }

        /// <summary>
        /// 单次打开 PDF 同时读取总页数与合并账本，并在未读到内嵌属性时回退到本地历史账本（避免对大 PDF 多次重复打开卡顿）
        /// </summary>
        public static (int? PageCount, PdfMergeManifest Manifest) ReadPageCountAndManifestForPdf(string pdfPath, string storePath = null)
        {
            if (string.IsNullOrWhiteSpace(pdfPath) || !File.Exists(pdfPath))
                return (null, TryFindManifestInLocalStore(pdfPath, storePath));

            int? pageCount = null;
            PdfMergeManifest embedded = null;
            try
            {
                using (var stream = new FileStream(pdfPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                using (var reader = new PdfReader(stream))
                using (var doc = new PdfDocument(reader))
                {
                    pageCount = doc.GetNumberOfPages();
                    string json = doc.GetDocumentInfo()?.GetMoreInfo(PdfMetadataKey);
                    embedded = DeserializeManifest(json);
                }
            }
            catch (Exception ex)
            {
                LogHelper.Debug($"单次读取 PDF 页数及内嵌账本失败 ({Path.GetFileName(pdfPath)}): {ex.Message}");
            }

            return (pageCount, embedded ?? TryFindManifestInLocalStore(pdfPath, storePath));
        }

        private static PdfMergeManifest TryFindManifestInLocalStore(string pdfPath, string storePath = null)
        {
            if (string.IsNullOrWhiteSpace(pdfPath))
                return null;

            string targetPath = string.IsNullOrWhiteSpace(storePath) ? DefaultStorePath : storePath;
            List<PdfMergeManifest> history;
            lock (StoreLock)
            {
                history = LoadAllFromLocalStoreCore(targetPath);
            }

            if (history.Count == 0)
                return null;

            // 2a. 完整路径精确匹配
            var exact = history.FirstOrDefault(m =>
                !string.IsNullOrEmpty(m.MergedFilePath) &&
                string.Equals(m.MergedFilePath, pdfPath, StringComparison.OrdinalIgnoreCase));
            if (exact != null)
                return exact;

            // 2b. 文件名匹配最近一次合并记录
            string fileName = Path.GetFileName(pdfPath);
            if (!string.IsNullOrEmpty(fileName))
            {
                var byName = history.FirstOrDefault(m =>
                    !string.IsNullOrEmpty(m.MergedFileName) &&
                    string.Equals(m.MergedFileName, fileName, StringComparison.OrdinalIgnoreCase));
                if (byName != null)
                    return byName;
            }

            return null;
        }

        /// <summary>
        /// 读取本地最近一次合并记录
        /// </summary>
        public static PdfMergeManifest GetLatestManifest(string storePath = null)
        {
            string targetPath = string.IsNullOrWhiteSpace(storePath) ? DefaultStorePath : storePath;
            lock (StoreLock)
            {
                var all = LoadAllFromLocalStoreCore(targetPath);
                return all.FirstOrDefault();
            }
        }

        /// <summary>
        /// 从 PDF 文件的自定义属性读取内嵌合并账本
        /// </summary>
        public static PdfMergeManifest TryReadEmbeddedManifest(string pdfPath)
        {
            if (string.IsNullOrWhiteSpace(pdfPath) || !File.Exists(pdfPath))
                return null;

            try
            {
                using (var stream = new FileStream(pdfPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                using (var reader = new PdfReader(stream))
                using (var doc = new PdfDocument(reader))
                {
                    string json = doc.GetDocumentInfo()?.GetMoreInfo(PdfMetadataKey);
                    return DeserializeManifest(json);
                }
            }
            catch (Exception ex)
            {
                LogHelper.Debug($"读取 PDF 内嵌合并账本跳过 ({Path.GetFileName(pdfPath)}): {ex.Message}");
                return null;
            }
        }

        private static List<PdfMergeManifest> LoadAllFromLocalStoreCore(string storePath)
        {
            if (string.IsNullOrWhiteSpace(storePath) || !File.Exists(storePath))
                return new List<PdfMergeManifest>();

            try
            {
                string json = File.ReadAllText(storePath);
                var list = JsonConvert.DeserializeObject<List<PdfMergeManifest>>(json);
                return list ?? new List<PdfMergeManifest>();
            }
            catch (Exception ex)
            {
                LogHelper.Warn($"读取本地 PDF 合并账本失败: {ex.Message}");
                return new List<PdfMergeManifest>();
            }
        }
    }
}
