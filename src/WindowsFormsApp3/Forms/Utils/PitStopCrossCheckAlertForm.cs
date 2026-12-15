using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using WindowsFormsApp3.Models;

namespace WindowsFormsApp3.Forms.Utils
{
    internal enum PitStopCrossCheckAlertOutcome
    {
        Dismissed = 0,
        ConfirmedManually = 1,
        PickRegions = 2
    }

    internal sealed class PitStopCrossCheckAlertContext
    {
        public string Title { get; set; }
        public string Banner { get; set; }
        public string FileName { get; set; }
        public PitStopPoStatus EffectiveStatus { get; set; } = PitStopPoStatus.NeedsReview;
        public bool TriggeredBySendToMonitor { get; set; }
        public IReadOnlyList<PitStopInfoFieldCheckResult> Items { get; set; } = Array.Empty<PitStopInfoFieldCheckResult>();
    }

    /// <summary>
    /// 固定信息（PO / 客户订单号、生产日期、批号）待核对或冲突时的醒目提醒弹窗。
    /// 沿用异常审核弹窗的卡片式排版，支持一键直达「框选两区核对」或「我已核对无误，确认放行」。
    /// </summary>
    internal sealed class PitStopCrossCheckAlertForm : Form
    {
        public PitStopCrossCheckAlertOutcome Outcome { get; private set; } = PitStopCrossCheckAlertOutcome.Dismissed;

        public PitStopCrossCheckAlertForm(PitStopCrossCheckAlertContext context)
        {
            if (context == null)
                throw new ArgumentNullException(nameof(context));

            bool isMismatch = context.EffectiveStatus == PitStopPoStatus.Mismatch;
            Text = string.IsNullOrWhiteSpace(context.Title)
                ? (isMismatch ? "PitStop 固定信息核对提醒 - 存在冲突" : "PitStop 固定信息核对提醒 - 待核对")
                : context.Title;
            StartPosition = FormStartPosition.CenterScreen;
            AutoScaleMode = AutoScaleMode.Dpi;
            AutoScaleDimensions = new SizeF(96F, 96F);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = MinimizeBox = false;
            TopMost = true;
            BackColor = Color.White;

            const int formWidth = 608;
            const int innerWidth = 572;
            var root = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                FlowDirection = FlowDirection.TopDown,
                WrapContents = false,
                AutoScroll = true,
                Padding = new Padding(14, 12, 14, 12),
                BackColor = Color.White
            };

            // 1. 顶部红/琥珀提示横幅（自动按文字折行高度撑开，避免长标题被截断成省略号）
            Color bannerBack = isMismatch ? Color.FromArgb(254, 242, 242) : Color.FromArgb(255, 251, 235);
            Color bannerBorder = isMismatch ? Color.FromArgb(254, 202, 202) : Color.FromArgb(253, 230, 138);
            Color bannerStripe = isMismatch ? Color.FromArgb(220, 38, 38) : Color.FromArgb(217, 119, 6);
            Color bannerMainFore = isMismatch ? Color.FromArgb(185, 28, 28) : Color.FromArgb(146, 64, 14);
            Color bannerSubFore = isMismatch ? Color.FromArgb(127, 29, 29) : Color.FromArgb(120, 53, 15);

            string bannerText = string.IsNullOrWhiteSpace(context.Banner)
                ? (isMismatch
                    ? "检测到固定信息与客户说明不一致，请先确认后再继续！"
                    : "检测到固定信息待核对（正文转曲/空白或需框选区分），请确认！")
                : context.Banner;
            var bannerMainFont = new Font("Microsoft YaHei UI", 9.4f, FontStyle.Bold);
            var bannerSubFont = new Font("Microsoft YaHei UI", 8.5f, FontStyle.Regular);
            int bannerTextWidth = innerWidth - 24;
            int bannerMainH = Math.Max(22, TextRenderer.MeasureText(
                bannerText, bannerMainFont, new Size(bannerTextWidth, 120), TextFormatFlags.WordBreak).Height + 2);
            int bannerSubTop = 8 + bannerMainH + 3;
            int bannerPanelH = bannerSubTop + 22 + 6;

