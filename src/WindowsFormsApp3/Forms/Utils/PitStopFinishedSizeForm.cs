using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Threading.Tasks;
using System.Windows.Forms;
using WindowsFormsApp3.Services;

namespace WindowsFormsApp3.Forms.Utils
{
    internal enum PitStopDuplicatePostAction
    {
        KeepLocal = 0,
        MoveToMonitor = 1,
        CopyToMonitor = 2
    }

    /// <summary>
    /// 异常审核弹窗（方案 A）所需的上下文数据与交互回调。
    /// </summary>
    internal sealed class PitStopVerificationAlertContext
    {
        public string Title { get; set; }
        public string Banner { get; set; }
        public string FileName { get; set; }
        public string ModifiedPdfPath { get; set; }
        public string BackupPdfPath { get; set; }
        public string CombinedSummary { get; set; }
        public SizeF? ExpectedSize { get; set; }
        public int? ManualTargetPages { get; set; }
        public bool CanAutoDuplicateCopies { get; set; }
        public long AutoDuplicateSourcePages { get; set; }
        public int AutoDuplicateCopies { get; set; } = 1;
        public string AutoDuplicateFirstCodeSample { get; set; }
        public string AutoDuplicateLastCodeSample { get; set; }
        public PitStopDuplicatePostAction DefaultAutoDuplicatePostAction { get; set; } = PitStopDuplicatePostAction.KeepLocal;
        public IReadOnlyList<PitStopCheckItemResult> CheckItems { get; set; } = Array.Empty<PitStopCheckItemResult>();
        public Func<(bool Success, string Message)> RestoreBackup { get; set; }
        public Func<Task<(bool Success, string Message)>> RestoreBackupAsync { get; set; }
        public Func<PdfSplitService.PageCopyPattern, PitStopDuplicatePostAction, Task<(bool Success, string Message)>> DuplicateToCopiesAsync { get; set; }
        public Func<(bool Success, string Message)> OpenModified { get; set; }
        public Func<(bool Success, string Message)> OpenBoth { get; set; }
        public Func<string, (bool Success, string LogPath, string Message)> ExportDisputeLog { get; set; }
        public Func<string, (bool Success, string Message)> OpenLogFolder { get; set; }
    }

    internal sealed class PitStopFinishedSizeForm : Form
    {
        private Action _notifySourceClosedInViewer;

        public SizeF? Target { get; private set; }
        public int? TargetPages { get; private set; }
        public bool RestoredFromBackup { get; private set; }
        public bool DuplicatedToCopies { get; private set; }

        /// <summary>检测到用户在外部阅读器手动关闭了文档，保留弹窗并提示可直接点击替换。</summary>
        internal void NotifySourceDocumentClosedInViewer()
        {
            if (IsDisposed || Disposing)
                return;
            _notifySourceClosedInViewer?.Invoke();
        }

        /// <summary>
        /// 经典/兼容构造函数：用于手动核对目标或单元测试直接构造。
        /// </summary>
        public PitStopFinishedSizeForm(string comparison, SizeF? expected, int? manualPages,
            string warningTitle = null, string warningBanner = null)
        {
            Text = string.IsNullOrWhiteSpace(warningTitle) ? "保存结果核对" : warningTitle;
            StartPosition = FormStartPosition.CenterParent;
            AutoScaleMode = AutoScaleMode.Dpi;
            AutoScaleDimensions = new SizeF(96F, 96F);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = MinimizeBox = false;
            TopMost = !string.IsNullOrWhiteSpace(warningTitle);

            bool hasBanner = !string.IsNullOrWhiteSpace(warningBanner);
            int y = 10;
            var root = new Panel { Dock = DockStyle.Fill, Padding = new Padding(12, 10, 12, 10), AutoScroll = true };

            if (hasBanner)
            {
                var banner = new Label
                {
                    Text = warningBanner,
                    BackColor = Color.FromArgb(254, 242, 242),
                    ForeColor = Color.FromArgb(185, 28, 28),
                    Font = new Font("Microsoft YaHei UI", 9.5f, FontStyle.Bold),
                    TextAlign = ContentAlignment.MiddleLeft,
                    Padding = new Padding(8, 0, 8, 0),
                    Bounds = new Rectangle(12, y, 476, 32)
                };
                root.Controls.Add(banner);
                y += 40;
            }

            var summary = new TextBox
            {
                Name = "PitStopSizeSummary",
                Text = (comparison ?? "").Replace("\r\n", "\n").Replace("\n", Environment.NewLine),
                ReadOnly = true,
                Multiline = true,
                BorderStyle = BorderStyle.FixedSingle,
                BackColor = Color.FromArgb(248, 250, 252),
                ForeColor = Color.FromArgb(30, 41, 59),
                ScrollBars = ScrollBars.Vertical,
                TabStop = false,
                Bounds = new Rectangle(12, y, 476, 132)
            };
            y += 140;

            var width = SizeInput("目标宽度（mm）", expected?.Width);
            var height = SizeInput("目标高度（mm）", expected?.Height);
            width.Name = "PitStopTargetWidth";
            height.Name = "PitStopTargetHeight";
            width.SetBounds(12, y, 232, 34);
            height.SetBounds(256, y, 232, 34);
            y += 42;

            var pages = new AntdUI.Input
            {
                Name = "PitStopTargetPages",
                PlaceholderText = "目标页数，留空按号数和份数核对",
                Text = manualPages?.ToString(CultureInfo.InvariantCulture) ?? ""
            };
            pages.SetBounds(12, y, 476, 34);
            y += 38;

            var errorLabel = new AntdUI.Label
            {
                Name = "PitStopSizeError",
                Text = "",
                ForeColor = Color.FromArgb(185, 28, 28),
                Visible = false
            };
            errorLabel.SetBounds(12, y, 476, 22);
            y += 26;

            var apply = new AntdUI.Button { Name = "PitStopApplySize", Text = "更新目标", Type = AntdUI.TTypeMini.Primary };
            var cancel = new AntdUI.Button { Text = hasBanner ? "知道了" : "关闭", DialogResult = DialogResult.Cancel };
            cancel.Click += (_, _) =>
            {
                DialogResult = DialogResult.Cancel;
                if (!Modal)
                    Close();
            };
            apply.SetBounds(274, y, 102, 34);
            cancel.SetBounds(386, y, 102, 34);
            y += 46;

            ClientSize = new Size(500, y);
            root.Controls.AddRange(new Control[] { summary, width, height, pages, errorLabel, apply, cancel });
            Controls.Add(root);
            AcceptButton = apply;
            CancelButton = cancel;

            width.TextChanged += (_, _) => errorLabel.Visible = false;
            height.TextChanged += (_, _) => errorLabel.Visible = false;
            pages.TextChanged += (_, _) => errorLabel.Visible = false;

            apply.Click += (_, _) =>
            {
                if (!TryReadTargetInputs(width, height, pages, errorLabel, out var target, out var pageCount))
                    return;

                Target = target;
                TargetPages = pageCount;
                DialogResult = DialogResult.OK;
                if (!Modal)
                    Close();
            };
        }

