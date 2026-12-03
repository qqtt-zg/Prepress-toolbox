# Acrobat 伴随式 PitStop 流水号与 PO 核对悬浮助手实施计划

> **日期**：2026-12-03（v3 二审修订，采用 MyAcroPlugin 桥接）
> **状态**：现场动作验证和纯解析可先行。联动自动复制需通过第 8 节的跨进程和流水号验收。PO 供操作员参考。
> **协作项目**：
> - **主脑与 UI**：`D:\vibe_codeing\Prepress-toolbox`（`WindowsFormsApp3`，`.NET Framework 4.8` / C# 9 / x64 WinForms / AntdUI / iText 9.3.0 / Poppler）
> - **极薄报信桥接**：`D:\vibe_codeing\Adobe_Acrobat_code\MyAcroPlugin`（既有 x64 Adobe Acrobat DC C++ 插件，已具备 `LifecycleManager`、`SDKWrapper` 与 `nlohmann/json`）
> - **车间目标环境**：Adobe Acrobat Pro (64-bit) + Enfocus PitStop Pro

---

## 0. 关键架构决策与真机实测记录

1. **正式弃用 Acrobat IAC/COM (`AcroExch.App`)**：
   - 2026-12-02 在目标机（`Acrobat.exe 64-bit` 运行中）实测：`GetActiveObject("AcroExch.App")` 返回 `MK_E_UNAVAILABLE (-2147221021)`；`Dispatch / New-Object("AcroExch.App")` 持续阻塞 >15～25 秒无响应（受 64 位受保护模式/进程权限隔离影响）。为避免界面阻塞，移除 COM 自动定位路线。
2. **确立「`MyAcroPlugin` 极薄报信员 + `Prepress-toolbox` 主脑」分家架构**：
   - **C++ 插件侧只做极薄状态报信（约 1 个轻量模块，几乎无需随业务迭代重编）**：在 `MyAcroPlugin` 内监听 Acrobat 原生文档激活/翻页/保存/关闭事件，通过官方 SDK 毫秒级取得当前活动标签页的**完整磁盘路径、1-based 页码、未保存标记 (`needsSave`)、进程 PID 与递增序号**，原子写入本地共享状态 JSON。
   - **C# `Prepress-toolbox` 侧承担全部重逻辑与 UI**：单页坐标文本提取、流水号识别与 PitStop 字段转换、PO 双区校验、离线 OCR、不抢焦点悬浮条和配置持久化。复用现有 iText 9.3.0 / Poppler / AntdUI / 单测体系，业务规则调整无需重启 Acrobat 重编 `.api`。
   - **无插件环境自动降级**：若目标机未安装 `MyAcroPlugin.api` 或状态文件过期，C# 侧自动无缝回退至「绑定当天工作文件夹 + 窗口标题匹配」/「拖入指定 PDF」/「屏幕框选 OCR」。

---

## 1. 操作流程与交付边界

核心目标是将印前人员在 Acrobat + PitStop Pro 中的重复动作压缩至 **1 键触发**，同时保持“来源、页号、版本、PO 状态”全程可核对：

| 入口 | 读取对象与权威来源 | 操作员看到的结果 |
| :--- | :--- | :--- |
| **读取 Acrobat 当前页** | 从工具箱的「菜单 → PitStop 流水号助手」打开悬浮条。将目标 PDF 切到 Acrobat 前台，点击悬浮条按钮。助手异步请求前台 Acrobat 实例采样当前文档与页。联动缺失时可展示候选完整路径，待用户选择。 | 标注来源和页号。未保存、超时或来源不确定时暂停自动复制，保留手动入口。 |
| **拖入／选择 PDF（保底与复核）** | 用户显式拖入浮条或选择的磁盘文件；单页直接读取，多页提供页号切换。 | 浮条标注 `已指定文件 · 磁盘版本 · 第 N 页`，记录文件大小与最后写入时间，变更时提示重读。 |
| **框选 OCR** | 点击悬浮条按钮后框定屏幕上的区域，可指定为流水号、铭牌 PO 或说明区 PO。 | 展示裁片与识别结果；单次框选只产生对应区域证据，保留人工确认。 |

### 复制策略（兼顾防错底线与熟手效率）
- 浮条提供 **「复制 PitStop 字段」**、**「复制首码」**、**「复制说明区 PO」** 三个主操作按钮。
- **自动复制 PitStop 字段**由操作员在设置中开启，默认关闭。
- **自动复制条件**（必须全部满足才允许自动写入剪贴板）：
  1. 来源与页码明确且未过期（若为 Acrobat 联动，`needsSave == false`）；
  2. 流水号范围和计数段无歧义，当前作业的份数、逐页或重复编码映射已确认；
  3. 当前 PitStop 动作预设已标记为“本机已验证”；
  4. 始终使用已核验的 PDF 流水号。流水号 OCR 和 Poppler 文本回退只用于人工复核与手动复制。联动任务在写剪贴板及占用重试前复核当前文档、页、版本和本次请求。
- PO 一致、冲突、缺失和待核对均作为提示。操作员可按需框选 PO 或复核 PO 裁片。流水号字段和首码的复制条件独立于 PO，PO 裁片复核也保留已确认的流水号段和页序。

