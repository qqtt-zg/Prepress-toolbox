using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Ookii.Dialogs.WinForms;
using WindowsFormsApp3.Helpers;
using WindowsFormsApp3.Services;
using WindowsFormsApp3.Utils;

namespace WindowsFormsApp3.Forms.Panels
{
    /// <summary>
    /// PDF 合并与拆分一体化面板
    /// 1. 合并 PDF：多款文件合批生成单个待处理 PDF，支持按需从内容识别成品尺寸并按成品尺寸排序，自动保存合并账本
    /// 2. 拆分 PDF：拖入处理完的大 PDF 自动恢复原文件名清单，支持前缀/后缀/查找替换批量改名，亦完全兼容粘贴或导入 Excel 拆分
    /// </summary>
    public partial class PdfSplitPanel : BasePanelControl
    {
        public override string PanelKey => "pdf_split";
        public override string DisplayName => "PDF拆分";
        public override string IconName => "FileSplitOutlined";

        private enum PanelMode
        {
            Merge,
            Split
        }

        /// <summary>
        /// 拆分页每一行的内部状态（记录原文件名与是否被用户单独手动改名）
        /// </summary>
        private class SplitRowMeta
        {
            public string OriginalFileName { get; set; }
            public bool HasManualOverride { get; set; }
            public string ManualFileName { get; set; }
        }

        private PdfSplitService _pdfSplitService;
        private PdfSplitExcelHelper _excelHelper;

        private PanelMode _currentMode = PanelMode.Merge;

        // 合并视图状态
        private readonly List<PdfMergeFileItem> _mergeItems = new List<PdfMergeFileItem>();
        private bool _isFinishedSizeColumnActive;
        private bool? _finishedSizeSortAscending; // null=未按成品尺寸排序，true=升序，false=降序
        private string _lastMergedPdfPath;
        private CancellationTokenSource _mergeCts;
        private bool _isMergeBusy;

        // 拆分视图状态
        private string _currentPdfPath;
        private List<PageRangeInfo> _currentPageRanges;
        private CancellationTokenSource _splitCts;
        private bool _isRecalculating;
        private bool _isUpdatingRenameInputs;

        public PdfSplitPanel()
        {
            InitializeComponent();
            InitializeOutputModeOptions();
            InitializeDragDrop();
            InitializeMergeGridEventsAndMenu();
            InitializeSplitGridEventsAndMenu();
            SwitchMode(PanelMode.Merge);
        }

        private void InitializeOutputModeOptions()
        {
            _cmbSplitOutputMode.Items.Clear();
            _cmbSplitOutputMode.Items.Add("源文件旁「已拆分」文件夹");
            _cmbSplitOutputMode.Items.Add("每次手动选择保存目录");
            _cmbSplitOutputMode.Items.Add("源文件同一目录");
            _cmbSplitOutputMode.SelectedIndex = 0;
        }

        protected override void InitializePanel()
        {
            base.InitializePanel();

            _pdfSplitService = new PdfSplitService();
            _excelHelper = new PdfSplitExcelHelper();
            _currentPageRanges = new List<PageRangeInfo>();
            _isRecalculating = false;

            RefreshTopHistoryHint();
            RefreshMergeGrid();
        }

        private void EnsureServices()
        {
            if (_pdfSplitService == null)
                _pdfSplitService = new PdfSplitService();
            if (_excelHelper == null)
                _excelHelper = new PdfSplitExcelHelper();
            if (_currentPageRanges == null)
                _currentPageRanges = new List<PageRangeInfo>();
        }

        #region 顶部模式切换

        private void BtnModeMerge_Click(object sender, EventArgs e)
        {
            SwitchMode(PanelMode.Merge);
        }

        private void BtnModeSplit_Click(object sender, EventArgs e)
        {
            SwitchMode(PanelMode.Split);
        }

        private void SwitchMode(PanelMode mode)
        {
            _currentMode = mode;
            bool isMerge = mode == PanelMode.Merge;

            _mergePagePanel.Visible = isMerge;
            _splitPagePanel.Visible = !isMerge;

            ApplySegmentTabStyle(_btnModeMerge, isMerge);
            ApplySegmentTabStyle(_btnModeSplit, !isMerge);
        }

        private static void ApplySegmentTabStyle(AntdUI.Button btn, bool active)
        {
            btn.Tag = "custom_style";
            if (active)
            {
                btn.Type = AntdUI.TTypeMini.Default;
                btn.DefaultBack = Color.White;
                btn.DefaultBorderColor = Color.FromArgb(203, 213, 225);
                btn.BorderWidth = 1f;
                btn.ForeColor = Color.FromArgb(22, 119, 255);
            }
            else
            {
                btn.Type = AntdUI.TTypeMini.Default;
                btn.DefaultBack = Color.Transparent;
                btn.DefaultBorderColor = Color.Transparent;
                btn.BorderWidth = 0f;
                btn.ForeColor = Color.FromArgb(71, 85, 105);
            }
        }

        private void RefreshTopHistoryHint()
        {
            var latest = PdfMergeManifestHelper.GetLatestManifest();
            if (latest != null && latest.Items != null && latest.Items.Count > 0)
            {
                _lblTopHint.Text = $"✓ 已记住最近合批：{latest.MergedFileName}（{latest.Items.Count} 个文件）";
                _lblTopHint.ForeColor = Color.FromArgb(4, 120, 87);
            }
            else
            {
                _lblTopHint.Text = "支持直接将 PDF 拖入窗口";
                _lblTopHint.ForeColor = Color.FromArgb(107, 114, 128);
            }
        }

        #endregion

        #region 拖拽与右键菜单初始化

        private void InitializeDragDrop()
        {
            // 合并区拖拽
            _dgvMerge.AllowDrop = true;
            _mergeEmptyCard.AllowDrop = true;
            _lblMergeEmptyHint.AllowDrop = true;
            _mergeGridContainer.AllowDrop = true;

            _dgvMerge.DragEnter += Merge_DragEnter;
            _dgvMerge.DragDrop += Merge_DragDrop;
            _mergeEmptyCard.DragEnter += Merge_DragEnter;
            _mergeEmptyCard.DragDrop += Merge_DragDrop;
            _lblMergeEmptyHint.DragEnter += Merge_DragEnter;
            _lblMergeEmptyHint.DragDrop += Merge_DragDrop;
            _mergeGridContainer.DragEnter += Merge_DragEnter;
            _mergeGridContainer.DragDrop += Merge_DragDrop;

            // 拆分区拖拽
            _txtPdfPath.AllowDrop = true;
            _dgvPreview.AllowDrop = true;
            _splitSourcePanel.AllowDrop = true;

            _txtPdfPath.DragEnter += Split_DragEnter;
            _txtPdfPath.DragDrop += Split_DragDrop;
            _dgvPreview.DragEnter += Split_DragEnter;
            _dgvPreview.DragDrop += Split_DragDrop;
            _splitSourcePanel.DragEnter += Split_DragEnter;
            _splitSourcePanel.DragDrop += Split_DragDrop;
        }

