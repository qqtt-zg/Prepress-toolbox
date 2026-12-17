using System;
using System.Drawing;
using System.IO;
using System.Windows.Forms;
using WindowsFormsApp3.Models;
using WindowsFormsApp3.Services;

namespace WindowsFormsApp3.Forms.Utils
{
    internal sealed class PitStopSerialSettingsForm : Form
    {
        private readonly AntdUI.Input _backupDirectory;
        private readonly AntdUI.Input _width;
        private readonly AntdUI.Input _variable;
        private readonly AntdUI.Input _action;
        private readonly AntdUI.Input _version;
        private readonly AntdUI.Input _field;
        private readonly AntdUI.Checkbox _smartDiff;
        private readonly AntdUI.Checkbox _verified;
        private readonly AntdUI.Checkbox _autoCopy;
        private readonly AntdUI.Checkbox _autoFillPreflight;
        private readonly AntdUI.Checkbox _includeDetectedPrefix;
        private readonly AntdUI.Input _excelFileNameColumns;
        private readonly AntdUI.Input _excelSerialRangeColumns;
        private readonly AntdUI.Input _excelSpecColumns;
        private readonly AntdUI.Input _excelQuantityColumns;

        public PitStopSerialSettingsForm(PitStopSerialOptions options, params string[] activeProtectedPaths)
        {
            Text = "PitStop 流水号助手设置";
            StartPosition = FormStartPosition.CenterParent;
            AutoScaleMode = AutoScaleMode.Dpi;
            AutoScaleDimensions = new SizeF(96F, 96F);
            BackColor = Color.FromArgb(245, 247, 250);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = MinimizeBox = false;

            const int formWidth = 616;
            const int cardWidth = 572;

            // 顶部页眉
            var header = new Panel
            {
                Dock = DockStyle.Top,
                Height = 56,
                BackColor = Color.White,
                Padding = new Padding(18, 10, 18, 8)
            };
            header.Paint += (s, e) =>
            {
                using (var pen = new Pen(Color.FromArgb(226, 232, 240)))
                    e.Graphics.DrawLine(pen, 0, header.Height - 1, header.Width, header.Height - 1);
            };
            var titleLabel = new Label
            {
                Text = "PitStop 流水号助手设置",
                Font = new Font("Microsoft YaHei UI", 11f, FontStyle.Bold),
                ForeColor = Color.FromArgb(15, 23, 42),
                Bounds = new Rectangle(18, 8, 420, 22)
            };
            var subTitleLabel = new Label
            {
                Text = "管理自动化偏好、PitStop 动作预设与备份/识别参数",
                Font = new Font("Microsoft YaHei UI", 8.5f),
                ForeColor = Color.FromArgb(100, 116, 139),
                Bounds = new Rectangle(18, 31, 460, 18)
            };
            header.Controls.AddRange(new Control[] { titleLabel, subTitleLabel });

            // 中部滚动容器
            var body = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                FlowDirection = FlowDirection.TopDown,
                WrapContents = false,
                AutoScroll = true,
                Padding = new Padding(16, 12, 16, 12),
                BackColor = Color.FromArgb(245, 247, 250)
            };

            // 卡片 1：常用自动化偏好
            var prefCard = CreateCard(cardWidth, 178);
            prefCard.Controls.Add(CreateCardHeading("常用自动化偏好", 14, 10));
            _includeDetectedPrefix = AddCheckWithDescription(prefCard, 38, cardWidth - 28,
                "新稿默认附带识别到的前缀",
                "读到原稿带有 S/N:、Serial No.: 等前缀时，默认开启附带输出",
                options.IncludeDetectedPrefix, "PitStopDefaultPrefix");
            _autoCopy = AddCheckWithDescription(prefCard, 84, cardWidth - 28,
                "核验号段、页序和动作后自动复制字段",
                "仅在动作预设已验证且号段无歧义时自动写入剪贴板",
                options.AutoCopy);
            _autoFillPreflight = AddCheckWithDescription(prefCard, 130, cardWidth - 28,
                "在本稿已填写的智能预检弹窗内同步前缀",
                "在悬浮窗切换前缀开关时，自动同步刷新当前预检变量框",
                options.AutoFillPreflight);
            body.Controls.Add(prefCard);

