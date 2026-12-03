using System;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using PdfiumViewer;
using WindowsFormsApp3.UI;
using WindowsFormsApp3.Utils;

namespace WindowsFormsApp3.Controls
{
    /// <summary>
    /// 基于 PdfiumViewer 的 PDF 预览控件
    /// 提供高性能的 PDF 渲染和完整的用户交互功能
    /// </summary>
    public class PdfiumPdfPreviewControl : UserControl
    {
        #region Windows API
        
        [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)]
        private static extern int SetWindowTheme(IntPtr hWnd, string pszSubAppName, string pszSubIdList);
        
        #endregion
        
        #region 私有字段

        private PdfViewer _pdfViewer;
        private PdfDocument _pdfDocument;
        private string _currentFilePath;
        private bool _isInitialized = false;
        private bool _isDarkTheme = false;

        #endregion

        #region 公共属性

        /// <summary>
        /// 当前页码（从1开始）
        /// </summary>
        public int CurrentPage
        {
            get => _pdfViewer?.Renderer?.Page + 1 ?? 1;
            set
            {
                if (_pdfViewer?.Renderer != null && value >= 1 && value <= PageCount)
                {
                    _pdfViewer.Renderer.Page = value - 1;
                }
            }
        }

        /// <summary>
        /// 总页数
        /// </summary>
        public int PageCount => _pdfDocument?.PageCount ?? 0;

        /// <summary>
        /// 使用与右侧预览完全相同的 Pdfium 引擎读取页数。
        /// </summary>
        public static int? GetPdfPageCount(string filePath)
        {
            if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath) ||
                !Path.GetExtension(filePath).Equals(".pdf", StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }

            try
            {
                using (var stream = new FileStream(
                    filePath,
                    FileMode.Open,
                    FileAccess.Read,
                    FileShare.ReadWrite | FileShare.Delete))
                using (var document = PdfDocument.Load(stream))
                {
                    return document.PageCount;
                }
            }
            catch (Exception ex)
            {
                LogHelper.Error($"[PdfiumPdfPreviewControl] 获取PDF页数失败: {filePath}, {ex.Message}");
                return null;
            }
        }

        /// <summary>
        /// 当前缩放级别
        /// </summary>
        public double Zoom
        {
            get => _pdfViewer?.Renderer?.Zoom ?? 1.0;
            set
            {
                if (_pdfViewer?.Renderer != null)
                {
                    _pdfViewer.Renderer.Zoom = value;
                }
            }
        }

        /// <summary>
        /// 是否已初始化
        /// </summary>
        public bool IsInitialized => _isInitialized;

        #endregion

        #region 事件

        /// <summary>
        /// 页面加载完成事件
        /// </summary>
        public event EventHandler PageLoaded;

        /// <summary>
        /// 页面改变事件
        /// </summary>
        public event EventHandler PageChanged;

        /// <summary>
        /// 加载错误事件
        /// </summary>
        public event EventHandler<string> LoadError;

        #endregion

        #region 构造函数

        public PdfiumPdfPreviewControl()
        {
            InitializeComponent();
        }

        #endregion

        #region 初始化

        private void InitializeComponent()
        {
            this.SuspendLayout();

            // 创建 PdfViewer 控件
            _pdfViewer = new PdfViewer
            {
                Dock = DockStyle.Fill,
                ShowToolbar = false,  // 禁用默认工具栏（功能有限）
                ShowBookmarks = false, // 默认不显示书签
                ZoomMode = PdfViewerZoomMode.FitBest // 自动选择最佳适应（宽度或高度）
            };

            // 绑定事件
            _pdfViewer.Renderer.DisplayRectangleChanged += Renderer_DisplayRectangleChanged;
            
            // 🔧 绑定 HandleCreated 事件以应用滚动条主题
            _pdfViewer.Renderer.HandleCreated += (s, e) => ApplyScrollBarThemeToRenderer();
            
            // 鼠标进入时自动获得焦点，以便键盘快捷键可以工作
            _pdfViewer.MouseEnter += (s, e) => _pdfViewer.Focus();
            _pdfViewer.Renderer.MouseEnter += (s, e) => _pdfViewer.Focus();
            
            // 拦截键盘事件实现精确翻页（而非滚动）
            _pdfViewer.Renderer.PreviewKeyDown += Renderer_PreviewKeyDown;
            _pdfViewer.Renderer.KeyDown += Renderer_KeyDown;
            
            // 控件大小变化时重新应用最佳适应模式（延迟调用确保尺寸更新完成）
            this.SizeChanged += (s, e) =>
            {
                if (_pdfDocument != null && this.IsHandleCreated)
                {
                    this.BeginInvoke(new Action(() => ApplyBestFitZoom()));
                }
            };
            
            // 控件变为可见时刷新（与折叠展开使用相同机制）
            this.VisibleChanged += (s, e) =>
            {
                if (this.Visible && _pdfDocument != null && this.IsHandleCreated)
                {
                    // 🔧 修复：立即同步设置为第一页，避免任何延迟
                    if (_pdfViewer?.Renderer != null)
                    {
                        _pdfViewer.Renderer.Page = 0; // 第一次重置
                    }
                    
                    this.BeginInvoke(new Action(() =>
                    {
                        // 🔧 修复：在 BeginInvoke 中再次确保从第一页开始
                        if (_pdfViewer?.Renderer != null)
                        {
                            _pdfViewer.Renderer.Page = 0; // 第二次重置
                        }
                        ApplyBestFitZoom();
                        
                        // 🔧 修复：在应用缩放后再次强制回到第一页
                        if (_pdfViewer?.Renderer != null)
                        {
                            _pdfViewer.Renderer.Page = 0; // 第三次重置，确保缩放不会改变页面
                        }
                        _pdfViewer.Refresh();
                        
                        // 🔧 修复：最后再次确认页面位置（延迟执行以覆盖所有可能的异步操作）
                        this.BeginInvoke(new Action(() =>
                        {
                            if (_pdfViewer?.Renderer != null)
                            {
                                _pdfViewer.Renderer.Page = 0; // 最终确认
                            }
                        }));
                    }));
                }
            };
            
            _pdfViewer.Renderer.MouseDown += Renderer_MouseDown;

            this.Controls.Add(_pdfViewer);
            // 🔧 移除硬编码的背景色，使用控件默认颜色，支持后续主题设置
            this.BackColor = SystemColors.Control;

            _isInitialized = true;

            this.ResumeLayout(false);
        }

        #endregion

        private void Renderer_MouseDown(object sender, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Right)
            {
                return;
            }

            var request = new ContextMenuRequest(
                _pdfViewer.Renderer,
                new[]
                {
                    new ContextMenuItemSpec("fit-best", "最佳适应"),
                    new ContextMenuItemSpec("fit-width", "适应宽度"),
                    new ContextMenuItemSpec("fit-height", "适应高度")
                })
            {
                Location = e.Location,
                UseMousePosition = true
            };

            AntdUiContextMenuRenderer.Show(request, item =>
            {
                switch (item.Id)
                {
                    case "fit-best":
                        ApplyBestFitFromContextMenu();
                        break;
                    case "fit-width":
                        ApplyFitWidthFromContextMenu();
                        break;
                    case "fit-height":
                        ApplyFitHeightFromContextMenu();
                        break;
                }
            });
        }

        private void ApplyBestFitFromContextMenu()
        {
            // 先重置 Zoom 值和 ZoomMode，触发重新计算。
            _pdfViewer.Renderer.Zoom = 1.0;
            _pdfViewer.ZoomMode = PdfViewerZoomMode.FitBest;
            _pdfViewer.Renderer.Padding = new Padding(0);
            ApplyBestFitZoomPublic();
        }

        private void ApplyFitWidthFromContextMenu()
        {
            // 先重置 Zoom 值，强制触发 ZoomMode 变更。
            _pdfViewer.Renderer.Zoom = 1.0;
            _pdfViewer.ZoomMode = PdfViewerZoomMode.FitBest;
            // 宽度适应需要底部 Padding 让最后一页可以滚动到顶部。
            int bottomPadding = _pdfViewer.Renderer.Height - 50;
            if (bottomPadding < 100)
            {
                bottomPadding = 100;
            }

            _pdfViewer.Renderer.Padding = new Padding(0, 0, 0, bottomPadding);
            _pdfViewer.ZoomMode = PdfViewerZoomMode.FitWidth;
            _pdfViewer.Refresh();
        }

        private void ApplyFitHeightFromContextMenu()
        {
            // 先重置 Zoom 值，强制触发 ZoomMode 变更。
            _pdfViewer.Renderer.Zoom = 1.0;
            _pdfViewer.ZoomMode = PdfViewerZoomMode.FitBest;
            // 高度适应不需要额外 Padding。
            _pdfViewer.Renderer.Padding = new Padding(0);
            _pdfViewer.ZoomMode = PdfViewerZoomMode.FitHeight;
            _pdfViewer.Refresh();
        }

        #region 公共方法

        /// <summary>
        /// 加载 PDF 文件
        /// </summary>
        /// <param name="filePath">PDF 文件路径</param>
        /// <returns>是否加载成功</returns>
        public bool LoadPdf(string filePath)
        {
            if (string.IsNullOrEmpty(filePath) || !File.Exists(filePath))
            {
                LoadError?.Invoke(this, "文件不存在");
                return false;
            }

            try
            {
                // 关闭之前打开的文档
                ClosePdf();

                _currentFilePath = filePath;

                // 打开 PDF 文档
                // 预览期间允许文件被移走；加载失败时流尚未移交给文档，必须主动释放。
                var stream = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
                try
                {
                    _pdfDocument = PdfDocument.Load(stream);
                }
                catch
                {
                    stream.Dispose();
                    throw;
                }
                _pdfViewer.Document = _pdfDocument;
                
                // 手动应用最佳适应（根据页面宽高比选择）
                ApplyBestFitZoom();
                
                // 使用两次延迟刷新确保可靠显示（第一次100ms，第二次300ms）
                var timer1 = new System.Windows.Forms.Timer { Interval = 100 };
                timer1.Tick += (s, args) =>
                {
                    timer1.Stop();
                    timer1.Dispose();
                    ApplyBestFitZoom();
                    _pdfViewer.Refresh();
                };
                timer1.Start();
                
                var timer2 = new System.Windows.Forms.Timer { Interval = 300 };
                timer2.Tick += (s, args) =>
                {
                    timer2.Stop();
                    timer2.Dispose();
                    ApplyBestFitZoom();
                    _pdfViewer.Refresh();
                };
                timer2.Start();
                
                // 🔧 新增：添加最终确认的延迟缩放（确保窗口完全加载后应用）
                var timer3 = new System.Windows.Forms.Timer { Interval = 500 };
                timer3.Tick += (s, args) =>
                {
                    timer3.Stop();
                    timer3.Dispose();
                    LogHelper.Debug("[LoadPdf] 执行最终延迟缩放应用");
                    ApplyBestFitZoom();
                    _pdfViewer.Refresh();
                };
                timer3.Start();

                // 触发页面加载事件
                PageLoaded?.Invoke(this, EventArgs.Empty);

                return true;
            }
            catch (Exception ex)
            {
                LoadError?.Invoke(this, ex.Message);
                return false;
            }
        }
        
        /// <summary>
        /// 应用最佳适应缩放（根据页面和控件比例自动选择宽度或高度适应）
        /// </summary>
        private void ApplyBestFitZoom()
        {
            ApplyBestFitZoomWithRetry(0);
        }

        /// <summary>
        /// 应用最佳适应缩放（支持重试机制）
        /// </summary>
        /// <param name="retryCount">重试次数</param>
        private void ApplyBestFitZoomWithRetry(int retryCount)
        {
            try
            {
                if (_pdfDocument == null || _pdfDocument.PageCount == 0)
                    return;
                
                // 🔧 修复：在应用缩放前先确保在第一页
                if (_pdfViewer?.Renderer != null)
                {
                    _pdfViewer.Renderer.Page = 0;
                }
                    
                // 获取第一页尺寸
                var pageSize = _pdfDocument.PageSizes[0];
                float pageWidth = pageSize.Width;
                float pageHeight = pageSize.Height;
                
                // 获取控件可用尺寸（考虑滚动条占用的空间）
                float scrollBarWidth = SystemInformation.VerticalScrollBarWidth;
                float viewerWidth = _pdfViewer.Renderer.Width - scrollBarWidth; // 减去垂直滚动条宽度
                float viewerHeight = _pdfViewer.Renderer.Height;
                
                // 🔧 修复：当控件尺寸无效时（如折叠状态或初始化中），延迟重试
                if (viewerWidth <= 0 || viewerHeight <= 0)
                {
                    const int MAX_RETRIES = 5; // 最多重试5次
                    if (retryCount < MAX_RETRIES)
                    {
                        LogHelper.Warn($"[ApplyBestFitZoom] 控件尺寸无效: {viewerWidth}x{viewerHeight}，延迟重试 (第{retryCount + 1}次)");
                        // 延迟200ms后重试
                        System.Windows.Forms.Timer retryTimer = new System.Windows.Forms.Timer { Interval = 200 };
                        retryTimer.Tick += (s, args) =>
                        {
                            retryTimer.Stop();
                            retryTimer.Dispose();
                            // 递归重试
                            ApplyBestFitZoomWithRetry(retryCount + 1);
                        };
                        retryTimer.Start();
                    }
                    else
                    {
                        LogHelper.Error($"[ApplyBestFitZoom] 重试{MAX_RETRIES}次后仍失败，控件尺寸: {viewerWidth}x{viewerHeight}");
                    }
                    return;
                }
                
                // 🔧 成功获取有效尺寸，应用缩放
                if (retryCount > 0)
                {
                    LogHelper.Debug($"[ApplyBestFitZoom] 延迟重试第{retryCount}次成功");
                }
                
                // 计算页面宽高比和控件宽高比
                float pageAspect = pageWidth / pageHeight;
                float viewerAspect = viewerWidth / viewerHeight;
                
                // 🔧 改进：添加详细的判断日志
                string selectedMode;
                if (pageAspect > viewerAspect)
                {
                    selectedMode = "FitWidth (宽度适应)";
                    _pdfViewer.ZoomMode = PdfViewerZoomMode.FitWidth;
                    // 宽度适应模式下，页面高度会超出视口，需要添加底部Padding
                    // 这样最后一页才能滚动到视口顶部
                    int bottomPadding = (int)viewerHeight - 50; // 留出足够空间让末页可以滚动到顶部
                    if (bottomPadding < 100) bottomPadding = 100;
                    _pdfViewer.Renderer.Padding = new Padding(0, 0, 0, bottomPadding);
                }
                else
                {
                    selectedMode = "FitHeight (高度适应)";
                    _pdfViewer.ZoomMode = PdfViewerZoomMode.FitHeight;
                    // 高度适应模式下，页面完全显示，不需要额外Padding
                    _pdfViewer.Renderer.Padding = new Padding(0);
                }
                
                // 🔧 详细日志输出：页面信息、控件信息、宽高比计算、选择的模式
                LogHelper.Debug($"[ApplyBestFitZoom] 页面尺寸: {pageWidth:F2}x{pageHeight:F2} (宽高比={pageAspect:F4}), 控件尺寸: {viewerWidth:F2}x{viewerHeight:F2} (宽高比={viewerAspect:F4}), 选择模式: {selectedMode}");
                
                // 🔧 修复：在应用缩放后再次强制回到第一页
                if (_pdfViewer?.Renderer != null)
                {
                    _pdfViewer.Renderer.Page = 0;
                }
            }
            catch (Exception ex)
            {
                LogHelper.Error($"[ApplyBestFitZoom] 异常: {ex.Message}");
                // 出错时使用默认的FitBest
                _pdfViewer.ZoomMode = PdfViewerZoomMode.FitBest;
                // 🔧 修复：即使出错也要确保在第一页
                if (_pdfViewer?.Renderer != null)
                {
                    _pdfViewer.Renderer.Page = 0;
                }
            }
        }

        /// <summary>
        /// 异步加载 PDF 文件
        /// </summary>
        public async System.Threading.Tasks.Task<bool> LoadPdfAsync(string filePath)
        {
            return await System.Threading.Tasks.Task.Run(() => LoadPdf(filePath));
        }

        /// <summary>
        /// 关闭当前 PDF 文档
        /// </summary>
        public void ClosePdf()
        {
            if (_pdfDocument != null)
            {
                _pdfViewer.Document = null;
                _pdfDocument.Dispose();
                _pdfDocument = null;
                _currentFilePath = null;
            }
        }

        /// <summary>
        /// 适应页面宽度
        /// </summary>
        public void FitWidth()
        {
            if (_pdfViewer != null)
            {
                _pdfViewer.ZoomMode = PdfViewerZoomMode.FitWidth;
            }
        }

        /// <summary>
        /// 适应整页
        /// </summary>
        public void FitPage()
        {
            if (_pdfViewer != null)
            {
                _pdfViewer.ZoomMode = PdfViewerZoomMode.FitHeight;
            }
        }
        
        /// <summary>
        /// 公共刷新方法（供外部调用以刷新PDF显示）
        /// </summary>
        public void ApplyBestFitZoomPublic()
        {
            if (_pdfDocument != null && _pdfViewer != null)
            {
                ApplyBestFitZoom();
                _pdfViewer.Refresh();
            }
        }

        /// <summary>
        /// 放大
        /// </summary>
        public void ZoomIn()
        {
            if (_pdfViewer?.Renderer != null)
            {
                _pdfViewer.Renderer.Zoom *= 1.2;
            }
        }

        /// <summary>
        /// 缩小
        /// </summary>
        public void ZoomOut()
        {
            if (_pdfViewer?.Renderer != null)
            {
                _pdfViewer.Renderer.Zoom /= 1.2;
            }
        }

        /// <summary>
        /// 下一页
        /// </summary>
        public void NextPage()
        {
            if (_pdfViewer?.Renderer != null && CurrentPage < PageCount)
            {
                CurrentPage++;
            }
        }

        /// <summary>
        /// 上一页
        /// </summary>
        public void PreviousPage()
        {
            if (_pdfViewer?.Renderer != null && CurrentPage > 1)
            {
                CurrentPage--;
            }
        }

        /// <summary>
        /// 显示/隐藏工具栏
        /// </summary>
        public void ToggleToolbar()
        {
            if (_pdfViewer != null)
            {
                _pdfViewer.ShowToolbar = !_pdfViewer.ShowToolbar;
            }
        }

        /// <summary>
        /// 显示/隐藏书签
        /// </summary>
        public void ToggleBookmarks()
        {
            if (_pdfViewer != null)
            {
                _pdfViewer.ShowBookmarks = !_pdfViewer.ShowBookmarks;
            }
        }

        /// <summary>
        /// 刷新显示
        /// </summary>
        public new void Refresh()
        {
            _pdfViewer?.Refresh();
            base.Refresh();
        }

        /// <summary>
        /// 设置滚动条主题（深色/浅色模式）
        /// </summary>
        /// <param name="isDark">是否为深色模式</param>
        public void SetScrollBarTheme(bool isDark)
        {
            LogHelper.Debug($"[PdfiumPdfPreviewControl] SetScrollBarTheme 被调用: isDark={isDark}");
            _isDarkTheme = isDark;
            
            try
            {
                // 直接使用 Windows API 设置 PdfViewer 内部 Renderer 的滚动条主题
                if (_pdfViewer?.Renderer != null)
                {
                    if (_pdfViewer.Renderer.IsHandleCreated)
                    {
                        ApplyScrollBarThemeToRenderer();
                    }
                    else
                    {
                        LogHelper.Debug($"[PdfiumPdfPreviewControl] Renderer 句柄未创建，等待 HandleCreated 事件");
                    }
                    // 如果句柄未创建，会在 HandleCreated 事件中应用
                }
                else
                {
                    LogHelper.Debug($"[PdfiumPdfPreviewControl] _pdfViewer 或 Renderer 为空");
                }
            }
            catch (Exception ex)
            {
                LogHelper.Error($"[PdfiumPdfPreviewControl] 设置滚动条主题失败: {ex.Message}");
            }
        }
        
        /// <summary>
        /// 应用滚动条主题到 Renderer
        /// </summary>
        private void ApplyScrollBarThemeToRenderer()
        {
            if (_pdfViewer?.Renderer == null)
            {
                LogHelper.Debug($"[PdfiumPdfPreviewControl] ApplyScrollBarThemeToRenderer: Renderer 为空");
                return;
            }
            
            if (!_pdfViewer.Renderer.IsHandleCreated)
            {
                LogHelper.Debug($"[PdfiumPdfPreviewControl] ApplyScrollBarThemeToRenderer: Renderer 句柄未创建");
                return;
            }
                
            try
            {
                // "DarkMode_Explorer" 用于深色模式（Windows 10 1809+）
                // null 恢复默认主题
                string theme = _isDarkTheme ? "DarkMode_Explorer" : null;
                int result = SetWindowTheme(_pdfViewer.Renderer.Handle, theme, null);
                _pdfViewer.Renderer.Invalidate();
                LogHelper.Debug($"[PdfiumPdfPreviewControl] 滚动条主题已设置: isDark={_isDarkTheme}, theme={theme ?? "null"}, result={result}, Handle={_pdfViewer.Renderer.Handle}");
            }
            catch (Exception ex)
            {
                LogHelper.Error($"[PdfiumPdfPreviewControl] 应用滚动条主题失败: {ex.Message}");
            }
        }

        #endregion

        /// <summary>
        /// 设置预览背景颜色
        /// </summary>
        /// <param name="color">背景颜色</param>
        public void SetPreviewBackgroundColor(Color color)
        {
            this.BackColor = color;
            if (_pdfViewer != null)
            {
                _pdfViewer.BackColor = color;
            }
        }



        #region 事件处理

        private void Renderer_DisplayRectangleChanged(object sender, EventArgs e)
        {
            PageChanged?.Invoke(this, EventArgs.Empty);
        }
        
        /// <summary>
        /// 预处理键盘事件，标记需要特殊处理的按键
        /// </summary>
        private void Renderer_PreviewKeyDown(object sender, PreviewKeyDownEventArgs e)
        {
            // 标记这些按键不使用默认行为，由我们自己处理
            if (e.KeyCode == Keys.PageUp || e.KeyCode == Keys.PageDown ||
                e.KeyCode == Keys.Up || e.KeyCode == Keys.Down ||
                e.KeyCode == Keys.Left || e.KeyCode == Keys.Right ||
                e.KeyCode == Keys.Home || e.KeyCode == Keys.End)
            {
                e.IsInputKey = true;
            }
        }
        
        /// <summary>
        /// 处理键盘事件实现精确翻页
        /// </summary>
        private void Renderer_KeyDown(object sender, KeyEventArgs e)
        {
            bool handled = false;
            int targetPage = -1;
            
            switch (e.KeyCode)
            {
                case Keys.PageDown:
                case Keys.Down:
                case Keys.Right:
                    if (CurrentPage < PageCount)
                    {
                        targetPage = CurrentPage; // 下一页的索引（0-based）
                        handled = true;
                    }
                    break;
                    
                case Keys.PageUp:
                case Keys.Up:
                case Keys.Left:
                    if (CurrentPage > 1)
                    {
                        targetPage = CurrentPage - 2; // 上一页的索引（0-based）
                        handled = true;
                    }
                    break;
                    
                case Keys.Home:
                    targetPage = 0;
                    handled = true;
                    break;
                    
                case Keys.End:
                    targetPage = PageCount - 1;
                    handled = true;
                    break;
            }
            
            if (handled && targetPage >= 0)
            {
                e.Handled = true;
                e.SuppressKeyPress = true;
                
                // 设置页面
                _pdfViewer.Renderer.Page = targetPage;
                
                // 使用BeginInvoke确保在UI更新后再进行调整
                int page = targetPage;
                this.BeginInvoke(new Action(() =>
                {
                    ApplyBestFitZoom();
                    // 再次延迟滚动确保ZoomMode生效
                    this.BeginInvoke(new Action(() =>
                    {
                        _pdfViewer.Renderer.Page = page;
                    }));
                }));
            }
        }
        
        /// <summary>
        /// 滚动到指定页面的顶部
        /// </summary>
        private void ScrollToPageTop(int pageIndex)
        {
            try
            {
                if (_pdfDocument != null && pageIndex >= 0 && pageIndex < PageCount)
                {
                    // 获取页面边界并滚动到页面顶部
                    var pageBounds = _pdfViewer.Renderer.BoundsFromPdf(new PdfiumViewer.PdfRectangle(pageIndex, 
                        new System.Drawing.RectangleF(0, 0, 1, 1)));
                    _pdfViewer.Renderer.ScrollIntoView(pageBounds);
                }
            }
            catch
            {
                // 忽略滚动错误
            }
        }

        #endregion

        #region 清理资源

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                ClosePdf();
                _pdfViewer?.Dispose();
            }
            base.Dispose(disposing);
        }

        #endregion
    }
}
