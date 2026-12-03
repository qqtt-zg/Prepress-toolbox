using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using WindowsFormsApp3.Helpers;
using WindowsFormsApp3.Services;
using WindowsFormsApp3.Utils;

namespace WindowsFormsApp3.Forms.Panels
{
    /// <summary>
    /// PDF拆分面板
    /// 支持直接从剪贴板粘贴表格数据、手动编辑数据或导入Excel/CSV按页数范围拆分PDF
    /// </summary>
    public partial class PdfSplitPanel : BasePanelControl
    {
        public override string PanelKey => "pdf_split";
        public override string DisplayName => "PDF拆分";
        public override string IconName => "FileSplitOutlined";

        private PdfSplitService _pdfSplitService;
        private PdfSplitExcelHelper _excelHelper;
        private string _currentPdfPath;
        private List<PageRangeInfo> _currentPageRanges;
        private CancellationTokenSource _cancellationTokenSource;
        private bool _isRecalculating;

        public PdfSplitPanel()
        {
            InitializeComponent();
            InitializeDragDrop();
            InitializeGridEventsAndMenu();
            LoadIcons();
        }

        private void LoadIcons()
        {
            // 加载PDF拆分图标
            string iconPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Resources", "Icons", "PdfSplit.ico");
            if (File.Exists(iconPath))
            {
                using (var stream = File.OpenRead(iconPath))
                {
                    var icon = new Icon(stream);
                    _lblPdfIcon.BackgroundImage = icon.ToBitmap();
                    _lblPdfIcon.BackgroundImageLayout = ImageLayout.Zoom;
                }
                _lblPdfIcon.Text = null;
            }
        }

        protected override void InitializePanel()
        {
            base.InitializePanel();

            _pdfSplitService = new PdfSplitService();
            _excelHelper = new PdfSplitExcelHelper();
            _currentPageRanges = new List<PageRangeInfo>();
            _cancellationTokenSource = null;
            _isRecalculating = false;
        }

        private void InitializeDragDrop()
        {
            // 设置PDF输入框与表格拖拽
            _txtPdfPath.AllowDrop = true;
            _dgvPreview.AllowDrop = true;

            _txtPdfPath.DragEnter += Control_DragEnter;
            _txtPdfPath.DragDrop += Control_DragDrop;

            _dgvPreview.DragEnter += Control_DragEnter;
            _dgvPreview.DragDrop += Control_DragDrop;
        }

        private void InitializeGridEventsAndMenu()
        {
            // 监听单元格编辑与键盘操作
            _dgvPreview.CellValueChanged += DgvPreview_CellValueChanged;
            _dgvPreview.RowsRemoved += DgvPreview_RowsRemoved;
            _dgvPreview.KeyDown += DgvPreview_KeyDown;

            // 创建右键菜单
            var contextMenu = new ContextMenuStrip();
            var mnuPaste = new ToolStripMenuItem("粘贴数据 (&V)\tCtrl+V", null, (s, e) => PasteFromClipboard());
            var mnuAddRow = new ToolStripMenuItem("添加行 (&A)", null, (s, e) => AddNewRow());
            var mnuDeleteRow = new ToolStripMenuItem("删除选中行 (&D)\tDelete", null, (s, e) => DeleteSelectedRows());
            var mnuClear = new ToolStripMenuItem("清空表格 (&C)", null, (s, e) => ClearTable());

            contextMenu.Items.Add(mnuPaste);
            contextMenu.Items.Add(new ToolStripSeparator());
            contextMenu.Items.Add(mnuAddRow);
            contextMenu.Items.Add(mnuDeleteRow);
            contextMenu.Items.Add(new ToolStripSeparator());
            contextMenu.Items.Add(mnuClear);

            _dgvPreview.ContextMenuStrip = contextMenu;
        }

        private void Control_DragEnter(object sender, DragEventArgs e)
        {
            if (e.Data.GetDataPresent(DataFormats.FileDrop))
            {
                string[] files = (string[])e.Data.GetData(DataFormats.FileDrop);
                if (files.Length > 0)
                {
                    string ext = Path.GetExtension(files[0]).ToLower();
                    if (ext == ".pdf" || ext == ".xlsx" || ext == ".xls" || ext == ".csv")
                    {
                        e.Effect = DragDropEffects.Copy;
                        return;
                    }
                }
            }
            e.Effect = DragDropEffects.None;
        }

