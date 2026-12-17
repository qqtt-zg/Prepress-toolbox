using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;
using WindowsFormsApp3.Utils;

namespace WindowsFormsApp3.Forms.Controls.Settings
{
    public partial class SettingsMaterialControl : UserControl
    {
        private const string HideRadiusKey = "HideRadiusValue";
        private const int QuickSlotLimit = 15;

        private sealed class DropTargetSlot
        {
            public RoundedButtonPanel Host { get; set; }
            public string Key { get; set; }
            public int Index { get; set; }
        }

        private sealed class RoundedButtonPanel : Panel
        {
            public int CornerRadius { get; set; } = 6;
            public Color FillColor { get; set; } = Color.White;
            public Color BorderColor { get; set; } = Color.FromArgb(203, 213, 225);
            public Color HoverFillColor { get; set; } = Color.FromArgb(240, 247, 255);
            public Color HoverBorderColor { get; set; } = Color.FromArgb(22, 119, 255);
            public float BorderThickness { get; set; } = 1f;
            public bool Dashed { get; set; }
            public bool IsHovered { get; set; }
            public Func<(Color Fill, Color Border, float Width, bool Dashed)> DynamicStyleResolver { get; set; }

            public RoundedButtonPanel()
            {
                SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
                BackColor = Color.Transparent;
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                var resolved = DynamicStyleResolver != null
                    ? DynamicStyleResolver()
                    : (IsHovered ? HoverFillColor : FillColor, IsHovered ? HoverBorderColor : BorderColor, BorderThickness, Dashed);

                var rect = new Rectangle(1, 1, Math.Max(2, Width - 3), Math.Max(2, Height - 3));
                using (var path = BuildRoundRect(rect, CornerRadius))
                using (var brush = new SolidBrush(resolved.Item1))
                using (var pen = new Pen(resolved.Item2, resolved.Item3))
                {
                    if (resolved.Item4)
                        pen.DashStyle = DashStyle.Dash;
                    e.Graphics.FillPath(brush, path);
                    e.Graphics.DrawPath(pen, path);
                }
                base.OnPaint(e);
            }

            private static GraphicsPath BuildRoundRect(Rectangle rect, int radius)
            {
                var path = new GraphicsPath();
                int d = Math.Max(2, radius * 2);
                if (rect.Width < d || rect.Height < d)
                {
                    path.AddRectangle(rect);
                    return path;
                }
                path.AddArc(rect.X, rect.Y, d, d, 180, 90);
                path.AddArc(rect.Right - d, rect.Y, d, d, 270, 90);
                path.AddArc(rect.Right - d, rect.Bottom - d, d, d, 0, 90);
                path.AddArc(rect.X, rect.Bottom - d, d, d, 90, 90);
                path.CloseFigure();
                return path;
            }
        }

        private readonly List<string> _materials = new List<string>();
        private readonly List<string> _bleeds = new List<string>();
        private readonly List<DropTargetSlot> _dropTargets = new List<DropTargetSlot>();

        private bool _dragSwapMode = true;
        private bool _moreDrawerExpanded = true;
        private bool _isLoading;
        private string _lastMovedName;
        private Timer _flashTimer;

        // 指针拖拽状态（跟随鼠标实体浮空预览）
        private int _dragFromIndex = -1;
        private Point _dragStartScreenPoint;
        private bool _dragActive;
        private string _hoverDropKey;
        private Control _capturedDragControl;
        private Panel _dragGhostPanel;
        private Label _dragGhostTitle;
        private Label _dragGhostTag;

        public SettingsMaterialControl()
        {
            InitializeComponent();
            InitializeDynamicHelpers();

            if (System.ComponentModel.LicenseManager.UsageMode != System.ComponentModel.LicenseUsageMode.Designtime)
            {
                LoadSettings();
            }
        }

        private void InitializeDynamicHelpers()
        {
            _flashTimer = new Timer(this.components) { Interval = 1200 };
            _flashTimer.Tick += (s, e) =>
            {
                _flashTimer.Stop();
                _lastMovedName = null;
                RenderMaterials();
            };

            _dragGhostPanel = new Panel
            {
                Name = "_dragGhostPanel",
                Visible = false,
                Height = 34,
                Width = 220,
                BackColor = Color.FromArgb(239, 246, 255),
                Tag = "custom_style"
            };
            _dragGhostPanel.Paint += (s, e) =>
            {
                using (var pen = new Pen(Color.FromArgb(22, 119, 255), 2f))
                {
                    e.Graphics.DrawRectangle(pen, 1, 1, _dragGhostPanel.Width - 2, _dragGhostPanel.Height - 2);
                }
            };

            _dragGhostTitle = new Label
            {
                Dock = DockStyle.Fill,
                Font = new Font("微软雅黑", 8.75F, FontStyle.Bold),
                ForeColor = Color.FromArgb(30, 58, 138),
                TextAlign = ContentAlignment.MiddleLeft,
                Padding = new Padding(8, 0, 4, 0),
                BackColor = Color.Transparent,
                Tag = "custom_style"
            };

            _dragGhostTag = new Label
            {
                Dock = DockStyle.Right,
                Width = 108,
                Font = new Font("微软雅黑", 7.75F, FontStyle.Bold),
                ForeColor = Color.FromArgb(22, 119, 255),
                TextAlign = ContentAlignment.MiddleCenter,
                BackColor = Color.FromArgb(219, 234, 254),
                Tag = "custom_style"
            };

            _dragGhostPanel.Controls.Add(_dragGhostTitle);
            _dragGhostPanel.Controls.Add(_dragGhostTag);
            this.Controls.Add(_dragGhostPanel);
            _dragGhostPanel.BringToFront();

            _moreDrawerPanel.SizeChanged += (s, e) => UpdateMoreDrawerLayout();
            UpdateDragModeButtons();
        }