        /// <summary>
        /// 方案 A 异常审核弹窗：逐行展示尺寸/页数/首尾码对照，支持原稿备份替换、打开修改后/两者人工审核及异议调试日志生成。
        /// </summary>
        public PitStopFinishedSizeForm(PitStopVerificationAlertContext context)
        {
            if (context == null)
                throw new ArgumentNullException(nameof(context));

            Text = string.IsNullOrWhiteSpace(context.Title) ? "PitStop 静默核对异常" : context.Title;
            StartPosition = FormStartPosition.CenterScreen;
            AutoScaleMode = AutoScaleMode.Dpi;
            AutoScaleDimensions = new SizeF(96F, 96F);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = MinimizeBox = false;
            TopMost = true;
            BackColor = Color.White;

            bool hasBackup = !string.IsNullOrWhiteSpace(context.BackupPdfPath) && File.Exists(context.BackupPdfPath);
            string exportedLogPath = null;

            const int formWidth = 576;
            const int innerWidth = 540;
            var root = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                FlowDirection = FlowDirection.TopDown,
                WrapContents = false,
                AutoScroll = true,
                Padding = new Padding(14, 12, 14, 12),
                BackColor = Color.White
            };

            // 1. 顶部红色警告横幅
            var bannerPanel = new Panel
            {
                Width = innerWidth,
                Height = 56,
                BackColor = Color.FromArgb(254, 242, 242),
                Margin = new Padding(0, 0, 0, 10)
            };
            bannerPanel.Paint += (s, e) =>
            {
                using (var border = new Pen(Color.FromArgb(254, 202, 202)))
                    e.Graphics.DrawRectangle(border, 0, 0, bannerPanel.Width - 1, bannerPanel.Height - 1);
                using (var stripe = new SolidBrush(Color.FromArgb(220, 38, 38)))
                    e.Graphics.FillRectangle(stripe, 0, 0, 4, bannerPanel.Height);
            };
            var bannerMain = new Label
            {
                Text = context.Banner ?? "检测到已保存 PDF 存在核对异常，请人工确认！",
                Font = new Font("Microsoft YaHei UI", 9.5f, FontStyle.Bold),
                ForeColor = Color.FromArgb(185, 28, 28),
                BackColor = Color.Transparent,
                Bounds = new Rectangle(12, 7, innerWidth - 20, 22),
                AutoEllipsis = true
            };
            var bannerSub = new Label
            {
                Text = "文件：" + (context.FileName ?? Path.GetFileName(context.ModifiedPdfPath ?? "")),
                Font = new Font("Microsoft YaHei UI", 8.5f, FontStyle.Regular),
                ForeColor = Color.FromArgb(127, 29, 29),
                BackColor = Color.Transparent,
                Bounds = new Rectangle(12, 30, innerWidth - 20, 20),
                AutoEllipsis = true
            };
            bannerPanel.Controls.AddRange(new Control[] { bannerMain, bannerSub });
            root.Controls.Add(bannerPanel);

            // 2. 方案 A：逐行对照卡片（尺寸 / 页数 / 首尾码）
            foreach (var item in context.CheckItems)
            {
                root.Controls.Add(CreateCheckRowCard(item, innerWidth));
            }

            // 3. 备份 / 操作反馈状态条（兼作被占用提醒与日志生成提示）
            var statusStrip = new Panel
            {
                Name = "PitStopAlertStatusStrip",
                Width = innerWidth,
                Height = 36,
                BackColor = Color.FromArgb(241, 245, 249),
                Margin = new Padding(0, 2, 0, 10)
            };
            var statusLabel = new Label
            {
                Name = "PitStopAlertStatusText",
                Text = hasBackup
                    ? "已留存改前原稿备份（核对全部通过后会自动即时清理）"
                    : "未找到改前原稿备份（可打开修改后文件直接核对）",
                Font = new Font("Microsoft YaHei UI", 8.5f),
                ForeColor = Color.FromArgb(71, 85, 105),
                BackColor = Color.Transparent,
                TextAlign = ContentAlignment.MiddleLeft,
                Bounds = new Rectangle(10, 4, innerWidth - 116, 28)
            };
            var openLogDirButton = new Button
            {
                Name = "PitStopOpenLogFolder",
                Text = "打开日志目录",
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Microsoft YaHei UI", 8f),
                BackColor = Color.White,
                ForeColor = Color.FromArgb(21, 128, 61),
                Bounds = new Rectangle(innerWidth - 102, 5, 94, 26),
                Cursor = Cursors.Hand,
                Visible = false
            };
            openLogDirButton.FlatAppearance.BorderColor = Color.FromArgb(134, 239, 172);
            statusStrip.Controls.AddRange(new Control[] { statusLabel, openLogDirButton });
            root.Controls.Add(statusStrip);

            void UpdateStatusStrip(string text, Color backColor, Color foreColor, bool showOpenLogDir = false)
            {
                statusStrip.BackColor = backColor;
                statusLabel.ForeColor = foreColor;
                statusLabel.Text = text ?? "";
                openLogDirButton.Visible = showOpenLogDir && !string.IsNullOrEmpty(exportedLogPath);
                int textWidth = openLogDirButton.Visible ? innerWidth - 116 : innerWidth - 20;
                int neededH = TextRenderer.MeasureText(statusLabel.Text, statusLabel.Font,
                    new Size(textWidth, 120), TextFormatFlags.WordBreak).Height + 14;
                statusStrip.Height = Math.Max(34, neededH);
                statusLabel.Bounds = new Rectangle(10, 4, textWidth, statusStrip.Height - 8);
                openLogDirButton.Top = (statusStrip.Height - openLogDirButton.Height) / 2;
                AdjustWindowHeight();
            }

