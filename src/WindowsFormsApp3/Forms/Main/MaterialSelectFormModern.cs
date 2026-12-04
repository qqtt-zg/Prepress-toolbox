using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Data;
using System.Drawing;
using System.Drawing.Text;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows.Forms;
using AntdUI;
using WindowsFormsApp3.Utils;
using WindowsFormsApp3.Interfaces;
using WindowsFormsApp3.Services;
using WindowsFormsApp3.Models;
using WindowsFormsApp3.Forms.Main;
using WindowsFormsApp3.Forms.Controls;
using WindowsFormsApp3.UI;
using Newtonsoft.Json;

namespace WindowsFormsApp3
{
    /// <summary>
    /// PDF形状类型枚举
    /// </summary>
    public enum ShapeType
    {
        /// <summary>
        /// 直角矩形
        /// </summary>
        RightAngle,
        /// <summary>
        /// 圆形
        /// </summary>
        Circle,
        /// <summary>
        /// 异形
        /// </summary>
        Special,
        /// <summary>
        /// 圆角矩形
        /// </summary>
        RoundRect
    }

    public partial class MaterialSelectFormModern : Form
    {

        // Win32 API - 用于设置窗口透明度与置顶/前台激活控制
        [DllImport("user32.dll")]
        private static extern int SetWindowLong(IntPtr hWnd, int nIndex, int dwNewLong);
        [DllImport("user32.dll")]
        private static extern int GetWindowLong(IntPtr hWnd, int nIndex);
        [DllImport("user32.dll")]
        private static extern bool SetLayeredWindowAttributes(IntPtr hWnd, uint crKey, byte bAlpha, uint dwFlags);
        [DllImport("user32.dll")]
        private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);
        [DllImport("user32.dll")]
        private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);
        [DllImport("user32.dll")]
        private static extern bool SetForegroundWindow(IntPtr hWnd);
        [DllImport("user32.dll")]
        private static extern bool BringWindowToTop(IntPtr hWnd);
        [DllImport("user32.dll")]
        private static extern bool EnableWindow(IntPtr hWnd, bool enable);
        [DllImport("user32.dll")]
        private static extern void SwitchToThisWindow(IntPtr hWnd, bool fAltTab);
        [DllImport("user32.dll")]
        private static extern IntPtr GetForegroundWindow();

        [ComImport]
        [Guid("56FDF342-FD6D-11d0-958A-006097C9A090")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface ITaskbarList
        {
            [PreserveSig]
            int HrInit();
            [PreserveSig]
            int AddTab(IntPtr hwnd);
            [PreserveSig]
            int DeleteTab(IntPtr hwnd);
            [PreserveSig]
            int ActivateTab(IntPtr hwnd);
            [PreserveSig]
            int SetActiveAlt(IntPtr hwnd);
        }

        [ComImport]
        [Guid("56FDF344-FD6D-11d0-958A-006097C9A090")]
        [ClassInterface(ClassInterfaceType.None)]
        private class TaskbarListCom
        {
        }

        private bool _taskbarTabEnsured;

        private static readonly IntPtr HWND_TOPMOST = new IntPtr(-1);
        private static readonly IntPtr HWND_NOTOPMOST = new IntPtr(-2);
        private static readonly IntPtr HWND_TOP = new IntPtr(0);
        private const uint SWP_NOMOVE = 0x0002;
        private const uint SWP_NOSIZE = 0x0001;
        private const uint SWP_NOZORDER = 0x0004;
        private const uint SWP_FRAMECHANGED = 0x0020;
        private const uint SWP_SHOWWINDOW = 0x0040;
        private const uint SWP_NOACTIVATE = 0x0010;

        private const int GWL_EXSTYLE = -20;
        private const int WS_EX_TOPMOST = 0x00000008;
        private const int WS_EX_TOOLWINDOW = 0x00000080;
        private const int WS_EX_APPWINDOW = 0x00040000;
        private const int WS_EX_LAYERED = 0x80000;
        private const int LWA_COLORKEY = 0x1;
        private const int LWA_ALPHA = 0x2;
        private const int WM_SETREDRAW = 0x000B;

        // 窗体拖动相关字段
        private bool _isDragging = false;
        private Point _dragStartPoint;

        // 公共属性 - 用于返回选择的数据
        public string SelectedMaterial { get; private set; }
        public string OrderNumber { get; private set; }
        public string Quantity { get; private set; }
        public string FixedField { get; private set; }
        public string SelectedExportPath { get; private set; }
        public string AdjustedDimensions { get; private set; }
        public string CurrentFileName { get; private set; }
        public double SelectedTetBleed { get; private set; }
        public PdfPageBoxSource SelectedPageBoxSource { get; private set; } = PdfPageBoxSource.Automatic;
        public int SelectedPageBoxReferencePage { get; private set; } = 1;
        private int _pageBoxSelectionRevision;
        public string SerialNumber { get; set; }
        public List<string> Quantities { get; set; } = new List<string>();
        public List<DataRow> MatchedRows { get; private set; } = new List<DataRow>();

        // 新增属性 - 工艺参数
        public string ColorMode { get; private set; } = "彩色";
        public string FilmType { get; private set; } = "光膜";
        public int Increment { get; private set; } = 0;
        
        // 标识页功能
        public bool AddIdentifierPage { get; private set; } = false;

        // 排版材料类型
        public string ImpositionMaterialType { get; private set; }

        /// <summary>
        /// 更新后的正则结果（序号搜索反向更新时使用）
        /// </summary>
        public string UpdatedRegexResult { get; private set; }

        /// <summary>
        /// 更新后的列组合值（序号搜索反向更新时使用）
        /// </summary>
        public string UpdatedCompositeColumn { get; private set; }

        // Excel数据相关字段
        private DataTable _excelData;
        private int _searchColumnIndex;
        private int _returnColumnIndex;
        private int _serialColumnIndex;
        private int _newColumnIndex;
        private string _regexResult;
        private bool _enableSerialSearchResultToRegex;
        private int _serialSearchResultColumnIndex;
        private bool _isColumnCombineMode;

        // 透明度相关
        private double _opacityValue;

        // 尺寸相关字段
        private string _originalWidth;
        private string _originalHeight;
        private double _initialWidth;  // 已统一输出格式（大数在前）
        private double _initialHeight; // 已统一输出格式（小数在后）

        // PDF原始宽高（未经处理，用于显示和验证布局计算）
        private double _pdfOriginalWidth;  // PDF原始宽度
        private double _pdfOriginalHeight; // PDF原始高度

        // 形状处理字段 - 新的枚举方式
        public ShapeType SelectedShape { get; private set; } = ShapeType.RightAngle;
        public double RoundRadius { get; private set; } = 0; // 仅用于圆角矩形

        // 标记是否明确选择了形状（用于区分默认状态和用户主动选择）
        private bool _isShapeExplicitlySelected = false;

        // V5 尺寸契约常量体系（单位：像素 px，严格以 ClientSize 为准）
        public const int BATCH_PANEL_WIDTH = 520;
        public const int STATION_WIDTH = 360;
        public const int WORKBENCH_WIDTH = BATCH_PANEL_WIDTH + STATION_WIDTH; // 880
        public const int BASE_CLIENT_HEIGHT = 508;
        public const int MAX_PREVIEW_HEIGHT = 245;
        public const int EXPANDED_CLIENT_HEIGHT = BASE_CLIENT_HEIGHT + MAX_PREVIEW_HEIGHT; // 753
        public const int COLLAPSE_BAR_HEIGHT = 16;
        public const int TITLE_BAR_HEIGHT = 26;

        // PDF 预览相关字段
        private bool _isPreviewExpanded = false;  // 预览是否展开
        private const int BASE_FORM_HEIGHT = BASE_CLIENT_HEIGHT; // 兼容旧代码引用
        private string _cachedPdfPath; // 缓存的 PDF 路径（用于检查是否为新文件）
        private string _pendingPdfToLoad; // 待加载的PDF文件路径（用于窗体加载完成后）
        private System.Windows.Forms.Timer _batchPreviewDebounceTimer;
        private string _requestedBatchPreviewPath;
        private bool _isBatchPreviewLoading;
        private const string PREVIEW_STATE_KEY = "PdfPreviewExpanded"; // 注册表键名

        // 延迟初始化相关字段
        private WindowsFormsApp3.Controls.PdfPreviewControl _realPdfPreviewControl; // 真实的PDF预览控件
        private bool _pdfControlInitialized = false; // PDF控件是否已初始化

        // 保留原有属性以兼容现有代码（后续版本可移除）
        [Obsolete("请使用SelectedShape代替")]
        public bool IsShapeSelected => _isShapeExplicitlySelected;
        [Obsolete("请使用SelectedShape和RoundRadius代替")]
        public string CornerRadius => GetCompatibleCornerRadius();
        [Obsolete("请使用SelectedShape代替")]
        public bool UsePdfLastPage => SelectedShape == ShapeType.Special;

        /// <summary>
        /// 根据新的形状属性生成兼容的CornerRadius字符串
        /// </summary>
        /// <returns>兼容旧版本的CornerRadius值</returns>
        /// <summary>
        /// 根据新的形状属性生成兼容的CornerRadius字符串
        /// </summary>
        /// <returns>兼容旧版本的CornerRadius值</returns>
        /// <summary>
        /// 根据新的形状属性生成兼容的CornerRadius字符串
        /// </summary>
        /// <returns>兼容旧版本的CornerRadius值</returns>
        public string GetCompatibleCornerRadius()
        {
            return PdfProcessingOptions.GetCompatibleCornerRadius(SelectedShape, RoundRadius);
        }

        /// <summary>
        /// 检查是否有形状被选中（兼容旧版本IsShapeSelected逻辑）
        /// </summary>
        /// <returns>是否选中了形状</returns>
        /// <summary>
        /// 检查是否有形状被选中（兼容旧版本IsShapeSelected逻辑）
        /// </summary>
        /// <returns>是否选中了形状</returns>
        public bool GetIsShapeSelected()
        {
            return _isShapeExplicitlySelected;
        }

        /// <summary>
        /// 检查是否使用PDF最后一页（兼容旧版本UsePdfLastPage逻辑）
        /// </summary>
        /// <returns>是否使用PDF最后一页</returns>
        /// <summary>
        /// 检查是否使用PDF最后一页（兼容旧版本UsePdfLastPage逻辑）
        /// </summary>
        /// <returns>是否使用PDF最后一页</returns>
        public bool GetUsePdfLastPage()
        {
            return SelectedShape == ShapeType.Special;
        }

        // 工具支持
        private ToolTip _toolTip;

        // 排版服务
        private readonly IImpositionService _impositionService;

        // 当前排版计算结果
        private ImpositionResult _currentImpositionResult;

        // 一式两联复选框状态
        private bool _isDuplicateLayoutEnabled = false;
        private int _copyCount = 2;
        private CopyMode _copyMode = CopyMode.AutoByColumn;
        private CopyType _copyType = CopyType.Layout;

        // 预设右键菜单
        private bool _isPresetContextMenuInitialized;
        private string _currentPresetName = "";

        // 订单号模式与二级正则配置
        private readonly Dictionary<string, string> _orderRegexDict = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private OrderNumberMode _currentOrderNumberMode = OrderNumberMode.None;
        private string _selectedOrderRegexName = "";
        private string _selectedOrderRegexPattern = "";


        private IReadOnlyList<ContextMenuItemSpec> _orderNumberModeMenuItems = Array.Empty<ContextMenuItemSpec>();

        private static void SetControlBoundsSafe(Control ctrl, int x, int y, int width, int height)
        {
            if (ctrl == null) return;
            if (ctrl.Left != x || ctrl.Top != y || ctrl.Width != width || ctrl.Height != height)
            {
                ctrl.SetBounds(x, y, width, height);
            }
        }

        // 左侧批量文件列表面板
        private System.Windows.Forms.Panel pnlFileList;
        private System.Windows.Forms.Panel pnlTopBatchHeader;
        private System.Windows.Forms.Panel pnlBottomToolbar;
        private System.Windows.Forms.Panel pnlCardsContainer;
        private System.Windows.Forms.DataGridView dgvBatchFiles;
        private Rectangle _dragBoxFromMouseDown;
        private int _rowIndexFromMouseDown = -1;
        private AntdUI.Button btnMoveUp;
        private AntdUI.Button btnMoveDown;
        private AntdUI.Button btnSelectAll;
        private AntdUI.Button btnInvertSelect;
        private AntdUI.Button btnNewGroupDirect;
        private AntdUI.Button btnExtractQuantityDirect;
        private AntdUI.Button btnDeleteBatchRows;
        private AntdUI.Button btnCancelAllBatchRows;
        private AntdUI.Button btnRefreshBatch;
        private AntdUI.Label lblBatchTitle;
        private System.Windows.Forms.Label lblBatchHelp;

        private BindingList<BatchFileItem> _batchItems = new BindingList<BatchFileItem>();
        private string _batchMonitorDirectory;
        internal event Action<IReadOnlyCollection<string>> BatchFilesCancelled;
        private System.Windows.Forms.Panel pnlPreviewFooter;
        private System.Windows.Forms.Label lblPreviewFooterTip;
        private System.Windows.Forms.Label lblPreviewFooterCollapse;
        private bool _isCancellingBatchItems;
        private bool _isBatchPanelExpanded = false;
        private int? _singleStationWindowLeft;
        private ThemeDefinition _activeTheme;
        private System.Windows.Forms.Label _btnIncrementModeChip;
        private bool _isSingleFileIncrementByPlates = false;

        public bool IsApplyToAll { get; private set; } = false;
        public List<BatchFileItem> BatchFileItems => _batchItems.ToList();
        public OrderNumberMode CurrentOrderNumberMode => _currentOrderNumberMode;
        public string SelectedOrderRegexName => _selectedOrderRegexName;
        public string SelectedOrderRegexPattern => _selectedOrderRegexPattern;
        public IReadOnlyList<ContextMenuItemSpec> OrderNumberModeMenuItems => _orderNumberModeMenuItems;
        public AntdUI.Button BtnOrderNumberMode => btnOrderNumberMode;

        // 本次材料选择使用的临时排版参数，不回写全局自动排版设置。
        private TemporaryImpositionParameters _temporaryImpositionParameters;
        private AntdUI.Button _temporaryLayoutButton;
        private int _layoutCalculationRevision;
        private AntdUI.Input _rowsInput;
        private AntdUI.Input _columnsInput;
        private bool _isUpdatingLayoutInputs;

        // 配置数据结构
        public class ExportFolderConfig
        {
            public string Name { get; set; }
            public string Path { get; set; }
            public bool Enabled { get; set; } = true;
            public string Icon { get; set; } = "folder";
        }

        // 路径项数据结构
        public class PathItem
        {
            public string FullPath { get; set; }
            public string FolderName { get; set; }
            
            public override string ToString()
            {
                return FolderName;
            }
        }

        // 当前选中的菜单项
        private TreeNode selectedTreeNode = null;

        // 材料列表 - 固定15个常用材料按钮
        private string[] _materials = new[]
        {
            "PET", "PP", "PVC", "PET环保", "PET透明", "PET哑光", "PET镭射",
            "PET磨砂", "PET金色", "PET银色", "PET白色", "PET红色", "PET蓝色",
            "PET绿色"
        };

        // 下拉框材料选项 - 超过15个的额外材料
        private readonly string[] _dropdownMaterials = new[]
        {
            "PP白色", "PP银色", "PP金色", "PP红色", "PP蓝色", "PP绿色",
            "PVC环保", "PVC白色", "PVC透明", "PVC银色", "PVC金色", "PVC红色", "PVC蓝色",
            "AL6061-T6", "AL7075-T6", "ST304", "ST316", "BRASS_C360",
            "TITANIUM_GR2", "MAGNESIUM_AZ31D", "CARBON_STEEL_1045"
        };

        public MaterialSelectFormModern()
        {
            InitializeComponent();
            EnableOptimizedWindowPainting();
            this.ShowInTaskbar = true;

            ApplySavedTopMostPreference();

            // 设置窗口图标
            string iconPath = GetIconPath();
            if (!string.IsNullOrEmpty(iconPath) && System.IO.File.Exists(iconPath))
            {
                this.Icon = new Icon(iconPath);
            }

            // 🔧 关键优化：在构造函数中直接设置窗口位置，完全避免视觉跳跃
            PrePositionWindow();

            // 初始化显示标签字段引用
            InitializeDisplayLabels();

            // 初始化排版服务
            _impositionService = new ImpositionService();

            // 使用设计器中的窗口尺寸，不再动态调整大小
            LoadMaterials();

            // 初始化订单号模式与批量列表面板
            InitializeOrderNumberControls();
            InitializeBatchFileListPanel();
            InitializeV5RightStation();

            // 初始化预设右键菜单
            InitializePresetContextMenu();

            // 初始化预设按钮区域
            LoadPresetButtons();

            // 🔧 确保预设按钮在加载时应用正确的主题样式
            ApplyCurrentTheme();

            // 绑定窗口位置管理事件
            this.FormClosing += MaterialSelectFormModern_FormClosing;

            // 延迟初始化PDF预览控件（在设计器模式下不会执行）
            if (!IsDesignMode())
            {
                // 在后台线程中初始化，避免阻塞UI
                Task.Run(() =>
                {
                    this.BeginInvoke(new Action(() =>
                    {
                        try
                        {
                            InitializePdfPreviewControl();
                        }
                        catch (Exception ex)
                        {
                            LogHelper.Error($"[PDF 预览] 后台初始化失败: {ex.Message}");
                        }
                    }));
                });
            }
        }

        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                // 为无边框窗体注入 Windows 桌面原生系统阴影 (CS_DROPSHADOW)，在纯白环境下形成立体悬浮感
                cp.ClassStyle |= 0x20000;
                // 解除 ShowDialog() 自动挂载的隐藏主窗体/悬浮拖拽窗隐式 Owner，确保材料选择框作为独立顶层窗口出现在任务栏
                cp.Parent = IntPtr.Zero;
                // 强制在 Windows 任务栏显示独立入口，避免 ShowDialog 模态或不置顶首次打开时任务栏无图标
                cp.ExStyle |= WS_EX_APPWINDOW;
                cp.ExStyle &= ~WS_EX_TOOLWINDOW;
                return cp;
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            // 窗体最外沿 1px 工业级冷灰硬切线（#94a3b8），在 100% 纯白背景上切出清晰锐利的物理边缘
            using (var pen = new Pen(Color.FromArgb(148, 163, 184), 1F))
            {
                e.Graphics.DrawRectangle(pen, 0, 0, this.ClientSize.Width - 1, this.ClientSize.Height - 1);
            }
        }

        private void EnableOptimizedWindowPainting()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.ResizeRedraw, true);
            DoubleBuffered = true;
            UpdateStyles();
        }

        /// <summary>
        /// 预定位窗口位置，在窗体显示前直接设置目标位置，完全避免视觉跳跃
        /// <summary>
        /// 预定位窗口：恢复窗口位置，并严格按照 V5 尺寸契约初始化 ClientSize
        /// </summary>
        private void PrePositionWindow()
        {
            try
            {
                LogHelper.Debug("[MaterialSelectFormModern] ========== 开始预定位窗口 (V5 尺寸系统) ==========");

                // 1. 读取保存的预览展开状态
                bool shouldExpand = WindowPositionManager.ShouldExpandPreview();
                _isPreviewExpanded = shouldExpand;

                // 2. 根据 V5 尺寸契约计算标准 ClientSize
                int targetWidth = _isBatchPanelExpanded ? WORKBENCH_WIDTH : STATION_WIDTH;
                int targetHeight = _isPreviewExpanded ? EXPANDED_CLIENT_HEIGHT : BASE_CLIENT_HEIGHT;
                this.ClientSize = new Size(targetWidth, targetHeight);

                // 3. 读取保存的窗口位置
                int savedX = AppSettings.MaterialFormX;
                int savedY = AppSettings.MaterialFormY;
                bool savedMaximized = AppSettings.MaterialFormMaximized;

                LogHelper.Debug($"[MaterialSelectFormModern] 预定位读取设置: X={savedX}, Y={savedY}, Width={targetWidth}, Height={targetHeight}, PreviewExpanded={_isPreviewExpanded}");

                if (savedX >= 0 && savedY >= 0)
                {
                    this.StartPosition = FormStartPosition.Manual;
                    var workingArea = Screen.PrimaryScreen.WorkingArea;
                    int targetX = Math.Max(workingArea.Left, Math.Min(savedX, workingArea.Right - this.Width));
                    int targetY = Math.Max(workingArea.Top, Math.Min(savedY, workingArea.Bottom - this.Height));

                    this.Location = new Point(targetX, targetY);

                    if (savedMaximized)
                    {
                        this.WindowState = FormWindowState.Maximized;
                    }
                    else
                    {
                        this.WindowState = FormWindowState.Normal;
                    }

                    LogHelper.Debug("[MaterialSelectFormModern] ========== 预定位完成，窗口将直接在目标位置显示 ==========");
                }
                else
                {
                    this.StartPosition = FormStartPosition.CenterScreen;
                    LogHelper.Debug("[MaterialSelectFormModern] 首次运行或无保存位置，保持居中显示");
                }

                // 4. 应用预览面板与折叠条的尺寸与位置
                RestorePreviewStateInPrePosition();
            }
            catch (Exception ex)
            {
                LogHelper.Error($"[MaterialSelectFormModern] 预定位失败: {ex.Message}", ex);
                try
                {
                    this.StartPosition = FormStartPosition.CenterScreen;
                    this.ClientSize = new Size(STATION_WIDTH, BASE_CLIENT_HEIGHT);
                }
                catch (Exception fallbackEx)
                {
                    LogHelper.Error($"[MaterialSelectFormModern] 预定位异常处理也失败了: {fallbackEx.Message}", fallbackEx);
                }
            }
        }

        private void UpdateFormSizeBasedOnPreviewState(bool updateWindowSize = true)
        {
            int contentHeight = CalculateStationContentHeight();
            int currentBaseHeight = TITLE_BAR_HEIGHT + contentHeight + COLLAPSE_BAR_HEIGHT;
            int targetHeight = _isPreviewExpanded ? currentBaseHeight + MAX_PREVIEW_HEIGHT : currentBaseHeight;
            int targetWidth = _isBatchPanelExpanded ? WORKBENCH_WIDTH : STATION_WIDTH;
            int rightStationX = _isBatchPanelExpanded ? BATCH_PANEL_WIDTH : 0;

            // 1. 常规调用负责设置窗体尺寸；批量模式切换会先原子设置 Bounds，再只更新内部布局。
            if (updateWindowSize)
            {
                this.ClientSize = new Size(targetWidth, targetHeight);
            }

            // 2. 更新左侧批量文件列表面板
            if (pnlFileList != null && _isBatchPanelExpanded)
            {
                SetControlBoundsSafe(pnlFileList, 0, 0, BATCH_PANEL_WIDTH, targetHeight);
            }

            // 3. 更新右侧工位主容器尺寸 (宽 360, 高 targetHeight)
            if (pnlRightStation != null)
            {
                SetControlBoundsSafe(pnlRightStation, rightStationX, 0, STATION_WIDTH, targetHeight);
            }

            // 4. 内容区容器高度严格自适应贴合所有卡片
            if (pnlStationContent != null)
            {
                SetControlBoundsSafe(pnlStationContent, 0, TITLE_BAR_HEIGHT, STATION_WIDTH, contentHeight);
            }

            // 5. 预览折叠条直接紧贴在内容区（操作栏）底边下方（间距精确为 0px，彻底消除确认按钮与折叠条之间的空白）
            int collapseTop = TITLE_BAR_HEIGHT + contentHeight;
            if (pnlCollapseBar != null)
            {
                SetControlBoundsSafe(pnlCollapseBar, 0, collapseTop, STATION_WIDTH, COLLAPSE_BAR_HEIGHT);
            }
            if (previewCollapseButton != null)
            {
                int collapseX = (previewCollapseButton.Parent == pnlRightStation) ? 0 : rightStationX;
                SetControlBoundsSafe(previewCollapseButton, collapseX, collapseTop, STATION_WIDTH, COLLAPSE_BAR_HEIGHT);
            }
            if (lblCollapseArrow != null)
            {
                lblCollapseArrow.Text = _isPreviewExpanded ? "▲ 点击折叠预览" : "▼ 点击展开预览 (+245px)";
            }
            if (lblCollapsePageNumber != null)
            {
                lblCollapsePageNumber.Text = string.IsNullOrEmpty(label1?.Text) ? "页码: —" : label1.Text;
            }

            // 6. PDF 预览面板位于折叠条正下方 (展开时高度 245，折叠时高度 0)
            if (pdfPreviewPanel != null)
            {
                int previewX = (pdfPreviewPanel.Parent == pnlRightStation) ? 0 : rightStationX;
                int previewTop = TITLE_BAR_HEIGHT + contentHeight + COLLAPSE_BAR_HEIGHT;
                if (_isPreviewExpanded)
                {
                    EnsurePreviewFooterBar();
                    pdfPreviewPanel.Visible = true;
                    SetControlBoundsSafe(pdfPreviewPanel, previewX, previewTop, STATION_WIDTH, MAX_PREVIEW_HEIGHT);
                }
                else
                {
                    pdfPreviewPanel.Visible = false;
                    SetControlBoundsSafe(pdfPreviewPanel, previewX, previewTop, STATION_WIDTH, 0);
                }
            }

            // 触发窗体四周 1px 外围切线重绘，确保尺寸切换时边框完整闭合
            this.Invalidate();
        }

        /// <summary>
        /// 方案 A：在展开大预览时，为预览面板底部注入 16px 浅灰状态封底栏，底色与高度像素级对齐左侧地基栏（#eef2f6，高度16px）
        /// </summary>
        private void EnsurePreviewFooterBar()
        {
            if (pdfPreviewPanel == null || pnlPreviewFooter != null) return;
            try
            {
                pnlPreviewFooter = new System.Windows.Forms.Panel
                {
                    Name = "pnlPreviewFooter",
                    Dock = DockStyle.Bottom,
                    Height = COLLAPSE_BAR_HEIGHT, // 严格16px，与左侧 bottomHelpPanel 及折叠条像素级齐平
                    BackColor = Color.FromArgb(238, 242, 246)
                };
                pnlPreviewFooter.Paint += (s, e) =>
                {
                    using (var pen = new Pen(Color.FromArgb(203, 213, 225), 1F))
                    {
                        e.Graphics.DrawLine(pen, 0, 0, pnlPreviewFooter.Width, 0);
                    }
                };

                lblPreviewFooterTip = new System.Windows.Forms.Label
                {
                    Text = "📄 PDF 矢量排版预览",
                    Font = new Font("Microsoft YaHei UI", 8F),
                    ForeColor = Color.FromArgb(100, 116, 139),
                    Dock = DockStyle.Left,
                    Width = 180,
                    Padding = new Padding(10, 0, 0, 0),
                    TextAlign = ContentAlignment.MiddleLeft,
                    BackColor = Color.Transparent
                };

                lblPreviewFooterCollapse = new System.Windows.Forms.Label
                {
                    Text = "▲ 收起预览",
                    Font = new Font("Microsoft YaHei UI", 8F),
                    ForeColor = Color.FromArgb(100, 116, 139),
                    Dock = DockStyle.Right,
                    Width = 90,
                    Padding = new Padding(0, 0, 10, 0),
                    TextAlign = ContentAlignment.MiddleRight,
                    Cursor = Cursors.Hand,
                    BackColor = Color.Transparent
                };
                lblPreviewFooterCollapse.Click += (s, e) => TogglePreviewState();

                pnlPreviewFooter.Controls.Add(lblPreviewFooterCollapse);
                pnlPreviewFooter.Controls.Add(lblPreviewFooterTip);
                pdfPreviewPanel.Controls.Add(pnlPreviewFooter);
            }
            catch (Exception ex)
            {
                LogHelper.Warn($"[EnsurePreviewFooterBar] 注入预览封底栏失败: {ex.Message}");
            }
        }

        /// <summary>
        /// 预览状态预恢复方法，在预定位阶段安全地恢复预览状态
        /// </summary>
        private void RestorePreviewStateInPrePosition()
        {
            try
            {
                bool shouldExpand = WindowPositionManager.ShouldExpandPreview();
                _isPreviewExpanded = shouldExpand;
                UpdateFormSizeBasedOnPreviewState();
            }
            catch (Exception ex)
            {
                LogHelper.Error($"[预定位] 恢复预览状态失败: {ex.Message}");
                _isPreviewExpanded = false;
                UpdateFormSizeBasedOnPreviewState();
            }
        }

      /// <summary>
        /// 确保预览状态一致性 - 在Form_Load中调用，验证状态是否正确恢复
        /// </summary>
        private void EnsurePreviewStateConsistency()
        {
            try
            {
                // 读取保存的预览状态
                bool shouldExpand = WindowPositionManager.ShouldExpandPreview();
                
                LogHelper.Debug($"[状态检查] 保存的预览状态: {shouldExpand}, 当前状态: {_isPreviewExpanded}");

                // 确保控件完全加载后，状态与保存的设置一致
                if (shouldExpand != _isPreviewExpanded)
                {
                    LogHelper.Debug($"[状态检查] 检测到状态不一致，调用LoadPreviewStateFromSettings修正");
                    LoadPreviewStateFromSettings();
                }
                else
                {
                    LogHelper.Debug("[状态检查] 预览状态一致，无需修正");
                    
                    // 即使状态一致，也要确保UI控件状态正确
                    if (pdfPreviewPanel != null && previewCollapseButton != null)
                    {
                        if (shouldExpand)
                        {
                            UpdateFormSizeBasedOnPreviewState();

                            // ✅ 如果有待加载的PDF且预览已展开，现在加载它
                            if (!string.IsNullOrEmpty(_pendingPdfToLoad))
                            {
                                // 延迟一小段时间确保UI完全渲染
                                this.BeginInvoke(new Action(async () =>
                                {
                                    await Task.Delay(100); // 减少延迟时间
                                    await TryLoadPendingPdf();
                                    LogHelper.Debug("[PDF 预览] 状态检查后调用TryLoadPendingPdf");
                                    
                                    // 🔧 关键修复：加载 PDF 后强制应用正确的缩放
                                    await Task.Delay(200); // 额外延迟确保 PDF 加载完成
                                    if (PdfPreview != null && PdfPreview.PageCount > 0)
                                    {
                                        LogHelper.Debug("[PDF 预览] 状态检查后应用缩放");
                                        PdfPreview.ApplyBestFitZoomPublic();
                                    }
                                }));
                            }

                            LogHelper.Debug("[状态检查] 确认展开状态UI和窗体大小");
                        }
                        else
                        {
                            UpdateFormSizeBasedOnPreviewState();
                            LogHelper.Debug("[状态检查] 确认折叠状态UI和窗体大小");
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                LogHelper.Error($"[状态检查] 确保预览状态一致性失败: {ex.Message}", ex);
                // 异常时调用完整恢复方法作为后备
                try
                {
                    LoadPreviewStateFromSettings();
                }
                catch (Exception fallbackEx)
                {
                    LogHelper.Error($"[状态检查] 后备恢复也失败: {fallbackEx.Message}", fallbackEx);
                }
            }
        }

        /// <summary>
        /// 格式化尺寸显示，只有当小数部分不为0时才显示小数
        /// </summary>
        /// <param name="value">尺寸值</param>
        /// <returns>格式化后的尺寸字符串</returns>
        private string FormatDimension(double value)
        {
            return PdfTools.FormatPageDimensionForDisplay(value);
        }

        /// <summary>
        /// 格式化PDF尺寸显示
        /// </summary>
        /// <param name="width">宽度</param>
        /// <param name="height">高度</param>
        /// <returns>格式化后的PDF尺寸字符串</returns>
        private string FormatPdfSize(double width, double height)
        {
            var formattedWidth = FormatDimension(width);
            var formattedHeight = FormatDimension(height);
            return $"{formattedWidth}×{formattedHeight}";
        }

        /// <summary>
        /// 自动调整标签字体大小以适应文本
        /// </summary>
        /// <param name="label">要调整的标签控件</param>
        /// <param name="minFontSize">最小字体大小</param>
        /// <param name="maxFontSize">最大字体大小</param>
        private void AutoResizeLabelFont(AntdUI.Label label, float minFontSize = 6f, float maxFontSize = 9f)
        {
            if (label == null || string.IsNullOrEmpty(label.Text)) return;
            
            try
            {
                // 计算可用宽度(控件宽度 - 左右内边距)
                int availableWidth = label.Width - label.Padding.Left - label.Padding.Right;
                
                if (availableWidth <= 0) return;
                
                // 从最大字体开始尝试
                float fontSize = maxFontSize;
                Font testFont = null;
                SizeF textSize = SizeF.Empty;
                
                try
                {
                    using (Graphics g = label.CreateGraphics())
                    {
                        testFont = new Font(label.Font.FontFamily, fontSize, label.Font.Style);
                        textSize = g.MeasureString(label.Text, testFont);
                        
                        // 如果文本超出宽度,逐步减小字体
                        while (textSize.Width > availableWidth && fontSize > minFontSize)
                        {
                            fontSize -= 0.5f;
                            testFont.Dispose();
                            testFont = new Font(label.Font.FontFamily, fontSize, label.Font.Style);
                            textSize = g.MeasureString(label.Text, testFont);
                        }
                    }
                    
                    // 应用新字体
                    if (Math.Abs(label.Font.Size - fontSize) > 0.1f)
                    {
                        var oldFont = label.Font;
                        label.Font = new Font(label.Font.FontFamily, fontSize, label.Font.Style);
                        oldFont.Dispose();
                    }
                }
                finally
                {
                    testFont?.Dispose();
                }
            }
            catch (Exception ex)
            {
                LogHelper.Error($"自动调整标签字体大小失败: {ex.Message}", ex);
            }
        }


        /// <summary>
        /// 初始化显示标签字段引用
        /// </summary>
        private void InitializeDisplayLabels()
        {
            // 从控件集合中查找并初始化显示标签字段
            rowsDisplayLabel = Controls.Find("rowsDisplayLabel", true).FirstOrDefault() as AntdUI.Label;
            columnsDisplayLabel = Controls.Find("columnsDisplayLabel", true).FirstOrDefault() as AntdUI.Label;
            layoutCountDisplayLabel = Controls.Find("layoutCountDisplayLabel", true).FirstOrDefault() as AntdUI.Label;
            rotationDisplayLabel = Controls.Find("rotationDisplayLabel", true).FirstOrDefault() as AntdUI.Label;
            pdfSizeDisplayLabel = Controls.Find("pdfSizeDisplayLabel", true).FirstOrDefault() as AntdUI.Label;

            // 初始化一式两联复选框引用
            duplicateLayoutCheckbox = Controls.Find("duplicateLayoutCheckbox", true).FirstOrDefault() as AntdUI.Checkbox;

            LogHelper.Debug($"[MaterialSelectFormModern] 显示标签初始化完成: rowsDisplayLabel={(rowsDisplayLabel != null)}, columnsDisplayLabel={(columnsDisplayLabel != null)}, layoutCountDisplayLabel={(layoutCountDisplayLabel != null)}, rotationDisplayLabel={(rotationDisplayLabel != null)}, pdfSizeDisplayLabel={(pdfSizeDisplayLabel != null)}, duplicateLayoutCheckbox={(duplicateLayoutCheckbox != null)}");

            // 初始化一式两联复选框状态
            if (duplicateLayoutCheckbox != null)
            {
                duplicateLayoutCheckbox.Checked = _isDuplicateLayoutEnabled;
                // 一式两联复选框事件
                duplicateLayoutCheckbox.CheckedChanged += DuplicateLayoutCheckbox_CheckedChanged;
            }

            // 初始化联数控件
            if (copyCountNumericUpDown != null)
            {
                copyCountNumericUpDown.Value = _copyCount;
                copyCountNumericUpDown.Enabled = _isDuplicateLayoutEnabled;
            }

            // 初始化倍数方向控件
            if (copyModeComboBox != null)
            {
                copyModeComboBox.SelectedIndex = (int)_copyMode;
                copyModeComboBox.Enabled = _isDuplicateLayoutEnabled;
            }

            // 初始化一式类型控件（联/份）
            if (copyTypeComboBox != null)
            {
                copyTypeComboBox.SelectedIndex = (int)_copyType;
                copyTypeComboBox.Enabled = _isDuplicateLayoutEnabled;
            }

            // 旋转角度标签点击事件（用于切换强制旋转）
            if (rotationDisplayLabel != null)
            {
                rotationDisplayLabel.Click += RotationDisplayLabel_Click;
            }

            InitializeLayoutInputs();

            // 文件名标签拖动事件
            if (fileNameLabel != null)
            {
                fileNameLabel.MouseDown += FileNameLabel_MouseDown;
                fileNameLabel.MouseMove += FileNameLabel_MouseMove;
                fileNameLabel.MouseUp += FileNameLabel_MouseUp;
                // 添加 SizeChanged 事件处理,当控件大小变化时自动调整字体
                fileNameLabel.SizeChanged += (s, e) => AutoResizeLabelFont(fileNameLabel);
            }
        }

        /// <summary>
        /// 以可编辑输入框替换原有的行列结果标签。输入为空或 0 时表示自动。
        /// </summary>
        private void InitializeLayoutInputs()
        {
            if (_rowsInput != null || rowsDisplayLabel == null || columnsDisplayLabel == null)
            {
                return;
            }

            _rowsInput = new AntdUI.Input
            {
                Name = "rowsInput",
                Location = rowsDisplayLabel.Location,
                Size = new Size(68, rowsDisplayLabel.Height),
                Font = rowsDisplayLabel.Font,
                ForeColor = rowsDisplayLabel.ForeColor,
                PlaceholderColor = rowsDisplayLabel.ForeColor,
                PlaceholderText = "行(自动)",
                BorderWidth = 0F,
                WaveSize = 0,
                BorderColor = Color.Transparent,
                BorderHover = Color.Transparent,
                BorderActive = Color.Transparent,
                BackColor = Color.Transparent
            };
            _columnsInput = new AntdUI.Input
            {
                Name = "columnsInput",
                Location = columnsDisplayLabel.Location,
                Size = new Size(68, columnsDisplayLabel.Height),
                Font = columnsDisplayLabel.Font,
                ForeColor = columnsDisplayLabel.ForeColor,
                PlaceholderColor = columnsDisplayLabel.ForeColor,
                PlaceholderText = "列(自动)",
                BorderWidth = 0F,
                WaveSize = 0,
                BorderColor = Color.Transparent,
                BorderHover = Color.Transparent,
                BorderActive = Color.Transparent,
                BackColor = Color.Transparent
            };

            _rowsInput.TextChanged += LayoutInput_TextChanged;
            _columnsInput.TextChanged += LayoutInput_TextChanged;
            rowsDisplayLabel.Visible = false;
            columnsDisplayLabel.Visible = false;
            Controls.Add(_rowsInput);
            Controls.Add(_columnsInput);
            _rowsInput.BringToFront();
            _columnsInput.BringToFront();

            if (_temporaryImpositionParameters != null)
            {
                _isUpdatingLayoutInputs = true;
                if (_temporaryImpositionParameters.RequestedRows > 0)
                    _rowsInput.Text = _temporaryImpositionParameters.RequestedRows.ToString();
                if (_temporaryImpositionParameters.RequestedColumns > 0)
                    _columnsInput.Text = _temporaryImpositionParameters.RequestedColumns.ToString();
                _isUpdatingLayoutInputs = false;
            }

            if (_currentImpositionResult != null)
            {
                UpdateLayoutInputsDisplay(_currentImpositionResult.Rows, _currentImpositionResult.Columns);
            }
        }

        private void UpdateLayoutInputsDisplay(int autoRows, int autoColumns)
        {
            if (_rowsInput != null && string.IsNullOrWhiteSpace(_rowsInput.Text))
            {
                _rowsInput.PlaceholderText = autoRows > 0 ? $"{autoRows}行(自动)" : "行(自动)";
            }

            if (_columnsInput != null && string.IsNullOrWhiteSpace(_columnsInput.Text))
            {
                _columnsInput.PlaceholderText = autoColumns > 0 ? $"{autoColumns}列(自动)" : "列(自动)";
            }
        }

        private void UpdateLayoutInputsStatus(string status)
        {
            if (_rowsInput != null && string.IsNullOrWhiteSpace(_rowsInput.Text))
            {
                _rowsInput.PlaceholderText = status == "计算中..." ? "行(计算中)" : "行(自动)";
            }

            if (_columnsInput != null && string.IsNullOrWhiteSpace(_columnsInput.Text))
            {
                _columnsInput.PlaceholderText = status == "计算中..." ? "列(计算中)" : "列(自动)";
            }
        }

        private void LayoutInput_TextChanged(object sender, EventArgs e)
        {
            if (_isUpdatingLayoutInputs)
            {
                return;
            }

            if (!TryGetLayoutInputValue(_rowsInput, out var rows) || !TryGetLayoutInputValue(_columnsInput, out var columns))
            {
                return;
            }

            EnsureTemporaryImpositionParameters();
            _temporaryImpositionParameters.RequestedRows = rows;
            _temporaryImpositionParameters.RequestedColumns = columns;
            _temporaryImpositionParameters.Strategy = rows > 0 || columns > 0 ? ImpositionLayoutStrategy.FixedGrid : ImpositionLayoutStrategy.Automatic;
            _temporaryImpositionParameters.IsLayoutMultipleEnabled = false;
            _temporaryImpositionParameters.RequestedLayoutQuantity = 0;
            _temporaryImpositionParameters.StoreLayout(flatSheetRadioButton?.Checked == true);
            SaveTemporaryImpositionParameters(_temporaryImpositionParameters);
            OnImpositionSettingsChanged(sender, e);
        }

        private static bool TryGetLayoutInputValue(AntdUI.Input input, out int value)
        {
            value = 0;
            if (input == null || string.IsNullOrWhiteSpace(input.Text))
            {
                return true;
            }

            return int.TryParse(input.Text, out value) && value >= 0 && value <= 8;
        }

        // 兼容Form1.cs调用的构造函数
        public MaterialSelectFormModern(
            List<string> materials,
            string fileName,
            string regexResult,
            double opacity,
            string width,
            string height,
            DataTable excelData,
            int searchColumnIndex,
            int returnColumnIndex,
            int serialColumnIndex,
            int newColumnIndex,
            string serialNumber,
            List<DataRow> matchedRows = null,
            bool enableSerialSearchResultToRegex = false,
            int serialSearchResultColumnIndex = -1,
            bool isColumnCombineMode = false)
        {
            InitializeComponent();
            EnableOptimizedWindowPainting();
            this.ShowInTaskbar = true;

            ApplySavedTopMostPreference();

            // 设置窗口图标（确保任务栏显示应用图标）
            string iconPath = GetIconPath();
            if (!string.IsNullOrEmpty(iconPath) && System.IO.File.Exists(iconPath))
            {
                this.Icon = new Icon(iconPath);
            }

            // 🔧 关键修复：添加预定位调用，确保无视觉跳跃且位置记忆正常
            PrePositionWindow();

            // 初始化显示标签字段引用
            InitializeDisplayLabels();

            // 初始化排版服务
            _impositionService = new ImpositionService();

            // 初始化Excel相关数据
            _excelData = excelData;
            _searchColumnIndex = searchColumnIndex;
            _returnColumnIndex = returnColumnIndex;
            _serialColumnIndex = serialColumnIndex;
            _newColumnIndex = newColumnIndex;
            _regexResult = regexResult;
            _enableSerialSearchResultToRegex = enableSerialSearchResultToRegex;
            _serialSearchResultColumnIndex = serialSearchResultColumnIndex;
            _isColumnCombineMode = isColumnCombineMode;
            this.SerialNumber = serialNumber;
            
            // 如果传递了matchedRows，直接使用它
            if (matchedRows != null && matchedRows.Count > 0)
            {
                this.MatchedRows = matchedRows;
                LogHelper.Debug($"从构造函数接收到 {matchedRows.Count} 行匹配数据");
            }

            // 初始化透明度值
            _opacityValue = opacity;

            // 初始化尺寸数据
            if (!string.IsNullOrEmpty(width) && !string.IsNullOrEmpty(height))
            {
                SetDimensions(width, height);
            }

            // 更新材料列表
            if (materials != null && materials.Count > 0)
            {
                _materials = materials.ToArray();
            }

            // 早期初始化ToolTip以提高响应速度
            InitializeToolTip();

            // 添加窗体事件处理
            this.Shown += MaterialSelectFormModern_Shown;
            this.Load += MaterialSelectFormModern_Load;
            this.FormClosing += MaterialSelectFormModern_FormClosing;

            // 窗体显示时自动递增订单号，并保持流水号悬浮助手可交互
            this.VisibleChanged += (sender, e) =>
            {
                if (this.Visible)
                {
                    WindowsFormsApp3.Forms.Utils.PitStopSerialFloatingForm.KeepAllInteractiveDuringModal(true);
                    if (AppSettings.GetValue<bool>("AutoIncrementOrderNumber1"))
                    {
                        IncrementLastNumberInOrderText();
                    }
                }
            };

            // 设置当前文件名并更新页面头部显示
            SetCurrentFileName(fileName);

            LoadMaterials();

            // 初始化订单号模式与批量列表面板
            InitializeOrderNumberControls();
            InitializeBatchFileListPanel();
            InitializeV5RightStation();

            // 初始化预设右键菜单
            InitializePresetContextMenu();

            // 🔧 确保在这个重载构造函数中也初始化预设按钮
            LoadPresetButtons();
            
            // 加载主题
            ApplyCurrentTheme();

            InitializeEventHandlers();
            InitializeFolderTree(); // 初始化文件夹菜单

            // 初始化排版控件
            InitializeImpositionControls();

            // 初始化 PDF 预览控件
            InitializePdfPreview();

            // 设置确认按钮为窗体的默认按钮，确保Enter键有效
            this.AcceptButton = confirmButton;

            // ⚠️ 注意：此处不再调用LoadLastSelectedMaterial，因为它会在Load事件中调用
            // 这样可以避免在材料按钮还未完全加载时尝试恢复选择状态
            // LoadLastSelectedMaterial(); // 已移除，改为在Load事件中调用

            // 自动填充数量
            AutoFillQuantity();
        }

        private void LoadMaterials()
        {
            // 设置材料按钮的事件处理
            materialButton1.Click += MaterialButton_Click;
            materialButton2.Click += MaterialButton_Click;
            materialButton3.Click += MaterialButton_Click;
            materialButton4.Click += MaterialButton_Click;
            materialButton5.Click += MaterialButton_Click;
            materialButton6.Click += MaterialButton_Click;
            materialButton7.Click += MaterialButton_Click;
            materialButton8.Click += MaterialButton_Click;
            materialButton9.Click += MaterialButton_Click;
            materialButton10.Click += MaterialButton_Click;
            materialButton11.Click += MaterialButton_Click;
            materialButton12.Click += MaterialButton_Click;
            materialButton13.Click += MaterialButton_Click;
            materialButton14.Click += MaterialButton_Click;
            materialButton15.Click += MaterialButton_Click;

            // 设置下拉框的事件处理和选项
            dropdown16.Items.Clear();
            // 添加取消选项（第一个选项）
            dropdown16.Items.Add("取消选择");
            foreach (var material in _dropdownMaterials)
            {
                dropdown16.Items.Add(material);
            }
            dropdown16.SelectedIndexChanged += Dropdown16_SelectedIndexChanged;

            // 添加双击事件用于快速取消选中
            dropdown16.MouseDoubleClick += Dropdown16_MouseDoubleClick;

            LogHelper.Debug($"已设置 {_materials.Length} 个材料按钮和 {_dropdownMaterials.Length} 个下拉框选项的事件处理");
        }

        /// <summary>
        /// 获取图标路径
        /// </summary>
        private string GetIconPath()
        {
            string[] paths = new[]
            {
                System.IO.Path.Combine(Application.StartupPath, "dc.ico"),
                System.IO.Path.Combine(Application.StartupPath, "Resources", "dc.ico")
            };
            
            foreach (var path in paths)
            {
                if (System.IO.File.Exists(path))
                {
                    return path;
                }
            }
            
            return null;
        }

        private void InitializeEventHandlers()
        {
            // 颜色模式按钮事件处理
            if (colorModeButton != null)
            {
                colorModeButton.Click += ColorModeButton_Click;
            }

            // 膜类型按钮事件处理
            if (filmTypeLightButton != null)
            {
                filmTypeLightButton.Click += FilmTypeButton_Click;
            }
            
            if (filmTypeMatteButton != null)
            {
                filmTypeMatteButton.Click += FilmTypeButton_Click;
            }
            
            if (filmTypeNoneButton != null)
            {
                filmTypeNoneButton.Click += FilmTypeButton_Click;
            }
            
            if (filmTypeRedButton != null)
            {
                filmTypeRedButton.Click += FilmTypeButton_Click;
            }

            // 确认按钮事件
            if (confirmButton != null)
            {
                confirmButton.Click += ConfirmButton_Click;
            }

            // 取消按钮事件
            if (cancelButton != null)
            {
                cancelButton.Click += CancelButton_Click;
            }
            
            // 标识页复选框事件
            if (chkIdentifierPage != null)
            {
                chkIdentifierPage.CheckedChanged += ChkIdentifierPage_CheckedChanged;
            }

            // 出血位下拉框事件
            if (bleedDropdown != null)
            {
                bleedDropdown.SelectedIndexChanged += BleedDropdown_SelectedIndexChanged;
            }

            // 增量文本框事件
            if (incrementTextBox != null)
            {
                incrementTextBox.LostFocus += IncrementTextBox_LostFocus;
            }

            // 数量文本框事件
            if (quantityTextBox != null)
            {
                quantityTextBox.LostFocus += QuantityTextBox_LostFocus;
            }

            // 订单号文本框事件
            if (orderNumberTextBox != null)
            {
                orderNumberTextBox.LostFocus += OrderNumberTextBox_LostFocus;
            }

            // 形状按钮事件处理
            if (shapeRightAngleButton != null)
            {
                shapeRightAngleButton.Click += (sender, e) => SelectShape(ShapeType.RightAngle);
            }

            if (shapeCircleButton != null)
            {
                shapeCircleButton.Click += (sender, e) => SelectShape(ShapeType.Circle);
            }

            if (shapeSpecialButton != null)
            {
                shapeSpecialButton.Click += (sender, e) => SelectShape(ShapeType.Special);
            }

            if (shapeRoundRectButton != null)
            {
                shapeRoundRectButton.Click += (sender, e) => SelectShape(ShapeType.RoundRect);
            }
            
            // 圆角输入框事件处理
            if (radiusTextBox != null)
            {
                radiusTextBox.TextChanged += RadiusTextBox_TextChanged;
                radiusTextBox.LostFocus += RadiusTextBox_LostFocus;
            }
            
            // TreeView选择事件处理
            if (folderTreeView != null)
            {
                folderTreeView.AfterSelect += FolderTreeView_AfterSelect;
                // BeforeExpand 和 AfterExpand 事件在 Designer 文件中绑定
            }

            // 初始化控件默认值
            InitializeControlValues();

            // 初始化形状控件状态
            InitializeShapeControls();

            // 初始化排版控件事件处理
            SetupImpositionEventHandlers();

        }

      /// <summary>
        /// 选择膜类型
        /// </summary>
        /// <param name="filmType">膜类型名称</param>
        /// <param name="buttonIndex">按钮索引</param>
/// <summary>
        /// 膜类型按钮点击事件处理
        /// </summary>
        private void FilmTypeButton_Click(object sender, EventArgs e)
        {
            try
            {
                if (sender is AntdUI.Button clickedButton)
                {
                    // 获取按钮对应的膜类型和索引
                    string filmType = "";
                    int buttonIndex = -1;
                    
                    if (clickedButton == filmTypeLightButton) { filmType = "光膜"; buttonIndex = 0; }
                    else if (clickedButton == filmTypeMatteButton) { filmType = "哑膜"; buttonIndex = 1; }
                    else if (clickedButton == filmTypeNoneButton) { filmType = "不过膜"; buttonIndex = 2; }
                    else if (clickedButton == filmTypeRedButton) { filmType = "红膜"; buttonIndex = 3; }
                    
                    if (!string.IsNullOrEmpty(filmType))
                    {
                        // 检查是否点击了已选中的按钮（用于取消选择）
                        bool isCurrentlySelected = FilmType == filmType;
                        
                        if (isCurrentlySelected)
                        {
                            // 取消选择
                            SelectFilmType("", -1);
                            LogHelper.Debug($"取消选择膜类型: {filmType}");
                        }
                        else
                        {
                            // 选择新的膜类型
                            SelectFilmType(filmType, buttonIndex);
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                LogHelper.Error($"膜类型按钮点击事件处理失败: {ex.Message}", ex);
                MessageBox.Show($"膜类型选择失败: {ex.Message}", "错误", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        /// <summary>
        /// 选择膜类型
        /// </summary>
        /// <param name="filmType">膜类型名称</param>
        /// <param name="buttonIndex">按钮索引，-1表示取消选择</param>

        private void SelectFilmType(string filmType, int buttonIndex)
        {
            try
            {
                // 更新所有膜类型按钮的状态
                UpdateFilmTypeButtonStates(buttonIndex);

                // 设置膜类型
                FilmType = filmType;
                _lastSelectedFilmType = filmType;

                // 保存到设置
                if (string.IsNullOrEmpty(filmType))
                {
                    // 取消选择时保存空值
                    AppSettings.Set("LastFilmType", "");
                }
                else
                {
                    AppSettings.Set("LastFilmType", FilmType);
                }
                AppSettings.Save();

                // 更新显示
                UpdateFixedField();

                if (string.IsNullOrEmpty(filmType))
                {
                    LogHelper.Debug("已取消膜类型选择");
                }
                else
                {
                    LogHelper.Debug($"膜类型切换为: {FilmType}");
                }
            }
            catch (Exception ex)
            {
                LogHelper.Error($"膜类型选择失败: {ex.Message}", ex);
                MessageBox.Show($"膜类型选择失败: {ex.Message}", "错误", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }
        
        /// <summary>
        /// 更新膜类型按钮状态
        /// </summary>
        /// <param name="selectedIndex">选中的按钮索引</param>
        private void UpdateFilmTypeButtonStates(int selectedIndex)
        {
            // 获取当前主题（通过服务容器获取ThemeManager实例）
            var themeManager = ServiceLocator.Instance.GetThemeManager();
            ThemeDefinition theme = null;
            bool isDark = false;

            if (themeManager != null)
            {
                theme = themeManager.GetCurrentTheme();
                if (theme != null)
                {
                    isDark = IsThemeDark(theme);
                }
            }

            // 重置所有按钮状态
            if (filmTypeLightButton != null)
            {
                filmTypeLightButton.Type = AntdUI.TTypeMini.Default;
                if (theme != null) ApplyThemeToMaterialButton(filmTypeLightButton, theme, isDark);
            }
            if (filmTypeMatteButton != null)
            {
                filmTypeMatteButton.Type = AntdUI.TTypeMini.Default;
                if (theme != null) ApplyThemeToMaterialButton(filmTypeMatteButton, theme, isDark);
            }
            if (filmTypeNoneButton != null)
            {
                filmTypeNoneButton.Type = AntdUI.TTypeMini.Default;
                if (theme != null) ApplyThemeToMaterialButton(filmTypeNoneButton, theme, isDark);
            }
            if (filmTypeRedButton != null)
            {
                filmTypeRedButton.Type = AntdUI.TTypeMini.Default;
                if (theme != null) ApplyThemeToMaterialButton(filmTypeRedButton, theme, isDark);
            }
            
            // 设置选中按钮状态
            switch (selectedIndex)
            {
                case 0:
                    if (filmTypeLightButton != null)
                    {
                        filmTypeLightButton.Type = AntdUI.TTypeMini.Primary;
                        if (theme != null) ApplyThemeToMaterialButton(filmTypeLightButton, theme, isDark);
                    }
                    break;
                case 1:
                    if (filmTypeMatteButton != null)
                    {
                        filmTypeMatteButton.Type = AntdUI.TTypeMini.Primary;
                        if (theme != null) ApplyThemeToMaterialButton(filmTypeMatteButton, theme, isDark);
                    }
                    break;
                case 2:
                    if (filmTypeNoneButton != null)
                    {
                        filmTypeNoneButton.Type = AntdUI.TTypeMini.Primary;
                        if (theme != null) ApplyThemeToMaterialButton(filmTypeNoneButton, theme, isDark);
                    }
                    break;
                case 3:
                    if (filmTypeRedButton != null)
                    {
                        filmTypeRedButton.Type = AntdUI.TTypeMini.Primary;
                        if (theme != null) ApplyThemeToMaterialButton(filmTypeRedButton, theme, isDark);
                    }
                    break;
            }
        }
        
        /// <summary>
        /// 选择形状（新的枚举版本）
        /// </summary>
        /// <param name="shapeType">形状类型</param>
        public void SelectShape(ShapeType shapeType)
        {
            try
            {
                bool wasShapeSelected = _isShapeExplicitlySelected;
                // 检查是否点击了已选中的项（用于取消选择）
                if (_isShapeExplicitlySelected && SelectedShape == shapeType)
                {
                    // 取消选择 - 清空所有形状相关设置
                    SelectedShape = ShapeType.RightAngle; // 重置为默认值
                    RoundRadius = 0;
                    _isShapeExplicitlySelected = false;

  
                    AppSettings.Set("LastSelectedShape", "NONE"); // 使用特殊标记表示用户明确取消选择
                    AppSettings.Set("LastCornerRadius", "0");
                    AppSettings.Set("LastRoundRadius", "0");
                    AppSettings.Save();

                    // 隐藏圆角输入框
                    if (radiusTextBox != null) radiusTextBox.Visible = false;

                    // 重置选中状态
                    _lastSelectedShapeIndex = -1;

                    // 重置所有形状按钮状态
                    UpdateShapeButtonStates(-1);

                    LogHelper.Debug("形状选择已取消");

                    // 更新尺寸显示（形状变化可能影响最终尺寸）
                    UpdateDimensionsWithBleed();
                    SyncCurrentSelectionsToActiveGroup();
                    RefreshImpositionAfterShapeChange(wasShapeSelected);
                    return;
                }

                // 更新按钮状态
                UpdateShapeButtonStates((int)shapeType);

                // 根据选择的形状设置相应属性
                switch (shapeType)
                {
                    case ShapeType.RightAngle: // 直角
                        SelectedShape = ShapeType.RightAngle;
                        RoundRadius = 0; // 直角的圆角半径始终为0
                        _isShapeExplicitlySelected = true; // 标记为用户明确选择
                        // 隐藏圆角输入框
                        if (radiusTextBox != null) radiusTextBox.Visible = false;
                        break;
                    case ShapeType.Circle: // 圆形
                        SelectedShape = ShapeType.Circle;
                        RoundRadius = 0; // 圆形的圆角半径始终为0
                        _isShapeExplicitlySelected = true; // 标记为用户明确选择
                        // 隐藏圆角输入框
                        if (radiusTextBox != null) radiusTextBox.Visible = false;
                        break;
                    case ShapeType.Special: // 异形
                        // 校验最后一页是否可提取裁切路径
                        if (!string.IsNullOrEmpty(CurrentFileName) && File.Exists(CurrentFileName))
                        {
                            bool canExtract = PdfTools.CanExtractCutPathFromLastPage(CurrentFileName);
                            if (!canExtract)
                            {
                                AntdUI.Message.warn(this.FindForm(), "异形校验失败：最后一页无法提取裁切路径，请检查点源文件", autoClose: 5);
                                LogHelper.Warn("异形校验失败：最后一页裁切路径不可用，文件: " + CurrentFileName);
                                // 重置形状为默认值
                                SelectedShape = ShapeType.RightAngle;
                                _isShapeExplicitlySelected = false;
                                UpdateShapeButtonStates(-1);
                                RefreshImpositionAfterShapeChange(wasShapeSelected);
                                if (wasShapeSelected)
                                    UpdateBatchLayoutColumns();
                                return;
                            }
                        }
                        SelectedShape = ShapeType.Special;
                        RoundRadius = 0; // 异形的圆角半径始终为0
                        _isShapeExplicitlySelected = true; // 标记为用户明确选择
                        // 隐藏圆角输入框
                        if (radiusTextBox != null) radiusTextBox.Visible = false;
                        break;
                    case ShapeType.RoundRect: // 圆角矩形
                        SelectedShape = ShapeType.RoundRect;
                        _isShapeExplicitlySelected = true; // 标记为用户明确选择
                        // 显示圆角输入框
                        if (radiusTextBox != null)
                        {
                            radiusTextBox.Visible = true;

                            // 总是恢复上次的圆角值，确保切换形状时能正确保存
                            string savedRadius = AppSettings.GetValue<string>("LastRoundRadius") ?? "5";
                            radiusTextBox.Text = savedRadius;
                            if (double.TryParse(savedRadius, out double parsedRadius))
                            {
                                RoundRadius = parsedRadius;
                            }

                            // 在设置文本后再设置焦点和选中内容
                            this.BeginInvoke(new Action(() => {
                                radiusTextBox.Focus();
                                radiusTextBox.SelectAll();
                            }));
                        }
                        break;
                }

                // 保存形状选择到设置
                AppSettings.Set("LastSelectedShape", shapeType.ToString());
                AppSettings.Set("LastCornerRadius", GetCompatibleCornerRadius());

                // 只有选择圆角矩形时才保存LastRoundRadius，避免其他形状覆盖用户的圆角设置
                if (shapeType == ShapeType.RoundRect)
                {
                    AppSettings.Set("LastRoundRadius", RoundRadius.ToString());
                }
                AppSettings.Save();

                LogHelper.Debug($"选择形状: {shapeType}, 圆角: {RoundRadius}");

                // 更新尺寸显示（形状变化可能影响最终尺寸）
                UpdateDimensionsWithBleed();
                SyncCurrentSelectionsToActiveGroup();
                RefreshImpositionAfterShapeChange(wasShapeSelected);
            }
            catch (Exception ex)
            {
                LogHelper.Error($"形状选择失败: {ex.Message}", ex);
                MessageBox.Show($"形状选择失败: {ex.Message}", "错误", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        /// <summary>
        /// 选择形状（兼容旧版本）
        /// </summary>
        /// <param name="shapeIndex">形状索引</param>
        [Obsolete("请使用SelectShape(ShapeType)方法")]
        private void SelectShape(int shapeIndex)
        {
            // 记录索引状态（用于兼容现有逻辑）
            _lastSelectedShapeIndex = shapeIndex;

            // 将索引转换为枚举类型，调用新方法
            if (shapeIndex >= 0 && shapeIndex < 4)
            {
                ShapeType shapeType = (ShapeType)shapeIndex;
                SelectShape(shapeType);
            }
        }
        
        /// <summary>
        /// 更新形状按钮状态
        /// </summary>
        /// <param name="selectedIndex">选中的按钮索引，-1表示取消选择</param>
 private void UpdateShapeButtonStates(int selectedIndex)
        {
            // 获取当前主题
            var themeManager = ServiceLocator.Instance.GetThemeManager();
            ThemeDefinition theme = null;
            bool isDark = false;

            if (themeManager != null)
            {
                theme = themeManager.GetCurrentTheme();
                if (theme != null)
                {
                    isDark = IsThemeDark(theme);
                }
            }

            // 重置所有按钮状态
            if (shapeRightAngleButton != null)
            {
                shapeRightAngleButton.Type = AntdUI.TTypeMini.Default;
                if (theme != null) ApplyThemeToMaterialButton(shapeRightAngleButton, theme, isDark);
            }
            if (shapeCircleButton != null)
            {
                shapeCircleButton.Type = AntdUI.TTypeMini.Default;
                if (theme != null) ApplyThemeToMaterialButton(shapeCircleButton, theme, isDark);
            }
            if (shapeSpecialButton != null)
            {
                shapeSpecialButton.Type = AntdUI.TTypeMini.Default;
                if (theme != null) ApplyThemeToMaterialButton(shapeSpecialButton, theme, isDark);
            }
            if (shapeRoundRectButton != null)
            {
                shapeRoundRectButton.Type = AntdUI.TTypeMini.Default;
                if (theme != null) ApplyThemeToMaterialButton(shapeRoundRectButton, theme, isDark);
            }
            
            // 设置选中按钮状态
            if (selectedIndex >= 0)
            {
                switch (selectedIndex)
                {
                    case 0:
                        if (shapeRightAngleButton != null)
                        {
                            shapeRightAngleButton.Type = AntdUI.TTypeMini.Primary;
                            if (theme != null) ApplyThemeToMaterialButton(shapeRightAngleButton, theme, isDark);
                        }
                        break;
                    case 1:
                        if (shapeCircleButton != null)
                        {
                            shapeCircleButton.Type = AntdUI.TTypeMini.Primary;
                            if (theme != null) ApplyThemeToMaterialButton(shapeCircleButton, theme, isDark);
                        }
                        break;
                    case 2:
                        if (shapeSpecialButton != null)
                        {
                            shapeSpecialButton.Type = AntdUI.TTypeMini.Primary;
                            if (theme != null) ApplyThemeToMaterialButton(shapeSpecialButton, theme, isDark);
                        }
                        break;
                    case 3:
                        if (shapeRoundRectButton != null)
                        {
                            shapeRoundRectButton.Type = AntdUI.TTypeMini.Primary;
                            if (theme != null) ApplyThemeToMaterialButton(shapeRoundRectButton, theme, isDark);
                        }
                        break;
                }
            }

            UpdateV5InplaceRoundRadiusUI(selectedIndex == 3);
        }

    /// <summary>
        /// 颜色模式按钮点击事件处理
        /// </summary>
        private void ColorModeButton_Click(object sender, EventArgs e)
        {
            try
            {
                if (colorModeButton != null)
                {
                    // 切换颜色模式
                    ColorMode = (ColorMode == "彩色") ? "黑白" : "彩色";
                    SetColorModeButtonWithIcon(ColorMode);

                    // 保存到设置（使用统一的属性访问器）
                    AppSettings.LastColorMode = ColorMode;

                    // 更新FixedField（颜色模式 + 膜类型）
                    UpdateFixedField();

                    LogHelper.Debug($"颜色模式切换为: {ColorMode}");
                }
            }
            catch (Exception ex)
            {
                LogHelper.Error($"颜色模式切换失败: {ex.Message}", ex);
                MessageBox.Show($"颜色模式切换失败: {ex.Message}", "错误", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void InitializeFolderTree()
        {
            try
            {
                if (folderTreeView == null) return;

                // 初始化ImageList
                var imageList = new ImageList();
                imageList.ImageSize = new Size(14, 14); // 缩小图标尺寸
                imageList.ColorDepth = ColorDepth.Depth32Bit;
                
                // 使用 GDI+ 绘制文件夹图标
                // 采用单色(Monochrome)灰色，类似 FolderOpenOutlined 的线条风格
                // 颜色稍微调浅一点 (100 -> 150)
                var folderBitmap = CreateFolderIcon(14, Color.FromArgb(150, 150, 150)); 
                imageList.Images.Add("folder", folderBitmap);
                
                folderTreeView.ImageList = imageList;

                // 清空现有节点
                folderTreeView.Nodes.Clear();

                // 获取配置的文件夹列表
                var folders = GetConfiguredExportFolders();

                // 创建树形节点
                foreach (var folder in folders)
                {
                    // 不再在文本中添加表情符号图标
                    var parentNode = folderTreeView.Nodes.Add(folder.Name);
                    parentNode.Tag = folder.Path;
                    parentNode.ImageKey = "folder";
                    parentNode.SelectedImageKey = "folder";

                    // 加载子文件夹（增加递归深度以支持更多层级）
                    LoadSubFolders(parentNode, folder.Path, 10); // 支持最多10层深度
                }

                // 展开第一个节点
                if (folderTreeView.Nodes.Count > 0)
                {
                    folderTreeView.Nodes[0].Expand();
                }

                // 恢复上次选择的导出路径
                RestoreLastSelectedExportPath();

                LogHelper.Debug($"文件夹树形菜单初始化完成，共加载 {folders.Count} 个主菜单");
            }
            catch (Exception ex)
            {
                LogHelper.Error("初始化文件夹树形菜单失败: " + ex.Message, ex);
                MessageBox.Show($"初始化文件夹树形菜单失败: {ex.Message}", "错误",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        /// <summary>
        /// 创建文件夹图标 Bitmap (Monochrome Outline Style)
        /// </summary>
        private Bitmap CreateFolderIcon(int size, Color color)
        {
            var bmp = new Bitmap(size, size);
            using (var g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;

                using (var pen = new Pen(color, 1.4f)) // 线条粗细 1.4
                {
                    // 坐标基于 14x14
                    // 1. 绘制后板轮廓 (Back Tab)
                    PointF[] backPoints = new PointF[]
                    {
                        new PointF(1, 3),    // Tab Top-Left
                        new PointF(5, 3),    // Tab Top-Right
                        new PointF(7, 5),    // Slope Down
                        new PointF(12, 5),   // Body Top-Right
                        new PointF(12, 11),  // Bottom-Right
                        new PointF(1, 11)    // Bottom-Left
                    };
                    g.DrawPolygon(pen, backPoints);
                    
                    // 2. 绘制前盖轮廓 (Front Flap - Open)
                    PointF[] frontPoints = new PointF[]
                    {
                        new PointF(1, 11),    // Bottom-Left
                        new PointF(2, 6),     // Top-Left (Skewed)
                        new PointF(13, 6),    // Top-Right
                        new PointF(12, 11)    // Bottom-Right
                    };
                    
                    // 遮挡后板线条
                    using(var brush = new SolidBrush(Color.White))
                    {
                         g.FillPolygon(brush, frontPoints); 
                    }
                    
                    g.DrawPolygon(pen, frontPoints);
                }
            }
            return bmp;
        }

        private void LoadSubFolders(TreeNode parentNode, string parentPath, int maxDepth)
        {
            if (maxDepth <= 0) return;

            try
            {
                // 获取复选框设置 - 修复JSON反序列化问题
                var checkboxSettingsObj = AppSettings.Get("ExportPathCheckboxSettings");
                Dictionary<string, bool> checkboxSettings = null;

                // 尝试多种方式反序列化
                if (checkboxSettingsObj != null)
                {
                    try
                    {
                        // 尝试直接转换
                        checkboxSettings = checkboxSettingsObj as Dictionary<string, bool>;

                        if (checkboxSettings == null)
                        {
                            // 尝试JSON反序列化
                            var json = checkboxSettingsObj.ToString();
                            checkboxSettings = JsonConvert.DeserializeObject<Dictionary<string, bool>>(json);
                        }
                    }
                    catch (Exception ex)
                    {
                        LogHelper.Error($"[LoadSubFolders] 反序列化复选框设置失败: {ex.Message}");
                        checkboxSettings = new Dictionary<string, bool>();
                    }
                }
                else
                {
                    checkboxSettings = new Dictionary<string, bool>();
                }

                // 检查父路径或任何父级路径是否在复选框设置中且被勾选
                bool shouldIncludeSubFolders = ShouldIncludeSubFolders(parentPath, checkboxSettings);

                if (!shouldIncludeSubFolders)
                {
                    // 如果所有父路径都未勾选读取子文件夹，直接返回不加载子文件夹
                    return;
                }

                var directories = Directory.GetDirectories(parentPath);
                foreach (var dir in directories)
                {
                    var dirInfo = new DirectoryInfo(dir);
                    // 不再使用 Emoji 图标，直接添加名称
                    var childNode = parentNode.Nodes.Add(dirInfo.Name);
                    childNode.Tag = dirInfo.FullName;
                    childNode.ImageKey = "folder";
                    childNode.SelectedImageKey = "folder";

                    // 递归加载子文件夹，增加深度限制以支持更多层级
                    LoadSubFolders(childNode, dirInfo.FullName, maxDepth - 1);
                }
            }
            catch (Exception ex)
            {
                LogHelper.Error($"加载子文件夹失败: {parentPath}, {ex.Message}");
            }
        }

        /// <summary>
        /// 检查是否应该包含子文件夹（检查父路径链）
        /// </summary>
        private bool ShouldIncludeSubFolders(string currentPath, Dictionary<string, bool> checkboxSettings)
        {
            // 默认包含子文件夹
            if (checkboxSettings == null || checkboxSettings.Count == 0)
                return true;

            // 检查当前路径是否在设置中
            if (checkboxSettings.ContainsKey(currentPath))
            {
                return checkboxSettings[currentPath];
            }

            // 检查所有父路径，看是否有被勾选的
            string parentPath = Path.GetDirectoryName(currentPath);
            while (!string.IsNullOrEmpty(parentPath))
            {
                if (checkboxSettings.ContainsKey(parentPath) && checkboxSettings[parentPath])
                {
                    return true; // 如果父路径被勾选，则包含子文件夹
                }
                parentPath = Path.GetDirectoryName(parentPath);
            }

            // 检查主导出路径是否被勾选
            var exportPaths = AppSettings.ExportPaths ?? new List<string>();
            foreach (var exportPath in exportPaths)
            {
                if (currentPath.StartsWith(exportPath, StringComparison.OrdinalIgnoreCase))
                {
                    // 如果是导出路径的子路径，检查该导出路径是否被勾选
                    if (checkboxSettings.ContainsKey(exportPath) && checkboxSettings[exportPath])
                    {
                        return true;
                    }
                }
            }

            return false; // 默认不包含
        }

        private List<ExportFolderConfig> GetConfiguredExportFolders()
        {
            var folders = new List<ExportFolderConfig>();

            try
            {
                var exportPaths = AppSettings.ExportPaths ?? new List<string>();

                LogHelper.Debug($"从AppSettings.ExportPaths加载了 {exportPaths.Count} 个导出路径");

                foreach (var path in exportPaths)
                {
                    if (string.IsNullOrEmpty(path)) continue;

                    try
                    {
                        if (Directory.Exists(path))
                        {
                            var folderName = Path.GetFileName(path);
                            if (string.IsNullOrEmpty(folderName))
                            {
                                folderName = path;
                            }

                            folders.Add(new ExportFolderConfig
                            {
                                Name = folderName,
                                Path = path,
                                Icon = "📁",
                                Enabled = true
                            });

                            LogHelper.Debug($"添加导出路径: {path} -> {folderName}");
                        }
                        else
                        {
                            var folderName = Path.GetFileName(path);
                            if (string.IsNullOrEmpty(folderName))
                            {
                                folderName = path;
                            }

                            folders.Add(new ExportFolderConfig
                            {
                                Name = folderName + " (不存在)",
                                Path = path,
                                Icon = "⚠️",
                                Enabled = false
                            });

                            LogHelper.Warn($"导出路径不存在: {path}");
                        }
                    }
                    catch (Exception pathEx)
                    {
                        LogHelper.Error($"处理导出路径失败: {path}, 错误: {pathEx.Message}");
                    }
                }

                LogHelper.Debug($"总共加载了 {folders.Count} 个导出文件夹配置，其中 {folders.Count(f => f.Enabled)} 个有效");
            }
            catch (Exception ex)
            {
                LogHelper.Error("读取导出文件夹配置失败: " + ex.Message, ex);
            }

            return folders;
        }

        // TreeView选择事件处理
        private void FolderTreeView_AfterSelect(object sender, TreeViewEventArgs e)
        {
            try
            {
                if (e.Node != null && e.Node.Tag != null)
                {
                    // 设置当前选中
                    selectedTreeNode = e.Node;

                    // 设置导出路径
                    SelectedExportPath = e.Node.Tag.ToString();

                    // 保存选择的导出路径到设置
                    SaveSelectedExportPath();
                    SyncOutputPathDisplay();
                    SyncCurrentSelectionsToActiveGroup();

                    LogHelper.Debug($"选择导出路径: {SelectedExportPath}");
                }
            }
            catch (Exception ex)
            {
                LogHelper.Error("树形菜单选择处理失败: " + ex.Message, ex);
                MessageBox.Show($"选择路径失败: {ex.Message}", "错误",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        // TreeView展开前事件处理 - 实现单根文件夹展开
            // 添加标志防止递归调用
        private bool _isExpanding = false;

        private void FolderTreeView_BeforeExpand(object sender, TreeViewCancelEventArgs e)
        {
            try
            {
                if (e.Node != null)
                {
                    // 获取当前节点的祖先节点列表
                    var ancestors = new List<TreeNode>();
                    TreeNode parent = e.Node.Parent;
                    while (parent != null)
                    {
                        ancestors.Add(parent);
                        parent = parent.Parent;
                    }

                    // 递归折叠所有不在路径上的已展开节点
                    CollapseAllExceptPath(folderTreeView.Nodes, e.Node, ancestors);
                }
            }
            catch (Exception ex)
            {
                LogHelper.Debug($"TreeView展开事件处理错误: {ex.Message}");
            }
        }

        /// <summary>
        /// 递归折叠所有不在指定路径上的已展开节点
        /// </summary>
        private void CollapseAllExceptPath(TreeNodeCollection nodes, TreeNode targetNode, List<TreeNode> ancestors)
        {
            foreach (TreeNode node in nodes)
            {
                // 如果节点已展开且不是目标节点且不是祖先节点，则折叠
                if (node.IsExpanded && node != targetNode && !ancestors.Contains(node))
                {
                    node.Collapse();
                }
                // 递归处理子节点
                CollapseAllExceptPath(node.Nodes, targetNode, ancestors);
            }
        }

        /// <summary>
        /// TreeView展开后事件处理 - 自动展开二级目录的所有子目录
        /// </summary>
        private void FolderTreeView_AfterExpand(object sender, TreeViewEventArgs e)
        {
            try
            {
                // 防止递归调用
                if (_isExpanding) return;

                if (e.Node != null && e.Node.Level == 1)
                {
                    _isExpanding = true;

                    // 展开当前二级目录的所有子目录
                    ExpandAllChildNodesSafe(e.Node);
                    LogHelper.Debug($"自动展开二级目录的所有子目录: {GetFullFolderPath(e.Node)}");

                    _isExpanding = false;
                }
            }
            catch (Exception ex)
            {
                _isExpanding = false;
                LogHelper.Debug($"TreeView展开后事件处理错误: {ex.Message}");
            }
        }

        private void UpdatePageHeaderWithSelectedPath()
        {
            try
            {
                if (!string.IsNullOrEmpty(SelectedExportPath))
                {
                    // 显示文件夹名称而不是完整路径，在窗口标题中显示
                    var folderName = System.IO.Path.GetFileName(SelectedExportPath);
                    string exportTitle = $"导出到: {folderName}";
                    if (fileNameLabel != null)
                    {
                        fileNameLabel.Text = exportTitle;
                    }

                                    }
            }
            catch (Exception ex)
            {
                LogHelper.Error("更新窗口标题失败: " + ex.Message, ex);
            }
        }

        private void InitializeControlValues()
        {
            // 初始化出血位下拉框
            InitializeBleedDropdown();

            // 添加工具提示
            InitializeToolTips();

            // ✅ 修复：初始化序号输入框（如果有传入的序号值）
            if (serialNumberTextBox != null && !string.IsNullOrEmpty(this.SerialNumber))
            {
                serialNumberTextBox.Text = this.SerialNumber;
                LogHelper.Debug($"[InitializeControlValues] 设置序号输入框: {this.SerialNumber}");
            }

            // 从设置中恢复上次的选择
            LoadLastSettings();
        }

        /// <summary>
        /// 初始化工具提示
        /// </summary>
        private void InitializeToolTips()
        {
            if (_toolTip == null) return;

            try
            {
                // 为数量输入框添加提示
                if (quantityTextBox != null)
                {
                    _toolTip.SetToolTip(quantityTextBox, "输入多个数量用逗号分隔，例如: 100,99,98");
                }

                // 为增量输入框添加提示
                if (incrementTextBox != null)
                {
                    _toolTip.SetToolTip(incrementTextBox, "输入增量值，将在确认后自动加到每个数量上");
                }

                LogHelper.Debug("工具提示初始化完成");
            }
            catch (Exception ex)
            {
                LogHelper.Error($"初始化工具提示失败: {ex.Message}", ex);
            }
        }

        /// <summary>
        /// 初始化出血位下拉框
        /// </summary>
        private void InitializeBleedDropdown()
        {
            if (bleedDropdown == null) return;

            try
            {
                // 清空现有选项
                bleedDropdown.Items.Clear();

                // 加载出血位值设置
                string tetBleedValues = AppSettings.Get("TetBleedValues")?.ToString() ?? "3,5,10";
                foreach (var value in tetBleedValues.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries))
                {
                    if (double.TryParse(value.Trim(), out double bleed))
                    {
                        bleedDropdown.Items.Add(bleed);
                    }
                }

                if (bleedDropdown.Items.Count > 0)
                {
                    // 尝试恢复上次选择的出血位值
                    string lastSelectedTetBleed = AppSettings.Get("LastSelectedTetBleed")?.ToString();
                    if (!string.IsNullOrEmpty(lastSelectedTetBleed) && double.TryParse(lastSelectedTetBleed, out double lastBleed))
                    {
                        // 设置Text为上次选择的值
                        bleedDropdown.Text = lastSelectedTetBleed;
                        SelectedTetBleed = lastBleed;
                        LogHelper.Debug($"恢复上次选择的出血位: {lastBleed}");
                    }
                    else
                    {
                        // 如果没有保存的值或解析失败，使用第一个选项
                        bleedDropdown.Text = bleedDropdown.Items[0].ToString();
                        SelectedTetBleed = double.TryParse(bleedDropdown.Items[0].ToString(), out double defaultBleed) ? defaultBleed : 3.0;
                        LogHelper.Debug($"使用默认出血位: {SelectedTetBleed}");
                    }

                    // 初始化时设置尺寸参数，但不立即更新显示
                    // 等待形状状态恢复后再统一更新尺寸显示
                    if (double.TryParse(_originalWidth, out double w)) _initialWidth = w;
                    if (double.TryParse(_originalHeight, out double h)) _initialHeight = h;
                }
            }
            catch (Exception ex)
            {
                LogHelper.Error($"初始化出血位下拉框失败: {ex.Message}", ex);
                MessageBox.Show($"初始化出血位选项失败: {ex.Message}", "错误", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void LoadLastSettings()
        {
            try
            {
                // 恢复订单号
                string lastOrderNumber = AppSettings.Get("LastOrderNumber1")?.ToString();
                if (!string.IsNullOrEmpty(lastOrderNumber))
                {
                    if (orderNumberTextBox != null)
                    {
                        orderNumberTextBox.Text = lastOrderNumber;
                        OrderNumber = lastOrderNumber;
                    }
                }

                // 恢复订单号模式状态
                RestoreOrderNumberModeState();

                // 恢复颜色模式（使用统一的属性访问器）
                string lastColorMode = AppSettings.LastColorMode;
                if (!string.IsNullOrEmpty(lastColorMode) && lastColorMode != "彩色")
                {
                    ColorMode = lastColorMode;
                    if (colorModeButton != null)
                    {
                        SetColorModeButtonWithIcon(lastColorMode);
                        // 按钮显示对应的状态文本
                    }
                }

                // 恢复膜类型
                string lastFilmType = AppSettings.LastFilmType;
                if (!string.IsNullOrEmpty(lastFilmType))
                {
                    FilmType = lastFilmType;
                    _lastSelectedFilmType = lastFilmType;
                    
                    // 设置膜类型按钮状态
                    string[] filmTypes = { "光膜", "哑膜", "不过膜", "红膜" };
                    int index = Array.IndexOf(filmTypes, lastFilmType);
                    
                    if (index >= 0)
                    {
                        // 正常恢复膜类型选中状态，包括"不过膜"
                        UpdateFilmTypeButtonStates(index);
                    }
                    else
                    {
                        FilmType = ""; // 如果没有找到匹配项，设为空
                        _lastSelectedFilmType = "";
                        LogHelper.Debug($"未知的膜类型: {lastFilmType}，已清空选择");
                        UpdateFilmTypeButtonStates(-1);
                    }
                }
                else
                {
                    FilmType = ""; // 没有上次选择，设为空
                    _lastSelectedFilmType = "";
                    LogHelper.Debug("没有上次膜类型选择，初始化为空");
                    UpdateFilmTypeButtonStates(-1);
                }

                // 恢复形状选择
                string lastSelectedShape = AppSettings.Get("LastSelectedShape")?.ToString();
                if (!string.IsNullOrEmpty(lastSelectedShape) && lastSelectedShape != "NONE")
                {
                    // 支持中文形状名称和英文枚举值的映射
                    string[] shapeNames = { "直角", "圆形", "异形", "圆角矩形" };
                    string[] shapeEnums = { "RightAngle", "Circle", "Special", "RoundRect" };

                    int index = Array.IndexOf(shapeNames, lastSelectedShape);
                    if (index < 0) // 如果在中文名称中没找到，尝试在英文枚举值中查找
                    {
                        index = Array.IndexOf(shapeEnums, lastSelectedShape);
                    }
                    if (index >= 0)
                    {
                        _lastSelectedShapeIndex = index;
                        UpdateShapeButtonStates(index);
                        
                        // 根据形状设置相关属性（使用新的枚举系统）
                        switch (index)
                        {
                            case 0: // 直角
                                SelectedShape = ShapeType.RightAngle;
                                _isShapeExplicitlySelected = true; // 用户明确选择了直角
                                if (radiusTextBox != null) radiusTextBox.Visible = false;
                                break;
                            case 1: // 圆形
                                SelectedShape = ShapeType.Circle;
                                _isShapeExplicitlySelected = true;
                                if (radiusTextBox != null) radiusTextBox.Visible = false;
                                break;
                            case 2: // 异形
                                SelectedShape = ShapeType.Special;
                                _isShapeExplicitlySelected = true;
                                if (radiusTextBox != null) radiusTextBox.Visible = false;
                                break;
                            case 3: // 圆角矩形
                                SelectedShape = ShapeType.RoundRect;
                                _isShapeExplicitlySelected = true;
                                if (radiusTextBox != null)
                                {
                                    radiusTextBox.Visible = true;
                                    string savedRadius = AppSettings.GetValue<string>("LastRoundRadius") ?? "5";
                                    radiusTextBox.Text = savedRadius;
                                    if (double.TryParse(savedRadius, out double radius))
                                    {
                                        RoundRadius = radius;
                                    }
                                }
                                break;
                        }
                    }
                    else
                    {
                        LogHelper.Debug($"未知的形状: {lastSelectedShape}转为默认选择");
                        _lastSelectedShapeIndex = -1;
                        UpdateShapeButtonStates(-1);
                    }
                }
                else
                {
                    _lastSelectedShapeIndex = -1;
                    SelectedShape = ShapeType.RightAngle; // 重置为默认值
                    _isShapeExplicitlySelected = false; // 用户取消了选择或从未选择
                    RoundRadius = 0;
                    UpdateShapeButtonStates(-1); // 不选中任何按钮
                    if (radiusTextBox != null) radiusTextBox.Visible = false;

                    if (lastSelectedShape == "NONE")
                    {
                        LogHelper.Debug("检测到用户明确取消形状选择，保持未选择状态");
                    }
                    else
                    {
                        LogHelper.Debug("用户从未选择任何形状，保持未选择状态");
                    }
                }

                // 在恢复形状选择状态后，更新尺寸显示以包含正确的形状代号
                if (_initialWidth > 0 && _initialHeight > 0)
                {
                    UpdateDimensionsWithBleed();
                    LogHelper.Debug($"形状状态恢复后更新尺寸显示: {AdjustedDimensions}");
                }

                // 恢复增量值与增量模式（按个 / 按版）
                _isSingleFileIncrementByPlates = AppSettings.SingleFileIncrementByPlates;
                string lastIncrement = AppSettings.Get("LastIncrementValue")?.ToString();
                if (!string.IsNullOrEmpty(lastIncrement) && int.TryParse(lastIncrement, out int increment))
                {
                    Increment = increment;
                    if (incrementTextBox != null)
                    {
                        incrementTextBox.Text = lastIncrement;
                    }
                }
                ApplySingleFileIncrementModeUi();

                // 恢复标识页状态
                bool markPageEnabled = AppSettings.GetValue<bool>("MarkPageEnabled");
                if (chkIdentifierPage != null)
                {
                    chkIdentifierPage.Checked = markPageEnabled;
                    AddIdentifierPage = markPageEnabled;
                    LogHelper.Debug($"恢复标识页状态: {markPageEnabled}");
                }
            }
            catch (Exception ex)
            {
                LogHelper.Error("加载上次设置失败: " + ex.Message, ex);
            }
        }

        
        private void MaterialButton_Click(object sender, EventArgs e)
        {
            try
            {
                // 取消dropdown16的选择状态
                ClearDropdown16Selection();

                // 获取当前主题
                var themeManager = ServiceLocator.Instance.GetThemeManager();
                ThemeDefinition theme = themeManager?.GetCurrentTheme();
                bool isDark = theme != null && IsThemeDark(theme);

                if (sender is AntdUI.Button clickedButton)
                {
                    // 检查是否点击了已选中的按钮
                    bool isCurrentlySelected = SelectedMaterial == clickedButton.Text;

                    if (isCurrentlySelected)
                    {
                        // 取消选择
                        SelectMaterialByName(null);
                        LogHelper.Debug($"取消选择材料: {clickedButton.Text}");
                    }
                    else
                    {
                        // 选中新材料
                        SelectMaterialByName(clickedButton.Text);
                        LogHelper.Debug($"选择材料: {SelectedMaterial}");
                    }
                }
                else
                {
                    LogHelper.Debug("未知的按钮点击事件");
                }
            }
            catch (Exception ex)
            {
                LogHelper.Error($"材料按钮点击事件处理失败: {ex.Message}", ex);
                MessageBox.Show($"材料选择失败: {ex.Message}", "错误", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void Dropdown16_SelectedIndexChanged(object sender, EventArgs e)
        {
            try
            {
                // 获取当前主题
                var themeManager = ServiceLocator.Instance.GetThemeManager();
                ThemeDefinition theme = themeManager?.GetCurrentTheme();
                bool isDark = theme != null && IsThemeDark(theme);

                // 获取选择的值
                if (!string.IsNullOrEmpty(dropdown16.Text) && dropdown16.Text != "更多材料")
                {
                    // 检查是否选择了"取消选择"选项
                    if (dropdown16.Text == "取消选择")
                    {
                        SelectMaterialByName(null);
                        LogHelper.Debug("通过'取消选择'选项清空材料选择");
                        return;
                    }

                    string selectedMaterial = dropdown16.Text;
                    bool isCurrentlySelected = SelectedMaterial == selectedMaterial;

                    if (isCurrentlySelected)
                    {
                        SelectMaterialByName(null);
                        LogHelper.Debug($"取消选择材料: {selectedMaterial}");
                    }
                    else
                    {
                        SelectMaterialByName(selectedMaterial);
                        LogHelper.Debug($"从下拉框选择材料: {SelectedMaterial}");
                    }
                }
            }
            catch (Exception ex)
            {
                LogHelper.Error($"下拉框选择材料失败: {ex.Message}", ex);
            }
        }

      
        // 颜色模式和膜类型的CheckedChanged事件已使用lambda表达式在InitializeEventHandlers方法中处理

        private async void ConfirmButton_Click(object sender, EventArgs e)
        {
            try
            {
                if (confirmButton != null) confirmButton.Enabled = false;
                FlushPendingBatchFiles();
                await LoadBatchPageBoxChoicesAsync(_batchItems.ToList());
                if (IsDisposed || Disposing) return;
                if (_batchItems.Any(item => !item.PageBoxSource.HasValue &&
                    string.Equals(Path.GetExtension(item.FilePath), ".pdf", StringComparison.OrdinalIgnoreCase)))
                {
                    AntdUI.Message.warn(this, "部分 PDF 尚未写入完成或无法读取，请等待文件就绪后再次确认", autoClose: 4);
                    return;
                }
                bool applyToAll = IsBatchConfirmation;
                if (ValidateForm(applyToAll))
                {
                    if (enableImpositionCheckbox?.Checked == true &&
                        (_currentImpositionResult == null || !_currentImpositionResult.Success))
                    {
                        AntdUI.Message.warn(this, _currentImpositionResult?.ErrorMessage ?? "布局正在计算，请稍后确认", autoClose: 4);
                        return;
                    }
                    IsApplyToAll = applyToAll;

                    // 保存所有数据到属性
                    SaveFormData();

                    this.DialogResult = DialogResult.OK;
                    this.Close();
                }
            }
            catch (ArgumentException argEx)
            {
                MessageBox.Show($"参数错误: {argEx.Message}\n\n请检查输入数据是否正确", "参数错误", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            catch (Exception ex)
            {
                MessageBox.Show($"确认操作失败: {ex.Message}\n\n错误类型: {ex.GetType().Name}", "系统错误", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally
            {
                if (!IsDisposed && !Disposing && confirmButton != null) confirmButton.Enabled = true;
            }
        }

        private void CancelButton_Click(object sender, EventArgs e)
        {
            try
            {
                this.DialogResult = DialogResult.Cancel;
                this.Close();
            }
            catch (Exception ex)
            {
                LogHelper.Error($"取消操作失败: {ex.Message}", ex);
                this.DialogResult = DialogResult.Cancel;
                this.Close();
            }
        }
        
        /// <summary>
        /// 标识页复选框状态变化事件
        /// </summary>
        private void ChkIdentifierPage_CheckedChanged(object sender, AntdUI.BoolEventArgs e)
        {
            try
            {
                AddIdentifierPage = e.Value;

                // 保存标识页状态到设置
                AppSettings.Set("MarkPageEnabled", AddIdentifierPage);
                AppSettings.Save();

                LogHelper.Debug($"标识页设置: {AddIdentifierPage} (已保存)");
            }
            catch (Exception ex)
            {
                LogHelper.Error($"标识页设置失败: {ex.Message}", ex);
            }
        }

        // 添加Excel数据（如果有）
        public void AddExcelData(DataTable excelData, int searchColumnIndex, int returnColumnIndex, int serialColumnIndex, int newColumnIndex)
        {
            LoadExcelData(excelData, searchColumnIndex, returnColumnIndex, serialColumnIndex, newColumnIndex);
        }

        // 简化的Excel数据加载方法，支持灵活的列索引
        public void LoadExcelData(DataTable excelData, int searchColumnIndex, int returnColumnIndex, int serialColumnIndex, int newColumnIndex = -1)
        {
            _excelData = excelData;
            _searchColumnIndex = searchColumnIndex;
            _returnColumnIndex = returnColumnIndex;
            _serialColumnIndex = serialColumnIndex;
            _newColumnIndex = newColumnIndex;
        }

        private void UpdateFixedField()
        {
            // 生成FixedField：颜色模式 + 膜类型
            // 当膜类不选择时，FixedField为空，这样重命名就不会包含工艺信息
            if (string.IsNullOrEmpty(FilmType))
            {
                FixedField = "";
            }
            else
            {
                FixedField = ColorMode + FilmType;
            }
            SyncCurrentSelectionsToActiveGroup();
        }

        private void SaveFormData()
        {
            // 获取基本数据
            if (orderNumberTextBox != null)
            {
                OrderNumber = orderNumberTextBox.Text;
            }

            if (serialNumberTextBox != null)
            {
                SerialNumber = serialNumberTextBox.Text;
            }

            // 批量处理直接读取列表中各文件的数量。
            if (!IsApplyToAll && quantityTextBox != null)
            {
                string quantityText = quantityTextBox.Text;
                if (!string.IsNullOrEmpty(quantityText))
                {
                    try
                    {
                        // 解析多个数量值
                        Quantities = quantityText.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries)
                            .Select(q => q.Trim())
                            .Where(q => !string.IsNullOrEmpty(q))
                            .ToList();
                    }
                    catch (ArgumentException splitEx)
                    {
                        MessageBox.Show($"数量解析错误: {splitEx.Message}", "系统错误", MessageBoxButtons.OK, MessageBoxIcon.Error);
                        quantityTextBox.Focus();
                        return;
                    }
                    catch (Exception ex)
                    {
                        MessageBox.Show($"数量处理发生未知错误: {ex.Message}", "系统错误", MessageBoxButtons.OK, MessageBoxIcon.Error);
                        quantityTextBox.Focus();
                        return;
                    }

                    // 应用增量（支持按个数或按版数 × 布局数）
                    if (incrementTextBox != null && int.TryParse(incrementTextBox.Text, out int increment))
                    {
                        Increment = increment;
                        int effectiveLayoutCount = ResolveSingleFileEffectiveLayoutCount();
                        if (BatchQuantityExtractionService.TryResolveSingleFileIncrementDelta(
                            increment,
                            _isSingleFileIncrementByPlates,
                            GetIsImpositionEnabled(),
                            effectiveLayoutCount,
                            out int actualIncrementDelta) && Quantities != null)
                        {
                            for (int i = 0; i < Quantities.Count; i++)
                            {
                                try
                                {
                                    if (int.TryParse(Quantities[i], out int quantity))
                                    {
                                        Quantities[i] = Math.Max(1, quantity + actualIncrementDelta).ToString();
                                    }
                                }
                                catch (Exception ex)
                                {
                                    MessageBox.Show($"数量增量计算错误 (索引 {i}): {ex.Message}", "计算错误", MessageBoxButtons.OK, MessageBoxIcon.Error);
                                    return;
                                }
                            }
                        }
                    }

                    if (Quantities != null && Quantities.All(q => q != null))
                    {
                        Quantity = string.Join(",", Quantities);
                    }
                    else
                    {
                        Quantity = "1"; // 默认值
                    }
                }
                else
                {
                    // 默认数量为1
                    Quantities = new List<string> { "1" };
                    Quantity = "1";
                }
            }

            // 获取尺寸信息
            if (dimensionsTextBox != null)
            {
                AdjustedDimensions = dimensionsTextBox.Text;
            }

            // 获取出血位信息
            if (bleedDropdown != null && !string.IsNullOrEmpty(bleedDropdown.Text))
            {
                if (double.TryParse(bleedDropdown.Text, out double bleed))
                {
                    SelectedTetBleed = bleed;
                }
            }

            // 保存增量设置与增量模式
            if (!IsApplyToAll && incrementTextBox != null && int.TryParse(incrementTextBox.Text, out int incrementValue))
            {
                Increment = incrementValue;
                try
                {
                    AppSettings.Set("LastIncrementValue", Increment.ToString());
                    AppSettings.SingleFileIncrementByPlates = _isSingleFileIncrementByPlates;
                    AppSettings.Save();
                }
                catch (Exception ex)
                {
                    MessageBox.Show($"保存增量设置失败: {ex.Message}", "保存错误", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
            }

            // 更新FixedField
            UpdateFixedField();
            
            // 保存标识页设置
            if (chkIdentifierPage != null)
            {
                AddIdentifierPage = chkIdentifierPage.Checked;
            }

            // 保存排版控件状态
            SaveImpositionControlStates();

            // 保存排版材料类型
            // 默认情况下如果排版复选框未选中，不需要更新 ImpositionMaterialType
            // 但如果选中了，必须从RadioButton更新
            if (enableImpositionCheckbox != null && enableImpositionCheckbox.Checked)
            {
                if (flatSheetRadioButton != null)
                {
                    ImpositionMaterialType = flatSheetRadioButton.Checked ? "FlatSheet" : "RollMaterial";
                }
            }
            else
            {
                // 如果没有启用排版，可以清空或者保持上次的值，取决于业务需求
                // 这里我们保持空，或者设为默认值
                ImpositionMaterialType = "";
            }
        }

        private System.Windows.Forms.FolderBrowserDialog FolderBrowserDialog()
        {
            return new System.Windows.Forms.FolderBrowserDialog();
        }

        // 更新窗口标题显示文件名
        public void UpdatePageHeaderSubText(string fileName)
        {
            try
            {
                string fileNameWithoutExtension = System.IO.Path.GetFileNameWithoutExtension(fileName);
                UpdateFormTitleWithFileName(fileNameWithoutExtension);
            }
            catch (Exception ex)
            {
                LogHelper.Error("更新窗口标题文件名失败: " + ex.Message, ex);
            }
        }

        // 更新窗体标题显示文件名
        private void UpdateFormTitleWithFileName(string fileName)
        {
            if (this.InvokeRequired)
            {
                this.Invoke(new Action<string>(UpdateFormTitleWithFileName), fileName);
                return;
            }

            try
            {
                // 自绘标题之外同步原生窗口标题，供任务栏与 Alt+Tab 在窗口失焦后识别。
                this.Text = string.IsNullOrEmpty(fileName) ? "材料选择" : $"材料选择 - {fileName}";
                if (fileNameLabel == null)
                {
                    return;
                }

                if (string.IsNullOrEmpty(fileName))
                {
                    fileNameLabel.Text = "材料选择";
                    AutoResizeLabelFont(fileNameLabel);
                    return;
                }

                // 直接显示文件名
                fileNameLabel.Text = fileName;
                AutoResizeLabelFont(fileNameLabel);
            }
            catch (Exception ex)
            {
                LogHelper.Error("更新文件名标签失败: " + ex.Message, ex);
                if (fileNameLabel != null)
                {
                    fileNameLabel.Text = "材料选择";
                    AutoResizeLabelFont(fileNameLabel);
                }
            }
        }



        // 重置窗口标题为默认状态
        public void ResetPageHeaderSubText()
        {
            this.Text = "材料选择";
            if (fileNameLabel != null)
            {
                fileNameLabel.Text = "材料选择";
                AutoResizeLabelFont(fileNameLabel);
            }
        }

        // 窗体拖动事件处理
        private void FileNameLabel_MouseDown(object sender, MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left)
            {
                _isDragging = true;
                _dragStartPoint = e.Location;
            }
        }

        private void FileNameLabel_MouseMove(object sender, MouseEventArgs e)
        {
            if (_isDragging)
            {
                Point currentScreenPos = PointToScreen(e.Location);
                Point newFormPos = new Point(
                    currentScreenPos.X - _dragStartPoint.X,
                    currentScreenPos.Y - _dragStartPoint.Y
                );
                this.Location = newFormPos;
            }
        }

        private void FileNameLabel_MouseUp(object sender, MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left)
            {
                _isDragging = false;
            }
        }

        // 设置当前文件名并更新页面头部显示
        public void SetCurrentFileName(string fileName)
        {
            CurrentFileName = fileName;
            UpdatePageHeaderWithFileName();
        }

        // 更新窗口标题显示文件名
        private void UpdatePageHeaderWithFileName()
        {
            try
            {
                if (!string.IsNullOrEmpty(CurrentFileName))
                {
                    // 移除文件扩展名，只显示文件名主体
                    string fileNameWithoutExtension = System.IO.Path.GetFileNameWithoutExtension(CurrentFileName);

                    // 使用新的窗口标题更新方法
                    UpdateFormTitleWithFileName(fileNameWithoutExtension);
                }
            }
            catch (Exception ex)
            {
                LogHelper.Error("更新窗口标题文件名失败: " + ex.Message, ex);
            }
        }

        // 获取表单数据
        public Dictionary<string, object> GetFormData()
        {
            var formData = new Dictionary<string, object>
            {
                ["Material"] = SelectedMaterial ?? "",
                ["OrderNumber"] = orderNumberTextBox?.Text ?? "",
                ["Quantity"] = quantityTextBox?.Text ?? "",
                ["Increment"] = incrementTextBox?.Text ?? "0",
                ["SerialNumber"] = serialNumberTextBox?.Text ?? "",
                ["ExportPath"] = SelectedExportPath ?? "",
                ["ColorMode"] = ColorMode,
                ["FilmType"] = FilmType,
                ["FixedField"] = FixedField,
                ["Dimensions"] = dimensionsTextBox?.Text ?? "",
                ["Bleed"] = bleedDropdown?.Text ?? "",
                ["OrderNumberMode"] = _currentOrderNumberMode.ToString(),
                ["SelectedOrderRegexName"] = _selectedOrderRegexName,
                ["SelectedOrderRegexPattern"] = _selectedOrderRegexPattern
            };

            return formData;
        }

        private bool IsBatchConfirmation => _isBatchPanelExpanded && _batchItems.Count > 0;

        // 表单验证
        public bool ValidateForm() => ValidateForm(IsBatchConfirmation);

        private bool ValidateForm(bool applyToAll)
        {
            // 材料选择现在是可选的
            // 移除了材料选择的必填验证

            // 验证导出路径
            if (string.IsNullOrEmpty(SelectedExportPath))
            {
                MessageBox.Show("请从左侧菜单选择导出路径", "验证失败", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return false;
            }

            // 验证路径是否存在
            if (!Directory.Exists(SelectedExportPath))
            {
                var result = AntdUiModalRenderer.Show(new ModalRequest(
                    this,
                    "路径验证",
                    $"选择的路径不存在:\n{SelectedExportPath}\n\n是否创建该文件夹？",
                    new[]
                    {
                        new ModalButtonSpec("yes", "是", DialogResult.Yes, AntdUI.TTypeMini.Primary)
                        {
                            IsDefault = true
                        },
                        new ModalButtonSpec("no", "否", DialogResult.No, AntdUI.TTypeMini.Default)
                    })
                {
                    Icon = AntdUI.TType.Warn
                });

                if (result == DialogResult.Yes)
                {
                    try
                    {
                        Directory.CreateDirectory(SelectedExportPath);
                        LogHelper.Debug($"创建导出文件夹: {SelectedExportPath}");
                    }
                    catch (Exception ex)
                    {
                        MessageBox.Show($"创建文件夹失败: {ex.Message}", "错误", MessageBoxButtons.OK, MessageBoxIcon.Error);
                        return false;
                    }
                }
                else
                {
                    return false;
                }
            }

            if (!applyToAll && !ValidateSingleFileQuantity()) return false;

            // 验证出血位选择
            if (bleedDropdown == null || string.IsNullOrEmpty(bleedDropdown.Text))
            {
                MessageBox.Show("请选择出血位", "验证失败", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return false;
            }

            // 验证出血位值是否有效
            if (!double.TryParse(bleedDropdown.Text, out double bleedValue) || bleedValue < 0)
            {
                MessageBox.Show("出血位必须是正数", "验证失败", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return false;
            }

            return true;
        }

        private bool ValidateSingleFileQuantity()
        {
            // 验证数量格式
            string quantityText = quantityTextBox?.Text ?? "";
            if (!string.IsNullOrEmpty(quantityText))
            {
                try
                {
                    // 检查数量格式：允许多个数字用逗号分隔
                    if (!System.Text.RegularExpressions.Regex.IsMatch(quantityText, @"^(\d+\s*,\s*)*\d+$"))
                    {
                        MessageBox.Show("数量输入格式错误，请使用逗号分隔多个数量，例如: 100,99,98", "输入错误", MessageBoxButtons.OK, MessageBoxIcon.Error);
                        quantityTextBox.Focus();
                        return false;
                    }
                }
                catch (ArgumentException regexEx)
                {
                    MessageBox.Show($"数量格式验证正则表达式错误: {regexEx.Message}", "系统错误", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    quantityTextBox.Focus();
                    return false;
                }
            }

            // 验证增量格式
            string incrementText = incrementTextBox?.Text ?? "";
            if (!string.IsNullOrEmpty(incrementText))
            {
                if (!int.TryParse(incrementText, out int increment) || increment < 0)
                {
                    MessageBox.Show("增量必须是正整数", "输入错误", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    incrementTextBox.Focus();
                    return false;
                }

                if (_isSingleFileIncrementByPlates && increment > 0)
                {
                    int effectiveLayoutCount = ResolveSingleFileEffectiveLayoutCount();
                    if (!GetIsImpositionEnabled() || effectiveLayoutCount <= 0)
                    {
                        MessageBox.Show(
                            "当前未启用拼版或暂无有效布局数，无法按版数增量。\n请先开启智能拼版，或点击数量增量右侧的「版」切回按个数增量。",
                            "无法按版数增量",
                            MessageBoxButtons.OK,
                            MessageBoxIcon.Warning);
                        incrementTextBox.Focus();
                        return false;
                    }
                }
            }

            return true;
        }

        // 键盘快捷键支持
        protected override bool ProcessCmdKey(ref System.Windows.Forms.Message msg, Keys keyData)
        {
            // 处理 Enter 键 - 强制触发确认按钮，无论焦点在哪个控件上
            if (keyData == Keys.Enter && ModifierKeys == Keys.None)
            {
                // 确保 confirmButton 可用且可见
                if (confirmButton != null && confirmButton.Enabled && confirmButton.Visible)
                {
                    // 直接调用确认按钮的处理逻辑
                    ConfirmButton_Click(confirmButton, EventArgs.Empty);
                    return true;
                }
            }
            
            if (keyData == Keys.Escape)
            {
                this.DialogResult = DialogResult.Cancel;
                this.Close();
                return true;
            }

            // 保留原有的 Ctrl+Enter 功能
            if (keyData == Keys.Enter && ModifierKeys == Keys.Control)
            {
                if (confirmButton?.Enabled == true) ConfirmButton_Click(confirmButton, EventArgs.Empty);
                return true;
            }

            if (keyData == Keys.F1)
            {
                MessageBox.Show(
                    "材料选择窗体使用说明:\n\n" +
                    "1. 在'材料选择'页面中选择合适的材料\n" +
                    "2. 填写订单信息和工程名称\n" +
                    "3. 从左侧菜单选择导出路径\n" +
                    "4. 在'高级设置'页面中配置工艺参数\n" +
                    "5. 按Ctrl+Enter确认选择\n\n" +
                    "快捷键:\n" +
                    "Esc - 关闭窗口\n" +
                    "Ctrl+Enter - 确认选择",
                    "使用说明",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information);
                return true;
            }

            return base.ProcessCmdKey(ref msg, keyData);
        }

        private void quantityTextBox_Click(object sender, EventArgs e)
        {

        }

        
        private void serialNumberLabel_Click(object sender, EventArgs e)
        {

        }

        /// <summary>
        /// 检查是否有有效的Excel数据
        /// </summary>
        /// <returns>true表示有有效的Excel数据，false表示无数据或数据无效</returns>
        private bool HasValidExcelData()
        {
            try
            {
                // 检查DataTable是否为null
                if (_excelData == null)
                {
                    LogHelper.Debug("Excel数据检查: DataTable为null");
                    return false;
                }

                // 检查是否有行
                if (_excelData.Rows.Count == 0)
                {
                    LogHelper.Debug("Excel数据检查: 没有行数据");
                    return false;
                }

                // 检查是否有列
                if (_excelData.Columns.Count == 0)
                {
                    LogHelper.Debug("Excel数据检查: 没有列数据");
                    return false;
                }

                // 检查是否所有行都是空的
                bool hasAnyNonEmptyRow = false;
                foreach (DataRow row in _excelData.Rows)
                {
                    bool rowHasData = false;
                    foreach (var item in row.ItemArray)
                    {
                        if (item != null && !string.IsNullOrEmpty(item.ToString()?.Trim()))
                        {
                            rowHasData = true;
                            break;
                        }
                    }
                    if (rowHasData)
                    {
                        hasAnyNonEmptyRow = true;
                        break;
                    }
                }

                if (!hasAnyNonEmptyRow)
                {
                    LogHelper.Debug("Excel数据检查: 所有行都是空数据");
                    return false;
                }

                LogHelper.Debug($"Excel数据检查: 有效数据 ({_excelData.Rows.Count}行, {_excelData.Columns.Count}列)");
                return true;
            }
            catch (Exception ex)
            {
                LogHelper.Error($"检查Excel数据有效性时出错: {ex.Message}", ex);
                return false;
            }
        }

        /// <summary>
        /// 自动获取并填充序号到serialNumberTextBox
        /// </summary>
        /// <param name="forceFill">是否强制填充（忽略文本框已有内容的检查）</param>
        private void AutoFillSerialNumber(bool forceFill = false)
        {
            LogHelper.Debug($"AutoFillSerialNumber方法被调用，forceFill={forceFill}");
            try
            {
                // 检查是否真的有有效的Excel数据
                bool hasValidExcelData = HasValidExcelData();
                LogHelper.Debug($"Excel数据有效性检查结果: {hasValidExcelData}");

                // 如果有有效的Excel数据且包含序号列，直接使用Excel中的序号
                if (hasValidExcelData && _serialColumnIndex >= 0 && _excelData?.Columns.Count > _serialColumnIndex)
                {
                    LogHelper.Debug("检测到有效的Excel数据且有序号列，尝试使用Excel序号");
                    
                    // 尝试从当前匹配的行中获取序号
                    if (MatchedRows != null && MatchedRows.Count > 0)
                    {
                        List<string> excelSerialNumbers = new List<string>();
                        foreach (DataRow row in MatchedRows)
                        {
                            if (row[_serialColumnIndex] != DBNull.Value)
                            {
                                string serialValue = row[_serialColumnIndex].ToString().Trim();
                                if (!string.IsNullOrEmpty(serialValue))
                                {
                                    excelSerialNumbers.Add(serialValue);
                                }
                            }
                        }
                        
                        if (excelSerialNumbers.Count > 0)
                        {
                            // 使用Excel中的序号（支持任意字符）
                            string excelSerialNumbersStr = string.Join(",", excelSerialNumbers);
                            if (serialNumberTextBox != null)
                            {
                                serialNumberTextBox.Text = excelSerialNumbersStr;
                                this.SerialNumber = excelSerialNumbersStr;
                                LogHelper.Debug($"使用Excel序号: {excelSerialNumbersStr}");
                            }
                            return;
                        }
                    }
                    
                    // 如果没有匹配的行但有Excel数据，尝试获取Excel中的序号列数据
                    if (string.IsNullOrEmpty(this.SerialNumber) || forceFill)
                    {
                        List<string> allSerialNumbers = new List<string>();
                        foreach (DataRow row in _excelData.Rows)
                        {
                            if (row[_serialColumnIndex] != DBNull.Value)
                            {
                                string serialValue = row[_serialColumnIndex].ToString().Trim();
                                if (!string.IsNullOrEmpty(serialValue))
                                {
                                    allSerialNumbers.Add(serialValue);
                                }
                            }
                        }
                        
                        if (allSerialNumbers.Count > 0)
                        {
                            string excelSerialNumbersStr = string.Join(",", allSerialNumbers);
                            if (serialNumberTextBox != null)
                            {
                                serialNumberTextBox.Text = excelSerialNumbersStr;
                                this.SerialNumber = excelSerialNumbersStr;
                                LogHelper.Debug($"使用Excel所有序号: {excelSerialNumbersStr}");
                            }
                            return;
                        }
                    }
                    
                    LogHelper.Debug("Excel数据中未找到有效的序号值");
                }

                // 只有在没有有效的Excel表格数据时才自动获取dgvFiles的最后一行序号
                if (!hasValidExcelData)
                {
                    // 如果不是强制填充且文本框已经有内容，不自动覆盖
                    if (!forceFill && !string.IsNullOrEmpty(serialNumberTextBox?.Text))
                    {
                        LogHelper.Debug("序号文本框已有内容，不自动填充");
                        return;
                    }

                    // 尝试获取主窗体的dgvFiles数据
                    var mainForm = this.Owner;
                    if (mainForm != null)
                    {
                        // 通过反射或公共接口获取Form1的dgvFiles数据源
                        var dataGridProperty = mainForm.GetType().GetProperty("DataGrid");
                        if (dataGridProperty != null)
                        {
                            var dgvFiles = dataGridProperty.GetValue(mainForm) as DataGridView;
                            if (dgvFiles?.DataSource is System.ComponentModel.BindingList<FileRenameInfo> bindingList && bindingList.Any())
                            {
                                // 查找最后一行有数据行的序号值
                                int maxSerial = 0;
                                foreach (var item in bindingList)
                                {
                                    if (int.TryParse(item.SerialNumber, out int currentSerial))
                                    {
                                        if (currentSerial > maxSerial)
                                        {
                                            maxSerial = currentSerial;
                                        }
                                    }
                                }

                                // 递增1并格式化为两位数
                                string nextSerialNumber = (maxSerial + 1).ToString("D2");

                                // 更新序号文本框
                                if (serialNumberTextBox != null)
                                {
                                    serialNumberTextBox.Text = nextSerialNumber;
                                    this.SerialNumber = nextSerialNumber;
                                    LogHelper.Debug($"自动获取下一序号: {nextSerialNumber} (当前最大序号: {maxSerial})");
                                }
                            }
                            else
                            {
                                // 如果没有数据，默认为01
                                if (serialNumberTextBox != null)
                                {
                                    serialNumberTextBox.Text = "01";
                                    this.SerialNumber = "01";
                                    LogHelper.Debug("dgvFiles无数据，设置默认序号: 01");
                                }
                            }
                        }
                    }
                    else
                    {
                        LogHelper.Debug("无法获取主窗体引用，无法自动获取序号");
                    }
                }
                else
                {
                    LogHelper.Debug("已有Excel导入数据，不自动获取dgvFiles序号");
                }
            }
            catch (Exception ex)
            {
                LogHelper.Error($"自动获取序号时出错: {ex.Message}", ex);
            }
        }

        private void serialNumberTextBox_Click(object sender, EventArgs e)
        {
            AutoFillSerialNumber();
        }

        private void serialNumberTextBox_Enter(object sender, EventArgs e)
        {
            // 当用户进入序号文本框时，如果文本框为空且没有Excel数据，自动填充序号
            AutoFillSerialNumber();
        }

        #region 订单号模式与正则二级选择逻辑

        /// <summary>
        /// 加载已配置的正则表达式字典（若无则加载默认预设）
        /// </summary>
        private void LoadOrderRegexDictionary()
        {
            try
            {
                _orderRegexDict.Clear();
                string rawPatterns = AppSettings.RegexPatterns;
                if (!string.IsNullOrEmpty(rawPatterns))
                {
                    string[] patterns = rawPatterns.Split(new[] { '|' }, StringSplitOptions.RemoveEmptyEntries);
                    foreach (var p in patterns)
                    {
                        var parts = p.Split('=');
                        if (parts.Length == 2 && !string.IsNullOrWhiteSpace(parts[0]) && !_orderRegexDict.ContainsKey(parts[0]))
                        {
                            _orderRegexDict[parts[0]] = parts[1];
                        }
                    }
                }

                // 若无预设正则，提供常用默认规则
                if (_orderRegexDict.Count == 0)
                {
                    _orderRegexDict["订单号_PO数字"] = @"PO\d+";
                    _orderRegexDict["订单号_6位及以上数字"] = @"\d{6,}";
                    _orderRegexDict["订单号_带横杠"] = @"[A-Z0-9]+-[A-Z0-9]+";
                }
            }
            catch (Exception ex)
            {
                LogHelper.Error($"[MaterialSelectFormModern] 加载正则字典失败: {ex.Message}", ex);
            }
        }

        /// <summary>
        /// 构建订单号模式与正则子菜单
        /// </summary>
        public void BuildOrderNumberModeMenu()
        {
            try
            {
                LoadOrderRegexDictionary();
                var regexItems = _orderRegexDict.Select(kvp => new ContextMenuItemSpec("order-regex-" + kvp.Key, kvp.Key)
                {
                    Tag = kvp,
                    Checked = _currentOrderNumberMode == OrderNumberMode.RegexExtraction &&
                        string.Equals(_selectedOrderRegexName, kvp.Key, StringComparison.OrdinalIgnoreCase)
                }).ToArray();

                _orderNumberModeMenuItems = new[]
                {
                    new ContextMenuItemSpec("order-mode-none", "无")
                    {
                        Checked = _currentOrderNumberMode == OrderNumberMode.None
                    },
                    new ContextMenuItemSpec("order-mode-auto-increment", "自动递增")
                    {
                        Checked = _currentOrderNumberMode == OrderNumberMode.AutoIncrement
                    },
                    new ContextMenuItemSpec("order-mode-regex", "正则提取")
                    {
                        Checked = _currentOrderNumberMode == OrderNumberMode.RegexExtraction,
                        Items = regexItems
                    }
                };
            }
            catch (Exception ex)
            {
                LogHelper.Error($"[MaterialSelectFormModern] 构建订单号模式菜单失败: {ex.Message}", ex);
            }
        }

        /// <summary>
        /// 初始化订单号模式按钮与菜单
        /// </summary>
        private void InitializeOrderNumberControls()
        {
            try
            {
                LoadOrderRegexDictionary();
                BuildOrderNumberModeMenu();
                RestoreOrderNumberModeState();
                UpdateOrderNumberControlsLayout();
            }
            catch (Exception ex)
            {
                LogHelper.Error($"[MaterialSelectFormModern] 初始化订单号控件失败: {ex.Message}", ex);
            }
        }

        /// <summary>
        /// 恢复订单号模式与正则配置状态
        /// </summary>
        private void RestoreOrderNumberModeState()
        {
            try
            {
                LoadOrderRegexDictionary();

                string savedMode = AppSettings.GetValue<string>("OrderNumberMode1");
                if (string.IsNullOrEmpty(savedMode))
                {
                    bool legacyAutoInc = AppSettings.GetValue<bool>("AutoIncrementOrderNumber1");
                    savedMode = legacyAutoInc ? "自动递增" : "无";
                }
                else
                {
                    if (savedMode == "True" || savedMode == "AutoIncrement" || savedMode == "1") savedMode = "自动递增";
                    else if (savedMode == "False" || savedMode == "None" || savedMode == "0") savedMode = "无";
                    else if (savedMode == "RegexExtraction" || savedMode == "Regex" || savedMode == "2") savedMode = "正则提取";
                }

                string lastRegexName = AppSettings.GetValue<string>("LastSelectedOrderRegexName");
                if ((string.IsNullOrEmpty(lastRegexName) || !_orderRegexDict.ContainsKey(lastRegexName)) && _orderRegexDict.Count > 0)
                {
                    lastRegexName = _orderRegexDict.Keys.First();
                }

                if (savedMode == "正则提取")
                {
                    _currentOrderNumberMode = OrderNumberMode.RegexExtraction;
                    if (!string.IsNullOrEmpty(lastRegexName) && _orderRegexDict.TryGetValue(lastRegexName, out string pattern))
                    {
                        _selectedOrderRegexName = lastRegexName;
                        _selectedOrderRegexPattern = pattern;
                    }
                    else if (_orderRegexDict.Count > 0)
                    {
                        var first = _orderRegexDict.First();
                        _selectedOrderRegexName = first.Key;
                        _selectedOrderRegexPattern = first.Value;
                    }
                    ApplyRegexOrderExtraction();
                }
                else if (savedMode == "自动递增")
                {
                    _currentOrderNumberMode = OrderNumberMode.AutoIncrement;
                    if (!string.IsNullOrEmpty(lastRegexName) && _orderRegexDict.TryGetValue(lastRegexName, out string pattern))
                    {
                        _selectedOrderRegexName = lastRegexName;
                        _selectedOrderRegexPattern = pattern;
                    }
                    else if (_orderRegexDict.Count > 0)
                    {
                        var first = _orderRegexDict.First();
                        _selectedOrderRegexName = first.Key;
                        _selectedOrderRegexPattern = first.Value;
                    }
                }
                else
                {
                    _currentOrderNumberMode = OrderNumberMode.None;
                    if (!string.IsNullOrEmpty(lastRegexName) && _orderRegexDict.TryGetValue(lastRegexName, out string pattern))
                    {
                        _selectedOrderRegexName = lastRegexName;
                        _selectedOrderRegexPattern = pattern;
                    }
                    else if (_orderRegexDict.Count > 0)
                    {
                        var first = _orderRegexDict.First();
                        _selectedOrderRegexName = first.Key;
                        _selectedOrderRegexPattern = first.Value;
                    }
                }

                UpdateOrderModeButtonDisplay();
            }
            catch (Exception ex)
            {
                LogHelper.Error($"[MaterialSelectFormModern] 恢复订单号模式状态失败: {ex.Message}", ex);
            }
        }

        /// <summary>
        /// 切换订单号模式
        /// </summary>
        public void SelectOrderNumberMode(OrderNumberMode mode)
        {
            _currentOrderNumberMode = mode;

            if (mode == OrderNumberMode.None)
            {
                AppSettings.Set("OrderNumberMode1", "无");
                AppSettings.Set("AutoIncrementOrderNumber1", false);
                UpdateOrderModeButtonDisplay();
                UpdateBatchOrderNumbers();
            }
            else if (mode == OrderNumberMode.AutoIncrement)
            {
                AppSettings.Set("OrderNumberMode1", "自动递增");
                AppSettings.Set("AutoIncrementOrderNumber1", true);
                UpdateOrderModeButtonDisplay();
                UpdateBatchOrderNumbers();
            }
            else if (mode == OrderNumberMode.RegexExtraction)
            {
                if (string.IsNullOrEmpty(_selectedOrderRegexName) || !_orderRegexDict.ContainsKey(_selectedOrderRegexName))
                {
                    if (_orderRegexDict.Count > 0)
                    {
                        var first = _orderRegexDict.First();
                        _selectedOrderRegexName = first.Key;
                        _selectedOrderRegexPattern = first.Value;
                    }
                }
                SelectOrderRegexRule(_selectedOrderRegexName, _selectedOrderRegexPattern);
            }
        }

        /// <summary>
        /// 选择具体正则提取规则
        /// </summary>
        public void SelectOrderRegexRule(string regexName, string pattern)
        {
            _currentOrderNumberMode = OrderNumberMode.RegexExtraction;
            _selectedOrderRegexName = regexName;
            _selectedOrderRegexPattern = pattern;

            AppSettings.Set("OrderNumberMode1", "正则提取");
            AppSettings.Set("AutoIncrementOrderNumber1", false);
            AppSettings.Set("LastSelectedOrderRegexName", regexName);
            AppSettings.Save();

            UpdateOrderModeButtonDisplay();
            ApplyRegexOrderExtraction();
        }

        /// <summary>
        /// 更新订单号模式按钮显示文本及菜单勾选状态
        /// </summary>
        private void UpdateOrderModeButtonDisplay()
        {
            if (btnOrderNumberMode != null)
            {
                switch (_currentOrderNumberMode)
                {
                    case OrderNumberMode.AutoIncrement:
                        btnOrderNumberMode.Text = "自动递增 ▾";
                        break;
                    case OrderNumberMode.RegexExtraction:
                        string regexDisplayName = !string.IsNullOrWhiteSpace(_selectedOrderRegexName)
                            ? _selectedOrderRegexName
                            : "正则提取";
                        btnOrderNumberMode.Text = $"{regexDisplayName} ▾";
                        break;
                    case OrderNumberMode.None:
                    default:
                        btnOrderNumberMode.Text = "无 ▾";
                        break;
                }
            }
            BuildOrderNumberModeMenu();
        }

        /// <summary>
        /// 点击模式选择按钮时弹出上下文子菜单
        /// </summary>
        private void btnOrderNumberMode_Click(object sender, EventArgs e)
        {
            BuildOrderNumberModeMenu();
            AntdUiContextMenuRenderer.Show(new ContextMenuRequest(btnOrderNumberMode, _orderNumberModeMenuItems)
            {
                Location = new Point(0, btnOrderNumberMode.Height)
            }, ExecuteOrderNumberModeMenuItem);
        }

        private void ExecuteOrderNumberModeMenuItem(ContextMenuItemSpec item)
        {
            switch (item.Id)
            {
                case "order-mode-none":
                    SelectOrderNumberMode(OrderNumberMode.None);
                    break;
                case "order-mode-auto-increment":
                    SelectOrderNumberMode(OrderNumberMode.AutoIncrement);
                    break;
                default:
                    if (item.Tag is KeyValuePair<string, string> regexRule)
                    {
                        SelectOrderRegexRule(regexRule.Key, regexRule.Value);
                    }
                    break;
            }
        }

        /// <summary>
        /// 动态调整订单号区域控件布局
        /// </summary>
        private void UpdateOrderNumberControlsLayout()
        {
            try
            {
                int baseTop = 329;
                int labelTop = 333;

                if (orderNumberLabel != null)
                {
                    orderNumberLabel.Text = "订单号:";
                    SetControlBoundsSafe(orderNumberLabel, 150, labelTop, 42, 25);
                }

                if (orderNumberTextBox != null)
                {
                    SetControlBoundsSafe(orderNumberTextBox, 197, baseTop, 98, 32);
                }

                if (btnOrderNumberMode != null)
                {
                    SetControlBoundsSafe(btnOrderNumberMode, 300, baseTop, 82, 32);
                    btnOrderNumberMode.BringToFront();
                }

                UpdateOrderModeButtonDisplay();
            }
            catch (Exception ex)
            {
                LogHelper.Error($"[MaterialSelectFormModern] 更新订单号布局失败: {ex.Message}", ex);
            }
        }
        
        /// <summary>
        /// 使用选定的正则规则提取当前文件及批量列表中的订单号
        /// </summary>
        private void ApplyRegexOrderExtraction()
        {
            try
            {
                if (!string.IsNullOrEmpty(_selectedOrderRegexPattern))
                {
                    // 提取当前文件订单号
                    string extracted = ExtractOrderNumberByRegex(CurrentFileName, _selectedOrderRegexPattern);
                    if (!string.IsNullOrEmpty(extracted))
                    {
                        if (orderNumberTextBox != null)
                        {
                            orderNumberTextBox.Text = extracted;
                        }
                        OrderNumber = extracted;
                    }

                    // 刷新批量列表
                    UpdateBatchOrderNumbers();
                }
            }
            catch (Exception ex)
            {
                LogHelper.Error($"[MaterialSelectFormModern] 应用正则提取失败: {ex.Message}", ex);
            }
        }

        /// <summary>
        /// 正则提取订单号辅助方法（与主界面 ExtractRegexResult 保持一致，以带扩展名的文件名进行匹配）
        /// </summary>
        public static string ExtractOrderNumberByRegex(string fileName, string pattern)
        {
            if (string.IsNullOrWhiteSpace(fileName) || string.IsNullOrWhiteSpace(pattern))
                return "";

            // 统一以包含扩展名的完整文件名作为目标字符串（与主界面完全一致）
            string targetName = Path.GetFileName(fileName);
            try
            {
                var match = Regex.Match(targetName, pattern, RegexOptions.IgnoreCase);
                if (match.Success)
                {
                    if (match.Groups["order"].Success)
                        return match.Groups["order"].Value;
                    if (match.Groups.Count > 1 && match.Groups[1].Success)
                        return match.Groups[1].Value;
                    return match.Value;
                }
            }
            catch (Exception ex)
            {
                LogHelper.Error($"[ExtractOrderNumberByRegex] 正则提取异常: {ex.Message}");
            }
            return "";
        }

        /// <summary>
        /// 订单号递增计算辅助方法
        /// </summary>
        public static string CalculateIncrementalOrderNumber(string baseOrderNumber, int offsetIndex)
        {
            if (string.IsNullOrWhiteSpace(baseOrderNumber) || offsetIndex <= 0)
                return baseOrderNumber ?? "";

            Match match = Regex.Match(baseOrderNumber, @"(.*?)(\d+)$");
            if (match.Success)
            {
                string prefix = match.Groups[1].Value;
                string numberStr = match.Groups[2].Value;
                if (long.TryParse(numberStr, out long number))
                {
                    long newNumber = number + offsetIndex;
                    return prefix + newNumber.ToString().PadLeft(numberStr.Length, '0');
                }
            }

            return $"{baseOrderNumber}_{offsetIndex + 1}";
        }

        /// <summary>
        /// 刷新批量列表中所有文件的预览订单号
        /// </summary>
        private void UpdateBatchOrderNumbers()
        {
            try
            {
                if (_batchItems == null || _batchItems.Count == 0) return;

                string baseOrder = orderNumberTextBox?.Text ?? "";

                for (int i = 0; i < _batchItems.Count; i++)
                {
                    var item = _batchItems[i];
                    item.Index = i + 1;

                    if (_currentOrderNumberMode == OrderNumberMode.RegexExtraction)
                    {
                        if (!string.IsNullOrEmpty(_selectedOrderRegexPattern))
                        {
                            item.OrderNumber = ExtractOrderNumberByRegex(item.FileName, _selectedOrderRegexPattern);
                        }
                    }
                    else if (_currentOrderNumberMode == OrderNumberMode.AutoIncrement)
                    {
                        item.OrderNumber = CalculateIncrementalOrderNumber(baseOrder, i);
                    }
                    else
                    {
                        item.OrderNumber = baseOrder;
                    }
                }

                dgvBatchFiles?.Refresh();
                RefreshAllCardsData();
            }
            catch (Exception ex)
            {
                LogHelper.Error($"[MaterialSelectFormModern] 刷新批量订单号失败: {ex.Message}", ex);
            }
        }

        #endregion

        #region 左侧文件列表面板与批量处理逻辑

        /// <summary>
        /// 初始化左侧待处理文件列表面板
        /// </summary>
        private void InitializeBatchFileListPanel()
        {
            if (pnlFileList != null) return;

            try
            {
                pnlFileList = new System.Windows.Forms.Panel
                {
                    Name = "pnlFileList",
                    Location = new Point(0, 0),
                    Size = new Size(BATCH_PANEL_WIDTH, this.ClientSize.Height),
                    Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left,
                    BackColor = Color.White,
                    Visible = false
                };
                pnlFileList.Paint += (s, e) =>
                {
                    using (var pen = new Pen(Color.FromArgb(212, 219, 228), 1F))
                    {
                        e.Graphics.DrawLine(pen, pnlFileList.Width - 1, 0, pnlFileList.Width - 1, pnlFileList.Height);
                    }
                };

                // 1. 顶部状态标题栏（方案 A：26px 瑞士冷灰顶冠 #eef2f6，底部分割线 #cbd5e1 贯穿，在白底背景下轮廓分明）
                pnlTopBatchHeader = new System.Windows.Forms.Panel
                {
                    Dock = DockStyle.Top,
                    Height = TITLE_BAR_HEIGHT, // 26px，与右侧标题栏高度像素级齐平
                    BackColor = Color.FromArgb(238, 242, 246),
                    Padding = new Padding(10, 0, 10, 0)
                };
                pnlTopBatchHeader.Paint += (s, e) =>
                {
                    using (var pen = new Pen(Color.FromArgb(203, 213, 225), 1F))
                    {
                        e.Graphics.DrawLine(pen, 0, pnlTopBatchHeader.Height - 1, pnlTopBatchHeader.Width, pnlTopBatchHeader.Height - 1);
                    }
                };
                lblBatchTitle = new AntdUI.Label
                {
                    Text = "待处理批次 (0款 · 0组)",
                    Font = new Font("Microsoft YaHei UI", 9F, FontStyle.Bold),
                    ForeColor = Color.FromArgb(15, 23, 42),
                    Dock = DockStyle.Fill
                };
                pnlTopBatchHeader.Controls.Add(lblBatchTitle);


                // 2. 底部操作工具栏（实体白底按钮，高度34px与右侧操作栏水平对齐，纯白平滑过渡）
                pnlBottomToolbar = new System.Windows.Forms.Panel
                {
                    Dock = DockStyle.Bottom,
                    Height = 34,
                    BackColor = Color.White,
                    Padding = new Padding(8, 4, 8, 4)
                };
                btnMoveUp = new AntdUI.Button
                {
                    Text = "▲",
                    Location = new Point(8, 4),
                    Size = new Size(24, 26),
                    Radius = 3,
                    BorderWidth = 1F,
                    Font = new Font("Microsoft YaHei UI", 8F),
                    Type = AntdUI.TTypeMini.Default,
                    Ghost = false,
                    DefaultBack = Color.White,
                    DefaultBorderColor = Color.FromArgb(203, 213, 225),
                    ForeColor = Color.FromArgb(51, 65, 85),
                    WaveSize = 0
                };
                btnMoveUp.Click += BtnMoveUp_Click;
                folderTreeViewToolTip?.SetToolTip(btnMoveUp, "上移选中文件 (Shift+Up)");

                btnMoveDown = new AntdUI.Button
                {
                    Text = "▼",
                    Location = new Point(34, 4),
                    Size = new Size(24, 26),
                    Radius = 3,
                    BorderWidth = 1F,
                    Font = new Font("Microsoft YaHei UI", 8F),
                    Type = AntdUI.TTypeMini.Default,
                    Ghost = false,
                    DefaultBack = Color.White,
                    DefaultBorderColor = Color.FromArgb(203, 213, 225),
                    ForeColor = Color.FromArgb(51, 65, 85),
                    WaveSize = 0
                };
                btnMoveDown.Click += BtnMoveDown_Click;
                folderTreeViewToolTip?.SetToolTip(btnMoveDown, "下移选中文件 (Shift+Down)");

                btnSelectAll = new AntdUI.Button
                {
                    Text = "全选",
                    Location = new Point(62, 4),
                    Size = new Size(38, 26),
                    Radius = 3,
                    BorderWidth = 1F,
                    Font = new Font("Microsoft YaHei UI", 8F),
                    Type = AntdUI.TTypeMini.Default,
                    Ghost = false,
                    DefaultBack = Color.White,
                    DefaultBorderColor = Color.FromArgb(203, 213, 225),
                    ForeColor = Color.FromArgb(51, 65, 85),
                    WaveSize = 0
                };
                btnSelectAll.Click += (s, e) => SelectAllBatchItems(true);
                folderTreeViewToolTip?.SetToolTip(btnSelectAll, "全选左侧所有文件项");

                btnInvertSelect = new AntdUI.Button
                {
                    Text = "反选",
                    Location = new Point(102, 4),
                    Size = new Size(38, 26),
                    Radius = 3,
                    BorderWidth = 1F,
                    Font = new Font("Microsoft YaHei UI", 8F),
                    Type = AntdUI.TTypeMini.Default,
                    Ghost = false,
                    DefaultBack = Color.White,
                    DefaultBorderColor = Color.FromArgb(203, 213, 225),
                    ForeColor = Color.FromArgb(51, 65, 85),
                    WaveSize = 0
                };
                btnInvertSelect.Click += (s, e) => InvertSelectBatchItems();
                folderTreeViewToolTip?.SetToolTip(btnInvertSelect, "反向选择文件项");

                btnNewGroupDirect = new AntdUI.Button
                {
                    Text = "分出新组",
                    Location = new Point(144, 4),
                    Size = new Size(62, 26),
                    Radius = 3,
                    BorderWidth = 1F,
                    Font = new Font("Microsoft YaHei UI", 8F, FontStyle.Bold),
                    Type = AntdUI.TTypeMini.Primary,
                    Ghost = true,
                    DefaultBack = Color.FromArgb(230, 244, 255),
                    DefaultBorderColor = Color.FromArgb(145, 202, 255),
                    ForeColor = Color.FromArgb(14, 114, 236),
                    WaveSize = 0
                };
                btnNewGroupDirect.Click += (s, e) => CreateGroupFromSelectedFiles();
                folderTreeViewToolTip?.SetToolTip(btnNewGroupDirect, "将选中的多款文件切分创建为新工艺组");

                // 方案 B 分裂按钮：左半边按已持久化单位一键提取（无确认弹窗），右半边 ▾ 展开更多数量操作与单位设置
                InitializeBatchQuantityToolbar();

                btnRefreshBatch = new AntdUI.Button
                {
                    Text = "重新解析",
                    Location = new Point(220, 4),
                    Size = new Size(62, 26),
                    Radius = 3,
                    BorderWidth = 1F,
                    Font = new Font("Microsoft YaHei UI", 8F),
                    Type = AntdUI.TTypeMini.Default,
                    Ghost = false,
                    DefaultBack = Color.White,
                    DefaultBorderColor = Color.FromArgb(203, 213, 225),
                    ForeColor = Color.FromArgb(51, 65, 85),
                    WaveSize = 0
                };
                btnRefreshBatch.Click += async (s, e) => await RefreshBatchDataAsync();
                folderTreeViewToolTip?.SetToolTip(btnRefreshBatch, "重新解析所有文件页数与成品尺寸，并重新计算排版布局数");

                btnDeleteBatchRows = new AntdUI.Button
                {
                    Text = "删除行",
                    Location = new Point(384, 4),
                    Size = new Size(56, 26),
                    Radius = 3,
                    BorderWidth = 1F,
                    Font = new Font("Microsoft YaHei UI", 8F, FontStyle.Bold),
                    Type = AntdUI.TTypeMini.Error,
                    Ghost = true,
                    DefaultBack = Color.FromArgb(255, 241, 240),
                    DefaultBorderColor = Color.FromArgb(255, 163, 158),
                    ForeColor = Color.FromArgb(207, 19, 34),
                    WaveSize = 0
                };
                btnDeleteBatchRows.Click += async (s, e) => await CancelSelectedBatchItemsAsync();
                folderTreeViewToolTip?.SetToolTip(btnDeleteBatchRows, "将选中的文件行从列表移除并移入“取消文件”");

                btnCancelAllBatchRows = new AntdUI.Button
                {
                    Name = "btnCancelAllBatchRows",
                    Text = "批量取消",
                    Location = new Point(444, 4),
                    Size = new Size(68, 26),
                    Radius = 3,
                    BorderWidth = 1F,
                    Font = new Font("Microsoft YaHei UI", 8F),
                    Type = AntdUI.TTypeMini.Error,
                    Ghost = true,
                    DefaultBack = Color.FromArgb(255, 241, 240),
                    DefaultBorderColor = Color.FromArgb(255, 163, 158),
                    ForeColor = Color.FromArgb(207, 19, 34),
                    WaveSize = 0
                };
                btnCancelAllBatchRows.Click += async (s, e) => await CancelSelectedBatchItemsAsync(true);
                folderTreeViewToolTip?.SetToolTip(btnCancelAllBatchRows, "取消左侧列表中的全部文件，成功移动到“取消文件”文件夹");

                pnlBottomToolbar.Controls.Add(btnMoveUp);
                pnlBottomToolbar.Controls.Add(btnMoveDown);
                pnlBottomToolbar.Controls.Add(btnSelectAll);
                pnlBottomToolbar.Controls.Add(btnInvertSelect);
                pnlBottomToolbar.Controls.Add(btnNewGroupDirect);
                pnlBottomToolbar.Controls.Add(btnRefreshBatch);
                pnlBottomToolbar.Controls.Add(btnDeleteBatchRows);
                pnlBottomToolbar.Controls.Add(btnCancelAllBatchRows);

                // 3. 最底部一体化状态地基栏（方案 A：高度16px与右侧折叠条像素级贯通，同款冷灰底色 #eef2f6，顶线 #cbd5e1 封底）
                var bottomHelpPanel = new System.Windows.Forms.Panel
                {
                    Dock = DockStyle.Bottom,
                    Height = COLLAPSE_BAR_HEIGHT, // 16px，与右侧折叠栏严格同高
                    BackColor = Color.FromArgb(238, 242, 246),
                    Padding = new Padding(10, 0, 0, 0)
                };
                bottomHelpPanel.Paint += (s, e) =>
                {
                    using (var pen = new Pen(Color.FromArgb(203, 213, 225), 1F))
                    {
                        e.Graphics.DrawLine(pen, 0, 0, bottomHelpPanel.Width, 0);
                    }
                };
                lblBatchHelp = new System.Windows.Forms.Label
                {
                    Text = "💡 点击序号整行选中 · Ctrl/Shift 多选 · 右键快捷操作 · 空格切换页面框",
                    Font = new Font("Microsoft YaHei UI", 8F),
                    ForeColor = Color.FromArgb(100, 116, 139), // 优雅次级灰，与右侧折叠条文字完全一致
                    Dock = DockStyle.Fill,
                    TextAlign = ContentAlignment.MiddleLeft,
                    BackColor = Color.Transparent
                };
                bottomHelpPanel.Controls.Add(lblBatchHelp);

                // 4. 流式卡片组容器（纯白背景，与右侧 V5 工作台一体化无缝融合）
                pnlCardsContainer = new BatchCardsViewport
                {
                    Name = "pnlCardsContainer",
                    Dock = DockStyle.Fill,
                    AutoScroll = true,
                    BackColor = Color.White,
                    Padding = new Padding(0)
                };

                // 表格 DataGridView
                dgvBatchFiles = new System.Windows.Forms.DataGridView
                {
                    Dock = DockStyle.Fill,
                    BackgroundColor = Color.White,
                    BorderStyle = BorderStyle.None,
                    RowHeadersVisible = false,
                    AllowUserToAddRows = false,
                    AllowUserToDeleteRows = false,
                    AllowUserToResizeRows = false,
                    ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing,
                    ColumnHeadersHeight = 26,
                    AutoGenerateColumns = false,
                    SelectionMode = DataGridViewSelectionMode.CellSelect,
                    MultiSelect = true,
                    Font = new Font("Microsoft YaHei UI", 9F),
                    RowTemplate = { Height = 28 }
                };

                var colIndex = new DataGridViewTextBoxColumn
                {
                    DataPropertyName = nameof(BatchFileItem.SerialNumber),
                    HeaderText = "#",
                    Width = 28,
                    ReadOnly = true,
                    DefaultCellStyle = new DataGridViewCellStyle { Alignment = DataGridViewContentAlignment.MiddleCenter }
                };
                var colFileName = new DataGridViewTextBoxColumn
                {
                    DataPropertyName = "FileName",
                    HeaderText = "文件名",
                    Width = 200,
                    ReadOnly = true,
                    AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill
                };
                var colOrder = new DataGridViewTextBoxColumn
                {
                    DataPropertyName = "OrderNumber",
                    HeaderText = "订单",
                    Width = 46,
                    ReadOnly = true
                };
                var colQty = new DataGridViewTextBoxColumn
                {
                    DataPropertyName = "Quantity",
                    HeaderText = "数量",
                    Width = 46,
                    ReadOnly = false
                };
                var colPageCount = CreatePageCountColumn(36);

                dgvBatchFiles.Columns.Add(colIndex);
                dgvBatchFiles.Columns.Add(colFileName);
                dgvBatchFiles.Columns.Add(colOrder);
                dgvBatchFiles.Columns.Add(colQty);
                dgvBatchFiles.Columns.Add(colPageCount);

                dgvBatchFiles.DataSource = _batchItems;
                dgvBatchFiles.AllowDrop = true;
                dgvBatchFiles.KeyDown += DgvBatchFiles_KeyDown;
                dgvBatchFiles.MouseDown += DgvBatchFiles_MouseDown;
                dgvBatchFiles.MouseMove += DgvBatchFiles_MouseMove;
                dgvBatchFiles.DragOver += DgvBatchFiles_DragOver;
                dgvBatchFiles.DragDrop += DgvBatchFiles_DragDrop;
                dgvBatchFiles.CellMouseDown += DgvBatchFiles_CellMouseDown;
                dgvBatchFiles.CellClick += DgvBatchFiles_CellClick;
                dgvBatchFiles.CellFormatting += DgvBatchFiles_CellFormatting;
                dgvBatchFiles.ColumnHeaderMouseClick += DgvBatchFiles_ColumnHeaderMouseClick;
                dgvBatchFiles.DataError += (s, e) =>
                {
                    e.Cancel = true;
                    e.ThrowException = false;
                };

                dgvBatchFiles.Visible = false;

                InitializeBatchMetadataProgress();
                pnlFileList.Controls.Add(_batchProgressPanel);
                pnlFileList.Controls.Add(pnlCardsContainer);
                pnlFileList.Controls.Add(pnlTopBatchHeader);
                pnlFileList.Controls.Add(_batchQuantityToolbar);
                pnlFileList.Controls.Add(pnlBottomToolbar);
                pnlFileList.Controls.Add(bottomHelpPanel);
                pnlFileList.Controls.Add(dgvBatchFiles);

                try
                {
                    typeof(Control).GetProperty("DoubleBuffered", BindingFlags.NonPublic | BindingFlags.Instance)
                        ?.SetValue(pnlCardsContainer, true, null);
                    typeof(Control).GetProperty("DoubleBuffered", BindingFlags.NonPublic | BindingFlags.Instance)
                        ?.SetValue(pnlFileList, true, null);
                }
                catch { }

                this.Controls.Add(pnlFileList);
                pnlFileList.BringToFront();

                // 初始若无待处理文件，填充当前单个文件
                EnsureCurrentFileInBatchList();
            }
            catch (Exception ex)
            {
                LogHelper.Error($"[MaterialSelectFormModern] 初始化批量列表面板失败: {ex.Message}", ex);
            }
        }

        /// <summary>
        /// 在左侧内容区显示加载进度，统一替代原转圈提示。
        /// </summary>
        public void ShowBatchLoading(string text = null)
        {
            if (this.IsDisposed) return;
            if (this.InvokeRequired)
            {
                this.BeginInvoke(new Action<string>(ShowBatchLoading), text);
                return;
            }

            _isBatchLoading = true;
            _batchLoadingText = string.IsNullOrWhiteSpace(text) ? "正在加载工单文件..." : text;
            UpdateBatchMetadataProgress();
        }

        /// <summary>
        /// 操作结束且无待解析文件时，立即隐藏进度并恢复卡片视图。
        /// </summary>
        public void HideBatchLoading()
        {
            if (this.IsDisposed) return;
            if (this.InvokeRequired)
            {
                this.BeginInvoke(new Action(HideBatchLoading));
                return;
            }

            _isBatchLoading = false;
            UpdateBatchMetadataProgress();
        }

        /// <summary>
        /// 刷新左侧面板顶部标题摘要（如：待处理 (14款 · 2组)）
        /// </summary>
        public void RefreshGroupSummaryHeader()
        {
            try
            {
                int totalFiles = _processGroups?.Sum(g => g.Items?.Count ?? 0) ?? 0;
                int groupsCount = _processGroups?.Count ?? 0;
                if (lblBatchTitle != null)
                {
                    lblBatchTitle.Text = $"待处理 ({totalFiles}款 · {groupsCount}组)";
                }
                UpdateBatchMetadataProgress();
                RefreshBatchQuantityToolbar();
            }
            catch { }
        }

        /// <summary>
        /// 刷新所有卡片内表格与组头数据显示
        /// </summary>
        public void RefreshAllCardsData()
        {
            try
            {
                if (pnlCardsContainer == null) return;
                foreach (Control c in pnlCardsContainer.Controls)
                {
                    if (c is System.Windows.Forms.Panel card)
                    {
                        foreach (Control sub in card.Controls)
                        {
                            if (sub is DataGridView dgv)
                            {
                                dgv.Refresh();
                            }
                            else if (sub is BatchGroupHeaderCard header)
                            {
                                header.UpdateCardStyle();
                                header.Invalidate();
                            }
                        }
                    }
                }
                RefreshGroupSummaryHeader();
            }
            catch { }
        }

        /// <summary>
        /// 确保当前文件及同批待处理文件在批量列表中
        /// </summary>
        private void EnsureCurrentFileInBatchList()
        {
            try
            {
                if (_batchItems.Count == 0 && !string.IsNullOrEmpty(CurrentFileName))
                {
                    ExcelMatchData excelMatch = MatchExcelDataForFile(Path.GetFileName(CurrentFileName));
                    string itemDimensions = ResolveFileDimensions(CurrentFileName, Path.GetFileName(CurrentFileName), out double rw, out double rh, readPdf: false);
                    _batchItems.Add(new BatchFileItem
                    {
                        Index = 1,
                        FilePath = CurrentFileName,
                        FileName = Path.GetFileName(CurrentFileName),
                        PageCount = null,
                        OrderNumber = orderNumberTextBox?.Text ?? "",
                        Quantity = !string.IsNullOrEmpty(quantityTextBox?.Text) ? quantityTextBox.Text : "1",
                        SerialNumber = SerialNumber ?? "1",
                        IsExcelMatched = excelMatch.HasMatch,
                        ExcelRowIndex = excelMatch.RowIndex,
                        Dimensions = itemDimensions,
                        RawPdfWidth = rw,
                        RawPdfHeight = rh,
                        Shape = SelectedShape.ToString()
                    });
                    ScheduleMissingBatchPageCounts();
                }
            }
            catch (Exception ex)
            {
                LogHelper.Error($"[MaterialSelectFormModern] 确保当前文件在批量列表失败: {ex.Message}", ex);
            }
        }

        /// <summary>
        /// 设置待处理文件列表
        /// </summary>
        public void SetPendingFiles(IEnumerable<string> filePaths)
        {
            try
            {
                if (filePaths == null) return;
                var rawList = filePaths.Where(f => !string.IsNullOrWhiteSpace(f)).ToList();
                if (rawList.Count == 0) return;

                var list = new List<string>();
                if (!string.IsNullOrEmpty(CurrentFileName) && rawList.Contains(CurrentFileName, StringComparer.OrdinalIgnoreCase))
                {
                    list.Add(CurrentFileName);
                }
                foreach (var f in rawList)
                {
                    if (!list.Contains(f, StringComparer.OrdinalIgnoreCase))
                    {
                        list.Add(f);
                    }
                }
                if (list.Count == 0)
                {
                    list = rawList;
                }

                if (list.Count > 1 && this.Visible && _isBatchPanelExpanded)
                {
                    ShowBatchLoading($"正在加载并排版工单文件 (共 {list.Count} 款)...");
                    pnlFileList?.Update();
                }

                _batchItems.Clear();
                _batchMetadataProgress.Clear();
                CaptureBatchMonitorDirectory(list);
                int startSerial = 1;
                if (!int.TryParse(SerialNumber, out startSerial) || startSerial < 1)
                {
                    startSerial = 1;
                }

                for (int i = 0; i < list.Count; i++)
                {
                    string filePath = list[i];
                    string fileName = Path.GetFileName(filePath);
                    string itemDimensions = ResolveFileDimensions(filePath, fileName, out double rw, out double rh, readPdf: false);
                    var excelMatches = MatchAllExcelDataForFile(fileName);
                    if (excelMatches.Count == 0)
                    {
                        excelMatches.Add(new ExcelMatchData());
                    }

                    foreach (var excelMatch in excelMatches)
                    {
                        _batchItems.Add(new BatchFileItem
                        {
                            Index = _batchItems.Count + 1,
                            FilePath = filePath,
                            FileName = fileName,
                            PageCount = null,
                            Quantity = string.IsNullOrEmpty(excelMatch.Quantity) ? "1" : excelMatch.Quantity,
                            SerialNumber = !string.IsNullOrWhiteSpace(excelMatch.SerialNumber)
                                ? excelMatch.SerialNumber
                                : (startSerial + i).ToString(),
                            IsExcelMatched = excelMatch.HasMatch,
                            ExcelRowIndex = excelMatch.RowIndex,
                            Dimensions = itemDimensions,
                            RawPdfWidth = rw,
                            RawPdfHeight = rh,
                            Shape = SelectedShape.ToString()
                        });
                    }
                }

                UpdateBatchOrderNumbers();
                RebuildProcessGroups();
                RefreshGroupSummaryHeader();
                RenderGroupCards();
                dgvBatchFiles?.Refresh();
                _activeBatchPageBoxItem = null;
                ScheduleMissingBatchPageCounts();
                if (Visible) _ = LoadBatchPageBoxChoicesAsync(_batchItems.ToList());
            }
            catch (Exception ex)
            {
                LogHelper.Error($"[MaterialSelectFormModern] 设置待处理文件列表失败: {ex.Message}", ex);
            }
            finally
            {
                HideBatchLoading();
            }
        }

        public void SetPendingFiles(IEnumerable<FileRenameInfo> fileInfos)
        {
            if (fileInfos == null) return;
            var paths = fileInfos.Select(f => f.FullPath).ToList();
            SetPendingFiles(paths);
        }

        /// <summary>
        /// 动态向待处理列表追加单个文件（线程安全）
        /// </summary>
        public void AppendPendingFile(string filePath)
        {
            if (string.IsNullOrWhiteSpace(filePath)) return;
            AppendPendingFiles(new[] { filePath });
        }

        /// <summary>
        /// 动态向待处理列表批量追加文件（线程安全，支持多文件加载动画与防闪烁）
        /// </summary>
        public void AppendPendingFiles(IEnumerable<string> filePaths)
        {
            if (filePaths == null) return;

            if (this.InvokeRequired)
            {
                this.BeginInvoke((Action)(() => AppendPendingFiles(filePaths)));
                return;
            }

            try
            {
                var incoming = filePaths.Where(f => !string.IsNullOrWhiteSpace(f) &&
                    !_batchItems.Any(item => string.Equals(item.FilePath, f, StringComparison.OrdinalIgnoreCase))).ToList();
                if (incoming.Count == 0) return;

                if (incoming.Count > 1 && _isBatchPanelExpanded)
                {
                    ShowBatchLoading($"正在导入并排版工单文件 (共 {incoming.Count} 款)...");
                    pnlFileList?.Update();
                }

                int startSerial = 1;
                if (!int.TryParse(SerialNumber, out startSerial) || startSerial < 1)
                {
                    startSerial = 1;
                }

                bool addedAny = false;
                var addedItems = new List<BatchFileItem>();
                if (string.IsNullOrWhiteSpace(_batchMonitorDirectory))
                {
                    CaptureBatchMonitorDirectory(filePaths);
                }

                int currentFileCount = _batchItems.Select(x => x.FilePath).Distinct(StringComparer.OrdinalIgnoreCase).Count();

                foreach (var filePath in incoming)
                {
                    string fileName = Path.GetFileName(filePath);
                    var excelMatches = MatchAllExcelDataForFile(fileName);
                    if (excelMatches.Count == 0)
                    {
                        excelMatches.Add(new ExcelMatchData());
                    }

                    string itemDimensions = ResolveFileDimensions(filePath, fileName, out double rw, out double rh, readPdf: false);
                    string fallbackSerialNumber = (startSerial + currentFileCount + addedItems.Count).ToString();
                    foreach (var excelMatch in excelMatches)
                    {
                        var item = new BatchFileItem
                        {
                            Index = _batchItems.Count + 1,
                            FilePath = filePath,
                            FileName = fileName,
                            PageCount = null,
                            Quantity = string.IsNullOrEmpty(excelMatch.Quantity) ? "1" : excelMatch.Quantity,
                            SerialNumber = !string.IsNullOrWhiteSpace(excelMatch.SerialNumber)
                                ? excelMatch.SerialNumber
                                : fallbackSerialNumber,
                            IsExcelMatched = excelMatch.HasMatch,
                            ExcelRowIndex = excelMatch.RowIndex,
                            Dimensions = itemDimensions,
                            RawPdfWidth = rw,
                            RawPdfHeight = rh,
                            Shape = SelectedShape.ToString()
                        };

                        _batchItems.Add(item);
                        addedItems.Add(item);
                    }
                    addedAny = true;
                }

                if (addedAny)
                {
                    UpdateBatchOrderNumbers();
                    AddPendingItemsToLinkedGroup(addedItems);
                    RefreshGroupSummaryHeader();
                    RenderGroupCards();
                    dgvBatchFiles?.Refresh();
                    ScheduleMissingBatchPageCounts();
                    _ = LoadBatchPageBoxChoicesAsync(addedItems);
                }
            }
            catch (Exception ex)
            {
                LogHelper.Error($"[MaterialSelectFormModern] 动态追加待处理文件失败: {ex.Message}", ex);
            }
            finally
            {
                HideBatchLoading();
            }
        }

        internal static DataGridViewTextBoxColumn CreatePageCountColumn(int width)
        {
            return new DataGridViewTextBoxColumn
            {
                DataPropertyName = nameof(BatchFileItem.PageCount),
                HeaderText = "页数",
                Width = width,
                ReadOnly = true,
                DefaultCellStyle = new DataGridViewCellStyle
                {
                    Alignment = DataGridViewContentAlignment.MiddleCenter,
                    NullValue = string.Empty
                }
            };
        }

        internal static int? ResolveActualPageCount(string filePath)
        {
            return WindowsFormsApp3.Controls.PdfiumPdfPreviewControl.GetPdfPageCount(filePath);
        }

        private void DgvBatchFiles_CellClick(object sender, DataGridViewCellEventArgs e)
        {
            if (e.RowIndex >= 0 && e.RowIndex < _batchItems.Count)
            {
                QueueBatchFilePreview(_batchItems[e.RowIndex]?.FilePath);
            }
        }

        private void QueueBatchFilePreview(string filePath)
        {
            if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath) ||
                !Path.GetExtension(filePath).Equals(".pdf", StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            _requestedBatchPreviewPath = filePath;
            _pendingPdfToLoad = filePath;

            // 选择左侧文件仅更新待预览文件；预览由用户手动展开，不能因选中行自动打开。
            if (!ShouldLoadSelectedBatchPreview(_isPreviewExpanded))
            {
                return;
            }

            if (_batchPreviewDebounceTimer == null)
            {
                _batchPreviewDebounceTimer = new System.Windows.Forms.Timer { Interval = 150 };
                _batchPreviewDebounceTimer.Tick += BatchPreviewDebounceTimer_Tick;
            }

            _batchPreviewDebounceTimer.Stop();
            if (!_isBatchPreviewLoading)
            {
                _batchPreviewDebounceTimer.Start();
            }
        }

        internal static bool ShouldLoadSelectedBatchPreview(bool isPreviewExpanded)
        {
            return isPreviewExpanded;
        }

        private async void BatchPreviewDebounceTimer_Tick(object sender, EventArgs e)
        {
            _batchPreviewDebounceTimer?.Stop();
            if (_isBatchPreviewLoading || string.IsNullOrWhiteSpace(_requestedBatchPreviewPath))
            {
                return;
            }

            var loadingPath = _requestedBatchPreviewPath;
            _isBatchPreviewLoading = true;
            try
            {
                await LoadPdfPreviewAsync(loadingPath);
                if (string.Equals(_pendingPdfToLoad, loadingPath, StringComparison.OrdinalIgnoreCase))
                {
                    _pendingPdfToLoad = null;
                }
            }
            finally
            {
                _isBatchPreviewLoading = false;
                if (!string.Equals(_requestedBatchPreviewPath, loadingPath, StringComparison.OrdinalIgnoreCase) &&
                    !IsDisposed)
                {
                    _batchPreviewDebounceTimer?.Start();
                }
            }
        }

        /// <summary>
        /// 按文件名匹配 Excel 行，并同时返回数量与序号，避免批量列表丢失匹配行的序号。
        /// </summary>
        private ExcelMatchData MatchExcelDataForFile(string fileName)
        {
            return MatchAllExcelDataForFile(fileName).FirstOrDefault() ?? new ExcelMatchData();
        }

        private List<ExcelMatchData> MatchAllExcelDataForFile(string fileName)
        {
            return ResolveAllExcelMatchData(
                _excelData,
                _searchColumnIndex,
                _returnColumnIndex,
                _serialColumnIndex,
                fileName);
        }

        internal static ExcelMatchData ResolveExcelMatchData(
            DataTable excelData,
            int searchColumnIndex,
            int returnColumnIndex,
            int serialColumnIndex,
            string fileName)
        {
            return ResolveAllExcelMatchData(
                excelData,
                searchColumnIndex,
                returnColumnIndex,
                serialColumnIndex,
                fileName).FirstOrDefault() ?? new ExcelMatchData();
        }

        internal static List<ExcelMatchData> ResolveAllExcelMatchData(
            DataTable excelData,
            int searchColumnIndex,
            int returnColumnIndex,
            int serialColumnIndex,
            string fileName)
        {
            var results = new List<ExcelMatchData>();
            if (string.IsNullOrWhiteSpace(fileName)) return results;

            // 仅保留 Excel 表格数据匹配；未匹配到的文件统一独立保持默认值 "1"（文件名提取迁移至右键菜单由用户主动调用）
            if (excelData != null &&
                searchColumnIndex >= 0 && searchColumnIndex < excelData.Columns.Count &&
                returnColumnIndex >= 0 && returnColumnIndex < excelData.Columns.Count)
            {
                string pureName = Path.GetFileNameWithoutExtension(fileName);
                foreach (DataRow row in excelData.Rows)
                {
                    string searchVal = row[searchColumnIndex]?.ToString() ?? "";
                    if (!string.IsNullOrEmpty(searchVal) && pureName.IndexOf(searchVal, StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        var result = new ExcelMatchData
                        {
                            RowIndex = excelData.Rows.IndexOf(row),
                            Quantity = row[returnColumnIndex]?.ToString() ?? ""
                        };
                        if (serialColumnIndex >= 0 && serialColumnIndex < excelData.Columns.Count)
                        {
                            result.SerialNumber = row[serialColumnIndex]?.ToString()?.Trim() ?? "";
                        }
                        results.Add(result);
                    }
                }
            }

            return results;
        }

        private bool IsExcelMatchingActive =>
            _excelData != null &&
            _searchColumnIndex >= 0 && _searchColumnIndex < _excelData.Columns.Count &&
            _returnColumnIndex >= 0 && _returnColumnIndex < _excelData.Columns.Count;

        private void CaptureBatchMonitorDirectory(IEnumerable<string> filePaths)
        {
            var directories = (filePaths ?? Enumerable.Empty<string>())
                .Where(path => !string.IsNullOrWhiteSpace(path))
                .Select(path => Path.GetDirectoryName(Path.GetFullPath(path)))
                .Where(path => !string.IsNullOrWhiteSpace(path))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            _batchMonitorDirectory = directories.Count == 1 ? directories[0] : null;
        }

        private void DgvBatchFiles_CellFormatting(object sender, DataGridViewCellFormattingEventArgs e)
        {
            if (e.RowIndex < 0 || e.RowIndex >= _batchItems.Count) return;
            ApplyBatchMatchStatusStyle(dgvBatchFiles, e, _batchItems[e.RowIndex]);
        }

        private void DgvBatchFiles_ColumnHeaderMouseClick(object sender, DataGridViewCellMouseEventArgs e)
        {
            if (e.ColumnIndex < 0 || e.ColumnIndex >= dgvBatchFiles.Columns.Count) return;
            string propertyName = dgvBatchFiles.Columns[e.ColumnIndex].DataPropertyName;
            SortBatchFilesByProperty(propertyName, GetNextBatchSortDirection(propertyName));
        }

        private async Task CancelSelectedBatchItemsAsync(bool cancelAll = false)
        {
            if (_isCancellingBatchItems) return;
            _isCancellingBatchItems = true;
            if (btnDeleteBatchRows != null) btnDeleteBatchRows.Enabled = false;
            if (btnCancelAllBatchRows != null) btnCancelAllBatchRows.Enabled = false;
            try
            {
                List<BatchFileItem> selectedItems = cancelAll ? _batchItems.ToList() : GetSelectedBatchItems();
                if (selectedItems.Count == 0)
                {
                    AntdUI.Message.warn(this.FindForm(), cancelAll ? "当前没有待取消的文件" : "请先选择要删除的文件行", autoClose: 3);
                    return;
                }

                if (string.IsNullOrWhiteSpace(_batchMonitorDirectory))
                {
                    AntdUI.Message.warn(this.FindForm(), "无法确定唯一的监控目录，未执行取消", autoClose: 4);
                    return;
                }

                // 同一物理文件可对应多行 Excel，只移动一次。
                var selectedPaths = selectedItems.Select(item => item.FilePath)
                    .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
                DialogResult confirmation = AntdUiModalRenderer.Show(new ModalRequest(
                    this,
                    "取消处理文件",
                    $"确定取消{(cancelAll ? "全部" : "选中的")} {selectedPaths.Count} 个文件吗？\n文件将移动到监控目录下的“{CancelledFileService.CancelledFolderName}”文件夹。",
                    new[]
                    {
                        new ModalButtonSpec("move", "取消并移动", DialogResult.Yes, AntdUI.TTypeMini.Error)
                        {
                            IsDefault = true
                        },
                        new ModalButtonSpec("cancel", "取消", DialogResult.Cancel, AntdUI.TTypeMini.Default)
                        {
                            IsCancel = true
                        }
                    })
                {
                    Icon = AntdUI.TType.Warn
                });
                if (confirmation != DialogResult.Yes) return;

                _realPdfPreviewControl?.ClosePdf();
                var service = new CancelledFileService();
                List<CancelledFileMoveResult> moveResults = await Task.Run(() => selectedPaths
                    .Select(path => service.MoveToCancelledFolder(path, _batchMonitorDirectory))
                    .ToList());

                var movedPaths = new HashSet<string>(
                    moveResults.Where(result => result.Success).Select(result => result.SourcePath),
                    StringComparer.OrdinalIgnoreCase);

                // 关键防御：在从数据源移除行前，强制清空所有表格当前单元格与选择状态，
                // 彻底阻止 CurrencyManager 将 Position 停留在已删除的末尾索引上并引发 IndexOutOfRangeException
                if (dgvBatchFiles != null)
                {
                    dgvBatchFiles.CurrentCell = null;
                    dgvBatchFiles.ClearSelection();
                }
                if (pnlCardsContainer != null)
                {
                    foreach (Control card in pnlCardsContainer.Controls)
                    {
                        if (card is System.Windows.Forms.Panel pnl)
                        {
                            var grid = pnl.Controls.OfType<DataGridView>().FirstOrDefault();
                            if (grid != null)
                            {
                                grid.CurrentCell = null;
                                grid.ClearSelection();
                            }
                        }
                    }
                }

                BatchFileItemCollectionService.RemoveByPaths(_batchItems, _processGroups, movedPaths);
                foreach (var path in movedPaths)
                {
                    _batchPageBoxInspections.Remove(path);
                    _pendingBatchArrivals.Remove(path);
                }
                _pendingBatchArrivalOrder.RemoveAll(movedPaths.Contains);
                if (movedPaths.Count > 0) BatchFilesCancelled?.Invoke(movedPaths);

                UpdateBatchOrderNumbers();
                ReorderExistingGroupItems();
                RefreshGroupSummaryHeader();
                RenderGroupCards();
                dgvBatchFiles?.Refresh();

                foreach (CancelledFileMoveResult failedResult in moveResults.Where(result => !result.Success))
                {
                    LogHelper.Warn($"[取消处理] 文件移动失败: {failedResult.SourcePath}, 原因: {failedResult.ErrorMessage}");
                }

                int failedCount = moveResults.Count(result => !result.Success);
                if (failedCount > 0)
                {
                    AntdUI.Message.warn(this.FindForm(), $"已取消 {movedPaths.Count} 个文件，另有 {failedCount} 个移动失败并保留在列表中", autoClose: 5);
                }
                else if (_batchItems.Count == 0)
                {
                    // 全部取消后结束本次选择，避免宿主继续处理已移走的文件。
                    this.DialogResult = DialogResult.Cancel;
                    this.Close();
                }
                else if (_batchItems.Count > 0)
                {
                    QueueBatchFilePreview(_batchItems[0].FilePath);
                }
            }
            catch (Exception ex)
            {
                LogHelper.Error($"[取消处理] 删除行失败: {ex.Message}", ex);
                AntdUI.Message.warn(this.FindForm(), "取消处理失败，文件已保留，请查看日志", autoClose: 5);
            }
            finally
            {
                _isCancellingBatchItems = false;
                if (btnDeleteBatchRows != null && !btnDeleteBatchRows.IsDisposed) btnDeleteBatchRows.Enabled = true;
                if (btnCancelAllBatchRows != null && !btnCancelAllBatchRows.IsDisposed) btnCancelAllBatchRows.Enabled = true;
            }
        }

        /// <summary>
        /// 重新读取当前列表所有文件的页数、成品尺寸与 Excel 匹配，并重新计算排版布局数
        /// </summary>
        private async Task RefreshBatchDataAsync()
        {
            if (this.IsDisposed || _batchItems == null || _batchItems.Count == 0)
            {
                AntdUI.Message.info(this.FindForm(), "当前待处理列表为空，无需刷新");
                return;
            }

            ShowBatchLoading($"正在重新扫描并刷新工单数据 (共 {_batchItems.Count} 款)...");

            try
            {
                var snapshot = _batchItems.ToList();
                int startSerial = 1;
                if (!int.TryParse(SerialNumber, out startSerial) || startSerial < 1)
                {
                    startSerial = 1;
                }

                await Task.Run(() =>
                {
                    for (int i = 0; i < snapshot.Count; i++)
                    {
                        var item = snapshot[i];
                        if (string.IsNullOrWhiteSpace(item.FilePath) || !File.Exists(item.FilePath)) continue;

                        // 1. 重新读取实际页数（补全延迟写入或初次读取失败的情况）
                        int? pageCount = ResolveActualPageCount(item.FilePath);
                        if (pageCount.HasValue && pageCount.Value > 0)
                        {
                            item.PageCount = pageCount.Value;
                        }

                        // 2. 重新提取尺寸
                        string dims = ResolveFileDimensions(item.FilePath, item.FileName, out double rw, out double rh);
                        if (!string.IsNullOrWhiteSpace(dims))
                        {
                            item.Dimensions = dims;
                            item.RawPdfWidth = rw;
                            item.RawPdfHeight = rh;
                        }

                        // 3. 若 Excel 尚未匹配成功，重新尝试匹配
                        if (!item.IsExcelMatched)
                        {
                            var matches = MatchAllExcelDataForFile(item.FileName);
                            if (matches.Count > 0 && matches[0].HasMatch)
                            {
                                item.IsExcelMatched = true;
                                item.ExcelRowIndex = matches[0].RowIndex;
                                if (!string.IsNullOrEmpty(matches[0].Quantity))
                                {
                                    item.Quantity = matches[0].Quantity;
                                }
                                if (!string.IsNullOrEmpty(matches[0].SerialNumber))
                                {
                                    item.SerialNumber = matches[0].SerialNumber;
                                }
                            }
                        }
                    }
                });

                if (this.IsDisposed) return;
                await LoadBatchPageBoxChoicesAsync(snapshot, refresh: true);
                if (this.IsDisposed) return;

                // 4. 重新计算大版开料版数与行列分布
                UpdateBatchOrderNumbers();
                RefreshGroupSummaryHeader();
                RenderGroupCards();
                dgvBatchFiles?.Refresh();

                // 触发一次批量排版计算更新
                UpdateBatchLayoutColumns();

                AntdUI.Message.success(this.FindForm(), $"工单数据已刷新完毕（共 {snapshot.Count} 款）", autoClose: 3);
            }
            catch (Exception ex)
            {
                LogHelper.Error($"[RefreshBatchDataAsync] 刷新批量列表数据失败: {ex.Message}", ex);
                AntdUI.Message.error(this.FindForm(), "刷新数据失败: " + ex.Message, autoClose: 4);
            }
            finally
            {
                HideBatchLoading();
            }
        }

        /// <summary>
        /// 展开或折叠左侧文件列表面板
        /// </summary>
        public void ToggleBatchFileListPanel(bool expand)
        {
            bool redrawSuspended = false;
            try
            {
                if (expand == _isBatchPanelExpanded) return;

                if (pnlFileList == null)
                {
                    InitializeBatchFileListPanel();
                }

                if (Visible && IsHandleCreated)
                {
                    SendMessage(Handle, WM_SETREDRAW, IntPtr.Zero, IntPtr.Zero);
                    redrawSuspended = true;
                }
                SuspendLayout();
                pnlFileList?.SuspendLayout();
                pnlRightStation?.SuspendLayout();

                _isBatchPanelExpanded = expand;
                pnlFileList.Visible = expand;
                int contentHeight = CalculateStationContentHeight();
                int targetHeight = TITLE_BAR_HEIGHT + contentHeight + COLLAPSE_BAR_HEIGHT +
                    (_isPreviewExpanded ? MAX_PREVIEW_HEIGHT : 0);
                int targetWidth = expand ? WORKBENCH_WIDTH : STATION_WIDTH;
                int targetLeft;

                if (expand)
                {
                    EnsureCurrentFileInBatchList();
                    UpdateBatchOrderNumbers();
                    if (_processGroups.Count == 0)
                    {
                        RebuildProcessGroups();
                    }
                    RefreshGroupSummaryHeader();
                    RenderGroupCards();

                    _singleStationWindowLeft = this.Left;
                    targetLeft = Math.Max(0, this.Left - BATCH_PANEL_WIDTH);
                    pnlFileList.SetBounds(0, 0, BATCH_PANEL_WIDTH, targetHeight);
                    ShiftMainControls(BATCH_PANEL_WIDTH);
                }
                else
                {
                    RestoreSingleFilePageBoxSelection();
                    ShiftMainControls(-BATCH_PANEL_WIDTH);
                    targetLeft = _singleStationWindowLeft ?? (this.Left + BATCH_PANEL_WIDTH);
                    _singleStationWindowLeft = null;
                }

                // 位置与尺寸一次性提交，避免桌面合成器显示移动和缩放的中间帧。
                this.SetBounds(
                    targetLeft,
                    this.Top,
                    targetWidth,
                    targetHeight,
                    BoundsSpecified.X | BoundsSpecified.Width | BoundsSpecified.Height);

                UpdateFormSizeBasedOnPreviewState(updateWindowSize: false);
                RefreshSingleFileIncrementToolTip();

                if (btnApplyToAll != null)
                {
                    UpdateBatchScopeButtonAppearance();
                }

            }
            catch (Exception ex)
            {
                LogHelper.Error($"[MaterialSelectFormModern] 切换左侧面板失败: {ex.Message}", ex);
            }
            finally
            {
                pnlRightStation?.ResumeLayout(false);
                pnlFileList?.ResumeLayout(false);
                ResumeLayout(false);
                if (redrawSuspended && !IsDisposed && IsHandleCreated)
                {
                    SendMessage(Handle, WM_SETREDRAW, new IntPtr(1), IntPtr.Zero);
                    Invalidate(true);
                    Update();
                }
            }
        }

        /// <summary>
        /// 平移除左侧面板与右侧工位外的所有旧控件，保证视觉位置不变
        /// </summary>
        private void ShiftMainControls(int deltaX)
        {
            this.SuspendLayout();
            foreach (Control c in this.Controls)
            {
                if (c != pnlFileList && c != pnlRightStation)
                {
                    c.Location = new Point(c.Left + deltaX, c.Top);
                }
            }
            this.ResumeLayout(true);
        }

        /// <summary>
        /// 从剪贴板批量粘贴数量（支持多选单元格或从指定起始行向下填充）
        /// </summary>
        public void PasteQuantitiesFromClipboard(int startRow = -1)
        {
            try
            {
                string clipText = Clipboard.GetText();
                if (string.IsNullOrWhiteSpace(clipText)) return;

                var lines = clipText.Split(new[] { "\r\n", "\r", "\n" }, StringSplitOptions.RemoveEmptyEntries);
                if (lines.Length == 0) return;

                // 解析剪贴板中的纯数值/文字列表
                var parsedQuantities = new List<string>();
                foreach (var line in lines)
                {
                    string trimmed = line.Trim();
                    var numMatch = Regex.Match(trimmed, @"\d+");
                    parsedQuantities.Add(numMatch.Success ? numMatch.Value : trimmed);
                }

                if (parsedQuantities.Count == 0) return;

                // 获取当前选中的数量列单元格行索引列表（按升序排列）
                var selectedQtyRows = new List<int>();
                if (dgvBatchFiles != null && dgvBatchFiles.SelectedCells.Count > 0)
                {
                    int qtyColIndex = -1;
                    for (int c = 0; c < dgvBatchFiles.Columns.Count; c++)
                    {
                        if (dgvBatchFiles.Columns[c].DataPropertyName == "Quantity")
                        {
                            qtyColIndex = c;
                            break;
                        }
                    }

                    if (qtyColIndex >= 0)
                    {
                        foreach (DataGridViewCell cell in dgvBatchFiles.SelectedCells)
                        {
                            if (cell.ColumnIndex == qtyColIndex && cell.RowIndex >= 0 && cell.RowIndex < _batchItems.Count)
                            {
                                if (!selectedQtyRows.Contains(cell.RowIndex))
                                {
                                    selectedQtyRows.Add(cell.RowIndex);
                                }
                            }
                        }
                    }
                    selectedQtyRows.Sort();
                }

                // 场景 A：如果用户多选了数量列单元格（>1 个）
                if (selectedQtyRows.Count > 1)
                {
                    // 1) 如果剪贴板只有 1 个数值：把这个数值同时填充给所有多选单元格
                    if (parsedQuantities.Count == 1)
                    {
                        string singleVal = parsedQuantities[0];
                        foreach (int r in selectedQtyRows)
                        {
                            _batchItems[r].Quantity = singleVal;
                        }
                    }
                    else
                    {
                        // 2) 如果剪贴板有多个数值：依次对应填入选中的单元格
                        for (int i = 0; i < selectedQtyRows.Count; i++)
                        {
                            if (i >= parsedQuantities.Count) break;
                            int r = selectedQtyRows[i];
                            _batchItems[r].Quantity = parsedQuantities[i];
                        }
                    }
                }
                else
                {
                    // 场景 B：单选或指定行起始位置向下批量填充
                    int actualStartRow = startRow;
                    if (actualStartRow < 0)
                    {
                        if (selectedQtyRows.Count == 1)
                        {
                            actualStartRow = selectedQtyRows[0];
                        }
                        else if (dgvBatchFiles?.CurrentCell != null)
                        {
                            actualStartRow = dgvBatchFiles.CurrentCell.RowIndex;
                        }
                        else
                        {
                            actualStartRow = 0;
                        }
                    }

                    if (actualStartRow < 0) actualStartRow = 0;

                    for (int i = 0; i < parsedQuantities.Count; i++)
                    {
                        int targetRow = actualStartRow + i;
                        if (targetRow >= _batchItems.Count) break;
                        _batchItems[targetRow].Quantity = parsedQuantities[i];
                    }
                }

                dgvBatchFiles?.Refresh();
                RefreshAllCardsData();
            }
            catch (Exception ex)
            {
                LogHelper.Error($"[MaterialSelectFormModern] 批量粘贴数量失败: {ex.Message}", ex);
            }
        }

        /// <summary>
        /// 刷新底部“提取数量”分裂按钮的提示语，显示当前持久化生效的提取单位
        /// </summary>
        private void UpdateExtractQuantityButtonToolTip()
        {
            string savedUnits = AppSettings.BatchExtractQuantityUnits;
            if (btnExtractQuantityDirect != null)
            {
                folderTreeViewToolTip?.SetToolTip(
                    btnExtractQuantityDirect,
                    $"从文件名提取数量（当前单位：{savedUnits}，匹配多个时可选择）");
            }

        }

        /// <summary>
        /// 按已保存的单位提取数量。发现多个匹配时，先确认选择，再统一写入。
        /// </summary>
        private void ExtractQuantitiesFromFileNamesDirect(IReadOnlyList<BatchFileItem> scopedItems = null)
        {
            if (_batchItems.Count == 0) return;

            string normalizedUnits = AppSettings.BatchExtractQuantityUnits;
            var units = BatchQuantityExtractionService.ParseUnits(normalizedUnits);
            if (units.Count == 0)
            {
                ShowConfigureExtractQuantityUnitsDialog();
                return;
            }

            var matches = (scopedItems ?? GetLegacyQuantityTargets()).Where(_batchItems.Contains)
                .Select(item => (Item: item, Result: BatchQuantityExtractionService.ExtractSingleQuantity(item.FileName, units)))
                .Where(match => match.Result.Status != QuantityExtractionStatus.NoMatch)
                .ToList();
            if (matches.Count == 0)
            {
                AntdUI.Message.warn(this, $"未从文件名中提取到匹配单位（{normalizedUnits}）的数量", autoClose: 3);
                return;
            }

            var ambiguous = matches.Where(match => match.Result.Status == QuantityExtractionStatus.MultipleMatches).ToList();
            var choices = new Dictionary<BatchFileItem, string>();
            if (ambiguous.Count > 0 && !TryChooseBatchExtractedQuantities(ambiguous, matches.Count - ambiguous.Count, choices))
            {
                return;
            }

            int appliedCount = 0;
            foreach (var match in matches.Where(match => _batchItems.Contains(match.Item)))
            {
                string quantity = match.Result.Quantity;
                if (quantity == null && !choices.TryGetValue(match.Item, out quantity)) continue;
                match.Item.Quantity = quantity;
                appliedCount++;
            }

            int skippedCount = ambiguous.Count - choices.Count;
            if (appliedCount > 0)
            {
                dgvBatchFiles?.Refresh();
                RefreshAllCardsData();
            }
            string summary = $"已提取 {appliedCount} 款，{skippedCount} 款多值文件保留原数量";
            LogHelper.Info($"[MaterialSelectFormModern] 按单位 '{normalizedUnits}' 提取数量：{summary}");
            if (appliedCount > 0)
                AntdUI.Message.success(this, skippedCount > 0 ? summary : $"已提取 {appliedCount} 款文件的数量", autoClose: 2);
            else
                AntdUI.Message.warn(this, "未选用候选数量，已保留原数量", autoClose: 3);
        }

        /// <summary>
        /// 配置“从文件名提取数量”的固定单位（支持英文/中文逗号分隔多个单位，保存后持久记忆）
        /// </summary>
        private void ShowConfigureExtractQuantityUnitsDialog()
        {
            string savedUnits = AppSettings.BatchExtractQuantityUnits;

            using (var inputForm = new Form())
            {
                inputForm.Text = "设置提取单位";
                inputForm.ClientSize = new Size(375, 172);
                inputForm.StartPosition = FormStartPosition.CenterParent;
                inputForm.FormBorderStyle = FormBorderStyle.FixedDialog;
                inputForm.MaximizeBox = false;
                inputForm.MinimizeBox = false;
                inputForm.BackColor = Color.White;
                inputForm.Font = new Font("Microsoft YaHei UI", 9F);
                inputForm.KeyPreview = true;

                var label = new System.Windows.Forms.Label
                {
                    Text = "多个单位用逗号分隔（如：张,个,pcs）。\n匹配一个时直接填入，匹配多个时可选择。",
                    Location = new Point(20, 14),
                    Size = new Size(335, 38),
                    Font = new Font("Microsoft YaHei UI", 9F),
                    ForeColor = Color.FromArgb(51, 65, 85)
                };

                var txtInput = new AntdUI.Input
                {
                    Location = new Point(20, 58),
                    Size = new Size(335, 32),
                    Radius = 4,
                    Text = savedUnits,
                    PlaceholderText = "输入单位字符，多个用逗号分隔 (如: 张,个,pcs)",
                    Font = new Font("Microsoft YaHei UI", 9.5F)
                };

                var btnOk = new AntdUI.Button
                {
                    Text = "保存",
                    Type = AntdUI.TTypeMini.Primary,
                    Location = new Point(183, 114),
                    Size = new Size(82, 32),
                    Radius = 4,
                    Font = new Font("Microsoft YaHei UI", 9F)
                };
                btnOk.Click += (s, e) =>
                {
                    inputForm.DialogResult = DialogResult.OK;
                    inputForm.Close();
                };

                var btnCancel = new AntdUI.Button
                {
                    Text = "取消",
                    Type = AntdUI.TTypeMini.Default,
                    Location = new Point(273, 114),
                    Size = new Size(82, 32),
                    Radius = 4,
                    Font = new Font("Microsoft YaHei UI", 9F)
                };
                btnCancel.Click += (s, e) =>
                {
                    inputForm.DialogResult = DialogResult.Cancel;
                    inputForm.Close();
                };

                inputForm.KeyDown += (s, e) =>
                {
                    if (e.KeyCode == Keys.Enter)
                    {
                        inputForm.DialogResult = DialogResult.OK;
                        inputForm.Close();
                    }
                    else if (e.KeyCode == Keys.Escape)
                    {
                        inputForm.DialogResult = DialogResult.Cancel;
                        inputForm.Close();
                    }
                };

                inputForm.Shown += (s, e) =>
                {
                    txtInput.Focus();
                    txtInput.SelectAll();
                };

                inputForm.Controls.AddRange(new Control[] { label, txtInput, btnOk, btnCancel });

                if (inputForm.ShowDialog(this) == DialogResult.OK)
                {
                    var units = BatchQuantityExtractionService.ParseUnits(txtInput.Text);
                    if (units.Count == 0)
                    {
                        AntdUI.Message.warn(this, "请至少输入一个有效的单位字符", autoClose: 3);
                        return;
                    }

                    string normalizedUnits = BatchQuantityExtractionService.NormalizeUnitsSetting(txtInput.Text);
                    AppSettings.BatchExtractQuantityUnits = normalizedUnits;
                    AppSettings.Save();
                    UpdateExtractQuantityButtonToolTip();
                    LogHelper.Info($"[MaterialSelectFormModern] 已更新提取数量单位配置: '{normalizedUnits}'");
                    AntdUI.Message.success(this, $"已保存提取单位：{normalizedUnits}", autoClose: 2);
                }
            }
        }

        /// <summary>
        /// 底部“提取数量 | ▾”分裂按钮右侧下拉菜单（向上弹出，展示作用范围、单位设置及更多数量操作）
        /// </summary>
        /// <summary>
        /// 按当前数量批量增量（支持“按个数”或“按版数 = 版数 × 布局数”，自动持久化上次选择的模式与数值）
        /// </summary>
        private void ShowBatchAdjustQuantityDialog(IReadOnlyList<BatchFileItem> scopedItems = null)
        {
            if (_batchItems.Count == 0) return;

            var items = scopedItems ?? GetLegacyQuantityTargets();
            // 让预览与提交使用同一批布局数，后台刷新列表时也不会改变本次换算。
            var layouts = scopedItems?.ToDictionary(item => item, item => item.LayoutInfo ?? "");
            int? ResolveQuantity(BatchFileItem item, int delta, bool byPlates) =>
                CalculateBatchQuantity(item, delta, byPlates, layouts?[item]);
            bool savedByPlates = AppSettings.BatchAdjustQuantityByPlates;
            int savedPieceDelta = AppSettings.BatchAdjustQuantityPieceDelta;
            int savedPlateDelta = AppSettings.BatchAdjustQuantityPlateDelta;

            using (var inputForm = new Form())
            {
                inputForm.Text = "按当前数量批量增量";
                inputForm.ClientSize = new Size(375, 206);
                inputForm.StartPosition = FormStartPosition.CenterParent;
                inputForm.FormBorderStyle = FormBorderStyle.FixedDialog;
                inputForm.MaximizeBox = false;
                inputForm.MinimizeBox = false;
                inputForm.BackColor = Color.White;
                inputForm.Font = new Font("Microsoft YaHei UI", 9F);
                inputForm.KeyPreview = true;

                var rbByPieces = new AntdUI.Radio
                {
                    Text = "按个数增减",
                    Location = new Point(20, 14),
                    Size = new Size(105, 24),
                    Checked = !savedByPlates,
                    Font = new Font("Microsoft YaHei UI", 9F)
                };

                var rbByPlates = new AntdUI.Radio
                {
                    Text = "按版数增减（版数 × 布局数）",
                    Location = new Point(132, 14),
                    Size = new Size(225, 24),
                    Checked = savedByPlates,
                    Font = new Font("Microsoft YaHei UI", 9F)
                };

                var label = new System.Windows.Forms.Label
                {
                    Location = new Point(20, 46),
                    Size = new Size(335, 36),
                    Font = new Font("Microsoft YaHei UI", 9F),
                    ForeColor = Color.FromArgb(51, 65, 85)
                };

                var numInput = new AntdUI.InputNumber
                {
                    Location = new Point(20, 88),
                    Size = new Size(335, 34),
                    Radius = 4,
                    Minimum = -1000000M,
                    Maximum = 1000000M,
                    DecimalPlaces = 0,
                    Font = new Font("Microsoft YaHei UI", 9.5F)
                };

                void SyncModeUi(bool byPlates, bool updateValue)
                {
                    if (byPlates)
                    {
                        label.Text = "请输入增减版数（正数增加，负数减少，如 2 或 -1）：\n每款文件将按「增减版数 × 该文件布局数」自动换算为个数。";
                        if (updateValue)
                        {
                            numInput.Value = Math.Max(-1000000, Math.Min(1000000, savedPlateDelta));
                        }
                    }
                    else
                    {
                        label.Text = "请输入数量增减值（正数增加，负数减少，如 100 或 -50）：";
                        if (updateValue)
                        {
                            numInput.Value = Math.Max(-1000000, Math.Min(1000000, savedPieceDelta));
                        }
                    }
                }

                SyncModeUi(savedByPlates, updateValue: true);

                rbByPieces.CheckedChanged += (s, e) =>
                {
                    if (rbByPieces.Checked)
                    {
                        savedPlateDelta = (int)numInput.Value;
                        SyncModeUi(false, updateValue: true);
                    }
                };
                rbByPlates.CheckedChanged += (s, e) =>
                {
                    if (rbByPlates.Checked)
                    {
                        savedPieceDelta = (int)numInput.Value;
                        SyncModeUi(true, updateValue: true);
                    }
                };

                var btnOk = new AntdUI.Button
                {
                    Text = "确定",
                    Type = AntdUI.TTypeMini.Primary,
                    Location = new Point(183, 148),
                    Size = new Size(82, 32),
                    Radius = 4,
                    Font = new Font("Microsoft YaHei UI", 9F)
                };
                btnOk.Click += (s, e) =>
                {
                    inputForm.DialogResult = DialogResult.OK;
                    inputForm.Close();
                };

                var btnCancel = new AntdUI.Button
                {
                    Text = "取消",
                    Type = AntdUI.TTypeMini.Default,
                    Location = new Point(273, 148),
                    Size = new Size(82, 32),
                    Radius = 4,
                    Font = new Font("Microsoft YaHei UI", 9F)
                };
                btnCancel.Click += (s, e) =>
                {
                    inputForm.DialogResult = DialogResult.Cancel;
                    inputForm.Close();
                };

                inputForm.KeyDown += (s, e) =>
                {
                    if (e.KeyCode == Keys.Enter)
                    {
                        inputForm.DialogResult = DialogResult.OK;
                        inputForm.Close();
                    }
                    else if (e.KeyCode == Keys.Escape)
                    {
                        inputForm.DialogResult = DialogResult.Cancel;
                        inputForm.Close();
                    }
                };

                inputForm.Shown += (s, e) => numInput.Focus();

                inputForm.Controls.AddRange(new Control[] { rbByPieces, rbByPlates, label, numInput, btnOk, btnCancel });

                if (scopedItems != null)
                {
                    var preview = AddBatchQuantityPreview(inputForm, 128, btnOk, btnCancel);
                    void RefreshPreview() => PreviewBatchQuantities(preview, items,
                        item => ResolveQuantity(item, (int)numInput.Value, rbByPlates.Checked));
                    numInput.ValueChanged += (s, e) => RefreshPreview();
                    rbByPlates.CheckedChanged += (s, e) => RefreshPreview();
                    RefreshPreview();
                }

                if (inputForm.ShowDialog(this) == DialogResult.OK)
                {
                    int delta = (int)numInput.Value;
                    bool byPlates = rbByPlates.Checked;

                    // 持久化本次选择的模式与增减数值，便于下次直接沿用
                    AppSettings.BatchAdjustQuantityByPlates = byPlates;
                    if (byPlates)
                    {
                        AppSettings.BatchAdjustQuantityPlateDelta = delta;
                    }
                    else
                    {
                        AppSettings.BatchAdjustQuantityPieceDelta = delta;
                    }
                    AppSettings.Save();

                    if (delta == 0) return;
                    int updated = 0;
                    int skippedNoLayout = 0;
                    foreach (var item in items.Where(_batchItems.Contains))
                    {
                        int? quantity = ResolveQuantity(item, delta, byPlates);
                        if (quantity.HasValue)
                        {
                            item.Quantity = quantity.Value.ToString();
                            updated++;
                        }
                        else
                        {
                            skippedNoLayout++;
                        }
                    }

                    dgvBatchFiles?.Refresh();
                    RefreshAllCardsData();

                    string signedDelta = delta > 0 ? "+" + delta : delta.ToString();
                    if (byPlates)
                    {
                        LogHelper.Info($"[MaterialSelectFormModern] 按版数批量增量 {signedDelta}版 完成，更新 {updated} 款，跳过无布局数 {skippedNoLayout} 款");
                        if (updated == 0 && skippedNoLayout > 0)
                        {
                            AntdUI.Message.warn(this, $"所选范围内的 {skippedNoLayout} 款文件均暂无有效布局数，无法按版数增减（请先开启拼版并等待布局计算完成）", autoClose: 4);
                        }
                        else if (skippedNoLayout > 0)
                        {
                            AntdUI.Message.warn(this, $"已按版数({signedDelta}版)更新 {updated} 款，另有 {skippedNoLayout} 款暂无有效布局数已跳过", autoClose: 4);
                        }
                        else
                        {
                            AntdUI.Message.success(this, $"已对 {updated} 款文件按版数完成增量调整 ({signedDelta}版)", autoClose: 2);
                        }
                    }
                    else
                    {
                        LogHelper.Info($"[MaterialSelectFormModern] 批量增量 {delta} 完成，更新了 {updated} 款文件");
                        AntdUI.Message.success(this, $"已对 {updated} 项完成增量调整 ({signedDelta})", autoClose: 2);
                    }
                }
            }
        }

        /// <summary>
        /// 批量覆盖设置数量
        /// </summary>
        private void ShowBatchSetQuantityDialog(IReadOnlyList<BatchFileItem> scopedItems = null)
        {
            if (_batchItems.Count == 0) return;

            var items = scopedItems ?? GetLegacyQuantityTargets();
            decimal initialQty = decimal.TryParse(items.FirstOrDefault()?.Quantity, out decimal parsed) && parsed > 0
                ? Math.Min(parsed, 1000000M) : 500M;

            using (var inputForm = new Form())
            {
                inputForm.Text = "批量设置数量";
                inputForm.ClientSize = new Size(340, 155);
                inputForm.StartPosition = FormStartPosition.CenterParent;
                inputForm.FormBorderStyle = FormBorderStyle.FixedDialog;
                inputForm.MaximizeBox = false;
                inputForm.MinimizeBox = false;
                inputForm.BackColor = Color.White;
                inputForm.Font = new Font("Microsoft YaHei UI", 9F);
                inputForm.KeyPreview = true;

                var label = new System.Windows.Forms.Label
                {
                    Text = "请输入统一设置的印刷数量 (个):",
                    Location = new Point(20, 16),
                    Size = new Size(300, 24),
                    Font = new Font("Microsoft YaHei UI", 9F),
                    ForeColor = Color.FromArgb(51, 65, 85)
                };

                var numInput = new AntdUI.InputNumber
                {
                    Location = new Point(20, 46),
                    Size = new Size(300, 32),
                    Radius = 4,
                    Value = initialQty,
                    Minimum = 1M,
                    Maximum = 1000000M,
                    DecimalPlaces = 0,
                    Font = new Font("Microsoft YaHei UI", 9.5F)
                };

                var btnOk = new AntdUI.Button
                {
                    Text = "确定",
                    Type = AntdUI.TTypeMini.Primary,
                    Location = new Point(148, 100),
                    Size = new Size(82, 32),
                    Radius = 4,
                    Font = new Font("Microsoft YaHei UI", 9F)
                };
                btnOk.Click += (s, e) =>
                {
                    inputForm.DialogResult = DialogResult.OK;
                    inputForm.Close();
                };

                var btnCancel = new AntdUI.Button
                {
                    Text = "取消",
                    Type = AntdUI.TTypeMini.Default,
                    Location = new Point(238, 100),
                    Size = new Size(82, 32),
                    Radius = 4,
                    Font = new Font("Microsoft YaHei UI", 9F)
                };
                btnCancel.Click += (s, e) =>
                {
                    inputForm.DialogResult = DialogResult.Cancel;
                    inputForm.Close();
                };

                inputForm.KeyDown += (s, e) =>
                {
                    if (e.KeyCode == Keys.Enter)
                    {
                        inputForm.DialogResult = DialogResult.OK;
                        inputForm.Close();
                    }
                    else if (e.KeyCode == Keys.Escape)
                    {
                        inputForm.DialogResult = DialogResult.Cancel;
                        inputForm.Close();
                    }
                };

                inputForm.Controls.AddRange(new Control[] { label, numInput, btnOk, btnCancel });

                if (scopedItems != null)
                {
                    var preview = AddBatchQuantityPreview(inputForm, 83, btnOk, btnCancel);
                    void RefreshPreview() => PreviewBatchQuantities(preview, items, _ => (int)numInput.Value);
                    numInput.ValueChanged += (s, e) => RefreshPreview();
                    RefreshPreview();
                }

                if (inputForm.ShowDialog(this) == DialogResult.OK)
                {
                    int num = (int)numInput.Value;
                    if (num > 0)
                    {
                        var existingItems = items.Where(_batchItems.Contains).ToList();
                        foreach (var item in existingItems) item.Quantity = num.ToString();

                        dgvBatchFiles?.Refresh();
                        RefreshAllCardsData();
                        AntdUI.Message.success(this, $"已将 {existingItems.Count} 项数量设置为 {num}", autoClose: 2);
                    }
                }
            }
        }

        private List<int> GetSelectedBatchRows()
        {
            var rows = new HashSet<int>();

            // 方案五卡片模式：优先从当前卡片网格读取选中行
            if (pnlCardsContainer != null && pnlCardsContainer.Controls.Count > 0)
            {
                foreach (Control c in pnlCardsContainer.Controls)
                {
                    if (!(c is System.Windows.Forms.Panel card)) continue;
                    foreach (Control sub in card.Controls)
                    {
                        if (!(sub is DataGridView dgv) || !dgv.Visible) continue;
                        if (!(dgv.DataSource is BindingList<BatchFileItem> itemsInDgv)) continue;

                        var rowIndices = new HashSet<int>();
                        foreach (DataGridViewCell cell in dgv.SelectedCells)
                        {
                            if (cell.RowIndex >= 0 && cell.RowIndex < itemsInDgv.Count)
                            {
                                rowIndices.Add(cell.RowIndex);
                            }
                        }
                        foreach (DataGridViewRow row in dgv.SelectedRows)
                        {
                            if (row.Index >= 0 && row.Index < itemsInDgv.Count)
                            {
                                rowIndices.Add(row.Index);
                            }
                        }
                        foreach (int r in rowIndices)
                        {
                            int globalIndex = _batchItems.IndexOf(itemsInDgv[r]);
                            if (globalIndex >= 0)
                            {
                                rows.Add(globalIndex);
                            }
                        }
                    }
                }
            }

            if (rows.Count > 0)
            {
                return rows.OrderBy(r => r).ToList();
            }

            if (dgvBatchFiles != null)
            {
                foreach (DataGridViewCell cell in dgvBatchFiles.SelectedCells)
                {
                    if (cell.RowIndex >= 0 && cell.RowIndex < _batchItems.Count)
                    {
                        rows.Add(cell.RowIndex);
                    }
                }
                foreach (DataGridViewRow row in dgvBatchFiles.SelectedRows)
                {
                    if (row.Index >= 0 && row.Index < _batchItems.Count)
                    {
                        rows.Add(row.Index);
                    }
                }
            }
            return rows.OrderBy(r => r).ToList();
        }

        /// <summary>
        /// DataGridView 键盘事件：支持 Ctrl+V 批量向下粘贴多行数量
        /// </summary>
        private void DgvBatchFiles_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Delete)
            {
                _ = CancelSelectedBatchItemsAsync();
                e.Handled = true;
                e.SuppressKeyPress = true;
            }
            else if (e.Control && e.KeyCode == Keys.V)
            {
                PasteQuantitiesFromClipboard();
                e.Handled = true;
            }
        }

        /// <summary>
        /// 单元格鼠标按下事件：仅在右键点击数量列时弹出专属批量粘贴菜单
        /// </summary>
        private void DgvBatchFiles_CellMouseDown(object sender, DataGridViewCellMouseEventArgs e)
        {
            if (e.Button == MouseButtons.Right && e.RowIndex >= 0 && e.ColumnIndex >= 0)
            {
                // 只有点击“数量”列（列名 colQty 或数据属性 Quantity）时才弹出菜单
                if (dgvBatchFiles.Columns[e.ColumnIndex].DataPropertyName == "Quantity")
                {
                    var clickedCell = dgvBatchFiles.Rows[e.RowIndex].Cells[e.ColumnIndex];

                    // 如果当前点击的单元格未被选中，则将其设为唯一点选；若已被选中（处于多选状态中），则保留现有多选状态
                    if (!clickedCell.Selected)
                    {
                        dgvBatchFiles.ClearSelection();
                        clickedCell.Selected = true;
                        dgvBatchFiles.CurrentCell = clickedCell;
                    }

                    var showPoint = ContextMenuRequest.GetMouseInvocationLocation(e.X, e.Y);
                    ShowBatchContextMenu(dgvBatchFiles, showPoint);
                }
            }
        }

        private void ShowBatchContextMenu(Control target, Point location)
        {
            string savedUnits = AppSettings.BatchExtractQuantityUnits;
            AntdUiContextMenuRenderer.Show(new ContextMenuRequest(target, new[]
            {
                new ContextMenuItemSpec("batch-extract-quantity", "从文件名提取数量") { ShortcutText = savedUnits },
                new ContextMenuItemSpec("batch-config-extract-units", "设置提取单位..."),
                ContextMenuItemSpec.Divider(),
                new ContextMenuItemSpec("batch-adjust-quantity", "按当前数量批量增量..."),
                new ContextMenuItemSpec("batch-set-quantity", "批量设置数量..."),
                ContextMenuItemSpec.Divider(),
                new ContextMenuItemSpec("batch-paste-quantity", "从剪贴板批量粘贴数量") { ShortcutText = "Ctrl+V" }
            })
            {
                Location = location,
                UseMousePosition = true
            }, ExecuteBatchContextMenuItem);
        }

        private void ExecuteBatchContextMenuItem(ContextMenuItemSpec item)
        {
            switch (item.Id)
            {
                case "batch-extract-quantity":
                    ExtractQuantitiesFromFileNamesDirect();
                    break;
                case "batch-config-extract-units":
                    ShowConfigureExtractQuantityUnitsDialog();
                    break;
                case "batch-adjust-quantity":
                    ShowBatchAdjustQuantityDialog();
                    break;
                case "batch-set-quantity":
                    ShowBatchSetQuantityDialog();
                    break;
                case "batch-paste-quantity":
                    PasteQuantitiesFromClipboard();
                    break;
            }
        }

        private void DgvBatchFiles_MouseDown(object sender, MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left)
            {
                var hit = dgvBatchFiles.HitTest(e.X, e.Y);
                // 仅在点击序号列时触发拖拽排序，保证数量列等其它单元格可以正常多选/编辑。
                if (hit.RowIndex >= 0 && hit.RowIndex < _batchItems.Count &&
                    hit.ColumnIndex >= 0 && hit.ColumnIndex < dgvBatchFiles.Columns.Count &&
                    dgvBatchFiles.Columns[hit.ColumnIndex].DataPropertyName == nameof(BatchFileItem.SerialNumber))
                {
                    _rowIndexFromMouseDown = hit.RowIndex;
                    Size dragSize = SystemInformation.DragSize;
                    _dragBoxFromMouseDown = new Rectangle(
                        new Point(e.X - (dragSize.Width / 2), e.Y - (dragSize.Height / 2)),
                        dragSize);
                }
                else
                {
                    _rowIndexFromMouseDown = -1;
                    _dragBoxFromMouseDown = Rectangle.Empty;
                }
            }
        }

        private void DgvBatchFiles_MouseMove(object sender, MouseEventArgs e)
        {
            if ((e.Button & MouseButtons.Left) == MouseButtons.Left)
            {
                if (_dragBoxFromMouseDown != Rectangle.Empty && !_dragBoxFromMouseDown.Contains(e.X, e.Y))
                {
                    if (_rowIndexFromMouseDown >= 0 && _rowIndexFromMouseDown < _batchItems.Count)
                    {
                        dgvBatchFiles.DoDragDrop(_rowIndexFromMouseDown, DragDropEffects.Move);
                    }
                }
            }
        }

        private void DgvBatchFiles_DragOver(object sender, DragEventArgs e)
        {
            e.Effect = DragDropEffects.Move;
        }

        private void DgvBatchFiles_DragDrop(object sender, DragEventArgs e)
        {
            try
            {
                Point clientPoint = dgvBatchFiles.PointToClient(new Point(e.X, e.Y));
                var hit = dgvBatchFiles.HitTest(clientPoint.X, clientPoint.Y);
                int targetRowIndex = hit.RowIndex;

                if (targetRowIndex < 0)
                {
                    targetRowIndex = _batchItems.Count - 1;
                }

                if (_rowIndexFromMouseDown >= 0 && _rowIndexFromMouseDown < _batchItems.Count &&
                    targetRowIndex >= 0 && targetRowIndex < _batchItems.Count &&
                    _rowIndexFromMouseDown != targetRowIndex)
                {
                    MoveBatchItem(_rowIndexFromMouseDown, targetRowIndex);
                }
            }
            catch (Exception ex)
            {
                LogHelper.Error($"[MaterialSelectFormModern] 拖拽行调整失败: {ex.Message}", ex);
            }
            finally
            {
                _rowIndexFromMouseDown = -1;
                _dragBoxFromMouseDown = Rectangle.Empty;
            }
        }

        /// <summary>
        /// 移动批量列表中的项目位置并刷新排序与订单号
        /// </summary>
        public void MoveBatchItem(int sourceIndex, int targetIndex)
        {
            if (sourceIndex < 0 || sourceIndex >= _batchItems.Count ||
                targetIndex < 0 || targetIndex >= _batchItems.Count ||
                sourceIndex == targetIndex)
            {
                return;
            }

            var item = _batchItems[sourceIndex];
            _batchItems.RemoveAt(sourceIndex);
            _batchItems.Insert(targetIndex, item);

            UpdateBatchOrderNumbers();
            ReorderExistingGroupItems();
            RefreshGroupSummaryHeader();
            RenderGroupCards();
            dgvBatchFiles?.Refresh();
        }

        private void BtnMoveUp_Click(object sender, EventArgs e)
        {
            MoveSelectedBatchItems(-1);
        }

        private void BtnMoveDown_Click(object sender, EventArgs e)
        {
            MoveSelectedBatchItems(1);
        }

        private void MoveSelectedBatchItems(int offset)
        {
            try
            {
                List<BatchFileItem> selectedItems = GetSelectedBatchItems();
                if (selectedItems.Count == 0)
                {
                    AntdUI.Message.warn(this.FindForm(), "请先选择要移动的文件行", autoClose: 3);
                    return;
                }

                bool moved = BatchFileItemCollectionService.MoveByOffset(
                    _batchItems,
                    selectedItems.Select(item => item.FilePath),
                    offset);
                if (!moved) return;

                UpdateBatchOrderNumbers();
                ReorderExistingGroupItems();
                RefreshGroupSummaryHeader();
                RenderGroupCards();
                dgvBatchFiles?.Refresh();
            }
            catch (Exception ex)
            {
                LogHelper.Error($"[MaterialSelectFormModern] 移动文件行失败: {ex.Message}", ex);
            }
        }

        private void BtnSortAsc_Click(object sender, EventArgs e)
        {
            try
            {
                var sorted = _batchItems.OrderBy(x => x.FileName, StringComparer.OrdinalIgnoreCase).ToList();
                _batchItems.Clear();
                foreach (var item in sorted)
                {
                    _batchItems.Add(item);
                }
                UpdateBatchOrderNumbers();
            }
            catch (Exception ex)
            {
                LogHelper.Error($"[MaterialSelectFormModern] 升序排序失败: {ex.Message}", ex);
            }
        }

        private void BtnSortDesc_Click(object sender, EventArgs e)
        {
            try
            {
                var sorted = _batchItems.OrderByDescending(x => x.FileName, StringComparer.OrdinalIgnoreCase).ToList();
                _batchItems.Clear();
                foreach (var item in sorted)
                {
                    _batchItems.Add(item);
                }
                UpdateBatchOrderNumbers();
            }
            catch (Exception ex)
            {
                LogHelper.Error($"[MaterialSelectFormModern] 降序排序失败: {ex.Message}", ex);
            }
        }

        /// <summary>
        /// 【批量处理】按钮点击事件：展开或关闭左侧待处理文件列表
        /// </summary>
        private void BtnApplyToAll_Click(object sender, EventArgs e)
        {
            try
            {
                // 切换左侧列表展开 / 关闭状态
                ToggleBatchFileListPanel(!_isBatchPanelExpanded);
            }
            catch (Exception ex)
            {
                MessageBox.Show($"切换批量列表失败: {ex.Message}", "系统错误", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        /// <summary>
        /// 同步当前表单参数到批量列表各项
        /// </summary>
        private void SyncCurrentFormDataToBatchItems()
        {
            try
            {
                EnsureCurrentFileInBatchList();
                UpdateBatchOrderNumbers();

                for (int i = 0; i < _batchItems.Count; i++)
                {
                    var item = _batchItems[i];
                    item.Dimensions = AdjustedDimensions ?? "";
                    item.Shape = ((int)SelectedShape).ToString();
                    if (string.IsNullOrEmpty(item.Quantity))
                    {
                        item.Quantity = "1";
                    }
                }
            }
            catch (Exception ex)
            {
                LogHelper.Error($"[MaterialSelectFormModern] 同步表单数据到批量列表失败: {ex.Message}", ex);
            }
        }

        #endregion

        /// <summary>
        /// 序号搜索复选框状态变更事件
        /// </summary>
        private void enableSerialSearchCheckbox_CheckedChanged(object sender, AntdUI.BoolEventArgs e)
        {
            try
            {
                if (enableSerialSearchCheckbox.Checked)
                {
                    // 启用序号搜索模式
                    LogHelper.Debug("启用序号搜索模式");
                }
                else
                {
                    // 禁用序号搜索模式
                    LogHelper.Debug("禁用序号搜索模式");
                }

                // ✅ 持久化序号搜索复选框状态
                AppSettings.MaterialEnableSerialSearchCheckbox = enableSerialSearchCheckbox.Checked;
                if (btnSearchSerialAction != null)
                {
                    btnSearchSerialAction.IsSearchActive = enableSerialSearchCheckbox.Checked;
                }
            }
            catch (Exception ex)
            {
                LogHelper.Error($"序号搜索复选框状态变更处理失败: {ex.Message}", ex);
            }
        }

        /// <summary>
        /// 序号文本框内容变更事件（启用搜索时触发）
        /// </summary>
        private void serialNumberTextBox_TextChanged(object sender, EventArgs e)
        {
            try
            {
                if (enableSerialSearchCheckbox != null && enableSerialSearchCheckbox.Checked)
                {
                    if (!string.IsNullOrEmpty(serialNumberTextBox.Text))
                    {
                        SearchQuantityBySerialNumber(serialNumberTextBox.Text.Trim());
                    }
                }
            }
            catch (Exception ex)
            {
                LogHelper.Error($"序号文本框变更事件处理失败: {ex.Message}", ex);
            }
        }

        /// <summary>
        /// 根据序号在已匹配数据中查找对应的数量
        /// </summary>
        /// <param name="serialNumber">要查找的序号</param>
        private void SearchQuantityBySerialNumber(string serialNumber)
        {
            if (string.IsNullOrEmpty(serialNumber))
            {
                return;
            }

            List<string> matchedQuantities = new List<string>();
            List<DataRow> matchedRowsList = new List<DataRow>();
            string matchedSerial = string.Empty;

            // 优先在已匹配的行中查找
            if (MatchedRows != null && MatchedRows.Count > 0)
            {
                foreach (DataRow row in MatchedRows)
                {
                    string rowSerialNumber = row[_serialColumnIndex]?.ToString().Trim();
                    if (string.Equals(rowSerialNumber, serialNumber, StringComparison.Ordinal))
                    {
                        string quantity = row[_returnColumnIndex]?.ToString() ?? string.Empty;
                        matchedQuantities.Add(quantity);
                        matchedRowsList.Add(row);
                        matchedSerial = serialNumber;
                    }
                }

                if (matchedQuantities.Count == 1)
                {
                    // 唯一匹配，填充数量
                    quantityTextBox.Text = matchedQuantities[0];
                    LogHelper.Debug($"序号二级搜索成功(MatchedRows): 序号={matchedSerial}, 数量={matchedQuantities[0]}");

                    // 如果启用了序号搜索结果反向更新正则结果
                    UpdateRegexResultFromMatchedRow(matchedRowsList[0]);

                    return;
                }
                else if (matchedQuantities.Count > 1)
                {
                    // 多个匹配属于错误情况，提示用户
                    AntdUI.Message.warn(this.FindForm(), $"序号 '{matchedSerial}' 存在多条匹配记录，请检查数据", autoClose: 3);
                    LogHelper.Warn($"序号二级搜索发现多条匹配(MatchedRows): 序号={matchedSerial}, 匹配数={matchedQuantities.Count}");
                    return;
                }
            }

            // MatchedRows为空或没有匹配时，直接在Excel数据中按序号列搜索
            if (_excelData != null && _excelData.Rows.Count > 0 && _serialColumnIndex >= 0)
            {
                LogHelper.Debug($"序号二级搜索: MatchedRows为空，直接搜索Excel序号列, 序号={serialNumber}, 序号列索引={_serialColumnIndex}, 返回列索引={_returnColumnIndex}");

                foreach (DataRow row in _excelData.Rows)
                {
                    string rowSerialNumber = row[_serialColumnIndex]?.ToString().Trim();
                    LogHelper.Debug($"  检查行: 序号列值='{rowSerialNumber}', 比较结果={string.Equals(rowSerialNumber, serialNumber, StringComparison.Ordinal)}");
                    if (string.Equals(rowSerialNumber, serialNumber, StringComparison.Ordinal))
                    {
                        string quantity = row[_returnColumnIndex]?.ToString() ?? string.Empty;
                        matchedQuantities.Add(quantity);
                        matchedRowsList.Add(row);
                        matchedSerial = serialNumber;
                        LogHelper.Debug($"  匹配成功: 序号={serialNumber}, 数量={quantity}");
                    }
                }

                if (matchedQuantities.Count == 1)
                {
                    // 唯一匹配，填充数量
                    quantityTextBox.Text = matchedQuantities[0];
                    LogHelper.Debug($"序号二级搜索成功(Excel): 序号={matchedSerial}, 数量={matchedQuantities[0]}");

                    // 如果启用了序号搜索结果反向更新正则结果
                    UpdateRegexResultFromMatchedRow(matchedRowsList[0]);
                }
                else if (matchedQuantities.Count > 1)
                {
                    // 多个匹配属于错误情况，提示用户
                    AntdUI.Message.warn(this.FindForm(), $"序号 '{matchedSerial}' 存在多条匹配记录，请检查数据", autoClose: 3);
                    LogHelper.Warn($"序号二级搜索发现多条匹配(Excel): 序号={matchedSerial}, 匹配数={matchedQuantities.Count}");
                }
                else
                {
                    // 未找到匹配
                    LogHelper.Debug($"序号二级搜索未找到匹配: 序号={serialNumber}");
                }
            }
            else
            {
                LogHelper.Debug($"序号二级搜索无法执行: MatchedRows为空且Excel数据不可用");
            }
        }

        /// <summary>
        /// 从匹配的DataRow更新正则结果和列组合
        /// </summary>
        private void UpdateRegexResultFromMatchedRow(DataRow matchedRow)
        {
            if (!_enableSerialSearchResultToRegex || _serialSearchResultColumnIndex < 0)
            {
                return;
            }

            if (matchedRow == null)
            {
                return;
            }

            // 检查列索引是否有效
            if (_serialSearchResultColumnIndex >= matchedRow.Table.Columns.Count)
            {
                LogHelper.Debug($"序号二级搜索更新正则结果失败: 列索引{_serialSearchResultColumnIndex}超出范围");
                return;
            }

            string newRegexResult = matchedRow[_serialSearchResultColumnIndex]?.ToString() ?? string.Empty;
            if (!string.IsNullOrEmpty(newRegexResult))
            {
                _regexResult = newRegexResult;
                UpdatedRegexResult = newRegexResult;
                LogHelper.Debug($"序号二级搜索更新正则结果: 新正则={newRegexResult}");
            }

            // ✅ 同步获取列组合值（从序号搜索匹配的行中直接提取）
            if (matchedRow.Table.Columns.Contains("列组合"))
            {
                int compositeColumnIndex = matchedRow.Table.Columns.IndexOf("列组合");
                if (compositeColumnIndex >= 0 && compositeColumnIndex < matchedRow.Table.Columns.Count)
                {
                    UpdatedCompositeColumn = matchedRow[compositeColumnIndex]?.ToString() ?? string.Empty;
                    LogHelper.Debug($"序号二级搜索更新列组合: 列组合={UpdatedCompositeColumn}");
                }
            }
        }

        #region 阶段1：核心数据迁移方法

        /// <summary>
        /// 初始化工具提示
        /// </summary>
        private void InitializeToolTip()
        {
            // 创建并优化ToolTip性能
            _toolTip = new ToolTip
            {
                // 减少首次显示提示的延迟（毫秒）
                InitialDelay = 100,
                // 减少移动到其他控件时重新显示提示的延迟
                ReshowDelay = 50,
                // 增加提示保持可见的时间
                AutoPopDelay = 5000,
                // 设置为true以确保提示立即显示
                ShowAlways = true
            };
        }

        private void ApplySavedTopMostPreference()
        {
            ApplyTopMostState(AppSettings.MaterialFormTopMost, false);
        }

        private void PinTopMostButton_Click(object sender, EventArgs e)
        {
            ToggleTopMost();
        }

        internal void ToggleTopMost()
        {
            bool newTopMost = !AppSettings.MaterialFormTopMost;
            ApplyTopMostState(newTopMost, true);
        }

        private static bool IsWindowNativeTopMost(IntPtr hWnd)
        {
            return hWnd != IntPtr.Zero && (GetWindowLong(hWnd, GWL_EXSTYLE) & WS_EX_TOPMOST) != 0;
        }

        private void ApplyTopMostState(bool isTopMost, bool persist)
        {
            TopMost = isTopMost;
            try
            {
                if (IsHandleCreated)
                {
                    IntPtr insertAfter = isTopMost ? HWND_TOPMOST : HWND_NOTOPMOST;
                    SetWindowPos(this.Handle, insertAfter, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
                }
            }
            catch { }

            UpdatePinButtonAppearance(isTopMost);
            FindTemporaryImpositionDialog()?.RestoreOwnerWindowLayer();

            if (persist)
            {
                AppSettings.MaterialFormTopMost = isTopMost;
                AppSettings.CommitChanges();
            }
        }

        private void UpdatePinButtonAppearance(bool isTopMost)
        {
            if (pinTopMostButton != null)
            {
                pinTopMostButton.Type = AntdUI.TTypeMini.Default;
                pinTopMostButton.Ghost = true;
                pinTopMostButton.BorderWidth = 0F;
                pinTopMostButton.DefaultBack = Color.Transparent;
                pinTopMostButton.DefaultBorderColor = Color.Transparent;
                pinTopMostButton.ForeColor = isTopMost
                    ? Color.FromArgb(22, 119, 255)
                    : Color.FromArgb(140, 149, 163);
                pinTopMostButton.IconSvg = "PushpinOutlined";
                pinTopMostButton.Text = "";
                folderTreeViewToolTip?.SetToolTip(
                    pinTopMostButton,
                    GetTopMostToolTip(isTopMost));
            }
        }

        /// <summary>
        /// 确保主界面始终处于普通非置顶层级，杜绝随材料选择框被置顶；
        /// 仅在主界面确实处于置顶状态时才降级，避免无条件调用 HWND_NOTOPMOST 将其拽到其他软件前面。
        /// </summary>
        private static void EnsureMainWindowNotTopMost()
        {
            try
            {
                foreach (Form form in Application.OpenForms)
                {
                    if (form is MainShellForm && !form.IsDisposed && form.IsHandleCreated)
                    {
                        bool isNativeTopMost = IsWindowNativeTopMost(form.Handle);
                        if (form.TopMost || isNativeTopMost)
                        {
                            if (form.TopMost)
                            {
                                form.TopMost = false;
                            }
                            SetWindowPos(form.Handle, HWND_NOTOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
                        }
                    }
                }
            }
            catch { }
        }

        /// <summary>
        /// 确保窗口在打开时前台呈现，同时严格遵守用户的置顶偏好：
        /// 开启置顶时保持 HWND_TOPMOST；未开启置顶时先瞬时置顶再立即解除置顶，避免首次切换其他软件被遮挡。
        /// </summary>
        private void EnsureTopMostOnOpen()
        {
            try
            {
                // 延迟的 Shown 回调不能在模态参数窗口打开后再抢到它前面。
                var dialog = FindTemporaryImpositionDialog();
                if (dialog != null)
                {
                    EnsureMainWindowNotTopMost();
                    dialog.RestoreOwnerWindowLayer();
                    return;
                }

                // 1. 确保主界面绝不随材料选择框进入 TopMost 层级
                EnsureMainWindowNotTopMost();

                bool keepTopMost = AppSettings.MaterialFormTopMost;

                // 2. 按用户偏好设置层级并推到前台
                if (keepTopMost)
                {
                    this.TopMost = true;
                    if (IsHandleCreated)
                    {
                        SetWindowPos(this.Handle, HWND_TOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_SHOWWINDOW);
                        SetForegroundWindow(this.Handle);
                        BringWindowToTop(this.Handle);
                    }
                }
                else
                {
                    if (IsHandleCreated)
                    {
                        SetWindowPos(this.Handle, HWND_TOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
                        SetWindowPos(this.Handle, HWND_NOTOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_SHOWWINDOW);
                        SetForegroundWindow(this.Handle);
                        BringWindowToTop(this.Handle);
                    }
                    this.TopMost = false;
                }

                this.BringToFront();
                this.Activate();

                // 3. 根据用户配置的“常驻置顶”偏好，设置图钉按钮的显示外观（蓝钉/灰钉）
                UpdatePinButtonAppearance(keepTopMost);

                // 4. 再次确保主窗体保持非置顶普通层级
                EnsureMainWindowNotTopMost();

                // 5. 显式确保任务栏按钮已登记（若当前仍处于 Opacity=0 延迟阶段，待恢复可见后会再次登记）
                EnsureTaskbarButtonVisible();
            }
            catch (Exception ex)
            {
                LogHelper.Warn($"[EnsureTopMostOnOpen] 打开置顶激活失败: {ex.Message}");
            }
        }

        /// <summary>
        /// 显式确保窗口在 Windows 任务栏显示按钮。
        /// 解决未置顶启动且 Load 阶段先以 Opacity=0 隐藏渲染时，Windows Shell 跳过初始任务栏登记的问题。
        /// </summary>
        internal bool EnsureTaskbarButtonVisible()
        {
            if (IsDisposed || Disposing || !IsHandleCreated || !Visible)
                return false;

            try
            {
                int exStyle = GetWindowLong(this.Handle, GWL_EXSTYLE);
                int desiredExStyle = (exStyle | WS_EX_APPWINDOW) & ~WS_EX_TOOLWINDOW;
                if (desiredExStyle != exStyle)
                {
                    SetWindowLong(this.Handle, GWL_EXSTYLE, desiredExStyle);
                    SetWindowPos(this.Handle, IntPtr.Zero, 0, 0, 0, 0,
                        SWP_NOMOVE | SWP_NOSIZE | SWP_NOZORDER | SWP_NOACTIVATE | SWP_FRAMECHANGED);
                }

                // 仅在窗口实际可见（不透明）后通过 Windows Shell ITaskbarList 强制补登记任务栏按钮
                if (this.Opacity <= 0)
                    return false;

                var taskbar = (ITaskbarList)new TaskbarListCom();
                try
                {
                    // 在真实交互桌面下 HrInit 返回 S_OK(0)，通过 AddTab 强制向 Windows 任务栏补登记入口；
                    // 无交互 Shell 环境（如 CI/后台测试）会返回 E_NOTIMPL，此时跳过 COM 登记但不报错。
                    if (taskbar.HrInit() == 0)
                    {
                        taskbar.AddTab(this.Handle);
                        if (this.ContainsFocus || GetForegroundWindow() == this.Handle)
                        {
                            taskbar.ActivateTab(this.Handle);
                        }
                    }
                }
                finally
                {
                    Marshal.ReleaseComObject(taskbar);
                }

                _taskbarTabEnsured = true;
                return true;
            }
            catch (Exception ex)
            {
                LogHelper.Warn($"[EnsureTaskbarButtonVisible] 注册任务栏图标失败: {ex.Message}");
                return false;
            }
        }

        protected override void OnDeactivate(EventArgs e)
        {
            base.OnDeactivate(e);
            // 不再在失焦时对本窗体调用 HWND_NOTOPMOST（否则会把本窗体重新抬升到普通窗口最顶层，遮挡刚切换的目标软件）。
            EnsureMainWindowNotTopMost();
        }

        protected override void OnActivated(EventArgs e)
        {
            base.OnActivated(e);
            WindowsFormsApp3.Forms.Utils.PitStopSerialFloatingForm.KeepAllInteractiveDuringModal(this.Visible);
            // 按用户偏好同步置顶状态（仅在状态不一致时修正，避免多余的 Z-Order 操作）
            bool shouldTopMost = AppSettings.MaterialFormTopMost;
            bool isNativeTopMost = IsHandleCreated && IsWindowNativeTopMost(this.Handle);
            if (shouldTopMost && (!this.TopMost || !isNativeTopMost))
            {
                try
                {
                    this.TopMost = true;
                    if (IsHandleCreated)
                    {
                        SetWindowPos(this.Handle, HWND_TOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
                    }
                }
                catch { }
            }
            else if (!shouldTopMost && (this.TopMost || isNativeTopMost))
            {
                try
                {
                    this.TopMost = false;
                    if (IsHandleCreated)
                    {
                        SetWindowPos(this.Handle, HWND_NOTOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
                    }
                }
                catch { }
            }
            EnsureMainWindowNotTopMost();
            if (!_taskbarTabEnsured && this.Visible && this.Opacity > 0)
            {
                EnsureTaskbarButtonVisible();
            }
        }

        internal static string GetTopMostToolTip(bool isTopMost)
        {
            return isTopMost ? "取消置顶" : "置顶窗口";
        }

        /// <summary>
        /// 设置订单号输入框焦点
        /// </summary>
        private void SetOrderTextBoxFocus()
        {
            var foundOrderTextBox = Controls.Find("orderNumberTextBox", true).FirstOrDefault() as AntdUI.Input;
            if (foundOrderTextBox != null && !foundOrderTextBox.IsDisposed)
            {
                foundOrderTextBox.Focus();
                foundOrderTextBox.SelectAll();
            }
        }

        /// <summary>
        /// 窗体加载事件处理
        /// </summary>
        private void MaterialSelectFormModern_Load(object sender, EventArgs e)
        {
            LogHelper.Debug("MaterialSelectFormModern_Load事件被触发");

            // 启动首帧即保持非零可见透明度：避免 Windows 10/11 任务栏忽略初始 Opacity=0 的分层窗口
            double targetOpacity = _opacityValue > 0 && _opacityValue < 1.0 ? _opacityValue : 1.0;
            this.Opacity = targetOpacity;
            if (targetOpacity < 1.0)
            {
                // 设置窗口为分层窗口并应用目标透明度 (0-255)
                SetWindowLong(this.Handle, GWL_EXSTYLE, GetWindowLong(this.Handle, GWL_EXSTYLE) | WS_EX_LAYERED);
                byte alpha = (byte)(targetOpacity * 255);
                SetLayeredWindowAttributes(this.Handle, 0, alpha, LWA_ALPHA);
            }
            
            // 加载材料设置
            LoadMaterialsFromSettings();

            // ✅ 关键修复：在材料按钮加载完成后，立即恢复上次的材料选择状态
            LoadLastSelectedMaterial();

            // 🔧 在Load事件中也调用一次，确保预设按钮加载成功
            LoadPresetButtons();

            // 恢复排版控件状态
            LoadImpositionControlStates();

            // ✅ 恢复序号搜索复选框状态
            if (enableSerialSearchCheckbox != null)
            {
                enableSerialSearchCheckbox.Checked = AppSettings.MaterialEnableSerialSearchCheckbox;
                LogHelper.Debug($"[Load] 恢复序号搜索复选框状态: {AppSettings.MaterialEnableSerialSearchCheckbox}");
            }
            if (btnSearchSerialAction != null)
            {
                btnSearchSerialAction.IsSearchActive = AppSettings.MaterialEnableSerialSearchCheckbox;
            }

            // ✅ 初始化预览面板为折叠状态（设计器中为180px，需要运行时重置）
            if (pdfPreviewPanel != null)
            {
                pdfPreviewPanel.Height = 0;
                _isPreviewExpanded = false;
                previewCollapseButton.Text = "▼"; // 折叠时显示下箭头
            }
            
            // ✅ 重置预览面板为折叠状态
            _isPreviewExpanded = false;
            UpdateFormSizeBasedOnPreviewState();

            // ✅ 保存当前需要加载的PDF文件路径
            if (!string.IsNullOrEmpty(CurrentFileName) && File.Exists(CurrentFileName))
            {
                _pendingPdfToLoad = CurrentFileName;
                LogHelper.Debug($"[PDF 预览] Load 事件中标记待加载 PDF: {CurrentFileName}");
            }

            // 🔧 优化：预览状态已在PrePositionWindow中恢复，这里只做一致性检查
            EnsurePreviewStateConsistency();

            // ✅ 订阅 PDF 预览控件的事件，更新页码显示
            var pdfControl = PdfPreview;
            if (pdfControl != null)
            {
                pdfControl.PageLoaded += PdfPreviewControl_PageLoaded;
                // 🔧 新增：监听翻页事件，实时更新页码
                pdfControl.PageChanged += PdfPreviewControl_PageChanged;
            }

            // 检查Excel数据的有效性
            bool hasValidExcelData = HasValidExcelData();
            LogHelper.Debug($"Excel数据有效性: {hasValidExcelData}");

            // 在没有有效的导入表格时，自动根据dgvFiles的最后一行序号填充serialNumberTextBox
            if (!hasValidExcelData)
            {
                LogHelper.Debug("开始调用AutoFillSerialNumber进行自动序号填充");
                AutoFillSerialNumber(true); // 强制填充，忽略已有内容检查
                LogHelper.Debug("AutoFillSerialNumber调用完成");
            }
            else
            {
                LogHelper.Debug("跳过自动序号填充：存在有效的Excel数据");
            }

            // 🔧 构造函数预定位优化：窗口位置已在构造函数中设置，无需再次移动
            LogHelper.Debug("[MaterialSelectFormModern] 构造函数预定位已生效，跳过动画恢复");

            // 🔧 应用当前主题
            ApplyCurrentTheme();
        }

        /// <summary>
        /// 从AppSettings.Material动态加载材料到按钮和下拉框
        /// </summary>
        private void LoadMaterialsFromSettings()
        {
            try
            {
                // 从AppSettings.Material获取材料字符串
                string materialStr = AppSettings.Material ?? string.Empty;

                // 如果材料字符串为空，使用默认材料
                if (string.IsNullOrEmpty(materialStr))
                {
                    LogHelper.Debug("AppSettings.Material为空，使用默认材料列表");
                    LoadDefaultMaterials();
                    return;
                }

                // 解析材料字符串（支持逗号和竖线分隔）
                var materials = materialStr.Split(new[] { ',', '|', '，', '、' }, StringSplitOptions.RemoveEmptyEntries)
                    .Select(m => m.Trim())
                    .Where(m => !string.IsNullOrEmpty(m))
                    .ToList();

                if (materials.Count == 0)
                {
                    LogHelper.Debug("解析材料列表为空，使用默认材料列表");
                    LoadDefaultMaterials();
                    return;
                }

                LogHelper.Debug($"从AppSettings.Material加载了{materials.Count}个材料: {string.Join(", ", materials)}");

                // 更新内部材料数组
                _materials = materials.ToArray();

                // 动态加载材料到按钮和下拉框
                LoadMaterialsToControls(materials);
            }
            catch (Exception ex)
            {
                LogHelper.Error($"从AppSettings.Material加载材料失败: {ex.Message}");
                LoadDefaultMaterials();
            }
        }

        /// <summary>
        /// 加载默认材料列表
        /// </summary>
        private void LoadDefaultMaterials()
        {
            var defaultMaterials = new List<string>
            {
                "PET", "PP", "PVC", "PET环保", "PET透明", "PET哑光", "PET镭射", "PET磨砂",
                "PET金色", "PET银色", "PET白色", "PET红色", "PET蓝色", "PET绿色", "PP环保"
            };

            _materials = defaultMaterials.ToArray();
            LoadMaterialsToControls(defaultMaterials);
        }

        /// <summary>
        /// 将材料列表加载到控件中
        /// </summary>
        /// <param name="materials">材料列表</param>
        private void LoadMaterialsToControls(List<string> materials)
        {
            try
            {
                // 获取所有材料按钮控件
                var materialButtons = new List<AntdUI.Button>
                {
                    materialButton1, materialButton2, materialButton3, materialButton4, materialButton5,
                    materialButton6, materialButton7, materialButton8, materialButton9, materialButton10,
                    materialButton11, materialButton12, materialButton13, materialButton14, materialButton15
                };

                // 清空dropdown16的项目
                dropdown16.Items.Clear();
                dropdown16.Text = "更多材料";

                // 前15个材料显示在按钮上
                for (int i = 0; i < 15 && i < materials.Count; i++)
                {
                    if (i < materialButtons.Count)
                    {
                        materialButtons[i].Text = materials[i];
                        materialButtons[i].Visible = true;
                    }
                }

                // 隐藏多余的按钮
                for (int i = materials.Count; i < 15 && i < materialButtons.Count; i++)
                {
                    materialButtons[i].Visible = false;
                }

                // 超过15个的材料添加到dropdown16
                if (materials.Count > 15)
                {
                    var extraMaterials = materials.Skip(15).ToList();
                    foreach (var material in extraMaterials)
                    {
                        dropdown16.Items.Add(material);
                    }
                    dropdown16.Visible = true;
                }
                else
                {
                    dropdown16.Visible = false;
                }

                LogHelper.Debug($"材料加载完成: 按钮显示{Math.Min(15, materials.Count)}个，下拉框显示{Math.Max(0, materials.Count - 15)}个");
            }
            catch (Exception ex)
            {
                LogHelper.Error($"加载材料到控件失败: {ex.Message}");
            }
        }

        /// <summary>
        /// 窗体显示事件处理
        /// </summary>
        private void MaterialSelectFormModern_Shown(object sender, EventArgs e)
        {
            ScheduleMissingBatchPageCounts();
            // 无论用户是否开启常驻置顶，打开时均先强制置顶弹出到最前台
            EnsureTopMostOnOpen();

            // 页面框检查独立于预览加载；发现超界时在排版参数与预设间显示常驻选择区。
            _ = ShowPageBoxChoiceOnOpenAsync(CurrentFileName);

            // 🔧 强制重新加载预设按钮，确保它们在窗体显示后可见
            LoadPresetButtons();

            // 临时大版参数由独立快照恢复；预设只在用户点击后应用。
            UpdateCustomImpositionCapsule();

            // 在窗体显示后设置焦点，确保句柄已创建
            this.BeginInvoke(new Action(SetOrderTextBoxFocus));

            // 添加PDF预览检查，确保PDF能够自动加载
            this.BeginInvoke(new Action(async () =>
            {
                try
                {
                    if (this.IsDisposed || !this.IsHandleCreated) return;
                    await Task.Delay(300); // 等待窗体完全渲染
                    if (this.IsDisposed || !this.IsHandleCreated) return;
                    await TryLoadPendingPdf();
                    LogHelper.Debug("[PDF 预览] Shown事件中检查PDF加载");
                    
                    // 额外刷新PDF预览控件
                    await Task.Delay(200);

                    if (IsDisposed || Disposing) return;
                    if (this.IsDisposed || !this.IsHandleCreated) return;
                    if (_isPreviewExpanded && PdfPreview != null)
                    {
                        PdfPreview.ApplyBestFitZoomPublic();
                        LogHelper.Debug("[PDF 预览] Shown事件中额外刷新PDF预览");
                    }
                    
                    // 🔧 最终确认：再次延迟后强制应用缩放（确保万无一失）
                    await Task.Delay(300);
                    if (this.IsDisposed || !this.IsHandleCreated) return;
                    if (_isPreviewExpanded && PdfPreview != null && PdfPreview.PageCount > 0)
                    {
                        LogHelper.Debug("[PDF 预览] Shown事件最终确认应用缩放");
                        PdfPreview.ApplyBestFitZoomPublic();
                    }
                }
                finally
                {
                    // 窗体内容准备好后，恢复显示并强制向 Windows 任务栏补登记入口（解决未置顶启动漏任务栏问题）
                    if (!this.IsDisposed && !this.Disposing && this.IsHandleCreated)
                    {
                        if (this.Opacity == 0)
                        {
                            this.Opacity = _opacityValue > 0 ? _opacityValue : 1.0;
                            LogHelper.Debug("[PDF 预览] 窗体内容准备完成，恢复显示");
                        }
                        EnsureTaskbarButtonVisible();
                    }
                }
            }));
        }

        private async Task ShowPageBoxChoiceOnOpenAsync(string filePath)
        {
            try
            {
                // 批量列表独立于当前预览文件；当前文件缺失也必须结束各项检查和加载状态。
                if (_batchItems.Count > 0)
                {
                    await LoadBatchPageBoxChoicesAsync(_batchItems.ToList());
                    return;
                }
                if (string.IsNullOrWhiteSpace(filePath) ||
                    !string.Equals(Path.GetExtension(filePath), ".pdf", StringComparison.OrdinalIgnoreCase) ||
                    !File.Exists(filePath))
                    return;
                var inspection = await Task.Run(() => new PdfInspectorService().InspectPdf(filePath));
                if (IsDisposed || Disposing || !IsHandleCreated ||
                    !string.Equals(CurrentFileName, filePath, StringComparison.OrdinalIgnoreCase))
                    return;

                UpdatePageBoxChoiceFromInspection(inspection);
            }
            catch (Exception ex)
            {
                LogHelper.Error($"材料选择框页面框选择区加载失败: {ex.Message}", ex);
            }
        }

        /// <summary>
        /// 窗体关闭事件处理 - 保存窗口位置和状态
        /// </summary>
        private void MaterialSelectFormModern_FormClosing(object sender, FormClosingEventArgs e)
        {
            if (!e.Cancel)
            {
                _batchPageCountRetriesStopped = true;
                _batchArrivalTimer?.Stop();

                _batchPageCountRetryTimer?.Stop();
            }
            try
            {
                // 批量确认后记住本次递增序列的最大编号，下次打开时从其下一号继续。
                if (!e.Cancel && DialogResult == DialogResult.OK && IsApplyToAll &&
                    _currentOrderNumberMode == OrderNumberMode.AutoIncrement && _batchItems.Count > 0)
                {
                    AppSettings.Set("LastOrderNumber1", _batchItems[_batchItems.Count - 1].OrderNumber);
                    AppSettings.Save();
                }

                // ✅ 关闭PDF预览，释放文件句柄
                _batchPreviewDebounceTimer?.Stop();
                _batchPreviewDebounceTimer?.Dispose();
                _batchPreviewDebounceTimer = null;
                PdfPreview?.ClosePdf();
                LogHelper.Debug("[MaterialSelectFormModern] 已关闭PDF预览，释放文件句柄");
                
                // 如果左侧列表展开过，先计算并恢复到无左侧列表时的基准位置与宽度，再进行持久化保存
                int saveX = this.Location.X;
                int saveY = this.Location.Y;
                int saveWidth = STATION_WIDTH;
                int saveHeight = _isPreviewExpanded ? EXPANDED_CLIENT_HEIGHT : BASE_CLIENT_HEIGHT;

                if (_isBatchPanelExpanded)
                {
                    saveX += BATCH_PANEL_WIDTH;
                }

                if (this.WindowState == FormWindowState.Normal)
                {
                    AppSettings.MaterialFormX = saveX;
                    AppSettings.MaterialFormY = saveY;
                    AppSettings.MaterialFormWidth = saveWidth;
                    AppSettings.MaterialFormHeight = saveHeight;
                    AppSettings.MaterialFormMaximized = false;
                    AppSettings.MaterialFormPreviewExpanded = _isPreviewExpanded;
                    AppSettings.CommitChanges();
                    LogHelper.Debug($"[MaterialSelectFormModern] 保存窗口位置(已自动剥离左侧面板): Location=({saveX}, {saveY}), Width={saveWidth}, Height={saveHeight}");
                }
                else
                {
                    WindowPositionManager.SaveWindowPosition(this, _isPreviewExpanded);
                }
                EnsureMainWindowNotTopMost();
            }
            catch (Exception ex)
            {
                LogHelper.Error($"[MaterialSelectFormModern] 保存窗口位置失败: {ex.Message}", ex);
            }

            EnsureMainWindowNotTopMost();
            LogHelper.Debug("[MaterialSelectFormModern] 窗体关闭完成");
        }

        /// <summary>
        /// 自动递增订单号中的数字
        /// </summary>
        private void IncrementLastNumberInOrderText()
        {
            var orderTextBox = Controls.Find("orderNumberTextBox", true).FirstOrDefault() as AntdUI.Input;
            if (orderTextBox == null) return;

            string currentText = orderTextBox.Text;
            if (string.IsNullOrEmpty(currentText)) return;

            // 使用正则表达式找到最后一组连续的数字
            Match match = Regex.Match(currentText, @"(.*?)(\d+)$");
            if (match.Success)
            {
                string prefix = match.Groups[1].Value;
                string lastNumber = match.Groups[2].Value;

                if (int.TryParse(lastNumber, out int number))
                {
                    int newNumber = number + 1;
                    string newText = prefix + newNumber.ToString().PadLeft(lastNumber.Length, '0');

                    orderTextBox.Text = newText;
                    AppSettings.Set("LastOrderNumber1", newText);
                    AppSettings.Save();
                }
            }
        }

        /// <summary>
        /// 设置尺寸数据
        /// </summary>
        private void SetDimensions(string width, string height)
        {
            // 清理输入，移除非数字和小数点字符
            _originalWidth = Regex.Replace(width, @"[^\d.]", "");
            _originalHeight = Regex.Replace(height, @"[^\d.]", "");

            // 根据设置决定是否大数在前（统一输出格式，避免54x84和84x54两种结果）
            if (double.TryParse(_originalWidth, out double w) && double.TryParse(_originalHeight, out double h))
            {
                if (AppSettings.SwapWidthHeightForDisplay && w < h)
                {
                    // 交换宽高（大数在前）
                    var temp = _originalWidth;
                    _originalWidth = _originalHeight;
                    _originalHeight = temp;
                }

                // 初始化计算用的尺寸数据
                _initialWidth = double.TryParse(_originalWidth, out double parsedWidth) ? parsedWidth : 0;
                _initialHeight = double.TryParse(_originalHeight, out double parsedHeight) ? parsedHeight : 0;
            }

            UpdateDimensionsWithBleed();
        }

        /// <summary>
        /// 根据出血位更新尺寸显示
        /// </summary>
        private void UpdateDimensionsWithBleed(bool syncBatchItems = true)
        {
            double bleed = SelectedTetBleed;
            // 使用处理后的原始尺寸计算（已确保大数在前）
            double width = _initialWidth;
            double height = _initialHeight;

            // 使用 DimensionCalculationService 替代 SettingsForm 直接实例化
            var dimensionService = ServiceLocator.Instance.GetDimensionCalculationService();
            string cornerRadius = AppSettings.GetValue<string>("LastCornerRadius") ?? "0";
            // 根据新的形状选择逻辑决定是否启用形状处理
            bool enableShapeProcessing = GetIsShapeSelected();
            string finalDimensions = dimensionService.CalculateFinalDimensions(width, height, bleed, cornerRadius, enableShapeProcessing);

            // 直接使用CalculateFinalDimensions返回的完整结果，包含形状代号
            var dimensionsTextBox = Controls.Find("dimensionsTextBox", true).FirstOrDefault() as AntdUI.Input;
            if (dimensionsTextBox != null)
            {
                dimensionsTextBox.Text = finalDimensions;
            }

            AdjustedDimensions = finalDimensions;
            UpdateV5ImpositionDashboard();

            if (syncBatchItems && _batchItems != null && _batchItems.Count > 0)
            {
                UpdateAllFileDimensionsWithBleed();
            }
        }

        /// <summary>
        /// 自动填充数量和序号
        /// </summary>
        private void AutoFillQuantity()
        {
            LogHelper.Debug($"AutoFillQuantity 开始执行:");
            LogHelper.Debug($"  - Excel数据行数: {_excelData?.Rows.Count ?? 0}");
            LogHelper.Debug($"  - 搜索列索引: {_searchColumnIndex}");
            LogHelper.Debug($"  - 返回列索引: {_returnColumnIndex}");
            LogHelper.Debug($"  - 序号列索引: {_serialColumnIndex}");
            LogHelper.Debug($"  - 正则结果: '{_regexResult}'");
            LogHelper.Debug($"  - 初始序号: '{this.SerialNumber}'");
            LogHelper.Debug($"  - 已匹配行数: {this.MatchedRows?.Count ?? 0}");

            if (_excelData == null || _excelData.Rows.Count == 0 || _searchColumnIndex < 0 || _returnColumnIndex < 0)
            {
                LogHelper.Debug("AutoFillQuantity 提前退出：不满足基本条件");
                return;
            }

            try
            {
                List<string> quantities = new List<string>();
                List<string> serialNumbers = new List<string>();

                // 优先使用已经传递进来的matchedRows
                if (this.MatchedRows != null && this.MatchedRows.Count > 0)
                {
                    LogHelper.Debug($"使用已传递的matchedRows，行数: {this.MatchedRows.Count}");
                    
                    foreach (DataRow row in this.MatchedRows)
                    {
                        // 收集数量
                        if (row[_returnColumnIndex] != DBNull.Value)
                        {
                            quantities.Add(row[_returnColumnIndex].ToString());
                        }
                        
                        // 收集序号
                        if (_serialColumnIndex >= 0 && _serialColumnIndex < _excelData.Columns.Count && row[_serialColumnIndex] != DBNull.Value)
                        {
                            serialNumbers.Add(row[_serialColumnIndex].ToString());
                        }
                    }
                }
                else if (!string.IsNullOrEmpty(_regexResult))
                {
                    // 如果没有传递matchedRows，则重新匹配
                    LogHelper.Debug($"没有传递matchedRows，重新匹配数据");
                    
                    // 使用正则处理结果在搜索列中查找匹配内容
                    foreach (DataRow row in _excelData.Rows)
                    {
                        if (row[_searchColumnIndex] != DBNull.Value)
                        {
                            string cellValue = row[_searchColumnIndex].ToString().Trim();
                            string searchValue = _regexResult.Trim();
                            // 忽略前后空格并进行包含匹配
                            if (cellValue.IndexOf(searchValue, StringComparison.OrdinalIgnoreCase) >= 0)
                            {
                                // 找到匹配行，收集数量
                                if (row[_returnColumnIndex] != DBNull.Value)
                                {
                                    quantities.Add(row[_returnColumnIndex].ToString());
                                    this.MatchedRows.Add(row);
                                    // 收集序列号列值
                                    if (_excelData.Columns.Count > _serialColumnIndex && _serialColumnIndex >= 0 && row[_serialColumnIndex] != DBNull.Value)
                                    {
                                        serialNumbers.Add(row[_serialColumnIndex].ToString());
                                    }
                                }
                            }
                        }
                    }
                }
                else
                {
                    LogHelper.Debug("无法填充：没有matchedRows也没有regexResult");
                    return;
                }

                // 设置序号值（支持多个值）
                LogHelper.Debug($"收集到的序号数量: {serialNumbers.Count}");
                if (serialNumbers.Count > 0)
                {
                    this.SerialNumber = string.Join(",", serialNumbers); // 连接所有序号值
                    LogHelper.Debug($"从Excel设置序号: '{this.SerialNumber}'");
                    // 更新序号文本框显示
                    var serialNumberTextBox = Controls.Find("serialNumberTextBox", true).FirstOrDefault() as AntdUI.Input;
                    if (serialNumberTextBox != null)
                    {
                        serialNumberTextBox.Text = this.SerialNumber;
                        LogHelper.Debug($"成功更新序号文本框: '{this.SerialNumber}'");
                    }
                    else
                    {
                        LogHelper.Debug("未找到序号文本框控件");
                    }
                }
                else
                {
                    // 如果没有从Excel获取到序号，使用传入的序号
                    LogHelper.Debug($"没有从Excel获取到序号，使用传入序号: '{this.SerialNumber}'");
                    var serialNumberTextBox = Controls.Find("serialNumberTextBox", true).FirstOrDefault() as AntdUI.Input;
                    if (serialNumberTextBox != null && !string.IsNullOrEmpty(this.SerialNumber))
                    {
                        serialNumberTextBox.Text = this.SerialNumber;
                        LogHelper.Debug($"使用传入序号成功更新文本框: '{this.SerialNumber}'");
                    }
                    else
                    {
                        LogHelper.Debug($"序号文本框为空或传入序号为空: TextBox={serialNumberTextBox != null}, SerialNumber='{this.SerialNumber}'");
                    }
                }

                // 填充所有匹配的数量，用逗号分隔
                var quantityTextBox = Controls.Find("quantityTextBox", true).FirstOrDefault() as AntdUI.Input;
                if (quantityTextBox != null && quantities.Count > 0)
                {
                    quantityTextBox.Text = string.Join(",", quantities);
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show("自动填充数量失败: " + ex.Message, "错误", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        /// <summary>
        /// 加载上次选择的材料
        /// </summary>
        private void LoadLastSelectedMaterial()
        {
            try
            {
                // 加载上次选择的材料
                string lastMaterial = AppSettings.GetValue<string>("LastSelectedMaterial");
                SelectMaterialByName(lastMaterial);
            }
            catch (Exception ex)
            {
                LogHelper.Error($"加载上次选择的材料失败: {ex.Message}", ex);
                SelectedMaterial = null;
            }
        }

        /// <summary>
        /// 获取所有 15 个常用材料按钮
        /// </summary>
        private IEnumerable<AntdUI.Button> GetAllMaterialButtons()
        {
            var buttons = new[]
            {
                materialButton1, materialButton2, materialButton3, materialButton4, materialButton5,
                materialButton6, materialButton7, materialButton8, materialButton9, materialButton10,
                materialButton11, materialButton12, materialButton13, materialButton14, materialButton15
            };
            return buttons.Where(b => b != null);
        }

        /// <summary>
        /// 重置所有材料按钮为默认状态
        /// </summary>
        private void ResetAllMaterialButtonsToDefault()
        {
            try
            {
                var themeManager = ServiceLocator.Instance.GetThemeManager();
                ThemeDefinition theme = themeManager?.GetCurrentTheme();
                bool isDark = theme != null && IsThemeDark(theme);

                foreach (var btn in GetAllMaterialButtons())
                {
                    btn.Type = AntdUI.TTypeMini.Default;
                    if (theme != null) ApplyThemeToMaterialButton(btn, theme, isDark);
                }
            }
            catch (Exception ex)
            {
                LogHelper.Error($"重置材料按钮状态失败: {ex.Message}", ex);
            }
        }

        /// <summary>
        /// 根据材料名称选中对应材料（支持 15 个常用按钮及更多材料下拉框）
        /// </summary>
        public void SelectMaterialByName(string materialName)
        {
            try
            {
                var themeManager = ServiceLocator.Instance.GetThemeManager();
                ThemeDefinition theme = themeManager?.GetCurrentTheme();
                bool isDark = theme != null && IsThemeDark(theme);

                ResetAllMaterialButtonsToDefault();
                ResetDropdown16Style();

                if (string.IsNullOrWhiteSpace(materialName))
                {
                    SelectedMaterial = null;
                    if (dropdown16 != null) dropdown16.Text = "更多材料";
                    AppSettings.Set("LastSelectedMaterial", "");
                    AppSettings.Save();
                    SyncCurrentSelectionsToActiveGroup();
                    return;
                }

                bool found = false;

                // 1. 查找常用 15 个按钮
                foreach (var btn in GetAllMaterialButtons())
                {
                    if (btn.Text == materialName)
                    {
                        btn.Type = AntdUI.TTypeMini.Primary;
                        if (theme != null) ApplyThemeToMaterialButton(btn, theme, isDark);
                        SelectedMaterial = materialName;
                        if (dropdown16 != null) dropdown16.Text = "更多材料";
                        found = true;
                        break;
                    }
                }

                // 2. 查找更多材料下拉框
                if (!found && dropdown16 != null)
                {
                    foreach (var item in dropdown16.Items)
                    {
                        if (item?.ToString() == materialName)
                        {
                            SelectedMaterial = materialName;
                            dropdown16.Text = materialName;
                            SetDropdown16ActiveStyle();
                            found = true;
                            break;
                        }
                    }
                }

                // 3. 若均未在列表，依然更新属性
                if (!found)
                {
                    SelectedMaterial = materialName;
                }

                AppSettings.Set("LastSelectedMaterial", SelectedMaterial);
                AppSettings.Save();
                UpdateFixedField();
                SyncCurrentSelectionsToActiveGroup();
                LogHelper.Debug($"[SelectMaterialByName] 成功选中材料: {SelectedMaterial} (foundInControls: {found})");
            }
            catch (Exception ex)
            {
                LogHelper.Error($"[MaterialSelectFormModern] 选择材料失败: {ex.Message}", ex);
            }
        }

        /// <summary>
        /// 设置下拉框为激活状态（与材料按钮一致）
        /// </summary>
        private void SetDropdown16ActiveStyle()
        {
            try
            {
                if (dropdown16 != null)
                {
                    // 使用边框颜色设置激活状态（主Color.FromArgb(24, 144, 255)）
                    dropdown16.BorderColor = Color.FromArgb(24, 144, 255);
                    dropdown16.BorderWidth = 2F;
                    LogHelper.Debug("下拉框设置为激活状态");
                }
            }
            catch (Exception ex)
            {
                LogHelper.Error($"设置下拉框激活状态失败: {ex.Message}", ex);
            }
        }

        /// <summary>
        /// 重置下拉框为默认状态
        /// </summary>
        private void ResetDropdown16Style()
        {
            try
            {
                if (dropdown16 != null)
                {
                    // 重置为默认边框颜色（灰色 Color.FromArgb(217, 217, 217)）
                    dropdown16.BorderColor = Color.FromArgb(217, 217, 217);
                    dropdown16.BorderWidth = 2F;
                    LogHelper.Debug("下拉框重置为默认状态");
                }
            }
            catch (Exception ex)
            {
                LogHelper.Error($"重置下拉框状态失败: {ex.Message}", ex);
            }
        }

        /// <summary>
        /// 下拉框双击事件处理 - 快速取消选择
        /// </summary>
        private void Dropdown16_MouseDoubleClick(object sender, MouseEventArgs e)
        {
            try
            {
                if (SelectedMaterial != null)
                {
                    // 取消选择
                    SelectedMaterial = null;
                    dropdown16.Text = "更多材料";

                    // 重置所有Tab页中所有按钮的状态
                    var tabControl = Controls.OfType<AntdUI.Tabs>().FirstOrDefault();
                    if (tabControl != null)
                    {
                        foreach (var tabPage in tabControl.Pages)
                        {
                            foreach (var btn in tabPage.Controls.OfType<AntdUI.Button>())
                            {
                                btn.Type = AntdUI.TTypeMini.Default;
                            }
                        }
                    }

                    // 重置下拉框为默认状态
                    ResetDropdown16Style();

                    // 保存取消选择的状态到AppSettings
                    AppSettings.Set("LastSelectedMaterial", "");
                    AppSettings.Save();

                    LogHelper.Debug("通过双击取消选择材料");
                }
            }
            catch (Exception ex)
            {
                LogHelper.Error($"双击取消选择失败: {ex.Message}", ex);
            }
        }

        /// <summary>
        /// 通用的取消dropdown16选择状态方法
        /// </summary>
        private void ClearDropdown16Selection()
        {
            try
            {
                if (SelectedMaterial != null)
                {
                    SelectedMaterial = null;
                    dropdown16.Text = "更多材料";

                    // 重置所有Tab页中所有按钮的状态
                    var tabControl = Controls.OfType<AntdUI.Tabs>().FirstOrDefault();
                    if (tabControl != null)
                    {
                        foreach (var tabPage in tabControl.Pages)
                        {
                            foreach (var btn in tabPage.Controls.OfType<AntdUI.Button>())
                            {
                                btn.Type = AntdUI.TTypeMini.Default;
                            }
                        }
                    }

                    // 重置下拉框为默认状态
                    ResetDropdown16Style();

                    // 保存取消选择的状态到AppSettings
                    AppSettings.Set("LastSelectedMaterial", "");
                    AppSettings.Save();

                    LogHelper.Debug("通过按钮操作取消选择材料");
                }
            }
            catch (Exception ex)
            {
                LogHelper.Error($"取消dropdown16选择失败: {ex.Message}", ex);
            }
        }

        /// <summary>
        /// 出血位下拉框选择变更事件处理
        /// </summary>
        private void BleedDropdown_SelectedIndexChanged(object sender, EventArgs e)
        {
            try
            {
                if (bleedDropdown != null && !string.IsNullOrEmpty(bleedDropdown.Text))
                {
                    if (double.TryParse(bleedDropdown.Text, out double selectedBleed))
                    {
                        SelectedTetBleed = selectedBleed;
                        UpdateDimensionsWithBleed(); // 更新尺寸显示

                        // 触发布局重新计算
                        if (enableImpositionCheckbox?.Checked == true)
                        {
                            LogHelper.Debug($"[MaterialSelectFormModern] 出血值变更为 {selectedBleed}，触发布局重新计算");
                            Task.Run(() => CalculateAndUpdateLayout());
                        }

                        // 保存用户选择的出血位值
                        AppSettings.Set("LastSelectedTetBleed", SelectedTetBleed.ToString());
                        AppSettings.Save();

                        LogHelper.Debug($"选择出血位: {SelectedTetBleed} (已保存到设置)");
                    }
                    else
                    {
                        LogHelper.Debug($"无法解析出血位值: '{bleedDropdown.Text}'");
                    }
                }
            }
            catch (Exception ex)
            {
                LogHelper.Error($"出血位选择事件处理失败: {ex.Message}", ex);
                MessageBox.Show($"出血位选择失败: {ex.Message}", "错误", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        /// <summary>
        /// 获取单文件模式下当前有效布局数（优先取最优布局数，其次按行列乘积兜底）
        /// </summary>
        private int ResolveSingleFileEffectiveLayoutCount()
        {
            int layoutQty = GetLayoutQuantity();
            if (layoutQty > 0)
            {
                return layoutQty;
            }
            int rows = GetRows();
            int cols = GetColumns();
            return (rows > 0 && cols > 0) ? rows * cols : 0;
        }

        /// <summary>
        /// 切换单文件数量增量模式（按个数 / 按版数）并持久化记忆
        /// </summary>
        internal void ToggleSingleFileIncrementMode()
        {
            _isSingleFileIncrementByPlates = !_isSingleFileIncrementByPlates;
            try
            {
                AppSettings.SingleFileIncrementByPlates = _isSingleFileIncrementByPlates;
                AppSettings.Save();
            }
            catch (Exception ex)
            {
                LogHelper.Warn($"[MaterialSelectFormModern] 保存增量模式失败: {ex.Message}");
            }
            ApplySingleFileIncrementModeUi();
        }

        /// <summary>
        /// 刷新数量增量迷你「个/版」切换标签样式与悬停换算提示
        /// </summary>
        private void ApplySingleFileIncrementModeUi()
        {
            if (_btnIncrementModeChip != null && !_btnIncrementModeChip.IsDisposed)
            {
                _btnIncrementModeChip.Text = _isSingleFileIncrementByPlates ? "版" : "个";
                if (_isSingleFileIncrementByPlates)
                {
                    _btnIncrementModeChip.BackColor = Color.FromArgb(230, 244, 255);
                    _btnIncrementModeChip.ForeColor = Color.FromArgb(9, 88, 217);
                }
                else
                {
                    _btnIncrementModeChip.BackColor = Color.FromArgb(241, 245, 249);
                    _btnIncrementModeChip.ForeColor = Color.FromArgb(71, 85, 105);
                }
                _btnIncrementModeChip.Invalidate();
            }

            if (incrementTextBox != null && !incrementTextBox.IsDisposed)
            {
                incrementTextBox.ForeColor = _isSingleFileIncrementByPlates
                    ? Color.FromArgb(9, 88, 217)
                    : Color.FromArgb(100, 116, 139);
            }

            RefreshSingleFileIncrementToolTip();
        }

        /// <summary>
        /// 实时刷新单文件数量增量悬停提示（不增加任何界面高度，悬停即看换算结果）
        /// </summary>
        private void RefreshSingleFileIncrementToolTip()
        {
            string tip = _isBatchPanelExpanded
                ? "仅处理当前款时使用此增量。批量数量请在左侧列表中调整。"
                : BatchQuantityExtractionService.BuildSingleFileIncrementToolTip(
                    quantityTextBox?.Text,
                    incrementTextBox?.Text,
                    _isSingleFileIncrementByPlates,
                    GetIsImpositionEnabled(),
                    ResolveSingleFileEffectiveLayoutCount());

            if (incrementTextBox != null && !incrementTextBox.IsDisposed)
            {
                folderTreeViewToolTip?.SetToolTip(incrementTextBox, tip);
                _toolTip?.SetToolTip(incrementTextBox, tip);
            }
            if (_btnIncrementModeChip != null && !_btnIncrementModeChip.IsDisposed)
            {
                folderTreeViewToolTip?.SetToolTip(_btnIncrementModeChip, tip);
                _toolTip?.SetToolTip(_btnIncrementModeChip, tip);
            }
        }

        /// <summary>
        /// 增量文本框失去焦点事件处理
        /// </summary>
        private void IncrementTextBox_LostFocus(object sender, EventArgs e)
        {
            try
            {
                if (incrementTextBox != null)
                {
                    AppSettings.Set("LastIncrementValue", incrementTextBox.Text);
                    AppSettings.SingleFileIncrementByPlates = _isSingleFileIncrementByPlates;
                    AppSettings.Save();
                    LogHelper.Debug($"保存增量值: {incrementTextBox.Text}, 按版模式: {_isSingleFileIncrementByPlates}");
                }
            }
            catch (Exception ex)
            {
                LogHelper.Error($"保存增量值失败: {ex.Message}", ex);
            }
        }

        /// <summary>
        /// 数量文本框失去焦点事件处理
        /// </summary>
        private void QuantityTextBox_LostFocus(object sender, EventArgs e)
        {
            try
            {
                if (!IsBatchConfirmation && quantityTextBox != null)
                {
                    // 验证数量格式
                    string quantityText = quantityTextBox.Text;
                    if (!string.IsNullOrEmpty(quantityText))
                    {
                        // 检查数量格式：允许多个数字用逗号分隔
                        if (!Regex.IsMatch(quantityText, @"^(\d+\s*,\s*)*\d+$"))
                        {
                            MessageBox.Show("数量输入格式错误，请使用逗号分隔多个数量，例如: 100,99,98", "输入错误", MessageBoxButtons.OK, MessageBoxIcon.Error);
                            quantityTextBox.Focus();
                            return;
                        }
                    }
                    LogHelper.Debug($"数量文本框失去焦点: {quantityText}");
                }
            }
            catch (Exception ex)
            {
                LogHelper.Error($"数量验证失败: {ex.Message}", ex);
            }
        }

        /// <summary>
        /// 订单号文本框失去焦点事件处理
        /// </summary>
        private void OrderNumberTextBox_LostFocus(object sender, EventArgs e)
        {
            try
            {
                if (orderNumberTextBox != null)
                {
                    AppSettings.Set("LastOrderNumber1", orderNumberTextBox.Text);
                    AppSettings.Save();
                    LogHelper.Debug($"保存订单号: {orderNumberTextBox.Text}");
                }
            }
            catch (Exception ex)
            {
                LogHelper.Error($"保存订单号失败: {ex.Message}", ex);
            }
        }

        #endregion

        #region 阶段3：形状处理功能

        /// <summary>
        /// 初始化形状控件状态
        /// </summary>
        private void InitializeShapeControls()
        {
            try
            {
                // 恢复上次选择的形状
                string lastShape = AppSettings.GetValue<string>("LastSelectedShape") ?? "";

                bool showRadiusInput = false;

                if (!string.IsNullOrEmpty(lastShape))
                {
                    // 检查是否是用户明确取消选择的标记
                    if (lastShape == "NONE")
                    {
                        // 用户明确取消了选择，保持未选择状态
                        SelectedShape = ShapeType.RightAngle; // 默认值
                        _isShapeExplicitlySelected = false; // 用户明确取消选择
                        RoundRadius = 0;
                        showRadiusInput = false;
                        LogHelper.Debug("检测到用户明确取消形状选择，保持未选择状态");
                    }
                    // 尝试解析为枚举值
                    else if (Enum.TryParse<ShapeType>(lastShape, out ShapeType shapeType))
                    {
                        SelectedShape = shapeType;
                        _isShapeExplicitlySelected = true; // 从设置恢复的形状也是明确选择

                        switch (shapeType)
                        {
                            case ShapeType.RightAngle:
                                RoundRadius = 0;
                                showRadiusInput = false;
                                // ✅ 修复：恢复上次选择的直角时也应该保持明确选择状态
                                break;
                            case ShapeType.Circle:
                                RoundRadius = 0;
                                showRadiusInput = false;
                                break;
                            case ShapeType.Special:
                                RoundRadius = 0;
                                showRadiusInput = false;
                                break;
                            case ShapeType.RoundRect:
                                showRadiusInput = true;
                                // 恢复圆角值
                                string savedRadius = AppSettings.GetValue<string>("LastRoundRadius") ?? "5";
                                if (double.TryParse(savedRadius, out double parsedRadius))
                                    {
                                        RoundRadius = parsedRadius;
                                    }
                                break;
                        }
                    }
                    else
                    {
                        // 兼容旧的中文名称格式
                        switch (lastShape)
                        {
                            case "直角":
                                SelectedShape = ShapeType.RightAngle;
                                RoundRadius = 0;
                                _isShapeExplicitlySelected = true; // ✅ 修复：恢复上次选择的直角时也应该保持明确选择状态
                                break;
                            case "圆形":
                                SelectedShape = ShapeType.Circle;
                                RoundRadius = 0;
                                _isShapeExplicitlySelected = true; // 从设置恢复的形状也是明确选择
                                break;
                            case "异形":
                                SelectedShape = ShapeType.Special;
                                RoundRadius = 0;
                                _isShapeExplicitlySelected = true; // 从设置恢复的形状也是明确选择
                                break;
                            case "圆角矩形":
                                SelectedShape = ShapeType.RoundRect;
                                _isShapeExplicitlySelected = true; // 从设置恢复的形状也是明确选择
                                showRadiusInput = true;
                                // 恢复圆角值
                                string savedRadius = AppSettings.GetValue<string>("LastRoundRadius") ?? "5";
                                if (double.TryParse(savedRadius, out double parsedRadius))
                                    {
                                        RoundRadius = parsedRadius;
                                    }
                                break;
                            default:
                                // 未知的形状，使用默认值
                                SelectedShape = ShapeType.RightAngle;
                                RoundRadius = 0;
                                LogHelper.Debug($"未知的形状类型: {lastShape}，使用默认值");
                                break;
                        }
                    }
                }
                else
                {
                    // 没有上次选择或用户取消了选择，保持默认状态
                    SelectedShape = ShapeType.RightAngle;
                    RoundRadius = 0;
                    _isShapeExplicitlySelected = false; // 重要：标记为用户明确取消选择
                    LogHelper.Debug("没有上次形状选择或用户取消了选择，使用默认值");
                }

                // 显示/隐藏圆角输入框
                if (radiusTextBox != null)
                {
                    radiusTextBox.Visible = showRadiusInput;
                    if (showRadiusInput)
                    {
                        // 确保radiusTextBox显示正确的值
                        radiusTextBox.Text = RoundRadius.ToString();
                        LogHelper.Debug($"初始化圆角输入框值: {RoundRadius}");
                    }
                    else
                    {
                        // 确保非圆角矩形时清空输入框
                        radiusTextBox.Text = "";
                        LogHelper.Debug("清空圆角输入框（非圆角矩形）");
                    }
                }

                // 更新按钮状态 - 只有用户明确选择时才选中按钮
                if (_isShapeExplicitlySelected)
                {
                    UpdateShapeButtonStates((int)SelectedShape);
                }
                else
                {
                    // 用户没有明确选择任何形状，不选中任何按钮
                    UpdateShapeButtonStates(-1);
                }
            }
            catch (Exception ex)
            {
                LogHelper.Error($"初始化形状控件失败: {ex.Message}", ex);
            }
        }

        /// <summary>
        /// 形状分段控件选择变化事件处理
        /// </summary>
        // 添加缺失的变量声明
        private string _lastSelectedFilmType = "";
        private int _lastSelectedShapeIndex = -1;

        

        /// <summary>
        /// 圆角输入框文本变化事件处理
        /// </summary>
        private void RadiusTextBox_TextChanged(object sender, EventArgs e)
        {
            try
            {
                if (radiusTextBox != null)
                {
                    // 处理空值情况
                    if (string.IsNullOrWhiteSpace(radiusTextBox.Text))
                    {
                        // 空值情况，保持当前RoundRadius不变，但保存空值状态
                        AppSettings.Set("LastRoundRadius", "");
                        AppSettings.Save();
                        LogHelper.Debug("圆角输入框为空，保存空值状态");
                        return;
                    }

                    // 尝试解析为数值，更新RoundRadius
                    if (double.TryParse(radiusTextBox.Text, out double radius) && radius >= 0)
                    {
                        // 只有当值真正改变时才保存
                        if (Math.Abs(RoundRadius - radius) > 0.001) // 避免浮点数精度问题
                        {
                            RoundRadius = radius;

                            // 实时保存圆角值
                            AppSettings.Set("LastCornerRadius", GetCompatibleCornerRadius());
                            AppSettings.Set("LastRoundRadius", RoundRadius.ToString());
                            AppSettings.Save();

                            if (txtInplaceRoundRadius != null && txtInplaceRoundRadius.Text != radiusTextBox.Text)
                            {
                                txtInplaceRoundRadius.Text = radiusTextBox.Text;
                            }

                            LogHelper.Debug($"圆角值已更新并保存: {RoundRadius}");

                            // 更新尺寸显示
                            UpdateDimensionsWithBleed();
                        }
                        else
                        {
                            LogHelper.Debug($"圆角值未变化: {RoundRadius}，跳过保存");
                        }
                    }
                    else
                    {
                        // 无效输入，恢复上一个有效值
                        radiusTextBox.Text = RoundRadius.ToString();
                        LogHelper.Debug($"无效圆角值，恢复为: {RoundRadius}");
                    }
                }
            }
            catch (Exception ex)
            {
                LogHelper.Error($"圆角输入框文本变化事件处理失败: {ex.Message}", ex);
            }
        }

        /// <summary>
        /// 圆角输入框失去焦点事件处理
        /// </summary>
        private void RadiusTextBox_LostFocus(object sender, EventArgs e)
        {
            try
            {
                if (radiusTextBox != null)
                {
                    // 验证圆角值格式
                    string radiusText = radiusTextBox.Text;
                    if (!string.IsNullOrEmpty(radiusText))
                    {
                        // 验证是否为有效的数字
                        if (!double.TryParse(radiusText, out double radius) || radius < 0)
                        {
                            MessageBox.Show("圆角值必须为非负数", "输入错误", MessageBoxButtons.OK, MessageBoxIcon.Error);
                            radiusTextBox.Focus();
                            radiusTextBox.SelectAll();
                            return;
                        }
                    }
  
                    // 保存圆角值
                    if (double.TryParse(radiusText, out double parsedRadius) && parsedRadius >= 0)
                    {
                        RoundRadius = parsedRadius;
                    }
                    AppSettings.Set("LastCornerRadius", GetCompatibleCornerRadius());
                    AppSettings.Set("LastRoundRadius", RoundRadius.ToString());
                    AppSettings.Save();
  
                    LogHelper.Debug($"保存圆角值: {GetCompatibleCornerRadius()} (RoundRadius: {RoundRadius})");
                }
            }
            catch (Exception ex)
            {
                LogHelper.Error($"圆角输入框失去焦点事件处理失败: {ex.Message}", ex);
            }
        }



        #endregion

        #region 阶段3：增强导出路径管理

        /// <summary>
        /// 保存导出路径选择到设置
        /// </summary>
        private void SaveSelectedExportPath()
        {
            try
            {
                if (selectedTreeNode != null && selectedTreeNode.Tag != null)
                {
                    string selectedPath = selectedTreeNode.Tag.ToString();
                    AppSettings.Set("LastSelectedExportPath", selectedPath);
                    AppSettings.Save();
                    LogHelper.Debug($"保存导出路径: {selectedPath}");
                }
            }
            catch (Exception ex)
            {
                LogHelper.Error($"保存导出路径失败: {ex.Message}", ex);
            }
        }

        // 右键菜单消息常量
        private const int WM_CONTEXTMENU = 0x007B;
        private const string TemporaryImpositionSnapshotKey = "MaterialFormTemporaryImpositionParameters";

        private void SaveTemporaryImpositionParameters(TemporaryImpositionParameters parameters)
        {
            try
            {
                string snapshot = parameters == null ? string.Empty : JsonConvert.SerializeObject(parameters.CloneWithoutLayoutOverrides());
                AppSettings.SetValue(TemporaryImpositionSnapshotKey, snapshot);
                AppSettings.Save();
            }
            catch (Exception ex)
            {
                LogHelper.Warn($"保存临时大版参数失败: {ex.Message}");
            }
        }

        private void EnsureTemporaryImpositionParameters()
        {
            if (_temporaryImpositionParameters != null)
            {
                return;
            }

            string snapshot = AppSettings.GetValue<string>(TemporaryImpositionSnapshotKey);
            if (snapshot == null)
            {
                // 旧版本只把临时大版参数保存在上次预设中；首次升级时仅迁移这份参数。
                var lastPreset = AppSettings.MaterialPresets?.FirstOrDefault(p =>
                    string.Equals(p.Name, AppSettings.LastUsedMaterialPreset, StringComparison.OrdinalIgnoreCase));
                if (lastPreset?.TemporaryImpositionParameters != null)
                {
                    _temporaryImpositionParameters = lastPreset.TemporaryImpositionParameters.CloneWithoutLayoutOverrides();
                    LoadDefaultLayoutStrategy();
                    _forceRotationEnabled = _temporaryImpositionParameters.IsForceRotationEnabled;
                    SaveTemporaryImpositionParameters(_temporaryImpositionParameters);
                    return;
                }
            }
            if (!string.IsNullOrWhiteSpace(snapshot))
            {
                try
                {
                    _temporaryImpositionParameters = JsonConvert.DeserializeObject<TemporaryImpositionParameters>(snapshot);
                    if (_temporaryImpositionParameters != null)
                    {
                        _temporaryImpositionParameters.ResetLayoutOverrides();
                        LoadDefaultLayoutStrategy();
                        _forceRotationEnabled = _temporaryImpositionParameters.IsForceRotationEnabled;
                        return;
                    }
                }
                catch (Exception ex)
                {
                    LogHelper.Warn($"恢复临时大版参数失败，使用全局默认值: {ex.Message}");
                }
            }

            _temporaryImpositionParameters = new TemporaryImpositionParameters
            {
                PaperWidth = GetFloatValue(AppSettings.Get("Imposition_PaperWidth") as string, 0),
                PaperHeight = GetFloatValue(AppSettings.Get("Imposition_PaperHeight") as string, 0),
                FixedWidth = GetFloatValue(AppSettings.Get("Imposition_FixedWidth") as string, 0),
                MinLength = GetFloatValue(AppSettings.Get("Imposition_MinLength") as string, 0),
                MarginTop = GetFloatValue(AppSettings.Get("Imposition_MarginTop") as string, 0),
                MarginBottom = GetFloatValue(AppSettings.Get("Imposition_MarginBottom") as string, 0),
                MarginLeft = GetFloatValue(AppSettings.Get("Imposition_MarginLeft") as string, 0),
                MarginRight = GetFloatValue(AppSettings.Get("Imposition_MarginRight") as string, 0),
                RollMarginTop = GetFloatValue(AppSettings.Get("Imposition_RollMarginTop") as string, 0),
                RollMarginBottom = GetFloatValue(AppSettings.Get("Imposition_RollMarginBottom") as string, 0),
                RollMarginLeft = GetFloatValue(AppSettings.Get("Imposition_RollMarginLeft") as string, 0),
                RollMarginRight = GetFloatValue(AppSettings.Get("Imposition_RollMarginRight") as string, 0),
                RequestedRows = GetIntValue(AppSettings.Get("Imposition_Rows") as string, 0),
                RequestedColumns = GetIntValue(AppSettings.Get("Imposition_Columns") as string, 0),
                FlatSheetRotationMode = AppSettings.Get("Imposition_FlatRotationMode") == null ? (RollRotationMode?)null : (RollRotationMode)AppSettings.GetValue<int>("Imposition_FlatRotationMode"),
                RollMaterialRotationMode = AppSettings.Get("Imposition_RollRotationMode") == null ? (RollRotationMode?)null : (RollRotationMode)AppSettings.GetValue<int>("Imposition_RollRotationMode"),
                IsForceRotationEnabled = _forceRotationEnabled
            };
            LoadDefaultLayoutStrategy();
        }

        private void LoadDefaultLayoutStrategy()
        {
            _temporaryImpositionParameters.RequestedRows = GetIntValue(AppSettings.Get("Imposition_Rows") as string, 0);
            _temporaryImpositionParameters.RequestedColumns = GetIntValue(AppSettings.Get("Imposition_Columns") as string, 0);
            _temporaryImpositionParameters.Strategy = _temporaryImpositionParameters.RequestedRows > 0 || _temporaryImpositionParameters.RequestedColumns > 0
                ? ImpositionLayoutStrategy.FixedGrid : ImpositionLayoutStrategy.Automatic;
        }

        private RollRotationMode GetCurrentRotationMode(bool? isFlatSheet = null)
        {
            EnsureTemporaryImpositionParameters();
            if (!_temporaryImpositionParameters.FlatSheetRotationMode.HasValue ||
                !_temporaryImpositionParameters.RollMaterialRotationMode.HasValue ||
                !_temporaryImpositionParameters.LayoutConstraintDirection.HasValue)
            {
                var legacyMode = _isDuplicateLayoutEnabled ? _copyMode :
                    (AppSettings.GetValue<bool>("LastDuplicateLayoutEnabled")
                        ? (CopyMode)AppSettings.GetValue<int>("LastCopyMode") : CopyMode.AutoByColumn);
                _temporaryImpositionParameters.MigrateRotationModes(legacyMode, _currentImpositionResult?.RotationAngle ?? 0);
                _forceRotationEnabled = false;
                SaveTemporaryImpositionParameters(_temporaryImpositionParameters);
            }
            return ((isFlatSheet ?? (flatSheetRadioButton?.Checked == true))
                ? _temporaryImpositionParameters.FlatSheetRotationMode
                : _temporaryImpositionParameters.RollMaterialRotationMode) ?? RollRotationMode.Auto;
        }

        private async void OpenTemporaryImpositionParameters(bool focusRotation = false,
            bool focusLayoutQuantity = false, bool focusLayoutGrid = false)
        {
            EnsureTemporaryImpositionParameters();
            GetCurrentRotationMode();
            bool isFlatSheet = flatSheetRadioButton?.Checked == true;
            var parameters = _temporaryImpositionParameters.ForMaterial(isFlatSheet);
            parameters.Enabled = enableImpositionCheckbox?.Checked == true;
            if (focusLayoutQuantity && parameters.RequestedLayoutQuantity == 0)
                parameters.RequestedLayoutQuantity = Math.Max(1, _currentImpositionResult?.OptimalLayoutQuantity ?? 1);
            if (focusLayoutQuantity) parameters.Strategy = ImpositionLayoutStrategy.FixedQuantity;
            if (focusLayoutGrid)
            {
                parameters.Strategy = ImpositionLayoutStrategy.FixedGrid;
                parameters.RequestedLayoutQuantity = 0;
                if (parameters.RequestedRows == 0 && parameters.RequestedColumns == 0)
                {
                    parameters.RequestedRows = Math.Max(1, _currentImpositionResult?.Rows ?? 1);
                    parameters.RequestedColumns = Math.Max(1, _currentImpositionResult?.Columns ?? 1);
                }
            }

            parameters.StoreLayout(isFlatSheet);
            var previewInfo = await WindowsFormsApp3.Presenters.TemporaryImpositionParametersPresenter.AnalyzePreviewAsync(
                _impositionService, _activeBatchPageBoxItem?.FilePath ?? CurrentFileName,
                SelectedPageBoxSource, SelectedPageBoxReferencePage, (float)_initialWidth, (float)_initialHeight,
                GetIsShapeSelected());
            if (IsDisposed || Disposing) return;
            using (var form = new TemporaryImpositionParametersForm(isFlatSheet, parameters, focusRotation,
                previewInfo, _impositionService, focusLayoutQuantity, focusLayoutGrid))
            {
                if (ShowTemporaryImpositionDialog(form) != DialogResult.OK)
                {
                    return;
                }

                ApplyTemporaryImpositionParameters(form.Parameters, form.IsFlatSheet);
            }
        }

        private void ApplyTemporaryImpositionParameters(TemporaryImpositionParameters parameters, bool isFlatSheet)
        {
            _temporaryImpositionParameters = parameters.ForMaterial(isFlatSheet);
            if (flatSheetRadioButton != null) flatSheetRadioButton.Checked = isFlatSheet;
            if (rollMaterialRadioButton != null) rollMaterialRadioButton.Checked = !isFlatSheet;
            if (enableImpositionCheckbox != null) enableImpositionCheckbox.Checked = parameters.Enabled;
            // 排版约束方向不回写页序复制的 CopyMode。
            _forceRotationEnabled = false;
            SaveTemporaryImpositionParameters(_temporaryImpositionParameters);
            _isUpdatingLayoutInputs = true;
            _rowsInput.Text = _temporaryImpositionParameters.RequestedRows > 0 ? _temporaryImpositionParameters.RequestedRows.ToString() : string.Empty;
            _columnsInput.Text = _temporaryImpositionParameters.RequestedColumns > 0 ? _temporaryImpositionParameters.RequestedColumns.ToString() : string.Empty;
            _isUpdatingLayoutInputs = false;
            OnImpositionSettingsChanged(this, EventArgs.Empty);
            UpdateCustomImpositionCapsule();
        }

        private TemporaryImpositionParametersForm FindTemporaryImpositionDialog()
        {
            return OwnedForms.OfType<TemporaryImpositionParametersForm>()
                .FirstOrDefault(form => !form.IsDisposed && form.Visible && form.Modal);
        }

        private DialogResult ShowTemporaryImpositionDialog(TemporaryImpositionParametersForm dialog)
        {
            var active = FindTemporaryImpositionDialog();
            if (active != null)
            {
                active.RestoreOwnerWindowLayer();
                return DialogResult.Cancel;
            }
            bool wasEnabled = Enabled;
            dialog.Owner = this;
            dialog.TopMost = TopMost;
            // ShowDialog 仅临时禁用原生 HWND；托管状态也要禁用，才能在重建句柄后继续保持模态。
            Enabled = false;
            EventHandler preserveModalState = (s, e) =>
            {
                if (IsDisposed || !IsHandleCreated) return;
                BeginInvoke(new Action(() =>
                {
                    if (IsDisposed || Disposing || !IsHandleCreated || dialog.IsDisposed || !dialog.Visible || !dialog.Modal) return;
                    Enabled = false;
                    EnableWindow(Handle, false);
                }));
            };
            HandleCreated += preserveModalState;
            try { return dialog.ShowDialog(this); }
            finally
            {
                HandleCreated -= preserveModalState;
                if (!IsDisposed && !Disposing)
                {
                    Enabled = wasEnabled;
                    // 模态结束或句柄销毁可能使原生置顶标志改变，按图钉偏好恢复父窗。
                    ApplyTopMostState(AppSettings.MaterialFormTopMost, false);
                }
            }
        }

        /// <summary>
        /// 重写窗口消息处理，捕获右键菜单
        /// </summary>
        protected override void WndProc(ref System.Windows.Forms.Message m)
        {
            if (m.Msg == WM_CONTEXTMENU && _isPresetContextMenuInitialized)
            {
                // 获取鼠标位置
                int x = m.LParam.ToInt32() & 0xFFFF;
                int y = m.LParam.ToInt32() >> 16;

                // 如果是 -1,-1（由键盘触发），则显示在窗体中心
                var isKeyboardInvocation = x == 0xFFFF && y == 0xFFFF;
                Point clientPoint;
                if (isKeyboardInvocation)
                {
                    clientPoint = ContextMenuRequest.GetKeyboardInvocationLocation(this);
                }
                else
                {
                    // WM_CONTEXTMENU 的鼠标分支提供屏幕坐标。
                    clientPoint = this.PointToClient(new Point(x, y));
                }

                // 输入框及左侧列表面板保留原生/专属右键行为，避免全局预设菜单拦截。
                Control messageTarget = Control.FromHandle(m.WParam);
                if (IsPresetContextMenuSuppressed(messageTarget, isKeyboardInvocation) ||
                    (_rowsInput != null && _rowsInput.Bounds.Contains(clientPoint)) ||
                    (_columnsInput != null && _columnsInput.Bounds.Contains(clientPoint)) ||
                    (pnlFileList != null && pnlFileList.Visible && pnlFileList.Bounds.Contains(clientPoint)))
                {
                    base.WndProc(ref m);
                    return;
                }

                // 显示右键菜单
                AntdUiContextMenuRenderer.Show(new ContextMenuRequest(this, CreatePresetMenuItems())
                {
                    Location = clientPoint,
                    UseMousePosition = !isKeyboardInvocation
                }, ExecutePresetMenuItem);
                return;
            }

            base.WndProc(ref m);
        }

        /// <summary>
        /// 左侧文件列表及其动态子控件使用专属交互，不允许全局预设菜单覆盖。
        /// </summary>
        public bool IsPresetContextMenuSuppressed(Control messageTarget, bool isKeyboardInvocation)
        {
            if (pnlFileList == null || !pnlFileList.Visible) return false;

            bool targetIsInLeftPanel = messageTarget != null &&
                (ReferenceEquals(messageTarget, pnlFileList) || pnlFileList.Contains(messageTarget));
            return ShouldSuppressPresetContextMenu(
                targetIsInLeftPanel,
                isKeyboardInvocation,
                pnlFileList.ContainsFocus);
        }

        public static bool ShouldSuppressPresetContextMenu(
            bool targetIsInLeftPanel,
            bool isKeyboardInvocation,
            bool leftPanelContainsFocus)
        {
            return targetIsInLeftPanel || (isKeyboardInvocation && leftPanelContainsFocus);
        }

        /// <summary>
        /// 初始化预设右键菜单
        /// </summary>
        private void InitializePresetContextMenu()
        {
            _isPresetContextMenuInitialized = true;
        }

        private bool _isPresetTabSubscribed = false;
        private bool _isPresetTabSwitching = false;

        /// <summary>
        /// 加载预设按钮到按钮区域，并支持按分组过滤（当前默认将所有已有预设归入“未命名”组）
        /// </summary>
        private void LoadPresetButtons()
        {
            if (presetButtonsPanel == null) return;

            var presets = AppSettings.MaterialPresets;
            if (presets == null || presets.Count == 0)
            {
                presetButtonsPanel.Controls.Clear();
                LogHelper.Debug("[LoadPresetButtons] 预设列表为空或为 null。");
                AdjustLayoutForPresetButtons();
                return;
            }

            // 1. 确保所有预设都有有效分组，未设置的统一归入"未命名"
            foreach (var preset in presets)
            {
                if (string.IsNullOrWhiteSpace(preset.GroupName))
                {
                    preset.GroupName = "未命名";
                }
            }

            // 2. 提取所有显示在按钮区域的预设分组
            var availableGroups = presets
                .Where(p => p.ShowInPresetButtons)
                .Select(p => string.IsNullOrWhiteSpace(p.GroupName) ? "未命名" : p.GroupName.Trim())
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            // 快捷标签沿用管理工作台保存的分组顺序，不依赖预设自身的排列。
            var savedGroupOrder = (AppSettings.MaterialPresetGroups ?? new List<string>())
                .Where(group => !string.IsNullOrWhiteSpace(group))
                .Select(group => group.Trim())
                .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            availableGroups = savedGroupOrder.Where(group => availableGroups.Contains(group, StringComparer.OrdinalIgnoreCase))
                .Concat(availableGroups.Where(group => !savedGroupOrder.Contains(group, StringComparer.OrdinalIgnoreCase)))
                .ToList();

            if (availableGroups.Count == 0)
            {
                availableGroups.Add(savedGroupOrder.FirstOrDefault() ?? "未命名");
            }

            // 3. 同步到上方 tabs1 标签页
            if (tabs1 != null)
            {
                bool pagesMatch = tabs1.Pages.Count == availableGroups.Count;
                if (pagesMatch)
                {
                    for (int i = 0; i < availableGroups.Count; i++)
                    {
                        if (tabs1.Pages[i].Text != availableGroups[i])
                        {
                            pagesMatch = false;
                            break;
                        }
                    }
                }

                string targetGroup = AppSettings.LastSelectedPresetGroup ?? "未命名";
                int targetIdx = availableGroups.IndexOf(targetGroup);
                if (targetIdx < 0) targetIdx = 0;

                if (!pagesMatch)
                {
                    _isPresetTabSwitching = true;
                    try
                    {
                        tabs1.Pages.Clear();
                        foreach (var groupName in availableGroups)
                        {
                            tabs1.Pages.Add(new AntdUI.TabPage { Text = groupName });
                        }
                        tabs1.SelectedIndex = targetIdx;
                    }
                    finally
                    {
                        _isPresetTabSwitching = false;
                    }
                }
                else if (tabs1.SelectedIndex != targetIdx && targetIdx < tabs1.Pages.Count)
                {
                    _isPresetTabSwitching = true;
                    try
                    {
                        tabs1.SelectedIndex = targetIdx;
                    }
                    finally
                    {
                        _isPresetTabSwitching = false;
                    }
                }

                if (!_isPresetTabSubscribed)
                {
                    tabs1.SelectedIndexChanged += (s, e) =>
                    {
                        if (_isPresetTabSwitching) return;
                        string selectedGroup = tabs1.SelectedTab?.Text ?? "未命名";
                        AppSettings.LastSelectedPresetGroup = selectedGroup;
                        AppSettings.Save();
                        RenderPresetButtonsForGroup(selectedGroup);
                    };
                    _isPresetTabSubscribed = true;
                }
            }

            // 4. 根据当前激活标签渲染预设按钮
            string currentActiveGroup = (tabs1?.SelectedTab != null && !string.IsNullOrWhiteSpace(tabs1.SelectedTab.Text))
                ? tabs1.SelectedTab.Text
                : (availableGroups.ElementAtOrDefault(availableGroups.IndexOf(AppSettings.LastSelectedPresetGroup ?? "未命名")) ?? availableGroups.FirstOrDefault() ?? "未命名");

            RenderPresetButtonsForGroup(currentActiveGroup);
        }

        /// <summary>
        /// 渲染指定分组下的预设按钮
        /// </summary>
        private void RenderPresetButtonsForGroup(string groupName)
        {
            if (presetButtonsPanel == null) return;

            presetButtonsPanel.SuspendLayout();
            presetButtonsPanel.Controls.Clear();

            var presets = AppSettings.MaterialPresets;
            if (presets != null && presets.Count > 0)
            {
                // 获取当前主题
                ThemeDefinition currentTheme = null;
                bool isDark = false;
                try
                {
                    var themeManager = ServiceLocator.Instance.GetThemeManager();
                    if (themeManager != null)
                    {
                        currentTheme = themeManager.GetThemeByName(AppSettings.CurrentThemeName) ?? themeManager.GetThemeByName("浅色");
                        isDark = currentTheme != null && IsThemeDark(currentTheme);
                    }
                }
                catch { /* 忽略获取主题失败 */ }

                int addedCount = 0;
                foreach (var preset in presets)
                {
                    if (preset.ShowInPresetButtons)
                    {
                        string pGroup = string.IsNullOrWhiteSpace(preset.GroupName) ? "未命名" : preset.GroupName.Trim();
                        if (pGroup == groupName)
                        {
                            var button = CreatePresetButton(preset);
                            presetButtonsPanel.Controls.Add(button);

                            if (currentTheme != null)
                            {
                                ApplyThemeToMaterialButton(button, currentTheme, isDark);
                            }

                            button.Visible = true;
                            addedCount++;
                        }
                    }
                }
                LogHelper.Debug($"[RenderPresetButtonsForGroup] 分组 [{groupName}] 加载完成，添加了 {addedCount} 个预设按钮");
            }

            presetButtonsPanel.Visible = true;
            presetButtonsPanel.BringToFront();
            presetButtonsPanel.ResumeLayout(true);
            presetButtonsPanel.PerformLayout();
            presetButtonsPanel.Refresh();

            AdjustLayoutForPresetButtons();
        }

        /// <summary>
        /// 调整预设按钮面板高度，并相应移动下方控件及调整窗体高度
        /// </summary>
        private void AdjustLayoutForPresetButtons()
        {
            if (presetButtonsPanel == null) return;

            if (pnlRightStation != null)
            {
                AdjustV5StationLayout();
                return;
            }

            int oldHeight = presetButtonsPanel.Height;
            
            // 强制执行一次布局，确保控件的Bounds是最新的
            presetButtonsPanel.PerformLayout();

            // 手动计算实际需要的最大高度
            int maxBottom = 0;
            foreach (Control c in presetButtonsPanel.Controls)
            {
                if (c.Visible)
                {
                    int bottomWithMargin = c.Bottom + c.Margin.Bottom;
                    if (bottomWithMargin > maxBottom)
                    {
                        maxBottom = bottomWithMargin;
                    }
                }
            }
            
            // 如果只有一行，可能算出来的高度和默认 30 差不多，确保最小高度为 30
            int newHeight = maxBottom;
            if (newHeight < 30) newHeight = 30;

            if (newHeight != oldHeight)
            {
                int diff = newHeight - oldHeight;
                presetButtonsPanel.Height = newHeight;

                // 移动下方的控件
                if (previewCollapseButton != null)
                    previewCollapseButton.Top += diff;
                if (label1 != null)
                    label1.Top += diff;
                if (pdfPreviewPanel != null)
                    pdfPreviewPanel.Top += diff;

                // 因为改变了 pdfPreviewPanel.Top/Bottom，这里统一调用 UpdateFormSizeBasedOnPreviewState 来调整窗体高度
                UpdateFormSizeBasedOnPreviewState();
            }
        }

        private const string PresetFlatDotSvg = @"<svg xmlns=""http://www.w3.org/2000/svg"" viewBox=""0 0 16 16"">
<circle cx=""8"" cy=""8"" r=""4"" fill=""#0284c7""/>
<circle cx=""8"" cy=""8"" r=""6.5"" fill=""none"" stroke=""#bae6fd"" stroke-width=""1.5""/>
</svg>";

        private const string PresetRollDotSvg = @"<svg xmlns=""http://www.w3.org/2000/svg"" viewBox=""0 0 16 16"">
<circle cx=""8"" cy=""8"" r=""4"" fill=""#d97706""/>
<circle cx=""8"" cy=""8"" r=""6.5"" fill=""none"" stroke=""#fde68a"" stroke-width=""1.5""/>
</svg>";

        /// <summary>
        /// 创建预设按钮
        /// </summary>
        private AntdUI.Button CreatePresetButton(MaterialSelectionPreset preset)
        {
            // 动态计算按钮宽度：容纳文字长度，加一些 padding
            int textWidth = TextRenderer.MeasureText(preset.Name, this.Font).Width;

            // 预设面板总宽度约为 400px，每个按钮的 Margin 为左右各 3px（总计 6px）
            int minWidth = 74;

            // 计算需要的宽度，并确保不会超过容器单行可用最大宽度
            int buttonWidth = Math.Max(minWidth, textWidth + 26); // 26 为微型形态图标与左右内边距补偿
            buttonWidth = Math.Min(buttonWidth, presetButtonsPanel.Width - 10); // 防止单个按钮过长超出面板

            bool isRoll = string.Equals(preset.MaterialType, "RollMaterial", StringComparison.OrdinalIgnoreCase);

            var button = new AntdUI.Button
            {
                Text = preset.Name,
                BorderWidth = 1F,
                Type = AntdUI.TTypeMini.Default,
                Size = new System.Drawing.Size(buttonWidth, 22),
                Radius = 3,
                Font = new Font("Microsoft YaHei UI", 8F),
                Tag = preset.Name,
                WaveSize = 0,
                Margin = new Padding(2, 1, 2, 1),
                Visible = true,
                IconSvg = isRoll ? PresetRollDotSvg : PresetFlatDotSvg
            };
            button.Click += (s, e) => PresetButton_Click(preset.Name);
            folderTreeViewToolTip?.SetToolTip(button, isRoll ? $"【卷装预设】{preset.Name}" : $"【平张预设】{preset.Name}");
            return button;
        }

        /// <summary>
        /// 更新激活的预设按钮样式
        /// </summary>
        private void UpdateActivePresetButton(string activePresetName)
        {
            if (presetButtonsPanel == null) return;

            // 获取当前主题
            ThemeDefinition currentTheme = null;
            bool isDark = false;
            try
            {
                var themeManager = ServiceLocator.Instance.GetThemeManager();
                if (themeManager != null)
                {
                    currentTheme = themeManager.GetThemeByName(AppSettings.CurrentThemeName) ?? themeManager.GetThemeByName("浅色");
                    isDark = currentTheme != null && IsThemeDark(currentTheme);
                }
            }
            catch { /* 忽略获取主题失败 */ }

            foreach (Control ctrl in presetButtonsPanel.Controls)
            {
                if (ctrl is AntdUI.Button btn)
                {
                    if (btn.Tag != null && btn.Tag.ToString() == activePresetName)
                    {
                        // 激活状态：Ghost=true，Primary类型实现边框和文字高亮，背景透明
                        btn.Type = AntdUI.TTypeMini.Primary;
                        btn.Ghost = true;
                        btn.BorderWidth = 1.5F;
                    }
                    else
                    {
                        // 非激活状态：恢复Default类型
                        btn.Type = AntdUI.TTypeMini.Default;
                        btn.Ghost = false;
                        btn.BorderWidth = 1F;
                    }

                    // 重新应用主题颜色
                    if (currentTheme != null)
                    {
                        ApplyThemeToMaterialButton(btn, currentTheme, isDark);
                    }
                    else
                    {
                        // 兜底方案，如果没有主题
                        if (btn.Type == AntdUI.TTypeMini.Primary)
                        {
                            btn.ForeColor = AntdUI.Style.Db.Primary;
                        }
                        else
                        {
                            btn.ForeColor = Color.Black;
                        }
                    }
                }
            }
        }

        /// <summary>
        /// 预设按钮点击事件
        /// </summary>
        private void PresetButton_Click(string presetName)
        {
            LoadPreset(presetName);
            UpdateActivePresetButton(presetName);
        }

        /// <summary>
        /// 更新预设菜单项
        /// </summary>
        private void UpdatePresetMenu()
        {
            // 预设菜单在显示时根据最新设置生成，无需维护原生菜单实例。
        }

        private IReadOnlyList<ContextMenuItemSpec> CreatePresetMenuItems()
        {
            var items = new List<ContextMenuItemSpec>
            {
                new ContextMenuItemSpec("preset-temporary-imposition", "临时排版参数..."),
                ContextMenuItemSpec.Divider(),
                new ContextMenuItemSpec("preset-save", "保存为预设..."),
                new ContextMenuItemSpec("preset-manage", "管理预设..."),
                ContextMenuItemSpec.Divider()
            };

            var presets = AppSettings.MaterialPresets;
            if (presets != null && presets.Count > 0)
            {
                for (var index = 0; index < presets.Count; index++)
                {
                    var preset = presets[index];
                    items.Add(new ContextMenuItemSpec("preset-load-" + index, preset.Name)
                    {
                        Tag = preset.Name
                    });
                }
            }
            else
            {
                items.Add(new ContextMenuItemSpec("preset-empty", "(无预设)")
                {
                    Enabled = false
                });
            }

            return items;
        }

        private void ExecutePresetMenuItem(ContextMenuItemSpec item)
        {
            switch (item.Id)
            {
                case "preset-temporary-imposition":
                    OpenTemporaryImpositionParameters();
                    break;
                case "preset-save":
                    SaveCurrentAsPreset();
                    break;
                case "preset-manage":
                    OpenPresetManagement();
                    break;
                default:
                    if (item.Id.StartsWith("preset-load-", StringComparison.Ordinal))
                    {
                        LoadPreset((string)item.Tag);
                    }
                    break;
            }
        }

        /// <summary>
        /// 保存当前设置为预设
        /// </summary>
        private void SaveCurrentAsPreset()
        {
            using (var form = new Form())
            using (var lbl = new System.Windows.Forms.Label())
            using (var txt = new AntdUI.Input())
            using (var btnOk = new AntdUI.Button())
            using (var btnCancel = new AntdUI.Button())
            {
                form.Text = "保存为预设";
                form.ClientSize = new Size(330, 130);
                form.StartPosition = FormStartPosition.CenterParent;
                form.FormBorderStyle = FormBorderStyle.FixedDialog;
                form.MaximizeBox = false;
                form.MinimizeBox = false;
                form.BackColor = Color.White;
                form.Font = new Font("Microsoft YaHei UI", 9F);

                string currentGroup = AppSettings.LastSelectedPresetGroup ?? "未命名";
                lbl.Text = $"保存至分组【{currentGroup}】，请输入新预设名称:";
                lbl.Location = new Point(16, 14);
                lbl.AutoSize = true;
                lbl.ForeColor = Color.FromArgb(70, 75, 85);

                txt.Location = new Point(16, 38);
                txt.Size = new Size(298, 30);
                txt.Radius = 4;
                txt.PlaceholderText = "如：A3-连拼-光膜";

                form.KeyPreview = true;
                form.KeyDown += (s, e) =>
                {
                    if (e.KeyCode == Keys.Enter)
                    {
                        e.Handled = true;
                        e.SuppressKeyPress = true;
                        if (!string.IsNullOrWhiteSpace(txt.Text))
                        {
                            form.DialogResult = DialogResult.OK;
                            form.Close();
                        }
                    }
                    else if (e.KeyCode == Keys.Escape)
                    {
                        e.Handled = true;
                        form.DialogResult = DialogResult.Cancel;
                        form.Close();
                    }
                };

                btnOk.Text = "确定";
                btnOk.Location = new Point(146, 82);
                btnOk.Size = new Size(80, 30);
                btnOk.Type = AntdUI.TTypeMini.Primary;
                btnOk.Radius = 4;
                btnOk.Click += (s, e) =>
                {
                    if (string.IsNullOrWhiteSpace(txt.Text))
                    {
                        AntdUI.Message.warn(form, "预设名称不能为空！");
                        return;
                    }
                    form.DialogResult = DialogResult.OK;
                    form.Close();
                };

                btnCancel.Text = "取消";
                btnCancel.Location = new Point(234, 82);
                btnCancel.Size = new Size(80, 30);
                btnCancel.Type = AntdUI.TTypeMini.Default;
                btnCancel.Radius = 4;
                btnCancel.Click += (s, e) => { form.DialogResult = DialogResult.Cancel; form.Close(); };

                form.Controls.AddRange(new Control[] { lbl, txt, btnOk, btnCancel });

                if (form.ShowDialog(this) == DialogResult.OK && !string.IsNullOrWhiteSpace(txt.Text))
                {
                    string presetName = txt.Text.Trim();

                    // 创建预设，自动完整记录当前界面的全部配置
                    var preset = new MaterialSelectionPreset
                    {
                        Name = presetName,
                        GroupName = currentGroup,
                        SelectedMaterial = SelectedMaterial,
                        TetBleed = SelectedTetBleed,
                        ColorMode = ColorMode,
                        FilmType = FilmType,
                        AddIdentifierPage = AddIdentifierPage,
                        // 如果用户没有明确选择形状（点击了"无"），则保存空字符串表示"无"
                        ShapeState = _isShapeExplicitlySelected ? SelectedShape.ToString() : "",
                        IsDualCopy = _isDuplicateLayoutEnabled,
                        CopyCount = _copyCount,
                        CopyMode = _copyMode,
                        CopyType = _copyType,
                        EnableImposition = enableImpositionCheckbox?.Checked == true,
                        TemporaryImpositionParameters = _temporaryImpositionParameters?.CloneWithoutLayoutOverrides(),
                        ExportPath = SelectedExportPath ?? "",
                        RoundRadius = RoundRadius,
                        MaterialType = flatSheetRadioButton?.Checked == true ? "FlatSheet" : "RollMaterial",
                        LayoutMode = continuousLayoutRadioButton?.Checked == true ? "Continuous" : "Folding",
                        OrderNumberMode = CurrentOrderNumberMode,
                        OrderRegexName = SelectedOrderRegexName ?? ""
                    };

                    // 获取现有预设列表
                    var presets = AppSettings.MaterialPresets ?? new List<MaterialSelectionPreset>();

                    // 检查是否已存在同名预设
                    var existingIndex = presets.FindIndex(p => p.Name.Equals(presetName, StringComparison.OrdinalIgnoreCase));
                    if (existingIndex >= 0)
                    {
                        // 询问是否覆盖
                        var result = AntdUiModalRenderer.Show(new ModalRequest(
                            this,
                            "确认覆盖",
                            $"预设\"{presetName}\"已存在，是否覆盖？",
                            new[]
                            {
                                new ModalButtonSpec("yes", "是", DialogResult.Yes, AntdUI.TTypeMini.Primary)
                                {
                                    IsDefault = true
                                },
                                new ModalButtonSpec("no", "否", DialogResult.No, AntdUI.TTypeMini.Default)
                            })
                        {
                            Icon = AntdUI.TType.Warn
                        });
                        if (result != DialogResult.Yes)
                            return;
                        presets[existingIndex] = preset;
                    }
                    else
                    {
                        presets.Add(preset);
                    }

                    // 保存到设置
                    AppSettings.MaterialPresets = presets;
                    AppSettings.LastUsedMaterialPreset = presetName;
                    AppSettings.Save();

                    // 更新当前预设名称
                    _currentPresetName = presetName;

                    // 更新菜单
                    UpdatePresetMenu();
                    LoadPresetButtons();
                    ApplyCurrentTheme();

                    LogHelper.Info($"[预设] 已保存预设: {presetName}");
                    AntdUI.Message.success(this, $"预设【{presetName}】已成功保存至【{currentGroup}】！");
                }
            }
        }

        /// <summary>
        /// 加载预设
        /// </summary>
        /// <param name="presetName">预设名称</param>
        /// <param name="ignoreOptions">需要忽略的参数（为空时使用预设中保存的禁用设置）</param>
        internal void LoadPreset(string presetName, PresetIgnoreOptions ignoreOptions = PresetIgnoreOptions.None)
        {
            var presets = AppSettings.MaterialPresets;
            if (presets == null) return;

            var preset = presets.FirstOrDefault(p => p.Name == presetName);
            if (preset == null) return;

            // 如果没有指定忽略选项，使用预设中保存的禁用设置
            if (ignoreOptions == PresetIgnoreOptions.None)
            {
                ignoreOptions = preset.DisabledOptions;
            }

            try
            {
                bool wasShapeSelected = _isShapeExplicitlySelected;
                // 加载材料 - 直接调用 SelectMaterialByName 选中对应材料并同步
                if (!string.IsNullOrEmpty(preset.SelectedMaterial) && !ignoreOptions.HasFlag(PresetIgnoreOptions.Material))
                {
                    SelectMaterialByName(preset.SelectedMaterial);
                }

                // 加载出血值
                if (preset.TetBleed >= 0 && bleedDropdown != null && !ignoreOptions.HasFlag(PresetIgnoreOptions.TetBleed))
                {
                    // 尝试在出血值列表中找到匹配的值
                    string bleedText = preset.TetBleed.ToString();
                    bool found = false;
                    for (int i = 0; i < bleedDropdown.Items.Count; i++)
                    {
                        if (bleedDropdown.Items[i].ToString() == bleedText)
                        {
                            bleedDropdown.SelectedIndex = i;
                            SelectedTetBleed = preset.TetBleed;
                            found = true;
                            break;
                        }
                    }
                    if (!found)
                    {
                        // 如果没找到匹配的，直接设置文本
                        bleedDropdown.Text = bleedText;
                        SelectedTetBleed = preset.TetBleed;
                    }
                }

                // 加载颜色模式
                if (!string.IsNullOrEmpty(preset.ColorMode) && !ignoreOptions.HasFlag(PresetIgnoreOptions.ColorMode))
                {
                    ColorMode = preset.ColorMode;
                    AppSettings.LastColorMode = ColorMode;
                    SetColorModeButtonWithIcon(ColorMode);
                    UpdateFixedField();
                }

                // 加载膜类型
                if (!string.IsNullOrEmpty(preset.FilmType) && !ignoreOptions.HasFlag(PresetIgnoreOptions.FilmType))
                {
                    // 根据膜类型选择对应的按钮索引
                    int buttonIndex = -1;
                    if (preset.FilmType == "光膜") buttonIndex = 0;
                    else if (preset.FilmType == "哑膜") buttonIndex = 1;
                    else if (preset.FilmType == "不过膜") buttonIndex = 2;
                    else if (preset.FilmType == "红膜") buttonIndex = 3;

                    if (buttonIndex >= 0)
                    {
                        SelectFilmType(preset.FilmType, buttonIndex);
                    }
                }

                // 加载标识页
                if (AddIdentifierPage != preset.AddIdentifierPage && !ignoreOptions.HasFlag(PresetIgnoreOptions.IdentifierPage))
                {
                    AddIdentifierPage = preset.AddIdentifierPage;
                    if (chkIdentifierPage != null)
                    {
                        chkIdentifierPage.Checked = AddIdentifierPage;
                    }
                }

                // 加载形状 - 直接处理，不依赖当前状态比较
                if (!ignoreOptions.HasFlag(PresetIgnoreOptions.Shape))
                {
                    // 处理"无"形状（ShapeState为空字符串或"None"）
                    if (string.IsNullOrEmpty(preset.ShapeState) || preset.ShapeState == "None")
                    {
                        // 重置为不选择任何形状
                        _isShapeExplicitlySelected = false;
                        RoundRadius = 0;
                        UpdateShapeButtonStates(-1);
                        AppSettings.Set("LastSelectedShape", "NONE");
                        AppSettings.Set("LastCornerRadius", "0");
                        AppSettings.Set("LastRoundRadius", "0");
                        AppSettings.Save();
                        if (radiusTextBox != null) radiusTextBox.Visible = false;
                    }
                    else if (Enum.TryParse<ShapeType>(preset.ShapeState, out var shapeType))
                    {
                        // 直接更新按钮状态和属性（不使用SelectShape以避免toggle逻辑干扰）
                        UpdateShapeButtonStates((int)shapeType);

                        // 根据形状类型设置属性
                        switch (shapeType)
                        {
                            case ShapeType.RightAngle:
                                SelectedShape = ShapeType.RightAngle;
                                RoundRadius = 0;
                                _isShapeExplicitlySelected = true;
                                if (radiusTextBox != null) radiusTextBox.Visible = false;
                                break;
                            case ShapeType.Circle:
                                SelectedShape = ShapeType.Circle;
                                RoundRadius = 0;
                                _isShapeExplicitlySelected = true;
                                if (radiusTextBox != null) radiusTextBox.Visible = false;
                                break;
                            case ShapeType.Special:
                                SelectedShape = ShapeType.Special;
                                RoundRadius = 0;
                                _isShapeExplicitlySelected = true;
                                if (radiusTextBox != null) radiusTextBox.Visible = false;
                                break;
                            case ShapeType.RoundRect:
                                SelectedShape = ShapeType.RoundRect;
                                _isShapeExplicitlySelected = true;
                                // 恢复圆角半径
                                if (radiusTextBox != null)
                                {
                                    radiusTextBox.Visible = true;
                                    string savedRadius = AppSettings.GetValue<string>("LastRoundRadius") ?? "5";
                                    radiusTextBox.Text = preset.RoundRadius > 0 ? preset.RoundRadius.ToString() : savedRadius;
                                    RoundRadius = preset.RoundRadius > 0 ? preset.RoundRadius : (double.TryParse(savedRadius, out double r) ? r : 5);
                                }
                                break;
                        }

                        // 保存形状选择
                        AppSettings.Set("LastSelectedShape", shapeType.ToString());
                        AppSettings.Set("LastCornerRadius", GetCompatibleCornerRadius());
                        if (shapeType == ShapeType.RoundRect)
                        {
                            AppSettings.Set("LastRoundRadius", RoundRadius.ToString());
                        }
                        AppSettings.Save();

                        LogHelper.Debug($"加载预设形状: {shapeType}, 圆角: {RoundRadius}");
                    }
                }

                // 更新尺寸显示（形状变化可能影响最终尺寸）
                if (_initialWidth > 0 && _initialHeight > 0)
                {
                    UpdateDimensionsWithBleed();
                    LogHelper.Debug($"加载预设形状后更新尺寸显示: {AdjustedDimensions}");
                }

                // 加载导出路径（提前到启用排版之前）
                if (!string.IsNullOrEmpty(preset.ExportPath) && Directory.Exists(preset.ExportPath) && !ignoreOptions.HasFlag(PresetIgnoreOptions.ExportPath))
                {
                    SelectedExportPath = preset.ExportPath;
                    // 更新 folderTreeView 的选择
                    SelectNodeByPath(folderTreeView, preset.ExportPath);
                }

                // 加载圆角半径
                if (!ignoreOptions.HasFlag(PresetIgnoreOptions.RoundRadius))
                {
                    RoundRadius = preset.RoundRadius;
                    if (radiusTextBox != null)
                    {
                        radiusTextBox.Text = preset.RoundRadius > 0 ? preset.RoundRadius.ToString() : "";
                    }
                }

                // 加载材料类型（平张/卷装）
                if (!string.IsNullOrEmpty(preset.MaterialType) && flatSheetRadioButton != null && rollMaterialRadioButton != null && !ignoreOptions.HasFlag(PresetIgnoreOptions.MaterialType))
                {
                    if (preset.MaterialType == "FlatSheet")
                        flatSheetRadioButton.Checked = true;
                    else if (preset.MaterialType == "RollMaterial")
                        rollMaterialRadioButton.Checked = true;
                }

                if (preset.TemporaryImpositionParameters != null)
                {
                    _temporaryImpositionParameters = preset.TemporaryImpositionParameters.CloneWithoutLayoutOverrides();
                    LoadDefaultLayoutStrategy();
                    _temporaryImpositionParameters.MigrateRotationModes(
                        preset.IsDualCopy ? preset.CopyMode : CopyMode.AutoByColumn, _currentImpositionResult?.RotationAngle ?? 0);
                    _forceRotationEnabled = _temporaryImpositionParameters.IsForceRotationEnabled;
                    SaveTemporaryImpositionParameters(_temporaryImpositionParameters);
                    _isUpdatingLayoutInputs = true;
                    if (_rowsInput != null)
                        _rowsInput.Text = _temporaryImpositionParameters.RequestedRows > 0 ? _temporaryImpositionParameters.RequestedRows.ToString() : string.Empty;
                    if (_columnsInput != null)
                        _columnsInput.Text = _temporaryImpositionParameters.RequestedColumns > 0 ? _temporaryImpositionParameters.RequestedColumns.ToString() : string.Empty;
                    _isUpdatingLayoutInputs = false;
                }
                else
                {
                    SaveTemporaryImpositionParameters(null);
                    _temporaryImpositionParameters = null;
                    EnsureTemporaryImpositionParameters();
                    _forceRotationEnabled = false;
                    _isUpdatingLayoutInputs = true;
                    if (_rowsInput != null) _rowsInput.Text = string.Empty;
                    if (_columnsInput != null) _columnsInput.Text = string.Empty;
                    _isUpdatingLayoutInputs = false;
                }
                UpdateCustomImpositionCapsule();

                // 加载排版模式（连拼/折手）
                if (!string.IsNullOrEmpty(preset.LayoutMode) && continuousLayoutRadioButton != null && foldingLayoutRadioButton != null && !ignoreOptions.HasFlag(PresetIgnoreOptions.LayoutMode))
                {
                    if (preset.LayoutMode == "Continuous")
                        continuousLayoutRadioButton.Checked = true;
                    else if (preset.LayoutMode == "Folding")
                        foldingLayoutRadioButton.Checked = true;
                }

                // 加载启用排版（必须先于一式两联加载）
                if (preset.EnableImposition != (enableImpositionCheckbox?.Checked == true) && !ignoreOptions.HasFlag(PresetIgnoreOptions.EnableImposition))
                {
                    if (enableImpositionCheckbox != null)
                    {
                        enableImpositionCheckbox.Checked = preset.EnableImposition;
                    }
                }

                // 加载一式两联（必须在启用排版之后）
                if (preset.IsDualCopy != _isDuplicateLayoutEnabled && !ignoreOptions.HasFlag(PresetIgnoreOptions.IsDualCopy))
                {
                    _isDuplicateLayoutEnabled = preset.IsDualCopy;
                    if (duplicateLayoutCheckbox != null)
                    {
                        duplicateLayoutCheckbox.Checked = _isDuplicateLayoutEnabled;
                    }
                }

                // 加载联数
                if (!ignoreOptions.HasFlag(PresetIgnoreOptions.CopyCount))
                {
                    _copyCount = preset.CopyCount > 0 ? preset.CopyCount : 2;
                    if (copyCountNumericUpDown != null)
                    {
                        copyCountNumericUpDown.Value = _copyCount;
                    }
                }

                // 加载倍数方向
                if (!ignoreOptions.HasFlag(PresetIgnoreOptions.CopyMode))
                {
                    _copyMode = preset.CopyMode;
                    if (copyModeComboBox != null)
                    {
                        copyModeComboBox.SelectedIndex = (int)_copyMode;
                    }
                }

                // 加载一式类型（联/份）
                if (!ignoreOptions.HasFlag(PresetIgnoreOptions.CopyType))
                {
                    _copyType = preset.CopyType;
                    if (copyTypeComboBox != null)
                    {
                        copyTypeComboBox.SelectedIndex = (int)_copyType;
                    }
                }

                // 保存当前预设名称
                _currentPresetName = presetName;
                AppSettings.LastUsedMaterialPreset = presetName;

                // 加载订单号模式
                if (!ignoreOptions.HasFlag(PresetIgnoreOptions.OrderNumberMode))
                {
                    if (preset.OrderNumberMode == OrderNumberMode.RegexExtraction)
                    {
                        if (!string.IsNullOrEmpty(preset.OrderRegexName) && _orderRegexDict.TryGetValue(preset.OrderRegexName, out string pattern))
                        {
                            SelectOrderRegexRule(preset.OrderRegexName, pattern);
                        }
                        else
                        {
                            SelectOrderNumberMode(OrderNumberMode.RegexExtraction);
                        }
                    }
                    else
                    {
                        SelectOrderNumberMode(preset.OrderNumberMode);
                    }
                }

                // 更新菜单
                UpdatePresetMenu();

                UpdateCopyCountPillDisplay();
                SyncCurrentSelectionsToActiveGroup();
                UpdateAllFileDimensionsWithBleed();
                RefreshImpositionAfterShapeChange(wasShapeSelected);
                LogHelper.Info($"[预设] 已加载预设: {presetName}");
            }
            catch (Exception ex)
            {
                LogHelper.Error($"[预设] 加载预设失败: {ex.Message}", ex);
                MessageBox.Show($"加载预设失败: {ex.Message}", "错误", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        /// <summary>
        /// 删除当前预设
        /// </summary>
        private void DeleteCurrentPreset()
        {
            if (string.IsNullOrEmpty(_currentPresetName))
            {
                MessageBox.Show("请先选择一个预设", "提示", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            var result = AntdUiModalRenderer.Show(new ModalRequest(
                this,
                "确认删除",
                $"确定要删除预设\"{_currentPresetName}\"吗？",
                new[]
                {
                    new ModalButtonSpec("yes", "是", DialogResult.Yes, AntdUI.TTypeMini.Primary)
                    {
                        IsDefault = true
                    },
                    new ModalButtonSpec("no", "否", DialogResult.No, AntdUI.TTypeMini.Default)
                })
            {
                Icon = AntdUI.TType.Warn
            });

            if (result == DialogResult.Yes)
            {
                var presets = AppSettings.MaterialPresets;
                if (presets != null)
                {
                    presets.RemoveAll(p => p.Name == _currentPresetName);
                    AppSettings.MaterialPresets = presets;
                    AppSettings.Save();

                    _currentPresetName = "";
                    UpdatePresetMenu();

                    LogHelper.Info($"[预设] 已删除预设");
                }
            }
        }

        /// <summary>
        /// 打开预设管理窗口
        /// </summary>
        private void OpenPresetManagement()
        {
            using (var form = new PresetManagementForm())
            {
                form.ShowDialog(this);
            }

            // 彻底清除齿轮管理按钮上的残留焦点框，避免弹窗关闭后按钮保持聚焦状态
            this.ActiveControl = null;
            this.BeginInvoke(new Action(SetOrderTextBoxFocus));

            // 关闭管理窗口后刷新预设菜单和预设按钮
            UpdatePresetMenu();
            LoadPresetButtons();

            // 🔧 重新应用主题以确保新创建的按钮正确显示
            ApplyCurrentTheme();
        }

        #endregion

        /// <summary>
        /// 恢复上次选择的导出路径
        /// </summary>
        private void RestoreLastSelectedExportPath()
        {
            try
            {
                string lastPath = AppSettings.GetValue<string>("LastSelectedExportPath");
                if (!string.IsNullOrEmpty(lastPath))
                {
                    // 在TreeView中查找并选中上次选择的路径
                    SelectNodeByPath(folderTreeView, lastPath);
                    SelectedExportPath = lastPath;
                    SyncOutputPathDisplay();
                    LogHelper.Debug($"恢复导出路径: {lastPath}");
                }
            }
            catch (Exception ex)
            {
                LogHelper.Error($"恢复导出路径失败: {ex.Message}", ex);
            }
        }

        /// <summary>
        /// 根据路径选择TreeNode节点
        /// </summary>
        private void SelectNodeByPath(TreeView treeView, string targetPath)
        {
            try
            {
                if (treeView == null || string.IsNullOrEmpty(targetPath)) return;

                foreach (TreeNode node in treeView.Nodes)
                {
                    if (node.Tag?.ToString() == targetPath)
                    {
                        treeView.SelectedNode = node;
                        selectedTreeNode = node;
                        return;
                    }

                    // 递归查找子节点
                    TreeNode foundNode = FindNodeByPath(node, targetPath);
                    if (foundNode != null)
                    {
                        treeView.SelectedNode = foundNode;
                        selectedTreeNode = foundNode;
                        return;
                    }
                }
            }
            catch (Exception ex)
            {
                LogHelper.Error($"根据路径选择节点失败: {ex.Message}", ex);
            }
        }

        /// <summary>
        /// 递归查找指定路径的TreeNode
        /// </summary>
        private TreeNode FindNodeByPath(TreeNode parentNode, string targetPath)
        {
            try
            {
                foreach (TreeNode node in parentNode.Nodes)
                {
                    if (node.Tag?.ToString() == targetPath)
                    {
                        return node;
                    }

                    TreeNode foundNode = FindNodeByPath(node, targetPath);
                    if (foundNode != null)
                    {
                        return foundNode;
                    }
                }
                return null;
            }
            catch (Exception ex)
            {
                LogHelper.Error($"递归查找节点失败: {ex.Message}", ex);
                return null;
            }
        }

        /// <summary>
        /// 获取导出路径列表（兼容原版PathItem格式）
        /// </summary>
        public List<PathItem> GetExportPathItems()
        {
            var pathItems = new List<PathItem>();
            try
            {
                var folders = GetConfiguredExportFolders();
                foreach (var folder in folders)
                {
                    if (Directory.Exists(folder.Path))
                    {
                        pathItems.Add(new PathItem
                        {
                            FullPath = folder.Path,
                            FolderName = folder.Name
                        });
                        
                        // 添加子文件夹
                        AddSubFoldersToPathItems(folder.Path, pathItems, folder.Name);
                    }
                }
            }
            catch (Exception ex)
            {
                LogHelper.Error($"获取导出路径列表失败: {ex.Message}", ex);
            }
            return pathItems;
        }

        /// <summary>
        /// 递归添加子文件夹到PathItem列表
        /// </summary>
        private void AddSubFoldersToPathItems(string parentPath, List<PathItem> pathItems, string parentName)
        {
            try
            {
                var subDirectories = Directory.GetDirectories(parentPath);
                foreach (var subDir in subDirectories)
                {
                    var dirInfo = new DirectoryInfo(subDir);
                    pathItems.Add(new PathItem
                    {
                        FullPath = dirInfo.FullName,
                        FolderName = $"{parentName}/{dirInfo.Name}"
                    });
                }
            }
            catch (Exception ex)
            {
                LogHelper.Error($"添加子文件夹到PathItem列表失败: {ex.Message}", ex);
            }
        }

        /// <summary>
        /// 刷新导出路径树
        /// </summary>
        public void RefreshExportPaths()
        {
            try
            {
                InitializeFolderTree();
                RestoreLastSelectedExportPath();
                LogHelper.Debug("刷新导出路径树完成");
            }
            catch (Exception ex)
            {
                LogHelper.Error($"刷新导出路径失败: {ex.Message}", ex);
            }
        }

        /// <summary>
        /// 获取当前选中的导出路径
        /// </summary>
        public string GetCurrentExportPath()
        {
            return SelectedExportPath ?? "";
        }

        /// <summary>
        /// TreeView鼠标按下事件，确保点击事件正确传递
        /// </summary>
        private void FolderTreeView_MouseDown(object sender, MouseEventArgs e)
        {
            try
            {
                // 获取点击位置的节点
                TreeNode clickedNode = folderTreeView.GetNodeAt(e.X, e.Y);
                if (clickedNode != null)
                {
                    // 确保节点被选中
                    folderTreeView.SelectedNode = clickedNode;
                    LogHelper.Debug($"鼠标点击节点: {GetFullFolderPath(clickedNode)}");
                }
            }
            catch (Exception ex)
            {
                LogHelper.Error($"TreeView鼠标按下事件处理失败: {ex.Message}", ex);
            }
        }

        /// <summary>
        /// TreeView双击事件处理 - 展开二级目录的所有子目录
        /// </summary>
        private void FolderTreeView_DoubleClick(object sender, EventArgs e)
        {
            try
            {
                // 获取当前选中的节点
                TreeNode selectedNode = folderTreeView.SelectedNode;
                if (selectedNode != null && selectedNode.Level == 1)
                {
                    // 双击二级目录时，展开所有剩余级别的子目录
                    ExpandAllChildNodes(selectedNode);
                    LogHelper.Debug($"双击展开二级目录的所有子目录: {GetFullFolderPath(selectedNode)}");
                }
            }
            catch (Exception ex)
            {
                LogHelper.Error($"TreeView双击事件处理失败: {ex.Message}", ex);
            }
        }

        /// <summary>
        /// 递归展开指定节点下的所有子节点
        /// </summary>
        /// <param name="node">要展开的节点</param>
        private void ExpandAllChildNodes(TreeNode node)
        {
            try
            {
                if (node == null) return;

                // 展开当前节点
                node.Expand();

                // 递归展开所有子节点
                foreach (TreeNode childNode in node.Nodes)
                {
                    ExpandAllChildNodes(childNode);
                }
            }
            catch (Exception ex)
            {
                LogHelper.Error($"展开子节点失败: {ex.Message}", ex);
            }
        }

        /// <summary>
        /// 安全的递归展开指定节点下的所有子节点（不会触发BeforeExpand事件）
        /// </summary>
        /// <param name="node">要展开的节点</param>
        private void ExpandAllChildNodesSafe(TreeNode node)
        {
            try
            {
                if (node == null) return;

                // 直接展开所有子节点，不调用Expand()方法避免触发事件
                foreach (TreeNode childNode in node.Nodes)
                {
                    // 确保子节点已加载（如果需要的话）
                    if (childNode.Nodes.Count == 0 && !childNode.IsExpanded)
                    {
                        childNode.Expand(); // 这里可能会触发BeforeExpand，但因为我们已经设置了_isExpanding标志，所以是安全的
                    }

                    // 递归展开所有子节点
                    ExpandAllChildNodesSafe(childNode);
                }
            }
            catch (Exception ex)
            {
                LogHelper.Error($"安全展开子节点失败: {ex.Message}", ex);
            }
        }

        /// <summary>
        /// TreeView鼠标移动事件（已禁用提示标签功能）
        /// </summary>
        private void FolderTreeView_MouseMove(object sender, MouseEventArgs e)
        {
            // 注释掉提示标签功能，不再显示鼠标悬停提示
            // 如果需要重新启用，可以取消下面的注释

            /*
            try
            {
                TreeNode node = folderTreeView.GetNodeAt(e.X, e.Y);
                if (node != null)
                {
                    string folderPath = GetFullFolderPath(node);
                    if (!string.IsNullOrEmpty(folderPath))
                    {
                        folderTreeViewToolTip.SetToolTip(folderTreeView, folderPath);
                    }
                }
                else
                {
                    folderTreeView.ToolTip.SetToolTip(folderTreeView, "");
                }
            }
            catch (Exception ex)
            {
                LogHelper.Error($"TreeView鼠标移动事件处理失败: {ex.Message}", ex);
            }
            */
        }

        /// <summary>
        /// 设置颜色模式按钮的图标和文本
        /// </summary>
        private void SetColorModeButtonWithIcon(string colorMode)
        {
            try
            {
                if (colorModeButton == null) return;

                // 直接设置文字和颜色，不使用SVG图标
                SetColorModeButtonWithEmoji(colorMode);

                LogHelper.Debug($"已设置颜色模式按钮，颜色模式: {colorMode}");
            }
            catch (Exception ex)
            {
                LogHelper.Error($"设置颜色模式按钮失败: {ex.Message}", ex);
                // 出错时只显示纯文本
                if (colorModeButton != null)
                {
                    colorModeButton.Text = colorMode;
                    colorModeButton.ForeColor = Color.Black;
                }
            }
        }

        /// <summary>
        /// 设置颜色模式按钮的文本和样式
        /// </summary>
        private void SetColorModeButtonWithEmoji(string colorMode)
        {
            try
            {
                if (colorModeButton == null) return;

                // 获取当前主题的文字颜色
                var themeManager = ServiceLocator.Instance.GetThemeManager();
                var theme = themeManager?.GetCurrentTheme();
                Color textColor = theme?.TextPrimary ?? Color.Black;

                // 设置按钮类型为默认，避免默认的主题颜色干扰
                colorModeButton.Type = AntdUI.TTypeMini.Default;
                colorModeButton.Ghost = true; // 启用ghost模式，透明背景
                
                if (colorMode == "彩色")
                {
                    colorModeButton.Text = "彩色"; // 只显示中文文字
                    colorModeButton.ForeColor = textColor; // 使用主题文字颜色
                    colorModeButton.DefaultBorderColor = Color.Red; // 彩色模式显示红色边框
                }
                else
                {
                    colorModeButton.Text = "黑白"; // 只显示中文文字
                    colorModeButton.ForeColor = textColor; // 使用主题文字颜色
                    colorModeButton.DefaultBorderColor = Color.Green; // 黑白模式显示绿色边框
                }

                LogHelper.Debug($"已设置颜色模式按钮: {colorModeButton.Text}, 颜色模式: {colorMode}");
            }
            catch (Exception ex)
            {
                LogHelper.Error($"设置颜色模式按钮失败: {ex.Message}", ex);
                if (colorModeButton != null)
                {
                    colorModeButton.Text = colorMode;
                    colorModeButton.ForeColor = Color.Black; // 出错时使用默认黑色
                    colorModeButton.DefaultBorderColor = Color.Black; // 默认黑色边框
                }
            }
        }

        /// <summary>
        /// 获取节点的完整文件夹路径
        /// </summary>
        private string GetFullFolderPath(TreeNode node)
        {
            try
            {
                if (node == null) return "";

                // 从节点文本中提取文件夹名称（去掉图标部分）
                string folderName = node.Text;
                if (folderName.Contains(" "))
                {
                    int spaceIndex = folderName.IndexOf(' ');
                    folderName = folderName.Substring(spaceIndex + 1).Trim();
                }

                // 递归构建完整路径
                if (node.Parent == null)
                {
                    return folderName;
                }
                else
                {
                    string parentPath = GetFullFolderPath(node.Parent);
                    return string.IsNullOrEmpty(parentPath) ? folderName : Path.Combine(parentPath, folderName);
                }
            }
            catch (Exception ex)
            {
                LogHelper.Error($"获取文件夹路径失败: {ex.Message}", ex);
                return node.Text;
            }
        }

        /// <summary>
        /// TreeView节点自定义绘制事件，为不同层级显示不同颜色
        /// </summary>
        private void FolderTreeView_DrawNode(object sender, DrawTreeNodeEventArgs e)
        {
            try
            {
                // 获取节点层级
                int level = GetNodeLevel(e.Node);

                // 根据层级设置颜色
                Color textColor = GetLevelColor(level);
                Color backgroundColor = Color.Transparent;

                // 如果是选中状态，使用高亮背景色
                if ((e.State & TreeNodeStates.Selected) != 0)
                {
                    backgroundColor = Color.FromArgb(230, 244, 255); // 轻量蓝色选中态
                    textColor = Color.FromArgb(9, 88, 217);
                }
                else if ((e.State & TreeNodeStates.Hot) != 0)
                {
                    backgroundColor = Color.FromArgb(247, 249, 252);
                }

                // 绘制完整背景 - 覆盖整个节点区域，使用平滑的绘制方式
                if (backgroundColor != Color.Transparent)
                {
                    // 扩展背景区域到TreeView的完整宽度，包括图标区域
                    // 确保从TreeView的最左边开始到最右边结束
                    Rectangle fullBackgroundRect = new Rectangle(
                        0, // 从TreeView的最左边开始
                        e.Bounds.Y,
                        folderTreeView.Width, // 扩展到TreeView的最右边
                        e.Bounds.Height);

                    // 使用抗锯齿的平滑绘制
                    e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                    e.Graphics.FillRectangle(new SolidBrush(backgroundColor), fullBackgroundRect);
                    e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.Default;

                    // 🔧 修复：当绘制背景时，图标会被覆盖，因此需要手动重绘图标
                    // 图标位置计算：文本区域左侧 - 图标宽度 - 间距
                    if (folderTreeView.ImageList != null && folderTreeView.ImageList.Images.ContainsKey("folder"))
                    {
                        var image = folderTreeView.ImageList.Images["folder"];
                        // 通常 TreeView 图标在文本左侧，ImageSize=14
                        // 偏移量估算：e.Bounds.X 是文本起始X，System通常留出3-4px间距
                        int imageX = e.Bounds.X - 14 - 3;
                        int imageY = e.Bounds.Y + (e.Bounds.Height - image.Height) / 2;
                        
                        // 确保绘制位置有效
                        if (imageX >= 0)
                        {
                            e.Graphics.DrawImage(image, imageX, imageY, image.Width, image.Height);
                        }
                    }

                    // 3. 绘制展开/折叠图标 (如果有子节点) - 修复高亮时加减号不可见问题
                    if (e.Node.Nodes.Count > 0)
                    {
                        // 估算位置：在文件夹图标更左侧
                        // 文件夹图标 approx at: e.Bounds.X - 17
                        // 加减号 size 9x9, gap approx 12-15
                        int glyphSize = 9;
                        int glyphX = e.Bounds.X - 14 - 3 - 14; 
                        int glyphY = e.Bounds.Y + (e.Bounds.Height - glyphSize) / 2;

                        // 仅当位置在可视范围内时绘制
                        if (glyphX >= 0)
                        {
                            using (var pen = new Pen(textColor)) // 使用当前文本色（选中时为白色）
                            {
                                // 绘制边框
                                e.Graphics.DrawRectangle(pen, glyphX, glyphY, glyphSize, glyphSize);
                                
                                // 绘制横线 (-)
                                int midY = glyphY + glyphSize / 2;
                                e.Graphics.DrawLine(pen, glyphX + 2, midY, glyphX + glyphSize - 2, midY);
                                
                                // 绘制竖线 (|) - 仅在折叠时
                                if (!e.Node.IsExpanded)
                                {
                                    int midX = glyphX + glyphSize / 2;
                                    e.Graphics.DrawLine(pen, midX, glyphY + 2, midX, glyphY + glyphSize - 2);
                                }
                            }
                        }
                    }
                }

                // 设置文本格式 - 使用更好的文本格式选项避免截断
                TextFormatFlags flags = TextFormatFlags.Left | TextFormatFlags.VerticalCenter |
                                       TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix;

                // 启用文本渲染的抗锯齿效果，使文字更加平滑
                e.Graphics.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;

                // 2. 绘制文本
                // 修复：移除额外的 textOffset，e.Bounds.X 已经是正确的文本起始位置
                // 添加微小偏移量微调
                int textOffset = 2; 
                Rectangle textRect = new Rectangle(
                    e.Bounds.X + textOffset, 
                    e.Bounds.Y, 
                    Math.Max(e.Bounds.Width - textOffset, 100), 
                    e.Bounds.Height);

                TextRenderer.DrawText(e.Graphics, e.Node.Text, e.Node.NodeFont,
                    textRect, textColor, backgroundColor, flags);

                // 移除焦点矩形绘制，避免切换时的闪烁效果
                // 只在需要时进行自定义绘制，保持原生点击行为
                e.DrawDefault = false;
            }
            catch (Exception ex)
            {
                LogHelper.Error($"TreeView节点绘制失败: {ex.Message}", ex);
                e.DrawDefault = true; // 出错时使用默认绘制
            }
        }

        /// <summary>
        /// 获取节点层级深度
        /// </summary>
        private int GetNodeLevel(TreeNode node)
        {
            int level = 0;
            TreeNode current = node;
            while (current.Parent != null)
            {
                level++;
                current = current.Parent;
            }
            return level;
        }

        /// <summary>
        /// 根据层级获取对应的颜色
        /// </summary>
        private Color GetLevelColor(int level)
        {
            // 定义层级颜色方案（从深到浅的渐变色）
            switch (level)
            {
                case 0: // 根节点 - 深蓝色
                    return Color.FromArgb(0, 120, 215);
                case 1: // 一级子节点 - 蓝色
                    return Color.FromArgb(0, 150, 136);
                case 2: // 二级子节点 - 青色
                    return Color.FromArgb(0, 180, 216);
                case 3: // 三级子节点 - 浅青色
                    return Color.FromArgb(102, 187, 106);
                case 4: // 四级子节点 - 绿色
                    return Color.FromArgb(139, 195, 74);
                case 5: // 五级子节点 - 黄绿色
                    return Color.FromArgb(175, 180, 43);
                default: // 更深层级 - 灰色
                    return Color.FromArgb(150, 150, 150);
            }
        }

        /// <summary>
        /// 根据层级获取对应的图标
        /// </summary>
        private string GetLevelIcon(int level)
        {
            // 定义层级图标方案，使用不同的emoji图标来区分层级
            switch (level)
            {
                case 0: // 根节点
                    return "🏠";
                case 1: // 一级子节点
                    return "📁";
                case 2: // 二级子节点
                    return "📂";
                case 3: // 三级子节点
                    return "🗂️";
                case 4: // 四级子节点
                    return "🗄️";
                case 5: // 五级子节点
                    return "📋";
                default: // 更深层级
                    return "📄";
            }
        }

        /// <summary>
        /// 设置导出路径
        /// </summary>
        public bool SetExportPath(string path)
        {
            try
            {
                if (Directory.Exists(path))
                {
                    SelectNodeByPath(folderTreeView, path);
                    SelectedExportPath = path;
                    SaveSelectedExportPath();
                    SyncOutputPathDisplay();
                    return true;
                }
                return false;
            }
            catch (Exception ex)
            {
                LogHelper.Error($"设置导出路径失败: {ex.Message}", ex);
                return false;
            }
        }

        #region 标识页功能
        
        /// <summary>
        /// 生成标识页文字内容，根据SettingsForm中chkLstTextItems的规则
        /// </summary>
        /// <returns>标识页文字内容</returns>
        public string GenerateIdentifierPageContent()
        {
            try
            {
                LogHelper.Debug($"[标识页调试] 开始生成标识页内容");
                LogHelper.Debug($"[标识页调试] _regexResult = '{_regexResult}'");
                LogHelper.Debug($"[标识页调试] OrderNumber = '{OrderNumber}'");
                LogHelper.Debug($"[标识页调试] SelectedMaterial = '{SelectedMaterial}'");
                LogHelper.Debug($"[标识页调试] Quantity = {Quantity}");
                LogHelper.Debug($"[标识页调试] FilmType = '{FilmType}'");
                LogHelper.Debug($"[标识页调试] AdjustedDimensions = '{AdjustedDimensions}'");
                LogHelper.Debug($"[标识页调试] SerialNumber = '{SerialNumber}'");

                List<string> selectedTextItems = GetSelectedTextItemsFromSettings();
                LogHelper.Debug($"[标识页调试] 选中的文字项数量: {selectedTextItems?.Count ?? 0}");
                
                if (selectedTextItems != null)
                {
                    foreach (string item in selectedTextItems)
                    {
                        LogHelper.Debug($"[标识页调试] 选中的文字项: '{item}'");
                    }
                }

                if (selectedTextItems == null || selectedTextItems.Count == 0)
                {
                    LogHelper.Debug("没有选中的文字项，生成空白标识页");
                    return "";
                }

                List<string> contentParts = new List<string>();
                string separator = AppSettings.Separator ?? "";
                LogHelper.Debug($"[标识页调试] 使用分隔符: '{separator}'{(string.IsNullOrEmpty(separator) ? " (空分隔符)" : "")}");

                foreach (string item in selectedTextItems)
                {
                    string part = GetTextContentByItemName(item);
                    LogHelper.Debug($"[标识页调试] 文字项 '{item}' -> 内容: '{part}'");
                    if (!string.IsNullOrEmpty(part))
                    {
                        contentParts.Add(part);
                    }
                }

                string content = string.Join(separator, contentParts);
                LogHelper.Debug($"生成标识页内容: '{content}' (长度: {content?.Length ?? 0})");
                return content;
            }
            catch (Exception ex)
            {
                LogHelper.Error($"生成标识页内容失败: {ex.Message}", ex);
                return "";
            }
        }

/// <summary>
        /// 设置正则结果（用于标识页内容生成）
        /// </summary>
        /// <param name="regexResult">正则表达式处理结果</param>
        public void SetRegexResult(string regexResult)
        {
            _regexResult = regexResult;
            LogHelper.Debug($"[标识页调试] 更新_regexResult为: '{_regexResult}'");
        }

        /// <summary>
        /// 从SettingsForm获取选中的文字项
        /// </summary>
        private List<string> GetSelectedTextItemsFromSettings()
        {
            try
            {
                // 从应用设置加载保存的文字项
                string savedItems = AppSettings.Get("TextItems") as string;
                if (string.IsNullOrEmpty(savedItems))
                {
                    // 返回默认文字项
                    return new List<string> { "正则结果", "订单号", "材料", "数量", "工艺", "尺寸", "序号" };
                }

                List<string> selectedItems = new List<string>();
                string[] items = savedItems.Split(new[] { '|' }, StringSplitOptions.RemoveEmptyEntries);

                // 确保数组长度为偶数（每项+状态）
                if (items.Length % 2 == 0)
                {
                    for (int i = 0; i < items.Length; i += 2)
                    {
                        string itemText = items[i];
                        bool isChecked = items[i + 1] == "True";
                        if (isChecked)
                        {
                            selectedItems.Add(itemText);
                        }
                    }
                }

                return selectedItems;
            }
            catch (Exception ex)
            {
                LogHelper.Error($"获取选中文字项失败: {ex.Message}", ex);
                return new List<string> { "正则结果", "订单号", "材料", "数量", "工艺", "尺寸", "序号" };
            }
        }

        /// <summary>
        /// 根据项目名称获取对应的文字内容
        /// </summary>
        private string GetTextContentByItemName(string itemName)
        {
            try
            {
                switch (itemName)
                {
                    case "正则结果":
                        // 在正则结果中查找并替换材料名称为带空格的格式
                        string regexResult = _regexResult ?? "";
                        if (!string.IsNullOrEmpty(regexResult))
                        {
                            // 替换常见的材料名称为带空格的格式
                            regexResult = regexResult.Replace("PVC材料", "PVC 材料")
                                                          .Replace("PET材料", "PET 材料")
                                                          .Replace("PP材料", "PP 材料")
                                                          .Replace("PE材料", "PE 材料")
                                                          .Replace("ABS材料", "ABS 材料")
                                                          .Replace("PC材料", "PC 材料")
                                                          .Replace("亚克力材料", "亚克力 材料")
                                                          .Replace("铝板材料", "铝板 材料")
                                                          .Replace("不锈钢材料", "不锈钢 材料");
                        }
                        return regexResult;
                    case "订单号":
                        return OrderNumber ?? "";
                    case "材料":
                        // 返回材料的显示文本而不是代码
                        return GetMaterialDisplayText(SelectedMaterial) ?? "";
                    case "数量":
                        return Quantity?.ToString() ?? "";
                    case "工艺":
                        // 工艺字段应该包含颜色模式和膜类型
                        string colorMode = ColorMode ?? "";
                        string filmType = FilmType ?? "";

                        if (!string.IsNullOrEmpty(colorMode) && !string.IsNullOrEmpty(filmType))
                        {
                            return colorMode + filmType;
                        }
                        else if (!string.IsNullOrEmpty(filmType))
                        {
                            return filmType;
                        }
                        else
                        {
                            return colorMode;
                        }
                    case "尺寸":
                        return AdjustedDimensions ?? "";
                    case "序号":
                        return SerialNumber ?? "";
                    case "列组合":
                        // 检查是否有列组合数据，如果没有就返回空字符串跳过显示
                        if (MatchedRows != null && MatchedRows.Count > 0)
                        {
                            // 有列组合数据时，返回序号
                            return SerialNumber ?? "";
                        }
                        else
                        {
                            // 没有列组合数据时，返回空字符串，这样在标识页内容生成时会被跳过
                            return "";
                        }
                    default:
                        return "";
                }
            }
            catch (Exception ex)
            {
                LogHelper.Error($"获取文字内容失败 [{itemName}]: {ex.Message}", ex);
                return "";
            }
        }

/// <summary>
        /// 获取材料的显示文本（带空格的格式化名称）
        /// </summary>
        /// <param name="materialCode">材料代码</param>
        /// <returns>格式化的材料显示文本</returns>
        private string GetMaterialDisplayText(string materialCode)
        {
            if (string.IsNullOrEmpty(materialCode))
                return "";

            // 根据材料代码返回对应的显示文本
            switch (materialCode.ToLower())
            {
                case "ulyy":
                    return "氯氧铝";
                case "50#yy":
                    return "50# 亚银";
                case "100#yy":
                    return "100# 亚银";
                case "b":
                    return "哑光白";
                case "kyb":
                    return "抗油白";
                case "hc":
                    return "透明";
                case "kyhc":
                    return "抗油透明";
                case "tm":
                    return "透明膜";
                case "kytm":
                    return "抗油透明膜";
                case "gy":
                    return "光银";
                case "ls":
                    return "镭射";
                case "ltb":
                    return "离型白";
                case "alb":
                    return "亚力白";
                case "ltyy":
                    return "离型亚银";
                case "zdb":
                    return "哑光白底";
                case "np":
                    return "耐品";
                case "pet":
                    return "PET 材料";
                case "lthc":
                    return "铝箔";
                case "dxjhc":
                    return "电解铝箔";
                default:
                    // 如果代码对应到按钮，尝试获取按钮的显示文本
                    return GetMaterialButtonText(materialCode);
            }
        }

        /// <summary>
        /// 根据材料代码获取对应按钮的显示文本
        /// </summary>
        /// <param name="materialCode">材料代码</param>
        /// <returns>按钮显示文本</returns>
        private string GetMaterialButtonText(string materialCode)
        {
            try
            {
                // 检查材料按钮文本，这里使用我们之前修复的按钮文本
                switch (materialCode.ToLower())
                {
                    case "ulyy":
                        return materialButton1?.Text?.Replace("材料", "").Trim() ?? "氯氧铝";
                    case "kyb":
                        return materialButton2?.Text?.Replace("材料", "").Trim() ?? "抗油白";
                    case "hc":
                        return materialButton3?.Text?.Replace("材料", "").Trim() ?? "透明";
                    case "kyhc":
                        return materialButton4?.Text?.Replace("材料", "").Trim() ?? "抗油透明";
                    case "tm":
                        return materialButton5?.Text?.Replace("材料", "").Trim() ?? "透明膜";
                    case "gy":
                        return materialButton6?.Text?.Replace("材料", "").Trim() ?? "光银";
                    case "ls":
                        return materialButton7?.Text?.Replace("材料", "").Trim() ?? "镭射";
                    case "np":
                        return materialButton8?.Text?.Replace("材料", "").Trim() ?? "耐品";
                    case "pet":
                        return materialButton9?.Text?.Replace("材料", "").Trim() ?? "PET 材料";
                    default:
                        return materialCode; // 返回原始代码
                }
            }
            catch (Exception ex)
            {
                LogHelper.Error($"获取材料按钮文本失败 [{materialCode}]: {ex.Message}", ex);
                return materialCode;
            }
        }
        
        /// <summary>
        /// 根据项目类型生成对应内容
        /// </summary>
        private string GenerateContentPart(string itemType)
        {
            // 简化版本：暂时返回空字符串
            // 等空白页功能正常后再重新启用文字生成功能
            return "";
        }
        
        #endregion



        
        private void tree1_SelectChanged(object sender, TreeSelectEventArgs e)
        {

        }

        private void radiusTextBox_TextChanged_1(object sender, EventArgs e)
        {

        }

                private void cyberSwitch1_Load(object sender, EventArgs e)
        {

        }

        private void confirmButton_Click_1(object sender, EventArgs e)
        {

        }

        private void cancelButton_Click_1(object sender, EventArgs e)
        {

        }

        #region 排版功能

        /// <summary>
        /// 初始化排版控件
        /// </summary>
        private void InitializeImpositionControls()
        {
            try
            {
                // 设置默认值
                if (enableImpositionCheckbox != null)
                {
                    enableImpositionCheckbox.Checked = AppSettings.MaterialFormImpositionEnabled;
                }

                if (flatSheetRadioButton != null && rollMaterialRadioButton != null)
                {
                    flatSheetRadioButton.Checked = true; // 默认平张材料
                    rollMaterialRadioButton.Checked = false;
                    _forceRotationEnabled = false; // 重置强制旋转标志
                }

                if (continuousLayoutRadioButton != null && foldingLayoutRadioButton != null)
                {
                    continuousLayoutRadioButton.Checked = true; // 默认连拼模式
                    foldingLayoutRadioButton.Checked = false;
                }

                // 清空布局显示
                ClearLayoutDisplay();

                LogHelper.Debug("[MaterialSelectFormModern] 排版控件初始化完成");
            }
            catch (Exception ex)
            {
                LogHelper.Error($"[MaterialSelectFormModern] 初始化排版控件时发生错误: {ex.Message}");
            }
        }

        /// <summary>
        /// 设置排版控件事件处理器
        /// </summary>
        private void SetupImpositionEventHandlers()
        {
            try
            {
                // 启用排版复选框事件
                if (enableImpositionCheckbox != null)
                {
                    enableImpositionCheckbox.CheckedChanged += OnImpositionSettingsChanged;
                }

                // 材料类型单选按钮事件
                if (flatSheetRadioButton != null)
                {
                    flatSheetRadioButton.CheckedChanged += OnImpositionSettingsChanged;
                }

                if (rollMaterialRadioButton != null)
                {
                    rollMaterialRadioButton.CheckedChanged += OnImpositionSettingsChanged;
                }

                // 排版模式单选按钮事件
                if (continuousLayoutRadioButton != null)
                {
                    continuousLayoutRadioButton.CheckedChanged += OnImpositionSettingsChanged;
                }

                if (foldingLayoutRadioButton != null)
                {
                    foldingLayoutRadioButton.CheckedChanged += OnImpositionSettingsChanged;
                }

                LogHelper.Debug("[MaterialSelectFormModern] 排版控件事件处理器设置完成");
            }
            catch (Exception ex)
            {
                LogHelper.Error($"[MaterialSelectFormModern] 设置排版控件事件处理器时发生错误: {ex.Message}");
            }
        }

        /// <summary>
        /// 排版设置变更事件处理
        /// </summary>
        private void OnImpositionSettingsChanged(object sender, EventArgs e)
        {
            try
            {
                if ((sender == flatSheetRadioButton && flatSheetRadioButton?.Checked == true) ||
                    (sender == rollMaterialRadioButton && rollMaterialRadioButton?.Checked == true))
                {
                    EnsureTemporaryImpositionParameters();
                    _temporaryImpositionParameters = _temporaryImpositionParameters.ForMaterial(flatSheetRadioButton?.Checked == true);
                    _isUpdatingLayoutInputs = true;
                    if (_rowsInput != null) _rowsInput.Text = _temporaryImpositionParameters.RequestedRows > 0 ? _temporaryImpositionParameters.RequestedRows.ToString() : "";
                    if (_columnsInput != null) _columnsInput.Text = _temporaryImpositionParameters.RequestedColumns > 0 ? _temporaryImpositionParameters.RequestedColumns.ToString() : "";
                    _isUpdatingLayoutInputs = false;
                }
                // 当任何排版设置改变时，自动重新计算并更新显示
                if (enableImpositionCheckbox != null && enableImpositionCheckbox.Checked)
                {
                    _ = CalculateAndUpdateLayout();
                }
                else
                {
                    // 如果禁用排版，清空显示
                    ClearLayoutDisplay();
                }

                SyncCurrentSelectionsToActiveGroup();
                LogHelper.Debug("[MaterialSelectFormModern] 排版设置已更新");
                pnlPillRotation?.Invalidate();
            }
            catch (Exception ex)
            {
                LogHelper.Error($"[MaterialSelectFormModern] 处理排版设置变更时发生错误: {ex.Message}");
            }
        }

        /// <summary>
        /// 异步计算并更新布局显示
        /// </summary>
        private async Task CalculateAndUpdateLayout()
        {
            int calculationRevision = System.Threading.Interlocked.Increment(ref _layoutCalculationRevision);
            try
            {
                // 防抖处理 - 等待一段时间避免频繁计算
                await Task.Delay(200);
                if (IsDisposed || Disposing || calculationRevision != _layoutCalculationRevision ||
                    enableImpositionCheckbox?.Checked != true) return;

                if (InvokeRequired)
                {
                    Invoke((Action)(async () => await CalculateAndUpdateLayout()));
                    return;
                }

                // 获取当前配置
                int pageBoxRevision = _pageBoxSelectionRevision;
                var config = GetCurrentImpositionConfiguration();
                if (config == null)
                {
                    LogHelper.Debug("[MaterialSelectFormModern] 无法获取当前排版配置");
                    return;
                }

                // 更新显示为计算中状态
                UpdateLayoutDisplay("计算中...");

                // 方案A：使用 ImpositionService.AnalyzePdfFileAsync 获取真实 PDF 信息（包括页面旋转角度）
                ImpositionPdfInfo pdfInfo = null;
                
                // 尝试获取PDF文件路径
                string pdfFilePath = null;
                if (!string.IsNullOrEmpty(_activeBatchPageBoxItem?.FilePath ?? CurrentFileName))
                {
                    // 使用当前文件名作为文件路径
                    pdfFilePath = _activeBatchPageBoxItem?.FilePath ?? CurrentFileName;
                    LogHelper.Debug($"[MaterialSelectFormModern] 使用当前文件路径: {pdfFilePath}");
                }

                if (!string.IsNullOrEmpty(pdfFilePath) && System.IO.File.Exists(pdfFilePath))
                {
                    try
                    {
                        // 方案A：调用 AnalyzePdfFileAsync 获取真实PDF信息
                        pdfInfo = await _impositionService.AnalyzePdfFileAsync(pdfFilePath,
                            SelectedPageBoxSource, SelectedPageBoxReferencePage);
                        if (IsDisposed || Disposing || pageBoxRevision != _pageBoxSelectionRevision || calculationRevision != _layoutCalculationRevision || enableImpositionCheckbox?.Checked != true) return;
                        
                        // 保存PDF的有效尺寸（根据PageRotation调整后的显示尺寸）
                        float rawWidth = 0;
                        float rawHeight = 0;
                        
                        // 优先使用裁剪框，其次MediaBox
                        if (pdfInfo.HasCropBox && pdfInfo.CropBoxWidth > 0 && pdfInfo.CropBoxHeight > 0)
                        {
                            rawWidth = pdfInfo.CropBoxWidth;
                            rawHeight = pdfInfo.CropBoxHeight;
                        }
                        else if (pdfInfo.FirstPageSize != null)
                        {
                            rawWidth = (float)pdfInfo.FirstPageSize.Width;
                            rawHeight = (float)pdfInfo.FirstPageSize.Height;
                        }
                        
                        // 根据PageRotation调整宽高（90°或270°时互换宽高）
                        if (pdfInfo.PageRotation == 90 || pdfInfo.PageRotation == 270)
                        {
                            // 旋转90°或270°时，宽高互换
                            _pdfOriginalWidth = (double)rawHeight;
                            _pdfOriginalHeight = (double)rawWidth;
                        }
                        else
                        {
                            // 0°或180°时，宽高不变
                            _pdfOriginalWidth = (double)rawWidth;
                            _pdfOriginalHeight = (double)rawHeight;
                        }
                        
                        LogHelper.Debug($"[排版分析] 成功获取PDF信息: 页面旋转={pdfInfo.PageRotation}°, 原始尺寸={rawWidth:F1}x{rawHeight:F1}mm(来源:{(pdfInfo.HasCropBox ? "裁剪框" : "MediaBox")}), 旋转后有效尺寸={_pdfOriginalWidth:F1}x{_pdfOriginalHeight:F1}mm");
                    }
                    catch (Exception ex)
                    {
                        LogHelper.Error($"[排版分析] 获取PDF信息失败: {ex.Message}", ex);
                        if (SelectedPageBoxSource != PdfPageBoxSource.Automatic) throw;
                        // 如果分析失败，使用备选方案（但记录警告）
                        LogHelper.Warn("[排版分析] 将使用备选方案（基于传入的PDF尺寸创建模拟PDF信息）");
                    }
                }
                else
                {
                    LogHelper.Warn($"[MaterialSelectFormModern] PDF文件路径无效或文件不存在: {pdfFilePath ?? "(null)"}");
                }

                // 如果未能获取真实 PDF 信息，使用备选方案（基于传入的PDF尺寸创建mock数据）
                if (pdfInfo == null)
                {
                    LogHelper.Debug($"[排版分析] 使用备选方案：基于传入尺寸 {_initialWidth}x{_initialHeight}mm 创建模拟 PDF 信息（无旋转角度信息）");
                    pdfInfo = new ImpositionPdfInfo
                    {
                        FilePath = "Demo.pdf",
                        FileName = "Demo.pdf",
                        PageCount = 1,
                        FirstPageSize = new Utils.PageSize { Width = (float)_initialWidth, Height = (float)_initialHeight },
                        CropBoxWidth = (float)_initialWidth,
                        CropBoxHeight = (float)_initialHeight,
                        HasCropBox = true,
                        PageRotation = 0, // 备选方案下缺少旋转角度信息
                        Errors = new List<Utils.PageBoxError>()
                    };
                }

                pdfInfo = ImpositionService.GetPdfInfoForOutputLayout(pdfInfo, GetIsShapeSelected(), SelectedPageBoxSource);

                // 使用实际的ImpositionService进行计算
                ImpositionResult result = null;

                // 页序复制与排版独立：布局只读取临时排版配置。
                if (config is FlatSheetConfiguration flatSheetConfig)
                    result = await _impositionService.CalculateFlatSheetLayoutAsync(flatSheetConfig, pdfInfo);
                else if (config is RollMaterialConfiguration rollMaterialConfig)
                    result = await _impositionService.CalculateRollMaterialLayoutAsync(rollMaterialConfig, pdfInfo);

                if (IsDisposed || Disposing || pageBoxRevision != _pageBoxSelectionRevision || calculationRevision != _layoutCalculationRevision || enableImpositionCheckbox?.Checked != true) return;
                if (result != null)
                {
                    // 保存当前排版计算结果
                    _currentImpositionResult = result;

                    // 更新布局计算结果缓存，用于重命名功能（根据用户选择的类型）
                    if (config is FlatSheetConfiguration)
                    {
                        LayoutResultsCache.UpdateFlatSheetLayoutResults(result.Rows, result.Columns);
                    }
                    else if (config is RollMaterialConfiguration)
                    {
                        LayoutResultsCache.UpdateRollMaterialLayoutResults(result.Rows, result.Columns);
                    }

                    // 更新显示实际计算结果
                    UpdateLayoutDisplay(result);
                    LogHelper.Debug($"[MaterialSelectFormModern] 布局计算完成: {result.Rows}x{result.Columns}, 利用率: {result.SpaceUtilization:F1}%, 旋转角度: {result.RotationAngle}°");

                    // 计算两种布局数并缓存（用于平张列和卷装列同时显示）
                    await CalculateBothLayoutTypesAsync(pdfInfo, pageBoxRevision, calculationRevision);
                }
                else
                {
                    UpdateLayoutDisplay("计算失败");
                    LogHelper.Warn("[MaterialSelectFormModern] 布局计算返回空结果");
                }
            }
            catch (Exception ex)
            {
                if (calculationRevision != _layoutCalculationRevision || IsDisposed || Disposing) return;
                LogHelper.Error($"[MaterialSelectFormModern] 计算布局时发生错误: {ex.Message}");
                if (InvokeRequired)
                {
                    Invoke((Action)(() =>
                    {
                        UpdateLayoutDisplay("计算错误");
                    }));
                }
                else
                {
                    UpdateLayoutDisplay("计算错误");
                }
            }
        }

        /// <summary>
        /// 计算平张和卷装两种布局类型并缓存结果
        /// 用于平张列和卷装列同时显示
        /// </summary>
        private async Task CalculateBothLayoutTypesAsync(ImpositionPdfInfo pdfInfo, int pageBoxRevision, int calculationRevision)
        {
            try
            {
                if (pdfInfo == null)
                    return;

                // 获取平张配置
                var flatSheetConfig = GetFlatSheetConfiguration();
                // 获取卷装配置
                var rollConfig = GetRollMaterialConfiguration();

                ImpositionResult flatSheetResult = null;
                ImpositionResult rollResult = null;

                // 并行计算两种布局
                if (flatSheetConfig != null)
                {
                    flatSheetResult = await _impositionService.CalculateFlatSheetLayoutAsync(flatSheetConfig, pdfInfo);
                }

                if (rollConfig != null)
                {
                    // 只对当前选中的卷装模式应用强制旋转设置
                    rollResult = await _impositionService.CalculateRollMaterialLayoutAsync(rollConfig, pdfInfo, default, GetCurrentRollRotationMode());
                }

                // 更新缓存
                if (IsDisposed || Disposing || pageBoxRevision != _pageBoxSelectionRevision || calculationRevision != _layoutCalculationRevision || enableImpositionCheckbox?.Checked != true) return;
                if (flatSheetResult != null && flatSheetResult.OptimalLayoutQuantity > 0)
                {
                    LayoutResultsCache.UpdateFlatSheetLayoutResults(flatSheetResult.Rows, flatSheetResult.Columns);
                    LogHelper.Debug($"[MaterialSelectFormModern] 平张布局计算完成: {flatSheetResult.Rows}x{flatSheetResult.Columns}={flatSheetResult.OptimalLayoutQuantity}");
                }
                else
                {
                    LayoutResultsCache.UpdateFlatSheetLayoutResults(0, 0);
                }

                if (rollResult != null && rollResult.OptimalLayoutQuantity > 0)
                {
                    LayoutResultsCache.UpdateRollMaterialLayoutResults(rollResult.Rows, rollResult.Columns);
                    LogHelper.Debug($"[MaterialSelectFormModern] 卷装布局计算完成: {rollResult.Rows}x{rollResult.Columns}={rollResult.OptimalLayoutQuantity}");
                }
                else
                {
                    LayoutResultsCache.UpdateRollMaterialLayoutResults(0, 0);
                }
            }
            catch (Exception ex)
            {
                LogHelper.Error($"[MaterialSelectFormModern] 计算两种布局类型时发生错误: {ex.Message}");
            }
        }

        /// <summary>
        /// 获取平张配置（从设置中加载）
        /// </summary>
        private FlatSheetConfiguration GetFlatSheetConfiguration()
        {
            try
            {
                EnsureTemporaryImpositionParameters();
                var effective = _temporaryImpositionParameters.EffectiveLayout(true);
                if ((effective.IsPaperSizeUnlocked || effective.PaperWidth > 0) && effective.PaperWidth > 0 && effective.PaperHeight > 0)
                {
                    return new FlatSheetConfiguration
                    {
                        RotationMode = GetCurrentRotationMode(true),
                        PaperWidth = effective.PaperWidth,
                        PaperHeight = effective.PaperHeight,
                        MarginTop = effective.MarginTop,
                        MarginBottom = effective.MarginBottom,
                        MarginLeft = effective.MarginLeft,
                        MarginRight = effective.MarginRight,
                        Rows = effective.RequestedRows,
                        Columns = effective.RequestedColumns,
                        LayoutMultiple = effective.IsLayoutMultipleEnabled ? effective.LayoutMultiple : 1,
                        LayoutMultipleDirection = effective.LayoutConstraintDirection ?? CopyMode.AutoByColumn
                    };
                }

                var paperWidthStr = AppSettings.Get("Imposition_PaperWidth") as string;
                var paperHeightStr = AppSettings.Get("Imposition_PaperHeight") as string;

                if (string.IsNullOrEmpty(paperWidthStr) || string.IsNullOrEmpty(paperHeightStr))
                    return null;

                var paperWidth = GetFloatValue(paperWidthStr, 0);
                var paperHeight = GetFloatValue(paperHeightStr, 0);

                if (paperWidth <= 0 || paperHeight <= 0)
                    return null;

                var marginTopStr = AppSettings.Get("Imposition_MarginTop") as string;
                var marginBottomStr = AppSettings.Get("Imposition_MarginBottom") as string;
                var marginLeftStr = AppSettings.Get("Imposition_MarginLeft") as string;
                var marginRightStr = AppSettings.Get("Imposition_MarginRight") as string;
                var rowsStr = AppSettings.Get("Imposition_Rows") as string;
                var columnsStr = AppSettings.Get("Imposition_Columns") as string;

                return new FlatSheetConfiguration
                {
                    RotationMode = GetCurrentRotationMode(true),
                    PaperWidth = paperWidth,
                    PaperHeight = paperHeight,
                    MarginTop = GetFloatValue(marginTopStr, 0),
                    MarginBottom = GetFloatValue(marginBottomStr, 0),
                    MarginLeft = GetFloatValue(marginLeftStr, 0),
                    MarginRight = GetFloatValue(marginRightStr, 0),
                    Rows = effective.RequestedRows,
                    Columns = effective.RequestedColumns,
                    LayoutMultiple = effective.IsLayoutMultipleEnabled ? effective.LayoutMultiple : 1,
                    LayoutMultipleDirection = effective.LayoutConstraintDirection ?? CopyMode.AutoByColumn
                };
            }
            catch (Exception ex)
            {
                LogHelper.Warn($"[MaterialSelectFormModern] 获取平张配置失败: {ex.Message}");
                return null;
            }
        }

        /// <summary>
        /// 获取卷装配置（从设置中加载）
        /// </summary>
        private RollMaterialConfiguration GetRollMaterialConfiguration()
        {
            try
            {
                EnsureTemporaryImpositionParameters();
                var effective = _temporaryImpositionParameters.EffectiveLayout(false);
                if ((effective.IsRollSizeUnlocked || effective.FixedWidth > 0) && effective.FixedWidth > 0 && effective.MinLength > 0)
                {
                    return new RollMaterialConfiguration
                    {
                        RotationMode = GetCurrentRotationMode(false),
                        FixedWidth = effective.FixedWidth,
                        MinLength = effective.MinLength,
                        MarginTop = effective.RollMarginTop,
                        MarginBottom = effective.RollMarginBottom,
                        MarginLeft = effective.RollMarginLeft,
                        MarginRight = effective.RollMarginRight,
                        UseExactRows = true,
                        Rows = effective.RequestedRows,
                        Columns = effective.RequestedColumns,
                        LayoutMultiple = effective.IsLayoutMultipleEnabled ? effective.LayoutMultiple : 1,
                        LayoutMultipleDirection = effective.LayoutConstraintDirection ?? CopyMode.AutoByColumn
                    };
                }

                var rollWidthStr = AppSettings.Get("Imposition_FixedWidth") as string;
                var minLengthStr = AppSettings.Get("Imposition_MinLength") as string;

                if (string.IsNullOrEmpty(rollWidthStr) || string.IsNullOrEmpty(minLengthStr))
                    return null;

                var rollWidth = GetFloatValue(rollWidthStr, 0);
                var minLength = GetFloatValue(minLengthStr, 0);

                if (rollWidth <= 0 || minLength <= 0)
                    return null;

                var marginTopStr = AppSettings.Get("Imposition_RollMarginTop") as string;
                var marginBottomStr = AppSettings.Get("Imposition_RollMarginBottom") as string;
                var marginLeftStr = AppSettings.Get("Imposition_RollMarginLeft") as string;
                var marginRightStr = AppSettings.Get("Imposition_RollMarginRight") as string;

                return new RollMaterialConfiguration
                {
                    RotationMode = GetCurrentRotationMode(false),
                    FixedWidth = rollWidth,
                    MinLength = minLength,
                    MarginTop = GetFloatValue(marginTopStr, 10f),
                    MarginBottom = GetFloatValue(marginBottomStr, 10f),
                    MarginLeft = GetFloatValue(marginLeftStr, 10f),
                    MarginRight = GetFloatValue(marginRightStr, 10f),
                    UseExactRows = true,
                    Rows = effective.RequestedRows,
                    Columns = effective.RequestedColumns,
                    LayoutMultiple = effective.IsLayoutMultipleEnabled ? effective.LayoutMultiple : 1,
                    LayoutMultipleDirection = effective.LayoutConstraintDirection ?? CopyMode.AutoByColumn
                };
            }
            catch (Exception ex)
            {
                LogHelper.Warn($"[MaterialSelectFormModern] 获取卷装配置失败: {ex.Message}");
                return null;
            }
        }

        /// <summary>
        /// 获取当前排版配置
        /// </summary>
        private object GetCurrentImpositionConfiguration()
        {
            try
            {
                if (!enableImpositionCheckbox?.Checked == true)
                {
                    return null;
                }

                var materialType = flatSheetRadioButton?.Checked == true ? "FlatSheet" : "RollMaterial";
                var layoutMode = continuousLayoutRadioButton?.Checked == true ? LayoutMode.Continuous : LayoutMode.Folding;

                LogHelper.Debug($"[MaterialSelectFormModern] 获取排版配置: {materialType}, {layoutMode}, PDF原始尺寸: {_initialWidth}x{_initialHeight}");

                if (materialType == "FlatSheet")
                {
                    EnsureTemporaryImpositionParameters();
                    if (_temporaryImpositionParameters.PaperWidth > 0 && _temporaryImpositionParameters.PaperHeight > 0)
                    {
                        return GetFlatSheetConfiguration();
                    }

                    // 印刷行业要求：必须从设置中明确加载平张纸张尺寸，不允许使用备选值
                    var paperWidthStr = AppSettings.Get("Imposition_PaperWidth") as string;
                    var paperHeightStr = AppSettings.Get("Imposition_PaperHeight") as string;

                    if (string.IsNullOrEmpty(paperWidthStr))
                    {
                        throw new InvalidOperationException("平张纸张宽度未设置！请在设置中明确配置纸张宽度。");
                    }
                    if (string.IsNullOrEmpty(paperHeightStr))
                    {
                        throw new InvalidOperationException("平张纸张高度未设置！请在设置中明确配置纸张高度。");
                    }

                    var paperWidth = GetFloatValue(paperWidthStr, 0);
                    var paperHeight = GetFloatValue(paperHeightStr, 0);

                    // 验证设置值的有效性
                    if (paperWidth <= 0)
                    {
                        throw new InvalidOperationException($"平张纸张宽度设置无效：{paperWidth}mm。请设置有效的纸张宽度。");
                    }
                    if (paperHeight <= 0)
                    {
                        throw new InvalidOperationException($"平张纸张高度设置无效：{paperHeight}mm。请设置有效的纸张高度。");
                    }

                    // 从设置中加载边距和行列配置
                    var marginTopStr = AppSettings.Get("Imposition_MarginTop") as string;
                    var marginBottomStr = AppSettings.Get("Imposition_MarginBottom") as string;
                    var marginLeftStr = AppSettings.Get("Imposition_MarginLeft") as string;
                    var marginRightStr = AppSettings.Get("Imposition_MarginRight") as string;
                    var rowsStr = AppSettings.Get("Imposition_Rows") as string;
                    var columnsStr = AppSettings.Get("Imposition_Columns") as string;

                    // 印刷行业要求：边距也必须明确设置，不允许使用默认值
                    if (string.IsNullOrEmpty(marginTopStr))
                        throw new InvalidOperationException("平张上边距未设置！请在设置中明确配置上边距。");
                    if (string.IsNullOrEmpty(marginBottomStr))
                        throw new InvalidOperationException("平张下边距未设置！请在设置中明确配置下边距。");
                    if (string.IsNullOrEmpty(marginLeftStr))
                        throw new InvalidOperationException("平张左边距未设置！请在设置中明确配置左边距。");
                    if (string.IsNullOrEmpty(marginRightStr))
                        throw new InvalidOperationException("平张右边距未设置！请在设置中明确配置右边距。");

                    return new FlatSheetConfiguration
                    {
                        RotationMode = GetCurrentRotationMode(true),
                        PaperWidth = paperWidth,
                        PaperHeight = paperHeight,
                        MarginTop = GetFloatValue(marginTopStr, 0),
                        MarginBottom = GetFloatValue(marginBottomStr, 0),
                        MarginLeft = GetFloatValue(marginLeftStr, 0),
                        MarginRight = GetFloatValue(marginRightStr, 0),
                        Rows = GetIntValue(rowsStr, 0),
                        Columns = GetIntValue(columnsStr, 0)
                    };
                }
                else
                {
                    EnsureTemporaryImpositionParameters();
                    if (_temporaryImpositionParameters.FixedWidth > 0 && _temporaryImpositionParameters.MinLength > 0)
                    {
                        return GetRollMaterialConfiguration();
                    }

                    // 从设置中加载卷装材料页面尺寸配置
                    var rollWidthStr = AppSettings.Get("Imposition_FixedWidth") as string;
                    var minLengthStr = AppSettings.Get("Imposition_MinLength") as string;

                    // 印刷行业要求：必须明确设置卷装材料尺寸，不允许使用备选值
                    if (string.IsNullOrEmpty(rollWidthStr))
                    {
                        throw new InvalidOperationException("卷装材料宽度未设置！请在设置中明确配置卷装宽度。");
                    }
                    if (string.IsNullOrEmpty(minLengthStr))
                    {
                        throw new InvalidOperationException("卷装材料最小长度未设置！请在设置中明确配置最小长度。");
                    }

                    var fixedWidth = GetFloatValue(rollWidthStr, 0);
                    var minLength = GetFloatValue(minLengthStr, 0);

                    // 验证设置值的有效性
                    if (fixedWidth <= 0)
                    {
                        throw new InvalidOperationException($"卷装材料宽度设置无效：{fixedWidth}mm。请设置有效的卷装宽度。");
                    }
                    if (minLength <= 0)
                    {
                        throw new InvalidOperationException($"卷装材料最小长度设置无效：{minLength}mm。请设置有效的最小长度。");
                    }

                    // 从设置中加载卷装专用边距和行列配置
                    var marginTopStr = AppSettings.Get("Imposition_RollMarginTop") as string;
                    var marginBottomStr = AppSettings.Get("Imposition_RollMarginBottom") as string;
                    var marginLeftStr = AppSettings.Get("Imposition_RollMarginLeft") as string;
                    var marginRightStr = AppSettings.Get("Imposition_RollMarginRight") as string;
                    var rowsStr = AppSettings.Get("Imposition_Rows") as string;
                    var columnsStr = AppSettings.Get("Imposition_Columns") as string;

                    return new RollMaterialConfiguration
                    {
                        RotationMode = GetCurrentRotationMode(false),
                        FixedWidth = fixedWidth,
                        MinLength = minLength,
                        MarginTop = GetFloatValue(marginTopStr, 10f),
                        MarginBottom = GetFloatValue(marginBottomStr, 10f),
                        MarginLeft = GetFloatValue(marginLeftStr, 10f),
                        MarginRight = GetFloatValue(marginRightStr, 10f),
                        Rows = GetIntValue(rowsStr, 0),
                        Columns = GetIntValue(columnsStr, 0)
                    };
                }
            }
            catch (Exception ex)
            {
                LogHelper.Error($"[MaterialSelectFormModern] 获取排版配置时发生错误: {ex.Message}");
                return null;
            }
        }

        /// <summary>
        /// 获取浮点数值
        /// </summary>
        private float GetFloatValue(string value, float defaultValue)
        {
            if (float.TryParse(value, out float result))
            {
                return result;
            }
            return defaultValue;
        }

        /// <summary>
        /// 获取整数值
        /// </summary>
        private int GetIntValue(string value, int defaultValue)
        {
            if (int.TryParse(value, out int result))
            {
                return result;
            }
            return defaultValue;
        }

        /// <summary>
        /// 获取材料宽度
        /// </summary>
        private float GetMaterialWidth()
        {
            try
            {
                // 印刷行业要求：必须从设置中明确加载卷装材料宽度，不允许使用备选值
                var rollWidthStr = AppSettings.Get("Imposition_FixedWidth") as string;

                if (string.IsNullOrEmpty(rollWidthStr))
                {
                    throw new InvalidOperationException("卷装材料宽度未设置！请在设置中明确配置卷装宽度。");
                }

                if (!float.TryParse(rollWidthStr, out float savedWidth))
                {
                    throw new InvalidOperationException($"卷装材料宽度设置格式错误：'{rollWidthStr}'。请输入有效的数字。");
                }

                if (savedWidth <= 0)
                {
                    throw new InvalidOperationException($"卷装材料宽度设置无效：{savedWidth}mm。请设置大于0的有效宽度。");
                }

                LogHelper.Debug($"[MaterialSelectFormModern] 从设置加载卷装宽度: {savedWidth}mm");
                return savedWidth;
            }
            catch (Exception ex)
            {
                LogHelper.Error($"[MaterialSelectFormModern] 获取卷装材料宽度失败: {ex.Message}");
                throw; // 印刷行业要求：直接抛出异常，不允许使用备选值
            }
        }

        /// <summary>
        /// 获取材料高度
        /// </summary>
        private float GetMaterialHeight()
        {
            try
            {
                // 尝试从当前PDF文件尺寸获取基础高度，如果没有则使用默认值
                if (_initialHeight > 0)
                {
                    // 基于当前文件高度加上出血和边距计算材料高度
                    float baseHeight = (float)_initialHeight + (float)SelectedTetBleed * 2;
                    return Math.Max(baseHeight, 450f); // 最小450mm
                }

                // 使用默认材料高度
                return 450f;
            }
            catch (Exception ex)
            {
                LogHelper.Debug($"[MaterialSelectFormModern] 获取材料高度失败，使用默认值: {ex.Message}");
                return 450f;
            }
        }

        /// <summary>
        /// 获取材料长度（用于卷装材料）
        /// </summary>
        private float GetMaterialLength()
        {
            try
            {
                // 印刷行业要求：必须从设置中明确加载卷装材料最小长度，不允许使用备选值
                var minLengthStr = AppSettings.Get("Imposition_MinLength") as string;

                if (string.IsNullOrEmpty(minLengthStr))
                {
                    throw new InvalidOperationException("卷装材料最小长度未设置！请在设置中明确配置最小长度。");
                }

                if (!float.TryParse(minLengthStr, out float savedLength))
                {
                    throw new InvalidOperationException($"卷装材料最小长度设置格式错误：'{minLengthStr}'。请输入有效的数字。");
                }

                if (savedLength <= 0)
                {
                    throw new InvalidOperationException($"卷装材料最小长度设置无效：{savedLength}mm。请设置大于0的有效长度。");
                }

                LogHelper.Debug($"[MaterialSelectFormModern] 从设置加载卷装最小长度: {savedLength}mm");
                return savedLength;
            }
            catch (Exception ex)
            {
                LogHelper.Error($"[MaterialSelectFormModern] 获取卷装材料最小长度失败: {ex.Message}");
                throw; // 印刷行业要求：直接抛出异常，不允许使用备选值
            }
        }

        /// <summary>
        /// 获取当前出血值
        /// </summary>
        private float GetCurrentBleedValue()
        {
            try
            {
                return (float)SelectedTetBleed;
            }
            catch (Exception ex)
            {
                LogHelper.Debug($"[MaterialSelectFormModern] 获取出血值失败，使用默认值: {ex.Message}");
                return 2f;
            }
        }

        /// <summary>
        /// 获取当前间距值
        /// </summary>
        private float GetCurrentSpacingValue()
        {
            try
            {
                // 默认间距为0，可以根据需要添加界面控件来设置
                return 0f;
            }
            catch (Exception ex)
            {
                LogHelper.Debug($"[MaterialSelectFormModern] 获取间距值失败，使用默认值: {ex.Message}");
                return 0f;
            }
        }

        /// <summary>
        /// 更新布局显示
        /// </summary>
        private void UpdateLayoutDisplay(string status)
        {
            try
            {
                if (InvokeRequired)
                {
                    Invoke((Action)(() => UpdateLayoutDisplay(status)));
                    return;
                }

                UpdateLayoutInputsStatus(status);

                // 更新行数显示
                if (rowsDisplayLabel != null)
                {
                    rowsDisplayLabel.Text = status == "计算中..." ? "计算中..." : $"行数: {status}";
                }

                // 更新列数显示
                if (columnsDisplayLabel != null)
                {
                    columnsDisplayLabel.Text = status == "计算中..." ? "计算中..." : $"列数: {status}";
                }

                // 更新布局数量显示
                if (layoutCountDisplayLabel != null)
                {
                    layoutCountDisplayLabel.Text = status == "计算中..." ? "计算中..." : $"布局数量: {status}";
                }

                // 更新旋转角度显示（只在计算中时更新，其他情况保持原有值）
                if (rotationDisplayLabel != null)
                {
                    if (status == "计算中...")
                    {
                        rotationDisplayLabel.Text = "计算中...";
                    }
                    // 注意：其他情况不更新旋转角度，避免覆盖UpdateLayoutDisplay(ImpositionResult)设置的值
                }

                // 更新PDF页面尺寸显示
                var pdfSizeDisplayLabel = Controls.Find("pdfSizeDisplayLabel", true).FirstOrDefault() as AntdUI.Label;
                if (pdfSizeDisplayLabel != null)
                {
                    pdfSizeDisplayLabel.Text = status == "计算中..." ? "计算中..." : FormatPdfSize(_initialWidth, _initialHeight);
                }
            }
            catch (Exception ex)
            {
                LogHelper.Error($"[MaterialSelectFormModern] 更新布局显示时发生错误: {ex.Message}");
            }
        }

        /// <summary>
        /// 更新布局显示（完整版本）
        /// </summary>
        private void UpdateLayoutDisplay(string rows, string columns, string layoutCount)
        {
            try
            {
                if (InvokeRequired)
                {
                    Invoke((Action)(() => UpdateLayoutDisplay(rows, columns, layoutCount)));
                    return;
                }

                int.TryParse(rows, out int parsedRows);
                int.TryParse(columns, out int parsedCols);
                UpdateLayoutInputsDisplay(parsedRows, parsedCols);

                // 更新行数显示
                var rowsDisplayLabel = Controls.Find("rowsDisplayLabel", true).FirstOrDefault() as AntdUI.Label;
                if (rowsDisplayLabel != null)
                {
                    rowsDisplayLabel.Text = $"行数: {rows}";
                }

                // 更新列数显示
                var columnsDisplayLabel = Controls.Find("columnsDisplayLabel", true).FirstOrDefault() as AntdUI.Label;
                if (columnsDisplayLabel != null)
                {
                    columnsDisplayLabel.Text = $"列数: {columns}";
                }

                // 更新布局数量显示
                var layoutCountDisplayLabel = Controls.Find("layoutCountDisplayLabel", true).FirstOrDefault() as AntdUI.Label;
                if (layoutCountDisplayLabel != null)
                {
                    layoutCountDisplayLabel.Text = $"布局数量: {layoutCount}";
                }

                // 更新PDF页面尺寸显示（显示PDF的原始宽×高，用于验证布局计算是否正确）
                var pdfSizeDisplayLabel = Controls.Find("pdfSizeDisplayLabel", true).FirstOrDefault() as AntdUI.Label;
                if (pdfSizeDisplayLabel != null)
                {
                    // 使用PDF的原始宽高（未经"大数在前"处理）
                    if (_pdfOriginalWidth > 0 && _pdfOriginalHeight > 0)
                    {
                        pdfSizeDisplayLabel.Text = FormatPdfSize(_pdfOriginalWidth, _pdfOriginalHeight);
                    }
                    else
                    {
                        // 备选方案：如果没有获取到原始宽高，使用_initialWidth/_initialHeight
                        pdfSizeDisplayLabel.Text = FormatPdfSize(_initialWidth, _initialHeight);
                    }
                }
            }
            catch (Exception ex)
            {
                LogHelper.Error($"[MaterialSelectFormModern] 更新布局显示时发生错误: {ex.Message}");
            }
        }

        /// <summary>
        /// 更新布局显示 - 使用ImpositionResult对象
        /// </summary>
        private void UpdateLayoutDisplay(ImpositionResult result)
        {
            try
            {
                LogHelper.Debug($"[MaterialSelectFormModern] UpdateLayoutDisplay(ImpositionResult) 被调用: Success={result.Success}, RotationAngle={result.RotationAngle}, Rows={result.Rows}, Columns={result.Columns}, InvokeRequired={InvokeRequired}, ThreadId={System.Threading.Thread.CurrentThread.ManagedThreadId}");

                if (InvokeRequired)
                {
                    LogHelper.Debug("[MaterialSelectFormModern] 需要Invoke到UI线程执行UpdateLayoutDisplay");
                    Invoke((Action)(() => UpdateLayoutDisplay(result)));
                    return;
                }

                // 保存当前排版计算结果
                _currentImpositionResult = result;

                UpdateLayoutInputsDisplay(result.Rows, result.Columns);

                // 更新行数显示
                if (rowsDisplayLabel != null)
                {
                    rowsDisplayLabel.Text = $"行数: {result.Rows}";
                }

                // 更新列数显示
                if (columnsDisplayLabel != null)
                {
                    columnsDisplayLabel.Text = $"列数: {result.Columns}";
                }

                // 更新布局数量显示
                if (layoutCountDisplayLabel != null)
                {
                    layoutCountDisplayLabel.Text = $"布局数量: {result.OptimalLayoutQuantity}";
                }

                // 更新旋转角度显示
                if (rotationDisplayLabel != null)
                {
                    LogHelper.Debug($"[MaterialSelectFormModern] 更新旋转角度显示: RotationAngle={result.RotationAngle}, UseRotation={result.UseRotation}, ForceRotation={_forceRotationEnabled}, 在UI线程执行: {!InvokeRequired}");
                    var newText = $"旋转角度: {result.RotationAngle}°";
                    LogHelper.Debug($"[MaterialSelectFormModern] 设置rotationDisplayLabel.Text = '{newText}'");
                    rotationDisplayLabel.Text = newText;
                    LogHelper.Debug($"[MaterialSelectFormModern] rotationDisplayLabel.Text设置完成: '{rotationDisplayLabel.Text}'");
                }
                else
                {
                    LogHelper.Warn("[MaterialSelectFormModern] rotationDisplayLabel字段为null");
                }

                // 更新PDF页面尺寸显示（显示PDF的原始宽×高，用于验证布局计算是否正确）
                var pdfSizeDisplayLabel = Controls.Find("pdfSizeDisplayLabel", true).FirstOrDefault() as AntdUI.Label;
                if (pdfSizeDisplayLabel != null)
                {
                    // 使用PDF的原始宽高（未经"大数在前"处理）
                    if (_pdfOriginalWidth > 0 && _pdfOriginalHeight > 0)
                    {
                        pdfSizeDisplayLabel.Text = FormatPdfSize(_pdfOriginalWidth, _pdfOriginalHeight);
                    }
                    else
                    {
                        // 备选方案：如果没有获取到原始宽高，使用_initialWidth/_initialHeight
                        pdfSizeDisplayLabel.Text = FormatPdfSize(_initialWidth, _initialHeight);
                    }
                }

                // 显示计算结果验证和提示
                DisplayCalculationValidationAndTips(result);

                // 同步刷新 V5 纯净 6 宫格看板指标显示
                UpdateV5ImpositionDashboard();
            }
            catch (Exception ex)
            {
                LogHelper.Error($"[MaterialSelectFormModern] 更新布局显示时发生错误: {ex.Message}");
            }
        }

        /// <summary>
        /// 显示计算结果验证和提示信息
        /// </summary>
        private void DisplayCalculationValidationAndTips(ImpositionResult result)
        {
            try
            {
                // 记录布局计算描述信息
                if (!string.IsNullOrEmpty(result.Description))
                {
                    LogHelper.Debug($"[MaterialSelectFormModern] 布局计算描述: {result.Description}");
                }

                var tips = new List<string>();
                var validationMessages = new List<string>();

                // 基本成功性验证
                if (!result.Success)
                {
                    validationMessages.Add($"❌ 计算失败: {result.ErrorMessage}");
                }
                else
                {
                    validationMessages.Add("✅ 计算成功");
                }

                // 材料利用率分析
                if (result.SpaceUtilization < 50)
                {
                    tips.Add("⚠️ 材料利用率较低 (< 50%)，建议调整材料尺寸或布局参数");
                }
                else if (result.SpaceUtilization > 90)
                {
                    tips.Add("✅ 材料利用率优秀 (> 90%)");
                }
                else if (result.SpaceUtilization > 75)
                {
                    tips.Add("✅ 材料利用率良好 (> 75%)");
                }

                // 布局数量建议
                if (result.OptimalLayoutQuantity == 1)
                {
                    tips.Add("💡 当前布局每页只能放置1个页面，考虑使用更小的材料尺寸");
                }
                else if (result.OptimalLayoutQuantity >= 8)
                {
                    tips.Add("✅ 布局效率高，每页可放置多个页面");
                }

                // 行列配置建议
                if (result.Rows * result.Columns != result.OptimalLayoutQuantity)
                {
                    tips.Add($"📐 当前布局: {result.Rows}行 × {result.Columns}列 = {result.Rows * result.Columns}个位置");
                    tips.Add($"📊 实际使用: {result.OptimalLayoutQuantity}个页面");
                }

                // 材料类型相关提示
                var config = GetCurrentImpositionConfiguration();
                if (config is FlatSheetConfiguration)
                {
                    tips.Add("📄 平张模式: 适合标准尺寸的单页印刷");
                }
                else if (config is RollMaterialConfiguration)
                {
                    tips.Add("🔄 卷装模式: 适合大批量连续印刷");
                }

                // 显示所有提示信息
                if (validationMessages.Count > 0 || tips.Count > 0)
                {
                    var allMessages = new List<string>();
                    allMessages.AddRange(validationMessages);
                    allMessages.AddRange(tips);

                    LogHelper.Debug($"[MaterialSelectFormModern] 计算结果验证: {string.Join("; ", allMessages)}");

                    // 可以在这里添加UI显示逻辑，例如在状态栏或工具提示中显示这些信息
                    // 暂时通过日志输出，后续可以根据需要添加专门的显示控件
                }
            }
            catch (Exception ex)
            {
                LogHelper.Error($"[MaterialSelectFormModern] 显示计算结果验证时发生错误: {ex.Message}");
            }
        }

        /// <summary>
        /// 清空布局显示
        /// </summary>
        private void ClearLayoutDisplay()
        {
            try
            {
                if (InvokeRequired)
                {
                    Invoke((Action)(ClearLayoutDisplay));
                    return;
                }

                // 清空当前排版计算结果缓存，确保GetRows和GetColumns返回0
                _currentImpositionResult = null;

                UpdateLayoutInputsStatus("清空");

                // 更新行数显示
                var rowsDisplayLabel = Controls.Find("rowsDisplayLabel", true).FirstOrDefault() as AntdUI.Label;
                if (rowsDisplayLabel != null)
                {
                    rowsDisplayLabel.Text = "行数: —";
                }

                // 更新列数显示
                var columnsDisplayLabel = Controls.Find("columnsDisplayLabel", true).FirstOrDefault() as AntdUI.Label;
                if (columnsDisplayLabel != null)
                {
                    columnsDisplayLabel.Text = "列数: —";
                }

                // 更新布局数量显示
                var layoutCountDisplayLabel = Controls.Find("layoutCountDisplayLabel", true).FirstOrDefault() as AntdUI.Label;
                if (layoutCountDisplayLabel != null)
                {
                    layoutCountDisplayLabel.Text = "布局数量: —";
                }

                // 清空旋转角度显示
                var rotationDisplayLabel = Controls.Find("rotationDisplayLabel", true).FirstOrDefault() as AntdUI.Label;
                if (rotationDisplayLabel != null)
                {
                    rotationDisplayLabel.Text = "旋转角度: —";
                }

                // 清除布局结果缓存，防止它们在重命名结果中再次出现
                LayoutResultsCache.ClearLayoutResults();
            }
            catch (Exception ex)
            {
                LogHelper.Error($"[MaterialSelectFormModern] 清空布局显示时发生错误: {ex.Message}");
            }
        }

        private void RefreshImpositionAfterShapeChange(bool wasShapeSelected)
        {
            if (wasShapeSelected == _isShapeExplicitlySelected ||
                enableImpositionCheckbox?.Checked != true || SelectedPageBoxSource != PdfPageBoxSource.Automatic)
                return;

            // 等待新尺寸算完前禁止确认，避免提交上一次的行列数。
            ClearLayoutDisplay();
            _ = CalculateAndUpdateLayout();
        }

        /// <summary>
        /// 重新加载排版配置并更新显示
        /// </summary>
        public void ReloadImpositionConfiguration()
        {
            try
            {
                LogHelper.Debug("[MaterialSelectFormModern] 重新加载排版配置");

                // 如果启用了排版功能，触发布局重新计算
                if (enableImpositionCheckbox?.Checked == true)
                {
                    _ = CalculateAndUpdateLayout();
                }
            }
            catch (Exception ex)
            {
                LogHelper.Error($"[MaterialSelectFormModern] 重新加载排版配置时发生错误: {ex.Message}");
            }
        }

        /// <summary>
        /// 获取排版模式
        /// </summary>
        /// <returns>排版模式</returns>
        public LayoutMode GetLayoutMode()
        {
            if (continuousLayoutRadioButton != null && continuousLayoutRadioButton.Checked)
            {
                return LayoutMode.Continuous;
            }
            else if (foldingLayoutRadioButton != null && foldingLayoutRadioButton.Checked)
            {
                return LayoutMode.Folding;
            }
            return LayoutMode.Continuous; // 默认连拼模式
        }

        /// <summary>
        /// 获取布局数量（每纸页数）
        /// <summary>
        /// 获取布局数量（每纸页数）
        /// </summary>
        /// <returns>布局数量</returns>
        public int GetLayoutQuantity()
        {
            // 从排版计算结果中获取布局数量
            if (_currentImpositionResult != null)
            {
                return _currentImpositionResult.OptimalLayoutQuantity;
            }
            return 0;
        }

        /// <summary>
        /// 获取排版功能是否启用
        /// </summary>
        /// <returns>是否启用排版</returns>
        public bool GetIsImpositionEnabled()
        {
            return enableImpositionCheckbox?.Checked == true;
        }

        /// <summary>
        /// 获取一式N联联数
        /// </summary>
        /// <returns>联数（如果未启用一式N联则返回0）</returns>
        public int GetCopyCount()
        {
            return _isDuplicateLayoutEnabled && _copyType == CopyType.Layout ? _copyCount : 0;
        }

        /// <summary>
        /// 获取一式N联倍数方向
        /// </summary>
        /// <returns>倍数方向</returns>
        public CopyMode GetCopyMode()
        {
            return _copyMode;
        }

        /// <summary>
        /// 获取一式类型（联/份）
        /// </summary>
        /// <returns>一式类型</returns>
        public CopyType GetCopyType()
        {
            return _copyType;
        }

        /// <summary>
        /// 获取一式N份份数
        /// </summary>
        /// <returns>份数（如果未选择份模式则返回0）</returns>
        public int GetDuplicateCount()
        {
            return _isDuplicateLayoutEnabled && _copyType == CopyType.Duplicate ? _copyCount : 0;
        }

        /// <summary>
        /// 获取布局计算的行数
        /// </summary>
        /// <returns>行数，如果未计算则返回0</returns>
        public int GetRows()
        {
            // 从排版本计算结果中获取行数
            if (_currentImpositionResult != null)
            {
                return _currentImpositionResult.Rows;
            }
            return 0;
        }

        /// <summary>
        /// 获取布局计算的列数
        /// </summary>
        /// <returns>列数，如果未计算则返回0</returns>
        public int GetColumns()
        {
            // 从排版本计算结果中获取列数
            if (_currentImpositionResult != null)
            {
                return _currentImpositionResult.Columns;
            }
            return 0;
        }

        /// <summary>
        /// 获取页面旋转角度（从布局计算结果中）
        /// </summary>
        /// <returns>旋转角度（0°或270°）</returns>
        /// <summary>
        /// 获取本次使用的临时排版参数副本
        /// </summary>
        public TemporaryImpositionParameters GetTemporaryImpositionParameters()
        {
            EnsureTemporaryImpositionParameters();
            return _temporaryImpositionParameters?.Clone();
        }

        public int GetRotationAngle()
        {
            // 从排版计算结果中获取旋转角度
            if (_currentImpositionResult != null)
            {
                return _currentImpositionResult.RotationAngle;
            }
            return 0; // 默认不旋转
        }

        /// <summary>
        /// 保存排版控件状态到AppSettings
        /// </summary>
        private void SaveImpositionControlStates()
        {
            try
            {
                // 保存启用排版复选框状态
                if (enableImpositionCheckbox != null)
                {
                    AppSettings.EnableImpositionChecked = enableImpositionCheckbox.Checked;
                    LogHelper.Debug($"[MaterialSelectFormModern] 保存启用排版状态: {enableImpositionCheckbox.Checked}");
                }

                // 保存材料类型选择状态
                string materialType = "平张"; // 默认值
                if (flatSheetRadioButton != null && flatSheetRadioButton.Checked)
                {
                    materialType = "平张";
                }
                else if (rollMaterialRadioButton != null && rollMaterialRadioButton.Checked)
                {
                    materialType = "卷装";
                }
                AppSettings.LastMaterialType = materialType;
                LogHelper.Debug($"[MaterialSelectFormModern] 保存材料类型: {materialType}");

                // 保存排版模式选择状态
                string layoutMode = "连拼模式"; // 默认值
                if (continuousLayoutRadioButton != null && continuousLayoutRadioButton.Checked)
                {
                    layoutMode = "连拼模式";
                }
                else if (foldingLayoutRadioButton != null && foldingLayoutRadioButton.Checked)
                {
                    layoutMode = "折手模式";
                }
                AppSettings.LastLayoutMode = layoutMode;
                LogHelper.Debug($"[MaterialSelectFormModern] 保存排版模式: {layoutMode}");

                // 保存一式两联按钮状态
                AppSettings.Set("LastDuplicateLayoutEnabled", _isDuplicateLayoutEnabled);
                LogHelper.Debug($"[MaterialSelectFormModern] 保存一式两联状态: {_isDuplicateLayoutEnabled}");

                // 保存联数设置
                AppSettings.Set("LastCopyCount", _copyCount);
                LogHelper.Debug($"[MaterialSelectFormModern] 保存联数: {_copyCount}");

                // 保存倍数方向设置
                AppSettings.Set("LastCopyMode", (int)_copyMode);
                LogHelper.Debug($"[MaterialSelectFormModern] 保存倍数方向: {_copyMode}");

                // 保存一式类型设置（联/份）
                AppSettings.Set("LastCopyType", (int)_copyType);
                LogHelper.Debug($"[MaterialSelectFormModern] 保存一式类型: {_copyType}");

                // 保存设置到文件
                AppSettings.Save();
                LogHelper.Debug("[MaterialSelectFormModern] 排版控件状态已保存到AppSettings");
            }
            catch (Exception ex)
            {
                LogHelper.Error($"[MaterialSelectFormModern] 保存排版控件状态失败: {ex.Message}", ex);
            }
        }

        /// <summary>
        /// 从AppSettings加载排版控件状态
        /// </summary>
        private void LoadImpositionControlStates()
        {
            try
            {
                // 恢复启用排版复选框状态
                if (enableImpositionCheckbox != null)
                {
                    bool enableImposition = AppSettings.MaterialFormImpositionEnabled;
                    enableImpositionCheckbox.Checked = enableImposition;
                    LogHelper.Debug($"[MaterialSelectFormModern] 恢复启用排版状态: {enableImposition}");
                }

                // 恢复材料类型选择状态
                string materialType = AppSettings.LastMaterialType ?? "平张";
                if (flatSheetRadioButton != null && rollMaterialRadioButton != null)
                {
                    flatSheetRadioButton.Checked = (materialType == "平张");
                    rollMaterialRadioButton.Checked = (materialType == "卷装");
                    LogHelper.Debug($"[MaterialSelectFormModern] 恢复材料类型: {materialType}");
                }

                // 恢复排版模式选择状态
                string layoutMode = AppSettings.LastLayoutMode ?? "连拼模式";
                if (continuousLayoutRadioButton != null && foldingLayoutRadioButton != null)
                {
                    continuousLayoutRadioButton.Checked = (layoutMode == "连拼模式");
                    foldingLayoutRadioButton.Checked = (layoutMode == "折手模式");
                    LogHelper.Debug($"[MaterialSelectFormModern] 恢复排版模式: {layoutMode}");
                }

                // 恢复一式两联复选框状态
                var duplicateEnabledSetting = AppSettings.Get("LastDuplicateLayoutEnabled") as bool?;
                if (duplicateEnabledSetting.HasValue)
                {
                    _isDuplicateLayoutEnabled = duplicateEnabledSetting.Value;
                    LogHelper.Debug($"[MaterialSelectFormModern] 恢复一式两联状态: {_isDuplicateLayoutEnabled}");

                    // 更新复选框状态
                    if (duplicateLayoutCheckbox != null)
                    {
                        duplicateLayoutCheckbox.Checked = _isDuplicateLayoutEnabled;
                    }
                }

                // 恢复联数设置
                var copyCountSetting = AppSettings.Get("LastCopyCount") as int?;
                if (copyCountSetting.HasValue)
                {
                    _copyCount = copyCountSetting.Value;
                    if (copyCountNumericUpDown != null)
                    {
                        copyCountNumericUpDown.Value = _copyCount;
                    }
                    LogHelper.Debug($"[MaterialSelectFormModern] 恢复联数: {_copyCount}");
                }

                // 恢复倍数方向设置
                var copyModeSetting = AppSettings.Get("LastCopyMode") as int?;
                if (copyModeSetting.HasValue)
                {
                    _copyMode = (CopyMode)copyModeSetting.Value;
                    if (copyModeComboBox != null)
                    {
                        copyModeComboBox.SelectedIndex = (int)_copyMode;
                    }
                    LogHelper.Debug($"[MaterialSelectFormModern] 恢复倍数方向: {_copyMode}");
                }

                // 恢复一式类型设置（联/份）
                var copyTypeSetting = AppSettings.Get("LastCopyType") as int?;
                if (copyTypeSetting.HasValue)
                {
                    _copyType = (CopyType)copyTypeSetting.Value;
                    if (copyTypeComboBox != null)
                    {
                        copyTypeComboBox.SelectedIndex = (int)_copyType;
                    }
                    LogHelper.Debug($"[MaterialSelectFormModern] 恢复一式类型: {_copyType}");
                }

                EnsureTemporaryImpositionParameters();
                LogHelper.Debug("[MaterialSelectFormModern] 排版控件状态已从AppSettings恢复");
            }
            catch (Exception ex)
            {
                LogHelper.Error($"[MaterialSelectFormModern] 恢复排版控件状态失败: {ex.Message}", ex);
            }
        }

        /// <summary>
        /// 一式两联复选框选中状态改变事件处理
        /// </summary>
        private void DuplicateLayoutCheckbox_CheckedChanged(object sender, BoolEventArgs e)
        {
            try
            {
                // 从事件参数获取状态
                _isDuplicateLayoutEnabled = e.Value;

                // 更新联数和倍数方向控件的启用状态
                if (copyCountNumericUpDown != null)
                {
                    copyCountNumericUpDown.Enabled = _isDuplicateLayoutEnabled;
                }
                if (copyModeComboBox != null)
                {
                    copyModeComboBox.Enabled = _isDuplicateLayoutEnabled;
                }
                if (copyTypeComboBox != null)
                {
                    copyTypeComboBox.Enabled = _isDuplicateLayoutEnabled;
                }

                if (_isDuplicateLayoutEnabled)
                {
                    LogHelper.Info("[MaterialSelectFormModern] PDF页序重复已启用");
                }
                else
                {
                    LogHelper.Info("[MaterialSelectFormModern] PDF页序重复已关闭");
                }

                UpdateJoinGroupEnabledState(_isDuplicateLayoutEnabled);
                OnImpositionSettingsChanged(sender, EventArgs.Empty);
            }
            catch (Exception ex)
            {
                LogHelper.Error($"[MaterialSelectFormModern] 一式N联复选框状态改变事件处理错误: {ex.Message}", ex);
                MessageBox.Show($"PDF页序复制发生错误: {ex.Message}", "错误", MessageBoxButtons.OK, MessageBoxIcon.Error);

                // 出错时重置状态
                if (duplicateLayoutCheckbox != null)
                {
                    duplicateLayoutCheckbox.Checked = false;
                }
                _isDuplicateLayoutEnabled = false;
            }
        }

        /// <summary>
        /// 联数数值改变事件处理
        /// </summary>
        private void CopyCountNumericUpDown_ValueChanged(object sender, EventArgs e)
        {
            try
            {
                if (copyCountNumericUpDown != null)
                {
                    _copyCount = (int)copyCountNumericUpDown.Value;
                    UpdateCopyCountPillDisplay();
                    LogHelper.Debug($"[MaterialSelectFormModern] 联数已更改: {_copyCount}");

                    if (_isDuplicateLayoutEnabled)
                    {
                        OnImpositionSettingsChanged(sender, EventArgs.Empty);
                    }
                }
            }
            catch (Exception ex)
            {
                LogHelper.Error($"[MaterialSelectFormModern] 联数数值改变事件处理错误: {ex.Message}", ex);
            }
        }

        /// <summary>
        /// 倍数方向下拉框选择改变事件处理
        /// </summary>
        private void CopyModeComboBox_SelectedIndexChanged(object sender, EventArgs e)
        {
            try
            {
                if (copyModeComboBox != null)
                {
                    _copyMode = (CopyMode)copyModeComboBox.SelectedIndex;
                    string modeDesc = _copyMode switch
                    {
                        CopyMode.AutoByColumn => "自适应列",
                        CopyMode.AutoByRow => "自适应行",
                        CopyMode.FixedNoRotationByColumn => "不旋转列",
                        CopyMode.FixedNoRotationByRow => "不旋转行",
                        _ => "未知"
                    };
                    LogHelper.Debug($"[MaterialSelectFormModern] 倍数方向已更改: {modeDesc}");

                    // 如果一式N联模式已启用，重新计算布局
                    if (_isDuplicateLayoutEnabled && _copyType == CopyType.Layout)
                    {
                        OnImpositionSettingsChanged(sender, EventArgs.Empty);
                    }
                }
            }
            catch (Exception ex)
            {
                LogHelper.Error($"[MaterialSelectFormModern] 倍数方向选择改变事件处理错误: {ex.Message}", ex);
            }
        }

        /// <summary>
        /// 一式类型下拉框选择改变事件处理（联/份）
        /// </summary>
        private void CopyTypeComboBox_SelectedIndexChanged(object sender, EventArgs e)
        {
            try
            {
                if (copyTypeComboBox != null)
                {
                    _copyType = (CopyType)copyTypeComboBox.SelectedIndex;
                    UpdateCopyCountPillDisplay();
                    string typeDesc = _copyType == CopyType.Layout ? "联" : "份";
                    LogHelper.Debug($"[MaterialSelectFormModern] 一式类型已更改: {typeDesc}");

                    // 保存设置
                    AppSettings.Set("LastCopyType", (int)_copyType);

                    if (_isDuplicateLayoutEnabled)
                    {
                        OnImpositionSettingsChanged(sender, EventArgs.Empty);
                    }
                }
            }
            catch (Exception ex)
            {
                LogHelper.Error($"[MaterialSelectFormModern] 一式类型选择改变事件处理错误: {ex.Message}", ex);
            }
        }

        /// <summary>
        /// 卷装强制旋转标志
        /// </summary>
        private bool _forceRotationEnabled = false;

        /// <summary>
        /// 是否处于强制旋转状态
        /// </summary>
        public bool IsForceRotationEnabled => GetCurrentRotationMode() != RollRotationMode.Auto;

        /// <summary>
        /// 角度看板直达页面方向设置，避免点击结果值隐式切换策略。
        /// </summary>
        private void RotationDisplayLabel_Click(object sender, EventArgs e)
        {
            OpenTemporaryImpositionParameters(true);
        }

        private RollRotationMode? GetCurrentRollRotationMode()
        {
            return GetCurrentRotationMode(false);
        }

        #endregion

        #region PDF 预览功能

        /// <summary>
        /// 初始化 PDF 预览控件
        /// </summary>
        private void InitializePdfPreview()
        {
            try
            {
                // ✅ 移除了动画定时器（笠折叠定改为立即显示/隐藏）
                LogHelper.Debug("[PDF 预览] 控件初始化完成");
            }
            catch (Exception ex)
            {
                LogHelper.Error($"[PDF 预览] 初始化失败: {ex.Message}");
            }
        }

        /// <summary>
        /// 展开或折叠 PDF 预览状态（向下增加 245px 展开，收起时恢复基准高度，内容绝对不向上位移）
        /// </summary>
        public void TogglePreviewState(bool? expand = null)
        {
            try
            {
                if (expand.HasValue)
                {
                    if (_isPreviewExpanded == expand.Value) return;
                    _isPreviewExpanded = expand.Value;
                }
                else
                {
                    _isPreviewExpanded = !_isPreviewExpanded;
                }

                UpdateFormSizeBasedOnPreviewState();

                if (_isPreviewExpanded)
                {
                    if (!string.IsNullOrEmpty(_pendingPdfToLoad))
                    {
                        _ = TryLoadPendingPdf();
                        LogHelper.Debug("[PDF 预览] 展开时调用TryLoadPendingPdf");
                    }

                    this.BeginInvoke(new Action(async () =>
                    {
                        await Task.Delay(100);
                        if ((PdfPreview?.PageCount ?? 0) > 0)
                        {
                            PdfPreview.GoToPage(1);
                            PdfPreview?.ApplyBestFitZoomPublic();
                            LogHelper.Debug("[PDF 预览] 展开后应用最优适应缩放并导航到首页");
                        }
                    }));
                }

                SavePreviewStateToSettings(_isPreviewExpanded);
                WindowPositionManager.SaveWindowPosition(this, _isPreviewExpanded);
                AppSettings.CommitChanges();
                LogHelper.Debug($"[PDF 预览] 折叠变换: {(_isPreviewExpanded ? "展开" : "折叠")} (无动画)");
            }
            catch (Exception ex)
            {
                LogHelper.Error($"[PDF 预览] 折叠失败: {ex.Message}");
            }
        }

        /// <summary>
        /// 折叠按钮点击事件 - 控制 PDF 预览可见性（立即显示/隐藏，无动画）
        /// </summary>
        private void PreviewCollapseButton_Click(object sender, EventArgs e)
        {
            TogglePreviewState();
        }



        /// <summary>
        /// PDF 预览控件页面加载完成事件
        /// 更新页码显示并应用适应宽度的缩放
        /// </summary>
        private void PdfPreviewControl_PageLoaded(object sender, Controls.PageLoadedEventArgs e)
        {
            try
            {
                // ✅ 应用默认的最优适应缩放
                PdfPreview?.ApplyBestFit();
                LogHelper.Debug($"[PDF 预览] 页面加载完成，应用默认最优适应缩放 (页码: {e.PageIndex + 1} / {e.PageCount})");
                
                // 🔧 新增：更新页码标签显示
                UpdatePdfPageInfo(e.PageIndex + 1, e.PageCount);
            }
            catch (Exception ex)
            {
                LogHelper.Error($"[PDF 预览] 页面加载事件异常: {ex.Message}");
            }
        }

        /// <summary>
        /// PDF 预览控件页面改变事件（翻页时触发）
        /// 实时更新页码显示
        /// </summary>
        private void PdfPreviewControl_PageChanged(object sender, EventArgs e)
        {
            try
            {
                var pdfControl = PdfPreview;
                if (pdfControl != null)
                {
                    int currentPage = pdfControl.CurrentPageIndex + 1; // 转换为从1开始
                    int totalPages = pdfControl.PageCount;
                    
                    LogHelper.Debug($"[PDF 预览] 页面改变: {currentPage} / {totalPages}");
                    
                    // 更新页码标签显示
                    UpdatePdfPageInfo(currentPage, totalPages);
                }
            }
            catch (Exception ex)
            {
                LogHelper.Error($"[PDF 预览] 页面改变事件异常: {ex.Message}");
            }
        }

        /// <summary>
        /// 加载 PDF 文件到预览控件
        /// </summary>
        public async Task LoadPdfPreviewAsync(string filePath)
        {
            try
            {
                if (string.IsNullOrEmpty(filePath) || !File.Exists(filePath))
                {
                    LogHelper.Warn($"[PDF 预览] PDF 文件不存在: {filePath}");
                    return;
                }

                // 检查是否是新文件
                if (_cachedPdfPath != filePath)
                {
                    _cachedPdfPath = filePath;
                    LogHelper.Debug($"[PDF 预览] 加载新文件: {filePath}");
                }
                else
                {
                    LogHelper.Debug($"[PDF 预览] 文件未改变, 无需重新加载");
                    return;
                }

                // 加载到预览控件
                bool success = await PdfPreview.LoadPdfAsync(filePath);
                if (success && !IsDisposed && !Disposing)
                {
                    CompleteMissingBatchPageCounts(filePath, PdfPreview.PageCount);
                    await LoadBatchPageBoxChoicesAsync(_batchItems.Where(item =>
                        string.Equals(item.FilePath, filePath, StringComparison.OrdinalIgnoreCase)).ToList());
                }
                if (success && !_isPreviewExpanded)
                {
                    // 加载成功后，好为用户自动展开预览
                    // PreviewCollapseButton_Click(null, null);
                    LogHelper.Debug("[PDF 预览] 控件加载成功");
                }
            }
            catch (Exception ex)
            {
                LogHelper.Error($"[PDF 预览] 加载失败: {ex.Message}");
            }
        }

        /// <summary>
        /// 保存 PDF 预览状态到设置
        /// </summary>
        /// <param name="isExpanded">是否展开</param>
        private void SavePreviewStateToSettings(bool isExpanded)
        {
            try
            {
                AppSettings.MaterialFormPreviewExpanded = isExpanded; // 🔧 修复：使用正确的属性
                AppSettings.CommitChanges(); // 使用CommitChanges确保立即保存
                LogHelper.Debug($"[PDF 预览] 状态存储到MaterialFormPreviewExpanded: {isExpanded}");
            }
            catch (Exception ex)
            {
                LogHelper.Error($"[PDF 预览] 保存状态失败: {ex.Message}");
            }
        }

        /// <summary>
        /// 尝试加载待处理的PDF文件
        /// 统一的PDF加载检查方法，确保PDF能够自动显示
        /// </summary>
        private async Task TryLoadPendingPdf()
        {
            try
            {
                if (_isPreviewExpanded && !string.IsNullOrEmpty(_pendingPdfToLoad))
                {
                    LogHelper.Debug($"[PDF 预览] 尝试加载待处理的PDF: {_pendingPdfToLoad}");

                    // 确保文件仍然存在
                    if (File.Exists(_pendingPdfToLoad))
                    {
                        await LoadPdfPreviewAsync(_pendingPdfToLoad);
                        _pendingPdfToLoad = null;
                        LogHelper.Debug("[PDF 预览] PDF加载成功");
                    }
                    else
                    {
                        LogHelper.Warn($"[PDF 预览] PDF文件不存在: {_pendingPdfToLoad}");
                        _pendingPdfToLoad = null;
                    }
                }
            }
            catch (Exception ex)
            {
                LogHelper.Error($"[PDF 预览] 加载PDF失败: {ex.Message}", ex);
                // 清除待加载的PDF，避免重复尝试
                _pendingPdfToLoad = null;
            }
        }

        /// <summary>
        /// 从设置中加载 PDF 预览状态
        /// </summary>
        private void LoadPreviewStateFromSettings()
        {
            try
            {
                // 🔧 统一使用WindowPositionManager的数据源，避免重复逻辑
                bool shouldExpand = WindowPositionManager.ShouldExpandPreview();
                
                // 🔧 关键修复：直接设置预览状态，避免调用PreviewCollapseButton_Click干扰WindowPositionManager
                if (shouldExpand && !_isPreviewExpanded)
                {
                    // 直接设置展开状态，避免调用PreviewCollapseButton_Click
                    _isPreviewExpanded = true;
                    UpdateFormSizeBasedOnPreviewState();

                    // 展开后触发最优适应缩放
                    if ((PdfPreview?.PageCount ?? 0) > 0)
                    {
                        PdfPreview?.ApplyBestFit();
                        LogHelper.Debug("[PDF 预览] 从设置恢复展开状态，应用最优适应缩放");
                    }

                    LogHelper.Debug("[PDF 预览] 从设置恢复展开状态（直接设置，避免位置干扰）");
                }
                else if (!shouldExpand && _isPreviewExpanded)
                {
                    // 直接设置折叠状态，避免调用PreviewCollapseButton_Click
                    _isPreviewExpanded = false;
                    UpdateFormSizeBasedOnPreviewState();

                    LogHelper.Debug("[PDF 预览] 从设置恢复折叠状态（直接设置，避免位置干扰）");
                }
                else
                {
                    LogHelper.Debug("[PDF 预览] 按钮的状态与想要状态一致");
                }
            }
            catch (Exception ex)
            {
                LogHelper.Error($"[PDF 预览] 加载状态失败: {ex.Message}");
            }
        }

        #endregion

        #region PDF预览控件延迟初始化

        /// <summary>
        /// 检测是否处于设计模式
        /// </summary>
        private bool IsDesignMode()
        {
            return DesignMode ||
                   LicenseManager.UsageMode == LicenseUsageMode.Designtime ||
                   System.Diagnostics.Process.GetCurrentProcess().ProcessName == "devenv";
        }

        /// <summary>
        /// 初始化PDF预览控件（延迟初始化）
        /// </summary>
        private void InitializePdfPreviewControl()
        {
            if (_pdfControlInitialized)
            {
                LogHelper.Debug("[PDF 预览] 控件已初始化，跳过重复初始化");
                return;
            }

            if (IsDesignMode())
            {
                LogHelper.Debug("[PDF 预览] 设计模式下，保持占位符");
                return;
            }

            try
            {
                LogHelper.Debug("[PDF 预览] 开始初始化真实PDF预览控件");

                // 运行时创建真实的PDF预览控件
                _realPdfPreviewControl = new WindowsFormsApp3.Controls.PdfPreviewControl();
                _realPdfPreviewControl.Dock = DockStyle.Fill;
                _realPdfPreviewControl.Name = "realPdfPreviewControl";

                // 设置事件绑定
                _realPdfPreviewControl.PageLoaded += RealPdfPreviewControl_PageLoaded;
                _realPdfPreviewControl.LoadError += RealPdfPreviewControl_LoadError;

                // 替换占位符
                if (pdfPreviewControl != null && pdfPreviewPanel != null)
                {
                    pdfPreviewPanel.Controls.Remove(pdfPreviewControl);
                    pdfPreviewPanel.Controls.Add(_realPdfPreviewControl);

                    LogHelper.Debug("[PDF 预览] 真实PDF控件已添加到预览面板");
                }

                _pdfControlInitialized = true;
                LogHelper.Info("[PDF 预览] PDF预览控件初始化完成");

                // 🔧 应用当前主题到新创建的PDF控件
                try
                {
                    var themeManager = ServiceLocator.Instance.GetThemeManager();
                    var theme = themeManager.GetThemeByName(AppSettings.CurrentThemeName);
                    if (theme != null)
                    {
                        bool isDark = IsThemeDark(theme);
                        _realPdfPreviewControl.BackColor = theme.SurfaceLight;
                        _realPdfPreviewControl.SetPreviewBackgroundColor(theme.SurfaceLight); // 🔧 设置预览背景色
                        _realPdfPreviewControl.SetScrollBarTheme(isDark);
                        LogHelper.Debug($"[PDF 预览] 已应用主题: {theme.Name}, isDark={isDark}");
                    }
                }
                catch (Exception themeEx)
                {
                    LogHelper.Warn($"[PDF 预览] 应用主题失败: {themeEx.Message}");
                }

                // 如果有待加载的PDF，现在加载它
                if (!string.IsNullOrEmpty(_pendingPdfToLoad))
                {
                    _ = Task.Run(async () =>
                    {
                        await Task.Delay(100); // 短暂等待确保UI完全准备好
                        await LoadPdfPreviewAsync(_pendingPdfToLoad);
                        _pendingPdfToLoad = null;
                    });
                }
            }
            catch (Exception ex)
            {
                LogHelper.Error($"[PDF 预览] 初始化失败: {ex.Message}", ex);

                // 创建错误占位符
                CreateErrorPlaceholder(ex.Message);
            }
        }

        /// <summary>
        /// 创建错误占位符
        /// </summary>
        private void CreateErrorPlaceholder(string errorMessage)
        {
            try
            {
                if (pdfPreviewPanel != null && pdfPreviewPanel.InvokeRequired)
                {
                    pdfPreviewPanel.Invoke(new Action(() => CreateErrorPlaceholder(errorMessage)));
                    return;
                }

                var errorLabel = new System.Windows.Forms.Label
                {
                    Text = $"PDF预览组件初始化失败\n{errorMessage}",
                    Dock = DockStyle.Fill,
                    TextAlign = ContentAlignment.MiddleCenter,
                    ForeColor = Color.Red,
                    BackColor = Color.LightGray,
                    Font = new System.Drawing.Font("Microsoft YaHei", 9f)
                };

                if (pdfPreviewPanel != null)
                {
                    pdfPreviewPanel.Controls.Clear();
                    pdfPreviewPanel.Controls.Add(errorLabel);
                }
            }
            catch (Exception ex)
            {
                LogHelper.Error($"[PDF 预览] 创建错误占位符失败: {ex.Message}");
            }
        }

        /// <summary>
        /// 获取真实的PDF预览控件（兼容现有代码）
        /// </summary>
        private WindowsFormsApp3.Controls.PdfPreviewControl GetRealPdfPreviewControl()
        {
            if (!_pdfControlInitialized && !IsDesignMode())
            {
                InitializePdfPreviewControl();
            }
            return _realPdfPreviewControl;
        }

        /// <summary>
        /// PDF预览控件的兼容属性（自动延迟初始化）
        /// </summary>
        private WindowsFormsApp3.Controls.PdfPreviewControl PdfPreview
        {
            get
            {
                var realControl = GetRealPdfPreviewControl();
                if (realControl == null && !IsDesignMode())
                {
                    // 如果真实控件为空且不是设计模式，创建一个默认的
                    LogHelper.Warn("[PDF 预览] 真实PDF控件为空，返回默认控件");
                    realControl = new WindowsFormsApp3.Controls.PdfPreviewControl();
                }
                return realControl;
            }
        }

        /// <summary>
        /// 真实PDF控件的页面加载事件
        /// </summary>
        private void RealPdfPreviewControl_PageLoaded(object sender, EventArgs e)
        {
            try
            {
                LogHelper.Debug("[PDF 预览] 真实PDF控件页面加载完成");
            }
            catch (Exception ex)
            {
                LogHelper.Error($"[PDF 预览] 处理页面加载事件失败: {ex.Message}");
            }
        }

        /// <summary>
        /// 真实PDF控件的加载错误事件
        /// </summary>
        private void RealPdfPreviewControl_LoadError(object sender, EventArgs e)
        {
            try
            {
                LogHelper.Warn("[PDF 预览] 真实PDF控件加载出错");
                // 可以在这里显示用户友好的错误信息
            }
            catch (Exception ex)
            {
                LogHelper.Error($"[PDF 预览] 处理加载错误事件失败: {ex.Message}");
            }
        }

        #endregion

        /// <summary>
        /// 更新 PDF 页码显示
        /// </summary>
        /// <param name="currentPage">当前页码（从1开始）</param>
        /// <param name="totalPages">总页数</param>
        private void UpdatePdfPageInfo(int currentPage, int totalPages)
        {
            try
            {
                string displayText;
                if (totalPages > 0)
                {
                    displayText = $"页码: {currentPage}/{totalPages}";
                    LogHelper.Debug($"[PDF 页码] 更新显示: {displayText}");
                }
                else
                {
                    displayText = "页码: —";
                }

                // 更新页码标签与折叠条左侧页码
                if (label1 != null)
                {
                    label1.Text = displayText;
                }
                if (lblCollapsePageNumber != null)
                {
                    lblCollapsePageNumber.Text = displayText;
                }
            }
            catch (Exception ex)
            {
                LogHelper.Error($"[PDF 页码] 更新页码显示失败: {ex.Message}");
            }
        }

        private void orderNumberLabel_Click(object sender, EventArgs e)
        {

        }

        private void orderNumberTextBox_TextChanged(object sender, EventArgs e)
        {
            OrderNumber = orderNumberTextBox?.Text ?? "";
            if (_currentOrderNumberMode != OrderNumberMode.RegexExtraction)
            {
                UpdateBatchOrderNumbers();
            }
        }

        private void label1_Click(object sender, EventArgs e)
        {

        }

        #region 主题支持

        /// <summary>
        /// 应用主题到窗体及所有控件
        /// </summary>
        /// <param name="theme">主题定义</param>
        public void ApplyTheme(ThemeDefinition theme)
        {
            if (theme == null) return;

            try
            {
                LogHelper.Debug($"[MaterialSelectFormModern] 开始应用主题: {theme.Name}");
                _activeTheme = theme;

                // 判断是否为深色主题
                bool isDark = IsThemeDark(theme);

                // 1. 应用窗体背景
                this.BackColor = theme.Background;

                // 2. 应用分隔线
                if (fileNameSeparator != null)
                    fileNameSeparator.BackColor = theme.Border;

                // 3. 应用标签页控件
                ApplyThemeToTabs(theme, isDark);

                // 4. 应用所有 AntdUI 按钮
                ApplyThemeToButtons(theme, isDark);

                // 5. 应用所有 AntdUI 输入框
                ApplyThemeToInputs(theme);

                // 6. 应用所有 AntdUI 下拉框
                ApplyThemeToSelects(theme, isDark);

                // 7. 应用所有 AntdUI 标签
                ApplyThemeToLabels(theme);

                // 8. 应用所有 AntdUI 复选框和单选框
                ApplyThemeToCheckboxesAndRadios(theme);

                // 9. 应用 GroupBox
                ApplyThemeToGroupBoxes(theme);

                // 10. 应用 TreeView
                ApplyThemeToTreeView(theme, isDark);

                // 11. 应用左侧待处理工作台
                ApplyThemeToBatchFileList(theme, isDark);

                // 12. 应用 PDF 预览面板
                ApplyThemeToPdfPreview(theme, isDark);

                // 🔧 强制重绘预设按钮面板
                if (presetButtonsPanel != null)
                {
                    presetButtonsPanel.Visible = true;
                    presetButtonsPanel.PerformLayout();
                    presetButtonsPanel.Refresh();
                }

                // 13. 应用滚动条主题
                ThemeHelper.ApplyScrollBarThemeRecursive(this, isDark);

                // V5 排版参数内陷光使用主题表面色与边框色，需要在主题切换后立即重绘。
                // 先重建彩环位图再重绘，避免把耗时的高斯模糊留在 Paint 里造成闪烁。
                RefreshV5MetricsGlowCache();
                tlpMetrics?.Invalidate(true);

                LogHelper.Debug($"[MaterialSelectFormModern] 主题应用完成: {theme.Name}");
            }
            catch (Exception ex)
            {
                LogHelper.Error($"[MaterialSelectFormModern] 应用主题失败: {ex.Message}", ex);
            }
        }

        /// <summary>
        /// 判断主题是否为深色主题
        /// </summary>
        private bool IsThemeDark(ThemeDefinition theme)
        {
            // 通过背景色亮度判断
            var brightness = (theme.Background.R * 299 + theme.Background.G * 587 + theme.Background.B * 114) / 1000;
            return brightness < 128;
        }

        /// <summary>
        /// 应用主题到标签页控件
        /// </summary>
        private void ApplyThemeToTabs(ThemeDefinition theme, bool isDark)
        {
            if (tabs1 != null)
            {
                // V5 预设标签栏固定使用白底，避免主题背景覆盖后出现灰色条带。
                tabs1.BackColor = Color.White;
                tabs1.ForeColor = theme.TextPrimary;

                // 设置标签页
                foreach (Control tabPage in tabs1.Controls)
                {
                    if (tabPage is AntdUI.TabPage antdTabPage)
                    {
                        antdTabPage.BackColor = Color.White;
                        antdTabPage.ForeColor = theme.TextPrimary;
                    }
                }
            }
        }

        /// <summary>
        /// 应用主题到所有按钮
        /// </summary>
        private void ApplyThemeToButtons(ThemeDefinition theme, bool isDark)
        {
            // 材料按钮列表
            var materialButtons = new[] {
                materialButton1, materialButton2, materialButton3, materialButton4, materialButton5,
                materialButton6, materialButton7, materialButton8, materialButton9, materialButton10,
                materialButton11, materialButton12, materialButton13, materialButton14, materialButton15
            };

            foreach (var btn in materialButtons)
            {
                if (btn != null)
                {
                    ApplyThemeToMaterialButton(btn, theme, isDark);
                }
            }

            // 膜类型按钮
            var filmButtons = new[] { filmTypeLightButton, filmTypeMatteButton, filmTypeRedButton, filmTypeNoneButton };
            foreach (var btn in filmButtons)
            {
                if (btn != null)
                {
                    ApplyThemeToMaterialButton(btn, theme, isDark);
                }
            }

            // 形状按钮
            var shapeButtons = new[] { shapeRightAngleButton, shapeCircleButton, shapeSpecialButton, shapeRoundRectButton };
            foreach (var btn in shapeButtons)
            {
                if (btn != null)
                {
                    ApplyThemeToMaterialButton(btn, theme, isDark);
                }
            }

            // 颜色模式按钮 - 需要特殊处理以保持状态指示边框颜色
            if (colorModeButton != null)
            {
                ApplyThemeToMaterialButton(colorModeButton, theme, isDark);
                // 重新应用特定的边框颜色(红色/绿色)，覆盖主题边框色
                SetColorModeButtonWithIcon(ColorMode);
            }

            // 确认/取消按钮 - 保持原有样式（Primary/Default）
            if (confirmButton != null)
            {
                // Primary 按钮保持主题色
                confirmButton.BackColor = theme.Primary;
                confirmButton.DefaultBack = theme.Primary; // 🔧 显式设置默认背景色，确保非Primary类型也能生效
                confirmButton.ForeColor = Color.White;
            }

            if (cancelButton != null)
            {
                cancelButton.DefaultBack = theme.Surface;
                cancelButton.ForeColor = theme.TextPrimary;
                cancelButton.DefaultBorderColor = theme.Border;
            }

            // 预览折叠按钮
            if (previewCollapseButton != null)
            {
                previewCollapseButton.DefaultBack = theme.Surface;
                previewCollapseButton.ForeColor = theme.TextPrimary;
                previewCollapseButton.DefaultBorderColor = theme.Border;
            }

            if (pinTopMostButton != null)
            {
                ApplyThemeToMaterialButton(pinTopMostButton, theme, isDark);
            }

            // 订单号模式按钮
            if (btnOrderNumberMode != null)
            {
                ApplyThemeToMaterialButton(btnOrderNumberMode, theme, isDark);
            }

            // 预设按钮面板
            if (presetButtonsPanel != null)
            {
                foreach (var btn in presetButtonsPanel.Controls.OfType<AntdUI.Button>())
                {
                    ApplyThemeToMaterialButton(btn, theme, isDark);
                }
            }
        }

        /// <summary>
        /// 应用主题到材料/选项按钮（非选中状态）
        /// </summary>
        private void ApplyThemeToMaterialButton(AntdUI.Button btn, ThemeDefinition theme, bool isDark)
        {
            // 检查按钮是否处于选中状态（通过 Type 判断，而非 BorderWidth，因为 Designer 可能默认设置了 BorderWidth）
            bool isSelected = btn.Type == AntdUI.TTypeMini.Primary;

            if (isSelected)
            {
                // 选中状态：AntdUI 的 Primary 按钮使用主题主色绘制背景，文字不能继续使用同一个主色。
                btn.DefaultBack = theme.BackActive;
                btn.ForeColor = GetReadableThemeTextColor(theme.Primary, theme.TextPrimary);
            }
            else
            {
                // 非选中状态
                btn.DefaultBack = theme.Surface;
                btn.ForeColor = theme.TextPrimary;
                btn.DefaultBorderColor = theme.Border;
            }
        }

        /// <summary>
        /// 应用主题到所有输入框
        /// </summary>
        private void ApplyThemeToInputs(ThemeDefinition theme)
        {
            var inputs = new[] {
                orderNumberTextBox, quantityTextBox, incrementTextBox,
                serialNumberTextBox, dimensionsTextBox, radiusTextBox
            };

            foreach (var input in inputs)
            {
                if (input != null)
                {
                    input.BackColor = theme.SurfaceLight;
                    input.ForeColor = theme.TextPrimary;
                    input.BorderColor = theme.Border;
                }
            }
        }

        /// <summary>
        /// 应用主题到所有下拉框
        /// </summary>
        private void ApplyThemeToSelects(ThemeDefinition theme, bool isDark)
        {
            var selects = new AntdUI.Select[] { bleedDropdown, dropdown16 };

            foreach (var select in selects)
            {
                if (select != null)
                {
                    select.BackColor = theme.SurfaceLight;
                    select.ForeColor = theme.TextPrimary;
                    select.BorderColor = theme.Border;
                    // 设置下拉列表的主题模式
                    select.ColorScheme = isDark ? AntdUI.TAMode.Dark : AntdUI.TAMode.Light;
                }
            }
        }

        /// <summary>
        /// 应用主题到所有标签
        /// </summary>
        private void ApplyThemeToLabels(ThemeDefinition theme)
        {
            // 普通标签：使用主文本色
            var labels = new AntdUI.Label[] {
                fileNameLabel, orderNumberLabel, quantityLabel, serialNumberLabel,
                dimensionsLabel, pdfSizeDisplayLabel, label1
            };

            foreach (var label in labels)
            {
                if (label != null)
                {
                    label.ForeColor = theme.TextPrimary;
                }
            }

            // 🔧 特殊处理：使用强调色组的四个标签
            // Rows (Accent 1) -> Primary (主色 - 蓝)
            if (rowsDisplayLabel != null)
            {
                rowsDisplayLabel.ForeColor = theme.Primary;
            }
            if (_rowsInput != null)
            {
                _rowsInput.ForeColor = theme.Primary;
                _rowsInput.PlaceholderColor = theme.Primary;
            }

            // Columns (Accent 2) -> Success (成功色 - 绿)
            if (columnsDisplayLabel != null)
            {
                columnsDisplayLabel.ForeColor = theme.Success;
            }
            if (_columnsInput != null)
            {
                _columnsInput.ForeColor = theme.Success;
                _columnsInput.PlaceholderColor = theme.Success;
            }

            // LayoutCount (Accent 3) -> Warning (警告色 - 橙)
            if (layoutCountDisplayLabel != null)
            {
                layoutCountDisplayLabel.ForeColor = theme.Warning;
            }

            // Rotation (Accent 4) -> Keep independent (Purple)
            if (rotationDisplayLabel != null)
            {
                rotationDisplayLabel.ForeColor = IsColorValid(theme.AccentColor4) ? theme.AccentColor4 : Color.MediumPurple;
            }
        }

        private bool IsColorValid(Color color)
        {
            return color != Color.Empty && color != Color.Transparent && !(color.R == 0 && color.G == 0 && color.B == 0 && color.A == 0);
        }

        /// <summary>
        /// 应用主题到复选框和单选框
        /// </summary>
        private void ApplyThemeToCheckboxesAndRadios(ThemeDefinition theme)
        {
            // 复选框
            var checkboxes = new AntdUI.Checkbox[] {
                chkIdentifierPage, enableImpositionCheckbox, duplicateLayoutCheckbox
            };

            foreach (var checkbox in checkboxes)
            {
                if (checkbox != null)
                {
                    checkbox.ForeColor = theme.TextPrimary;
                }
            }

            // 单选框
            var radios = new AntdUI.Radio[] {
                flatSheetRadioButton, rollMaterialRadioButton,
                continuousLayoutRadioButton, foldingLayoutRadioButton
            };

            foreach (var radio in radios)
            {
                if (radio != null)
                {
                    radio.ForeColor = theme.TextPrimary;
                }
            }
        }

        /// <summary>
        /// 应用主题到 GroupBox
        /// </summary>
        private void ApplyThemeToGroupBoxes(ThemeDefinition theme)
        {
            var groupBoxes = new[] { materialTypeGroupBox, layoutModeGroupBox };

            foreach (var groupBox in groupBoxes)
            {
                if (groupBox != null)
                {
                    groupBox.BackColor = theme.Background;
                    groupBox.ForeColor = theme.TextPrimary;
                }
            }
        }

        /// <summary>
        /// 应用主题到 TreeView
        /// </summary>
        private void ApplyThemeToTreeView(ThemeDefinition theme, bool isDark)
        {
            if (folderTreeView != null)
            {
                folderTreeView.BackColor = theme.Background;
                folderTreeView.ForeColor = theme.TextPrimary;
                folderTreeView.LineColor = theme.Border;
            }
        }

        /// <summary>
        /// 应用主题到 PDF 预览面板
        /// </summary>
        private void ApplyThemeToPdfPreview(ThemeDefinition theme, bool isDark)
        {
            // PDF 预览面板背景
            if (pdfPreviewPanel != null)
            {
                pdfPreviewPanel.BackColor = theme.Surface;
            }

            // PDF 预览控件占位符
            if (pdfPreviewControl != null)
            {
                pdfPreviewControl.BackColor = theme.SurfaceLight;
            }

            // 真实的 PDF 预览控件
            if (_realPdfPreviewControl != null)
            {
                _realPdfPreviewControl.BackColor = theme.SurfaceLight;
                _realPdfPreviewControl.SetPreviewBackgroundColor(theme.SurfaceLight); // 🔧 设置预览背景色
                _realPdfPreviewControl.SetScrollBarTheme(isDark);
            }
        }

        /// <summary>
        /// 使用当前主题设置应用主题
        /// </summary>
        public void ApplyCurrentTheme()
        {
            try
            {
                var themeManager = ServiceLocator.Instance.GetThemeManager();
                var themeName = AppSettings.CurrentThemeName;
                var theme = themeManager.GetThemeByName(themeName);

                if (theme != null)
                {
                    ApplyTheme(theme);
                }
                else
                {
                    LogHelper.Warn($"[MaterialSelectFormModern] 未找到主题: {themeName}，使用默认主题");
                    // 使用默认浅色主题
                    var defaultTheme = themeManager.GetThemeByName("浅色");
                    if (defaultTheme != null)
                    {
                        ApplyTheme(defaultTheme);
                    }
                }
            }
            catch (Exception ex)
            {
                LogHelper.Error($"[MaterialSelectFormModern] 应用当前主题失败: {ex.Message}", ex);
            }
        }

        #endregion
    }
}
