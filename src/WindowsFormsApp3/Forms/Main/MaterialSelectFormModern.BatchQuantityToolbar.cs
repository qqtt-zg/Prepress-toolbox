using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using WindowsFormsApp3.Models;
using WindowsFormsApp3.Services;
using WindowsFormsApp3.Utils;

namespace WindowsFormsApp3
{
    public partial class MaterialSelectFormModern
    {
        private Panel _batchQuantityToolbar;
        private AntdUI.Label _batchQuantityTitle;
        private AntdUI.Button _batchSelectedScope;
        private AntdUI.Button _batchAllScope;
        private AntdUI.Button _batchUndoQuantity;
        private AntdUI.Button _batchCheckPageCount;
        private bool _batchPageCountCheckRunning;
        private AntdUI.Button[] _batchQuantityActions;
        private bool _batchQuantityScopeAll;
        private List<(BatchFileItem Item, string Before, string After)> _lastBatchQuantityChange;

        private void InitializeBatchQuantityToolbar()
        {
            _batchQuantityToolbar = new Panel
            {
                Name = "pnlBatchQuantityToolbar",
                Dock = DockStyle.Bottom,
                Height = 58,
                BackColor = Color.White
            };
            _batchQuantityToolbar.Paint += (sender, args) =>
            {
                using var pen = new Pen(_activeTheme?.Border ?? Color.FromArgb(203, 213, 225));
                args.Graphics.DrawLine(pen, 0, 0, _batchQuantityToolbar.ClientSize.Width, 0);
            };
            _batchQuantityTitle = new AntdUI.Label
            {
                Text = "数量操作", Location = new Point(9, 3), Size = new Size(60, 23),
                Font = new Font("Microsoft YaHei UI", 8.5F, FontStyle.Bold)
            };
            _batchSelectedScope = CreateQuantityToolbarButton("btnBatchQuantitySelectedScope", "", 336, 3, 84);
            _batchAllScope = CreateQuantityToolbarButton("btnBatchQuantityAllScope", "", 422, 3, 88);
            _batchSelectedScope.Click += (s, e) =>
            {
                _batchQuantityScopeAll = false;
                RefreshBatchQuantityToolbar();
            };
            _batchAllScope.Click += (s, e) =>
            {
                _batchQuantityScopeAll = true;
                RefreshBatchQuantityToolbar();
            };

            btnExtractQuantityDirect = CreateQuantityToolbarButton("btnExtractQuantityDirect", "提取数量", 8);
            var set = CreateQuantityToolbarButton("btnBatchSetQuantity", "设置数量", 73);
            var adjust = CreateQuantityToolbarButton("btnBatchAdjustQuantity", "增减数量", 138);
            var paste = CreateQuantityToolbarButton("btnBatchPasteQuantities", "粘贴数量", 203);
            var units = CreateQuantityToolbarButton("btnBatchQuantityUnits", "提取单位", 268);
            _batchCheckPageCount = CreateQuantityToolbarButton("btnBatchQuantityCheckPages", "核对页数", 333, width: 77);
            _batchUndoQuantity = CreateQuantityToolbarButton("btnBatchUndoQuantity", "撤销上次修改", 414, width: 96);
            _batchQuantityActions = new[] { btnExtractQuantityDirect, set, adjust, paste };
            btnExtractQuantityDirect.Click += (s, e) => RunBatchQuantityAction(ExtractQuantitiesFromFileNamesDirect);
            set.Click += (s, e) => RunBatchQuantityAction(ShowBatchSetQuantityDialog);
            adjust.Click += (s, e) => RunBatchQuantityAction(ShowBatchAdjustQuantityDialog);
            paste.Click += (s, e) => RunBatchQuantityAction(ShowBatchQuantityPasteDialog);
            units.Click += (s, e) => ShowConfigureExtractQuantityUnitsDialog();
            _batchCheckPageCount.Click += async (s, e) => await CheckBatchQuantityAgainstPageCountAsync();
            _batchUndoQuantity.Click += (s, e) => UndoBatchQuantityChange();
            _batchQuantityToolbar.Controls.AddRange(new Control[]
            {
                _batchQuantityTitle, _batchSelectedScope, _batchAllScope,
                btnExtractQuantityDirect, set, adjust, paste, units, _batchCheckPageCount, _batchUndoQuantity
            });
            UpdateExtractQuantityButtonToolTip();
            RefreshBatchQuantityToolbar();
        }

        private static AntdUI.Button CreateQuantityToolbarButton(string name, string text, int x, int y = 29, int width = 62)
        {
            return new AntdUI.Button
            {
                Name = name, Text = text, Location = new Point(x, y), Size = new Size(width, 25),
                Font = new Font("Microsoft YaHei UI", 8F), Radius = 3, BorderWidth = 1F, WaveSize = 0,
                Type = AntdUI.TTypeMini.Default, DefaultBack = Color.White,
                DefaultBorderColor = Color.FromArgb(203, 213, 225), ForeColor = Color.FromArgb(51, 65, 85)
            };
        }

