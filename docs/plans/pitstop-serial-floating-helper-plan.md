# Acrobat 伴随式 PitStop 流水号与 PO 核对悬浮助手实施计划

> **日期**：2026-12-03（v3 二审修订，采用 MyAcroPlugin 桥接）
> **状态**：现场动作验证和纯解析可先行。联动自动复制需通过第 8 节的跨进程与 PO 验收。
> **协作项目**：
> - **主脑与 UI**：`D:\vibe_codeing\Prepress-toolbox`（`WindowsFormsApp3`，`.NET Framework 4.8` / C# 9 / x64 WinForms / AntdUI / iText 9.3.0 / Poppler）
> - **极薄报信桥接**：`D:\vibe_codeing\Adobe_Acrobat_code\MyAcroPlugin`（既有 x64 Adobe Acrobat DC C++ 插件，已具备 `LifecycleManager`、`SDKWrapper` 与 `nlohmann/json`）
> - **车间目标环境**：Adobe Acrobat Pro (64-bit) + Enfocus PitStop Pro

---

## 0. 关键架构决策与真机实测记录

1. **正式弃用 Acrobat IAC/COM (`AcroExch.App`)**：
   - 2026-12-02 在目标机（`Acrobat.exe 64-bit` 运行中）实测：`GetActiveObject("AcroExch.App")` 返回 `MK_E_UNAVAILABLE (-2147221021)`；`Dispatch / New-Object("AcroExch.App")` 持续阻塞 >15～25 秒无响应（受 64 位受保护模式/进程权限隔离影响）。为彻底杜绝按热键假死，**移除 COM 自动定位路线**。
2. **确立「`MyAcroPlugin` 极薄报信员 + `Prepress-toolbox` 主脑」分家架构**：
   - **C++ 插件侧只做极薄状态报信（约 1 个轻量模块，几乎无需随业务迭代重编）**：在 `MyAcroPlugin` 内监听 Acrobat 原生文档激活/翻页/保存/关闭事件，通过官方 SDK 毫秒级取得当前活动标签页的**完整磁盘路径、1-based 页码、未保存标记 (`needsSave`)、进程 PID 与递增序号**，原子写入本地共享状态 JSON。
   - **C# `Prepress-toolbox` 侧承担全部重逻辑与 UI**：单页坐标文本提取、流水号识别与 PitStop 字段转换、PO 双区校验、离线 OCR、不抢焦点悬浮条、热键与配置持久化。复用现有 iText 9.3.0 / Poppler / AntdUI / 单测体系，业务规则调整无需重启 Acrobat 重编 `.api`。
   - **无插件环境自动降级**：若目标机未安装 `MyAcroPlugin.api` 或状态文件过期，C# 侧自动无缝回退至「绑定当天工作文件夹 + 窗口标题匹配」/「拖入指定 PDF」/「屏幕框选 OCR」。

---

## 1. 操作流程与交付边界

核心目标是将印前人员在 Acrobat + PitStop Pro 中的重复动作压缩至 **1 键触发**，同时保持“来源、页号、版本、PO 状态”全程可核对：

| 入口 | 读取对象与权威来源 | 操作员看到的结果 |
| :--- | :--- | :--- |
| **直读热键（默认 `Ctrl+Shift+F2`）** | P1 异步请求前台 Acrobat 实例采样当前文档与页。P2 从绑定目录给出候选，确认完整路径和页后作为磁盘指定处理。P3 提供拖入或选文件入口。 | 标注来源和页号。未保存、超时或来源不确定时暂停自动复制，保留手动入口。 |
| **拖入／选择 PDF（保底与复核）** | 用户显式拖入浮条或选择的磁盘文件；单页直接读取，多页提供页号切换。 | 浮条标注 `已指定文件 · 磁盘版本 · 第 N 页`，记录文件大小与最后写入时间，变更时提示重读。 |
| **屏幕框选（OCR 阶段，默认 `Ctrl+Shift+F3`）** | 用户框定的物理像素画面，可指定为流水号、铭牌 PO 或说明区 PO。 | 展示裁片与识别结果；单次框选只产生对应区域证据，保留人工确认。 |