            var bannerPanel = new Panel
            {
                Name = "PitStopCrossCheckBanner",
                Width = innerWidth,
                Height = bannerPanelH,
                BackColor = bannerBack,
                Margin = new Padding(0, 0, 0, 10)
            };
            bannerPanel.Paint += (s, e) =>
            {
                using (var border = new Pen(bannerBorder))
                    e.Graphics.DrawRectangle(border, 0, 0, bannerPanel.Width - 1, bannerPanel.Height - 1);
                using (var stripe = new SolidBrush(bannerStripe))
                    e.Graphics.FillRectangle(stripe, 0, 0, 4, bannerPanel.Height);
            };
            var bannerMain = new Label
            {
                Text = bannerText,
                Font = bannerMainFont,
                ForeColor = bannerMainFore,
                BackColor = Color.Transparent,
                Bounds = new Rectangle(12, 8, bannerTextWidth, bannerMainH)
            };
            var bannerSub = new Label
            {
                Text = "文件：" + (string.IsNullOrWhiteSpace(context.FileName) ? "当前文档" : Path.GetFileName(context.FileName)),
                Font = bannerSubFont,
                ForeColor = bannerSubFore,
                BackColor = Color.Transparent,
                Bounds = new Rectangle(12, bannerSubTop, bannerTextWidth, 20),
                AutoEllipsis = true
            };
            bannerPanel.Controls.AddRange(new Control[] { bannerMain, bannerSub });
            root.Controls.Add(bannerPanel);

            // 2. 逐项对比卡片（PO / 客户订单号、生产日期、批号）
            var items = context.Items ?? Array.Empty<PitStopInfoFieldCheckResult>();
            foreach (var item in items)
            {
                root.Controls.Add(CreateFieldCard(item, innerWidth));
            }

            // 3. 说明提示条（按实际折行高度计算，避免高 DPI 下文字上下裁切）
            string tipText = context.TriggeredBySendToMonitor
                ? "点击「我已核对无误，确认放行」将解除拦截并放行后续送监控；也可先点「框选两区核对」重新圈选对比。"
                : "若确认为正文转曲/原稿不印该项且你已目视核对无误，可点「我已核对无误，确认放行」；若未分清区域可点「框选两区核对」。";
            var tipFont = new Font("Microsoft YaHei UI", 8.2f);
            int tipTextH = Math.Max(34, TextRenderer.MeasureText(
                tipText, tipFont, new Size(innerWidth - 20, 120), TextFormatFlags.WordBreak).Height + 6);
            var tipPanel = new Panel
            {
                Width = innerWidth,
                Height = tipTextH + 12,
                BackColor = Color.FromArgb(241, 245, 249),
                Margin = new Padding(0, 2, 0, 12)
            };
            var tipLabel = new Label
            {
                Text = tipText,
                Font = tipFont,
                ForeColor = Color.FromArgb(71, 85, 105),
                BackColor = Color.Transparent,
                TextAlign = ContentAlignment.MiddleLeft,
                Bounds = new Rectangle(10, 6, innerWidth - 20, tipTextH)
            };
            tipPanel.Controls.Add(tipLabel);
            root.Controls.Add(tipPanel);

            // 4. 底部操作按钮行
            var actionRow = new Panel
            {
                Width = innerWidth,
                Height = 36,
                Margin = new Padding(0, 0, 0, 0)
            };

            var pickRegionsButton = new AntdUI.Button
            {
                Name = "PitStopCrossCheckPickRegions",
                Text = "框选两区核对",
                Type = AntdUI.TTypeMini.Primary,
                Font = new Font("Microsoft YaHei UI", 8.8f, FontStyle.Bold),
                Radius = 6,
                ForeColor = Color.White,
                ForeHover = Color.White,
                ForeActive = Color.White,
                WaveSize = 0,
                Bounds = new Rectangle(0, 0, 124, 34)
            };