        private void Control_DragDrop(object sender, DragEventArgs e)
        {
            if (e.Data.GetDataPresent(DataFormats.FileDrop))
            {
                string[] files = (string[])e.Data.GetData(DataFormats.FileDrop);
                if (files.Length > 0)
                {
                    string ext = Path.GetExtension(files[0]).ToLower();
                    if (ext == ".pdf")
                    {
                        LoadPdfFile(files[0]);
                    }
                    else if (ext == ".xlsx" || ext == ".xls" || ext == ".csv")
                    {
                        LoadExcelFile(files[0]);
                    }
                }
            }
        }

        private void LoadPdfFile(string filePath)
        {
            if (!File.Exists(filePath))
                return;

            _currentPdfPath = filePath;
            _txtPdfPath.Text = _currentPdfPath;

            // 获取源PDF页数
            var pageCount = _pdfSplitService.GetSourcePageCount(_currentPdfPath);
            _lblSourcePageCount.Text = pageCount.HasValue
                ? $"源PDF总页数: {pageCount.Value}"
                : "无法读取PDF页数";

            RecalculateRangesFromGrid();
        }

        private void LoadExcelFile(string filePath)
        {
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

                _isRecalculating = true;
                _dgvPreview.Rows.Clear();
                foreach (var row in excelRows)
                {
                    string fileName = row.FileName;
                    if (!string.IsNullOrEmpty(fileName) && !fileName.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase))
                    {
                        fileName += ".pdf";
                    }

                    _dgvPreview.Rows.Add(
                        (_dgvPreview.Rows.Count + 1).ToString(),
                        fileName,
                        row.PageCount.ToString(),
                        "",
                        ""
                    );
                }
                _isRecalculating = false;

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
            using (OpenFileDialog dialog = new OpenFileDialog())
            {
                dialog.Filter = "PDF文件|*.pdf";
                dialog.Title = "选择源PDF文件";

                if (dialog.ShowDialog() == DialogResult.OK)
                {
                    LoadPdfFile(dialog.FileName);
                }
            }
        }

        private void BtnBrowseExcel_Click(object sender, EventArgs e)
        {
            using (OpenFileDialog dialog = new OpenFileDialog())
            {
                dialog.Filter = "表格文件|*.xlsx;*.xls;*.csv|Excel文件|*.xlsx;*.xls|CSV文件|*.csv|所有文件|*.*";
                dialog.Title = "选择用于拆分的Excel或CSV文件";

                if (dialog.ShowDialog() == DialogResult.OK)
                {
                    LoadExcelFile(dialog.FileName);
                }
            }
        }

        private void BtnPaste_Click(object sender, EventArgs e)
        {
            PasteFromClipboard();
        }

        private void BtnAddRow_Click(object sender, EventArgs e)
        {
            AddNewRow();
        }

        private void BtnDeleteRow_Click(object sender, EventArgs e)
        {
            DeleteSelectedRows();
        }

        private void BtnClearTable_Click(object sender, EventArgs e)
        {
            ClearTable();
        }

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