            // 3.5 方案 A：仅当「号段已齐、仅未按一式 N 份」时显示的翡翠绿一键补双份快捷修复横条
            bool canAutoDuplicate = context.CanAutoDuplicateCopies &&
                context.DuplicateToCopiesAsync != null &&
                context.AutoDuplicateSourcePages > 0 &&
                context.AutoDuplicateCopies > 1;
            var selectedDupPattern = PdfSplitService.PageCopyPattern.ContinuousRepeat;
            var selectedPostAction = context.DefaultAutoDuplicatePostAction;
            AntdUI.Button dupRunButton = null;
            Button dupPatternContinuous = null;
            Button dupPatternAlternating = null;
            Button dupPostKeepLocal = null;
            Button dupPostMoveMonitor = null;
            Button dupPostCopyMonitor = null;
            if (canAutoDuplicate)
            {
                long srcPages = context.AutoDuplicateSourcePages;
                int targetCopies = context.AutoDuplicateCopies;
                long dstPages = srcPages * targetCopies;

                string BuildPatternPreview(PdfSplitService.PageCopyPattern pattern)
                {
                    string first = ShortCodeTail(context.AutoDuplicateFirstCodeSample, "00001");
                    string last = ShortCodeTail(context.AutoDuplicateLastCodeSample, srcPages.ToString(CultureInfo.InvariantCulture).PadLeft(Math.Max(3, first.Length), '0'));
                    return pattern == PdfSplitService.PageCopyPattern.ContinuousRepeat
                        ? $"预览：{first}, {first} … {last}, {last}"
                        : $"预览：{first}…{last}, {first}…{last}";
                }

                var dupCard = new Panel
                {
                    Name = "PitStopAutoDuplicateCard",
                    Width = innerWidth,
                    Height = 136,
                    BackColor = Color.FromArgb(240, 253, 244),
                    Margin = new Padding(0, 0, 0, 10)
                };
                dupCard.Paint += (s, e) =>
                {
                    using (var border = new Pen(Color.FromArgb(134, 239, 172)))
                        e.Graphics.DrawRectangle(border, 0, 0, dupCard.Width - 1, dupCard.Height - 1);
                    using (var stripe = new SolidBrush(Color.FromArgb(22, 163, 74)))
                        e.Graphics.FillRectangle(stripe, 0, 0, 4, dupCard.Height);
                };

                var dupTitle = new Label
                {
                    Text = $"⚡ 检测到 {srcPages} 个流水号已全部齐全，仅缺少一式 {targetCopies} 份（{srcPages}→{dstPages}页）",
                    Font = new Font("Microsoft YaHei UI", 8.8f, FontStyle.Bold),
                    ForeColor = Color.FromArgb(22, 101, 52),
                    BackColor = Color.Transparent,
                    Bounds = new Rectangle(12, 7, innerWidth - 20, 20),
                    AutoEllipsis = true
                };

                var patternLabel = new Label
                {
                    Text = "页序：",
                    Font = new Font("Microsoft YaHei UI", 8.0f, FontStyle.Bold),
                    ForeColor = Color.FromArgb(22, 101, 52),
                    BackColor = Color.Transparent,
                    TextAlign = ContentAlignment.MiddleLeft,
                    Bounds = new Rectangle(12, 31, 42, 26)
                };
                var patternHost = new Panel
                {
                    BackColor = Color.FromArgb(220, 252, 231),
                    Bounds = new Rectangle(54, 30, 238, 28)
                };
                patternHost.Paint += (s, e) =>
                {
                    using (var border = new Pen(Color.FromArgb(134, 239, 172)))
                        e.Graphics.DrawRectangle(border, 0, 0, patternHost.Width - 1, patternHost.Height - 1);
                };

                dupPatternContinuous = new Button
                {
                    Name = "PitStopDupPatternContinuous",
                    Text = "112233 同号连出",
                    FlatStyle = FlatStyle.Flat,
                    Font = new Font("Microsoft YaHei UI", 8.0f, FontStyle.Bold),
                    Cursor = Cursors.Hand,
                    TabStop = false,
                    Bounds = new Rectangle(2, 2, 116, 24)
                };
                dupPatternContinuous.FlatAppearance.BorderSize = 0;

                dupPatternAlternating = new Button
                {
                    Name = "PitStopDupPatternAlternating",
                    Text = "123123 整套循环",
                    FlatStyle = FlatStyle.Flat,
                    Font = new Font("Microsoft YaHei UI", 8.0f, FontStyle.Regular),
                    Cursor = Cursors.Hand,
                    TabStop = false,
                    Bounds = new Rectangle(120, 2, 116, 24)
                };
                dupPatternAlternating.FlatAppearance.BorderSize = 0;
                patternHost.Controls.AddRange(new Control[] { dupPatternContinuous, dupPatternAlternating });

                var dupPreview = new Label
                {
                    Name = "PitStopDupPatternPreview",
                    Text = BuildPatternPreview(selectedDupPattern),
                    Font = new Font("Consolas", 8.0f),
                    ForeColor = Color.FromArgb(22, 101, 52),
                    BackColor = Color.Transparent,
                    TextAlign = ContentAlignment.MiddleLeft,
                    Bounds = new Rectangle(300, 31, innerWidth - 310, 26),
                    AutoEllipsis = true
                };

                var postActionLabel = new Label
                {
                    Text = "补完后：",
                    Font = new Font("Microsoft YaHei UI", 8.0f, FontStyle.Bold),
                    ForeColor = Color.FromArgb(22, 101, 52),
                    BackColor = Color.Transparent,
                    TextAlign = ContentAlignment.MiddleLeft,
                    Bounds = new Rectangle(12, 63, 52, 28)
                };
                var postActionHost = new Panel
                {
                    BackColor = Color.FromArgb(220, 252, 231),
                    Bounds = new Rectangle(64, 63, 278, 28)
                };
                postActionHost.Paint += (s, e) =>
                {
                    using (var border = new Pen(Color.FromArgb(134, 239, 172)))
                        e.Graphics.DrawRectangle(border, 0, 0, postActionHost.Width - 1, postActionHost.Height - 1);
                };

                Button CreateSegmentButton(string name, string text, int x, int w)
                {
                    var btn = new Button
                    {
                        Name = name,
                        Text = text,
                        FlatStyle = FlatStyle.Flat,
                        Font = new Font("Microsoft YaHei UI", 8.0f),
                        Cursor = Cursors.Hand,
                        TabStop = false,
                        Bounds = new Rectangle(x, 2, w, 24)
                    };
                    btn.FlatAppearance.BorderSize = 0;
                    return btn;
                }

                dupPostKeepLocal = CreateSegmentButton("PitStopDupPostKeepLocal", "保留原地", 2, 84);
                dupPostMoveMonitor = CreateSegmentButton("PitStopDupPostMoveMonitor", "移至监控", 88, 92);
                dupPostCopyMonitor = CreateSegmentButton("PitStopDupPostCopyMonitor", "复制到监控", 182, 94);
                postActionHost.Controls.AddRange(new Control[] { dupPostKeepLocal, dupPostMoveMonitor, dupPostCopyMonitor });

                var dupSub = new Label
                {
                    Text = "自动关 Acrobat → 补齐落盘并核对 → 清空助手",
                    Font = new Font("Microsoft YaHei UI", 7.8f),
                    ForeColor = Color.FromArgb(21, 128, 61),
                    BackColor = Color.Transparent,
                    TextAlign = ContentAlignment.MiddleLeft,
                    Bounds = new Rectangle(12, 99, innerWidth - 266, 26),
                    AutoEllipsis = true
                };

                dupRunButton = new AntdUI.Button
                {
                    Name = "PitStopRunAutoDuplicate",
                    Text = $"补成{dstPages}页并保留原地",
                    Type = AntdUI.TTypeMini.Success,
                    Font = new Font("Microsoft YaHei UI", 8.5f, FontStyle.Bold),
                    Radius = 6,
                    BackColor = Color.FromArgb(22, 163, 74),
                    BackHover = Color.FromArgb(21, 128, 61),
                    BackActive = Color.FromArgb(22, 101, 52),
                    ForeColor = Color.White,
                    ForeHover = Color.White,
                    ForeActive = Color.White,
                    BorderWidth = 0f,
                    WaveSize = 0,
                    Bounds = new Rectangle(innerWidth - 246, 97, 236, 30)
                };

                void ApplyDupPatternVisuals()
                {
                    bool isCont = selectedDupPattern == PdfSplitService.PageCopyPattern.ContinuousRepeat;
                    dupPatternContinuous.BackColor = isCont ? Color.White : Color.Transparent;
                    dupPatternContinuous.ForeColor = isCont ? Color.FromArgb(21, 128, 61) : Color.FromArgb(22, 101, 52);
                    dupPatternContinuous.Font = new Font("Microsoft YaHei UI", 8.0f, isCont ? FontStyle.Bold : FontStyle.Regular);

                    dupPatternAlternating.BackColor = !isCont ? Color.White : Color.Transparent;
                    dupPatternAlternating.ForeColor = !isCont ? Color.FromArgb(21, 128, 61) : Color.FromArgb(22, 101, 52);
                    dupPatternAlternating.Font = new Font("Microsoft YaHei UI", 8.0f, !isCont ? FontStyle.Bold : FontStyle.Regular);
                    dupPreview.Text = BuildPatternPreview(selectedDupPattern);
                }

                void ApplyPostActionVisuals()
                {
                    void StyleSeg(Button btn, bool active)
                    {
                        btn.BackColor = active ? Color.White : Color.Transparent;
                        btn.ForeColor = active ? Color.FromArgb(21, 128, 61) : Color.FromArgb(22, 101, 52);
                        btn.Font = new Font("Microsoft YaHei UI", 8.0f, active ? FontStyle.Bold : FontStyle.Regular);
                    }
                    StyleSeg(dupPostKeepLocal, selectedPostAction == PitStopDuplicatePostAction.KeepLocal);
                    StyleSeg(dupPostMoveMonitor, selectedPostAction == PitStopDuplicatePostAction.MoveToMonitor);
                    StyleSeg(dupPostCopyMonitor, selectedPostAction == PitStopDuplicatePostAction.CopyToMonitor);

                    dupRunButton.Text = selectedPostAction switch
                    {
                        PitStopDuplicatePostAction.MoveToMonitor => $"补成{dstPages}页并移至监控",
                        PitStopDuplicatePostAction.CopyToMonitor => $"补成{dstPages}页并复制到监控",
                        _ => $"补成{dstPages}页并保留原地"
                    };
                    dupSub.Text = selectedPostAction switch
                    {
                        PitStopDuplicatePostAction.MoveToMonitor => "自动关 Acrobat → 补齐核对后移至监控并清空助手",
                        PitStopDuplicatePostAction.CopyToMonitor => "自动关 Acrobat → 补齐核对后复制到监控并清空助手",
                        _ => "自动关 Acrobat → 补齐核对后保留原地并清空助手"
                    };
                }

                ApplyDupPatternVisuals();
                ApplyPostActionVisuals();
                dupPatternContinuous.Click += (_, _) =>
                {
                    selectedDupPattern = PdfSplitService.PageCopyPattern.ContinuousRepeat;
                    ApplyDupPatternVisuals();
                };
                dupPatternAlternating.Click += (_, _) =>
                {
                    selectedDupPattern = PdfSplitService.PageCopyPattern.AlternatingCycle;
                    ApplyDupPatternVisuals();
                };
                dupPostKeepLocal.Click += (_, _) =>
                {
                    selectedPostAction = PitStopDuplicatePostAction.KeepLocal;
                    ApplyPostActionVisuals();
                };
                dupPostMoveMonitor.Click += (_, _) =>
                {
                    selectedPostAction = PitStopDuplicatePostAction.MoveToMonitor;
                    ApplyPostActionVisuals();
                };
                dupPostCopyMonitor.Click += (_, _) =>
                {
                    selectedPostAction = PitStopDuplicatePostAction.CopyToMonitor;
                    ApplyPostActionVisuals();
                };

                dupCard.Controls.AddRange(new Control[]
                {
                    dupTitle, patternLabel, patternHost, dupPreview,
                    postActionLabel, postActionHost, dupSub, dupRunButton
                });
                root.Controls.Add(dupCard);
            }