            var confirmManualButton = new AntdUI.Button
            {
                Name = "PitStopCrossCheckConfirmManual",
                Text = isMismatch ? "确认以此稿继续（已复核）" : "我已核对无误，确认放行",
                Type = AntdUI.TTypeMini.Success,
                Font = new Font("Microsoft YaHei UI", 8.8f, FontStyle.Bold),
                Radius = 6,
                BackColor = Color.FromArgb(21, 128, 61),
                BackHover = Color.FromArgb(22, 101, 52),
                BackActive = Color.FromArgb(20, 83, 45),
                ForeColor = Color.White,
                ForeHover = Color.White,
                ForeActive = Color.White,
                BorderWidth = 0f,
                WaveSize = 0,
                Bounds = new Rectangle(134, 0, 196, 34)
            };

            var dismissButton = new AntdUI.Button
            {
                Name = "PitStopCrossCheckDismiss",
                Text = "暂不处理",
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
                Bounds = new Rectangle(innerWidth - 96, 0, 96, 34)
            };

            pickRegionsButton.Click += (_, _) =>
            {
                Outcome = PitStopCrossCheckAlertOutcome.PickRegions;
                Close();
            };
            confirmManualButton.Click += (_, _) =>
            {
                Outcome = PitStopCrossCheckAlertOutcome.ConfirmedManually;
                Close();
            };
            dismissButton.Click += (_, _) =>
            {
                Outcome = PitStopCrossCheckAlertOutcome.Dismissed;
                Close();
            };

            actionRow.Controls.AddRange(new Control[] { pickRegionsButton, confirmManualButton, dismissButton });
            root.Controls.Add(actionRow);
            Controls.Add(root);
            CancelButton = dismissButton;

            void AdjustWindowHeight()
            {
                // 注意：WinForms 在 Form.Show() 之前子控件 c.Visible 恒为 false，
                // 不可用 c.Visible 过滤，否则窗口高度会被压扁到最小值导致内容与底部按钮被截断。
                int contentH = root.Padding.Top + root.Padding.Bottom;
                int contentW = root.Padding.Left + root.Padding.Right;
                foreach (Control c in root.Controls)
                {
                    contentH += c.Height + c.Margin.Top + c.Margin.Bottom;
                    int requiredW = root.Padding.Left + root.Padding.Right + c.Width + c.Margin.Left + c.Margin.Right;
                    if (requiredW > contentW)
                        contentW = requiredW;
                }
                var workArea = Screen.FromPoint(Cursor.Position).WorkingArea;
                int nonClientH = Math.Max(32, Height - ClientSize.Height);
                int maxClientH = Math.Max(360, workArea.Height - nonClientH - 48);
                int targetW = Math.Max(formWidth, contentW + 8);
                int targetH = Math.Min(maxClientH, Math.Max(220, contentH + 12));
                ClientSize = new Size(targetW, targetH);
                if (Visible)
                {
                    int clampedTop = Math.Max(workArea.Top, Math.Min(Top, workArea.Bottom - Height));
                    int clampedLeft = Math.Max(workArea.Left, Math.Min(Left, workArea.Right - Width));
                    Location = new Point(clampedLeft, clampedTop);
                }
            }

            AdjustWindowHeight();
            // Load 阶段在系统完成 DPI 缩放后再复算一次高度，确保 125%/150% 高分屏也不出现截断与多余滚动条。
            Load += (_, _) => AdjustWindowHeight();
        }