            RecalculateRangesFromGrid();
        }

        private void DgvPreview_RowsRemoved(object sender, DataGridViewRowsRemovedEventArgs e)
        {
            if (_isRecalculating)
                return;

            RecalculateRangesFromGrid();
        }

        /// <summary>
        /// 从系统剪贴板智能解析并填入表格
        /// </summary>
        public void PasteFromClipboard()
        {
            try
            {
                if (!Clipboard.ContainsText())
                {
                    _lblStatus.Text = "剪贴板中没有可粘贴的文本数据";
                    _lblStatus.ForeColor = Color.Orange;
                    return;
                }

                string clipboardText = Clipboard.GetText();
                var items = PdfSplitClipboardParser.Parse(clipboardText, _currentPdfPath);
                if (items == null || items.Count == 0)
                {
                    _lblStatus.Text = "未能从剪贴板识别出有效的拆分数据（请检查内容格式）";
                    _lblStatus.ForeColor = Color.Orange;
                    return;
                }

                _isRecalculating = true;

                // 若当前表格已有数据，直接在末尾追加；若为空则填充
                int startIndex = _dgvPreview.Rows.Count;
                foreach (var item in items)
                {
                    _dgvPreview.Rows.Add(
                        (startIndex + 1).ToString(),
                        item.FileName,
                        item.PageCount.ToString(),
                        "",
                        ""
                    );
                    startIndex++;
                }

                _isRecalculating = false;

                RecalculateRangesFromGrid();

                _lblStatus.Text = $"已成功从剪贴板粘贴 {items.Count} 条拆分项！";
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

        /// <summary>
        /// 手动添加一行
        /// </summary>
        private void AddNewRow()
        {
            _isRecalculating = true;
            int nextIndex = _dgvPreview.Rows.Count + 1;
            string defaultName = string.IsNullOrEmpty(_currentPdfPath)
                ? $"拆分文件_{nextIndex:D2}.pdf"
                : $"{Path.GetFileNameWithoutExtension(_currentPdfPath)}_{nextIndex:D2}.pdf";

            int rowIndex = _dgvPreview.Rows.Add(
                nextIndex.ToString(),
                defaultName,
                "1",
                "",
                ""
            );
            _isRecalculating = false;

            RecalculateRangesFromGrid();

            // 聚焦到新行
            if (rowIndex >= 0 && rowIndex < _dgvPreview.Rows.Count)
            {
                _dgvPreview.ClearSelection();
                _dgvPreview.Rows[rowIndex].Selected = true;
                _dgvPreview.CurrentCell = _dgvPreview[1, rowIndex];
            }
        }

        /// <summary>
        /// 删除选中的行
        /// </summary>
        private void DeleteSelectedRows()
        {
            if (_dgvPreview.SelectedRows.Count == 0 && _dgvPreview.SelectedCells.Count == 0)
                return;

            var rowsToDelete = new HashSet<int>();
            foreach (DataGridViewRow row in _dgvPreview.SelectedRows)
            {
                if (row.Index >= 0 && row.Index < _dgvPreview.Rows.Count)
                {
                    rowsToDelete.Add(row.Index);
                }
            }
            foreach (DataGridViewCell cell in _dgvPreview.SelectedCells)
            {
                if (cell.RowIndex >= 0 && cell.RowIndex < _dgvPreview.Rows.Count)
                {
                    rowsToDelete.Add(cell.RowIndex);
                }
            }

            if (rowsToDelete.Count == 0)
                return;

            _isRecalculating = true;
            var sortedIndices = new List<int>(rowsToDelete);
            sortedIndices.Sort((a, b) => b.CompareTo(a)); // 从后往前删除

            foreach (int idx in sortedIndices)
            {
                if (idx >= 0 && idx < _dgvPreview.Rows.Count)
                {
                    _dgvPreview.Rows.RemoveAt(idx);
                }
            }

            _isRecalculating = false;
            RecalculateRangesFromGrid();
        }

        /// <summary>
        /// 清空表格
        /// </summary>
        private void ClearTable()
        {
            _isRecalculating = true;
            _dgvPreview.Rows.Clear();
            _currentPageRanges.Clear();
            _isRecalculating = false;

            _lblStatus.Text = "就绪 - 表格已清空，可按 Ctrl+V 粘贴数据";
            _lblStatus.ForeColor = Color.Gray;
        }

        /// <summary>
        /// 遍历当前表格数据，自动重新累计计算每一行的起止页码及校验
        /// </summary>
        private void RecalculateRangesFromGrid()
        {
            if (_isRecalculating)
                return;

            _isRecalculating = true;
            _currentPageRanges.Clear();

            int currentPage = 1;
            int validItemCount = 0;

            try
            {
                for (int i = 0; i < _dgvPreview.Rows.Count; i++)
                {
                    var row = _dgvPreview.Rows[i];

                    // 更新序号
                    row.Cells[0].Value = (i + 1).ToString();

                    // 读取文件名
                    string fileName = row.Cells[1].Value?.ToString()?.Trim();
                    if (string.IsNullOrEmpty(fileName))
                    {
                        fileName = $"文件_{i + 1:D2}.pdf";
                        row.Cells[1].Value = fileName;
                    }
                    else if (!fileName.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase))
                    {
                        fileName += ".pdf";
                        row.Cells[1].Value = fileName;
                    }

                    // 读取并校验页数
                    string pageStr = row.Cells[2].Value?.ToString()?.Trim();
                    if (!int.TryParse(pageStr, out int pageCount) || pageCount <= 0)
                    {
                        pageCount = 1;
                        row.Cells[2].Value = "1";
                    }

                    int startPage = currentPage;
                    int endPage = currentPage + pageCount - 1;

                    row.Cells[3].Value = startPage.ToString();
                    row.Cells[4].Value = endPage.ToString();

                    _currentPageRanges.Add(new PageRangeInfo
                    {
                        Index = i + 1,
                        OutputFileName = fileName,
                        StartPage = startPage,
                        EndPage = endPage
                    });

                    currentPage = endPage + 1;
                    validItemCount++;
                }

                // 校验总页数与源PDF
                if (validItemCount == 0)
                {
                    _lblStatus.Text = "就绪 - 请粘贴或添加拆分项";
                    _lblStatus.ForeColor = Color.Gray;
                    return;
                }

                int totalRequiredPages = currentPage - 1;

                if (!string.IsNullOrEmpty(_currentPdfPath) && File.Exists(_currentPdfPath))
                {
                    int? totalSourcePages = _pdfSplitService.GetSourcePageCount(_currentPdfPath);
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
                            _lblStatus.ForeColor = Color.Green;
                        }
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

        private void BtnCancel_Click(object sender, EventArgs e)
        {
            if (_cancellationTokenSource != null && !_cancellationTokenSource.IsCancellationRequested)
            {
                _cancellationTokenSource.Cancel();
                _lblStatus.Text = "正在取消...";
                _lblStatus.ForeColor = Color.Orange;
            }
        }

        private async void BtnExecuteSplit_Click(object sender, EventArgs e)
        {
            if (string.IsNullOrEmpty(_currentPdfPath) || !File.Exists(_currentPdfPath))
            {
                ShowWarning("请先选择源PDF文件！");
                return;
            }

            if (_currentPageRanges == null || _currentPageRanges.Count == 0)
            {
                ShowWarning("表格中没有拆分数据，请先按 Ctrl+V 粘贴或添加拆分项！");
                return;
            }

            int? totalSourcePages = _pdfSplitService.GetSourcePageCount(_currentPdfPath);
            int lastEndPage = _currentPageRanges[_currentPageRanges.Count - 1].EndPage;
            if (totalSourcePages.HasValue && lastEndPage > totalSourcePages.Value)
            {
                if (!ShowConfirm($"警告：表格累计结束页码为 {lastEndPage}，超出了源PDF总页数({totalSourcePages.Value})！\n\n超出范围的文件可能会被跳过，是否仍要继续？"))
                {
                    return;
                }
            }

            // 选择输出目录
            string outputDir;
            using (FolderBrowserDialog dialog = new FolderBrowserDialog())
            {
                dialog.Description = "选择拆分文件输出目录";
                dialog.SelectedPath = Path.GetDirectoryName(_currentPdfPath);

                if (dialog.ShowDialog() != DialogResult.OK)
                    return;

                outputDir = dialog.SelectedPath;
            }

            // 确认操作
            if (!ShowConfirm($"确定要将源文件拆分为 {_currentPageRanges.Count} 个新PDF文件吗？\n\n输出目录:\n{outputDir}"))
                return;

            // 禁用按钮，启用取消按钮
            _btnExecuteSplit.Enabled = false;
            _btnPaste.Enabled = false;
            _btnAddRow.Enabled = false;
            _btnDeleteRow.Enabled = false;
            _btnClearTable.Enabled = false;
            _btnCancel.Enabled = true;
            _progressBar.Value = 0;
            _lblStatus.Text = "正在拆分处理中...";
            _lblStatus.ForeColor = Color.Blue;

            _cancellationTokenSource = new CancellationTokenSource();

            try
            {
                await Task.Run(() =>
                {
                    _pdfSplitService.SplitPdfByPageRanges(
                        _currentPdfPath,
                        outputDir,
                        _currentPageRanges,
                        _cancellationTokenSource.Token,
                        (current, total, message) =>
                        {
                            if (!this.IsDisposed && this.IsHandleCreated)
                            {
                                this.Invoke(new Action(() =>
                                {
                                    _progressBar.Value = (int)((double)current / total * 100);
                                    _lblStatus.Text = message;
                                }));
                            }
                        });
                }, _cancellationTokenSource.Token);

                if (_cancellationTokenSource.IsCancellationRequested)
                {
                    _lblStatus.Text = "操作已取消";
                    _lblStatus.ForeColor = Color.Orange;
                }
                else
                {
                    _lblStatus.Text = $"拆分完成！已生成 {_currentPageRanges.Count} 个文件";
                    _lblStatus.ForeColor = Color.Green;
                    ShowSuccess($"PDF拆分完成！\n\n已成功生成 {_currentPageRanges.Count} 个文件至:\n{outputDir}");
                }
            }
            catch (OperationCanceledException)
            {
                _lblStatus.Text = "操作已取消";
                _lblStatus.ForeColor = Color.Orange;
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
                _btnExecuteSplit.Enabled = true;
                _btnPaste.Enabled = true;
                _btnAddRow.Enabled = true;
                _btnDeleteRow.Enabled = true;
                _btnClearTable.Enabled = true;
                _btnCancel.Enabled = false;
                _cancellationTokenSource?.Dispose();
                _cancellationTokenSource = null;
            }
        }

        protected override void OnRefresh()
        {
            base.OnRefresh();
        }
    }
}