            // 4. 防误点替换二次确认条（默认隐藏）
            var confirmBar = new Panel
            {
                Name = "PitStopReplaceConfirmBar",
                Width = innerWidth,
                Height = 48,
                BackColor = Color.FromArgb(255, 241, 242),
                Margin = new Padding(0, 0, 0, 10),
                Visible = false
            };
            confirmBar.Paint += (s, e) =>
            {
                using (var border = new Pen(Color.FromArgb(253, 164, 175)))
                    e.Graphics.DrawRectangle(border, 0, 0, confirmBar.Width - 1, confirmBar.Height - 1);
            };
            var confirmPrompt = new Label
            {
                Text = "确认自动关闭 Acrobat 当前标签页，并用改前原稿备份覆盖当前 PDF？",
                Font = new Font("Microsoft YaHei UI", 8.5f, FontStyle.Bold),
                ForeColor = Color.FromArgb(159, 18, 57),
                TextAlign = ContentAlignment.MiddleLeft,
                Bounds = new Rectangle(12, 4, innerWidth - 188, 40)
            };
            var confirmYes = new AntdUI.Button
            {
                Name = "PitStopConfirmRestore",
                Text = "确认替换",
                Type = AntdUI.TTypeMini.Error,
                Font = new Font("Microsoft YaHei UI", 8.8f, FontStyle.Bold),
                Radius = 6,
                BackColor = Color.FromArgb(220, 38, 38),
                BackHover = Color.FromArgb(185, 28, 28),
                BackActive = Color.FromArgb(153, 27, 27),
                ForeColor = Color.White,
                ForeHover = Color.White,
                ForeActive = Color.White,
                BorderWidth = 0f,
                WaveSize = 0,
                Bounds = new Rectangle(innerWidth - 168, 8, 92, 32)
            };
            var confirmNo = new AntdUI.Button
            {
                Text = "取消",
                Type = AntdUI.TTypeMini.Default,
                Font = new Font("Microsoft YaHei UI", 8.5f),
                Radius = 6,
                DefaultBack = Color.White,
                BackHover = Color.FromArgb(248, 250, 252),
                BackActive = Color.FromArgb(241, 245, 249),
                DefaultBorderColor = Color.FromArgb(203, 213, 225),
                BorderWidth = 1f,
                ForeColor = Color.FromArgb(51, 65, 85),
                ForeHover = Color.FromArgb(15, 23, 42),
                ForeActive = Color.FromArgb(15, 23, 42),
                WaveSize = 0,
                Bounds = new Rectangle(innerWidth - 70, 8, 60, 32)
            };
            confirmBar.Controls.AddRange(new Control[] { confirmPrompt, confirmYes, confirmNo });
            root.Controls.Add(confirmBar);