        protected override void OnSizeChanged(EventArgs e)
        {
            base.OnSizeChanged(e);
            UpdateResponsiveColumns();
            UpdateMoreDrawerLayout();
        }

        private void UpdateResponsiveColumns()
        {
            if (_mainLayout == null || IsDisposed)
                return;

            bool singleColumn = this.Width > 0 && this.Width < 900;
            int targetCols = singleColumn ? 1 : 2;
            if (_mainLayout.ColumnCount == targetCols)
                return;

            _mainLayout.SuspendLayout();
            try
            {
                _mainLayout.Controls.Clear();
                _mainLayout.ColumnStyles.Clear();
                _mainLayout.RowStyles.Clear();

                if (singleColumn)
                {
                    _mainLayout.ColumnCount = 1;
                    _mainLayout.RowCount = 2;
                    _mainLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
                    _mainLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
                    _mainLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
                    _cardMaterials.Margin = new Padding(0, 0, 0, 12);
                    _mainLayout.Controls.Add(_cardMaterials, 0, 0);
                    _mainLayout.Controls.Add(_rightColumnPanel, 0, 1);
                }
                else
                {
                    _mainLayout.ColumnCount = 2;
                    _mainLayout.RowCount = 1;
                    _mainLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 63F));
                    _mainLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 37F));
                    _mainLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
                    _cardMaterials.Margin = new Padding(0, 0, 10, 12);
                    _mainLayout.Controls.Add(_cardMaterials, 0, 0);
                    _mainLayout.Controls.Add(_rightColumnPanel, 1, 0);
                }
            }
            finally
            {
                _mainLayout.ResumeLayout(true);
            }
        }

        /// <summary>
        /// 从本地配置读取材料库、出血值与形状代号
        /// </summary>
        public void LoadSettings()
        {
            _isLoading = true;
            try
            {
                string rawMaterials = AppSettings.Material;
                if (rawMaterials == null)
                {
                    rawMaterials = AppSettings.Materials;
                }

                _materials.Clear();
                _materials.AddRange(ParseDelimitedItems(rawMaterials));

                string rawBleeds = AppSettings.TetBleedValues ?? "3,5,10";
                _bleeds.Clear();
                _bleeds.AddRange(ParseDelimitedItems(rawBleeds));

                txtShapeZero.Text = GetShapeCode("ZeroShapeCode", "Z");
                txtShapeRound.Text = GetShapeCode("RoundShapeCode", "R");
                txtShapeEllipse.Text = GetShapeCode("EllipseShapeCode", "Y");
                txtShapeCircle.Text = GetShapeCode("CircleShapeCode", "C");

                object hideRadius = AppSettings.Get(HideRadiusKey);
                chkHideRadius.Checked = hideRadius != null && Convert.ToBoolean(hideRadius);

                RenderMaterials();
                RenderBleeds();
            }
            finally
            {
                _isLoading = false;
            }
        }

        /// <summary>
        /// 保存材料库、出血值与形状代号（允许清空保存，并同步 Material / Materials / MaterialManager）
        /// </summary>
        public void SaveSettings()
        {
            string serializedMaterials = string.Join(",", _materials);
            AppSettings.Material = serializedMaterials;
            AppSettings.Materials = serializedMaterials;
            MaterialManager.Instance.SetMaterials(new List<string>(_materials));

            AppSettings.TetBleedValues = string.Join(",", _bleeds);

            AppSettings.Set("ZeroShapeCode", (txtShapeZero.Text ?? string.Empty).Trim());
            AppSettings.Set("RoundShapeCode", (txtShapeRound.Text ?? string.Empty).Trim());
            AppSettings.Set("EllipseShapeCode", (txtShapeEllipse.Text ?? string.Empty).Trim());
            AppSettings.Set("CircleShapeCode", (txtShapeCircle.Text ?? string.Empty).Trim());
            AppSettings.Set(HideRadiusKey, chkHideRadius.Checked);

            AppSettings.Save();
        }

        private string GetShapeCode(string key, string defaultValue)
        {
            var val = AppSettings.Get(key) as string;
            return string.IsNullOrEmpty(val) ? defaultValue : val;
        }

        private static List<string> ParseDelimitedItems(string raw)
        {
            var result = new List<string>();
            if (string.IsNullOrWhiteSpace(raw))
                return result;

            var seen = new HashSet<string>(StringComparer.Ordinal);
            var tokens = raw.Split(new[] { ',', '|', '，', '、', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            foreach (var token in tokens)
            {
                string trimmed = token.Trim();
                if (!string.IsNullOrEmpty(trimmed) && seen.Add(trimmed))
                {
                    result.Add(trimmed);
                }
            }
            return result;
        }

        #region 材料 4×4 模拟框与跟手拖拽渲染

        private void RenderMaterials()
        {
            if (_mat4x4Table == null || _moreMaterialsFlow == null)
                return;

            string query = (_txtSearchMaterial.Text ?? string.Empty).Trim();
            int total = _materials.Count;
            int topCount = Math.Min(QuickSlotLimit, total);
            int moreCount = Math.Max(0, total - QuickSlotLimit);

            _lblMaterialSummary.Text = $"共 {total} 种 · 前 {topCount} 进 4×4 按钮 · 后 {moreCount} 进下拉";
            _lblTop15Count.Text = $"{topCount} / 15 格";
            _lblMoreCount.Text = $"▾ 「更多材料」下拉清单（第 16 位起 · {moreCount} 种）";
            _lblRawTextValue.Text = total > 0
                ? $"同步字段 Material / Materials = {string.Join(",", _materials)}"
                : "当前已清空：保存后将把 Material 与 Materials 一并置空";

            _dropTargets.Clear();
            _mat4x4Table.SuspendLayout();
            _moreMaterialsFlow.SuspendLayout();
            try
            {
                _mat4x4Table.Controls.Clear();
                _moreMaterialsFlow.Controls.Clear();

                // 1. 前 15 格（固定 4 列 × 4 行布局中的 0..14）
                for (int slot = 0; slot < QuickSlotLimit; slot++)
                {
                    int row = slot / 4;
                    int col = slot % 4;
                    if (slot < total)
                    {
                        var card = Create4x4MaterialSlot(slot, _materials[slot], query);
                        _mat4x4Table.Controls.Add(card, col, row);
                    }
                    else
                    {
                        var emptySlot = CreateEmptySlotCard(slot);
                        _mat4x4Table.Controls.Add(emptySlot, col, row);
                    }
                }

                // 2. 第 16 格右下角 [3, 3]：更多材料下拉开关
                var moreSlot = CreateMoreSlotToggleCard(moreCount);
                _mat4x4Table.Controls.Add(moreSlot, 3, 3);

                // 3. 更多材料抽屉内容（第 16 位起）
                _moreDrawerPanel.Visible = _moreDrawerExpanded;
                if (_moreDrawerExpanded)
                {
                    if (moreCount == 0)
                    {
                        var emptyHint = new AntdUI.Label
                        {
                            Text = "当前不超过 15 种材料，全部都在上方 4×4 按钮中直接展示（拖动按钮到右下角「更多材料」格可放入下拉区）",
                            Font = new Font("微软雅黑", 8F),
                            ForeColor = Color.FromArgb(100, 116, 139),
                            Tag = "custom_muted",
                            AutoSize = true,
                            Margin = new Padding(2, 4, 2, 4)
                        };
                        _moreMaterialsFlow.Controls.Add(emptyHint);
                    }
                    else
                    {
                        for (int idx = QuickSlotLimit; idx < total; idx++)
                        {
                            var chip = CreateMoreMaterialChip(idx, _materials[idx], query);
                            _moreMaterialsFlow.Controls.Add(chip);
                        }
                    }
                }
            }
            finally
            {
                _moreMaterialsFlow.ResumeLayout(true);
                _mat4x4Table.ResumeLayout(true);
            }

            UpdateMoreDrawerLayout();
        }

        private void UpdateMoreDrawerLayout()
        {
            if (_moreDrawerPanel == null || _moreMaterialsFlow == null || !_moreDrawerPanel.Visible)
                return;

            int moreCount = Math.Max(0, _materials.Count - QuickSlotLimit);
            if (moreCount == 0)
            {
                _moreMaterialsFlow.Height = 32;
                _moreDrawerPanel.Height = 72;
                return;
            }

            int availWidth = _moreMaterialsFlow.ClientSize.Width;
            if (availWidth <= 40)
            {
                availWidth = Math.Max(320, _simSelectWindow.ClientSize.Width - 36);
            }

            int chipStep = 180; // Width 174 + MarginRight 6
            int cols = Math.Max(1, availWidth / chipStep);
            int rows = (int)Math.Ceiling((double)moreCount / cols);
            int flowHeight = rows * 36 + 8;

            if (_moreMaterialsFlow.Height != flowHeight)
            {
                _moreMaterialsFlow.Height = flowHeight;
            }

            int drawerHeight = flowHeight + 42;
            if (_moreDrawerPanel.Height != drawerHeight)
            {
                _moreDrawerPanel.Height = drawerHeight;
            }
        }

        private Control Create4x4MaterialSlot(int slot, string name, string query)
        {
            bool hasQuery = !string.IsNullOrEmpty(query);
            bool matched = hasQuery && name.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0;
            bool dimmed = hasQuery && !matched;
            bool isJustMoved = !string.IsNullOrEmpty(_lastMovedName) && _lastMovedName == name;

            string key = slot.ToString(CultureInfo.InvariantCulture);
            var card = new RoundedButtonPanel
            {
                Name = $"_matSlot_{slot + 1}",
                Dock = DockStyle.Fill,
                Margin = new Padding(3),
                Cursor = Cursors.SizeAll,
                Tag = "custom_style"
            };
            card.DynamicStyleResolver = () => ResolveSlotStyle(key, isJustMoved, matched, dashed: false, card.IsHovered);

            var lblNum = new Label
            {
                Text = $"#{slot + 1}",
                Font = new Font("微软雅黑", 7.25F, FontStyle.Bold),
                ForeColor = dimmed ? Color.FromArgb(180, 190, 205) : Color.FromArgb(100, 116, 139),
                BackColor = Color.Transparent,
                TextAlign = ContentAlignment.MiddleCenter,
                Dock = DockStyle.Left,
                Width = 26,
                Tag = "custom_style",
                Cursor = Cursors.SizeAll
            };

            var lblName = new Label
            {
                Text = name,
                Font = new Font("微软雅黑", 8.75F, FontStyle.Bold),
                ForeColor = dimmed ? Color.FromArgb(160, 174, 192) : Color.FromArgb(15, 23, 42),
                TextAlign = ContentAlignment.MiddleCenter,
                Dock = DockStyle.Fill,
                AutoEllipsis = true,
                BackColor = Color.Transparent,
                Tag = "custom_style",
                Cursor = Cursors.SizeAll
            };

            var btnDel = new Label
            {
                Name = $"_btnDelMat_{slot + 1}",
                Text = "×",
                Font = new Font("微软雅黑", 9.5F, FontStyle.Bold),
                ForeColor = Color.FromArgb(148, 163, 184),
                TextAlign = ContentAlignment.MiddleCenter,
                Width = 20,
                Dock = DockStyle.Right,
                Cursor = Cursors.Hand,
                BackColor = Color.Transparent,
                Tag = "custom_style"
            };
            btnDel.MouseEnter += (s, e) => btnDel.ForeColor = Color.FromArgb(220, 38, 38);
            btnDel.MouseLeave += (s, e) => btnDel.ForeColor = Color.FromArgb(148, 163, 184);
            btnDel.Click += (s, e) => RemoveMaterialAt(slot);

            // Dock 顺序：Fill 先加，Left/Right 后加，确保绝不互相遮挡
            card.Controls.Add(lblName);
            card.Controls.Add(btnDel);
            card.Controls.Add(lblNum);

            WireHoverRepaint(card, card, lblName, lblNum, btnDel);
            WireDragAndRenameHandlers(card, lblName, slot, name);
            WireDragAndRenameHandlers(card, lblNum, slot, name);
            WireDragAndRenameHandlers(card, card, slot, name);

            _dropTargets.Add(new DropTargetSlot { Host = card, Key = key, Index = slot });
            return card;
        }

        private Control CreateEmptySlotCard(int slot)
        {
            string key = slot.ToString(CultureInfo.InvariantCulture);
            var card = new RoundedButtonPanel
            {
                Name = $"_matEmptySlot_{slot + 1}",
                Dock = DockStyle.Fill,
                Margin = new Padding(3),
                Cursor = Cursors.Hand,
                Tag = "custom_style",
                FillColor = Color.FromArgb(248, 250, 252),
                HoverFillColor = Color.FromArgb(239, 246, 255),
                Dashed = true
            };
            card.DynamicStyleResolver = () => ResolveSlotStyle(key, false, false, dashed: true, card.IsHovered,
                defaultFill: Color.FromArgb(248, 250, 252));

            var lbl = new Label
            {
                Text = $"+ 空位 #{slot + 1}",
                Font = new Font("微软雅黑", 8F),
                ForeColor = Color.FromArgb(148, 163, 184),
                TextAlign = ContentAlignment.MiddleCenter,
                Dock = DockStyle.Fill,
                BackColor = Color.Transparent,
                Tag = "custom_style",
                Cursor = Cursors.Hand
            };
            lbl.Click += (s, e) => _txtNewMaterial.Focus();
            card.Controls.Add(lbl);
            WireHoverRepaint(card, card, lbl);

            _dropTargets.Add(new DropTargetSlot { Host = card, Key = key, Index = slot });
            return card;
        }

        private Control CreateMoreSlotToggleCard(int moreCount)
        {
            const string key = "more-slot";
            Color normalFill = _moreDrawerExpanded ? Color.FromArgb(22, 119, 255) : Color.FromArgb(239, 246, 255);
            Color normalBorder = _moreDrawerExpanded ? Color.FromArgb(22, 119, 255) : Color.FromArgb(147, 197, 253);

            var card = new RoundedButtonPanel
            {
                Name = "_btnMoreMaterialsSlot",
                Dock = DockStyle.Fill,
                Margin = new Padding(3),
                Cursor = Cursors.Hand,
                Tag = "custom_style"
            };
            card.DynamicStyleResolver = () =>
            {
                bool isHover = _dragActive && _hoverDropKey == key;
                if (isHover)
                    return (Color.FromArgb(219, 234, 254), Color.FromArgb(22, 119, 255), 2.2f, false);
                return (normalFill, normalBorder, 1.2f, false);
            };

            var lbl = new Label
            {
                Text = $"▾ 更多材料 ({moreCount})",
                Font = new Font("微软雅黑", 8.5F, FontStyle.Bold),
                ForeColor = _moreDrawerExpanded ? Color.White : Color.FromArgb(29, 78, 216),
                TextAlign = ContentAlignment.MiddleCenter,
                Dock = DockStyle.Fill,
                BackColor = Color.Transparent,
                Tag = "custom_style",
                Cursor = Cursors.Hand
            };
            lbl.Click += (s, e) =>
            {
                _moreDrawerExpanded = !_moreDrawerExpanded;
                RenderMaterials();
            };
            card.Controls.Add(lbl);
            WireHoverRepaint(card, card, lbl);

            _dropTargets.Add(new DropTargetSlot { Host = card, Key = key, Index = QuickSlotLimit });
            return card;
        }

        private Control CreateMoreMaterialChip(int idx, string name, string query)
        {
            bool hasQuery = !string.IsNullOrEmpty(query);
            bool matched = hasQuery && name.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0;
            bool dimmed = hasQuery && !matched;
            bool isJustMoved = !string.IsNullOrEmpty(_lastMovedName) && _lastMovedName == name;

            string key = idx.ToString(CultureInfo.InvariantCulture);
            var chip = new RoundedButtonPanel
            {
                Name = $"_matMoreChip_{idx + 1}",
                Height = 30,
                Width = 174,
                Margin = new Padding(0, 2, 6, 4),
                Cursor = Cursors.SizeAll,
                Tag = "custom_style"
            };
            chip.DynamicStyleResolver = () => ResolveSlotStyle(key, isJustMoved, matched, dashed: false, chip.IsHovered);

            var lblIdx = new Label
            {
                Text = $"#{idx + 1}",
                Font = new Font("微软雅黑", 7.25F, FontStyle.Bold),
                ForeColor = Color.FromArgb(71, 85, 105),
                BackColor = Color.Transparent,
                TextAlign = ContentAlignment.MiddleCenter,
                Dock = DockStyle.Left,
                Width = 28,
                Tag = "custom_style",
                Cursor = Cursors.SizeAll
            };

            var lblName = new Label
            {
                Text = name,
                Font = new Font("微软雅黑", 8.25F, FontStyle.Bold),
                ForeColor = dimmed ? Color.FromArgb(160, 174, 192) : Color.FromArgb(30, 41, 59),
                TextAlign = ContentAlignment.MiddleLeft,
                Dock = DockStyle.Fill,
                AutoEllipsis = true,
                BackColor = Color.Transparent,
                Tag = "custom_style",
                Cursor = Cursors.SizeAll
            };

            var btnPromote = new Label
            {
                Name = $"_btnPromoteMat_{idx + 1}",
                Text = "↑15",
                Font = new Font("微软雅黑", 7.75F, FontStyle.Bold),
                ForeColor = Color.FromArgb(22, 119, 255),
                TextAlign = ContentAlignment.MiddleCenter,
                Dock = DockStyle.Right,
                Width = 30,
                Cursor = Cursors.Hand,
                BackColor = Color.Transparent,
                Tag = "custom_style"
            };
            btnPromote.MouseEnter += (s, e) => btnPromote.ForeColor = Color.FromArgb(9, 88, 217);
            btnPromote.MouseLeave += (s, e) => btnPromote.ForeColor = Color.FromArgb(22, 119, 255);
            btnPromote.Click += (s, e) => PromoteMaterialToTop15(idx);

            var btnDel = new Label
            {
                Name = $"_btnDelMat_{idx + 1}",
                Text = "×",
                Font = new Font("微软雅黑", 9F, FontStyle.Bold),
                ForeColor = Color.FromArgb(148, 163, 184),
                TextAlign = ContentAlignment.MiddleCenter,
                Dock = DockStyle.Right,
                Width = 20,
                Cursor = Cursors.Hand,
                BackColor = Color.Transparent,
                Tag = "custom_style"
            };
            btnDel.MouseEnter += (s, e) => btnDel.ForeColor = Color.FromArgb(220, 38, 38);
            btnDel.MouseLeave += (s, e) => btnDel.ForeColor = Color.FromArgb(148, 163, 184);
            btnDel.Click += (s, e) => RemoveMaterialAt(idx);

            chip.Controls.Add(lblName);
            chip.Controls.Add(btnPromote);
            chip.Controls.Add(btnDel);
            chip.Controls.Add(lblIdx);

            WireHoverRepaint(chip, chip, lblName, lblIdx, btnPromote, btnDel);
            WireDragAndRenameHandlers(chip, lblName, idx, name);
            WireDragAndRenameHandlers(chip, lblIdx, idx, name);
            WireDragAndRenameHandlers(chip, chip, idx, name);

            _dropTargets.Add(new DropTargetSlot { Host = chip, Key = key, Index = idx });
            return chip;
        }

        private (Color Fill, Color Border, float Width, bool Dashed) ResolveSlotStyle(
            string key,
            bool isAccent,
            bool matched,
            bool dashed,
            bool isHovered,
            Color? defaultFill = null)
        {
            bool isSource = _dragActive && _dragFromIndex >= 0 && key == _dragFromIndex.ToString(CultureInfo.InvariantCulture);
            bool isDropHover = _dragActive && _hoverDropKey == key && !isSource;

            if (isDropHover)
                return (Color.FromArgb(219, 234, 254), Color.FromArgb(22, 119, 255), 2.2f, false);
            if (isSource)
                return (Color.FromArgb(239, 246, 255), Color.FromArgb(59, 130, 246), 1.5f, true);
            if (isAccent)
                return (Color.FromArgb(219, 234, 254), Color.FromArgb(22, 119, 255), 1.6f, false);
            if (matched)
                return (Color.FromArgb(239, 246, 255), Color.FromArgb(22, 119, 255), 1.5f, false);
            if (isHovered)
                return (Color.FromArgb(240, 247, 255), Color.FromArgb(59, 130, 246), 1.2f, dashed);

            return (defaultFill ?? Color.White, Color.FromArgb(203, 213, 225), 1f, dashed);
        }

        private static void WireHoverRepaint(RoundedButtonPanel host, params Control[] children)
        {
            foreach (var child in children)
            {
                child.MouseEnter += (s, e) =>
                {
                    if (!host.IsHovered)
                    {
                        host.IsHovered = true;
                        host.Invalidate();
                    }
                };
                child.MouseLeave += (s, e) =>
                {
                    if (!host.ClientRectangle.Contains(host.PointToClient(Control.MousePosition)))
                    {
                        host.IsHovered = false;
                        host.Invalidate();
                    }
                };
            }
        }

        private void WireDragAndRenameHandlers(Panel hostCard, Control triggerControl, int index, string name)
        {
            triggerControl.DoubleClick += (s, e) => PromptRenameMaterial(index);

            triggerControl.MouseDown += (s, e) =>
            {
                if (e.Button != MouseButtons.Left)
                    return;

                _dragFromIndex = index;
                _dragStartScreenPoint = Control.MousePosition;
                _dragActive = false;
                _hoverDropKey = null;
                _capturedDragControl = triggerControl;
            };

            triggerControl.MouseMove += (s, e) =>
            {
                if (_dragFromIndex < 0 || _capturedDragControl != triggerControl || Control.MouseButtons != MouseButtons.Left)
                    return;

                Point currentScreen = Control.MousePosition;
                int dx = currentScreen.X - _dragStartScreenPoint.X;
                int dy = currentScreen.Y - _dragStartScreenPoint.Y;

                if (!_dragActive)
                {
                    if (Math.Sqrt(dx * dx + dy * dy) < 6)
                        return;

                    _dragActive = true;
                    _dragGhostTitle.Text = _materials[_dragFromIndex];
                    _dragGhostTag.Text = $"第 {_dragFromIndex + 1} 位";
                    _dragGhostPanel.Visible = true;
                    _dragGhostPanel.BringToFront();
                    hostCard.Invalidate();
                    SetDragGuide($"正在拖动「{_materials[_dragFromIndex]}」(第 {_dragFromIndex + 1} 位) → 移到目标格亮蓝框后松手", active: true);
                }

                Point clientPt = this.PointToClient(currentScreen);
                int ghostX = Math.Max(4, Math.Min(this.Width - _dragGhostPanel.Width - 4, clientPt.X + 14));
                int ghostY = Math.Max(4, Math.Min(this.Height - _dragGhostPanel.Height - 4, clientPt.Y + 14));
                _dragGhostPanel.Location = new Point(ghostX, ghostY);

                string newHitKey = null;
                foreach (var target in _dropTargets)
                {
                    if (target.Host.Visible && target.Host.IsHandleCreated)
                    {
                        var screenRect = target.Host.RectangleToScreen(target.Host.ClientRectangle);
                        if (screenRect.Contains(currentScreen))
                        {
                            newHitKey = target.Key;
                            break;
                        }
                    }
                }

                if (newHitKey != _hoverDropKey)
                {
                    string prevKey = _hoverDropKey;
                    _hoverDropKey = newHitKey;
                    InvalidateDropTarget(prevKey);
                    InvalidateDropTarget(_hoverDropKey);
                    UpdateDragPreviewHint(_hoverDropKey);
                }
            };

            triggerControl.MouseUp += (s, e) =>
            {
                if (_capturedDragControl != triggerControl)
                    return;

                bool wasActive = _dragActive;
                int from = _dragFromIndex;
                string dropKey = _hoverDropKey;

                _dragFromIndex = -1;
                _dragActive = false;
                _hoverDropKey = null;
                _capturedDragControl = null;
                _dragGhostPanel.Visible = false;

                if (!wasActive)
                    return;

                InvalidateDropTarget(dropKey);
                hostCard.Invalidate();
                CommitPointerDrop(from, dropKey);
            };
        }

        private void InvalidateDropTarget(string key)
        {
            if (string.IsNullOrEmpty(key))
                return;

            var hit = _dropTargets.FirstOrDefault(t => t.Key == key);
            hit?.Host?.Invalidate();
        }

        private void UpdateDragPreviewHint(string dropKey)
        {
            if (_dragFromIndex < 0 || _dragFromIndex >= _materials.Count)
                return;

            string moved = _materials[_dragFromIndex];
            if (string.IsNullOrEmpty(dropKey) || dropKey == _dragFromIndex.ToString(CultureInfo.InvariantCulture))
            {
                _dragGhostTag.Text = $"第 {_dragFromIndex + 1} 位";
                SetDragGuide($"正在拖动「{moved}」→ 移到任意目标格子或下拉标签上", active: true);
                return;
            }

            if (dropKey == "more-slot")
            {
                _dragGhostTag.Text = "↓ 更多下拉";
                SetDragGuide($"松手将把「{moved}」移至第 16 位「更多材料」下拉区", active: true);
                return;
            }

            if (int.TryParse(dropKey, out int rawTarget))
            {
                if (rawTarget >= _materials.Count)
                {
                    _dragGhostTag.Text = $"→ 第 {_materials.Count} 格";
                    SetDragGuide($"松手将把「{moved}」移动到末尾第 {_materials.Count} 格", active: true);
                }
                else if (_dragSwapMode)
                {
                    string other = _materials[rawTarget];
                    _dragGhostTag.Text = $"⇄ 互换 #{rawTarget + 1}";
                    SetDragGuide($"松手将把「{moved}」与第 {rawTarget + 1} 格「{other}」互换位置", active: true);
                }
                else
                {
                    _dragGhostTag.Text = $"↳ 插到 #{rawTarget + 1}";
                    SetDragGuide($"松手将把「{moved}」插入第 {rawTarget + 1} 位（后面依次顺延）", active: true);
                }
            }
        }

        private void CommitPointerDrop(int from, string dropKey)
        {
            ApplyDropReorder(from, dropKey, overrideSwapMode: null);
        }

        internal void ApplyDropReorder(int from, string dropKey, bool? overrideSwapMode = null)
        {
            if (from < 0 || from >= _materials.Count || string.IsNullOrEmpty(dropKey))
            {
                SetDragGuide("按住下面 4×4 格子或下拉标签拖动即可换位，双击名称改名，点 × 移除", active: false);
                return;
            }

            string moved = _materials[from];
            if (dropKey == from.ToString(CultureInfo.InvariantCulture))
            {
                SetDragGuide("按住下面 4×4 格子或下拉标签拖动即可换位，双击名称改名，点 × 移除", active: false);
                return;
            }

            bool swapMode = overrideSwapMode ?? _dragSwapMode;
            if (dropKey == "more-slot")
            {
                _materials.RemoveAt(from);
                int insertAt = Math.Min(QuickSlotLimit, _materials.Count);
                _materials.Insert(insertAt, moved);
                _moreDrawerExpanded = true;
                SetDragGuide($"✓ 已把「{moved}」收进「更多材料」下拉区（第 {insertAt + 1} 位）", active: false);
            }
            else if (int.TryParse(dropKey, out int rawTarget))
            {
                int target = Math.Min(rawTarget, _materials.Count - 1);
                if (target == from)
                {
                    SetDragGuide("按住下面 4×4 格子或下拉标签拖动即可换位，双击名称改名，点 × 移除", active: false);
                    return;
                }

                if (swapMode && rawTarget < _materials.Count)
                {
                    string swapped = _materials[target];
                    _materials[from] = swapped;
                    _materials[target] = moved;
                    SetDragGuide($"✓ 已互换：「{moved}」放入第 {target + 1} 格，「{swapped}」换到第 {from + 1} 位", active: false);
                }
                else
                {
                    _materials.RemoveAt(from);
                    _materials.Insert(target, moved);
                    SetDragGuide($"✓ 已将「{moved}」插入第 {target + 1} 位", active: false);
                }
            }

            HighlightMovedMaterial(moved);
            RenderMaterials();
        }

        private void SetDragGuide(string text, bool active)
        {
            _lblDragGuide.Text = text;
            _lblDragGuide.ForeColor = active
                ? Color.FromArgb(22, 119, 255)
                : Color.FromArgb(71, 85, 105);
            _lblDragGuide.Font = new Font("微软雅黑", 8.25F, active ? FontStyle.Bold : FontStyle.Regular);
        }

        private void HighlightMovedMaterial(string name)
        {
            _lastMovedName = name;
            _flashTimer.Stop();
            _flashTimer.Start();
        }

        private void UpdateDragModeButtons()
        {
            StyleTogglePill(_btnDragModeSwap, _dragSwapMode);
            StyleTogglePill(_btnDragModeInsert, !_dragSwapMode);
        }

        private static void StyleTogglePill(AntdUI.Button btn, bool active)
        {
            btn.Tag = "custom_style";
            if (active)
            {
                btn.Type = AntdUI.TTypeMini.Primary;
                btn.DefaultBack = Color.FromArgb(22, 119, 255);
                btn.DefaultBorderColor = Color.FromArgb(22, 119, 255);
                btn.ForeColor = Color.White;
                btn.Font = new Font("微软雅黑", 8F, FontStyle.Bold);
            }
            else
            {
                btn.Type = AntdUI.TTypeMini.Default;
                btn.DefaultBack = Color.White;
                btn.DefaultBorderColor = Color.FromArgb(203, 213, 225);
                btn.ForeColor = Color.FromArgb(71, 85, 105);
                btn.Font = new Font("微软雅黑", 8F, FontStyle.Regular);
            }
        }

        #endregion

        #region 材料增删改、去重、批量导入与出血操作

        public void AddMaterialsFromText(string rawText, bool insertAtFront)
        {
            var items = ParseDelimitedItems(rawText);
            if (items.Count == 0)
                return;

            int added = 0;
            if (insertAtFront)
            {
                for (int i = items.Count - 1; i >= 0; i--)
                {
                    if (!_materials.Contains(items[i], StringComparer.Ordinal))
                    {
                        _materials.Insert(0, items[i]);
                        added++;
                    }
                }
            }
            else
            {
                foreach (var item in items)
                {
                    if (!_materials.Contains(item, StringComparer.Ordinal))
                    {
                        _materials.Add(item);
                        added++;
                    }
                }
            }

            if (added > 0)
            {
                HighlightMovedMaterial(items[0]);
                RenderMaterials();
                SetDragGuide($"✓ 已添加 {added} 项材料，记得点击底部「保存所有设置」", active: false);
            }
            else
            {
                SetDragGuide("输入的材料已存在（已自动去重）", active: false);
            }
        }

        private void RemoveMaterialAt(int index)
        {
            if (index < 0 || index >= _materials.Count)
                return;

            string removed = _materials[index];
            _materials.RemoveAt(index);
            _lastMovedName = null;
            RenderMaterials();
            SetDragGuide($"已移除材料「{removed}」（点击「保存所有设置」生效）", active: false);
        }

        private void PromoteMaterialToTop15(int index)
        {
            if (index < QuickSlotLimit || index >= _materials.Count)
                return;

            string moved = _materials[index];
            _materials.RemoveAt(index);
            int targetIdx = Math.Min(QuickSlotLimit - 1, _materials.Count);
            _materials.Insert(targetIdx, moved);
            HighlightMovedMaterial(moved);
            RenderMaterials();
            SetDragGuide($"✓ 已将「{moved}」放入第 {targetIdx + 1} 格常用按钮", active: false);
        }

        private void PromptRenameMaterial(int index)
        {
            if (index < 0 || index >= _materials.Count)
                return;

            string oldName = _materials[index];
            using (var dlg = new Form
            {
                Text = "修改材料名称",
                Size = new Size(340, 152),
                StartPosition = FormStartPosition.CenterParent,
                FormBorderStyle = FormBorderStyle.FixedDialog,
                MaximizeBox = false,
                MinimizeBox = false
            })
            {
                var input = new AntdUI.Input
                {
                    Text = oldName,
                    Location = new Point(16, 18),
                    Size = new Size(292, 32),
                    Radius = 6
                };
                var btnOk = new AntdUI.Button
                {
                    Text = "确定",
                    Type = AntdUI.TTypeMini.Primary,
                    Location = new Point(144, 66),
                    Size = new Size(76, 30),
                    Radius = 6,
                    DialogResult = DialogResult.OK
                };
                var btnCancel = new AntdUI.Button
                {
                    Text = "取消",
                    Location = new Point(230, 66),
                    Size = new Size(78, 30),
                    Radius = 6,
                    DialogResult = DialogResult.Cancel
                };
                dlg.Controls.Add(input);
                dlg.Controls.Add(btnOk);
                dlg.Controls.Add(btnCancel);
                dlg.AcceptButton = btnOk;
                dlg.CancelButton = btnCancel;

                if (dlg.ShowDialog(this.FindForm()) == DialogResult.OK)
                {
                    string next = (input.Text ?? string.Empty).Trim();
                    if (!string.IsNullOrEmpty(next) && next != oldName)
                    {
                        _materials[index] = next;
                        HighlightMovedMaterial(next);
                        RenderMaterials();
                    }
                }
            }
        }

        private void RenderBleeds()
        {
            _lblBleedCount.Text = $"{_bleeds.Count} 项";
            _bleedChipsFlow.SuspendLayout();
            try
            {
                _bleedChipsFlow.Controls.Clear();
                for (int i = 0; i < _bleeds.Count; i++)
                {
                    int idx = i;
                    string value = _bleeds[i];
                    var chip = new RoundedButtonPanel
                    {
                        Name = $"_bleedChip_{i + 1}",
                        Height = 28,
                        Width = 96,
                        CornerRadius = 14,
                        Margin = new Padding(0, 0, 6, 6),
                        FillColor = Color.FromArgb(248, 250, 252),
                        BorderColor = Color.FromArgb(203, 213, 225),
                        Tag = "custom_style"
                    };

                    var lbl = new Label
                    {
                        Text = $"{value} mm",
                        Font = new Font("微软雅黑", 8.25F, FontStyle.Bold),
                        ForeColor = Color.FromArgb(30, 41, 59),
                        Dock = DockStyle.Fill,
                        TextAlign = ContentAlignment.MiddleLeft,
                        Padding = new Padding(10, 0, 0, 0),
                        AutoEllipsis = true,
                        BackColor = Color.Transparent,
                        Tag = "custom_style"
                    };
                    var del = new Label
                    {
                        Text = "×",
                        Font = new Font("微软雅黑", 9F, FontStyle.Bold),
                        ForeColor = Color.FromArgb(148, 163, 184),
                        Dock = DockStyle.Right,
                        Width = 22,
                        TextAlign = ContentAlignment.MiddleCenter,
                        Cursor = Cursors.Hand,
                        BackColor = Color.Transparent,
                        Tag = "custom_style"
                    };
                    del.MouseEnter += (s, e) => del.ForeColor = Color.FromArgb(220, 38, 38);
                    del.MouseLeave += (s, e) => del.ForeColor = Color.FromArgb(148, 163, 184);
                    del.Click += (s, e) =>
                    {
                        _bleeds.RemoveAt(idx);
                        RenderBleeds();
                    };

                    chip.Controls.Add(lbl);
                    chip.Controls.Add(del);
                    _bleedChipsFlow.Controls.Add(chip);
                }
            }
            finally
            {
                _bleedChipsFlow.ResumeLayout(true);
            }
        }

        private void BtnAddMaterial_Click(object sender, EventArgs e)
        {
            string raw = (_txtNewMaterial.Text ?? string.Empty).Trim();
            if (string.IsNullOrEmpty(raw))
                return;

            bool insertAtFront = _cmbAddPosition.SelectedIndex == 1;
            _txtNewMaterial.Text = string.Empty;
            AddMaterialsFromText(raw, insertAtFront);
        }

        private void TxtNewMaterial_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Enter)
            {
                e.SuppressKeyPress = true;
                BtnAddMaterial_Click(sender, EventArgs.Empty);
            }
        }

        private void TxtSearchMaterial_TextChanged(object sender, EventArgs e)
        {
            if (!_isLoading)
            {
                RenderMaterials();
            }
        }

        private void BtnDedupeMaterials_Click(object sender, EventArgs e)
        {
            int before = _materials.Count;
            var cleaned = ParseDelimitedItems(string.Join(",", _materials));
            _materials.Clear();
            _materials.AddRange(cleaned);
            RenderMaterials();
            SetDragGuide($"✓ 已整理：去除 {before - _materials.Count} 条重复/空项，现共 {_materials.Count} 种材料", active: false);
        }

        private void BtnToggleBatch_Click(object sender, EventArgs e)
        {
            _pnlBatchImport.Visible = !_pnlBatchImport.Visible;
            if (_pnlBatchImport.Visible)
            {
                _txtBatchMaterials.Text = string.Join(", ", _materials);
            }
        }

        private void BtnBatchAppend_Click(object sender, EventArgs e)
        {
            AddMaterialsFromText(_txtBatchMaterials.Text, insertAtFront: false);
            _pnlBatchImport.Visible = false;
        }

        private void BtnBatchReplace_Click(object sender, EventArgs e)
        {
            var next = ParseDelimitedItems(_txtBatchMaterials.Text);
            _materials.Clear();
            _materials.AddRange(next);
            _pnlBatchImport.Visible = false;
            RenderMaterials();
            SetDragGuide($"✓ 已按批量文本刷新共 {_materials.Count} 种材料（点「保存所有设置」生效）", active: false);
        }

        private void BtnToggleRawText_Click(object sender, EventArgs e)
        {
            _pnlRawTextPreview.Visible = !_pnlRawTextPreview.Visible;
            _btnToggleRawText.Text = _pnlRawTextPreview.Visible ? "隐藏逗号串" : "查看逗号串";
        }

        private void BtnDragModeSwap_Click(object sender, EventArgs e)
        {
            _dragSwapMode = true;
            UpdateDragModeButtons();
            SetDragGuide("✓ 已切到「两格互换」：拖动只对调两格材料，不打乱其他按钮位置", active: false);
        }

        private void BtnDragModeInsert_Click(object sender, EventArgs e)
        {
            _dragSwapMode = false;
            UpdateDragModeButtons();
            SetDragGuide("✓ 已切到「插入顺延」：拖动会插进目标格，后面材料依次后退", active: false);
        }

        private void BtnAddBleed_Click(object sender, EventArgs e)
        {
            string val = (_txtNewBleed.Text ?? string.Empty).Trim();
            if (!double.TryParse(val, NumberStyles.Float, CultureInfo.InvariantCulture, out _))
            {
                SetDragGuide("⚠ 请输入有效数字出血值（例如 2 或 1.5）", active: true);
                return;
            }

            if (!_bleeds.Contains(val, StringComparer.Ordinal))
            {
                _bleeds.Add(val);
            }
            _txtNewBleed.Text = string.Empty;
            RenderBleeds();
        }

        private void TxtNewBleed_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Enter)
            {
                e.SuppressKeyPress = true;
                BtnAddBleed_Click(sender, EventArgs.Empty);
            }
        }

        #endregion
    }
}
