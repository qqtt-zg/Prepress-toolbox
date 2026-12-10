using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;
using WindowsFormsApp3.Models;

namespace WindowsFormsApp3.Forms.Utils
{
    /// <summary>「按首码确认放行」弹窗的输入上下文。</summary>
    internal sealed class PitStopQuickReleaseRequest
    {
        public IReadOnlyList<PitStopSerialCounter> Bases { get; set; }
        /// <summary>可选的候选项显示名称（与 Bases 一一对应，如「说明区」与「正文实印」二选一）。</summary>
        public IReadOnlyList<string> BaseLabels { get; set; }
        public string ActiveOutputPrefix { get; set; }
        public int CopiesPerNumber { get; set; } = 1;
        public int? OrderQuantity { get; set; }
        public string Variable { get; set; }
        public int StartPage { get; set; } = 1;
        public string Reason { get; set; }
    }

    /// <summary>
    /// 按首码确认放行弹窗：仅锁定首码，由操作员确认/输入最终放行数量，实时推算新止码与验收页数。
    /// </summary>
    internal sealed class PitStopQuickReleaseForm : Form
    {
        private readonly IReadOnlyList<PitStopSerialCounter> _bases;
        private readonly string _outputPrefix;
        private readonly int _copiesPerNumber;
        private readonly string _variable;
        private readonly int _startPage;

        private readonly Label _firstCodeValue;
        private readonly AntdUI.Select _segmentSelect;
        private readonly AntdUI.Input _countInput;
        private readonly Label _lastCodeValue;
        private readonly Label _pagesValue;
        private readonly Label _templateValue;
        private readonly Label _carryHint;
        private readonly Label _errorLabel;
        private readonly AntdUI.Button _confirmButton;
        private readonly List<Font> _ownedFonts = new List<Font>();

        public PitStopSerialCounter ReleasedCounter { get; private set; }

        private Font TrackFont(Font font)
        {
            _ownedFonts.Add(font);
            return font;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                foreach (var font in _ownedFonts)
                    font.Dispose();
                _ownedFonts.Clear();
            }
            base.Dispose(disposing);
        }