            // 卡片 2：PitStop 动作预设（顶部状态胶囊 + 展开/收起双列网格）
            var presetCard = CreateCard(cardWidth, 50);
            presetCard.Controls.Add(CreateCardHeading("PitStop 动作预设", 14, 13));
            var presetPill = new Label
            {
                AutoSize = false,
                TextAlign = ContentAlignment.MiddleCenter,
                Font = new Font("Microsoft YaHei UI", 8f, FontStyle.Bold),
                Bounds = new Rectangle(148, 12, 170, 22)
            };
            var editPreset = new AntdUI.Button
            {
                Name = "PitStopEditPreset",
                Text = "展开编辑",
                Bounds = new Rectangle(cardWidth - 104, 10, 90, 28)
            };
            presetCard.Controls.AddRange(new Control[] { presetPill, editPreset });

            var presetFields = new Panel
            {
                Bounds = new Rectangle(14, 46, cardWidth - 28, 168),
                Visible = false
            };
            int halfW = (presetFields.Width - 14) / 2;
            _action = AddGridInput(presetFields, "动作名称", options.ActionName, "PitStopPresetAction", 0, 0, halfW, "例如：添加对象");
            _version = AddGridInput(presetFields, "PitStop 版本", options.PitStopVersion, "PitStopPresetVersion", halfW + 14, 0, halfW, "例如：24.03");
            _field = AddGridInput(presetFields, "目标字段", options.TargetField, "PitStopPresetField", 0, 62, halfW, "例如：文本");
            _variable = AddGridInput(presetFields, "页码占位符", options.Variable, "PitStopPresetVariable", halfW + 14, 62, halfW, "%Page Number%");
            _verified = AddCheckWithDescription(presetFields, 124, presetFields.Width,
                "已用此动作预设核对首、次、尾码",
                "修改上方任意预设字段后需重新勾选确认，防止误触发自动复制",
                options.ActionVerified, "PitStopPresetVerified");
            presetCard.Controls.Add(presetFields);
            body.Controls.Add(presetCard);

            // 卡片 3：原稿备份目录与识别规则
            var advancedCard = CreateCard(cardWidth, 174);
            advancedCard.Controls.Add(CreateCardHeading("原稿备份目录与识别规则", 14, 10));
            advancedCard.Controls.Add(new Label
            {
                Text = "「读当前页」原稿备份及标色工作副本目录（留空使用系统默认缓存）",
                Font = new Font("Microsoft YaHei UI", 8.5f, FontStyle.Bold),
                ForeColor = Color.FromArgb(71, 85, 105),
                Bounds = new Rectangle(14, 34, 480, 18)
            });
            _backupDirectory = new AntdUI.Input
            {
                Name = "PitStopBackupDirectory",
                Text = options.BackupDirectory ?? "",
                PlaceholderText = PitStopBackupService.DefaultBackupDirectory,
                Bounds = new Rectangle(14, 54, cardWidth - 240, 32)
            };
            var browseButton = new AntdUI.Button
            {
                Name = "PitStopBrowseBackupDirectory",
                Text = "浏览…",
                Bounds = new Rectangle(cardWidth - 220, 54, 68, 32)
            };
            var openBackupButton = new AntdUI.Button
            {
                Name = "PitStopOpenBackupDirectory",
                Text = "打开",
                Bounds = new Rectangle(cardWidth - 146, 54, 62, 32)
            };
            var cleanBackupButton = new AntdUI.Button
            {
                Name = "PitStopCleanBackupDirectory",
                Text = "清理",
                Bounds = new Rectangle(cardWidth - 78, 54, 64, 32)
            };
            var backupStatusLabel = new Label
            {
                Name = "PitStopBackupStatus",
                Text = "",
                Font = new Font("Microsoft YaHei UI", 7.8f),
                ForeColor = Color.FromArgb(100, 116, 139),
                Bounds = new Rectangle(14, 90, cardWidth - 28, 18),
                AutoEllipsis = true
            };
            advancedCard.Controls.AddRange(new Control[]
            {
                _backupDirectory, browseButton, openBackupButton, cleanBackupButton, backupStatusLabel
            });