        private void InitializeMergeGridEventsAndMenu()
        {
            _dgvMerge.ColumnHeaderMouseClick += DgvMerge_ColumnHeaderMouseClick;
            _dgvMerge.KeyDown += DgvMerge_KeyDown;

            var menu = new ContextMenuStrip();
            menu.Items.Add(new ToolStripMenuItem("添加 PDF (&A)", null, (s, e) => BtnAddMergePdfs_Click(s, e)));
            menu.Items.Add(new ToolStripMenuItem("识别成品尺寸 (&D)", null, (s, e) => BtnDetectFinishedSize_Click(s, e)));
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(new ToolStripMenuItem("上移 (&U)", null, (s, e) => MoveSelectedMergeRow(-1)));
            menu.Items.Add(new ToolStripMenuItem("下移 (&W)", null, (s, e) => MoveSelectedMergeRow(1)));
            menu.Items.Add(new ToolStripMenuItem("移除选中项 (&R)\tDelete", null, (s, e) => RemoveSelectedMergeRows()));
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(new ToolStripMenuItem("清空列表 (&C)", null, (s, e) => BtnClearMerge_Click(s, e)));
            _dgvMerge.ContextMenuStrip = menu;
        }

        private void InitializeSplitGridEventsAndMenu()
        {
            _dgvPreview.CellValueChanged += DgvPreview_CellValueChanged;
            _dgvPreview.RowsRemoved += DgvPreview_RowsRemoved;
            _dgvPreview.KeyDown += DgvPreview_KeyDown;

            var contextMenu = new ContextMenuStrip();
            contextMenu.Items.Add(new ToolStripMenuItem("粘贴数据 (&V)\tCtrl+V", null, (s, e) => PasteFromClipboard()));
            contextMenu.Items.Add(new ToolStripSeparator());
            contextMenu.Items.Add(new ToolStripMenuItem("添加行 (&A)", null, (s, e) => AddNewRow()));
            contextMenu.Items.Add(new ToolStripMenuItem("删除选中行 (&D)\tDelete", null, (s, e) => DeleteSelectedRows()));
            contextMenu.Items.Add(new ToolStripSeparator());
            contextMenu.Items.Add(new ToolStripMenuItem("清空表格 (&C)", null, (s, e) => ClearTable()));

            _dgvPreview.ContextMenuStrip = contextMenu;
        }

        #endregion

        #region 1. 合并 PDF 视图逻辑

        private void Merge_DragEnter(object sender, DragEventArgs e)
        {
            if (_isMergeBusy)
            {
                e.Effect = DragDropEffects.None;
                return;
            }

            if (e.Data.GetDataPresent(DataFormats.FileDrop))
            {
                string[] files = (string[])e.Data.GetData(DataFormats.FileDrop);
                if (files != null && files.Any(f => File.Exists(f) && Path.GetExtension(f).Equals(".pdf", StringComparison.OrdinalIgnoreCase)))
                {
                    e.Effect = DragDropEffects.Copy;
                    return;
                }
            }
            e.Effect = DragDropEffects.None;
        }

        private void Merge_DragDrop(object sender, DragEventArgs e)
        {
            if (_isMergeBusy || !e.Data.GetDataPresent(DataFormats.FileDrop))
                return;

            string[] files = (string[])e.Data.GetData(DataFormats.FileDrop);
            if (files == null || files.Length == 0)
                return;

            var pdfFiles = files
                .Where(f => File.Exists(f) && Path.GetExtension(f).Equals(".pdf", StringComparison.OrdinalIgnoreCase))
                .ToList();

            if (pdfFiles.Count > 0)
            {
                AddMergeFiles(pdfFiles);
            }
        }

        private void BtnAddMergePdfs_Click(object sender, EventArgs e)
        {
            if (_isMergeBusy)
                return;

            using (var dialog = new OpenFileDialog())
            {
                dialog.Filter = "PDF 文件|*.pdf";
                dialog.Title = "选择要合并的多个 PDF 文件";
                dialog.Multiselect = true;

                if (dialog.ShowDialog() == DialogResult.OK && dialog.FileNames.Length > 0)
                {
                    AddMergeFiles(dialog.FileNames);
                }
            }
        }

        private void AddMergeFiles(IEnumerable<string> pdfPaths)
        {
            EnsureServices();

            int addedCount = 0;
            foreach (string path in pdfPaths)
            {
                if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
                    continue;

                var item = _pdfSplitService.ReadMergeItemInfo(path);
                if (item != null && item.PageCount > 0)
                {
                    _mergeItems.Add(item);
                    addedCount++;
                }
            }

            if (addedCount == 0)
            {
                ShowWarning("未读取到有效的 PDF 文件（请确认文件未损坏且页数大于 0）。");
                return;
            }

            // 首次添加时自动设置默认保存目录和默认合并文件名
            if (string.IsNullOrWhiteSpace(_txtMergeOutputDir.Text) && _mergeItems.Count > 0)
            {
                _txtMergeOutputDir.Text = Path.GetDirectoryName(_mergeItems[0].FilePath) ?? string.Empty;
            }
            if (string.IsNullOrWhiteSpace(_txtMergeOutputName.Text))
            {
                _txtMergeOutputName.Text = $"合批待处理_{DateTime.Now:HHmm}.pdf";
            }

            _finishedSizeSortAscending = null;
            _mergeResultBanner.Visible = false;
            RefreshMergeGrid();

            _lblMergeStatus.Text = $"已添加 {addedCount} 个 PDF（共 {_mergeItems.Count} 个文件），可直接合并或点击「识别成品尺寸」";
            _lblMergeStatus.ForeColor = Color.FromArgb(0, 120, 215);
        }

        private async void BtnDetectFinishedSize_Click(object sender, EventArgs e)
        {
            EnsureServices();
            if (_isMergeBusy)
                return;

            if (_mergeItems.Count == 0)
            {
                ShowWarning("请先添加需要合并的 PDF 文件。");
                return;
            }

            // 点击识别按钮后才展开「成品尺寸」列
            _isFinishedSizeColumnActive = true;
            ColumnMergeFinishedSize.Visible = true;
            _finishedSizeSortAscending = null;
            UpdateFinishedSizeSortHeaders();

            foreach (var item in _mergeItems)
            {
                item.IsFinishedSizeDetected = false;
                item.FinishedSize = null;
            }
            RefreshMergeGrid(isScanning: true);

            SetMergeBusyState(true, "正在从 PDF 内容识别成品尺寸...");
            _mergeProgressBar.Value = 0;
            _mergeCts = new CancellationTokenSource();

            try
            {
                int total = _mergeItems.Count;
                for (int i = 0; i < total; i++)
                {
                    _mergeCts.Token.ThrowIfCancellationRequested();

                    var item = _mergeItems[i];
                    var detectedSize = await Task.Run(
                        () => _pdfSplitService.DetectFinishedSizeFromContentAsync(item.FilePath, _mergeCts.Token),
                        _mergeCts.Token);

                    item.FinishedSize = detectedSize;
                    item.IsFinishedSizeDetected = true;

                    _mergeProgressBar.Value = (int)((double)(i + 1) / total * 100);
                    _lblMergeStatus.Text = $"正在识别成品尺寸 ({i + 1}/{total}): {item.FileName}";
                    RefreshMergeGrid(isScanning: i < total - 1);
                }

                int detectedCount = _mergeItems.Count(x => x.FinishedSize.HasValue);
                _btnSortByFinishedSize.Visible = true;
                _btnDetectFinishedSize.Text = "重新识别成品尺寸";

                _lblMergeStatus.Text = $"识别完成：从内容提取到 {detectedCount}/{_mergeItems.Count} 个成品尺寸，可点击「按成品尺寸排序」";
                _lblMergeStatus.ForeColor = detectedCount > 0 ? Color.FromArgb(4, 120, 87) : Color.DarkOrange;
            }
            catch (OperationCanceledException)
            {
                _lblMergeStatus.Text = "已取消成品尺寸识别";
                _lblMergeStatus.ForeColor = Color.DarkOrange;
                RefreshMergeGrid();
            }
            catch (Exception ex)
            {
                LogHelper.Error($"识别成品尺寸失败: {ex.Message}");
                _lblMergeStatus.Text = $"识别成品尺寸出错: {ex.Message}";
                _lblMergeStatus.ForeColor = Color.Red;
            }
            finally
            {
                SetMergeBusyState(false);
                _mergeCts?.Dispose();
                _mergeCts = null;
            }
        }