        public PitStopQuickReleaseForm(PitStopQuickReleaseRequest request)
        {
            if (request == null || request.Bases == null || request.Bases.Count == 0)
                throw new ArgumentException("放行基线不能为空。", nameof(request));

            _bases = request.Bases;
            _outputPrefix = request.ActiveOutputPrefix ?? "";
            _copiesPerNumber = Math.Max(1, request.CopiesPerNumber);
            _variable = request.Variable ?? "%Page Number%";
            _startPage = Math.Max(1, request.StartPage);

            Name = nameof(PitStopQuickReleaseForm);
            Text = "按首码确认放行";
            StartPosition = FormStartPosition.CenterParent;
            AutoScaleMode = AutoScaleMode.Dpi;
            AutoScaleDimensions = new SizeF(96F, 96F);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            TopMost = true;
            BackColor = Color.FromArgb(248, 250, 252);

            bool hasMultipleBases = _bases.Count > 1;
            bool hasDistinctFirstCodes = hasMultipleBases &&
                _bases.Select(b => b.FirstCode).Distinct(StringComparer.OrdinalIgnoreCase).Count() > 1;
            const int formW = 420;
            const int pad = 16;
            const int innerW = formW - pad * 2;
            int y = 14;

            // 原因提示（长提示自动折行完整展示，避免截断关键生产歧义信息）
            if (!string.IsNullOrWhiteSpace(request.Reason))
            {
                var reasonFont = TrackFont(new Font("Microsoft YaHei UI", 8.5f));
                int textW = innerW - 16;
                var measured = TextRenderer.MeasureText(request.Reason, reasonFont, new Size(textW, 0),
                    TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl);
                int labelH = Math.Max(18, Math.Min(54, measured.Height + 2));
                int bannerH = labelH + 10;

                var reasonBanner = new Panel
                {
                    Bounds = new Rectangle(pad, y, innerW, bannerH),
                    BackColor = Color.FromArgb(255, 251, 235)
                };
                reasonBanner.Paint += (s, e) =>
                {
                    using (var pen = new Pen(Color.FromArgb(252, 211, 77)))
                        e.Graphics.DrawRectangle(pen, 0, 0, reasonBanner.Width - 1, reasonBanner.Height - 1);
                };
                var reasonLabel = new Label
                {
                    Name = "PitStopReleaseReason",
                    Text = request.Reason,
                    Font = reasonFont,
                    ForeColor = Color.FromArgb(146, 64, 14),
                    Bounds = new Rectangle(8, 5, textW, labelH)
                };
                reasonBanner.Controls.Add(reasonLabel);
                Controls.Add(reasonBanner);
                y += bannerH + 8;
            }

            // 首码展示卡片
            var firstCard = new Panel
            {
                Bounds = new Rectangle(pad, y, innerW, hasMultipleBases ? 92 : 52),
                BackColor = Color.White
            };
            firstCard.Paint += (s, e) =>
            {
                using (var pen = new Pen(Color.FromArgb(226, 232, 240)))
                    e.Graphics.DrawRectangle(pen, 0, 0, firstCard.Width - 1, firstCard.Height - 1);
            };
            firstCard.Controls.Add(new Label
            {
                Text = hasDistinctFirstCodes
                    ? "确认首码（请在下拉框选择以说明区或正文为准）"
                    : "锁定首码（按此首码递增生成）",
                Font = TrackFont(new Font("Microsoft YaHei UI", 8f, FontStyle.Bold)),
                ForeColor = Color.FromArgb(100, 116, 139),
                Bounds = new Rectangle(10, 6, innerW - 20, 16)
            });
            _firstCodeValue = new Label
            {
                Name = "PitStopReleaseFirstCode",
                Font = TrackFont(new Font("Consolas", 10.5f, FontStyle.Bold)),
                ForeColor = Color.FromArgb(15, 23, 42),
                Bounds = new Rectangle(10, 24, innerW - 20, 22),
                AutoEllipsis = true
            };
            firstCard.Controls.Add(_firstCodeValue);

            if (hasMultipleBases)
            {
                int labelW = hasDistinctFirstCodes ? 58 : 48;
                firstCard.Controls.Add(new Label
                {
                    Text = hasDistinctFirstCodes ? "采用首码" : "变化位",
                    Font = TrackFont(new Font("Microsoft YaHei UI", 8.5f)),
                    ForeColor = Color.FromArgb(71, 85, 105),
                    Bounds = new Rectangle(10, 56, labelW, 24),
                    TextAlign = ContentAlignment.MiddleLeft
                });
                _segmentSelect = new AntdUI.Select
                {
                    Name = "PitStopReleaseSegment",
                    Bounds = new Rectangle(14 + labelW, 52, innerW - 24 - labelW, 30)
                };
                for (int i = 0; i < _bases.Count; i++)
                {
                    var item = _bases[i];
                    string customLabel = request.BaseLabels != null && i < request.BaseLabels.Count
                        ? request.BaseLabels[i]
                        : null;
                    if (!string.IsNullOrWhiteSpace(customLabel))
                    {
                        _segmentSelect.Items.Add(customLabel);
                    }
                    else
                    {
                        string highlighted = $"{_outputPrefix}{item.Prefix}[{item.Start.ToString(CultureInfo.InvariantCulture).PadLeft(item.Width, '0')}]{item.Suffix}";
                        _segmentSelect.Items.Add($"{item.Width} 位 · {highlighted}");
                    }
                }
                _segmentSelect.SelectedIndex = 0;
                _segmentSelect.SelectedIndexChanged += (_, _) => UpdatePreview();
                firstCard.Controls.Add(_segmentSelect);
            }

            Controls.Add(firstCard);
            y += firstCard.Height + 12;

            // 放行数量输入区
            string countTitle = _copiesPerNumber > 1
                ? $"放行号数（已识别一式{_copiesPerNumber}份，每号印 {_copiesPerNumber} 张）"
                : "放行数量（个 / 张）";
            Controls.Add(new Label
            {
                Text = countTitle,
                Font = TrackFont(new Font("Microsoft YaHei UI", 8.5f, FontStyle.Bold)),
                ForeColor = Color.FromArgb(15, 23, 42),
                Bounds = new Rectangle(pad, y, innerW, 18)
            });
            y += 22;

            int defaultCount = ResolveDefaultCount(_bases[0], request.OrderQuantity, _copiesPerNumber, out string countHintText);
            _countInput = new AntdUI.Input
            {
                Name = "PitStopReleaseCountInput",
                Bounds = new Rectangle(pad, y, 150, 32),
                Font = TrackFont(new Font("Consolas", 10.5f, FontStyle.Bold)),
                Text = defaultCount > 0 ? defaultCount.ToString(CultureInfo.InvariantCulture) : "",
                PlaceholderText = "输入正整数"
            };
            Controls.Add(_countInput);

            var hintLabel = new Label
            {
                Text = countHintText,
                Font = TrackFont(new Font("Microsoft YaHei UI", 8f)),
                ForeColor = Color.FromArgb(100, 116, 139),
                Bounds = new Rectangle(pad + 160, y, innerW - 160, 32),
                TextAlign = ContentAlignment.MiddleLeft
            };
            Controls.Add(hintLabel);
            y += 38;

            _errorLabel = new Label
            {
                Name = "PitStopReleaseError",
                Font = TrackFont(new Font("Microsoft YaHei UI", 8f)),
                ForeColor = Color.FromArgb(185, 28, 28),
                Bounds = new Rectangle(pad, y, innerW, 16),
                Visible = false
            };
            Controls.Add(_errorLabel);
            y += 18;

            // 实时推算预览卡片
            var previewCard = new Panel
            {
                Bounds = new Rectangle(pad, y, innerW, 88),
                BackColor = Color.FromArgb(240, 253, 244)
            };
            previewCard.Paint += (s, e) =>
            {
                using (var pen = new Pen(Color.FromArgb(134, 239, 172)))
                    e.Graphics.DrawRectangle(pen, 0, 0, previewCard.Width - 1, previewCard.Height - 1);
            };
            previewCard.Controls.Add(new Label
            {
                Text = "放行后推算结果",
                Font = TrackFont(new Font("Microsoft YaHei UI", 8f, FontStyle.Bold)),
                ForeColor = Color.FromArgb(21, 128, 61),
                Bounds = new Rectangle(10, 6, 140, 16)
            });
            _pagesValue = new Label
            {
                Name = "PitStopReleasePagesPreview",
                Font = TrackFont(new Font("Microsoft YaHei UI", 8f, FontStyle.Bold)),
                ForeColor = Color.FromArgb(21, 128, 61),
                Bounds = new Rectangle(150, 6, innerW - 160, 16),
                TextAlign = ContentAlignment.MiddleRight
            };
            previewCard.Controls.Add(_pagesValue);

            _lastCodeValue = new Label
            {
                Name = "PitStopReleaseLastCode",
                Font = TrackFont(new Font("Consolas", 10f, FontStyle.Bold)),
                ForeColor = Color.FromArgb(15, 23, 42),
                Bounds = new Rectangle(10, 25, innerW - 20, 20),
                AutoEllipsis = true
            };
            previewCard.Controls.Add(_lastCodeValue);

            _templateValue = new Label
            {
                Name = "PitStopReleaseTemplate",
                Font = TrackFont(new Font("Consolas", 8f)),
                ForeColor = Color.FromArgb(71, 85, 105),
                Bounds = new Rectangle(10, 46, innerW - 20, 16),
                AutoEllipsis = true
            };
            previewCard.Controls.Add(_templateValue);

            _carryHint = new Label
            {
                Name = "PitStopReleaseCarryHint",
                Font = TrackFont(new Font("Microsoft YaHei UI", 8f)),
                ForeColor = Color.FromArgb(180, 83, 9),
                Bounds = new Rectangle(10, 65, innerW - 20, 16),
                Visible = false
            };
            previewCard.Controls.Add(_carryHint);

            Controls.Add(previewCard);
            y += previewCard.Height + 14;

            // 底部按钮行
            var cancelButton = new AntdUI.Button
            {
                Name = "PitStopReleaseCancel",
                Text = "取消",
                Bounds = new Rectangle(formW - pad - 186, y, 86, 32),
                DialogResult = DialogResult.Cancel
            };
            _confirmButton = new AntdUI.Button
            {
                Name = "PitStopReleaseConfirm",
                Text = "确认放行",
                Type = AntdUI.TTypeMini.Primary,
                Bounds = new Rectangle(formW - pad - 92, y, 92, 32)
            };
            Controls.Add(cancelButton);
            Controls.Add(_confirmButton);
            y += 44;

            ClientSize = new Size(formW, y);
            AcceptButton = _confirmButton;
            CancelButton = cancelButton;

            _countInput.TextChanged += (_, _) => UpdatePreview();
            _confirmButton.Click += (_, _) => ConfirmAndClose();
            Shown += (_, _) =>
            {
                _countInput.Focus();
                _countInput.SelectAll();
            };

            UpdatePreview();
        }