---

## 2. `MyAcroPlugin` 极薄报信桥接协议（跨进程零卡死）

### 2.1 插件侧新增模块（`D:\vibe_codeing\Adobe_Acrobat_code\MyAcroPlugin`）
- 新增 `src/features/ActiveDocBridgeModule.h` / `.cpp`，按 `IComponent` / `IFeatureModule` 规范注册到 `core/MyAcroPluginInit.cpp` 的 `LifecycleManager`。
- 订阅 Acrobat 原生通知（`AVAppRegisterNotification`）：
  - `AVDocDidActivate`（切换多标签页 / 切换文档窗口）
  - `AVPageViewDidChange`（翻页）
  - `PDDocDidSave`（检查 `err`，成功后重新读取实际标志及路径，失败保留待复核状态）；
  - `AVDocDidClose`（使旧文档失效，再采样剩余活动文档；避免访问已关闭文档的页面或路径）。通知快照供预览。同页编辑及连续滚动下的多页点击可能没有上述通知。自动复制须由本次按钮点击异步发起带唯一请求号的采样，插件在宿主主线程响应；页归属不明时请用户选页。
- 另可提供 1 个可选的“同步到工具箱”菜单/工具栏触发（复用现有 `MenuIntegrationComponent` / `ToolbarIntegrationComponent`），用于用户手动强制刷新。
- **SDK 取值链路**：
  - 取 `ASFile`、`ASFileSys` 和 `ASFileAcquirePathName`，用 `ASFileSysAcquirePlatformPath` 的 `WinUnicodePath` 取得并复制 UTF-16 平台路径，释放 SDK 路径资源，再编码为 UTF-8 JSON。保留 UNC 和特殊空格，无法获得本地文件路径时显式返回不可用；
  - `AVDocGetPageView()` → `AVPageViewGetPageNum() + 1`（转为 1-based）；
  - `PDDocGetNumPages()`；
  - `(PDDocGetFlags(pdDoc) & PDDocNeedsSave) != 0`。
- **原子写盘（防半截读取）**：
  - 双方共用 `%LocalAppData%\PrepressToolbox\` 下的实例文件 `acrobat_active_doc.<pid>.<sessionId>.json`。C# 独立解析 LocalApplicationData，不沿用工具箱 Roaming 设置目录。
  - 每实例单写者顺序发布快照，使用独立同目录临时文件，写完关闭后 `MoveFileExW(..., MOVEFILE_REPLACE_EXISTING)`。宿主线程仅采样，后台写盘。C# 短时共享读后立即关闭；替换失败有限重试。本次响应缺失或超时就结束自动复制，禁止使用上一次成功快照顶替。

### 2.2 状态 JSON 协议（v1）
`sessionId` 标识一次插件会话，并用 `processStartUtc` 核对进程启动时间；`seq` 仅在该会话内有序。`windowHandle` 为文档顶层窗口句柄，按字符串传输。`requestNonce` 回显本次采样请求，普通通知快照此字段为空。

工具箱从快照发现同一进程的唯一会话，再原子发布 `acrobat_request.<pid>.<sessionId>.<nonce>.json`。请求字段为 `schemaVersion`、`acrobatPid`、`sessionId`、`windowHandle` 和 `requestNonce`。插件在宿主线程按请求采样，后台发布 `acrobat_reply.<pid>.<sessionId>.<nonce>.json`。工具箱只在约 600 ms 的等待窗口内接受匹配响应，读后清理本次请求和响应。多页同时可见时插件返回未确定页，交由操作员明确选择。

```json
{
  "schemaVersion": 1,
  "seq": 42,
  "sessionId": "b9716d80-a276-442a-9a26-9070b75dcc1e",
  "processStartUtc": "2026-12-03T07:00:00Z",
  "windowHandle": "0x000A0588",
  "requestNonce": "80bf0e87-e315-462b-8b44-b724ee079cf2",
  "acrobatPid": 45500,
  "hasActiveDoc": true,
  "filePath": "D:\\vibe_codeing\\排版文件处理\\12-2\\新建文件夹\\重命名输出\\198 HYS002059 200张 NGS-468 DA396-02 三文治机铭牌.pdf",
  "fileName": "198 HYS002059 200张 NGS-468 DA396-02 三文治机铭牌.pdf",
  "pageNumber": 1,
  "totalPages": 1,
  "needsSave": false,
  "updatedAtUtc": "2026-12-03T08:30:00Z"
}
```

### 2.3 C# 侧状态校验与防串稿机制
1. 用实际前台顶层窗口及其 PID 选取实例，核对进程启动时间、文档窗口、会话及本次请求号。校验 schema、必填值、完整可读路径、`1 ≤ pageNumber ≤ totalPages`。`needsSave` 缺失、非文档窗口、响应超时或无法关联时转人工；标题只作提示。
2. 发布结果前再核对文档、页、脏标记、请求及磁盘版本。保存失败、前台切换、文件替换或会话重启均使旧结果失效。文档与磁盘无法对应时只展示复核入口。
3. 无插件时目录内唯一同名也只预选，须确认路径和页；结果标为“磁盘指定”。已知当前文档未保存时，降级路径不能恢复自动复制资格。
4. **并发请求版本号**：每次触发递增 `requestId`；切换标签页、翻页、重选文件或关闭浮条时取消旧 `CancellationToken` 并作废旧结果，确保慢任务绝不覆盖新稿展示与剪贴板。

---

## 3. 单页 PDF 提取与 PO 核对

### 3.1 单页坐标提取（`Services/PdfRegionTextExtractor.cs`）
- **快路径只读目标页**：避免调用遍历全页的 `PdfInspectorService.InspectPdf`。参考仓库现有 `PdfCutPathExtractor.cs` 的 `PdfCanvasProcessor` 单页监听方式，使用项目已引用的 **iText 9.3.0** 提取第 `N` 页文本、方向与二维 `BoundingBox`，并按可见 `CropBox` 原点与页面旋转（`0°/90°/180°/270°`）统一归一化到页面可见坐标系。
- **Poppler 回退**：必要时调用随包 `poppler/bin/pdftotext.exe -f N -l N -bbox` 作为坐标对照与异常字库回退。

### 3.2 PO 号双区切分与 5 态判定
- **区域先于比对**：优先按工艺锚点词（`更改内容`、`修改内容`、`铭牌尺寸`、`贴纸尺寸`、`条码尺寸`、`流水号编辑`、`编辑内容`）及空间分布将页面拆分为 **「铭牌正文区」** 与 **「底部/旁侧更改说明区」**。同一说明内重复出现、重叠隐藏文字层或并列新旧值均不构成双区独立证据。
- **PO 正则与边界**：匹配完整标签（`PO NO.`、`PO#`、`PO号`）后的同行或相邻续行值，遇下一标签停止，排除 `POWER` / `POST` / `XPO:` 误命中；超长保留原文标 `NeedsReview` 禁止截断。规范化仅处理大小写、全半角与首尾空格，保留有意义的内部 `-`、空格与前导零。
- **5 种 PO 提示**：

