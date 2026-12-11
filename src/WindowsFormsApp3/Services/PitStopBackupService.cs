using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using Newtonsoft.Json;
using WindowsFormsApp3.Utils;

namespace WindowsFormsApp3.Services
{
    /// <summary>
    /// 静默核对三项结果中单一项的展示与判定模型。
    /// </summary>
    internal sealed class PitStopCheckItemResult
    {
        public string Name { get; set; }
        public string Badge { get; set; }
        public string Detail { get; set; }
        /// <summary>true=通过，false=不符，null=未设置/待核对</summary>
        public bool? Matches { get; set; }
    }

    /// <summary>
    /// 供「对核对逻辑有异议」生成调试日志使用的完整现场快照。
    /// </summary>
    internal sealed class PitStopVerificationDisputeReport
    {
        public string TimestampUtc { get; set; }
        public string LocalTime { get; set; }
        public string UserNote { get; set; }
        public string SourcePdfPath { get; set; }
        public string BackupPdfPath { get; set; }
        public bool BackupExists { get; set; }
        public string AlertTitle { get; set; }
        public string AlertBanner { get; set; }
        public string TargetSizeMm { get; set; }
        public bool IsManualSizeTarget { get; set; }
        public string SavedBoxName { get; set; }
        public string SavedSizeMm { get; set; }
        public bool? SizeMatches { get; set; }
        public long? ExpectedPages { get; set; }
        public int CopiesPerNumber { get; set; }
        public bool IsManualPageTarget { get; set; }
        public int SavedPages { get; set; }
        public bool? PagesMatches { get; set; }
        public string ExpectedFirstCode { get; set; }
        public string ExpectedLastCode { get; set; }
        public string OutputPrefix { get; set; }
        public bool? SerialBoundsMatches { get; set; }
        public string SerialBoundsStatus { get; set; }
        public string SerialBoundsDetail { get; set; }
        public bool FirstPageFoundFirstCode { get; set; }
        public bool LastPageFoundLastCode { get; set; }
        public bool FirstPageContainsLastCode { get; set; }
        public bool LastPageContainsFirstCode { get; set; }
        public bool SerialBoundsLikelyOutlined { get; set; }
        public bool SerialBoundsUsedPoppler { get; set; }
        public IReadOnlyList<string> FirstPageTextSample { get; set; }
        public IReadOnlyList<string> LastPageTextSample { get; set; }
        public string CombinedSummary { get; set; }
    }

    /// <summary>
    /// 负责 PitStop 助手读取 PDF 时的改前原稿自动备份、异常恢复替换、即时清理、外部打开与异议调试日志导出。
    /// </summary>
    internal sealed class PitStopBackupService
    {
        internal static readonly string DefaultBackupDirectory = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "PrepressToolbox", "PitStopBackups");