### 复制策略（兼顾防错底线与熟手效率）
- 浮条提供 **「复制 PitStop 字段」**、**「复制首码」**、**「复制说明区 PO」** 三个主操作按钮。
- **默认安全策略**：支持显式设置开关 **「绿灯直出自动复制 PitStop 字段」**（默认关闭，用户熟悉后可开启）。
- **绿灯直通条件**（必须全部满足才允许自动写入剪贴板）：
  1. 来源与页码明确且未过期（若为 Acrobat 联动，`needsSave == false`）；
  2. 流水号范围和计数段无歧义，当前作业的份数、逐页或重复编码映射已确认；
  3. 当前 PitStop 动作预设已标记为“本机已验证”；
  4. PO 为 `Consistent` 或有明确免核依据的 `NoPoApplicable`；
  5. OCR 候选已经人工确认；联动任务在写剪贴板及占用重试前复核当前文档、页、版本和本次请求。
- **红/黄灯强制拦截**：凡遇 `Mismatch`（双区 PO 不一致）、`SingleSideOnly`（尤其底部写有 PO 而正文缺失）、`NeedsReview`（计数段歧义 / OCR 疑字）、`needsSave == true`，**强制停止自动复制并醒目告警**，保护当前剪贴板不被误覆盖。

---

## 2. `MyAcroPlugin` 极薄报信桥接协议（跨进程零卡死）

### 2.1 插件侧新增模块（`D:\vibe_codeing\Adobe_Acrobat_code\MyAcroPlugin`）
- 新增 `src/features/ActiveDocBridgeModule.h` / `.cpp`，按 `IComponent` / `IFeatureModule` 规范注册到 `core/MyAcroPluginInit.cpp` 的 `LifecycleManager`。
- 订阅 Acrobat 原生通知（`AVAppRegisterNotification`）：
  - `AVDocDidActivate`（切换多标签页 / 切换文档窗口）
  - `AVPageViewDidChange`（翻页）
  - `PDDocDidSave`（检查 `err`，成功后重新读取实际标志及路径，失败保留待复核状态）；
  - `AVDocDidClose`（使旧文档失效，再采样剩余活动文档；避免访问已关闭文档的页面或路径）。通知快照供预览。同页编辑及连续滚动下的多页点击可能没有上述通知。自动复制须另由本次热键异步发起带唯一请求号的采样，插件在宿主主线程响应；页归属不明时请用户选页。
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
- **5 态业务判定（修正纯流水号无 PO 稿卡流程问题）**：

| 状态 | 触发条件 | 界面表现与放行规则 |
| :--- | :--- | :--- |
| `Consistent`（绿） | 两个独立区域各检出 1 个可信 PO，规范化后相同 | 绿标通过，允许参与绿灯直通复制 |
| `NoPoApplicable`（灰） | 当前订单／已确认版式明确免核 PO，或操作员对本文件版本明确确认无 PO，且没有相反证据 | 灰标“本稿无 PO 项”。纯条码稿正常放行；双区零命中且缺少免核依据、空标签、图片或转曲遮蔽均进 `NeedsReview`。有可信单侧值或冲突时优先黄／红灯。 |
| `Mismatch`（红） | 两侧均检出可信 PO 且规范化后不同（如 `5199271-UK` ≠ `5199272-UK`） | **红框强告警**，并排展示两值 + 一键复制底部 PO，**强制拦截自动复制** |
| `SingleSideOnly`（黄） | 仅一侧检出 PO（尤其“底部说明写了 PO、上方正文未找到”，高度疑似正文转曲或漏改） | 黄标醒目提醒人工核对（OCR 阶段可仅渲染缺失区局部 400 DPI 补检），**拦截自动复制** |
| `NeedsReview`（橙） | 区域归属不明、单区多候选、OCR 疑字或解析越界 | 橙标说明原因并提供人工确认/框选入口，**拦截自动复制** |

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
| `Add Object` / `Add Variable Text` / `Add Barcode` | 官方默认变量 **`%Page Number%`**（例：`DA396UK0205012700%Page Number%`）；在动作属性面板核对 `Total digits`（补零位数，默认 `4`）与数值 `Offset`。 |
| `Add Page Number`（Global Change） | 常用 **`%pagenr%`**（部分流程需抓取样本选数段）；预设提供 `%pagenr%` 模板及建议选段参考。 |
| 本机自定义模板（含中文版变量名） | 允许直接粘贴从车间本机 PitStop Pro “插入变量”复制的真实占位符并持久化；编辑后标“待验证”，实机跑通首/次/尾页后由用户点击“标记已验证”。 |