| 状态 | 触发条件 | 界面提示 |
| :--- | :--- | :--- |
| `Consistent`（绿） | 两个独立区域各检出 1 个可信 PO，规范化后相同 | 显示“PO 一致” |
| `NotDetected`（灰） | 已选的两个独立区域均无 PO 匹配 | 显示“未检出 PO”，结论仅限已选区域与当前提取结果 |
| `Mismatch`（红） | 两侧均检出可信 PO 且规范化后不同（如 `5199271-UK` ≠ `5199272-UK`） | 显示“PO 冲突”，并排展示两值，说明区有唯一候选时可复制 |
| `SingleSideOnly`（黄） | 仅一侧检出 PO | 显示“单侧 PO”，可按需复核或用局部 OCR 补检 |
| `NeedsReview`（橙） | 区域尚未确认、归属不明、空标签、单区多候选或解析异常 | 显示“PO 待核对”，可按需框选 |

---

## 4. 流水号解析、份数与 PitStop 字段规则

### 4.1 范围识别与计数段
- **范围提取**：优先识别 `到`、`至`、`~`、`～`；遇 `-` / `—` 枚举可行对称分割点，校验两端段数、固定前后缀与递增方向，完整保留编码内部短横线（如 `222434-19117451-2611-00001到222434-19117451-2611-00008`）；过滤 `MODEL NO.`、`PO NO.`、尺寸和日期。
- **`TailN` 默认模式（默认 `Tail4` 末尾 4 位，支持 `3/4/5/6` 位切换）**：
  - 校验首尾码末尾 N 位均为定宽数字且其前字符完全一致；
  - 若变化段落在末尾 N 位之前（如 `32B0010127到32B0500127` 末尾 `0127` 未变）、或跨位进位（`09999→10000`）、倒序、仅有首码，均给出明确预警并提示切换模式或选段。
- **`SmartDiff` 智能变动位模式**：
  - 计算首尾码公共前后缀；遇多解歧义（如 `32B0010127到32B0500127` 可能是 3 位段 50 个或 4 位段 491 个），若可从文件名/订单提取到独立数量（如文件名含 `50张`）则优先提示匹配解并仍要求操作员确认首、次、尾码，绝不静默误算 10 倍。
- **数量与一式两份分离展示**：
  - 区分 **唯一号码数**（`end - start + 1`）、**每号份数**（检测 `一式两份` / `一式2份` → 2）、**输出总件数**（如 `8 × 2 = 16`）与 **PDF 页数**；遇一式两份时提醒核对 PitStop 页序映射。

### 4.2 Enfocus PitStop Pro 官方变量预设与动作参数
经核对 Enfocus 官方手册，PitStop 不同动作与版本的动态页码变量存在差异：

| 目标动作 | 占位符与配置策略 |
| :--- | :--- |
| `Add Object → 文本`（PitStop Pro 24.03） | 变量面板为 `%Page Number%`，插入时把参数写成 **`%Page Number;padding=4;offset=50%`**。复制字段按本次计数段和首个编码页生成参数，可直接粘贴到“文本”。 |
| `Add Variable Text` / `Add Barcode` | 仅在各自动作与字体或条码约束下验证。已验证的添加对象语法不可替代这些动作的验收。 |
| `Add Page Number`（Global Change） | 常用 **`%pagenr%`**（部分流程需抓取样本选数段）；预设提供 `%pagenr%` 模板及建议选段参考。 |
| 本机自定义模板（含中文版变量名） | 允许直接粘贴从车间本机 PitStop Pro “插入变量”复制的真实占位符并持久化；编辑后标“待验证”，实机跑通首/次/尾页后由用户点击“标记已验证”。 |