            // 5. 三大核心处理动作按钮
            var actionTitle = new Label
            {
                Text = "请选择处理方式：",
                Font = new Font("Microsoft YaHei UI", 8.5f, FontStyle.Bold),
                ForeColor = Color.FromArgb(100, 116, 139),
                Width = innerWidth,
                Height = 20,
                Margin = new Padding(0, 0, 0, 6)
            };
            root.Controls.Add(actionTitle);

            var actionRow = new Panel
            {
                Width = innerWidth,
                Height = 38,
                Margin = new Padding(0, 0, 0, 10)
            };
            int btnGap = 8;
            int actionW = (innerWidth - btnGap * 2) / 3;
            var restoreButton = new AntdUI.Button
            {
                Name = "PitStopRestoreBackup",
                Text = "用备份替换原文件",
                Type = AntdUI.TTypeMini.Default,
                Font = new Font("Microsoft YaHei UI", 8.8f, FontStyle.Bold),
                Radius = 6,
                DefaultBack = Color.FromArgb(255, 245, 245),
                BackHover = Color.FromArgb(254, 226, 226),
                BackActive = Color.FromArgb(254, 202, 202),
                DefaultBorderColor = Color.FromArgb(252, 165, 165),
                BorderWidth = 1f,
                ForeColor = Color.FromArgb(185, 28, 28),
                ForeHover = Color.FromArgb(153, 27, 27),
                ForeActive = Color.FromArgb(153, 27, 27),
                WaveSize = 0,
                Enabled = hasBackup && (context.RestoreBackupAsync != null || context.RestoreBackup != null),
                Bounds = new Rectangle(0, 0, actionW, 36)
            };
            var openModifiedButton = new AntdUI.Button
            {
                Name = "PitStopOpenModified",
                Text = "打开修改后文件",
                Type = AntdUI.TTypeMini.Default,
                Font = new Font("Microsoft YaHei UI", 8.8f),
                Radius = 6,
                DefaultBack = Color.FromArgb(245, 249, 255),
                BackHover = Color.FromArgb(219, 234, 254),
                BackActive = Color.FromArgb(191, 219, 254),
                DefaultBorderColor = Color.FromArgb(147, 197, 253),
                BorderWidth = 1f,
                ForeColor = Color.FromArgb(29, 78, 216),
                ForeHover = Color.FromArgb(30, 64, 175),
                ForeActive = Color.FromArgb(30, 64, 175),
                WaveSize = 0,
                Enabled = context.OpenModified != null,
                Bounds = new Rectangle(actionW + btnGap, 0, actionW, 36)
            };
            var openBothButton = new AntdUI.Button
            {
                Name = "PitStopOpenBoth",
                Text = "打开两者人工审核",
                Type = AntdUI.TTypeMini.Primary,
                Font = new Font("Microsoft YaHei UI", 8.8f, FontStyle.Bold),
                Radius = 6,
                ForeColor = Color.White,
                ForeHover = Color.White,
                ForeActive = Color.White,
                WaveSize = 0,
                Enabled = hasBackup && context.OpenBoth != null,
                Bounds = new Rectangle((actionW + btnGap) * 2, 0, innerWidth - (actionW + btnGap) * 2, 36)
            };
            actionRow.Controls.AddRange(new Control[] { restoreButton, openModifiedButton, openBothButton });
            root.Controls.Add(actionRow);

            // 6. 人工审核后有异议：一键生成调试日志区
            var disputePanel = new Panel
            {
                Name = "PitStopDisputePanel",
                Width = innerWidth,
                Height = 36,
                BackColor = Color.FromArgb(248, 250, 252),
                Margin = new Padding(0, 0, 0, 10)
            };
            disputePanel.Paint += (s, e) =>
            {
                using (var border = new Pen(Color.FromArgb(226, 232, 240)))
                    e.Graphics.DrawRectangle(border, 0, 0, disputePanel.Width - 1, disputePanel.Height - 1);
            };
            var disputeHint = new Label
            {
                Name = "PitStopDisputeHint",
                Text = "人工核对后如认为系统判定有误，可导出完整现场日志方便调试：",
                Font = new Font("Microsoft YaHei UI", 8.2f),
                ForeColor = Color.FromArgb(71, 85, 105),
                TextAlign = ContentAlignment.MiddleLeft,
                Bounds = new Rectangle(10, 4, innerWidth - 154, 28)
            };
            var disputeToggle = new AntdUI.Button
            {
                Name = "PitStopDisputeLogToggle",
                Text = "有异议 · 生成日志",
                Bounds = new Rectangle(innerWidth - 140, 4, 132, 28)
            };
            var disputeNote = new AntdUI.Input
            {
                Name = "PitStopDisputeNote",
                PlaceholderText = "可选备注：如“实际尾码正确 / 文字已转曲 / 特殊出血”",
                Bounds = new Rectangle(10, 38, innerWidth - 134, 32),
                Visible = false
            };
            var exportLogButton = new AntdUI.Button
            {
                Name = "PitStopExportDisputeLog",
                Text = "立即生成日志",
                Type = AntdUI.TTypeMini.Primary,
                Bounds = new Rectangle(innerWidth - 118, 38, 110, 32),
                Visible = false
            };
            disputePanel.Controls.AddRange(new Control[] { disputeHint, disputeToggle, disputeNote, exportLogButton });
            root.Controls.Add(disputePanel);