- **同步提示动作面板参数**：明确展示 `Total digits`（确认数段宽度）与 **`数值 Offset = 起始流水值 − 首个编码页页码`**（如起始 `0051` 且从第 1 页编，提示 `+50`），并与对象的 X/Y 位置偏移区分标注。

---

## 5. `Prepress-toolbox` 桌面集成与工程约束

| 模块 | 文件落点（`src/WindowsFormsApp3/`） | 实施要点 |
| :--- | :--- | :--- |
| **热键与托盘** | `Forms/Main/MainShellForm.cs` | 集中管理显隐、直读（`Ctrl+Shift+F2`）、框选（`Ctrl+Shift+F3`）热键；遵循现有 `GlobalAddAtom` + `RegisterHotKey(..., MOD_NOREPEAT)`，记录已注册 HWND/ID/按键并支持句柄重建重注册与退出释放；改键失败自动回滚并提示冲突。 |
| **悬浮条与框选** | `Forms/Utils/PitStopFloatingNative.cs`<br>`Forms/Utils/PitStopSerialFloatingForm.cs`<br>`Forms/Utils/ScreenRegionCaptureForm.cs` | P/Invoke 独立文件存放（沿用 `FloatingDropZoneNative.cs` 规范，避免破坏设计器）；浮条使用 `ShowWithoutActivation`、`WS_EX_NOACTIVATE`、`WM_MOUSEACTIVATE/MA_NOACTIVATE` 保持 Acrobat 焦点；主窗体进入模态选材框时暂停助手、退出后恢复；框选截屏先隐藏浮条，支持混合 DPI（125%/150%/200%）与负坐标副屏，`Esc` 取消不改剪贴板。 |
| **业务编排与解析** | `Presenters/PitStopSerialPresenter.cs`<br>`Services/PitStopSerialParserService.cs`<br>`Services/PdfRegionTextExtractor.cs`<br>`Services/AcrobatActiveFileResolver.cs` | Presenter 负责异步编排、取消令牌与防串稿；`PitStopSerialParserService` 纯无 UI 依赖，100% 可单测；剪贴板写入回 UI STA 线程并带有限次异步退避重试，每次重试前检查 `requestId` 是否已过期。 |
| **配置与位置持久化** | `Models/PitStopSerialOptions.cs`<br>`Services/ApplicationSettingsService.cs`<br>`Utils/AppSettings.cs` | 在 `application_settings.json` 新增强类型属性 `PitStopSerialOptions`（不走 `Convert.ChangeType` 通用 `GetValue<T>`），兼容旧配置缺字段与空值；浮条坐标使用独立键 `PitStopSerial.Bounds.*`（不碰硬编码选材窗键的 `WindowPositionManager`），拖动结束落盘并按当前工作区钳位恢复。 |

---

## 6. 离线 OCR 阶段规划（Phase 2 独立迭代）

基于 2026-12-02 对 365 份真实威立德/大诚文件的全量统计，**95%+ 贴纸/铭牌均为 PDF 明文**，因此 OCR 作为 Phase 2 独立模块接入，不阻塞明文 MVP 上线：
- **架构隔离**：采用独立 x64 CPU **RapidOCR** 子进程（stdin/stdout 传递请求编号与识别结果，超时/取消立即回收进程与临时裁片），彻底避免 `.NET Framework 4.8` 与 `CefSharp`/`WebView2`/`Krypton` 的 DLL 绑定冲突及 Inno Setup 打包的 WinRT 包身份限制。
- **高精度局部渲染**：对 PDF 缺失文字的局部区域优先使用随包 Poppler 按 **400 DPI** 渲染（6pt 字体由 96 DPI 的 8px 提升至 ~33px）再送 OCR；屏幕 `F3` 框选直接传物理像素裁片。
- **防错底线**：OCR 识别结果默认在浮条展示原图裁片与识别文本，对 `0/O`、`1/I` 等易混字符提醒人工瞄一眼，**不直接触发无人值守自动复制**。