        internal static readonly string DefaultDisputeLogDirectory = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "PrepressToolbox", "PitStopVerifyLogs");

        private static readonly UTF8Encoding Utf8NoBom = new UTF8Encoding(false);
        private static readonly char[] InvalidNameChars = Path.GetInvalidFileNameChars();
        private readonly string _fixedBackupDirectory;
        private readonly Func<string> _getConfiguredBackupDirectory;
        private readonly string _disputeLogDirectory;

        public PitStopBackupService(Func<string> getConfiguredBackupDirectory = null)
        {
            _getConfiguredBackupDirectory = getConfiguredBackupDirectory;
            _disputeLogDirectory = DefaultDisputeLogDirectory;
        }

        internal PitStopBackupService(string backupDirectory, string disputeLogDirectory)
        {
            _fixedBackupDirectory = backupDirectory;
            _disputeLogDirectory = disputeLogDirectory ?? DefaultDisputeLogDirectory;
        }

        internal static string ResolveBackupDirectory(string configuredDirectory) =>
            string.IsNullOrWhiteSpace(configuredDirectory)
                ? DefaultBackupDirectory
                : configuredDirectory.Trim();

        internal string BackupDirectory => _fixedBackupDirectory ??
            ResolveBackupDirectory(_getConfiguredBackupDirectory?.Invoke());

        internal string DisputeLogDirectory => _disputeLogDirectory;

        /// <summary>
        /// 为首次读取到的原稿创建一份独立备份；以共享只读流复制，确保 Acrobat 正打开原稿时也能备份成功。
        /// </summary>
        internal string CreateBackup(string sourcePath)
        {
            if (string.IsNullOrWhiteSpace(sourcePath) || !File.Exists(sourcePath))
                return null;

            string backupDir = BackupDirectory;
            try
            {
                Directory.CreateDirectory(backupDir);
                CleanupStaleBackups(TimeSpan.FromHours(24), backupDir);

                string baseName = SanitizeFileName(Path.GetFileNameWithoutExtension(sourcePath));
                if (baseName.Length > 48)
                    baseName = baseName.Substring(0, 48).Trim();
                string stamp = DateTime.Now.ToString("yyyyMMddHHmmss");
                string shortId = Guid.NewGuid().ToString("N").Substring(0, 6);
                // 备份文件名自带“[原稿备份]_”前缀，便于在 Acrobat 并排审核时一眼区分原稿与修改后文件。
                string backupPath = Path.Combine(backupDir, $"[原稿备份]_{baseName}_{stamp}_{shortId}.pdf");

                using (var input = new FileStream(sourcePath, FileMode.Open, FileAccess.Read,
                    FileShare.ReadWrite | FileShare.Delete))
                using (var output = new FileStream(backupPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    input.CopyTo(output);
                    output.Flush();
                }

                return backupPath;
            }
            catch (Exception ex)
            {
                LogHelper.Warn($"PitStop 创建原稿备份失败（{sourcePath}）：{ex.Message}");
                return null;
            }
        }

        /// <summary>
        /// 用原始备份文件覆盖回目标路径。若目标文件正被 Acrobat 锁定占用，不删除备份并返回清晰指引。
        /// </summary>
        internal bool TryRestoreBackup(string backupPath, string targetPath, out string errorMessage)
        {
            errorMessage = null;
            if (string.IsNullOrWhiteSpace(backupPath) || !File.Exists(backupPath))
            {
                errorMessage = "未找到可用的原稿备份文件，无法执行替换。";
                return false;
            }
            if (string.IsNullOrWhiteSpace(targetPath))
            {
                errorMessage = "目标文件路径无效，无法执行替换。";
                return false;
            }

            try
            {
                using (var source = new FileStream(backupPath, FileMode.Open, FileAccess.Read,
                    FileShare.ReadWrite | FileShare.Delete))
                using (var destination = new FileStream(targetPath, FileMode.Create, FileAccess.Write, FileShare.None))
                {
                    source.CopyTo(destination);
                    destination.Flush(true);
                }
                return true;
            }
            catch (IOException ex)
            {
                LogHelper.Warn($"PitStop 替换恢复被占用（{targetPath}）：{ex.Message}");
                errorMessage = "该 PDF 正被 Acrobat 或其他程序占用！请先在 Acrobat 中关闭此标签页，再点一次「用备份替换原文件」。原稿备份已安全保留。";
                return false;
            }
            catch (UnauthorizedAccessException ex)
            {
                LogHelper.Warn($"PitStop 替换恢复无写入权限（{targetPath}）：{ex.Message}");
                errorMessage = "没有写入目标 PDF 的权限（文件可能为只读或受网络权限限制），原稿备份已保留。";
                return false;
            }
        }

        /// <summary>
        /// 核对全部通过或切稿后即时清理备份文件；若正被外部查看器占用则安全跳过，留待下次清理。
        /// </summary>
        internal bool DeleteBackup(string backupPath)
        {
            if (string.IsNullOrWhiteSpace(backupPath))
                return false;
            try
            {
                if (!File.Exists(backupPath))
                    return true;
                File.Delete(backupPath);
                return true;
            }
            catch (IOException ex)
            {
                LogHelper.Debug($"PitStop 备份文件暂被占用，稍后清理：{ex.Message}");
                return false;
            }
            catch (UnauthorizedAccessException ex)
            {
                LogHelper.Debug($"PitStop 无法删除备份文件：{ex.Message}");
                return false;
            }
        }

        /// <summary>
        /// 在备份目录下创建与原文件完全同名的「标色工作副本」路径（独立会话子目录防重名，保持原文件名供 Acrobat 打开和送监控）。
        /// </summary>
        internal string CreateTaggedWorkingCopyPath(string sourcePath)
        {
            if (string.IsNullOrWhiteSpace(sourcePath))
                return null;

            string backupDir = BackupDirectory;
            Directory.CreateDirectory(backupDir);
            CleanupStaleBackups(TimeSpan.FromHours(24), backupDir);

            string stamp = DateTime.Now.ToString("yyyyMMddHHmmss");
            string shortId = Guid.NewGuid().ToString("N").Substring(0, 6);
            string workDir = Path.Combine(backupDir, "TaggedWork", $"{stamp}_{shortId}");
            Directory.CreateDirectory(workDir);

            string fileName = Path.GetFileName(sourcePath);
            if (string.IsNullOrWhiteSpace(fileName))
                fileName = "document.pdf";
            return Path.Combine(workDir, fileName);
        }

        /// <summary>
        /// 清理备份目录中的标色工作副本及其空会话子目录；若正被外部程序占用则安全跳过，留待下次清理。
        /// </summary>
        internal bool DeleteTaggedWorkingCopy(string workingCopyPath)
        {
            if (string.IsNullOrWhiteSpace(workingCopyPath))
                return false;

            bool deleted = DeleteBackup(workingCopyPath);
            try
            {
                string dir = Path.GetDirectoryName(workingCopyPath);
                string parent = !string.IsNullOrEmpty(dir) ? Path.GetDirectoryName(dir) : null;
                if (!string.IsNullOrEmpty(dir) &&
                    string.Equals(Path.GetFileName(parent), "TaggedWork", StringComparison.OrdinalIgnoreCase) &&
                    Directory.Exists(dir) &&
                    !Directory.EnumerateFileSystemEntries(dir).Any())
                {
                    Directory.Delete(dir, false);
                }
            }
            catch { }
            return deleted;
        }

        /// <summary>
        /// 以共享只读流读取源 PDF（即使正被 Acrobat 打开也能读取）并原子覆盖替换到目标路径。
        /// </summary>
        internal static bool TryCopyFileOverwriteWithRetry(string sourcePath, string destinationPath, out string errorMessage)
        {
            errorMessage = null;
            if (string.IsNullOrWhiteSpace(sourcePath) || !File.Exists(sourcePath))
            {
                errorMessage = "源工作副本不存在。";
                return false;
            }
            if (string.IsNullOrWhiteSpace(destinationPath))
            {
                errorMessage = "原目录目标路径无效。";
                return false;
            }

            string destDir = Path.GetDirectoryName(destinationPath);
            if (!string.IsNullOrEmpty(destDir))
                Directory.CreateDirectory(destDir);

            string tempPath = Path.Combine(destDir ?? Path.GetTempPath(),
                $".{Path.GetFileNameWithoutExtension(destinationPath)}.sync.{Guid.NewGuid():N}.tmp.pdf");

            Exception lastError = null;
            for (int attempt = 0; attempt < 4; attempt++)
            {
                try
                {
                    using (var input = new FileStream(sourcePath, FileMode.Open, FileAccess.Read,
                        FileShare.ReadWrite | FileShare.Delete))
                    using (var output = new FileStream(tempPath, FileMode.Create, FileAccess.Write, FileShare.None))
                    {
                        input.CopyTo(output);
                        output.Flush(true);
                    }

                    if (File.Exists(destinationPath))
                    {
                        try
                        {
                            File.Replace(tempPath, destinationPath, null, ignoreMetadataErrors: true);
                        }
                        catch (Exception ex) when (ex is PlatformNotSupportedException || ex is IOException)
                        {
                            File.Copy(tempPath, destinationPath, overwrite: true);
                            TryDeleteTempQuietly(tempPath);
                        }
                    }
                    else
                    {
                        File.Move(tempPath, destinationPath);
                    }

                    return true;
                }
                catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
                {
                    lastError = ex;
                    TryDeleteTempQuietly(tempPath);
                    if (attempt < 3)
                        System.Threading.Thread.Sleep(80 * (attempt + 1));
                }
            }

            errorMessage = lastError?.Message ?? "同步覆盖回原目录失败。";
            return false;
        }

        private static void TryDeleteTempQuietly(string path)
        {
            if (string.IsNullOrEmpty(path))
                return;
            try
            {
                if (File.Exists(path))
                    File.Delete(path);
            }
            catch { }
        }

        /// <summary>
        /// 清理超过保留时长的历史孤儿备份（如上次程序异常退出遗留）。
        /// </summary>
        internal void CleanupStaleBackups(TimeSpan maxAge) => CleanupStaleBackups(maxAge, BackupDirectory);

        internal static void CleanupStaleBackups(TimeSpan maxAge, string backupDir)
        {
            CleanupBackupsInternal(backupDir, DateTime.UtcNow - maxAge, excludedPaths: null);
        }

        /// <summary>
        /// 统计备份目录及 TaggedWork 子目录内当前累积的 PDF 文件数量。
        /// </summary>
        internal static int CountBackupPdfFiles(string directory)
        {
            string resolved = ResolveBackupDirectory(directory);
            try
            {
                if (!Directory.Exists(resolved))
                    return 0;
                int count = Directory.EnumerateFiles(resolved, "*.pdf").Count();
                string workRoot = Path.Combine(resolved, "TaggedWork");
                if (Directory.Exists(workRoot))
                {
                    foreach (string dir in Directory.EnumerateDirectories(workRoot))
                    {
                        try { count += Directory.EnumerateFiles(dir, "*.pdf").Count(); }
                        catch { }
                    }
                }
                return count;
            }
            catch { return 0; }
        }

        /// <summary>
        /// 立即清理备份目录内的冗余 PDF 与空子目录，并自动跳过当前正在使用的备份/工作副本及被占用的文件。
        /// </summary>
        internal static (int Deleted, int Skipped) CleanupBackupsNow(string directory, params string[] excludedPaths) =>
            CleanupBackupsInternal(ResolveBackupDirectory(directory), DateTime.MaxValue, excludedPaths);

        internal static bool OpenBackupDirectory(string directory, out string errorMessage)
        {
            errorMessage = null;
            string resolved = ResolveBackupDirectory(directory);
            try
            {
                Directory.CreateDirectory(resolved);
                Process.Start(new ProcessStartInfo
                {
                    FileName = resolved,
                    UseShellExecute = true
                });
                return true;
            }
            catch (Exception ex)
            {
                errorMessage = "无法打开备份目录：" + ex.Message;
                return false;
            }
        }

        private static (int Deleted, int Skipped) CleanupBackupsInternal(string backupDir, DateTime thresholdUtc,
            IEnumerable<string> excludedPaths)
        {
            int deleted = 0;
            int skipped = 0;
            var protectedSet = new HashSet<string>(
                (excludedPaths ?? Array.Empty<string>()).Where(p => !string.IsNullOrWhiteSpace(p)),
                StringComparer.OrdinalIgnoreCase);

            bool DeleteIfEligible(string file)
            {
                if (protectedSet.Contains(file))
                {
                    skipped++;
                    return false;
                }
                if (thresholdUtc != DateTime.MaxValue && File.GetLastWriteTimeUtc(file) >= thresholdUtc)
                    return false;
                try
                {
                    File.Delete(file);
                    deleted++;
                    return true;
                }
                catch
                {
                    skipped++;
                    return false;
                }
            }

            try
            {
                if (!Directory.Exists(backupDir))
                    return (0, 0);
                foreach (string file in Directory.EnumerateFiles(backupDir, "*.pdf"))
                    DeleteIfEligible(file);

                string workRoot = Path.Combine(backupDir, "TaggedWork");
                if (Directory.Exists(workRoot))
                {
                    foreach (string dir in Directory.EnumerateDirectories(workRoot))
                    {
                        try
                        {
                            foreach (string file in Directory.EnumerateFiles(dir, "*.pdf"))
                                DeleteIfEligible(file);
                            if (!Directory.EnumerateFileSystemEntries(dir).Any() &&
                                (thresholdUtc == DateTime.MaxValue || Directory.GetLastWriteTimeUtc(dir) < thresholdUtc))
                            {
                                Directory.Delete(dir, false);
                            }
                        }
                        catch { }
                    }
                }
            }
            catch { }
            return (deleted, skipped);
        }

        internal static bool OpenWithDefaultApp(string filePath, out string errorMessage)
        {
            errorMessage = null;
            if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath))
            {
                errorMessage = "找不到要打开的文件：" + (filePath ?? "");
                return false;
            }

            try
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = filePath,
                    UseShellExecute = true
                });
                return true;
            }
            catch (Exception ex)
            {
                LogHelper.Warn($"打开文件失败（{filePath}）：{ex.Message}");
                errorMessage = "无法打开文件：" + ex.Message;
                return false;
            }
        }

        internal static bool OpenFolderAndSelectFile(string filePath, out string errorMessage)
        {
            errorMessage = null;
            if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath))
            {
                errorMessage = "找不到日志文件。";
                return false;
            }
            try
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = "explorer.exe",
                    Arguments = $"/select,\"{filePath}\"",
                    UseShellExecute = true
                });
                return true;
            }
            catch (Exception ex)
            {
                errorMessage = "无法打开日志目录：" + ex.Message;
                return false;
            }
        }

        /// <summary>
        /// 当操作员人工审核后对弹窗判定逻辑有异议时，导出完整结构化 JSON 诊断日志便于后续调试。
        /// </summary>
        internal string WriteDisputeLog(PitStopVerificationDisputeReport report)
        {
            if (report == null)
                throw new ArgumentNullException(nameof(report));

            Directory.CreateDirectory(_disputeLogDirectory);
            string baseName = SanitizeFileName(Path.GetFileNameWithoutExtension(report.SourcePdfPath ?? "未命名"));
            if (baseName.Length > 36)
                baseName = baseName.Substring(0, 36).Trim();
            string stamp = DateTime.Now.ToString("yyyyMMdd_HHmmss");
            string shortId = Guid.NewGuid().ToString("N").Substring(0, 4);
            string logPath = Path.Combine(_disputeLogDirectory, $"PitStop核对异议_{stamp}_{baseName}_{shortId}.json");

            report.TimestampUtc ??= DateTime.UtcNow.ToString("O");
            report.LocalTime ??= DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");

            string json = JsonConvert.SerializeObject(report, Formatting.Indented);
            File.WriteAllText(logPath, json, Utf8NoBom);
            LogHelper.Warn($"操作员提交 PitStop 核对异议日志：{logPath}（备注：{report.UserNote ?? "无"}）");
            return logPath;
        }

        private static string SanitizeFileName(string name)
        {
            if (string.IsNullOrWhiteSpace(name))
                return "PDF";
            var chars = name.Select(c => InvalidNameChars.Contains(c) ? '_' : c).ToArray();
            string cleaned = new string(chars).Trim();
            return cleaned.Length == 0 ? "PDF" : cleaned;
        }
    }
}
