using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Forms;
using Newtonsoft.Json;
using WindowsFormsApp3.Models;
using WindowsFormsApp3.UI;
using WindowsFormsApp3.Utils;

namespace WindowsFormsApp3
{
    public partial class MaterialSelectFormModern
    {
        private const string BatchColumnWidthsKey = "MaterialFormBatchColumnWidths";
        private Dictionary<string, int> _defaultBatchColumnWidths;
        private Dictionary<string, int> _savedBatchColumnWidths;

        private void InitializeBatchColumnWidths(DataGridView grid)
        {
            if (_defaultBatchColumnWidths == null)
            {
                _defaultBatchColumnWidths = ReadGridColumnWidths(grid);
                try
                {
                    var json = AppSettings.GetValue<string>(BatchColumnWidthsKey);
                    if (!string.IsNullOrWhiteSpace(json))
                        _savedBatchColumnWidths = JsonConvert.DeserializeObject<Dictionary<string, int>>(json);
                }
                catch (JsonException ex)
                {
                    LogHelper.Warn($"批量列表列宽配置无效，使用默认宽度：{ex.Message}");
                }
            }

            // 和卡片布局一致，默认文件名列占用其余宽度，之后各列均可手动拖动。
            int cardWidth = Math.Max(460, pnlCardsContainer.ClientSize.Width - 20);
            grid.Width = cardWidth - 2;
            ApplyBatchColumnWidths(grid);
            grid.ColumnWidthChanged += (s, e) => UpdateBatchGridHeight(grid);
            int previousWidth = grid.ClientSize.Width;
            var fileName = grid.Columns.Cast<DataGridViewColumn>().Single(c => c.DataPropertyName == nameof(BatchFileItem.FileName));
            grid.SizeChanged += (s, e) =>
            {
                int width = grid.ClientSize.Width;
                if (width == previousWidth) return;
                bool fitFileName = _savedBatchColumnWidths == null && fileName.Width == DefaultFileNameWidth(previousWidth, fileName);
                previousWidth = width;
                if (fitFileName) fileName.Width = DefaultFileNameWidth(width, fileName);
                UpdateBatchGridHeight(grid);
            };
        }

        private static Dictionary<string, int> ReadGridColumnWidths(DataGridView grid)
        {
            return grid.Columns.Cast<DataGridViewColumn>().ToDictionary(c => c.DataPropertyName, c => c.Width);
        }

        private int DefaultFileNameWidth(int gridWidth, DataGridViewColumn column)
        {
            int fixedWidth = _defaultBatchColumnWidths.Where(pair => pair.Key != nameof(BatchFileItem.FileName))
                .Sum(pair => pair.Value);
            return Math.Max(column.MinimumWidth, gridWidth - fixedWidth);
        }

        private void ApplyBatchColumnWidths(DataGridView grid)
        {
            foreach (DataGridViewColumn column in grid.Columns)
            {
                string key = column.DataPropertyName;
                int width = key == nameof(BatchFileItem.FileName)
                    ? DefaultFileNameWidth(grid.ClientSize.Width, column) : _defaultBatchColumnWidths[key];
                if (_savedBatchColumnWidths != null && _savedBatchColumnWidths.TryGetValue(key, out int saved)
                    && saved >= column.MinimumWidth && saved <= 65536)
                    width = saved;
                column.Width = width;
            }
        }

        private void ShowBatchColumnWidthMenu(DataGridView grid)
        {
            var items = new[]
            {
                new ContextMenuItemSpec("save-widths", "保存当前列宽"),
                new ContextMenuItemSpec("reset-widths", "恢复默认列宽")
            };
            AntdUiContextMenuRenderer.Show(new ContextMenuRequest(grid, items) { UseMousePosition = true }, item =>
            {
                if (!grid.IsDisposed) SaveBatchColumnWidths(grid, item.Id == "reset-widths");
            });
        }

        internal void SaveBatchColumnWidths(DataGridView grid, bool restoreDefaults)
        {
            _savedBatchColumnWidths = restoreDefaults ? null : ReadGridColumnWidths(grid);
            AppSettings.SetValue(BatchColumnWidthsKey, _savedBatchColumnWidths == null
                ? string.Empty : JsonConvert.SerializeObject(_savedBatchColumnWidths));
            AppSettings.Save();

            // 同步当前所有组，包括已折叠的组；直接改列宽以保留行选择和编辑状态。
            foreach (var card in pnlCardsContainer.Controls.Cast<Control>())
            {
                foreach (var groupGrid in card.Controls.OfType<DataGridView>())
                    ApplyBatchColumnWidths(groupGrid);
            }
        }
    }
}