            advancedCard.Controls.Add(new Label
            {
                Text = "默认递增位数（3～6）",
                Font = new Font("Microsoft YaHei UI", 8.5f, FontStyle.Bold),
                ForeColor = Color.FromArgb(71, 85, 105),
                Bounds = new Rectangle(14, 118, 146, 18)
            });
            _width = new AntdUI.Input
            {
                Name = "PitStopTailWidth",
                Text = options.TailWidth.ToString(),
                Bounds = new Rectangle(14, 137, 130, 30)
            };
            _smartDiff = new AntdUI.Checkbox
            {
                Text = "优先按起止号差异判断计数段（SmartDiff）",
                Checked = options.SmartDiff,
                Font = new Font("Microsoft YaHei UI", 8.8f),
                Bounds = new Rectangle(162, 139, cardWidth - 176, 26)
            };
            advancedCard.Controls.AddRange(new Control[] { _width, _smartDiff });
            body.Controls.Add(advancedCard);

            // 卡片 4：Excel 流水号对照表列名映射（留空自动识别默认列名）
            var excelCard = CreateCard(cardWidth, 182);
            excelCard.Controls.Add(CreateCardHeading("Excel 流水号对照表列名映射", 14, 10));
            excelCard.Controls.Add(new Label
            {
                Text = "留空则按默认别名自动识别；多个候选列名请用逗号分隔",
                Font = new Font("Microsoft YaHei UI", 8f),
                ForeColor = Color.FromArgb(100, 116, 139),
                Bounds = new Rectangle(14, 31, cardWidth - 28, 16)
            });
            int excelHalfW = (cardWidth - 28 - 14) / 2;
            _excelFileNameColumns = AddGridInput(excelCard, "文件名列（匹配当前 PDF）", options.ExcelFileNameColumns,
                "PitStopExcelFileNameCols", 14, 52, excelHalfW, "默认：重命名后文件名, 文件名, PDF文件名");
            _excelSerialRangeColumns = AddGridInput(excelCard, "流水号范围列（优先替代 PDF）", options.ExcelSerialRangeColumns,
                "PitStopExcelSerialCols", 14 + excelHalfW + 14, 52, excelHalfW, "默认：计划跟踪号, 流水号范围, 流水号");
            _excelSpecColumns = AddGridInput(excelCard, "规格/尺寸列（提取成品尺寸）", options.ExcelSpecColumns,
                "PitStopExcelSpecCols", 14, 114, excelHalfW, "默认：规格型号, 成品尺寸, 尺寸");
            _excelQuantityColumns = AddGridInput(excelCard, "数量列（辅助核对个数）", options.ExcelQuantityColumns,
                "PitStopExcelQtyCols", 14 + excelHalfW + 14, 114, excelHalfW, "默认：采购数量, 订单数量, 数量");
            body.Controls.Add(excelCard);

            // 底部固定保存栏
            var footer = new Panel
            {
                Dock = DockStyle.Bottom,
                Height = 54,
                BackColor = Color.White
            };
            footer.Paint += (s, e) =>
            {
                using (var pen = new Pen(Color.FromArgb(226, 232, 240)))
                    e.Graphics.DrawLine(pen, 0, 0, footer.Width, 0);
            };
            var errorLabel = new Label
            {
                Name = "PitStopSettingsError",
                Text = "",
                Font = new Font("Microsoft YaHei UI", 8.5f, FontStyle.Bold),
                ForeColor = Color.FromArgb(185, 28, 28),
                TextAlign = ContentAlignment.MiddleLeft,
                Bounds = new Rectangle(18, 12, 360, 30)
            };
            var cancel = new AntdUI.Button
            {
                Text = "取消",
                DialogResult = DialogResult.Cancel,
                Bounds = new Rectangle(formWidth - 208, 10, 88, 34)
            };
            var save = new AntdUI.Button
            {
                Text = "保存设置",
                Type = AntdUI.TTypeMini.Primary,
                Bounds = new Rectangle(formWidth - 112, 10, 96, 34)
            };
            footer.Controls.AddRange(new Control[] { errorLabel, cancel, save });

            Controls.AddRange(new Control[] { body, footer, header });
            AcceptButton = save;
            CancelButton = cancel;

            void UpdatePresetSummary()
            {
                _verified.Enabled = HasCompletePreset;
                if (!_verified.Enabled && _verified.Checked)
                    _verified.Checked = false;
                string action = string.IsNullOrWhiteSpace(_action.Text) ? "未设置" : _action.Text.Trim();
                bool ok = _verified.Checked && HasCompletePreset;
                presetPill.Text = ok ? $"{action} · 已验证" : $"{action} · 待验证";
                presetPill.BackColor = ok ? Color.FromArgb(236, 253, 243) : Color.FromArgb(255, 250, 235);
                presetPill.ForeColor = ok ? Color.FromArgb(21, 128, 61) : Color.FromArgb(180, 83, 9);
                int measured = TextRenderer.MeasureText(presetPill.Text, presetPill.Font, Size.Empty, TextFormatFlags.NoPadding).Width + 16;
                presetPill.Width = Math.Max(90, Math.Min(260, measured));
            }