        private void RefreshBatchQuantityToolbar()
        {
            if (_batchQuantityToolbar == null || _batchQuantityToolbar.IsDisposed) return;
            int selected = _batchItems.Count(item => item.IsSelected);
            _batchSelectedScope.Text = $"选中 {selected} 款";
            _batchAllScope.Text = $"全部 {_batchItems.Count} 款";
            _batchSelectedScope.Type = _batchQuantityScopeAll ? AntdUI.TTypeMini.Default : AntdUI.TTypeMini.Primary;
            _batchAllScope.Type = _batchQuantityScopeAll ? AntdUI.TTypeMini.Primary : AntdUI.TTypeMini.Default;
            bool canApply = (_batchQuantityScopeAll ? _batchItems.Count : selected) > 0;
            foreach (var button in _batchQuantityActions) button.Enabled = canApply;
            _batchCheckPageCount.Enabled = canApply && !_batchPageCountCheckRunning;
            _batchUndoQuantity.Visible = _lastBatchQuantityChange?.Any(change => _batchItems.Contains(change.Item)) == true;
        }

        private void ApplyBatchQuantityToolbarTheme(ThemeDefinition theme, bool isDark)
        {
            if (_batchQuantityToolbar == null) return;
            _batchQuantityToolbar.BackColor = isDark ? theme.BackHover : theme.Surface;
            _batchQuantityTitle.ForeColor = theme.TextPrimary;
            foreach (var button in _batchQuantityToolbar.Controls.OfType<AntdUI.Button>())
            {
                ApplyThemeToMaterialButton(button, theme, isDark);
                button.BorderWidth = 1F;
            }
            btnExtractQuantityDirect.Type = AntdUI.TTypeMini.Primary;
            btnExtractQuantityDirect.ForeColor = GetReadableThemeTextColor(theme.Primary, theme.TextPrimary);
            RefreshBatchQuantityToolbar();
        }

        internal IReadOnlyList<BatchFileItem> GetBatchQuantityTargets(bool all)
        {
            // 粘贴顺序按左侧从上到下排列。同一文件的多行 Excel 记录各自处理。
            var live = new HashSet<BatchFileItem>(_batchItems);
            return _processGroups.SelectMany(group => group.Items).Where(live.Contains)
                .Concat(_batchItems).Distinct()
                .Where(item => all || item.IsSelected).ToList();
        }

        private IReadOnlyList<BatchFileItem> GetLegacyQuantityTargets()
        {
            var rows = GetSelectedBatchRows();
            return rows.Count == 0 ? _batchItems.ToList() : rows.Select(index => _batchItems[index]).ToList();
        }

        internal void RunBatchQuantityAction(Action<IReadOnlyList<BatchFileItem>> apply)
        {
            var items = GetBatchQuantityTargets(_batchQuantityScopeAll);
            if (items.Count == 0) return;
            var before = items.ToDictionary(item => item, item => item.Quantity);
            apply(items);
            var changed = items.Where(item => _batchItems.Contains(item) && item.Quantity != before[item])
                .Select(item => (Item: item, Before: before[item], After: item.Quantity)).ToList();
            if (changed.Count > 0) _lastBatchQuantityChange = changed;
            RefreshBatchQuantityToolbar();
        }

        internal void UndoBatchQuantityChange()
        {
            if (_lastBatchQuantityChange == null) return;
            foreach (var change in _lastBatchQuantityChange)
            {
                // 手工修改或已移除的行，保留现在的状态。
                if (_batchItems.Contains(change.Item) && change.Item.Quantity == change.After)
                    change.Item.Quantity = change.Before;
            }
            _lastBatchQuantityChange = null;
            dgvBatchFiles?.Refresh();
            RefreshAllCardsData();
            RefreshBatchQuantityToolbar();
        }

        private static int? CalculateBatchQuantity(BatchFileItem item, int delta, bool byPlates, string layout = null)
        {
            if (byPlates)
                return BatchQuantityExtractionService.TryAdjustQuantityByPlates(item.Quantity, layout ?? item.LayoutInfo,
                    delta, out int result, out _) ? result : (int?)null;
            int.TryParse(item.Quantity, out int quantity);
            return (int)Math.Max(1, Math.Min(int.MaxValue, (long)quantity + delta));
        }