- **同步提示动作面板参数**：明确展示 `Total digits`（确认数段宽度）与 **`数值 Offset = 起始流水值 − 首个编码页页码`**（如起始 `0051` 且从第 1 页编，提示 `+50`），并与对象的 X/Y 位置偏移区分标注。

---

## 5. `Prepress-toolbox` 桌面集成与工程约束

| 模块 | 文件落点（`src/WindowsFormsApp3/`） | 实施要点 |
| :--- | :--- | :--- |
| **入口与托盘** | `Forms/Main/MainShellForm.cs`、`Forms/Utils/PitStopSerialFloatingForm.cs` | 从主菜单或托盘打开悬浮条。直读与 OCR 由浮条上的按钮分派，点击时保留前台 Acrobat 焦点。 |
| **悬浮条与框选** | `Forms/Utils/PitStopFloatingNative.cs`<br>`Forms/Utils/PitStopSerialFloatingForm.cs`<br>`Forms/Utils/ScreenRegionCaptureForm.cs` | P/Invoke 独立文件存放（沿用 `FloatingDropZoneNative.cs` 规范，避免破坏设计器）；浮条使用 `ShowWithoutActivation`、`WS_EX_NOACTIVATE`、`WM_MOUSEACTIVATE/MA_NOACTIVATE` 保持 Acrobat 焦点；主窗体进入模态选材框时暂停助手、退出后恢复；框选截屏先隐藏浮条，支持混合 DPI（125%/150%/200%）与负坐标副屏，`Esc` 取消不改剪贴板。 |
| **业务编排与解析** | `Presenters/PitStopSerialPresenter.cs`<br>`Services/PitStopSerialParserService.cs`<br>`Services/PdfRegionTextExtractor.cs`<br>`Services/AcrobatActiveFileResolver.cs` | Presenter 负责异步编排、取消令牌与防串稿；`PitStopSerialParserService` 纯无 UI 依赖，100% 可单测；剪贴板写入回 UI STA 线程并带有限次异步退避重试，每次重试前检查 `requestId` 是否已过期。 |
| **配置与位置持久化** | `Models/PitStopSerialOptions.cs`<br>`Services/ApplicationSettingsService.cs`<br>`Utils/AppSettings.cs` | 在 `application_settings.json` 新增强类型属性 `PitStopSerialOptions`（不走 `Convert.ChangeType` 通用 `GetValue<T>`），兼容旧配置缺字段与空值；浮条坐标使用独立键 `PitStopSerial.Bounds.*`（不碰硬编码选材窗键的 `WindowPositionManager`），拖动结束落盘并按当前工作区钳位恢复。 |

---

## 6. 离线 OCR 阶段规划（Phase 2 独立迭代）

基于 2026-12-02 对 365 份真实威立德/大诚文件的全量统计，**95%+ 贴纸/铭牌均为 PDF 明文**，因此 OCR 作为 Phase 2 独立模块接入，不阻塞明文 MVP 上线：
- **架构隔离**：采用独立 x64 CPU **RapidOCR** 子进程（stdin/stdout 传递请求编号与识别结果，超时/取消立即回收进程与临时裁片），彻底避免 `.NET Framework 4.8` 与 `CefSharp`/`WebView2`/`Krypton` 的 DLL 绑定冲突及 Inno Setup 打包的 WinRT 包身份限制。
- **高精度局部渲染**：对 PDF 缺失文字的局部区域优先使用随包 Poppler 按 **400 DPI** 渲染（6pt 字体由 96 DPI 的 8px 提升至 ~33px）再送 OCR；「框选 OCR」直接传屏幕的物理像素裁片。
- **防错底线**：OCR 识别结果默认在浮条展示原图裁片与识别文本，对 `0/O`、`1/I` 等易混字符提醒人工瞄一眼，**不直接触发无人值守自动复制**。

---

## 7. 风险优先级与分期实施顺序

| 级别 | 关键决策 |
| :--- | :--- |
| **P0 必须保证** | 自动复制使用本次实例、窗口、请求与文档版本的采样，计数段与页序已确认。保留组合键、请求取消与配置隔离。 |
| **P1 强烈建议** | 自动复制开关、单页异步解析与剪贴板 STA 退避重试、模态对话框暂停与恢复、`MyAcroPlugin` 缺失时自动回退“绑定当天目录 + 标题匹配”。 |
| **P2 后续迭代** | Phase 2 独立 RapidOCR 子进程（处理转曲铭牌与屏幕框选）、客户专属流水号规则预设、更多 PitStop 条码动作实机验证预设。 |