            // 7. 底部栏：微调目标折叠开关 + 暂不处理/知道了
            var footerRow = new Panel
            {
                Width = innerWidth,
                Height = 36,
                Margin = new Padding(0, 2, 0, 0)
            };
            var adjustToggle = new LinkLabel
            {
                Name = "PitStopToggleTargetAdjust",
                Text = "预期目标识别有误？展开手动修改 ▾",
                Font = new Font("Microsoft YaHei UI", 8.5f),
                LinkColor = Color.FromArgb(71, 85, 105),
                ActiveLinkColor = Color.FromArgb(22, 119, 255),
                AutoSize = true,
                Location = new Point(2, 9)
            };
            var dismissButton = new AntdUI.Button
            {
                Name = "PitStopDismissAlert",
                Text = "暂不处理 / 知道了",
                DialogResult = DialogResult.Cancel,
                Bounds = new Rectangle(innerWidth - 136, 1, 136, 34)
            };
            footerRow.Controls.AddRange(new Control[] { adjustToggle, dismissButton });
            root.Controls.Add(footerRow);

            // 8. 隐藏的可折叠目标微调区
            var adjustPanel = new Panel
            {
                Width = innerWidth,
                Height = 114,
                BackColor = Color.FromArgb(248, 250, 252),
                Margin = new Padding(0, 8, 0, 0),
                Visible = false
            };
            var widthInput = SizeInput("目标宽度（mm）", context.ExpectedSize?.Width);
            var heightInput = SizeInput("目标高度（mm）", context.ExpectedSize?.Height);
            widthInput.Name = "PitStopTargetWidth";
            heightInput.Name = "PitStopTargetHeight";
            widthInput.SetBounds(10, 10, 166, 34);
            heightInput.SetBounds(184, 10, 166, 34);
            var pagesInput = new AntdUI.Input
            {
                Name = "PitStopTargetPages",
                PlaceholderText = "目标页数（留空自动）",
                Text = context.ManualTargetPages?.ToString(CultureInfo.InvariantCulture) ?? ""
            };
            pagesInput.SetBounds(358, 10, 172, 34);
            var adjustError = new AntdUI.Label
            {
                Name = "PitStopSizeError",
                Text = "",
                ForeColor = Color.FromArgb(185, 28, 28),
                Visible = false,
                Bounds = new Rectangle(10, 48, innerWidth - 20, 20)
            };
            var applyButton = new AntdUI.Button
            {
                Name = "PitStopApplySize",
                Text = "更新目标并重核",
                Type = AntdUI.TTypeMini.Primary,
                Bounds = new Rectangle(innerWidth - 142, 72, 132, 34)
            };
            adjustPanel.Controls.AddRange(new Control[] { widthInput, heightInput, pagesInput, adjustError, applyButton });
            root.Controls.Add(adjustPanel);

            // 保留一个隐藏只读摘要控件兼容外部检索
            var hiddenSummary = new TextBox
            {
                Name = "PitStopSizeSummary",
                Text = context.CombinedSummary ?? "",
                Visible = false
            };
            root.Controls.Add(hiddenSummary);

            Controls.Add(root);
            CancelButton = dismissButton;

            // 用显式状态跟踪可折叠区块，避免 WinForms 窗体 Show() 前 child.Visible 恒为 false 导致窗口高度被压扁。
            bool confirmBarVisible = false;
            bool adjustPanelVisible = false;

            void AdjustWindowHeight()
            {
                int total = root.Padding.Top + root.Padding.Bottom;
                foreach (Control child in root.Controls)
                {
                    if (ReferenceEquals(child, hiddenSummary))
                        continue;
                    if (ReferenceEquals(child, confirmBar) && !confirmBarVisible)
                        continue;
                    if (ReferenceEquals(child, adjustPanel) && !adjustPanelVisible)
                        continue;

                    total += child.Height + child.Margin.Top + child.Margin.Bottom;
                }
                var workArea = Screen.FromPoint(Cursor.Position).WorkingArea;
                int nonClientH = Math.Max(32, Height - ClientSize.Height);
                int maxClientH = Math.Max(360, workArea.Height - nonClientH - 48);
                ClientSize = new Size(formWidth, Math.Min(total + 12, maxClientH));
                if (Visible)
                {
                    int clampedTop = Math.Max(workArea.Top, Math.Min(Top, workArea.Bottom - Height));
                    int clampedLeft = Math.Max(workArea.Left, Math.Min(Left, workArea.Right - Width));
                    Location = new Point(clampedLeft, clampedTop);
                }
            }

            void MarkManualReviewStarted(string openedTip)
            {
                // 打开文件供人工审核时：不关闭弹窗，但自动取消置顶退到 Acrobat 后面，绝不挡看稿；同时高亮异议日志入口。
                TopMost = false;
                disputePanel.BackColor = Color.FromArgb(239, 246, 255);
                disputeHint.ForeColor = Color.FromArgb(29, 78, 216);
                disputeHint.Text = "正在人工审核：若确认系统误报或对判定有异议，请点击生成调试日志 →";
                disputeToggle.Type = AntdUI.TTypeMini.Primary;
                disputeToggle.Ghost = true;
                UpdateStatusStrip(openedTip, Color.FromArgb(239, 246, 255), Color.FromArgb(29, 78, 216));
            }

            bool restoreBusy = false;
            bool sourceClosedNotified = false;
            _notifySourceClosedInViewer = () =>
            {
                if (restoreBusy || sourceClosedNotified || !hasBackup)
                    return;
                sourceClosedNotified = true;
                UpdateStatusStrip("已检测到 PDF 在 Acrobat 中关闭（弹窗与原稿备份已保留），现在可直接点击「用备份替换原文件」。",
                    Color.FromArgb(236, 253, 243), Color.FromArgb(21, 128, 61));
            };