            void ResizeToFit()
            {
                presetCard.Height = presetFields.Visible ? 222 : 48;
                int logicalHeight = header.Height + footer.Height + prefCard.Height + presetCard.Height + advancedCard.Height + excelCard.Height + 70;
                var workArea = Screen.FromControl(this).WorkingArea;
                int chromeH = Height - ClientSize.Height;
                int maxClientH = Math.Max(360, workArea.Height - chromeH - 24);
                ClientSize = new Size(formWidth, Math.Min((int)Math.Round(logicalHeight * DeviceDpi / 96.0), maxClientH));
                int clampedTop = Math.Max(workArea.Top, Math.Min(Top, workArea.Bottom - Height));
                int clampedLeft = Math.Max(workArea.Left, Math.Min(Left, workArea.Right - Width));
                Location = new Point(clampedLeft, clampedTop);
            }

            foreach (var input in new[] { _action, _version, _field, _variable })
            {
                input.TextChanged += (_, _) =>
                {
                    _verified.Checked = false;
                    UpdatePresetSummary();
                };
            }
            _verified.CheckedChanged += (_, _) => UpdatePresetSummary();
            _width.TextChanged += (_, _) => errorLabel.Text = "";

            editPreset.Click += (_, _) =>
            {
                presetFields.Visible = !presetFields.Visible;
                editPreset.Text = presetFields.Visible ? "收起编辑" : "展开编辑";
                ResizeToFit();
            };

            void UpdateBackupStatus(string prefixNotice = null)
            {
                string resolved = PitStopBackupService.ResolveBackupDirectory(_backupDirectory.Text);
                int count = PitStopBackupService.CountBackupPdfFiles(resolved);
                string countNote = count > 0
                    ? $"当前共有 {count} 个备份/副本 PDF（超 24 小时或送监控后自动清理）"
                    : "当前目录暂无残留 PDF（超 24 小时或送监控后自动清理）";
                backupStatusLabel.Text = string.IsNullOrEmpty(prefixNotice)
                    ? $"{countNote} · {resolved}"
                    : $"{prefixNotice} · {countNote}";
            }

            browseButton.Click += (_, _) =>
            {
                string current = PitStopBackupService.ResolveBackupDirectory(_backupDirectory.Text);
                using var dialog = new FolderBrowserDialog
                {
                    Description = "选择「读当前页」时存放原稿备份与工作副本的目录",
                    SelectedPath = Directory.Exists(current) ? current : ""
                };
                if (dialog.ShowDialog(this) == DialogResult.OK && !string.IsNullOrWhiteSpace(dialog.SelectedPath))
                {
                    _backupDirectory.Text = dialog.SelectedPath;
                    UpdateBackupStatus();
                }
            };

            openBackupButton.Click += (_, _) =>
            {
                if (!PitStopBackupService.OpenBackupDirectory(_backupDirectory.Text, out string err))
                    errorLabel.Text = err;
            };

            cleanBackupButton.Click += (_, _) =>
            {
                var (deleted, skipped) = PitStopBackupService.CleanupBackupsNow(
                    _backupDirectory.Text, activeProtectedPaths);
                string summary = deleted > 0
                    ? $"已清理 {deleted} 个冗余文件" + (skipped > 0 ? $"（跳过 {skipped} 个使用中文件）" : "")
                    : (skipped > 0 ? $"已跳过 {skipped} 个当前使用中文件" : "没有需要清理的冗余文件");
                UpdateBackupStatus(summary);
            };

            _backupDirectory.TextChanged += (_, _) => errorLabel.Text = "";

            save.Click += (_, _) =>
            {
                if (!int.TryParse(_width.Text, out int width) || width < 3 || width > 6)
                {
                    errorLabel.Text = "默认递增位数请填写 3 到 6 之间的整数。";
                    _width.Focus();
                    return;
                }
                string rawDir = _backupDirectory.Text.Trim();
                if (!string.IsNullOrEmpty(rawDir) && rawDir.IndexOfAny(Path.GetInvalidPathChars()) >= 0)
                {
                    errorLabel.Text = "备份目录路径包含非法字符，请重新选择或留空使用默认路径。";
                    _backupDirectory.Focus();
                    return;
                }
                DialogResult = DialogResult.OK;
            };