### 实施里程碑（MVP 先让车间用起来）
1. **Step 1 · 现场 PitStop 变量实测（15 分钟）**：在车间目标机 PitStop Pro 中实测确认当前版本的真实占位符格式（`%Page Number%` / `%pagenr%` / 中文变量）以及 `Total digits`、`Offset` 效果，登记为默认已验证预设。
2. **Step 2 · 纯解析与 PO 校验核心 + 单元测试**：实现 `PitStopSerialParserService` 与完整单测套件（`WindowsFormsApp3.Tests`），全绿通过。
3. **Step 3 · C++ 报信与 C# 最小读取端联调**：一起验证实例隔离、Unicode 路径、本次请求的新采样、超时、替换失败以及未保存检测。
4. **Step 4 · 明文 MVP**：指定文件、选页、单页提取、浮条和手动复制可独立交付。Step 3 与份数及页序验收通过后开放联动自动复制开关。PO 作为可选参考项。
5. **Step 5 · Phase 2 离线 OCR 兜底（按需迭代）**：接入 `ScreenRegionCaptureForm` 与独立 RapidOCR 子进程，支持转曲铭牌正文自动补检及「框选 OCR」。

---

## 8. 验收矩阵

| 层级 | 测试场景 | 期望结果 |
| :--- | :--- | :--- |
| **解析单测** | `DA396UK02050127000001-DA396UK02050127000200`（`Tail4`） | 首码完整、200 个，字段 `DA396UK0205012700%Page Number;padding=4;offset=0%` |
| **解析单测** | `32B0010127到32B0500127`（`Tail4` 与 `SmartDiff`） | `Tail4` 橙标预警“末尾 4 位未变”；`SmartDiff` 在无数量佐证时返回多解歧义，结合 `50张` 确认后预览首/次/尾码并输出 `32B%Page Number;padding=3;offset=0%0127` |
| **解析单测** | `222434-19117451-2611-00001到222434-19117451-2611-00008`（含一式两份） | 唯一号 8 个、每号 2 份、总计 16 件；保留全部短横线；干扰字段（`MODEL NO.` / `PO NO.` / 尺寸）绝不误判 |
| **PO 单测与集成** | 双区一致／冲突、仅一侧、双区未检出、未框选、空标签和 PO 裁片复核 | PO 结果仅更新提示。流水号复制和自动复制独立验证文档、流水号及页序条件，PO 裁片复核保留流水号段和页序。 |
| **跨进程联动实测** | 两实例同名、快速换页、同页编辑立即按键、保存失败、连续视图双页、替换时读句柄占用、退出残留 JSON、受保护模式、非本机代码页中文及 UNC | 记录目标机采样及写盘延迟（通知更新目标 <50 ms）；每次自动复制均核对请求、前台实例、文档、页及版本；无法验证、超时或写盘失败时不覆盖剪贴板。 |
| **无插件降级实测** | 目录仅有同名旧稿、多页未选页、Acrobat 未运行 | 提供候选及手动选页；不得将目录唯一命中认作当前标签或自动复制。 |
| **桌面稳定性实测** | 按钮直读、OCR 框选、主窗口模态选材暂停与恢复、连续 50 次切稿复制、混合 DPI | 点击浮条仍保持 Acrobat 焦点，过期请求不覆盖剪贴板，`dotnet test` 全套通过 |

## 9. 2026-12-03 实施与验证记录