            // 事件绑定
            restoreButton.Click += (_, _) =>
            {
                if (restoreBusy)
                    return;
                confirmBarVisible = true;
                confirmBar.Visible = true;
                AdjustWindowHeight();
            };
            confirmNo.Click += (_, _) =>
            {
                if (restoreBusy)
                    return;
                confirmBarVisible = false;
                confirmBar.Visible = false;
                AdjustWindowHeight();
            };
            confirmYes.Click += async (_, _) =>
            {
                if (restoreBusy)
                    return;
                restoreBusy = true;
                confirmBarVisible = false;
                confirmBar.Visible = false;
                restoreButton.Enabled = false;
                if (dupRunButton != null) dupRunButton.Enabled = false;
                if (dupPatternContinuous != null) dupPatternContinuous.Enabled = false;
                if (dupPatternAlternating != null) dupPatternAlternating.Enabled = false;
                if (dupPostKeepLocal != null) dupPostKeepLocal.Enabled = false;
                if (dupPostMoveMonitor != null) dupPostMoveMonitor.Enabled = false;
                if (dupPostCopyMonitor != null) dupPostCopyMonitor.Enabled = false;
                confirmYes.Enabled = false;
                confirmNo.Enabled = false;
                dismissButton.Enabled = false;
                UpdateStatusStrip("正在自动关闭 Acrobat 中的当前标签页并恢复原稿备份…",
                    Color.FromArgb(239, 246, 255), Color.FromArgb(29, 78, 216));
                AdjustWindowHeight();

                (bool Success, string Message) outcome;
                try
                {
                    outcome = context.RestoreBackupAsync != null
                        ? await context.RestoreBackupAsync()
                        : (context.RestoreBackup != null
                            ? context.RestoreBackup()
                            : (false, "未配置备份恢复处理器。"));
                }
                catch (Exception ex)
                {
                    outcome = (false, "替换失败：" + ex.Message);
                }

                if (IsDisposed || Disposing)
                    return;

                restoreBusy = false;
                if (outcome.Success)
                {
                    RestoredFromBackup = true;
                    DialogResult = DialogResult.Abort;
                    if (!Modal)
                        Close();
                }
                else
                {
                    restoreButton.Enabled = hasBackup && (context.RestoreBackupAsync != null || context.RestoreBackup != null);
                    if (dupRunButton != null) dupRunButton.Enabled = true;
                    if (dupPatternContinuous != null) dupPatternContinuous.Enabled = true;
                    if (dupPatternAlternating != null) dupPatternAlternating.Enabled = true;
                    if (dupPostKeepLocal != null) dupPostKeepLocal.Enabled = true;
                    if (dupPostMoveMonitor != null) dupPostMoveMonitor.Enabled = true;
                    if (dupPostCopyMonitor != null) dupPostCopyMonitor.Enabled = true;
                    confirmYes.Enabled = true;
                    confirmNo.Enabled = true;
                    dismissButton.Enabled = true;
                    UpdateStatusStrip(outcome.Message ?? "替换失败，请关闭占用程序后重试。",
                        Color.FromArgb(255, 251, 235), Color.FromArgb(180, 83, 9));
                }
            };

            if (dupRunButton != null)
            {
                void SetDupControlsEnabled(bool enabled)
                {
                    dupRunButton.Enabled = enabled;
                    if (dupPatternContinuous != null) dupPatternContinuous.Enabled = enabled;
                    if (dupPatternAlternating != null) dupPatternAlternating.Enabled = enabled;
                    if (dupPostKeepLocal != null) dupPostKeepLocal.Enabled = enabled;
                    if (dupPostMoveMonitor != null) dupPostMoveMonitor.Enabled = enabled;
                    if (dupPostCopyMonitor != null) dupPostCopyMonitor.Enabled = enabled;
                    restoreButton.Enabled = enabled && hasBackup && (context.RestoreBackupAsync != null || context.RestoreBackup != null);
                    dismissButton.Enabled = enabled;
                }

                dupRunButton.Click += async (_, _) =>
                {
                    if (restoreBusy)
                        return;
                    restoreBusy = true;
                    confirmBarVisible = false;
                    confirmBar.Visible = false;
                    SetDupControlsEnabled(false);
                    string patText = selectedDupPattern == PdfSplitService.PageCopyPattern.ContinuousRepeat
                        ? "112233 同号连出"
                        : "123123 整套循环";
                    string postText = selectedPostAction switch
                    {
                        PitStopDuplicatePostAction.MoveToMonitor => "并移至监控路径",
                        PitStopDuplicatePostAction.CopyToMonitor => "并复制到监控路径",
                        _ => "并保留在原地"
                    };
                    UpdateStatusStrip($"正在自动关闭 Acrobat 标签页，按「{patText}」补成一式{context.AutoDuplicateCopies}份{postText}…",
                        Color.FromArgb(239, 246, 255), Color.FromArgb(29, 78, 216));
                    AdjustWindowHeight();

                    (bool Success, string Message) outcome;
                    try
                    {
                        outcome = await context.DuplicateToCopiesAsync(selectedDupPattern, selectedPostAction);
                    }
                    catch (Exception ex)
                    {
                        outcome = (false, "补成一式多份失败：" + ex.Message);
                    }

                    if (IsDisposed || Disposing)
                        return;

                    restoreBusy = false;
                    if (outcome.Success)
                    {
                        DuplicatedToCopies = true;
                        DialogResult = DialogResult.Abort;
                        if (!Modal)
                            Close();
                    }
                    else
                    {
                        SetDupControlsEnabled(true);
                        UpdateStatusStrip(outcome.Message ?? "补成一式多份失败，请检查文件占用后重试。",
                            Color.FromArgb(255, 251, 235), Color.FromArgb(180, 83, 9));
                    }
                };
            }

            openModifiedButton.Click += (_, _) =>
            {
                (bool Success, string Message) outcome = context.OpenModified != null
                    ? context.OpenModified()
                    : (false, "未配置打开文件处理器。");
                if (outcome.Success)
                    MarkManualReviewStarted("已打开修改后文件（弹窗已取消置顶；若发现有误可切回点「用备份替换原文件」）。");
                else
                    UpdateStatusStrip(outcome.Message ?? "无法打开修改后文件。",
                        Color.FromArgb(255, 251, 235), Color.FromArgb(180, 83, 9));
            };

            openBothButton.Click += (_, _) =>
            {
                (bool Success, string Message) outcome = context.OpenBoth != null
                    ? context.OpenBoth()
                    : (false, "未配置打开文件处理器。");
                if (outcome.Success)
                    MarkManualReviewStarted("已同时打开【原稿备份】与【修改后文件】（弹窗已取消置顶，审完可切回替换或提交异议日志）。");
                else
                    UpdateStatusStrip(outcome.Message ?? "无法同时打开两份文件。",
                        Color.FromArgb(255, 251, 235), Color.FromArgb(180, 83, 9));
            };

            disputeToggle.Click += (_, _) =>
            {
                bool expand = !disputeNote.Visible;
                disputeNote.Visible = expand;
                exportLogButton.Visible = expand;
                disputePanel.Height = expand ? 78 : 36;
                if (expand)
                    disputeNote.Focus();
                AdjustWindowHeight();
            };

