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
        private int _nextMergeOrderIndex;
        private bool _isFinishedSizeColumnActive;
        private PdfMergeSortColumn _mergeSortColumn = PdfMergeSortColumn.FileName;
        private bool _mergeSortAscending = true;
        private bool _mergeBySizeMode;
        private bool _isMergeOutputDirCustom;
        private string _lastMergedPdfPath;
        private PdfMergeResult _lastMergedSingleResult;
        private readonly List<PdfMergeBySizeGroupResult> _lastMergedGroupResults = new List<PdfMergeBySizeGroupResult>();
        private CancellationTokenSource _mergeCts;
        private bool _isMergeBusy;
        private bool _isRefreshingMergeGrid;
        private ToolStripMenuItem _menuAssignFinishedSize;

        // 拆分视图状态
        private string _currentPdfPath;
        private int? _currentSourcePageCount;
        private List<PageRangeInfo> _currentPageRanges;
        private CancellationTokenSource _splitCts;
        private CancellationTokenSource _splitLoadCts;
        private bool _isRecalculating;
        private bool _isUpdatingRenameInputs;
        private bool _sequenceEnabled;
        private PdfSplitSequencePosition _sequencePosition = PdfSplitSequencePosition.BeforeName;
        private int _sequenceStart = 1;
        private int _sequencePadWidth = 2;
        private string _sequenceSeparator = "_";

        public PdfSplitPanel()
        {
            InitializeComponent();
            InitializeOutputModeOptions();
            InitializeDragDrop();
            InitializeMergeGridEventsAndMenu();
            InitializeSplitGridEventsAndMenu();
            UpdateMergeSortHeaders();
            UpdateMergeOutputModeUi();
            UpdateSequenceUi();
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

            SuspendLayout();
            try
            {
                _mergePagePanel.Visible = isMerge;
                _splitPagePanel.Visible = !isMerge;

                ApplySegmentTabStyle(_btnModeMerge, isMerge);
                ApplySegmentTabStyle(_btnModeSplit, !isMerge);
            }
            finally
            {
                ResumeLayout(true);
            }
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
            _dgvMerge.CellMouseClick += DgvMerge_CellMouseClick;
            _dgvMerge.CellDoubleClick += DgvMerge_CellDoubleClick;
            _dgvMerge.CellBeginEdit += DgvMerge_CellBeginEdit;
            _dgvMerge.CellEndEdit += DgvMerge_CellEndEdit;
            _dgvMerge.DataError += (_, _) => { };
            _dgvMerge.KeyDown += DgvMerge_KeyDown;
            _txtMergeOutputName.TextChanged += (_, _) => UpdateMergeOutputModeUi();
            _txtMergeOutputDir.TextChanged += (_, _) => UpdateMergeOutputModeUi();

            var menu = new ContextMenuStrip();
            menu.Items.Add(new ToolStripMenuItem("添加 PDF (&A)", null, (s, e) => BtnAddMergePdfs_Click(s, e)));
            menu.Items.Add(new ToolStripMenuItem("识别成品尺寸 (&D)", null, (s, e) => BtnDetectFinishedSize_Click(s, e)));
            _menuAssignFinishedSize = new ToolStripMenuItem("指定成品尺寸 (&S)") { Visible = false };
            menu.Items.Add(_menuAssignFinishedSize);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(new ToolStripMenuItem("上移 (&U)", null, (s, e) => MoveSelectedMergeRow(-1)));
            menu.Items.Add(new ToolStripMenuItem("下移 (&W)", null, (s, e) => MoveSelectedMergeRow(1)));
            menu.Items.Add(new ToolStripMenuItem("移除选中项 (&R)\tDelete", null, (s, e) => RemoveSelectedMergeRows()));
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(new ToolStripMenuItem("清空列表 (&C)", null, (s, e) => BtnClearMerge_Click(s, e)));
            menu.Opening += MergeGridContextMenu_Opening;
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

        internal void AddMergeFiles(IEnumerable<string> pdfPaths)
        {
            EnsureServices();

            bool wasEmpty = _mergeItems.Count == 0;
            int addedCount = 0;
            string latestAddedDir = null;
            foreach (string path in pdfPaths)
            {
                if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
                    continue;

                var item = _pdfSplitService.ReadMergeItemInfo(path);
                if (item != null && item.PageCount > 0)
                {
                    item.InitialOrderIndex = ++_nextMergeOrderIndex;
                    _mergeItems.Add(item);
                    latestAddedDir = Path.GetDirectoryName(item.FilePath);
                    addedCount++;
                }
            }

            if (addedCount == 0)
            {
                ShowWarning("未读取到有效的 PDF 文件（请确认文件未损坏且页数大于 0）。");
                return;
            }

            // 未通过「更改」手动固定保存目录时，始终跟随最新添加的 PDF 所在目录，避免连续合并沿用上一批旧路径
            if (!_isMergeOutputDirCustom && !string.IsNullOrWhiteSpace(latestAddedDir))
            {
                _txtMergeOutputDir.Text = latestAddedDir;
            }
            if (string.IsNullOrWhiteSpace(_txtMergeOutputName.Text))
            {
                _txtMergeOutputName.Text = $"合批待处理_{DateTime.Now:HHmm}.pdf";
            }

            if (wasEmpty)
            {
                _mergeSortColumn = PdfMergeSortColumn.FileName;
                _mergeSortAscending = true;
            }

            if (_mergeSortColumn != PdfMergeSortColumn.None)
            {
                var sorted = PdfSplitService.SortMergeItems(_mergeItems, _mergeSortColumn, _mergeSortAscending);
                _mergeItems.Clear();
                _mergeItems.AddRange(sorted);
            }

            _mergeResultBanner.Visible = false;
            _lastMergedSingleResult = null;
            _lastMergedGroupResults.Clear();
            UpdateMergeSortHeaders();
            RefreshMergeGrid();
            UpdateMergeOutputModeUi();

            _lblMergeStatus.Text = _mergeSortColumn == PdfMergeSortColumn.FileName
                ? $"已添加 {addedCount} 个 PDF（共 {_mergeItems.Count} 个文件，已按资源管理器文件名顺序排列），可直接合并或点「识别成品尺寸」"
                : $"已添加 {addedCount} 个 PDF（共 {_mergeItems.Count} 个文件），可点击任意列名排序、直接合并或点「识别成品尺寸」";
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

            // 点击识别按钮后展开「成品尺寸」列，并显示方案 B 输出模式切换开关
            _isFinishedSizeColumnActive = true;
            ColumnMergeFinishedSize.Visible = true;
            if (_mergeSortColumn == PdfMergeSortColumn.FinishedSize)
                _mergeSortColumn = PdfMergeSortColumn.None;
            UpdateMergeSortHeaders();

            foreach (var item in _mergeItems)
            {
                item.IsFinishedSizeDetected = false;
                item.IsFinishedSizeManual = false;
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
                    item.IsFinishedSizeManual = false;

                    _mergeProgressBar.Value = (int)((double)(i + 1) / total * 100);
                    _lblMergeStatus.Text = $"正在识别成品尺寸 ({i + 1}/{total}): {item.FileName}";
                    RefreshMergeGrid(isScanning: i < total - 1);
                }

                int detectedCount = _mergeItems.Count(x => x.FinishedSize.HasValue);
                _btnSortByFinishedSize.Visible = true;
                _btnDetectFinishedSize.Text = "重新识别成品尺寸";
                UpdateMergeOutputModeUi();

                int undetected = _mergeItems.Count - detectedCount;
                _lblMergeStatus.Text = undetected > 0
                    ? $"识别完成：已识别 {detectedCount}/{_mergeItems.Count} 个；未识别项可点击「未识别 ▾」选用已有尺寸或双击手填，并可切换「按成品尺寸分别合并」"
                    : $"识别完成：全部 {detectedCount} 个已识别，可在底部切换「按成品尺寸分别合并」";
                _lblMergeStatus.ForeColor = detectedCount > 0 ? Color.FromArgb(4, 120, 87) : Color.DarkOrange;
            }
            catch (OperationCanceledException)
            {
                _lblMergeStatus.Text = "已取消成品尺寸识别";
                _lblMergeStatus.ForeColor = Color.DarkOrange;
                RefreshMergeGrid();
                UpdateMergeOutputModeUi();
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
            SortMergeByColumn(PdfMergeSortColumn.FinishedSize);
        }

        private void DgvMerge_ColumnHeaderMouseClick(object sender, DataGridViewCellMouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left)
                return;
            SortMergeByColumnHeaderIndex(e.ColumnIndex);
        }

        internal void SortMergeByColumnHeaderIndex(int columnIndex)
        {
            if (_isMergeBusy || columnIndex < 0 || columnIndex >= _dgvMerge.Columns.Count || _mergeItems.Count < 2)
                return;

            var col = _dgvMerge.Columns[columnIndex];
            if (col == ColumnMergeIndex)
            {
                _mergeSortColumn = PdfMergeSortColumn.None;
                _mergeSortAscending = true;
                var restored = PdfSplitService.SortMergeItems(_mergeItems, PdfMergeSortColumn.None, true);
                _mergeItems.Clear();
                _mergeItems.AddRange(restored);
                UpdateMergeSortHeaders();
                RefreshMergeGrid();
                UpdateMergeOutputModeUi();
                _lblMergeStatus.Text = "已恢复文件添加顺序";
                _lblMergeStatus.ForeColor = Color.FromArgb(0, 120, 215);
            }
            else if (col == ColumnMergeFileName)
            {
                SortMergeByColumn(PdfMergeSortColumn.FileName);
            }
            else if (col == ColumnMergePageSize)
            {
                SortMergeByColumn(PdfMergeSortColumn.PageSize);
            }
            else if (col == ColumnMergeFinishedSize && _isFinishedSizeColumnActive)
            {
                SortMergeByColumn(PdfMergeSortColumn.FinishedSize);
            }
            else if (col == ColumnMergePageCount)
            {
                SortMergeByColumn(PdfMergeSortColumn.PageCount);
            }
            else if (col == ColumnMergeRange)
            {
                _mergeSortColumn = PdfMergeSortColumn.None;
                _mergeItems.Reverse();
                UpdateMergeSortHeaders();
                RefreshMergeGrid();
                UpdateMergeOutputModeUi();
                _lblMergeStatus.Text = "已将当前合并列表整体倒序";
                _lblMergeStatus.ForeColor = Color.FromArgb(0, 120, 215);
            }
        }

        private void SortMergeByColumn(PdfMergeSortColumn column)
        {
            if (_isMergeBusy || _mergeItems.Count < 2)
                return;
            if (column == PdfMergeSortColumn.FinishedSize && !_isFinishedSizeColumnActive)
                return;

            bool nextAsc = _mergeSortColumn == column ? !_mergeSortAscending : true;
            _mergeSortColumn = column;
            _mergeSortAscending = nextAsc;

            var sorted = PdfSplitService.SortMergeItems(_mergeItems, column, nextAsc);
            _mergeItems.Clear();
            _mergeItems.AddRange(sorted);

            UpdateMergeSortHeaders();
            RefreshMergeGrid();
            UpdateMergeOutputModeUi();

            string arrowText = nextAsc ? "升序 ↑" : "降序 ↓";
            switch (column)
            {
                case PdfMergeSortColumn.FileName:
                    _lblMergeStatus.Text = $"已按「原文件名」{arrowText}排列";
                    _lblMergeStatus.ForeColor = Color.FromArgb(0, 120, 215);
                    break;
                case PdfMergeSortColumn.PageSize:
                    _lblMergeStatus.Text = $"已按「页面尺寸」{(nextAsc ? "从小到大" : "从大到小")}排列";
                    _lblMergeStatus.ForeColor = Color.FromArgb(0, 120, 215);
                    break;
                case PdfMergeSortColumn.FinishedSize:
                    _lblMergeStatus.Text = nextAsc
                        ? "已按成品尺寸从小到大排序，同尺寸文件已自动相邻排在一起"
                        : "已按成品尺寸从大到小排序，同尺寸文件已自动相邻排在一起";
                    _lblMergeStatus.ForeColor = Color.FromArgb(4, 120, 87);
                    break;
                case PdfMergeSortColumn.PageCount:
                    _lblMergeStatus.Text = $"已按「页数」{(nextAsc ? "从少到多" : "从多到少")}排列";
                    _lblMergeStatus.ForeColor = Color.FromArgb(0, 120, 215);
                    break;
            }
        }

        private void UpdateMergeSortHeaders()
        {
            string ArrowFor(PdfMergeSortColumn col) =>
                _mergeSortColumn != col ? " ⇅" : (_mergeSortAscending ? " ↑" : " ↓");

            ColumnMergeIndex.HeaderText = "顺序 ↺";
            ColumnMergeFileName.HeaderText = "原文件名（支持直接拖入追加）" + ArrowFor(PdfMergeSortColumn.FileName);
            ColumnMergePageSize.HeaderText = "页面尺寸" + ArrowFor(PdfMergeSortColumn.PageSize);
            ColumnMergeFinishedSize.HeaderText = "成品尺寸 (内容)" + ArrowFor(PdfMergeSortColumn.FinishedSize);
            ColumnMergePageCount.HeaderText = "页数" + ArrowFor(PdfMergeSortColumn.PageCount);
            ColumnMergeRange.HeaderText = "合并后页码 ⇅";

            // 高亮当前正在排序的列头
            ColumnMergeFileName.HeaderCell.Style.ForeColor = _mergeSortColumn == PdfMergeSortColumn.FileName
                ? Color.FromArgb(22, 119, 255) : Color.FromArgb(71, 85, 105);
            ColumnMergePageSize.HeaderCell.Style.ForeColor = _mergeSortColumn == PdfMergeSortColumn.PageSize
                ? Color.FromArgb(22, 119, 255) : Color.FromArgb(71, 85, 105);
            ColumnMergeFinishedSize.HeaderCell.Style.ForeColor = _mergeSortColumn == PdfMergeSortColumn.FinishedSize
                ? Color.FromArgb(109, 40, 217) : Color.FromArgb(71, 85, 105);
            ColumnMergePageCount.HeaderCell.Style.ForeColor = _mergeSortColumn == PdfMergeSortColumn.PageCount
                ? Color.FromArgb(22, 119, 255) : Color.FromArgb(71, 85, 105);

            bool sortedByFinish = _mergeSortColumn == PdfMergeSortColumn.FinishedSize;
            _btnSortByFinishedSize.Text = !sortedByFinish
                ? "按成品尺寸排序"
                : $"成品尺寸排序{(_mergeSortAscending ? " ↑" : " ↓")}";

            // 激活态使用柔和浅紫高亮，不与底部主按钮争抢视觉焦点
            _btnSortByFinishedSize.Tag = "custom_style";
            if (sortedByFinish)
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

            bool sortedByName = _mergeSortColumn == PdfMergeSortColumn.FileName;
            _btnSortByName.Text = !sortedByName ? "按名称" : $"按名称{(_mergeSortAscending ? " ↑" : " ↓")}";
        }

        private void BtnSortByName_Click(object sender, EventArgs e)
        {
            SortMergeByColumn(PdfMergeSortColumn.FileName);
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

            _mergeSortColumn = PdfMergeSortColumn.None;
            UpdateMergeSortHeaders();
            RefreshMergeGrid();
            UpdateMergeOutputModeUi();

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
                if (!_isMergeOutputDirCustom)
                    _txtMergeOutputDir.Text = string.Empty;
            }
            else if (!_isMergeOutputDirCustom)
            {
                string currentDir = _txtMergeOutputDir.Text?.Trim();
                bool currentStillPresent = !string.IsNullOrEmpty(currentDir) && _mergeItems.Any(x =>
                    string.Equals(Path.GetDirectoryName(x.FilePath), currentDir, StringComparison.OrdinalIgnoreCase));
                if (!currentStillPresent)
                    _txtMergeOutputDir.Text = Path.GetDirectoryName(_mergeItems[_mergeItems.Count - 1].FilePath) ?? string.Empty;
            }

            RefreshMergeGrid();
            UpdateMergeOutputModeUi();
        }

        private void BtnClearMerge_Click(object sender, EventArgs e)
        {
            if (_isMergeBusy)
                return;

            _mergeItems.Clear();
            _nextMergeOrderIndex = 0;
            _mergeResultBanner.Visible = false;
            _lastMergedSingleResult = null;
            _lastMergedGroupResults.Clear();
            if (!_isMergeOutputDirCustom)
                _txtMergeOutputDir.Text = string.Empty;
            ResetFinishedSizeColumnState();
            RefreshMergeGrid();
            UpdateMergeOutputModeUi();

            _lblMergeStatus.Text = "合并列表已清空";
            _lblMergeStatus.ForeColor = Color.Gray;
        }

        private void ResetFinishedSizeColumnState()
        {
            _isFinishedSizeColumnActive = false;
            _mergeSortColumn = PdfMergeSortColumn.FileName;
            _mergeSortAscending = true;
            _mergeBySizeMode = false;
            ColumnMergeFinishedSize.Visible = false;
            _btnSortByFinishedSize.Visible = false;
            _btnDetectFinishedSize.Text = "识别成品尺寸";
            UpdateMergeSortHeaders();
            UpdateMergeOutputModeUi();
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
                    _isMergeOutputDirCustom = true;
                    _txtMergeOutputDir.Text = dialog.SelectedPath;
                }
            }
        }

        private void DgvMerge_CellMouseClick(object sender, DataGridViewCellMouseEventArgs e)
        {
            if (_isMergeBusy || !_isFinishedSizeColumnActive || e.Button != MouseButtons.Left)
                return;
            if (e.RowIndex < 0 || e.RowIndex >= _mergeItems.Count || e.ColumnIndex != ColumnMergeFinishedSize.Index)
                return;

            var item = _mergeItems[e.RowIndex];
            var cellRect = _dgvMerge.GetCellDisplayRectangle(e.ColumnIndex, e.RowIndex, false);
            bool clickedDropHotspot = e.X >= Math.Max(0, cellRect.Width - 26);
            if (!item.FinishedSize.HasValue || clickedDropHotspot)
            {
                ShowFinishedSizePickerMenu(e.RowIndex, new Point(cellRect.Left, cellRect.Bottom));
            }
        }

        private void DgvMerge_CellDoubleClick(object sender, DataGridViewCellEventArgs e)
        {
            if (_isMergeBusy || !_isFinishedSizeColumnActive)
                return;
            if (e.RowIndex < 0 || e.RowIndex >= _mergeItems.Count || e.ColumnIndex != ColumnMergeFinishedSize.Index)
                return;

            BeginInlineEditFinishedSize(e.RowIndex);
        }

        private void DgvMerge_CellBeginEdit(object sender, DataGridViewCellCancelEventArgs e)
        {
            if (_isMergeBusy || !_isFinishedSizeColumnActive || e.ColumnIndex != ColumnMergeFinishedSize.Index ||
                e.RowIndex < 0 || e.RowIndex >= _mergeItems.Count)
            {
                e.Cancel = true;
                return;
            }

            var item = _mergeItems[e.RowIndex];
            var cell = _dgvMerge.Rows[e.RowIndex].Cells[e.ColumnIndex];
            cell.Value = item.FinishedSize.HasValue
                ? FormattableString.Invariant($"{item.FinishedSize.Value.Width:0.##} × {item.FinishedSize.Value.Height:0.##}")
                : string.Empty;
        }

        private void DgvMerge_CellEndEdit(object sender, DataGridViewCellEventArgs e)
        {
            if (_isRefreshingMergeGrid || e.ColumnIndex != ColumnMergeFinishedSize.Index ||
                e.RowIndex < 0 || e.RowIndex >= _mergeItems.Count)
                return;

            string rawText = _dgvMerge.Rows[e.RowIndex].Cells[e.ColumnIndex].Value?.ToString();
            if (!TryApplyFinishedSizeInput(e.RowIndex, rawText, out string error))
            {
                ShowWarning(error);
            }

            if (IsHandleCreated)
                BeginInvoke(new Action(FinishCellEditRefresh));
            else
                FinishCellEditRefresh();
        }

        private void FinishCellEditRefresh()
        {
            if (IsDisposed)
                return;
            RefreshMergeGrid();
            UpdateMergeOutputModeUi();
        }

        private void MergeGridContextMenu_Opening(object sender, System.ComponentModel.CancelEventArgs e)
        {
            if (_menuAssignFinishedSize == null)
                return;

            _menuAssignFinishedSize.DropDownItems.Clear();
            bool available = !_isMergeBusy && _isFinishedSizeColumnActive && _dgvMerge.SelectedRows.Count > 0;
            _menuAssignFinishedSize.Visible = available;
            if (!available)
                return;

            var targetIndices = GetTargetRowsForFinishedSizeAssign(_dgvMerge.CurrentRow?.Index ?? -1);
            PopulateFinishedSizeMenuItems(_menuAssignFinishedSize.DropDownItems, targetIndices, allowInlineEditRowIndex: targetIndices.FirstOrDefault());
        }

        private void ShowFinishedSizePickerMenu(int rowIndex, Point clientLocation)
        {
            if (rowIndex < 0 || rowIndex >= _mergeItems.Count)
                return;

            var targetIndices = GetTargetRowsForFinishedSizeAssign(rowIndex);
            var picker = new ContextMenuStrip();
            PopulateFinishedSizeMenuItems(picker.Items, targetIndices, allowInlineEditRowIndex: rowIndex);
            picker.Show(_dgvMerge, clientLocation);
        }

        private int[] GetTargetRowsForFinishedSizeAssign(int anchorRowIndex)
        {
            var selected = _dgvMerge.SelectedRows
                .Cast<DataGridViewRow>()
                .Select(r => r.Index)
                .Where(i => i >= 0 && i < _mergeItems.Count)
                .Distinct()
                .OrderBy(i => i)
                .ToArray();

            if (anchorRowIndex >= 0 && (selected.Length <= 1 || !selected.Contains(anchorRowIndex)))
                return new[] { anchorRowIndex };
            return selected.Length > 0 ? selected : (anchorRowIndex >= 0 ? new[] { anchorRowIndex } : Array.Empty<int>());
        }

        private void PopulateFinishedSizeMenuItems(ToolStripItemCollection items, int[] targetIndices, int allowInlineEditRowIndex)
        {
            if (targetIndices.Length == 0)
                return;

            var distinctSizes = PdfSplitService.CollectDistinctRecognizedSizes(_mergeItems);
            if (distinctSizes.Count > 0)
            {
                string headerText = targetIndices.Length > 1
                    ? $"选用已识别尺寸（同时设为相同，共 {targetIndices.Length} 个）："
                    : "选用已识别尺寸：";
                items.Add(new ToolStripMenuItem(headerText) { Enabled = false });

                SizeF? current = _mergeItems[targetIndices[0]].FinishedSize;
                foreach (var sz in distinctSizes)
                {
                    string label = PitStopFinishedSizeService.Format(sz);
                    bool isChecked = current.HasValue &&
                        Math.Abs(current.Value.Width - sz.Width) <= 0.1f &&
                        Math.Abs(current.Value.Height - sz.Height) <= 0.1f;
                    var capturedSize = sz;
                    var mi = new ToolStripMenuItem(label) { Checked = isChecked };
                    mi.Click += (_, _) => ApplyFinishedSizeToRows(targetIndices, capturedSize);
                    items.Add(mi);
                }

                items.Add(new ToolStripSeparator());
            }

            if (allowInlineEditRowIndex >= 0 && allowInlineEditRowIndex < _mergeItems.Count)
            {
                string editText = distinctSizes.Count > 0
                    ? "手动填写新尺寸（双击单元格也可直接输入，如 45*45）…"
                    : "手动填写成品尺寸（输入如 45*45 或 69×27）…";
                var editItem = new ToolStripMenuItem(editText);
                editItem.Click += (_, _) => BeginInlineEditFinishedSize(allowInlineEditRowIndex);
                items.Add(editItem);
            }

            if (targetIndices.Any(i => _mergeItems[i].FinishedSize.HasValue))
            {
                var clearItem = new ToolStripMenuItem("清除成品尺寸（恢复为未识别）");
                clearItem.Click += (_, _) => ApplyFinishedSizeToRows(targetIndices, null);
                items.Add(clearItem);
            }
        }

        private void BeginInlineEditFinishedSize(int rowIndex)
        {
            if (rowIndex < 0 || rowIndex >= _dgvMerge.Rows.Count || !ColumnMergeFinishedSize.Visible)
                return;

            _dgvMerge.CurrentCell = _dgvMerge.Rows[rowIndex].Cells[ColumnMergeFinishedSize.Index];
            _dgvMerge.BeginEdit(true);
        }

        internal bool TryApplyFinishedSizeInput(int rowIndex, string rawText, out string errorMessage)
        {
            errorMessage = null;
            if (rowIndex < 0 || rowIndex >= _mergeItems.Count)
            {
                errorMessage = "行索引超出范围。";
                return false;
            }

            if (!PdfSplitService.TryParseFinishedSizeInput(rawText, out SizeF? parsed))
            {
                errorMessage = "成品尺寸格式无法识别，请输入「宽×高」或「宽*高」（如 45*45、69×27、105 148）。";
                return false;
            }

            ApplyFinishedSizeToRows(new[] { rowIndex }, parsed);
            return true;
        }

        private void ApplyFinishedSizeToRows(int[] rowIndices, SizeF? size)
        {
            if (rowIndices == null || rowIndices.Length == 0)
                return;

            foreach (int idx in rowIndices)
            {
                if (idx < 0 || idx >= _mergeItems.Count)
                    continue;
                var item = _mergeItems[idx];
                item.IsFinishedSizeDetected = true;
                item.FinishedSize = size;
                item.IsFinishedSizeManual = size.HasValue;
            }

            if (_mergeSortColumn == PdfMergeSortColumn.FinishedSize)
            {
                var sorted = PdfSplitService.SortMergeItems(_mergeItems, PdfMergeSortColumn.FinishedSize, _mergeSortAscending);
                _mergeItems.Clear();
                _mergeItems.AddRange(sorted);
            }

            RefreshMergeGrid();
            UpdateMergeOutputModeUi();

            if (size.HasValue)
            {
                _lblMergeStatus.Text = rowIndices.Length > 1
                    ? $"已为所选 {rowIndices.Length} 个文件设置成品尺寸：{PitStopFinishedSizeService.Format(size.Value)}"
                    : $"已设置成品尺寸：{PitStopFinishedSizeService.Format(size.Value)}";
                _lblMergeStatus.ForeColor = Color.FromArgb(4, 120, 87);
            }
            else
            {
                _lblMergeStatus.Text = "已恢复为未识别状态";
                _lblMergeStatus.ForeColor = Color.FromArgb(180, 83, 9);
            }
        }

        private void BtnMergeModeSingle_Click(object sender, EventArgs e)
        {
            SetMergeBySizeMode(false);
        }

        private void BtnMergeModeBySize_Click(object sender, EventArgs e)
        {
            SetMergeBySizeMode(true);
        }

        internal void SetMergeBySizeMode(bool bySize)
        {
            if (_isMergeBusy)
                return;
            _mergeBySizeMode = bySize && _isFinishedSizeColumnActive;
            UpdateMergeOutputModeUi();
            RefreshMergeGrid();
        }

        private void UpdateMergeOutputModeUi()
        {
            if (_mergeModeSwitchWrap == null || _btnExecuteMerge == null)
                return;

            bool showSwitch = _isFinishedSizeColumnActive;
            _mergeModeSwitchWrap.Visible = showSwitch;
            if (!showSwitch)
                _mergeBySizeMode = false;

            ApplyMergeModeChipStyle(_btnMergeModeSingle, !_mergeBySizeMode, Color.FromArgb(22, 119, 255));
            ApplyMergeModeChipStyle(_btnMergeModeBySize, _mergeBySizeMode, Color.FromArgb(109, 40, 217));

            _lblMergeFileNameTitle.Text = _mergeBySizeMode ? "输出文件前缀" : "合并文件名";

            if (_mergeBySizeMode && _mergeItems.Count > 0)
            {
                string baseOutput = BuildBaseMergeOutputPath(out _);
                var groups = PdfSplitService.BuildFinishedSizeGroups(_mergeItems, baseOutput);
                int undetectedCount = _mergeItems.Count(x => !x.FinishedSize.HasValue);

                _mergeGroupPreviewPanel.Visible = true;
                if (undetectedCount > 0)
                {
                    _mergeGroupPreviewPanel.BackColor = Color.FromArgb(255, 251, 235);
                    _lblMergeGroupPreview.ForeColor = Color.FromArgb(180, 83, 9);
                    _lblMergeGroupPreview.Text =
                        $"⚠ 有 {undetectedCount} 个未识别（点击表格「未识别 ▾」可选择或填写），按当前顺序将生成 {groups.Count} 个文件：" +
                        string.Join(" ｜ ", groups.Select(g => $"{g.OutputFileName}({g.Items.Count}个·{g.TotalPages}页)"));
                }
                else
                {
                    _mergeGroupPreviewPanel.BackColor = Color.FromArgb(245, 243, 255);
                    _lblMergeGroupPreview.ForeColor = Color.FromArgb(91, 33, 182);
                    _lblMergeGroupPreview.Text =
                        $"按当前顺序分为 {groups.Count} 个文件：" +
                        string.Join(" ｜ ", groups.Select(g => $"{g.OutputFileName}({g.Items.Count}个·{g.TotalPages}页)"));
                }

                _btnExecuteMerge.Tag = "custom_style";
                _btnExecuteMerge.Type = AntdUI.TTypeMini.Default;
                _btnExecuteMerge.DefaultBack = Color.FromArgb(109, 40, 217);
                _btnExecuteMerge.DefaultBorderColor = Color.FromArgb(109, 40, 217);
                _btnExecuteMerge.ForeColor = Color.White;
                _btnExecuteMerge.MinimumSize = new Size(228, 34);
                _btnExecuteMerge.Text = groups.Count > 0 ? $"按成品尺寸分别合并 ({groups.Count} 个文件)" : "按成品尺寸分别合并";
            }
            else
            {
                _mergeGroupPreviewPanel.Visible = false;
                _btnExecuteMerge.Tag = null;
                _btnExecuteMerge.Type = AntdUI.TTypeMini.Primary;
                _btnExecuteMerge.MinimumSize = new Size(162, 34);
                _btnExecuteMerge.Text = "合并为一个 PDF";
            }
        }

        private static void ApplyMergeModeChipStyle(AntdUI.Button btn, bool active, Color activeBack)
        {
            if (btn == null)
                return;
            btn.Tag = "custom_style";
            btn.Type = AntdUI.TTypeMini.Default;
            btn.BorderWidth = 0f;
            if (active)
            {
                btn.DefaultBack = activeBack;
                btn.DefaultBorderColor = activeBack;
                btn.ForeColor = Color.White;
            }
            else
            {
                btn.DefaultBack = Color.Transparent;
                btn.DefaultBorderColor = Color.Transparent;
                btn.ForeColor = Color.FromArgb(71, 85, 105);
            }
        }

        private void RefreshMergeGrid(bool isScanning = false)
        {
            _isRefreshingMergeGrid = true;
            try
            {
                bool hasItems = _mergeItems.Count > 0;
                _mergeGridContainer.Padding = hasItems ? Padding.Empty : new Padding(14);
                _mergeEmptyCard.Visible = !hasItems;
                _dgvMerge.Visible = hasItems;

                _dgvMerge.Rows.Clear();

                int curPage = 1;
                int totalPages = 0;

                // 为按成品尺寸排序或分组合并模式下的同尺寸组分配柔和分组色，方便一眼核对同尺寸批次
                var groupColorPalette = new[]
                {
                    Color.FromArgb(245, 250, 255),
                    Color.FromArgb(247, 245, 255),
                    Color.FromArgb(243, 252, 247),
                    Color.FromArgb(255, 251, 240)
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
                        ? (item.FinishedSize.HasValue ? $"{PitStopFinishedSizeService.Format(item.FinishedSize.Value)} ▾" : "未识别 ▾")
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
                            sizeCell.ToolTipText = "点击「未识别 ▾」从已识别尺寸中选择，或双击手动填写（如 45*45）";
                        }
                        else if (item.IsFinishedSizeDetected && item.FinishedSize.HasValue)
                        {
                            sizeCell.Style.ForeColor = item.IsFinishedSizeManual
                                ? Color.FromArgb(29, 78, 216)
                                : Color.FromArgb(109, 40, 217);
                            sizeCell.ToolTipText = "点击右侧「▾」切换已识别尺寸，或双击手动修改";
                            if (_mergeSortColumn == PdfMergeSortColumn.FinishedSize || _mergeBySizeMode)
                            {
                                string key = PitStopFinishedSizeService.Format(item.FinishedSize.Value);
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
                    int groupCount = PdfSplitService.BuildFinishedSizeGroups(_mergeItems, "group").Count;
                    _lblMergeStats.Text = $"{_mergeItems.Count} 个文件 · 共 {totalPages} 页 · 已识别 {detected} / 未识别 {undetected}（{groupCount} 组）";
                }
            }
            finally
            {
                _isRefreshingMergeGrid = false;
            }
        }

        private string BuildBaseMergeOutputPath(out string outputDir)
        {
            outputDir = _txtMergeOutputDir.Text?.Trim();
            if (string.IsNullOrWhiteSpace(outputDir) && _mergeItems.Count > 0)
                outputDir = Path.GetDirectoryName(_mergeItems[0].FilePath);

            string rawName = _txtMergeOutputName.Text?.Trim();
            if (string.IsNullOrWhiteSpace(rawName))
                rawName = $"合批待处理_{DateTime.Now:HHmm}.pdf";

            string cleanName = PdfMergeManifestHelper.EnsurePdfExtension(
                PdfMergeManifestHelper.SanitizeFileName(PdfMergeManifestHelper.StripPdfExtension(rawName)));
            return string.IsNullOrWhiteSpace(outputDir) ? cleanName : Path.Combine(outputDir, cleanName);
        }

        private async void BtnExecuteMerge_Click(object sender, EventArgs e)
        {
            await ExecuteMergeAsync();
        }

        internal async Task ExecuteMergeAsync()
        {
            EnsureServices();
            if (_isMergeBusy)
                return;

            if (_mergeItems.Count == 0)
            {
                ShowWarning("请先添加需要合并的 PDF 文件。");
                return;
            }

            string outputPath = BuildBaseMergeOutputPath(out string outputDir);
            if (string.IsNullOrWhiteSpace(outputDir))
            {
                ShowWarning("请先选择合并文件的保存目录。");
                return;
            }

            var snapshot = _mergeItems.ToList();
            bool bySize = _mergeBySizeMode && _isFinishedSizeColumnActive;

            SetMergeBusyState(true, bySize ? "正在按成品尺寸分别合并 PDF 并写入拆分账本..." : "正在合并 PDF 并写入拆分账本...");
            _mergeProgressBar.Value = 0;
            _mergeCts = new CancellationTokenSource();
            _lastMergedSingleResult = null;
            _lastMergedGroupResults.Clear();

            try
            {
                if (bySize)
                {
                    var groupedResult = await Task.Run(() => _pdfSplitService.MergePdfFilesByFinishedSize(
                        snapshot,
                        outputPath,
                        _mergeCts.Token,
                        (current, total, message) =>
                        {
                            if (!IsDisposed && IsHandleCreated)
                            {
                                BeginInvoke(new Action(() =>
                                {
                                    _mergeProgressBar.Value = Math.Max(0, Math.Min(100, (int)((double)current / Math.Max(1, total) * 100)));
                                    _lblMergeStatus.Text = message;
                                }));
                            }
                        }), _mergeCts.Token);

                    if (groupedResult.Success && groupedResult.GroupResults.Count > 0)
                    {
                        _lastMergedGroupResults.AddRange(groupedResult.GroupResults);
                        _lastMergedPdfPath = groupedResult.GroupResults[0].OutputPath;
                        string namesSummary = string.Join("、", groupedResult.GroupResults.Select(g => Path.GetFileName(g.OutputPath)));
                        _lblMergeResultInfo.Text =
                            $"✓ 已按成品尺寸分别合并生成 {groupedResult.GroupResults.Count} 个文件（{groupedResult.MergedFileCount} 个源 PDF，共 {groupedResult.TotalPages} 页）：{namesSummary}";
                        _mergeResultBanner.Visible = true;
                        _lblMergeStatus.Text = $"分组合并完成：共生成 {groupedResult.GroupResults.Count} 个文件（保存在 {outputDir}）";
                        _lblMergeStatus.ForeColor = Color.FromArgb(4, 120, 87);
                        RefreshTopHistoryHint();
                    }
                    else if (groupedResult.Canceled)
                    {
                        if (groupedResult.GroupResults.Count > 0)
                        {
                            _lastMergedGroupResults.AddRange(groupedResult.GroupResults);
                            _lastMergedPdfPath = groupedResult.GroupResults[0].OutputPath;
                        }
                        _lblMergeStatus.Text = groupedResult.ErrorMessage ?? "合并操作已取消";
                        _lblMergeStatus.ForeColor = Color.DarkOrange;
                    }
                    else
                    {
                        _lblMergeStatus.Text = $"按尺寸分别合并失败：{groupedResult.ErrorMessage}";
                        _lblMergeStatus.ForeColor = Color.Red;
                        ShowError($"按成品尺寸分别合并失败：\n{groupedResult.ErrorMessage}");
                    }
                }
                else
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
                        _lastMergedSingleResult = result;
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
            if (_btnMergeModeSingle != null)
                _btnMergeModeSingle.Enabled = !busy;
            if (_btnMergeModeBySize != null)
                _btnMergeModeBySize.Enabled = !busy;
            _btnCancelMerge.Enabled = busy;

            if (!string.IsNullOrEmpty(statusText))
            {
                _lblMergeStatus.Text = statusText;
                _lblMergeStatus.ForeColor = Color.FromArgb(0, 120, 215);
            }
        }

        private void BtnOpenMergedFile_Click(object sender, EventArgs e)
        {
            if (_lastMergedGroupResults.Count > 1)
            {
                ShowMergedGroupPickerMenu(_btnOpenMergedFile, OpenMergedPath);
                return;
            }
            OpenMergedPath(_lastMergedPdfPath);
        }

        private void OpenMergedPath(string filePath)
        {
            if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath))
            {
                ShowWarning("合并文件不存在或已被移动。");
                return;
            }

            try
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = filePath,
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

        internal void BtnGoToSplitAfterMerge_Click(object sender, EventArgs e)
        {
            if (_lastMergedGroupResults.Count > 1)
            {
                ShowMergedGroupPickerMenu(_btnGoToSplitAfterMerge, path =>
                {
                    SwitchMode(PanelMode.Split);
                    if (!string.IsNullOrWhiteSpace(path) && File.Exists(path))
                    {
                        var grp = _lastMergedGroupResults.FirstOrDefault(g =>
                            string.Equals(g.OutputPath, path, StringComparison.OrdinalIgnoreCase));
                        _ = LoadPdfFileAsync(path, grp?.TotalPages, grp?.Manifest);
                    }
                });
                return;
            }

            SwitchMode(PanelMode.Split);
            if (_lastMergedGroupResults.Count == 1)
            {
                var singleGrp = _lastMergedGroupResults[0];
                if (!string.IsNullOrWhiteSpace(singleGrp.OutputPath) && File.Exists(singleGrp.OutputPath))
                {
                    _ = LoadPdfFileAsync(singleGrp.OutputPath, singleGrp.TotalPages, singleGrp.Manifest);
                }
                return;
            }

            if (!string.IsNullOrWhiteSpace(_lastMergedPdfPath) && File.Exists(_lastMergedPdfPath))
            {
                bool matchesCached = _lastMergedSingleResult != null &&
                    string.Equals(_lastMergedSingleResult.OutputPath, _lastMergedPdfPath, StringComparison.OrdinalIgnoreCase);
                _ = LoadPdfFileAsync(
                    _lastMergedPdfPath,
                    matchesCached ? _lastMergedSingleResult.TotalPages : (int?)null,
                    matchesCached ? _lastMergedSingleResult.Manifest : null);
            }
        }

        private void ShowMergedGroupPickerMenu(Control anchor, Action<string> onPick)
        {
            var menu = new ContextMenuStrip();
            foreach (var grp in _lastMergedGroupResults)
            {
                string fileName = Path.GetFileName(grp.OutputPath);
                var item = new ToolStripMenuItem($"{grp.SizeLabel} · {fileName}（{grp.MergedFileCount}个·{grp.TotalPages}页）");
                string path = grp.OutputPath;
                item.Click += (_, _) => onPick?.Invoke(path);
                menu.Items.Add(item);
            }
            menu.Show(anchor, new Point(0, anchor.Height));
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
                _ = LoadPdfFileAsync(files[0]);
            }
            else if (ext == ".xlsx" || ext == ".xls" || ext == ".csv")
            {
                LoadExcelFile(files[0]);
            }
        }

        private Task LoadPdfFile(string filePath) => LoadPdfFileAsync(filePath);

        internal async Task LoadPdfFileAsync(string filePath, int? knownPageCount = null, PdfMergeManifest knownManifest = null)
        {
            EnsureServices();
            if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath))
                return;

            _splitLoadCts?.Cancel();
            _splitLoadCts?.Dispose();
            var cts = new CancellationTokenSource();
            _splitLoadCts = cts;

            _currentPdfPath = filePath;
            _currentSourcePageCount = knownPageCount;
            _txtPdfPath.Text = _currentPdfPath;

            int? pageCount = knownPageCount;
            PdfMergeManifest manifest = knownManifest;

            // 若缺少缓存（例如外部拖入或浏览选择），单次在后台线程打开 PDF 读取页数和内嵌账本，绝不卡死界面
            if (!pageCount.HasValue || manifest == null)
            {
                _lblAutoMatched.Visible = false;
                _lblSourcePageCount.Text = "读取中…";
                _lblStatus.Text = "正在后台读取 PDF 页数与合并清单…";
                _lblStatus.ForeColor = Color.FromArgb(0, 120, 215);

                try
                {
                    var loaded = await Task.Run(
                        () => PdfMergeManifestHelper.ReadPageCountAndManifestForPdf(filePath),
                        cts.Token);

                    if (cts.IsCancellationRequested || IsDisposed ||
                        !string.Equals(_currentPdfPath, filePath, StringComparison.OrdinalIgnoreCase))
                    {
                        return;
                    }

                    pageCount = knownPageCount ?? loaded.PageCount;
                    manifest = knownManifest ?? loaded.Manifest;
                    _currentSourcePageCount = pageCount;
                }
                catch (OperationCanceledException)
                {
                    return;
                }
                catch (Exception ex)
                {
                    LogHelper.Warn($"异步读取拆分 PDF 失败 ({Path.GetFileName(filePath)}): {ex.Message}");
                }
            }

            _lblSourcePageCount.Text = pageCount.HasValue
                ? $"共 {pageCount.Value} 页"
                : "无法读取页数";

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
            _dgvPreview.SuspendLayout();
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
                _dgvPreview.ResumeLayout();
                _isRecalculating = false;
            }

            UpdateSequenceExampleLabel();
        }

        private PdfSplitRenameRule GetCurrentRenameRule()
        {
            return new PdfSplitRenameRule
            {
                Prefix = _txtPrefix.Text ?? string.Empty,
                Suffix = _txtSuffix.Text ?? string.Empty,
                FindText = _txtFindText.Text ?? string.Empty,
                ReplaceText = _txtReplaceText.Text ?? string.Empty,
                SequenceEnabled = _sequenceEnabled,
                SequencePosition = _sequencePosition,
                SequenceStart = _sequenceStart,
                SequencePadWidth = _sequencePadWidth,
                SequenceSeparator = _sequenceSeparator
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
            _sequenceEnabled = false;
            UpdateSequenceUi();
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

        private void BtnToggleSequence_Click(object sender, EventArgs e)
        {
            _sequenceEnabled = !_sequenceEnabled;
            UpdateSequenceUi();
            ApplyRenameRuleToGrid(clearManualOverrides: false);
        }

        private void BtnSeqPosBefore_Click(object sender, EventArgs e)
        {
            SetSequenceOption(() => _sequencePosition = PdfSplitSequencePosition.BeforeName);
        }

        private void BtnSeqPosAfter_Click(object sender, EventArgs e)
        {
            SetSequenceOption(() => _sequencePosition = PdfSplitSequencePosition.AfterName);
        }

        private void BtnSeqPad1_Click(object sender, EventArgs e)
        {
            SetSequenceOption(() => _sequencePadWidth = 1);
        }

        private void BtnSeqPad2_Click(object sender, EventArgs e)
        {
            SetSequenceOption(() => _sequencePadWidth = 2);
        }

        private void BtnSeqPad3_Click(object sender, EventArgs e)
        {
            SetSequenceOption(() => _sequencePadWidth = 3);
        }

        private void BtnSeqSepUnder_Click(object sender, EventArgs e)
        {
            SetSequenceOption(() => _sequenceSeparator = "_");
        }

        private void BtnSeqSepDash_Click(object sender, EventArgs e)
        {
            SetSequenceOption(() => _sequenceSeparator = "-");
        }

        private void BtnSeqSepSpace_Click(object sender, EventArgs e)
        {
            SetSequenceOption(() => _sequenceSeparator = " ");
        }

        private void BtnSeqSepNone_Click(object sender, EventArgs e)
        {
            SetSequenceOption(() => _sequenceSeparator = string.Empty);
        }

        private void TxtSeqStart_TextChanged(object sender, EventArgs e)
        {
            if (_isUpdatingRenameInputs)
                return;

            string raw = (_txtSeqStart.Text ?? string.Empty).Trim();
            _sequenceStart = int.TryParse(raw, out int parsed) ? Math.Max(0, parsed) : 1;
            ApplyRenameRuleToGrid(clearManualOverrides: false);
        }

        private void SetSequenceOption(Action update)
        {
            update();
            UpdateSequenceUi();
            ApplyRenameRuleToGrid(clearManualOverrides: false);
        }

        private void UpdateSequenceUi()
        {
            _splitPagePanel.SuspendLayout();
            _splitTopContainer.SuspendLayout();
            _splitRenameCard.SuspendLayout();
            try
            {
                _btnToggleSequence.Tag = "custom_style";
                if (_sequenceEnabled)
                {
                    _btnToggleSequence.Text = "# 加序号 ✓";
                    _btnToggleSequence.Type = AntdUI.TTypeMini.Primary;
                    _btnToggleSequence.DefaultBack = Color.FromArgb(22, 119, 255);
                    _btnToggleSequence.DefaultBorderColor = Color.FromArgb(22, 119, 255);
                    _btnToggleSequence.ForeColor = Color.White;
                    _btnToggleSequence.Font = new Font("微软雅黑", 8.5F, FontStyle.Bold);
                }
                else
                {
                    _btnToggleSequence.Text = "# 加序号";
                    _btnToggleSequence.Type = AntdUI.TTypeMini.Default;
                    _btnToggleSequence.DefaultBack = Color.FromArgb(238, 245, 255);
                    _btnToggleSequence.DefaultBorderColor = Color.FromArgb(147, 197, 253);
                    _btnToggleSequence.ForeColor = Color.FromArgb(22, 119, 255);
                    _btnToggleSequence.Font = new Font("微软雅黑", 8.5F, FontStyle.Regular);
                }

                ApplySequenceChipStyle(_btnSeqPosBefore, _sequencePosition == PdfSplitSequencePosition.BeforeName);
                ApplySequenceChipStyle(_btnSeqPosAfter, _sequencePosition == PdfSplitSequencePosition.AfterName);
                ApplySequenceChipStyle(_btnSeqPad1, _sequencePadWidth == 1);
                ApplySequenceChipStyle(_btnSeqPad2, _sequencePadWidth == 2);
                ApplySequenceChipStyle(_btnSeqPad3, _sequencePadWidth == 3);
                ApplySequenceChipStyle(_btnSeqSepUnder, _sequenceSeparator == "_");
                ApplySequenceChipStyle(_btnSeqSepDash, _sequenceSeparator == "-");
                ApplySequenceChipStyle(_btnSeqSepSpace, _sequenceSeparator == " ");
                ApplySequenceChipStyle(_btnSeqSepNone, string.IsNullOrEmpty(_sequenceSeparator));

                _splitSequenceBar.Visible = _sequenceEnabled;
                _splitRenameCard.Height = _sequenceEnabled ? 92 : 50;
                _splitTopContainer.Height = _sequenceEnabled ? 150 : 108;
            }
            finally
            {
                _splitRenameCard.ResumeLayout(true);
                _splitTopContainer.ResumeLayout(true);
                _splitPagePanel.ResumeLayout(true);
            }

            UpdateSequenceExampleLabel();
        }

        private static void ApplySequenceChipStyle(AntdUI.Button btn, bool active)
        {
            btn.Tag = "custom_style";
            if (active)
            {
                btn.Type = AntdUI.TTypeMini.Primary;
                btn.DefaultBack = Color.FromArgb(22, 119, 255);
                btn.DefaultBorderColor = Color.FromArgb(22, 119, 255);
                btn.ForeColor = Color.White;
                btn.Font = new Font("微软雅黑", 8.25F, FontStyle.Bold);
            }
            else
            {
                btn.Type = AntdUI.TTypeMini.Default;
                btn.DefaultBack = Color.White;
                btn.DefaultBorderColor = Color.FromArgb(203, 213, 225);
                btn.ForeColor = Color.FromArgb(51, 65, 85);
                btn.Font = new Font("微软雅黑", 8.25F, FontStyle.Regular);
            }
        }

        private void UpdateSequenceExampleLabel()
        {
            string sampleOriginal = "原文件名.pdf";
            if (_dgvPreview != null && _dgvPreview.Rows.Count > 0)
            {
                var firstMeta = EnsureRowMeta(_dgvPreview.Rows[0], 0);
                if (!string.IsNullOrWhiteSpace(firstMeta.OriginalFileName))
                    sampleOriginal = firstMeta.OriginalFileName;
            }

            string example = PdfMergeManifestHelper.ApplyRenameRule(sampleOriginal, GetCurrentRenameRule(), 1);
            _lblSeqExample.Text = $"示例：{example}";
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
            UpdateSequenceExampleLabel();

            if (_dgvPreview.Rows.Count == 0)
                return;

            var rule = GetCurrentRenameRule();
            _isRecalculating = true;
            _dgvPreview.SuspendLayout();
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
                _dgvPreview.ResumeLayout();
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
                    _ = LoadPdfFileAsync(dialog.FileName);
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
                _dgvPreview.ResumeLayout();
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

            _dgvPreview.SuspendLayout();
            try
            {
                // 优先复用已缓存的总页数，避免每次改动表格单元格都同步重新解析超大 PDF
                int? totalSourcePages = _currentSourcePageCount;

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
                _dgvPreview.ResumeLayout();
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