            UpdatePresetSummary();
            UpdateBackupStatus();
            ResizeToFit();
        }

        public PitStopSerialOptions ReadOptions(PitStopSerialOptions previous)
        {
            var result = (previous ?? new PitStopSerialOptions()).Clone();
            int tailWidth = int.TryParse(_width.Text, out int parsed) && parsed >= 3 && parsed <= 6
                ? parsed
                : (result.TailWidth >= 3 && result.TailWidth <= 6 ? result.TailWidth : 4);
            result.TailWidth = tailWidth;
            result.BackupDirectory = _backupDirectory.Text.Trim();
            result.Variable = _variable.Text;
            result.ActionName = _action.Text.Trim();
            result.PitStopVersion = _version.Text.Trim();
            result.TargetField = _field.Text.Trim();
            result.ActionVerified = _verified.Checked && HasCompletePreset;
            result.AutoCopy = _autoCopy.Checked;
            result.AutoFillPreflight = _autoFillPreflight.Checked;
            result.SmartDiff = _smartDiff.Checked;
            result.IncludeDetectedPrefix = _includeDetectedPrefix.Checked;
            result.ExcelFileNameColumns = _excelFileNameColumns.Text.Trim();
            result.ExcelSerialRangeColumns = _excelSerialRangeColumns.Text.Trim();
            result.ExcelSpecColumns = _excelSpecColumns.Text.Trim();
            result.ExcelQuantityColumns = _excelQuantityColumns.Text.Trim();
            return result;
        }

        private bool HasCompletePreset => !string.IsNullOrWhiteSpace(_action.Text) &&
            !string.IsNullOrWhiteSpace(_version.Text) && !string.IsNullOrWhiteSpace(_field.Text) &&
            !string.IsNullOrWhiteSpace(_variable.Text);

        private static Panel CreateCard(int width, int height)
        {
            var panel = new Panel
            {
                Width = width,
                Height = height,
                BackColor = Color.White,
                Margin = new Padding(0, 0, 0, 10)
            };
            panel.Paint += (s, e) =>
            {
                using (var pen = new Pen(Color.FromArgb(226, 232, 240)))
                    e.Graphics.DrawRectangle(pen, 0, 0, panel.Width - 1, panel.Height - 1);
            };
            return panel;
        }

        private static Label CreateCardHeading(string text, int x, int y) => new Label
        {
            Text = text,
            Font = new Font("Microsoft YaHei UI", 9.5f, FontStyle.Bold),
            ForeColor = Color.FromArgb(15, 23, 42),
            AutoSize = true,
            Location = new Point(x, y)
        };

        private static AntdUI.Checkbox AddCheckWithDescription(Control container, int top, int width,
            string title, string description, bool value, string name = null)
        {
            var check = new AntdUI.Checkbox
            {
                Text = title,
                Checked = value,
                Font = new Font("Microsoft YaHei UI", 9f),
                Bounds = new Rectangle(14, top, width, 24)
            };
            if (!string.IsNullOrEmpty(name))
                check.Name = name;
            var desc = new Label
            {
                Text = description,
                Font = new Font("Microsoft YaHei UI", 8f),
                ForeColor = Color.FromArgb(100, 116, 139),
                Bounds = new Rectangle(34, top + 22, Math.Max(120, width - 20), 18),
                AutoEllipsis = true
            };
            container.Controls.AddRange(new Control[] { check, desc });
            return check;
        }

        private static AntdUI.Input AddGridInput(Control container, string title, string value, string name,
            int x, int y, int width, string placeholder)
        {
            var label = new Label
            {
                Text = title,
                Font = new Font("Microsoft YaHei UI", 8.5f, FontStyle.Bold),
                ForeColor = Color.FromArgb(71, 85, 105),
                Bounds = new Rectangle(x, y, width, 18)
            };
            var input = new AntdUI.Input
            {
                Name = name,
                Text = value ?? "",
                PlaceholderText = placeholder,
                Bounds = new Rectangle(x, y + 20, width, 32)
            };
            container.Controls.AddRange(new Control[] { label, input });
            return input;
        }
    }
}