- 工具箱功能工作树已接入单页提取、浮条手动复制、双区核对和快捷键。插件功能工作树已接入通知快照和按需采样。功能改动尚未提交。
- 工具箱 Release 相关及回归用例共 88 项通过。功能分支全套测试记录 686 通过、20 失败、3 跳过，基线对照记录 619 通过、26 失败、3 跳过，两者均因窗体测试停滞超时中止。四个仅在功能分支全套运行出现的失败用例，单独复跑时在基线和功能分支均通过。插件从空构建目录生成 x64 Release `.api`。
- 现场发现宿主机为 Acrobat 25.1.21078.0、PitStop Pro 24.03。宿主机现有插件保持原样。Hyper-V 虚拟机 `DotSource-Lab` 是 Windows 10 x64（19045），未安装 Acrobat 和 PitStop，已运行工具箱程序集中的 Tail4／Offset／PO 判定以及打包的 OCR 子进程。合成 `PO NO.: 5199272-UK` 在来宾机成功识别，单次约 6 秒。
- RapidOCR 在独立 x64 Python 虚拟环境安装 `tools/pitstop-ocr/requirements.txt` 的依赖后，通过 `tools/pitstop-ocr/build-worker.ps1 -Python <虚拟环境中的 python.exe>` 生成安装脚本可收录的目录。调试运行时将同一子进程目录放入 Debug 输出的 `ocr\PitStopOcrWorker`。当前样本是合成裁片，实单 6pt、OCR 拒识率、断网冷启动和混合 DPI 框选仍待实测。
- Acrobat SDK 通知和文件交换需在装有目标软件的 x64 环境完成联调。PitStop 的动作字段、首／次／尾码、未保存稿和多实例同名文件尚未经现场验收。自动复制开关保持默认关闭。
- 虚拟机已创建安装前检查点 `PitStop-联调安装前-20261203`。虚拟机内 `C:\DotSourceLab\Unattended\workspace` 已暂存测试插件和五份 PDF 样稿包。样稿覆盖同名不同路径、多页计数、PO 不一致、6pt 转曲正文和无 PO 稿。6pt 转曲样稿在宿主以 400 DPI 局部渲染后成功识别正文 PO，仍需在来宾验证完整界面流程和真实样张。
- 虚拟机工作区已暂存 `PitStopHelper-2.7.14-VM-Test.exe` 和解压后的 `PitStop-VM-fixtures`。测试安装包使用独立 AppId 和安装目录，包含 Poppler、Ghostscript、RapidOCR，文件大小 298761222 字节。来宾与宿主的 SHA-256 均为 `525d38bcd03490b182a7fc80c8584e19d2d0962f83d2b32baa6b67ea94220c73`。测试包和插件尚未在虚拟机安装，控制台保留给用户安装和授权 Acrobat 与 PitStop。
- 安装期间追加了两个跨进程文件协议反例。发现快照加残留的旧响应时，本次请求必须超时且清理自己的文件。同一进程报告两个有效插件会话时，工具箱拒绝发布采样请求。Windows 原生热键的隐藏窗测试也确认，组合键冲突会保留旧绑定，主窗句柄重建时会重新注册，销毁时会释放。Release 相关回归共 91 项通过。
- [桥接探针](../../tools/pitstop-acceptance/check-acrobat-bridge.ps1) 已暂存到虚拟机工作区。脚本在 Windows PowerShell 5.1 调用实际工具箱程序集，核对文件、页号、保存状态和每次请求的唯一性，并记录延迟。宿主上真实程序集在无 Acrobat 响应时正确拒绝；模拟未保存响应的连续四次采样也通过脚本核验。真实 Acrobat 通知和脏页采样尚待验收。
- 增测旧配置缺项和显式为 null 的迁移场景。两种配置均保持自动复制默认关闭，保存助手的负坐标窗位、工作目录和热键并重载后，材料窗口原有坐标不变。Release 相关回归共 93 项通过。

### 2026-12-03 虚拟机实机联调

- 验证环境为 Acrobat x64 25.001.21078、PitStop Pro 24.03。已安装测试工具箱和 `MyAcroPlugin.api`。同一中文样稿第 1 页 10 次、切到第 2 页后 6 次均获得匹配的已保存响应。保持第 2 页并修改 PDF 标题后，6 次都返回未保存状态并拒绝读盘资格，磁盘样稿哈希未变。
- 用“添加对象 → 文本”的变量面板设置总位数 4、偏移 50，捕获实际输入 `AA%Page Number;padding=4;offset=50%`，再直接粘贴该字段执行整篇文档。另存的结果 `PitStop-AddObject-0051-0053.pdf` 经 Poppler 逐页提取，分别得到独立文本 `AA0051`、`AA0052`、`AA0053`。输出 SHA-256 为 `87c61cb19f6f016b309fd571b62fa92ef09e74c94c1059f77e148220e3fd9ce8`。工具箱的页码模板已按实测格式更新，Release 相关测试 93 项通过。
- 真实 Acrobat 同名标签连续切换 50 次未串稿；通知优化版复跑 50 次亦为 0 次误取。两个独立 Acrobat 进程的同名稿各自发布会话；通过桥接探针和浮条分别查到前台文件。UNC 中文样稿在窗口稳定后 5 次采样路径完全匹配；修改 PDF 标题并保存后，文件哈希变化且 5 次采样恢复已保存状态。测试初期有过冷启动首次直读兜底，未写入剪贴板。
- 添加 `AVAppFrontDocDidChange` 并将通知采样前移到回调，文件写入仍在后台。Acrobat 空闲回调参数改用 3 tick（约 50 ms）。VM 最终版 12 次请求的中位数为 52.2 ms、P95 为 186.1 ms。以实际 Tab 键事件到观察到新快照计，最后 10 次为 34.1～72.9 ms；快照采样时间到观察文件为 5.1～6.0 ms。按键到新快照最慢仍超过 50 ms。
- 安装后的实际浮条通过了手动复制、绿灯自动复制、PO 不一致与未保存保留剪贴板、纯流水号明确免核后放行、无插件时只预选同名候选、双页可见时拒绝自动复制。F3 真实截图进入人工复核，Esc 取消未改变剪贴板；6pt 转曲正文按 400 DPI 局部渲染并 OCR，人工复核后和说明区 PO 一致。
- Release 全套串行运行 726 通过、0 失败、3 跳过。Poppler 来自现有工具目录，PDF 尺寸遗留诊断改用确定性临时样稿和实际断言。跳过项为既有 Excel 对话框和两个 UI 自动化用例。
- 现场已将测试实例的自动复制恢复为关闭。虚拟机只有一个 96 DPI 的 1280×768 显示器，混合 DPI 与负坐标副屏尚未实测。显式受保护模式、真实保存失败与实际生产铭牌样张仍待补测。VM 中曾见 `AdobeCollabSync.exe` 应用程序错误弹窗，主 Acrobat 和以上流程仍能继续，未确认该异常的原因。
- 更新后的独立测试包为 `PitStopHelper-2.7.14-VM-Test-r2.exe`（SHA-256 `6c9c2b5e832092353069600270dddf08b8cc5d162ed66249d780478796965c2b`），已校验暂存至虚拟机工作区。当前 VM 工具箱的可执行文件与本次 Release 编译一致。最新实测插件 SHA-256 为 `83cbe57f6249037e1a56b3980ba1baf554df587cb42cb218be54012550d209da`。