        private void BtnSortByFinishedSize_Click(object sender, EventArgs e)
        {
            SortMergeByFinishedSize();
        }

        private void DgvMerge_ColumnHeaderMouseClick(object sender, DataGridViewCellMouseEventArgs e)
        {
            if (_isMergeBusy || e.ColumnIndex < 0)
                return;

            if (_dgvMerge.Columns[e.ColumnIndex] == ColumnMergeFinishedSize && _isFinishedSizeColumnActive)
            {
                SortMergeByFinishedSize();
            }
        }

        private void SortMergeByFinishedSize()
        {
            if (_isMergeBusy || !_isFinishedSizeColumnActive || _mergeItems.Count < 2)
                return;

            bool nextAsc = !(_finishedSizeSortAscending ?? false);
            _finishedSizeSortAscending = nextAsc;

            var sorted = PdfSplitService.SortMergeItemsByFinishedSize(_mergeItems, nextAsc);
            _mergeItems.Clear();
            _mergeItems.AddRange(sorted);

            UpdateFinishedSizeSortHeaders();
            RefreshMergeGrid();

            _lblMergeStatus.Text = nextAsc
                ? "已按成品尺寸从小到大排序，同尺寸文件已自动相邻排在一起"
                : "已按成品尺寸从大到小排序，同尺寸文件已自动相邻排在一起";
            _lblMergeStatus.ForeColor = Color.FromArgb(4, 120, 87);
        }

        private void UpdateFinishedSizeSortHeaders()
        {
            string arrow = _finishedSizeSortAscending == true ? " ↑" : (_finishedSizeSortAscending == false ? " ↓" : "");
            ColumnMergeFinishedSize.HeaderText = string.IsNullOrEmpty(arrow)
                ? "成品尺寸 (内容) ⇅"
                : $"成品尺寸 (内容){arrow}";
            _btnSortByFinishedSize.Text = string.IsNullOrEmpty(arrow)
                ? "按成品尺寸排序"
                : $"成品尺寸排序{arrow}";

            // 激活态使用柔和浅紫高亮，不与底部「合并为一个 PDF」主按钮争抢视觉焦点
            _btnSortByFinishedSize.Tag = "custom_style";
            if (_finishedSizeSortAscending.HasValue)
            {
                _btnSortByFinishedSize.DefaultBack = Color.FromArgb(245, 243, 255);
                _btnSortByFinishedSize.DefaultBorderColor = Color.FromArgb(196, 181, 253);
                _btnSortByFinishedSize.ForeColor = Color.FromArgb(109, 40, 217);
            }
            else
            {
                _btnSortByFinishedSize.DefaultBack = Color.White;
                _btnSortByFinishedSize.DefaultBorderColor = Color.FromArgb(209, 217, 228);
                _btnSortByFinishedSize.ForeColor = Color.FromArgb(30, 41, 59);
            }
        }

        private void BtnSortByName_Click(object sender, EventArgs e)
        {
            if (_isMergeBusy || _mergeItems.Count < 2)
                return;

            _finishedSizeSortAscending = null;
            UpdateFinishedSizeSortHeaders();
            _mergeItems.Sort((a, b) => StringComparer.CurrentCultureIgnoreCase.Compare(a.FileName, b.FileName));
            RefreshMergeGrid();

            _lblMergeStatus.Text = "已按原文件名顺序排列";
            _lblMergeStatus.ForeColor = Color.FromArgb(0, 120, 215);
        }

        private void BtnMoveUpMerge_Click(object sender, EventArgs e)
        {
            MoveSelectedMergeRow(-1);
        }

        private void BtnMoveDownMerge_Click(object sender, EventArgs e)
        {
            MoveSelectedMergeRow(1);
        }

        private void MoveSelectedMergeRow(int delta)
        {
            if (_isMergeBusy || _dgvMerge.CurrentRow == null)
                return;

            int idx = _dgvMerge.CurrentRow.Index;
            int target = idx + delta;
            if (idx < 0 || idx >= _mergeItems.Count || target < 0 || target >= _mergeItems.Count)
                return;

            var tmp = _mergeItems[idx];
            _mergeItems[idx] = _mergeItems[target];
            _mergeItems[target] = tmp;

            _finishedSizeSortAscending = null;
            UpdateFinishedSizeSortHeaders();
            RefreshMergeGrid();

            if (target >= 0 && target < _dgvMerge.Rows.Count)
            {
                _dgvMerge.ClearSelection();
                _dgvMerge.Rows[target].Selected = true;
                _dgvMerge.CurrentCell = _dgvMerge.Rows[target].Cells[1];
            }
        }

        private void BtnRemoveMerge_Click(object sender, EventArgs e)
        {
            RemoveSelectedMergeRows();
        }