            exportLogButton.Click += (_, _) =>
            {
                if (context.ExportDisputeLog == null)
                    return;
                var outcome = context.ExportDisputeLog(disputeNote.Text?.Trim());
                if (outcome.Success)
                {
                    exportedLogPath = outcome.LogPath;
                    string file = Path.GetFileName(exportedLogPath ?? "");
                    UpdateStatusStrip($"已生成异议调试日志：{file}",
                        Color.FromArgb(236, 253, 243), Color.FromArgb(21, 128, 61), showOpenLogDir: true);
                }
                else
                {
                    UpdateStatusStrip(outcome.Message ?? "生成调试日志失败。",
                        Color.FromArgb(254, 242, 242), Color.FromArgb(185, 28, 28));
                }
            };

            openLogDirButton.Click += (_, _) =>
            {
                if (!string.IsNullOrEmpty(exportedLogPath))
                    context.OpenLogFolder?.Invoke(exportedLogPath);
            };

            adjustToggle.LinkClicked += (_, _) =>
            {
                adjustPanelVisible = !adjustPanelVisible;
                adjustPanel.Visible = adjustPanelVisible;
                adjustToggle.Text = adjustPanelVisible
                    ? "预期目标识别有误？收起手动修改 ▴"
                    : "预期目标识别有误？展开手动修改 ▾";
                AdjustWindowHeight();
            };

            widthInput.TextChanged += (_, _) => adjustError.Visible = false;
            heightInput.TextChanged += (_, _) => adjustError.Visible = false;
            pagesInput.TextChanged += (_, _) => adjustError.Visible = false;

            applyButton.Click += (_, _) =>
            {
                if (!TryReadTargetInputs(widthInput, heightInput, pagesInput, adjustError, out var target, out var pageCount))
                    return;
                Target = target;
                TargetPages = pageCount;
                DialogResult = DialogResult.OK;
                if (!Modal)
                    Close();
            };

            dismissButton.Click += (_, _) =>
            {
                DialogResult = DialogResult.Cancel;
                if (!Modal)
                    Close();
            };

            AdjustWindowHeight();
            Load += (_, _) => AdjustWindowHeight();
            Shown += (_, _) => AdjustWindowHeight();
        }

        private static Panel CreateCheckRowCard(PitStopCheckItemResult item, int width)
        {
            Color bg = item.Matches == false
                ? Color.FromArgb(255, 245, 245)
                : item.Matches == true
                    ? Color.FromArgb(246, 254, 249)
                    : Color.FromArgb(248, 250, 252);
            Color borderColor = item.Matches == false
                ? Color.FromArgb(254, 202, 202)
                : item.Matches == true
                    ? Color.FromArgb(187, 247, 208)
                    : Color.FromArgb(226, 232, 240);
            Color badgeBg = item.Matches == false
                ? Color.FromArgb(254, 226, 226)
                : item.Matches == true
                    ? Color.FromArgb(220, 252, 231)
                    : Color.FromArgb(241, 245, 249);
            Color badgeFg = item.Matches == false
                ? Color.FromArgb(185, 28, 28)
                : item.Matches == true
                    ? Color.FromArgb(21, 128, 61)
                    : Color.FromArgb(71, 85, 105);

            var detailFont = new Font("Microsoft YaHei UI", 8.5f);
            int nameWidth = 84;
            int badgeWidth = 82;
            int detailWidth = width - nameWidth - badgeWidth - 30;
            string detailText = item.Detail ?? "";
            int measuredH = TextRenderer.MeasureText(detailText, detailFont,
                new Size(detailWidth, 200), TextFormatFlags.WordBreak).Height;
            int rowHeight = Math.Max(42, measuredH + 18);

            var row = new Panel
            {
                Width = width,
                Height = rowHeight,
                BackColor = bg,
                Margin = new Padding(0, 0, 0, 8)
            };
            row.Paint += (s, e) =>
            {
                using (var pen = new Pen(borderColor))
                    e.Graphics.DrawRectangle(pen, 0, 0, row.Width - 1, row.Height - 1);
            };

            var nameLabel = new Label
            {
                Text = item.Name ?? "",
                Font = new Font("Microsoft YaHei UI", 9f, FontStyle.Bold),
                ForeColor = Color.FromArgb(51, 65, 85),
                BackColor = Color.Transparent,
                TextAlign = ContentAlignment.MiddleLeft,
                Bounds = new Rectangle(10, 6, nameWidth, rowHeight - 12)
            };
            var detailLabel = new Label
            {
                Text = detailText,
                Font = detailFont,
                ForeColor = item.Matches == false ? Color.FromArgb(153, 27, 27) : Color.FromArgb(51, 65, 85),
                BackColor = Color.Transparent,
                TextAlign = ContentAlignment.MiddleLeft,
                Bounds = new Rectangle(10 + nameWidth + 4, 6, detailWidth, rowHeight - 12)
            };
            var badgeLabel = new Label
            {
                Text = item.Badge ?? "",
                Font = new Font("Microsoft YaHei UI", 8f, FontStyle.Bold),
                BackColor = badgeBg,
                ForeColor = badgeFg,
                TextAlign = ContentAlignment.MiddleCenter,
                Bounds = new Rectangle(width - badgeWidth - 10, (rowHeight - 22) / 2, badgeWidth, 22)
            };

            row.Controls.AddRange(new Control[] { nameLabel, detailLabel, badgeLabel });
            return row;
        }

        private static bool TryReadTargetInputs(AntdUI.Input width, AntdUI.Input height, AntdUI.Input pages,
            AntdUI.Label errorLabel, out SizeF? target, out int? pageCount)
        {
            target = null;
            pageCount = null;

            if (!string.IsNullOrWhiteSpace(width.Text) || !string.IsNullOrWhiteSpace(height.Text))
            {
                if (!PitStopFinishedSizeService.TryParseTarget(width.Text, height.Text, out SizeF size))
                {
                    errorLabel.Text = "请输入有效的宽度和高度（单位 mm）。";
                    errorLabel.Visible = true;
                    width.Focus();
                    return false;
                }
                target = size;
            }

            if (!string.IsNullOrWhiteSpace(pages.Text))
            {
                if (!int.TryParse(pages.Text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int count) || count <= 0)
                {
                    errorLabel.Text = "目标页数须为正整数，也可以留空按号数和份数核对。";
                    errorLabel.Visible = true;
                    pages.Focus();
                    return false;
                }
                pageCount = count;
            }

            return true;
        }

        private static string ShortCodeTail(string code, string fallback)
        {
            if (string.IsNullOrWhiteSpace(code))
                return fallback;
            string trimmed = code.Trim();
            return trimmed.Length <= 8 ? trimmed : "…" + trimmed.Substring(trimmed.Length - 6);
        }

        private static AntdUI.Input SizeInput(string placeholder, float? value) => new AntdUI.Input
        {
            PlaceholderText = placeholder,
            Text = value?.ToString("0.###", CultureInfo.InvariantCulture) ?? ""
        };
    }
}