        private static AntdUI.Label AddBatchQuantityPreview(Form form, int top, params AntdUI.Button[] buttons)
        {
            var preview = new AntdUI.Label
            {
                Location = new Point(20, top), Size = new Size(form.ClientSize.Width - 40, 105),
                Font = new Font("Microsoft YaHei UI", 8F), TextAlign = ContentAlignment.TopLeft,
                ForeColor = Color.FromArgb(51, 65, 85), BackColor = Color.FromArgb(240, 246, 255),
                Padding = new Padding(8, 5, 8, 5)
            };
            form.Controls.Add(preview);
            foreach (var button in buttons) button.Top = preview.Bottom + 9;
            form.ClientSize = new Size(form.ClientSize.Width, preview.Bottom + 56);
            return preview;
        }

        private static void PreviewBatchQuantities(AntdUI.Label preview, IReadOnlyList<BatchFileItem> items,
            Func<BatchFileItem, int?> newQuantity)
        {
            var results = items.Select(item => (Item: item, Quantity: newQuantity(item))).ToList();
            var changes = results.Where(result => result.Quantity.HasValue).ToList();
            var lines = new List<string> { $"作用范围 {items.Count} 款" };
            lines.AddRange(changes.Take(3).Select(result =>
                $"第 {result.Item.Index} 行    {result.Item.Quantity} → {result.Quantity}"));
            int skipped = results.Count - changes.Count;
            if (skipped > 0) lines.Add($"{skipped} 款暂无布局数，将跳过。");
            else if (changes.Count > 3) lines.Add($"另有 {changes.Count - 3} 款。");
            preview.Text = string.Join("\n", lines);
        }

        private void ShowBatchQuantityPasteDialog(IReadOnlyList<BatchFileItem> items)
        {
            using var form = new Form
            {
                Text = "粘贴数量",
                ClientSize = new Size(375, 266),
                StartPosition = FormStartPosition.CenterParent,
                FormBorderStyle = FormBorderStyle.FixedDialog,
                MaximizeBox = false, MinimizeBox = false, ShowInTaskbar = false,
                BackColor = Color.White, Font = new Font("Microsoft YaHei UI", 9F)
            };
            var label = new AntdUI.Label
            {
                Text = $"按列表顺序粘贴 {items.Count} 个数量，每行一个。",
                Location = new Point(20, 10), Size = new Size(335, 24)
            };
            var input = new AntdUI.Input
            {
                Location = new Point(20, 36), Size = new Size(335, 74), Multiline = true,
                PlaceholderText = "例如 1000、1500（每行一个）"
            };
            try { input.Text = Clipboard.GetText(); }
            catch (System.Runtime.InteropServices.ExternalException ex)
            {
                LogHelper.Warn($"读取数量剪贴板失败：{ex.Message}");
            }
            var apply = CreateQuantityToolbarButton("btnApplyBatchQuantityPaste", "应用", 187, width: 80);
            apply.Type = AntdUI.TTypeMini.Primary;
            var cancel = CreateQuantityToolbarButton("btnCancelBatchQuantityPaste", "取消", 275, width: 80);
            cancel.DialogResult = DialogResult.Cancel;
            form.CancelButton = cancel;
            form.Controls.AddRange(new Control[] { label, input, apply, cancel });
            var preview = AddBatchQuantityPreview(form, 116, apply, cancel);
            int[] quantities = null;
            void RefreshPreview()
            {
                quantities = ParseBatchPasteQuantities(input.Text, items.Count);
                apply.Enabled = quantities != null;
                if (quantities == null)
                {
                    preview.Text = $"请输入 {items.Count} 个正整数。";
                    return;
                }
                var proposed = items.Select((item, index) => (item, quantity: quantities[index]))
                    .ToDictionary(pair => pair.item, pair => pair.quantity);
                PreviewBatchQuantities(preview, items, item => proposed[item]);
            }
            input.TextChanged += (s, e) => RefreshPreview();
            apply.Click += (s, e) => form.DialogResult = DialogResult.OK;
            form.Shown += (s, e) => input.Focus();
            RefreshPreview();
            if (form.ShowDialog(this) != DialogResult.OK || quantities == null) return;

            for (int i = 0; i < items.Count; i++)
            {
                if (_batchItems.Contains(items[i])) items[i].Quantity = quantities[i].ToString();
            }
            dgvBatchFiles?.Refresh();
            RefreshAllCardsData();
            AntdUI.Message.success(this, $"已粘贴 {items.Count} 款数量", autoClose: 2);
        }

        internal static int[] ParseBatchPasteQuantities(string text, int expected)
        {
            var values = (text ?? "").Split(new[] { '\r', '\n', '\t', ',', '，' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(value => value.Trim()).Where(value => value.Length > 0).ToArray();
            if (values.Length != expected || expected == 0) return null;
            var quantities = new int[values.Length];
            for (int i = 0; i < values.Length; i++)
            {
                if (!int.TryParse(values[i], out quantities[i]) || quantities[i] <= 0) return null;
            }
            return quantities;
        }
    }
}