        private static Panel CreateFieldCard(PitStopInfoFieldCheckResult item, int width)
        {
            Color cardBack;
            Color cardBorder;
            Color pillBack;
            Color pillFore;
            string pillText;

            switch (item.Status)
            {
                case PitStopPoStatus.Consistent:
                    cardBack = Color.FromArgb(240, 253, 244);
                    cardBorder = Color.FromArgb(187, 247, 208);
                    pillBack = Color.FromArgb(220, 252, 231);
                    pillFore = Color.FromArgb(21, 128, 61);
                    pillText = "一致";
                    break;
                case PitStopPoStatus.Mismatch:
                    cardBack = Color.FromArgb(254, 242, 242);
                    cardBorder = Color.FromArgb(254, 202, 202);
                    pillBack = Color.FromArgb(254, 226, 226);
                    pillFore = Color.FromArgb(185, 28, 28);
                    pillText = "冲突";
                    break;
                case PitStopPoStatus.SingleSideOnly:
                    cardBack = Color.FromArgb(255, 251, 235);
                    cardBorder = Color.FromArgb(253, 230, 138);
                    pillBack = Color.FromArgb(254, 243, 199);
                    pillFore = Color.FromArgb(180, 83, 9);
                    pillText = item.BodyValues?.Count > 0 ? "仅正文" : "仅说明区";
                    break;
                default:
                    cardBack = Color.FromArgb(255, 251, 235);
                    cardBorder = Color.FromArgb(253, 230, 138);
                    pillBack = Color.FromArgb(254, 243, 199);
                    pillFore = Color.FromArgb(180, 83, 9);
                    pillText = "待核对";
                    break;
            }

            string bodyVal = item.BodyValues != null && item.BodyValues.Count > 0
                ? string.Join(" / ", item.BodyValues)
                : (item.Status == PitStopPoStatus.NeedsReview ? "待区分" : "未读到（已转曲/空）");
            string instVal = item.InstructionValues != null && item.InstructionValues.Count > 0
                ? string.Join(" / ", item.InstructionValues)
                : "未读到";
            string detailText = $"正文：{bodyVal}   说明：{instVal}";

            var detailFont = new Font("Microsoft YaHei UI", 8.5f);
            int textW = width - 196;
            int measuredH = TextRenderer.MeasureText(detailText, detailFont, new Size(textW, 180),
                TextFormatFlags.WordBreak).Height;
            int cardH = Math.Max(46, measuredH + 18);

            var card = new Panel
            {
                Width = width,
                Height = cardH,
                BackColor = cardBack,
                Margin = new Padding(0, 0, 0, 8)
            };
            card.Paint += (s, e) =>
            {
                using (var border = new Pen(cardBorder))
                    e.Graphics.DrawRectangle(border, 0, 0, card.Width - 1, card.Height - 1);
            };

            var nameLabel = new Label
            {
                Text = FormatDisplayFieldName(item.FieldName),
                Font = new Font("Microsoft YaHei UI", 8.8f, FontStyle.Bold),
                ForeColor = Color.FromArgb(30, 41, 59),
                BackColor = Color.Transparent,
                TextAlign = ContentAlignment.MiddleLeft,
                Bounds = new Rectangle(12, 4, 88, cardH - 8)
            };

            var detailLabel = new Label
            {
                Text = detailText,
                Font = detailFont,
                ForeColor = Color.FromArgb(51, 65, 85),
                BackColor = Color.Transparent,
                TextAlign = ContentAlignment.MiddleLeft,
                Bounds = new Rectangle(102, 4, textW, cardH - 8)
            };

            var pillLabel = new Label
            {
                Text = pillText,
                Font = new Font("Microsoft YaHei UI", 8.2f, FontStyle.Bold),
                BackColor = pillBack,
                ForeColor = pillFore,
                TextAlign = ContentAlignment.MiddleCenter,
                Bounds = new Rectangle(width - 88, (cardH - 24) / 2, 76, 24)
            };

            card.Controls.AddRange(new Control[] { nameLabel, detailLabel, pillLabel });
            return card;
        }

        private static string FormatDisplayFieldName(string fieldName) => fieldName switch
        {
            "PO" => "PO / 订单号",
            _ => fieldName ?? "固定信息"
        };
    }
}