        private PitStopSerialCounter SelectedBase
        {
            get
            {
                int idx = _segmentSelect?.SelectedIndex ?? 0;
                return idx >= 0 && idx < _bases.Count ? _bases[idx] : _bases[0];
            }
        }

        internal static int ResolveDefaultCount(PitStopSerialCounter baseCounter, int? orderQuantity,
            int copiesPerNumber, out string hint)
        {
            int copies = Math.Max(1, copiesPerNumber);
            if (orderQuantity.HasValue && orderQuantity.Value > 0)
            {
                if (copies > 1 && orderQuantity.Value % copies == 0)
                {
                    int codes = orderQuantity.Value / copies;
                    hint = $"已按文件名 {orderQuantity.Value} ÷ {copies} 份填入，可直接回车";
                    return codes;
                }
                hint = $"已默认填入文件名订单数量 {orderQuantity.Value}，可直接回车";
                return orderQuantity.Value;
            }

            if (baseCounter != null && baseCounter.Count > 1 && baseCounter.Count <= 100000)
            {
                hint = $"已填入原稿计算号数 {baseCounter.Count}，可按合同修改";
                return (int)baseCounter.Count;
            }

            hint = "请输入合同确认的放行数量（1~100000）";
            return 1;
        }

        private bool TryBuildCandidate(out PitStopSerialCounter counter, out string error)
        {
            counter = null;
            error = null;
            string raw = (_countInput.Text ?? "").Trim();
            if (!long.TryParse(raw, NumberStyles.None, CultureInfo.InvariantCulture, out long count) ||
                count < 1 || count > 100000)
            {
                error = "请输入 1 到 100000 之间的正整数。";
                return false;
            }

            var selected = SelectedBase;
            counter = selected.WithCount(count);
            return true;
        }