        private void DgvMerge_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Delete && !_isMergeBusy)
            {
                RemoveSelectedMergeRows();
                e.Handled = true;
            }
        }

        private void RemoveSelectedMergeRows()
        {
            if (_isMergeBusy || _dgvMerge.SelectedRows.Count == 0)
                return;

            var indices = _dgvMerge.SelectedRows
                .Cast<DataGridViewRow>()
                .Select(r => r.Index)
                .Where(i => i >= 0 && i < _mergeItems.Count)
                .Distinct()
                .OrderByDescending(i => i)
                .ToList();

            foreach (int idx in indices)
            {
                _mergeItems.RemoveAt(idx);
            }

            if (_mergeItems.Count == 0)
            {
                ResetFinishedSizeColumnState();
            }

            RefreshMergeGrid();
        }

        private void BtnClearMerge_Click(object sender, EventArgs e)
        {
            if (_isMergeBusy)
                return;

            _mergeItems.Clear();
            _mergeResultBanner.Visible = false;
            ResetFinishedSizeColumnState();
            RefreshMergeGrid();

            _lblMergeStatus.Text = "合并列表已清空";
            _lblMergeStatus.ForeColor = Color.Gray;
        }

        private void ResetFinishedSizeColumnState()
        {
            _isFinishedSizeColumnActive = false;
            _finishedSizeSortAscending = null;
            ColumnMergeFinishedSize.Visible = false;
            _btnSortByFinishedSize.Visible = false;
            _btnDetectFinishedSize.Text = "识别成品尺寸";
            UpdateFinishedSizeSortHeaders();
        }

        private void BtnChangeMergeDir_Click(object sender, EventArgs e)
        {
            if (_isMergeBusy)
                return;

            using (var dialog = new VistaFolderBrowserDialog())
            {
                dialog.Description = "选择合并 PDF 的保存目录";
                dialog.UseDescriptionForTitle = true;
                if (!string.IsNullOrWhiteSpace(_txtMergeOutputDir.Text) && Directory.Exists(_txtMergeOutputDir.Text))
                {
                    dialog.SelectedPath = _txtMergeOutputDir.Text;
                }

                if (dialog.ShowDialog() == DialogResult.OK)
                {
                    _txtMergeOutputDir.Text = dialog.SelectedPath;
                }
            }
        }

        private void RefreshMergeGrid(bool isScanning = false)
        {
            bool hasItems = _mergeItems.Count > 0;
            _mergeGridContainer.Padding = hasItems ? Padding.Empty : new Padding(14);
            _mergeEmptyCard.Visible = !hasItems;
            _dgvMerge.Visible = hasItems;

            _dgvMerge.Rows.Clear();

            int curPage = 1;
            int totalPages = 0;

            // 为按成品尺寸排序后的相邻同尺寸组分配柔和分组色，方便一眼核对同尺寸批次
            var groupColorPalette = new[]
            {
                Color.FromArgb(245, 250, 255),
                Color.FromArgb(247, 245, 255),
                Color.FromArgb(243, 252, 247)
            };
            var sizeGroupIndexMap = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

            for (int i = 0; i < _mergeItems.Count; i++)
            {
                var item = _mergeItems[i];
                int pages = Math.Max(1, item.PageCount);
                int startPage = curPage;
                int endPage = curPage + pages - 1;
                curPage = endPage + 1;
                totalPages += pages;

                string finishedText = item.IsFinishedSizeDetected
                    ? (item.FinishedSize.HasValue ? PitStopFinishedSizeService.Format(item.FinishedSize.Value) : "未识别")
                    : (isScanning ? "识别中..." : "待识别");

                int rowIndex = _dgvMerge.Rows.Add(
                    (i + 1).ToString(),
                    item.FileName,
                    item.PageSizeText,
                    finishedText,
                    $"{pages} 页",
                    $"P{startPage} - P{endPage}"
                );

                var row = _dgvMerge.Rows[rowIndex];
                row.Tag = item;

                if (_isFinishedSizeColumnActive)
                {
                    var sizeCell = row.Cells[ColumnMergeFinishedSize.Index];
                    if (item.IsFinishedSizeDetected && !item.FinishedSize.HasValue)
                    {
                        sizeCell.Style.ForeColor = Color.FromArgb(217, 119, 6);
                    }
                    else if (item.IsFinishedSizeDetected && item.FinishedSize.HasValue)
                    {
                        sizeCell.Style.ForeColor = Color.FromArgb(109, 40, 217);
                        if (_finishedSizeSortAscending.HasValue)
                        {
                            string key = finishedText;
                            if (!sizeGroupIndexMap.TryGetValue(key, out int groupIdx))
                            {
                                groupIdx = sizeGroupIndexMap.Count;
                                sizeGroupIndexMap[key] = groupIdx;
                            }
                            row.DefaultCellStyle.BackColor = groupColorPalette[groupIdx % groupColorPalette.Length];
                        }
                    }
                }
            }

            // 更新统计文本
            if (!_isFinishedSizeColumnActive)
            {
                _lblMergeStats.Text = $"{_mergeItems.Count} 个文件 · 共 {totalPages} 页";
            }
            else
            {
                int detected = _mergeItems.Count(x => x.IsFinishedSizeDetected && x.FinishedSize.HasValue);
                int undetected = _mergeItems.Count(x => x.IsFinishedSizeDetected && !x.FinishedSize.HasValue);
                _lblMergeStats.Text = $"{_mergeItems.Count} 个文件 · 共 {totalPages} 页 · 已识别 {detected} / 未识别 {undetected}";
            }
        }

        private async void BtnExecuteMerge_Click(object sender, EventArgs e)
        {
            EnsureServices();
            if (_isMergeBusy)
                return;

            if (_mergeItems.Count == 0)
            {
                ShowWarning("请先添加需要合并的 PDF 文件。");
                return;
            }

            string outputDir = _txtMergeOutputDir.Text?.Trim();
            if (string.IsNullOrWhiteSpace(outputDir))
            {
                outputDir = Path.GetDirectoryName(_mergeItems[0].FilePath);
            }
            if (string.IsNullOrWhiteSpace(outputDir))
            {
                ShowWarning("请先选择合并文件的保存目录。");
                return;
            }

            string rawName = _txtMergeOutputName.Text?.Trim();
            if (string.IsNullOrWhiteSpace(rawName))
            {
                rawName = $"合批待处理_{DateTime.Now:HHmm}.pdf";
            }
            string cleanName = PdfMergeManifestHelper.EnsurePdfExtension(
                PdfMergeManifestHelper.SanitizeFileName(PdfMergeManifestHelper.StripPdfExtension(rawName)));
            string outputPath = Path.Combine(outputDir, cleanName);

            var snapshot = _mergeItems.ToList();

            SetMergeBusyState(true, "正在合并 PDF 并写入拆分账本...");
            _mergeProgressBar.Value = 0;
            _mergeCts = new CancellationTokenSource();

            try
            {
                var result = await Task.Run(() => _pdfSplitService.MergePdfFiles(
                    snapshot,
                    outputPath,
                    _mergeCts.Token,
                    (current, total, message) =>
                    {
                        if (!IsDisposed && IsHandleCreated)
                        {
                            BeginInvoke(new Action(() =>
                            {
                                _mergeProgressBar.Value = (int)((double)current / total * 100);
                                _lblMergeStatus.Text = message;
                            }));
                        }
                    }), _mergeCts.Token);

                if (result.Success)
                {
                    _lastMergedPdfPath = result.OutputPath;
                    _lblMergeResultInfo.Text = $"✓ 合并完成：{Path.GetFileName(result.OutputPath)}（{result.MergedFileCount} 个文件，共 {result.TotalPages} 页）· 已保存拆分账本";
                    _mergeResultBanner.Visible = true;
                    _lblMergeStatus.Text = $"合并完成：{result.OutputPath}";
                    _lblMergeStatus.ForeColor = Color.FromArgb(4, 120, 87);
                    RefreshTopHistoryHint();
                }
                else
                {
                    _lblMergeStatus.Text = $"合并失败：{result.ErrorMessage}";
                    _lblMergeStatus.ForeColor = Color.Red;
                    ShowError($"合并 PDF 失败：\n{result.ErrorMessage}");
                }
            }
            catch (OperationCanceledException)
            {
                _lblMergeStatus.Text = "合并操作已取消";
                _lblMergeStatus.ForeColor = Color.DarkOrange;
            }
            catch (Exception ex)
            {
                LogHelper.Error($"合并 PDF 异常: {ex.Message}");
                _lblMergeStatus.Text = $"合并失败：{ex.Message}";
                _lblMergeStatus.ForeColor = Color.Red;
                ShowError($"合并 PDF 失败：\n{ex.Message}");
            }
            finally
            {
                SetMergeBusyState(false);
                _mergeCts?.Dispose();
                _mergeCts = null;
            }
        }

        private void BtnCancelMerge_Click(object sender, EventArgs e)
        {
            if (_mergeCts != null && !_mergeCts.IsCancellationRequested)
            {
                _mergeCts.Cancel();
                _lblMergeStatus.Text = "正在取消...";
                _lblMergeStatus.ForeColor = Color.DarkOrange;
            }
        }

        private void SetMergeBusyState(bool busy, string statusText = null)
        {
            _isMergeBusy = busy;
            _btnExecuteMerge.Enabled = !busy;
            _btnAddMergePdfs.Enabled = !busy;
            _btnDetectFinishedSize.Enabled = !busy;
            _btnSortByFinishedSize.Enabled = !busy;
            _btnSortByName.Enabled = !busy;
            _btnMoveUpMerge.Enabled = !busy;
            _btnMoveDownMerge.Enabled = !busy;
            _btnRemoveMerge.Enabled = !busy;
            _btnClearMerge.Enabled = !busy;
            _btnChangeMergeDir.Enabled = !busy;
            _btnCancelMerge.Enabled = busy;

            if (!string.IsNullOrEmpty(statusText))
            {
                _lblMergeStatus.Text = statusText;
                _lblMergeStatus.ForeColor = Color.FromArgb(0, 120, 215);
            }
        }

        private void BtnOpenMergedFile_Click(object sender, EventArgs e)
        {
            if (string.IsNullOrWhiteSpace(_lastMergedPdfPath) || !File.Exists(_lastMergedPdfPath))
            {
                ShowWarning("合并文件不存在或已被移动。");
                return;
            }

            try
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = _lastMergedPdfPath,
                    UseShellExecute = true
                });
            }
            catch (Exception ex)
            {
                ShowError($"打开 PDF 失败: {ex.Message}");
            }
        }

        private void BtnOpenMergedFolder_Click(object sender, EventArgs e)
        {
            if (string.IsNullOrWhiteSpace(_lastMergedPdfPath))
                return;

            try
            {
                if (File.Exists(_lastMergedPdfPath))
                {
                    Process.Start("explorer.exe", $"/select,\"{_lastMergedPdfPath}\"");
                }
                else
                {
                    string dir = Path.GetDirectoryName(_lastMergedPdfPath);
                    if (!string.IsNullOrEmpty(dir) && Directory.Exists(dir))
                    {
                        Process.Start("explorer.exe", $"\"{dir}\"");
                    }
                }
            }
            catch (Exception ex)
            {
                ShowError($"打开文件夹失败: {ex.Message}");
            }
        }

        private void BtnGoToSplitAfterMerge_Click(object sender, EventArgs e)
        {
            SwitchMode(PanelMode.Split);
            if (!string.IsNullOrWhiteSpace(_lastMergedPdfPath) && File.Exists(_lastMergedPdfPath))
            {
                LoadPdfFile(_lastMergedPdfPath);
            }
        }

        #endregion

        #region 2. 拆分 PDF 视图逻辑（含自动载入账本与批量改名）

        private void Split_DragEnter(object sender, DragEventArgs e)
        {
            if (e.Data.GetDataPresent(DataFormats.FileDrop))
            {
                string[] files = (string[])e.Data.GetData(DataFormats.FileDrop);
                if (files != null && files.Length > 0)
                {
                    string ext = Path.GetExtension(files[0]).ToLowerInvariant();
                    if (ext == ".pdf" || ext == ".xlsx" || ext == ".xls" || ext == ".csv")
                    {
                        e.Effect = DragDropEffects.Copy;
                        return;
                    }
                }
            }
            e.Effect = DragDropEffects.None;
        }

        private void Split_DragDrop(object sender, DragEventArgs e)
        {
            if (!e.Data.GetDataPresent(DataFormats.FileDrop))
                return;

            string[] files = (string[])e.Data.GetData(DataFormats.FileDrop);
            if (files == null || files.Length == 0)
                return;

            string ext = Path.GetExtension(files[0]).ToLowerInvariant();
            if (ext == ".pdf")
            {
                LoadPdfFile(files[0]);
            }
            else if (ext == ".xlsx" || ext == ".xls" || ext == ".csv")
            {
                LoadExcelFile(files[0]);
            }
        }

        private void LoadPdfFile(string filePath)
        {
            EnsureServices();
            if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath))
                return;

            _currentPdfPath = filePath;
            _txtPdfPath.Text = _currentPdfPath;

            var pageCount = _pdfSplitService.GetSourcePageCount(_currentPdfPath);
            _lblSourcePageCount.Text = pageCount.HasValue
                ? $"共 {pageCount.Value} 页"
                : "无法读取页数";

            // 自动尝试从 PDF 内嵌属性或本地历史账本找回原文件名清单
            var manifest = PdfMergeManifestHelper.TryFindManifestForPdf(_currentPdfPath);
            if (manifest != null && manifest.Items != null && manifest.Items.Count > 0)
            {
                PopulateSplitGridItems(manifest.Items, replaceExisting: true);
                _lblAutoMatched.Visible = true;
                RecalculateRangesFromGrid();
                _lblStatus.Text = $"✓ 已自动载入合并清单（{manifest.Items.Count} 个原文件名），设置前缀/后缀或直接开始拆分";
                _lblStatus.ForeColor = Color.FromArgb(4, 120, 87);
                return;
            }

            _lblAutoMatched.Visible = false;
            RecalculateRangesFromGrid();
        }

        private void PopulateSplitGridItems(IEnumerable<SplitFileInfo> items, bool replaceExisting)
        {
            var rule = GetCurrentRenameRule();

            _isRecalculating = true;
            try
            {
                if (replaceExisting)
                {
                    _dgvPreview.Rows.Clear();
                }

                int rowNum = _dgvPreview.Rows.Count;
                foreach (var item in items)
                {
                    rowNum++;
                    string origName = PdfMergeManifestHelper.EnsurePdfExtension(
                        string.IsNullOrWhiteSpace(item.FileName) ? $"文件_{rowNum:D2}" : item.FileName);
                    string outputName = PdfMergeManifestHelper.ApplyRenameRule(origName, rule, rowNum);
                    int pages = item.PageCount > 0 ? item.PageCount : 1;

                    int rowIdx = _dgvPreview.Rows.Add(
                        rowNum.ToString(),
                        origName,
                        outputName,
                        pages.ToString(),
                        "",
                        ""
                    );

                    _dgvPreview.Rows[rowIdx].Tag = new SplitRowMeta
                    {
                        OriginalFileName = origName,
                        HasManualOverride = false
                    };
                }
            }
            finally
            {
                _isRecalculating = false;
            }
        }

        private PdfSplitRenameRule GetCurrentRenameRule()
        {
            return new PdfSplitRenameRule
            {
                Prefix = _txtPrefix.Text ?? string.Empty,
                Suffix = _txtSuffix.Text ?? string.Empty,
                FindText = _txtFindText.Text ?? string.Empty,
                ReplaceText = _txtReplaceText.Text ?? string.Empty
            };
        }

        private void RenameRuleInput_TextChanged(object sender, EventArgs e)
        {
            if (_isUpdatingRenameInputs)
                return;

            ApplyRenameRuleToGrid(clearManualOverrides: false);
        }

        private void BtnPresetOrig_Click(object sender, EventArgs e)
        {
            SetRenameInputs(string.Empty, string.Empty, string.Empty, string.Empty, clearManualOverrides: true);
        }

        private void BtnPresetPrefix_Click(object sender, EventArgs e)
        {
            SetRenameInputs("已处理_", string.Empty, string.Empty, string.Empty, clearManualOverrides: false);
        }

        private void BtnPresetSuffix_Click(object sender, EventArgs e)
        {
            SetRenameInputs(string.Empty, "_OK", string.Empty, string.Empty, clearManualOverrides: false);
        }

        private void BtnPresetImpose_Click(object sender, EventArgs e)
        {
            SetRenameInputs(string.Empty, "_待拼版", string.Empty, string.Empty, clearManualOverrides: false);
        }

        private void SetRenameInputs(string prefix, string suffix, string findText, string replaceText, bool clearManualOverrides)
        {
            _isUpdatingRenameInputs = true;
            try
            {
                _txtPrefix.Text = prefix;
                _txtSuffix.Text = suffix;
                _txtFindText.Text = findText;
                _txtReplaceText.Text = replaceText;
            }
            finally
            {
                _isUpdatingRenameInputs = false;
            }

            ApplyRenameRuleToGrid(clearManualOverrides);
        }

        private void ApplyRenameRuleToGrid(bool clearManualOverrides)
        {
            if (_dgvPreview.Rows.Count == 0)
                return;

            var rule = GetCurrentRenameRule();
            _isRecalculating = true;
            try
            {
                for (int i = 0; i < _dgvPreview.Rows.Count; i++)
                {
                    var row = _dgvPreview.Rows[i];
                    var meta = EnsureRowMeta(row, i);
                    if (clearManualOverrides)
                    {
                        meta.HasManualOverride = false;
                        meta.ManualFileName = null;
                    }

                    if (!meta.HasManualOverride)
                    {
                        row.Cells[ColumnFileName.Index].Value =
                            PdfMergeManifestHelper.ApplyRenameRule(meta.OriginalFileName, rule, i + 1);
                    }
                }
            }
            finally
            {
                _isRecalculating = false;
            }

            RecalculateRangesFromGrid();
        }

        private SplitRowMeta EnsureRowMeta(DataGridViewRow row, int rowIndex)
        {
            if (row.Tag is SplitRowMeta existing)
                return existing;

            string orig = row.Cells[ColumnOriginalName.Index].Value?.ToString()?.Trim();
            if (string.IsNullOrEmpty(orig))
            {
                orig = row.Cells[ColumnFileName.Index].Value?.ToString()?.Trim();
            }
            if (string.IsNullOrEmpty(orig))
            {
                orig = $"文件_{rowIndex + 1:D2}.pdf";
            }

            var meta = new SplitRowMeta
            {
                OriginalFileName = PdfMergeManifestHelper.EnsurePdfExtension(orig),
                HasManualOverride = false
            };
            row.Tag = meta;
            return meta;
        }

        private void LoadExcelFile(string filePath)
        {
            EnsureServices();
            if (!File.Exists(filePath))
                return;

            try
            {
                var excelRows = _excelHelper.ReadSplitInfoWithOrderFromFile(filePath);
                if (excelRows.Count == 0)
                {
                    ShowWarning("所选 Excel/CSV 文件中没有有效数据");
                    return;
                }

                var items = excelRows.Select(r => new SplitFileInfo
                {
                    FileName = r.FileName,
                    PageCount = r.PageCount
                });

                _lblAutoMatched.Visible = false;
                PopulateSplitGridItems(items, replaceExisting: true);
                RecalculateRangesFromGrid();

                _lblStatus.Text = $"已导入 Excel: {Path.GetFileName(filePath)}，共 {excelRows.Count} 行数据";
                _lblStatus.ForeColor = Color.Green;
            }
            catch (Exception ex)
            {
                _isRecalculating = false;
                ShowError($"读取 Excel 文件失败: {ex.Message}");
                LogHelper.Error($"PDF拆分读取Excel失败: {ex.Message}");
            }
        }

        private void BtnBrowsePdf_Click(object sender, EventArgs e)
        {
            using (var dialog = new OpenFileDialog())
            {
                dialog.Filter = "PDF 文件|*.pdf";
                dialog.Title = "选择要拆分的源 PDF 文件";

                if (dialog.ShowDialog() == DialogResult.OK)
                {
                    LoadPdfFile(dialog.FileName);
                }
            }
        }

        private void BtnBrowseExcel_Click(object sender, EventArgs e)
        {
            using (var dialog = new OpenFileDialog())
            {
                dialog.Filter = "表格文件|*.xlsx;*.xls;*.csv|Excel文件|*.xlsx;*.xls|CSV文件|*.csv|所有文件|*.*";
                dialog.Title = "选择用于拆分的 Excel 或 CSV 文件";

                if (dialog.ShowDialog() == DialogResult.OK)
                {
                    LoadExcelFile(dialog.FileName);
                }
            }
        }

        private void BtnPaste_Click(object sender, EventArgs e) => PasteFromClipboard();
        private void BtnAddRow_Click(object sender, EventArgs e) => AddNewRow();
        private void BtnDeleteRow_Click(object sender, EventArgs e) => DeleteSelectedRows();
        private void BtnClearTable_Click(object sender, EventArgs e) => ClearTable();

        private void DgvPreview_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Control && e.KeyCode == Keys.V)
            {
                PasteFromClipboard();
                e.Handled = true;
            }
            else if (e.KeyCode == Keys.Delete && !_dgvPreview.IsCurrentCellInEditMode)
            {
                DeleteSelectedRows();
                e.Handled = true;
            }
        }

        private void DgvPreview_CellValueChanged(object sender, DataGridViewCellEventArgs e)
        {
            if (_isRecalculating || e.RowIndex < 0)
                return;

            // 用户双击手动修改了「拆出文件名」列时，锁定此行为手动名称
            if (e.ColumnIndex == ColumnFileName.Index && e.RowIndex < _dgvPreview.Rows.Count)
            {
                var row = _dgvPreview.Rows[e.RowIndex];
                var meta = EnsureRowMeta(row, e.RowIndex);
                string edited = row.Cells[ColumnFileName.Index].Value?.ToString()?.Trim();
                if (string.IsNullOrWhiteSpace(edited))
                {
                    meta.HasManualOverride = false;
                    meta.ManualFileName = null;
                }
                else
                {
                    meta.HasManualOverride = true;
                    meta.ManualFileName = PdfMergeManifestHelper.EnsurePdfExtension(edited);
                }
            }

            RecalculateRangesFromGrid();
        }

        private void DgvPreview_RowsRemoved(object sender, DataGridViewRowsRemovedEventArgs e)
        {
            if (_isRecalculating)
                return;

            RecalculateRangesFromGrid();
        }

        /// <summary>
        /// 从系统剪贴板智能解析并填入拆分表格
        /// </summary>
        public void PasteFromClipboard()
        {
            EnsureServices();
            try
            {
                if (!Clipboard.ContainsText())
                {
                    _lblStatus.Text = "剪贴板中没有可粘贴的文本数据";
                    _lblStatus.ForeColor = Color.DarkOrange;
                    return;
                }

                string clipboardText = Clipboard.GetText();
                var items = PdfSplitClipboardParser.Parse(clipboardText, _currentPdfPath);
                if (items == null || items.Count == 0)
                {
                    _lblStatus.Text = "未能从剪贴板识别出有效的拆分数据（请检查内容格式）";
                    _lblStatus.ForeColor = Color.DarkOrange;
                    return;
                }

                _lblAutoMatched.Visible = false;
                PopulateSplitGridItems(items, replaceExisting: false);
                RecalculateRangesFromGrid();

                _lblStatus.Text = $"已成功从剪贴板粘贴 {items.Count} 条拆分项";
                _lblStatus.ForeColor = Color.Green;
            }
            catch (Exception ex)
            {
                _isRecalculating = false;
                LogHelper.Error($"从剪贴板粘贴数据失败: {ex.Message}");
                _lblStatus.Text = $"粘贴失败: {ex.Message}";
                _lblStatus.ForeColor = Color.Red;
            }
        }

        private void AddNewRow()
        {
            EnsureServices();
            int nextIndex = _dgvPreview.Rows.Count + 1;
            string defaultName = string.IsNullOrEmpty(_currentPdfPath)
                ? $"拆分文件_{nextIndex:D2}.pdf"
                : $"{Path.GetFileNameWithoutExtension(_currentPdfPath)}_{nextIndex:D2}.pdf";

            PopulateSplitGridItems(new[] { new SplitFileInfo { FileName = defaultName, PageCount = 1 } }, replaceExisting: false);
            RecalculateRangesFromGrid();

            int rowIndex = _dgvPreview.Rows.Count - 1;
            if (rowIndex >= 0)
            {
                _dgvPreview.ClearSelection();
                _dgvPreview.Rows[rowIndex].Selected = true;
                _dgvPreview.CurrentCell = _dgvPreview[ColumnFileName.Index, rowIndex];
            }
        }

        private void DeleteSelectedRows()
        {
            if (_dgvPreview.SelectedRows.Count == 0 && _dgvPreview.SelectedCells.Count == 0)
                return;

            var rowsToDelete = new HashSet<int>();
            foreach (DataGridViewRow row in _dgvPreview.SelectedRows)
            {
                if (row.Index >= 0 && row.Index < _dgvPreview.Rows.Count)
                    rowsToDelete.Add(row.Index);
            }
            foreach (DataGridViewCell cell in _dgvPreview.SelectedCells)
            {
                if (cell.RowIndex >= 0 && cell.RowIndex < _dgvPreview.Rows.Count)
                    rowsToDelete.Add(cell.RowIndex);
            }

            if (rowsToDelete.Count == 0)
                return;

            _isRecalculating = true;
            try
            {
                foreach (int idx in rowsToDelete.OrderByDescending(x => x))
                {
                    if (idx >= 0 && idx < _dgvPreview.Rows.Count)
                        _dgvPreview.Rows.RemoveAt(idx);
                }
            }
            finally
            {
                _isRecalculating = false;
            }

            RecalculateRangesFromGrid();
        }

        private void ClearTable()
        {
            _isRecalculating = true;
            _dgvPreview.Rows.Clear();
            _currentPageRanges?.Clear();
            _lblAutoMatched.Visible = false;
            _isRecalculating = false;

            _lblStatus.Text = "就绪 - 表格已清空，可拖入合并后的 PDF 或按 Ctrl+V 粘贴清单";
            _lblStatus.ForeColor = Color.Gray;
        }

        private void RecalculateRangesFromGrid()
        {
            EnsureServices();
            if (_isRecalculating)
                return;

            _isRecalculating = true;
            _currentPageRanges.Clear();

            var rule = GetCurrentRenameRule();
            int currentPage = 1;
            int validItemCount = 0;

            try
            {
                int? totalSourcePages = (!string.IsNullOrEmpty(_currentPdfPath) && File.Exists(_currentPdfPath))
                    ? _pdfSplitService.GetSourcePageCount(_currentPdfPath)
                    : null;

                for (int i = 0; i < _dgvPreview.Rows.Count; i++)
                {
                    var row = _dgvPreview.Rows[i];
                    var meta = EnsureRowMeta(row, i);

                    row.Cells[ColumnIndex.Index].Value = (i + 1).ToString();
                    row.Cells[ColumnOriginalName.Index].Value = meta.OriginalFileName;

                    string outputName = meta.HasManualOverride && !string.IsNullOrWhiteSpace(meta.ManualFileName)
                        ? PdfMergeManifestHelper.EnsurePdfExtension(PdfMergeManifestHelper.SanitizeFileName(PdfMergeManifestHelper.StripPdfExtension(meta.ManualFileName)))
                        : PdfMergeManifestHelper.ApplyRenameRule(meta.OriginalFileName, rule, i + 1);

                    row.Cells[ColumnFileName.Index].Value = outputName;

                    string pageStr = row.Cells[ColumnPageCount.Index].Value?.ToString()?.Trim();
                    if (!int.TryParse(pageStr, out int pageCount) || pageCount <= 0)
                    {
                        pageCount = 1;
                        row.Cells[ColumnPageCount.Index].Value = "1";
                    }

                    int startPage = currentPage;
                    int endPage = currentPage + pageCount - 1;

                    row.Cells[ColumnStartPage.Index].Value = startPage.ToString();
                    row.Cells[ColumnEndPage.Index].Value = endPage.ToString();

                    // 超页行标红警示
                    bool isOverflow = totalSourcePages.HasValue && endPage > totalSourcePages.Value;
                    row.Cells[ColumnEndPage.Index].Style.ForeColor = isOverflow ? Color.Red : Color.Empty;

                    _currentPageRanges.Add(new PageRangeInfo
                    {
                        Index = i + 1,
                        OutputFileName = outputName,
                        StartPage = startPage,
                        EndPage = endPage
                    });

                    currentPage = endPage + 1;
                    validItemCount++;
                }

                if (validItemCount == 0)
                {
                    _lblStatus.Text = "就绪 - 请拖入大 PDF 或按 Ctrl+V 粘贴拆分项";
                    _lblStatus.ForeColor = Color.Gray;
                    return;
                }

                int totalRequiredPages = currentPage - 1;
                if (totalSourcePages.HasValue)
                {
                    if (totalRequiredPages > totalSourcePages.Value)
                    {
                        _lblStatus.Text = $"警告：累计总页数({totalRequiredPages}页) 超出源PDF总页数({totalSourcePages.Value}页)！";
                        _lblStatus.ForeColor = Color.Red;
                    }
                    else if (totalRequiredPages < totalSourcePages.Value)
                    {
                        _lblStatus.Text = $"就绪 - 将拆分为 {validItemCount} 个文件 (使用 {totalRequiredPages}/{totalSourcePages.Value} 页)";
                        _lblStatus.ForeColor = Color.FromArgb(0, 120, 215);
                    }
                    else
                    {
                        _lblStatus.Text = $"就绪 - 将拆分为 {validItemCount} 个文件 (刚好覆盖全部 {totalSourcePages.Value} 页)";
                        _lblStatus.ForeColor = Color.FromArgb(4, 120, 87);
                    }
                }
                else
                {
                    _lblStatus.Text = $"表格就绪 - 共 {validItemCount} 个拆分文件 (累计 {totalRequiredPages} 页)，请选择源PDF";
                    _lblStatus.ForeColor = Color.FromArgb(100, 100, 100);
                }
            }
            finally
            {
                _isRecalculating = false;
            }
        }

        private string ResolveSplitOutputDirectory()
        {
            string sourceDir = Path.GetDirectoryName(_currentPdfPath) ?? Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
            int modeIndex = _cmbSplitOutputMode.SelectedIndex;

            // 0: 源文件旁「已拆分」文件夹
            if (modeIndex == 0)
            {
                string baseName = Path.GetFileNameWithoutExtension(_currentPdfPath);
                return Path.Combine(sourceDir, $"{baseName}_已拆分");
            }

            // 2: 源文件同一目录
            if (modeIndex == 2)
            {
                return sourceDir;
            }

            // 1: 每次手动选择保存目录
            using (var dialog = new VistaFolderBrowserDialog())
            {
                dialog.Description = "选择拆分文件输出目录";
                dialog.UseDescriptionForTitle = true;
                dialog.SelectedPath = sourceDir;

                return dialog.ShowDialog() == DialogResult.OK ? dialog.SelectedPath : null;
            }
        }

        private void BtnCancel_Click(object sender, EventArgs e)
        {
            if (_splitCts != null && !_splitCts.IsCancellationRequested)
            {
                _splitCts.Cancel();
                _lblStatus.Text = "正在取消...";
                _lblStatus.ForeColor = Color.DarkOrange;
            }
        }

        private async void BtnExecuteSplit_Click(object sender, EventArgs e)
        {
            EnsureServices();
            if (string.IsNullOrEmpty(_currentPdfPath) || !File.Exists(_currentPdfPath))
            {
                ShowWarning("请先选择或拖入需要拆分的源 PDF 文件！");
                return;
            }

            RecalculateRangesFromGrid();

            if (_currentPageRanges == null || _currentPageRanges.Count == 0)
            {
                ShowWarning("表格中没有拆分数据，请先拖入合并过的 PDF 或按 Ctrl+V 粘贴清单！");
                return;
            }

            int? totalSourcePages = _pdfSplitService.GetSourcePageCount(_currentPdfPath);
            int lastEndPage = _currentPageRanges[_currentPageRanges.Count - 1].EndPage;
            if (totalSourcePages.HasValue && lastEndPage > totalSourcePages.Value)
            {
                if (!ShowConfirm($"警告：清单累计结束页码为 {lastEndPage}，超出了源 PDF 总页数({totalSourcePages.Value})！\n\n超出范围的文件会被跳过，是否仍要继续？"))
                    return;
            }

            string outputDir = ResolveSplitOutputDirectory();
            if (string.IsNullOrWhiteSpace(outputDir))
                return;

            if (!ShowConfirm($"确定将源 PDF 拆分为 {_currentPageRanges.Count} 个独立文件吗？\n\n输出目录：\n{outputDir}"))
                return;

            SetSplitBusyState(true);
            _progressBar.Value = 0;
            _lblStatus.Text = "正在拆分处理中...";
            _lblStatus.ForeColor = Color.FromArgb(0, 120, 215);

            var rangesSnapshot = _currentPageRanges.ToList();
            _splitCts = new CancellationTokenSource();

            try
            {
                var result = await Task.Run(() => _pdfSplitService.SplitPdfByPageRangesDetailed(
                    _currentPdfPath,
                    outputDir,
                    rangesSnapshot,
                    _splitCts.Token,
                    (current, total, message) =>
                    {
                        if (!IsDisposed && IsHandleCreated)
                        {
                            BeginInvoke(new Action(() =>
                            {
                                _progressBar.Value = (int)((double)current / total * 100);
                                _lblStatus.Text = message;
                            }));
                        }
                    }), _splitCts.Token);

                if (!result.Completed)
                {
                    _lblStatus.Text = $"拆分失败：{result.ErrorMessage}";
                    _lblStatus.ForeColor = Color.Red;
                    ShowError($"拆分失败：\n{result.ErrorMessage}");
                    return;
                }

                string summary;
                if (result.SkippedCount == 0 && result.FailedCount == 0)
                {
                    _lblStatus.Text = $"拆分完成！已成功生成 {result.SucceededCount} 个文件";
                    _lblStatus.ForeColor = Color.FromArgb(4, 120, 87);
                    summary = $"PDF 拆分全部完成！\n\n成功生成：{result.SucceededCount} 个文件\n输出目录：{outputDir}\n\n是否立即打开输出文件夹？";
                }
                else
                {
                    _lblStatus.Text = $"拆分结束：成功 {result.SucceededCount} 个，跳过 {result.SkippedCount} 个，失败 {result.FailedCount} 个";
                    _lblStatus.ForeColor = Color.DarkOrange;
                    summary = $"PDF 拆分完成（部分项未生成）：\n\n成功：{result.SucceededCount} 个\n跳过（超页）：{result.SkippedCount} 个\n失败：{result.FailedCount} 个\n\n输出目录：{outputDir}\n\n是否立即打开输出文件夹？";
                }

                if (ShowConfirm(summary))
                {
                    try
                    {
                        Process.Start("explorer.exe", $"\"{outputDir}\"");
                    }
                    catch (Exception ex)
                    {
                        LogHelper.Warn($"打开输出文件夹失败: {ex.Message}");
                    }
                }
            }
            catch (OperationCanceledException)
            {
                _lblStatus.Text = "拆分操作已取消";
                _lblStatus.ForeColor = Color.DarkOrange;
            }
            catch (Exception ex)
            {
                _lblStatus.Text = $"拆分失败: {ex.Message}";
                _lblStatus.ForeColor = Color.Red;
                ShowError($"拆分失败: {ex.Message}");
                LogHelper.Error($"PDF拆分失败: {ex.Message}");
            }
            finally
            {
                SetSplitBusyState(false);
                _splitCts?.Dispose();
                _splitCts = null;
            }
        }

        private void SetSplitBusyState(bool busy)
        {
            _btnExecuteSplit.Enabled = !busy;
            _btnBrowsePdf.Enabled = !busy;
            _btnPaste.Enabled = !busy;
            _btnBrowseExcel.Enabled = !busy;
            _btnAddRow.Enabled = !busy;
            _btnDeleteRow.Enabled = !busy;
            _btnClearTable.Enabled = !busy;
            _cmbSplitOutputMode.Enabled = !busy;
            _btnCancel.Enabled = busy;
        }

        #endregion

        protected override void OnRefresh()
        {
            base.OnRefresh();
            RefreshTopHistoryHint();
        }
    }
}