### 2026-12-03 按钮入口

- 按用户选择，悬浮条使用「读取 Acrobat 当前页」和「框选 OCR」按钮，主窗口可通过「菜单 → PitStop 流水号助手」打开。已移除助手两项全局快捷键及其配置，工具箱自身的其他热键保持原有行为。
- 虚拟机使用按钮版主程序。点击直读按钮后，助手显示正确的当前标签页、页号和 `BB%Page Number;padding=4;offset=50%`，Acrobat 保持前台。点击 OCR 按钮框选屏幕流水号后，复核面板显示 `BB0051–BB0053`。Release 相关测试 48 项通过。
- 本次工具箱测试安装包为 `PitStopHelper-2.7.14-VM-Test-r3-buttons.exe`，SHA-256 为 `8bf422d7fe78d94326d1e7763a1784b9d8208f633dadab2149a75ad4ce3de50a`。

### 2026-12-03 紧凑浮条

- 默认界面为 344 × 110（100% 缩放），一行提供「读当前页」「框选 OCR」「选 PDF」「复制字段」。展开「详情」后宽度相同，显示 PO 对照、页序、翻页、完整复制字段和设置。
- 虚拟机已更新，实测展开为 344 × 226，收起恢复 344 × 110；紧凑状态下复制得到 `BB%Page Number;padding=4;offset=50%`，Acrobat 保持前台。Release 相关测试 43 项通过。
- 测试安装包为 `PitStopHelper-2.7.14-VM-Test-r4-compact.exe`，SHA-256 为 `90138f696870b7a381789978adda414c8350b9d572281b9e3d73c5a09fb914f5`。

### 2026-12-03 虚拟机 `AdobeCollabSync.exe` 弹窗根因定位与修复

- **根因证据**：检查虚拟机 Windows 系统日志（`Application Popup`, Event ID 26）与应用日志（Event ID 1000/1001），确认为 Adobe Acrobat `25.1.21078.0` 自带云协作同步进程 `AdobeCollabSync.exe` 发生内存读访问冲突（`0xc0000005`，偏移 `0x6c88f0`），与 `MyAcroPlugin.api` 及工具箱代码无关。
- **实测排查过程**：单独设置 `HKCU\Software\Adobe\Adobe Acrobat\DC\Workflows\bNeedSynchronizer=0` 或补加 `FeatureLockDown\cServices` 策略后，Acrobat 25 仍会在启动时拉起 `AdobeCollabSync.exe -c` 与 `--type=collab-renderer`；为避免 `FeatureLockDown\cServices` 影响本地 Acrobat 工具菜单，已按备份还原 `cServices` 策略键。
- **已落地的可回退修复**：保留 `bNeedSynchronizer=0`，将 `C:\Program Files\Adobe\Acrobat DC\Acrobat\AdobeCollabSync.exe` 重命名为 `AdobeCollabSync.exe.disabled`，并在虚拟机工作区生成一键恢复脚本 `C:\DotSourceLab\Unattended\workspace\restore-acrobat-collabsync.ps1`（备份文件同在工作区）。注：若后续升级 Adobe Acrobat，新版本可能重新放回该文件，届时复核即可。
- **复测结果**：连续两轮冷启动 Acrobat、打开多份 PDF、关闭退出，均未启动 `AdobeCollabSync.exe`，无任何系统弹窗或事件日志报错；随后实测紧凑悬浮条（344 × 110）点击「读当前页」及 `Ctrl+Tab` 切标签页后再读，均准确切换目标文件并保持 Acrobat 前台焦点。

### 2026-12-03 方案 A 悬浮条升级与成品流水号字体/字号识别

- **底层字体与真实字号提取**：扩展 `PdfRegionTextExtractor` 与 `PitStopPdfTextLine`（新增按段 `PitStopPdfTextSpan`），自动剥离 PDF 嵌入子集 6 位随机前缀（如 `ABCDEF+Arial-BoldMT` → `Arial-BoldMT`），并按实际渲染上升/下降高度与字体 EM 度量及 `UserUnit` 计算真实渲染字号（pt），兼容 AI/CorelDRAW 常见的 `Tf=1` + `Tm/CTM` 缩放写法。
- **成品区精准匹配**：在 `PitStopSerialParserService.FindProductSerialStyle` 中优先定位成品正文区的原流水号/同构旧号/标签值 Span，避开底部“更改说明区”字样；若页面存在说明区但成品区无明文流水号，明确标记为「成品号已转曲或未检出」，不误用说明区字体。
- **方案 A 悬浮条落地**：重构 `PitStopSerialFloatingForm`（微软雅黑清晰字体、1px 边框 + 系统投影 + 左侧 4px 红绿灯状态条、整条顶栏可拖动、23px 小巧主按钮、22px 次级按钮）；新增完整流水号范围卡片（短号单行直出、长号起/止上下对齐并浅蓝高亮变动位，绝不省略截断），并在卡片底部展示「成品字样（字体 + pt 字号）」。
- **验证情况**：Release 编译通过，PitStop 相关 46 项单元测试全绿（含缩放矩阵字号提取、避开说明区、成品转曲判别、22 位超长号完整渲染）。已完成本机真实 .NET 4.8 WinForms 渲染自检（收起态 342 × 184，展开态 342 × 311），并将新版 `大诚重命名工具.exe` 覆盖部署至虚拟机。

