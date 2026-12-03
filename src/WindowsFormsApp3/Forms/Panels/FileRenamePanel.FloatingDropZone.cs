using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using WindowsFormsApp3.Forms.Utils;
using WindowsFormsApp3.Utils;
using WindowsFormsApp3.UI;

namespace WindowsFormsApp3.Forms.Panels
{
    public partial class FileRenamePanel
    {
        private bool _isImportingDroppedPdfs;

        private void ToggleFloatingDropZone()
        {
            try
            {
                if (_floatingDropZone == null || _floatingDropZone.IsDisposed)
                {
                    _floatingDropZone = new FloatingDropZoneForm(
                        HandleDroppedPdfsToMonitorFolder,
                        () => _dropOperationMode,
                        InputDirectory,
                        () => InputDirectory);
                    _floatingDropZone.Location = new Point(200, 200);
                }

                // 更新目标目录和操作模式
                _floatingDropZone.SetTargetDirectory(InputDirectory);
                _floatingDropZone.SetDropOperationMode(_dropOperationMode);
                
                if (_floatingDropZone.Visible)
                {
                    _floatingDropZone.Hide();
                    if (_btnDropZone != null)
                    {
                        _btnDropZone.Type = AntdUI.TTypeMini.Default;
                    }
                }
                else
                {
                    _floatingDropZone.Show();
                    if (_btnDropZone != null)
                    {
                        _btnDropZone.Type = AntdUI.TTypeMini.Primary;
                    }
                }
            }
            catch (Exception ex)
            {
                ShowError($"悬浮拖拽区切换失败: {ex.Message}");
            }
        }

        private async void HandleDroppedPdfsToMonitorFolder(string[] sourceFiles, DragDropEffects operation)
        {
            if (_isImportingDroppedPdfs)
            {
                UpdateStatus("正在导入上一批 PDF，请稍后再拖入");
                return;
            }

            string directory = InputDirectory;
            if (!Directory.Exists(directory))
            {
                ShowError("请先选择有效的监控目录");
                return;
            }

            _isImportingDroppedPdfs = true;
            try
            {
                await ImportDroppedPdfsAsync(sourceFiles, directory, operation);
            }
            catch (Exception ex)
            {
                LogHelper.Error($"导入 PDF 失败: {ex}");
                if (!IsDisposed) ShowError($"导入 PDF 失败: {ex.Message}");
            }
            finally
            {
                _isImportingDroppedPdfs = false;
            }
        }

        internal async Task ImportDroppedPdfsAsync(string[] sourceFiles, string directory, DragDropEffects operation)
        {
            var files = sourceFiles.Select(Path.GetFullPath).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
            bool move = operation == DragDropEffects.Move;
            int imported = 0, skipped = 0, failed = 0;
            foreach (string source in files)
            {
                if (IsDisposed || Disposing) return;
                string name = Path.GetFileName(source);
                string destination = Path.GetFullPath(Path.Combine(directory, name));
                if (string.Equals(source, destination, StringComparison.OrdinalIgnoreCase))
                {
                    skipped++;
                    continue;
                }

                bool overwrite = File.Exists(destination);
                if (overwrite && ShowDropZoneConfirmation(
                    "文件覆盖确认", $"文件“{name}”已存在，是否覆盖？",
                    new[]
                    {
                        new ModalButtonSpec("skip", "跳过", DialogResult.No, AntdUI.TTypeMini.Default),
                        new ModalButtonSpec("replace", "覆盖", DialogResult.Yes, AntdUI.TTypeMini.Primary)
                    }, AntdUI.TType.Info, keyboard: true) != DialogResult.Yes)
                {
                    skipped++;
                    continue;
                }

                bool crossDriveMove = move && !string.Equals(Path.GetPathRoot(source),
                    Path.GetPathRoot(destination), StringComparison.OrdinalIgnoreCase);
                bool destinationWritten = false;
                while (true)
                {
                    try
                    {
                        if (!destinationWritten)
                        {
                            await Task.Run(() => TransferDroppedPdf(source, destination, move && !crossDriveMove, overwrite));
                            destinationWritten = true;
                        }
                        if (crossDriveMove) await Task.Run(() => File.Delete(source));
                        imported++;
                        break;
                    }
                    catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
                    {
                        LogHelper.Warn($"导入 PDF 失败: {name}, {ex.Message}");
                        if (IsDisposed || Disposing) return;
                        string message = destinationWritten
                            ? $"文件“{name}”已写入目标目录，但无法移除源文件。"
                            : $"文件“{name}”无法{(move ? "移动" : "复制")}。";
                        var result = ShowDropZoneConfirmation("导入 PDF 失败",
                            $"{message}\n{ex.Message}",
                            new[]
                            {
                                new ModalButtonSpec("skip", "跳过", DialogResult.Ignore, AntdUI.TTypeMini.Default),
                                new ModalButtonSpec("retry", "重试", DialogResult.Retry, AntdUI.TTypeMini.Primary)
                            }, AntdUI.TType.Warn, keyboard: true);
                        if (result == DialogResult.Retry) continue;
                        failed++;
                        break;
                    }
                }
            }
            UpdateStatus($"批量{(move ? "移动" : "复制")} PDF 完成，成功 {imported} 个，跳过 {skipped} 个，失败 {failed} 个");
        }

        private static void TransferDroppedPdf(string source, string destination, bool move, bool overwrite)
        {
            if (move)
            {
                if (overwrite) File.Replace(source, destination, null);
                else File.Move(source, destination);
                return;
            }

            // 在目标目录写完临时文件后再改为 PDF，避免监控读到未写完的副本或覆盖前破坏旧文件。
            string temporary = Path.Combine(Path.GetDirectoryName(destination), $".drop-{Guid.NewGuid():N}.tmp");
            try
            {
                File.Copy(source, temporary);
                if (overwrite) File.Replace(temporary, destination, null);
                else File.Move(temporary, destination);
            }
            finally
            {
                File.Delete(temporary);
            }
        }

        private DialogResult ShowDropZoneConfirmation(
            string title,
            string message,
            ModalButtonSpec[] buttons,
            AntdUI.TType icon,
            bool keyboard)
        {
            var owner = FindForm() ?? _floatingDropZone;
            if (owner == null || owner.IsDisposed)
            {
                throw new InvalidOperationException("悬浮拖拽区尚未附加到窗体，无法显示确认弹框。");
            }

            return AntdUiModalRenderer.Show(new ModalRequest(owner, title, message, buttons)
            {
                Icon = icon,
                Keyboard = keyboard,
                MaskClosable = false
            });
        }

        private void DisposeFloatingDropZone()
        {
            try
            {
                if (_floatingDropZone != null)
                {
                    _floatingDropZone.Dispose();
                    _floatingDropZone = null;
                }
            }
            catch
            {
                // ignore
            }
        }

        /// <summary>
        /// 更新悬浮拖拽窗口的主题设置
        /// </summary>
        public void UpdateFloatingDropZoneTheme()
        {
            try
            {
                if (_floatingDropZone != null && !_floatingDropZone.IsDisposed)
                {
                    _floatingDropZone.UpdateThemeSettings();
                }
            }
            catch (Exception ex)
            {
                LogHelper.Warn($"更新悬浮拖拽窗口主题失败: {ex.Message}");
            }
        }

        /// <summary>
        /// 检查悬浮拖拽窗口是否正在显示
        /// </summary>
        public bool IsFloatingDropZoneVisible()
        {
            return _floatingDropZone != null && !_floatingDropZone.IsDisposed && _floatingDropZone.Visible;
        }
    }
}
