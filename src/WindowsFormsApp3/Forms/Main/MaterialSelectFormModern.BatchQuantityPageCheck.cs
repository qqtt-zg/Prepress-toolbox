using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using WindowsFormsApp3.Services;
using WindowsFormsApp3.Utils;

namespace WindowsFormsApp3
{
    public partial class MaterialSelectFormModern
    {
        private async Task CheckBatchQuantityAgainstPageCountAsync()
        {
            if (_batchPageCountCheckRunning) return;
            var files = GetBatchQuantityTargets(_batchQuantityScopeAll)
                .Select(item => (item.Index, item.FileName, item.FilePath)).ToList();
            if (files.Count == 0) return;

            string savedUnits = AppSettings.BatchExtractQuantityUnits;
            var units = BatchQuantityExtractionService.ParseUnits(savedUnits);
            _batchPageCountCheckRunning = true;
            _batchCheckPageCount.Text = "核对中…";
            RefreshBatchQuantityToolbar();
            try
            {
                var results = await Task.Run(() => BatchQuantityPageCheckService.Check(files, units));
                if (!IsDisposed && !Disposing) ShowBatchPageCountCheckResults(results, savedUnits);
            }
            catch (Exception ex)
            {
                LogHelper.Error("核对文件名编码数量与 PDF 页数失败", ex);
                if (!IsDisposed && !Disposing)
                    AntdUI.Message.error(this, "页数核对失败，请重试。", autoClose: 4);
            }
            finally
            {
                _batchPageCountCheckRunning = false;
                if (!IsDisposed && !Disposing)
                {
                    _batchCheckPageCount.Text = "核对页数";
                    RefreshBatchQuantityToolbar();
                }
            }
        }

        private void ShowBatchPageCountCheckResults(IReadOnlyList<BatchQuantityPageCheckResult> results, string units)
        {
            int matched = results.Count(result => result.Status == BatchQuantityPageCheckStatus.Match);
            int mismatched = results.Count(result => result.Status == BatchQuantityPageCheckStatus.Mismatch);
            int uncheckedCount = results.Count - matched - mismatched;
            using var dialog = new Form
            {
                Text = "文件名数量与 PDF 页数核对",
                ClientSize = new Size(760, 420),
                MinimumSize = new Size(620, 300),
                StartPosition = FormStartPosition.CenterParent,
                MinimizeBox = false,
                ShowInTaskbar = false,
                Font = new Font("Microsoft YaHei UI", 9F),
                Padding = new Padding(12),
                BackColor = Color.White
            };
            var title = new AntdUI.Label
            {
                Dock = DockStyle.Top, Height = 42,
                Text = $"共 {results.Count} 款   一致 {matched}   不一致 {mismatched}   未核对 {uncheckedCount}\n提取单位：{units}",
                ForeColor = Color.FromArgb(38, 65, 102)
            };
            var table = new AntdUI.Table
            {
                Dock = DockStyle.Fill, Bordered = true, VisibleHeader = true, FixedHeader = true,
                Columns = new AntdUI.ColumnCollection
                {
                    new AntdUI.Column("Row", "#", AntdUI.ColumnAlign.Center) { Width = "40" },
                    new AntdUI.Column("File", "文件名", AntdUI.ColumnAlign.Left) { Width = "235" },
                    new AntdUI.Column("Encoded", "编码数量", AntdUI.ColumnAlign.Center) { Width = "90" },
                    new AntdUI.Column("Pages", "PDF 页数", AntdUI.ColumnAlign.Center) { Width = "75" },
                    new AntdUI.Column("Result", "结果", AntdUI.ColumnAlign.Center) { Width = "70" },
                    new AntdUI.Column("Detail", "说明", AntdUI.ColumnAlign.Left) { Width = "180" }
                },
                DataSource = results.Select(result => new
                {
                    Row = result.RowNumber,
                    File = result.FileName,
                    Encoded = result.EncodedQuantity ?? "—",
                    Pages = result.PageCount?.ToString() ?? "—",
                    Result = result.Status == BatchQuantityPageCheckStatus.Match ? "一致"
                        : result.Status == BatchQuantityPageCheckStatus.Mismatch ? "不一致" : "未核对",
                    result.Detail
                }).ToArray()
            };
            var footer = new Panel { Dock = DockStyle.Bottom, Height = 38 };
            var close = new AntdUI.Button
            {
                Text = "关闭", Dock = DockStyle.Right, Width = 80,
                Type = AntdUI.TTypeMini.Primary, DialogResult = DialogResult.Cancel
            };
            footer.Controls.Add(close);
            dialog.CancelButton = close;
            dialog.Controls.Add(table);
            dialog.Controls.Add(title);
            dialog.Controls.Add(footer);
            dialog.ShowDialog(this);
        }
    }
}