### 2026-12-03 二次审核修复

- 字号改用 PDF 的 `Tf`、文本矩阵和页面变换计算，合成窄字体的 10 pt 样稿实测从误报 20 pt 恢复为 10 pt。正文来源未核对时，字体候选明确显示「来源待核对」。
- 起止码按真实字宽换行，变动段继续高亮。64 位测试码分成 39 位和 25 位两行；浮条每次内容重排后限制在当前屏幕工作区内，贴底读取时按钮没有越界。
- 虚拟机的 `restore-acrobat-collabsync.ps1` 已替换为安全版，旧脚本备份为 `restore-acrobat-collabsync.pre-review.ps1`。新版仅在 Acrobat 和同步进程都退出时继续，并核对备份哈希，保护后来安装的其他版本；仅撤销本次设置的关闭值。已通过模拟恢复及拒绝条件验证，本次只替换脚本。
- Release 全套串行运行 731 通过、1 失败、3 跳过。失败发生在材料选择窗口测试的 `editor.Focused` 断言，运行期间同时将虚拟机切到副屏前台。修复版安装包 `PitStopHelper-2.7.14-VM-Test-r5-audit-fixes.exe` 已校验并放入虚拟机工作区，SHA-256 为 `53b1d69214450fb48079ac51146a9f447c560bb3cf817403eb35eacbd8b2cf43`。

#### R5 安装包在 DotSource-Lab 的实测

- 已安装完整 R5 包并核对虚拟机实际运行的程序 SHA-256 为 `86df33506ae3dbfe395e23bacff041a09438a0ea530024f381e13d1468264da3`。使用该程序验证窄字形样稿的 `Tf=10` 显示为 10 pt。正文来源缺少证据时，说明区候选字体显示「来源待核对」。
- 在 Acrobat x64 打开合成 PDF 后点击「读当前页」，浮条直接读取当前文档。64 位起止码完整换行并高亮 `0051` 和 `0053`，详情显示 `padding=4`、`offset=50`。浮条贴底时高度由 90 px 增至 216 px，下边缘仍落在工作区下边界 728 px，Acrobat 保持前台。验证环境为虚拟机单显示器、96 DPI。
- Acrobat 运行时，恢复脚本提示先保存 PDF 并退出，随后以非零状态退出。已核对 Acrobat 进程和 AdobeCollabSync 文件状态。实际恢复未执行。虚拟机剪贴板中有无法无损备份的多格式数据，本轮验证了浮条的模板显示，未执行剪贴板写入。

#### 同日更新 · PO 作为参考项

- 号段与页序对话框已移除“确认无 PO”勾选。框选及 PO 裁片 OCR 供按需复核，复制首码、复制字段与自动复制资格均独立于 PO 状态。
- 54 项相关 Release 测试通过。使用 DotSource-Lab 的独立测试版复测了 PO 冲突合成稿与未检出 PO 的真实彩盒贴纸，两份均保留可用的「复制字段」和「复制首码」。本轮虚拟机保持自动复制关闭，剪贴板序号未变化。

#### 同日更新 · 审核修复（真实车间样稿增强与布局/OCR 边界修复）

- **真实车间 PDF 识别增强**：`PitStopSerialParserService` 排除紧跟电气/物理单位的短横线数值（如 `220-240 V~`、`50-60 Hz`）避免干扰范围提取；支持识别两侧重复带 `S/N:` / `SERIAL:` 前缀的范围（如 `S/N:码1-S/N:码2`）；`FindProductSerialStyle` 新增同行紧邻片段拼接（按行高容差）及成品区独立流水号标签（如 `Serial No.:`）样式回退，同时 `InstructionAnchors` 补充 `流水号由`。
- **界面布局与屏幕 OCR 修复**：`PitStopSerialFloatingForm` 的 PO 状态胶囊按文本实际宽度动态扩展（消除「未检出 PO」「PO 待核对」裁字），成品字样行优先预留右侧 `pt` 字号宽度防止长字体名把字号挤出边界；`PitStopSerialPresenter` 修复纯屏幕 OCR 模式下连续框选误清前一次结果及未校验 `Options.Variable` 的问题。
- **验证结果**：PitStop 相关 **57 项 Release 单元测试全绿**；主目录 5 份真实车间 PDF 实测中，`276`（`ArialMT 5 pt`）、`295`（`ArialMT 6 pt`）、`HYS002366`（`ArialMT 7 pt`）、`HYS002417`（`ArialMT 10 pt`）均准确命中号段与成品字样；新版已覆盖部署至 `DotSource-Lab` 并使用真实铭牌 `HYS002366` 在 Acrobat x64 上实测直读通过。