---

## 7. 风险优先级与分期实施顺序

| 级别 | 关键决策 |
| :--- | :--- |
| **P0 必须保证** | 自动复制使用本次实例、窗口、请求与文档版本的采样；免核 PO 有明确依据，计数段与页序已确认；保留组合键、请求取消与配置隔离。 |
| **P1 强烈建议** | 绿灯直出自动复制开关；单页异步解析与剪贴板 STA 退避重试；模态对话框暂停与恢复；`MyAcroPlugin` 缺失时自动回退“绑定当天目录 + 标题匹配”。 |
| **P2 后续迭代** | Phase 2 独立 RapidOCR 子进程（处理极少数转曲铭牌与 `F3` 屏幕框选）、客户专属流水号规则预设、更多 PitStop 条码动作实机验证预设。 |

### 实施里程碑（MVP 先让车间用起来）
1. **Step 1 · 现场 PitStop 变量实测（15 分钟）**：在车间目标机 PitStop Pro 中实测确认当前版本的真实占位符格式（`%Page Number%` / `%pagenr%` / 中文变量）以及 `Total digits`、`Offset` 效果，登记为默认已验证预设。
2. **Step 2 · 纯解析与 PO 校验核心 + 单元测试**：实现 `PitStopSerialParserService` 与完整单测套件（`WindowsFormsApp3.Tests`），全绿通过。
3. **Step 3 · C++ 报信与 C# 最小读取端联调**：一起验证实例隔离、Unicode 路径、本次请求的新采样、超时、替换失败以及未保存检测。
4. **Step 4 · 明文 MVP**：指定文件、选页、单页提取、浮条和手动复制可独立交付。Step 3 与 PO、份数及页序验收通过后开放联动自动复制开关。
5. **Step 5 · Phase 2 离线 OCR 兜底（按需迭代）**：接入 `ScreenRegionCaptureForm`（`Ctrl+Shift+F3`）与独立 RapidOCR 子进程，补齐极少数转曲铭牌正文区自动补检与屏幕任意框选能力。

---

## 8. 验收矩阵

| 层级 | 测试场景 | 期望结果 |
| :--- | :--- | :--- |
| **解析单测** | `DA396UK02050127000001-DA396UK02050127000200`（`Tail4`） | 首码完整、200 个，字段 `DA396UK0205012700%Page Number%`、`Total digits=4`、`Offset=0` |
| **解析单测** | `32B0010127到32B0500127`（`Tail4` 与 `SmartDiff`） | `Tail4` 橙标预警“末尾 4 位未变”；`SmartDiff` 在无数量佐证时返回多解歧义，结合 `50张` 确认后预览首/次/尾码并输出 `32B%Page Number%0127` |
| **解析单测** | `222434-19117451-2611-00001到222434-19117451-2611-00008`（含一式两份） | 唯一号 8 个、每号 2 份、总计 16 件；保留全部短横线；干扰字段（`MODEL NO.` / `PO NO.` / 尺寸）绝不误判 |
| **PO 单测与集成** | 双区一致／冲突、仅一侧、订单免核、双区转曲、空标签、免核稿出现 PO、重复份数页序未定 | 已知免核且无相反证据才可放行。双区漏读／冲突、单侧或页序未定时保留剪贴板。 |
| **跨进程联动实测** | 两实例同名、快速换页、同页编辑立即按键、保存失败、连续视图双页、替换时读句柄占用、退出残留 JSON、受保护模式、非本机代码页中文及 UNC | 记录目标机采样及写盘延迟（通知更新目标 <50 ms）；每次自动复制均核对请求、前台实例、文档、页及版本；无法验证、超时或写盘失败时不覆盖剪贴板。 |
| **无插件降级实测** | 目录仅有同名旧稿、多页未选页、Acrobat 未运行 | 提供候选及手动选页；不得将目录唯一命中认作当前标签或自动复制。 |
| **桌面稳定性实测** | 热键冲突回滚、句柄重建、主窗体模态选材暂停/恢复、连续 50 次切稿复制、混合 DPI | 保持 Acrobat 焦点，过期请求不覆盖剪贴板，退出干净释放热键，`dotnet test` 全套通过 |