        private void UpdatePreview()
        {
            var selected = SelectedBase;
            _firstCodeValue.Text = _outputPrefix + selected.FirstCode;

            if (!TryBuildCandidate(out var candidate, out string error))
            {
                _errorLabel.Text = error;
                _errorLabel.Visible = true;
                _lastCodeValue.Text = "止码：—";
                _pagesValue.Text = "";
                _templateValue.Text = "";
                _carryHint.Visible = false;
                _confirmButton.Enabled = false;
                return;
            }

            _errorLabel.Visible = false;
            _confirmButton.Enabled = true;

            var withPrefix = string.IsNullOrEmpty(_outputPrefix)
                ? candidate
                : new PitStopSerialCounter(_outputPrefix + candidate.Prefix, candidate.Suffix,
                    candidate.Width, candidate.Start, candidate.End, candidate.IsUnpadded);

            _lastCodeValue.Text = "止码：" + withPrefix.LastCode;
            long totalPages = candidate.Count * _copiesPerNumber;
            _pagesValue.Text = _copiesPerNumber > 1
                ? $"{candidate.Count} 号 × {_copiesPerNumber} 份 = {totalPages} 页"
                : $"共 {candidate.Count} 页";
            _templateValue.Text = "字段：" + withPrefix.BuildTemplate(_variable, _startPage, allowPageCountToken: _copiesPerNumber <= 1);

            int endDigits = candidate.End.ToString(CultureInfo.InvariantCulture).Length;
            if (!candidate.IsUnpadded && endDigits > candidate.Width)
            {
                _carryHint.Text = $"注意：止码数字 {candidate.End} 将进位至 {endDigits} 位，请留意成品排版宽度。";
                _carryHint.Visible = true;
            }
            else
            {
                _carryHint.Visible = false;
            }
        }

        private void ConfirmAndClose()
        {
            if (!TryBuildCandidate(out var candidate, out string error))
            {
                _errorLabel.Text = error;
                _errorLabel.Visible = true;
                _countInput.Focus();
                return;
            }

            ReleasedCounter = candidate;
            DialogResult = DialogResult.OK;
            Close();
        }
    }
}
