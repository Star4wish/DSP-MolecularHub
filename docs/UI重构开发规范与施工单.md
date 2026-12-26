# 分子装配枢纽（DSP-MolecularHub）UI 重构开发规范与施工单

> **状态**：**v2 已定稿，可直接交由开发模型（Gemini Helium）一次性完整落地**  
> **适用仓库**：`C:\XCM\DSP MOD\DSP-MolecularHub`（目标版本基线：`0.3.0` + DSPCore `0.2.0` + DSP `0.10.35.29088`）  
> **配套定稿设计稿**：[UI设计稿-槽位控制台.md](UI设计稿-槽位控制台.md)、[UI设计稿-链式配方模板.md](UI设计稿-链式配方模板.md)  
> **本施工单性质**：零猜测工程手册。所有 DSPCore 方法签名与原版 `Assembly-CSharp.dll` 行为均已通过元数据/IL 核实，开发时直接照此施工即可。

---

## 1. 全局工程红线与已锁定架构

1. **窗口尺寸严格对齐 DSPCore 原生壳体**
   - `UiWindow.WindowWidth = 1082f`、`UiWindow.WindowHeight = 767f`（禁止沿用旧草稿 `1000×840`）。
   - 沿用现有外边距：`RootSideInset = 20f`、`RootTopInset = 54f`、`RootBottomInset = 14f` → 根节点可用内容区 **`1042 × 699`**。
2. **已锁定信息架构（一次落地三大视图）**
   - 顶栏常驻：一级三 Tab（`槽位控制台` / `库存与分配` / `配方模板`）+ 异常状态快捷胶囊 + 实时功率 + `仓 X/60 格` + `[60格仓库]` 主按钮。
   - 视图 A（`槽位控制台`）：左栏 `2×4` 宽卡片矩阵（只读状态/进度/模式徽章/星级）+ 右栏单槽检查器（精细控制 + 可滚动超宽原料清单）。
   - 视图 B（`库存与分配`）：顶部 60 格空间分配可视化分段条 + 下方左右双栏可滚动原料/产物清单（含只读链式标签）。
   - 视图 C（`配方模板`）：顶栏搜索与操作 + 左侧模板库列表（含 8 格迷你图标条）+ 右侧三态原地工作区（详情差异预检 / 保存表单 / 导入预览与一键套用）。
   - 底部常驻：随 Tab 动态切换操作提示的页脚（`30px`）。
3. **绝对禁止与明确废除项**
   - **废除**右键借壳打开原版 `UIAssemblerWindow` 只读镜像的整套逻辑。
   - **废除**旧草稿的伪需求「显示排序 `↑/↓` / `[按编号]` / `[状态优先]`」。保持物理槽 `#1..#8` 位置稳定。
   - **禁止**修改基础 `HubConst.SlotSpeedInt`（`10000`）与功耗数值模型（`WorkEnergyPerTick = 360000L`、`IdleEnergyPerTick = 7200L`）。
   - **禁止**实现链式生产「内部中转锁」（视图 B 的「内部链式 / `→ 供给 槽#N`」标签仅作只读展示）。
   - **禁止**使用 `JsonUtility` 序列化嵌套 `List`（项目历史教训：会静默丢字段）；模板与本地库统一使用纯托管二进制/Base64 codec。
   - **禁止**修改 `HubStateCodec` schema v2（`.dspcore` 侧车保持 v2 不变）。
   - **禁止**硬编码未走 `HubText` 的界面中文（所有新增可见文案必须登记 `zh-CN` / `en-US` 双语 key）。
   - **禁止**引入外部 AssetBundle、第三方 NuGet 或新建第二个 `Harmony` 实例。
   - **保持** `tests/HubStateCodec.Tests` 离线单测工程不依赖 Unity / 游戏 DLL。

---

## 2. 【必读防坑】`AssemblerComponent.forceAccMode` 与 `productive` 真值表

> [!CAUTION]
> **纠正旧 DS v1 草稿的严重反写错误**：原版字段 `AssemblerComponent.forceAccMode` 的字面含义是 **Force Accelerate Mode（强制生产加速模式）**，旧草稿把 `true/false` 含义写反了！开发时务必严格遵循以下反编译核实的真值表。

已反编译核实 `Assembly-CSharp.dll` 中 `UIAssemblerWindow.OnIncSwitchClick`、`UIAssemblerWindow.RefreshIncUIs`、`AssemblerComponent.Export`、`AssemblerComponent.Import`、`AssemblerComponent.SetRecipe`：

| `recipeExecuteData.productive` | `slot.forceAccMode` | 游戏实际模式 | UI 表现与操作 |
| :---: | :---: | --- | --- |
| `false`（如建筑类配方） | 任意（强制加速） | **生产加速** | 高亮 `[⚡ 生产加速]`；禁用 `[✦ 额外产出]`（`interactable = false`），悬停/点击提示「该配方仅支持生产加速」 |
| `true`（普通可增产配方） | **`false`（默认）** | **额外产出** | 高亮 `[✦ 额外产出]`；可点 `[⚡ 生产加速]` 写入 `forceAccMode = true` |
| `true`（普通可增产配方） | **`true`** | **生产加速** | 高亮 `[⚡ 生产加速]`；可点 `[✦ 额外产出]` 写入 `forceAccMode = false` |

### 持久化与 struct 写回铁律
1. **天然持久化，不升级 `.dspcore` 侧车**：
   - `AssemblerComponent.Export / Import` 已将 `forceAccMode` 写入主存档 `.dsv`。
   - `HubComponent.DspCore.cs` 的 `CompleteInitialization()` 先执行 `AdoptSlotPoolIds()` 再执行 `Init()`，随后 `ImportRecipes()` 对 `current > 0` 的存活槽**不会调用 `SetRecipe`**，因此原版恢复的 `forceAccMode` 完整保留。
   - 当用户换配方或清空槽位触发 `SetRecipe` 时，原版语义会自动归位 `forceAccMode = false`（默认额外产出）。
2. **`AssemblerComponent` 是值类型 `struct`**：
   - 修改 `forceAccMode` **必须**直接赋给数组元素：
     ```csharp
     fs.assemblerPool[poolId].forceAccMode = forceAcc;
     ```
     或先修改局部副本后调用 `WriteSlot(fs, index, ref slot)`。严禁改完局部变量后忘写回！
3. **语义防混淆封装**：
   - 方法命名必须直接写明 `forceAcc`（不要写成含义暧昧的 `extraProduct`），避免后续维护再次写反：
     - `bool TrySetSlotForceAccMode(int index, bool forceAcc, out string reason)`
     - `int SetAllSlotsForceAccMode(bool forceAcc)`（跳过空槽与 `forceAcc == false && !productive` 的不可额外产出槽，返回实际发生变更的槽数）

---

## 3. DSPCore 0.2.0 已核实精确 C# API 签名速查表

以下签名均已从 `refs/DSPCore.dll` 反射核实，可直接调用：

### 3.1 布局与容器
- `GridDsl.Grid(...)` / `GridDsl.ContentCard(...)` / `GridDsl.FooterCard(...)` / `GridDsl.BuildLayout(UiWindow, RectTransform, LayoutGrid)`
- `RectTransform UiPageLayout.CreateContentCard(RectTransform parent, string objectName, float left, float top, float width, float height, bool strong)`
- `void UiPageLayout.SetCardState(RectTransform card, CardVisualState state)`（`CardVisualState.Normal` / `Strong` / `Selected`）
- `void UiPageLayout.AddStrongAccent(RectTransform parent)`（3px 左侧强调条；可通过返回的/子对象 `Image` 按状态改色）
- `UiPageLayout.AddHorizontalDivider(...)` / `UiPageLayout.AddVerticalDivider(...)`
- `Text UiPageLayout.AddCenteredText(RectTransform parent, string label, int fontSize, UiTextTone tone, TextAnchor anchor, float left, float top, float width, float height, string objectName, bool wrap, UiTextMaterialMode materialMode = UiTextMaterialMode.Default)`
- `Text UiPageLayout.AddCenteredText(RectTransform parent, string label, int fontSize, Color color, TextAnchor anchor, float left, float top, float width, float height, string objectName, bool wrap)`
- `RectTransform UiPageLayout.CreateScrollableArea(RectTransform parent, string objectName, float left, float top, float width, float height, float contentHeight, Color? backgroundColor)`
  - 返回滚动内容区 `RectTransform`；每次条目数量变化时同步更新 `contentRt.sizeDelta = new Vector2(contentRt.sizeDelta.x, Mathf.Max(viewportHeight, totalHeight))`。
- `RectTransform UiPageLayout.CreateScrollableContentCard(RectTransform parent, string objectName, float left, float top, float width, float height, float contentHeight, bool strong)`（另有带 `bool showScrollbar` 重载）

### 3.2 交互控件与弹窗
- `UiProgressBar UiProgressBar.CreateProgressBar(RectTransform parent, string objectName, float left, float top, float width, float height, Color fillColor, Color? trackColor)`
  - `SetProgress(float progress01)`、`SetFillColor(Color color)`
- `UiFlatButton UiFlatButton.CreateFlatButton(float x, float y, RectTransform parent, string label, int fontSize, Action<int> onClick)`
  - 链式：`WithSize(width, height)`、`WithTip(string tip, float delay)`、`SetLabelText(string)`；定位复用现有辅助 `UiRectTransformUtils.NormalizeRectWithMidLeft(button, x, y, parent)`。
- `UiImageButton UiImageButton.CreateImageButton(float x, float y, RectTransform parent, Proto proto, float width, float height, string tipTitle, string tipContent)`
  - `WithClickEvent(Action onLeftClick, Action onRightClick)`
  - **坑点**：`Proto == null` 时 `UiImageButton` 仍会绘制纯白色图片！空槽/无图时必须设 `icon.spriteImage.enabled = false`。
- `InputField UiWindow.AddInputField(float x, float y, RectTransform parent, string text, int fontSize, string objName, UnityAction<string> onChanged, UnityAction<string> onEditEnd)`
  - 返回 `UnityEngine.UI.InputField`；通过 `((RectTransform)input.transform).sizeDelta = new Vector2(w, h)` 调整宽高。
  - **坑点**：任意 `InputField.isFocused == true` 时，`_OnUpdate` 捕获 `KeyCode.Escape` 应优先调用 `input.DeactivateInputField()` 并 `return`，避免输入时误关整个枢纽窗口。
- `UiCheckBox UiCheckBox.CreateCheckBox(float x, float y, RectTransform parent, bool check, string label, int fontSize)`
  - 注意事件签名为无参 **`Action`**：`cb.OnChecked += () => { ... bool v = cb.Checked; ... };`。
- `UiDialogWindow.ShowConfirm(string title, string message, Action onConfirm, Action onCancel, string confirmText, string cancelText)`
- `UiDialogWindow.ShowMessage(string title, string message, string confirmText, Action onConfirm)`

### 3.3 性能与对象池铁律
- `HubWindow._OnUpdate` 保持 **10Hz（`0.1s`）节流刷新**；用户点击按钮后的即时反馈直接调用对应刷新方法。
- **严禁**在 10Hz 刷新循环里 `Destroy`/`Instantiate` 行对象！以下动态列表全部采用 **`List<RowView>` 只增不减对象池**，超出数量时 `row.Root.SetActive(false)`：
  1. 视图 A 右侧检查器：输入原料行池、产物输出行池（兼容 RecipeSlots 10~20+ 种输入）
  2. 视图 B：需求原料行池、产物与内部流转行池
  3. 视图 C：模板列表行池

---

## 4. 模块化施工清单（按顺序一次落地）

### 4.1 文件结构规划
新增文件（需确认 `DSP-MolecularHub.csproj` 默认包含 `**\*.cs`，只需排查 `Compile Remove` 仅排除了 `tests\` 与 `refs\`）：
- `UI/HubSlotsView.cs` — 视图 A（左栏 `2×4` 槽位卡片矩阵 + 右栏单槽检查器）
- `UI/HubInventoryView.cs` — 视图 B（60 格分配分段可视化条 + 双栏可滚动原料/产物清单）
- `UI/HubTemplateView.cs` — 视图 C（顶栏搜索与操作 + 左列表 + 右三态原地工作区）
- `Save/HubTemplateCodec.cs` — 纯托管零 Unity 依赖编解码（`MHT1:` 交换码 + `MHTF` 本地库）
- `Core/HubTemplateStore.cs` — 本地模板库读写与原子落盘（`BepInEx/config`）

修改文件：
- `Core/HubFeeder.cs`、`Core/HubComponent.cs`、`Core/GridAllocator.cs`
- `UI/HubWindow.cs`（重构为顶栏框架 + Tab 切换 + 全局遥测 + 10Hz 调度，彻底移除镜像逻辑）
- `Patches/Patches.cs`（清理镜像调用；**保留**防御性前缀与延迟接管）
- `Plugin.cs`（清理 `OnBeforeLoad` / `OnNewGame` 中的镜像调用）
- `Common/HubText.cs`（登记全部新增 `zh-CN` / `en-US` 文案）
- `tests/HubStateCodec.Tests/HubStateCodec.Tests.csproj` + `Program.cs`（接线并补齐模板 codec 离线测试）

---

### 4.2 模块 A：核心数据接口契约（`HubFeeder.cs` / `HubComponent.cs` / `GridAllocator.cs`）

1. **状态枚举与 UI 快照结构**（建议放在 `Core/HubComponent.cs` 或 `UI/HubUiModels.cs`，均 `internal`）：
   ```csharp
   internal enum HubSlotStatus
   {
       Empty = 0,
       NoPower = 1,
       OutputFull = 2,
       Running = 3,
       MissingInput = 4
   }

   internal struct HubSlotUiSnapshot
   {
       public int Index;                // 0..7 物理槽号
       public int RecipeId;             // 0 = 空槽
       public ERecipeType RecipeType;
       public HubSlotStatus Status;
       public bool Ready;               // assemblerPool 组件有效且 id 匹配
       public bool Productive;          // recipeExecuteData.productive
       public bool ForceAccMode;        // false=额外产出, true=生产加速
       public int Time;
       public int TimeSpend;
       public int ExtraTime;
       public int ExtraTimeSpend;
       public int CycleCount;
       public float Progress01;         // Clamp01(time / timeSpend)
       public float ExtraProgress01;    // extraTimeSpend > 0 ? Clamp01(extraTime / extraTimeSpend) : 0
       public int FeedLevel;            // SlotInputLevel；无有效输入时 -1
       public int LastOutputLevel;      // 运行时最近入库批次等级；未产 -1
       public int InputCount;           // requires.Length
       public int MissingInputCount;    // served[i] < requireCounts[i] 的项数
       public bool HasBuffer;           // served/incServed/produced 任一 > 0
   }
   ```
2. **新增运行时字段 `lastOutputLevel`（`Core/HubFeeder.cs`）**：
   - `private readonly int[] lastOutputLevel = { -1, -1, -1, -1, -1, -1, -1, -1 };`
   - 在 `PushSlotProductsToStorage` 中：仅当 `num > 0`（确实向筛选格写入产物）时执行 `lastOutputLevel[index] = level;`。
   - 在 `ClearSlotFeedLevels(int index)` 中同步 `lastOutputLevel[index] = -1;`。
   - **不入档**（读档未产前显示 `—`）。
3. **只读无副作用输出阻塞判定 `IsSlotOutputBlocked(int index)`**：
   - 读取 `slot.produced` 与 `slot.recipeExecuteData.products`；若存在任意 `products[p] > 0 && produced[p] > 0` 且当前仓库 `st.grids` 中没有任何 `filter == itemId && count < (stackSize > 0 ? stackSize : 1)` 的可用筛选格，返回 `true`。
   - **严禁**调用 `AddProductToFilteredGrid` 或修改 `lastFullItem`/`lastEmptyItem`。
4. **状态判定优先级（严格按从高到低）**：
   1. `Empty`：`!Ready || recipeId <= 0`
   2. `NoPower`：`powerConId <= 0` 或 `consumerRatio <= 0` 或 `networkServes[networkId] <= 0`（需判空与数组越界）
   3. `OutputFull`：`IsSlotOutputBlocked(index) == true`
   4. `Running`：`slot.replicating == true`
   5. `MissingInput`：有配方但既非上述状态也未 `replicating`
   - `GameMain.isPaused == true` 时不阻断 UI 10Hz 刷新，保留当前真实状态。
5. **增产模式写入接口**：
   - `bool TrySetSlotForceAccMode(int index, bool forceAcc, out string reason)`：
     - 校验 `TryGetSlotRef` 与组件有效；
     - 若 `recipeId > 0 && !forceAcc && (slot.recipeExecuteData == null || !slot.recipeExecuteData.productive)`，返回 `false` 并给出本地化原因（仅支持生产加速）；
     - 否则 `fs.assemblerPool[slotIds[index]].forceAccMode = forceAcc;` 返回 `true`。
   - `int SetAllSlotsForceAccMode(bool forceAcc)`：遍历 0..7 已配置且就绪槽位，仅当目标值合法且与当前不同时写入，返回修改槽数。
6. **分配汇总与视图 B 全量数据接口**：
   - `GetAllocationSummary(out bool ok, out string reason, out int size, out int inputGrids, out int productGrids, out int reservedGrids, out int freeGrids)`：直接读取 `allocOk` / `allocReason` / `allocInputCount` / `allocProductCount` / `allocReservedCount` 与 `EnsureStorage()?.size ?? HubConst.GridCount`。
   - `CollectInventoryOverview(...)`：遍历 0..7 存活槽位聚合：
     - `inputs` 列表：每项含 `ItemId`、`Stock`（`GetHubStock`）、`ConsumerMask`（bit `0..7` 表示槽 `1..8`）、`ProducerMask`、`IsInternal`（`ProducerMask != 0`）、`IsMissing`（任一消费槽该输入 `served < need`）。
     - `products` 列表：每项含 `ItemId`、`Stock`、`BackedUpCount`（所有槽 `produced` 之和）、`ProducerMask`、`ConsumerMask`、`IsChainFeed`（`ConsumerMask != 0`）。
     - 无 8 项数量上限；按 `IsMissing`/`BackedUpCount` 优先或 `ItemId` 升序排序以保证界面稳定不闪烁。
7. **模板预检与原子套用接口（`Core/HubComponent.cs` / `GridAllocator.cs`）**：
   - 保留现有 `ApplyRecipesExact(int[] recipes)` 供蓝图/剪贴板继续调用。
   - 新增供模板视图专用的预检与套用方法（内部共用同一套逻辑，不复制分配/退款代码）：
     ```csharp
     internal bool PreviewTemplateRecipes(
         int[] templateRecipes,
         bool skipInvalid,
         out int[] effectiveRecipes,
         out string[] slotIssues,   // 长度 8；null/空串 = 无问题
         out bool allocOk,
         out string allocReason,
         out int requiredGrids,     // inputCount + productCount + reserved
         out int totalGrids,
         out int skippedCount,
         out bool identical)

     internal bool TryApplyTemplateRecipes(
         int[] templateRecipes,
         bool skipInvalid,
         out int changedCount,
         out int skippedCount,
         out string failReason)
     ```
   - 规则：
     - 对每个 `rid > 0` 校验：`LDB.recipes.Select(rid) != null`、`HubConst.IsRecipeTypeAllowed(proto.Type)`、`history == null || history.RecipeUnlocked(rid)`。
     - `skipInvalid == false` 且存在任意无效槽 → `TryApplyTemplateRecipes` 不改任何槽位/库存，返回 `false` 并列出失败槽原因。
     - `skipInvalid == true` → 无效槽在 `effectiveRecipes[i]` 中保留 `current[i]`（原槽不动）。
     - 通过 `TryPlanAllocation(effectiveRecipes, ...)` 容量预检 → 通过后 `TryApplyAllocation(..., returnOrphansToPlayer: true)` → `RecordAllocation(...)` → 仅对 `effectiveRecipes[i] != current[i]` 的槽位调用 `RefundSlotToStorageOrPlayer` → 最后一次性 `ApplyRecipeToPool`。
     - 解决旧 `ApplyRecipesExact` 返回 `int` 时无法区分「配方一致（0 改动）」与「预检失败（0 改动）」的问题。

---

### 4.3 模块 B：模板纯托管 Codec、本地库与离线单测

1. **`Save/HubTemplateCodec.cs`（零 Unity / DSP 游戏类型依赖）**
   - 常量：
     - `CodePrefix = "MHT1:"`、`CodeVersion = 1`、`SlotCount = 8`、`MaxNameChars = 24`、`MaxNameUtf8Bytes = 80`、`MaxRecipeId = 1000000`、`MaxCodePayloadBytes = 256`
     - `FileMagic = "MHTF"`（4 ASCII 字节）、`FileVersion = 1`、`MaxTemplates = 64`、`MaxFileBytes = 16384`
   - 数据类：`internal sealed class HubTemplateRecord`（`string Name`、`int[] Recipes` 长度固定 8、`long UpdatedAtUtc`）。
   - 校验规则 `ValidateName(string rawName, out string normalized, out string error)`：
     - `Trim()` 后长度 `1..24` 字符；UTF-8 编码后 `<= 80` 字节；禁止任何 `char.IsControl(c)` 控制字符。
   - **交换码二进制载荷（小端）**：
     - `magic "MHT1"` (4B) | `version=1` (`int32`, 4B) | `nameLen` (`int16`, 2B, `0..80`) | `nameUtf8` (`nameLen` B) | `recipes[0..7]` (`8 × int32`, 32B)
     - 文本形式：`"MHT1:" + Convert.ToBase64String(bytes)`（无换行）。
     - 解析时先剔除所有空白字符（兼容聊天软件自动换行），校验前缀、Base64、长度上限 `<= 256`、magic、version、UTF-8 合法性（`new UTF8Encoding(false, true)`）、每个 `recipeId` 在 `0..1_000_000`。
   - **本地模板库文件格式（小端）**：
     - `magic "MHTF"` (4B) | `version=1` (`int32`, 4B) | `count` (`int32`, 4B, `0..64`) | `record*`
     - 每条 `record`：`nameLen` (`int16`, 2B) | `nameUtf8` (`nameLen` B) | `recipes[0..7]` (`8 × int32`, 32B) | `updatedAtUtc` (`int64`, 8B)
     - 读取时拒绝尾随垃圾字节与超 `MaxFileBytes` 的文件。
   - 提供静态方法：`EncodeCode`、`TryDecodeCode`、`WriteLibrary`、`ReadLibrary`、`ValidateName`、`IsAllEmpty`。

2. **`Core/HubTemplateStore.cs`**
   - 存储路径：`Path.Combine(BepInEx.Paths.ConfigPath, "org.xcm.dsp.molecularhub.templates.dat")`（跨存档共享，绝不写游戏安装目录或插件目录）。
   - 保护：`DSPGame.IsMenuDemo` 为 `true` 时禁止写入/修改文件。
   - 懒加载：首次打开模板页或调用 `EnsureLoaded()` 时读盘；若文件损坏（抛出 `InvalidDataException` 等），将原文件重命名为 `<原路径>.corrupt-<yyyyMMddHHmmss>` 备份（绝不删除用户数据），新建内存空库并置 `LastWarning` 供 UI 提示。
   - 原子写入：先写入 `<path>.tmp` 并 `Flush(true)`；原文件存在时用 `File.Replace(tmp, path, path + ".bak")`（失败时退化为删除/移走旧文件再 `File.Move`）；任何 I/O 异常均回滚内存列表并向上返回明确错误原因。
   - 增/改/删接口：`SaveOrOverwrite(string name, int[] recipes, bool overwrite, out bool conflict, out string error)`、`Delete(string name, out string error)`、`GetAll()`（返回只读副本）。

3. **离线单测接线（`tests/HubStateCodec.Tests`）**
   - `HubStateCodec.Tests.csproj` 中 `<EnableDefaultCompileItems>false</EnableDefaultCompileItems>`，**必须手动添加**：
     ```xml
     <Compile Include="..\..\Save\HubTemplateCodec.cs" Link="HubTemplateCodec.cs" />
     ```
   - `Program.cs` 新增测试组覆盖：
     - `MHT1:` 中英文往返（含中文边界 24 字符 / 72B；27 中文超 80B 拒绝）
     - 带空格/换行的 Base64 粘贴容错
     - 全 0 空模板编码/解码往返
     - 非法前缀 / 错误版本 / 截断字节 / 负 recipeId / 超 `1_000_000` recipeId / 控制字符名称 全部拒绝
     - `MHTF` 0 条 / 多条 / 64 条上限往返；65 条拒绝；尾随脏字节拒绝

---

### 4.4 模块 C：废除右键镜像窗精确清理清单

| 文件 | 动作 | 明细 |
| --- | --- | --- |
| `UI/HubWindow.cs` | **删除** | `mirrorSlotIndex`、`mirrorPoolId`、`mirrorHubEntity`、`mirrorFactory`、`mirrorSavedRecipeId`、`mirrorSavedRecipeType`、`vanillaWinPosSaved`、`vanillaWinOriginalPos`、`VanillaWinYOffset`、`IsSlotMirrorActive`、`EndSlotMirror()`、`EndSlotMirrorForHub(int)`、`CloseMirrorVanillaWindow()`、`CloseMirrorVanillaWindowIfAny()`、`RestoreVanillaWindowPos()`、`OnSlotRightClick(int)` 借壳逻辑、`ShowDetailFallback(int)`、`BuildDetailText(int)` |
| `Plugin.cs` | **删除调用** | `OnBeforeLoad` 与 `OnNewGame` 中对 `HubWindow.EndSlotMirror()` 与 `HubWindow.CloseMirrorVanillaWindowIfAny()` 的调用 |
| `Patches/Patches.cs` | **删除调用** | `ProcessPendingTakeover()` 中的镜像收尾块；`UIAssemblerWindow_OnClose_Postfix` 整个移除（已无镜像窗位置需要还原） |
| `Core/HubComponent.cs` / `HubRegistry.cs` | **检查并清理** | 全局搜 `EndSlotMirror` / `NoteSlotRecipeRestored` / `IsSlotMirrorActive`，确保零残留调用（`NoteSlotRecipeRestored` 无外部引用可移除或保留私有注释） |
| `Patches/Patches.cs` | **必须保留** | ① `UIAssemblerWindow_OnAssemblerIdChange_Prefix`（零成本防止游离 `entityId==0` 组件被任何外部途径塞入原版窗导致 NRE）；② `OpenVanillaStorage(true)` / `ShouldKeepOpenWithStorage` / `OnVanillaStorageClosed`；③ `ProcessPendingTakeover` 下一帧延迟开窗防 `0xc0000005` 崩溃 |

---

### 4.5 模块 D：UI 窗口与三大视图详细布局（基于 `1042 × 699` 内区）

#### 4.5.1 主壳 `UI/HubWindow.cs`（`1082 × 767`）
使用 `GridDsl.Grid` 三行结构（`rowGap: 8f`、`margin: Inset(20, 54, 20, 14)`）：
- Row 0：`Px(46f)` 顶栏导航与遥测条（`ContentCard`）：
  - `[槽位控制台]` `108×30`、`[库存与分配]` `108×30`、`[配方模板]` `96×30`（选中态高亮，未选中态普通）。
  - 异常快捷胶囊（仅数量 > 0 显示，点击自动切至 Tab 0 并选中首个该状态槽位）：`缺料 N`（Warning）、`满仓 N`（Error）、`未供电`（Muted）。
  - 功率读数（Gold，沿用 `FormatWatt` 与 `21.6 MW` 上限）+ `仓 X/60 格` 按钮（带绿/红状态点，点击直达 Tab 1）。
  - 右端 `[60格仓库]` `96×30`（调用 `OpenVanillaStorage(true)`）。
- Row 1：`Fr(1f)`（约 `607px` 高）主视图挂载区，重叠放置三个子容器（按 Tab 切换 `SetActive`）：
  - `HubSlotsView`、`HubInventoryView`、`HubTemplateView`。
- Row 2：`Px(30f)` 页脚（`FooterCard`）：左动态操作提示（随 Tab 切换）+ 右 `60Hz 驱动 · 10Hz UI 刷新`。
- **打开智能选中**：`OpenForEntity` 打开后按优先级选中：① 首个 `OutputFull` 或 `MissingInput` 槽 → ② 首个非空槽 → ③ 槽 `0`。
- **ESC 处理**：若当前 `HubTemplateView.HasFocusedInput()` 为 `true`，先 `DeactivateInputField()` 消费本次 ESC；否则关闭窗口并连带关闭原版仓库窗（维持现有 `_OnClose` 逻辑）。

#### 4.5.2 视图 A：`UI/HubSlotsView.cs`
双列布局（`cols: [Fr(1f), Px(368f)]`, `columnGap: 12f` → 左 `662px`、右 `368px`）：
- **左栏（8 槽矩阵）**：
  - 顶条 `28px`：左 `配方槽位` + `X / 8 已配置`；右 `[全额外产出]` `84×24`、`[全生产加速]` `84×24`、`[+ 存为模板]` `86×24`（切 Tab 2 并进保存态）、`[清空全部]` `76×24`（弹 `UiDialogWindow.ShowConfirm`）。
  - `2×4` 网格：单卡 ≈ `325 × 136`（`columnGap: 10f`, `rowGap: 8f`），含：
    - 左侧 3px 状态强调色条（`Running` 绿 / `MissingInput` 琥珀 / `OutputFull` 红 / `NoPower` 蓝灰 / `Empty` 灰）
    - `#1..#8` 角标 + `48×48` 配方图标按钮（左键图标 = 打开 `UIRecipePicker`；空槽显示 `+` 提示）
    - 配方名（最多 `12` 字 + `…`）+ 状态灯与状态文字
    - 进度条（`SetFillColor` 随状态色）+ `68% · 120.0/m`
    - 底行：只读增产策略徽章（`额外产出` / `生产加速`）+ 配方类型 + `4★→5★`（或 `无增产`）
  - **点击规则**：单击/右键卡片主体 = 仅选中该槽并刷新右栏检查器（**不弹配方窗**）；双击卡片或点左侧图标 = 弹 `UIRecipePicker`。
- **右栏（单槽检查器 `368 × 607`）**：
  - 空槽态：居中引导文案 + `[选择配方]` 主按钮 + `[套用模板]` 次按钮。
  - 非空态（自上而下固定分区 + 滚动原料区）：
    1. **身份头**（`88px`）：`52×52` 图标 + `槽位 #N` + 配方类型 + `ID` + 完整配方名 + `[更换配方]` + `[清空槽位]`（0.35s 防抖，带点退款）。
    2. **状态与进度**（`68px`）：状态徽章 + `周期 Xs · 槽速 Y×` + 主进度条；若 `!forceAccMode && feedLevel > 0 && extraTimeSpend > 0` 显示细 `额外产出` 副进度条。
    3. **增产策略与品质**（`92px`）：两段互斥 `[额外产出]` / `[生产加速]`（0.5s 防抖；`!productive` 时禁用 `[额外产出]`；切换后 `UIRealtimeTip.Popup` 提示「下一批生效」）；下面两格并排：`喂入等级`（`4★` / `0 点` / `—`）与 `最近产物`（若高于喂入等级则 Positive 绿色高亮）。
    4. **输入原料区（`Fr(1f)`，使用 `CreateScrollableArea` + 行对象池）**：标题显示 `输入原料（N 种）` 与 `M 项缺料 / 备料充足`；每行高 `28px`，显示状态点、物品名、`备 X/Y`、`仓 Z`、`N★`。
    5. **产物输出区**（`82px`）：标题显示分配健康状态；最多可见 2 行（若超过 2 种产物支持滚动），显示物品名 `×cnt/批`、`积 N`（`>0` 红字）与 `仓 M`。

#### 4.5.3 视图 B：`UI/HubInventoryView.cs`
上下结构（`rows: [Px(92f), Fr(1f)]`, `rowGap: 10f`）：
- **顶部 60 格分配可视化卡**（`92px`）：
  - 标题 + 状态标签（`分配正常` / `分配失败：<allocReason>`）。
  - 分段水平比例条（用 4 个纯色 `Image` 按 `inputGrids/size`、`productGrids/size`、`reservedGrids/size`、`freeGrids/size` 实时排宽）。
  - 图例：`输入筛选 X 格` · `产物筛选 Y 格` · `预留缓冲 Z 格` · `空闲可用 W 格` · `总计 / 60 格`。
- **下方左右双栏（`cols: [Fr(1f), Fr(1f)]`, `columnGap: 12f`）**：
  - 左栏 `需求原料清单`：筛选按钮 `[全部]` `[缺料]` `[外部输入]` `[内部链式]` + `CreateScrollableArea` 行对象池；每行高 `44px`，显示物品名、`内部链式`/`外部输入` 标签、缺料警告、`供：槽#A · 槽#B`（内部链式补 `· 产自 槽#C`）、仓内库存 `×N`。
  - 右栏 `产物与内部流转`：摘要 `共 N 种产物 · 背压 M 项` + `CreateScrollableArea` 行对象池；每行高 `44px`，显示物品名、只读标签 `→ 供给 槽#X` 或 `成品输出`、来源槽位、仓内库存 `×N`、槽内积压（`>0` 红字 `槽积压 +N`）。

#### 4.5.4 视图 C：`UI/HubTemplateView.cs`
上下结构（`rows: [Px(44f), Fr(1f)]`, `rowGap: 10f`）：
- **顶栏工具条**（`44px`）：搜索 `InputField`（过滤模板名与包含的配方名）+ `N / 64` + `[+ 保存当前 8 槽]` + `[导入模板码]` + `[复制当前码]`。
- **下方双栏（`cols: [Px(420f), Fr(1f)]`, `columnGap: 12f`）**：
  - 左栏 `本地模板库`：`CreateScrollableArea` 行对象池，每行高 `62px`，显示模板名、`N 槽`（或 `空模板`）+ `可用`/`含异常`、8 格迷你图标条（`20×20` ×8）、更新日期（`yyyy-MM-dd`）；点击切换右侧为该模板详情预检态。
  - 右栏三态原地工作区（不弹二级/三级子窗口）：
    1. **态 1 · 详情与预检**：`2×4` 槽位差异卡片（对比当前枢纽标注 `新增` / `替换` / `将清空` / `不变` 与非法原因）+ `ApplyRecipesExact` 容量预检条（需 `X / 60` 格）+ 异常时显示 `UiCheckBox`「跳过无效槽，仅套用其余有效槽位」+ 右上 `[导出码]`/`[删除]`（`ShowConfirm`）+ 底部 `[套用到当前枢纽]`（空模板额外弹 `ShowConfirm` 确认）。
    2. **态 2 · 保存当前 8 槽**：名称 `InputField`（自动建议前两槽配方名组合，≤24 字符）+ `2×4` 当前槽位只读快照 + 8 槽全空禁用保存提示；重名时原地弹 `ShowConfirm` 询问覆盖。
    3. **态 3 · 导入模板码（`MHT1:`）**：多行/宽 `InputField` + `[从剪贴板粘贴]`（读 `GUIUtility.systemCopyBuffer`）+ `[解析并预览]` + 预览结果 `2×4` 校验区 + 底部 **`[仅保存到库]`** 与 **`[保存并立即套用]`** 双按钮。
- **剪贴板导出回退**：`GUIUtility.systemCopyBuffer = code`；若抛异常则弹出 `UiDialogWindow.ShowMessage` 提示或置于只读文本框供手动复制。
- **主菜单/无枢纽保护**：`DSPGame.IsMenuDemo` 或 `hub == null` 时禁用保存/套用/删除写操作。

---

## 5. `Common/HubText.cs` 新增双语词条表（建议全集）

在 `HubText.Table` 中补齐以下 key（`zh-CN` / `en-US`）：

| Key | zh-CN | en-US |
| --- | --- | --- |
| `molecularHubTabSlots` | 槽位控制台 | Slot Console |
| `molecularHubTabInventory` | 库存与分配 | Inventory & Grids |
| `molecularHubTabTemplates` | 配方模板 | Templates |
| `molecularHubBtnStorage` | 60格仓库 | 60-Slot Storage |
| `molecularHubBtnClearAll` | 清空全部 | Clear all |
| `molecularHubBtnClearSlot` | 清空槽位 | Clear slot |
| `molecularHubBtnChangeRecipe` | 更换配方 | Change recipe |
| `molecularHubBtnPickRecipe` | 选择配方 | Choose recipe |
| `molecularHubBtnApplyTemplate` | 套用模板 | Use template |
| `molecularHubBtnSaveTemplate` | + 存为模板 | + Save template |
| `molecularHubBtnAllExtra` | 全额外产出 | All extra |
| `molecularHubBtnAllSpeed` | 全生产加速 | All speed |
| `molecularHubModeExtra` | 额外产出 | Extra products |
| `molecularHubModeSpeed` | 生产加速 | Production speed |
| `molecularHubModeOnlySpeed` | 该配方仅支持生产加速 | This recipe only supports speed mode |
| `molecularHubModeNextBatch` | 增产策略已切换，下一批生效 | Mode switched; applies to next batch |
| `molecularHubStatusRunning` | 运转 | Running |
| `molecularHubStatusMissing` | 缺料 | Missing input |
| `molecularHubStatusFull` | 满仓 | Output full |
| `molecularHubStatusNoPower` | 未供电 | No power |
| `molecularHubStatusEmpty` | 空槽 | Empty |
| `molecularHubClearAllConfirm` | 将清空 {0} 个槽位配方，槽内缓存与旧配方独占库存按增产点数退回玩家。确认？ | Clear {0} slot recipes? Buffered items and old-recipe stock will be refunded with points. |
| `molecularHubInvAllocTitle` | 60 格共享仓库分配 | Shared 60-Grid Allocation |
| `molecularHubInvAllocOk` | 分配正常 | Allocation OK |
| `molecularHubInvAllocFail` | 分配失败：{0} | Allocation failed: {0} |
| `molecularHubInvFilterAll` | 全部 | All |
| `molecularHubInvFilterMissing` | 缺料 | Missing |
| `molecularHubInvFilterExternal` | 外部输入 | External |
| `molecularHubInvFilterInternal` | 内部链式 | Internal chain |
| `molecularHubInvChainOutput` | 成品输出 | Final output |
| `molecularHubInvBackedUp` | 槽积压 +{0} | Buffered +{0} |
| `molecularHubTplSearchHint` | 搜索模板名称或配方… | Search name or recipe… |
| `molecularHubTplSaveCurrent` | + 保存当前 8 槽 | + Save current 8 |
| `molecularHubTplImport` | 导入模板码 | Import code |
| `molecularHubTplExportCurrent` | 复制当前码 | Copy current code |
| `molecularHubTplApply` | 套用到当前枢纽 | Apply to hub |
| `molecularHubTplSaveOnly` | 仅保存到库 | Save to library |
| `molecularHubTplSaveAndApply` | 保存并立即套用 | Save & apply |
| `molecularHubTplSkipInvalid` | 跳过无效槽，仅套用其余有效槽位 | Skip invalid slots and apply the rest |
| `molecularHubTplEmptyLibrary` | 还没有模板，点击上方「+ 保存当前 8 槽」创建。 | No templates yet. Click "+ Save current 8" to create one. |
| `molecularHubTplEmptySaveBlock` | 当前 8 个槽位全为空，无需保存为空模板。 | All 8 slots are empty; nothing to save. |
| `molecularHubTplConfirmClear` | 此模板会清空目标枢纽全部 8 个槽位，并退还有关库存与点数。确认继续？ | This template clears all 8 slots and refunds stock with points. Continue? |
| `molecularHubTplConfirmDelete` | 确认永久删除模板「{0}」？此操作不可恢复。 | Permanently delete template "{0}"? This cannot be undone. |
| `molecularHubTplOverwrite` | 已存在同名模板「{0}」，是否覆盖？ | Template "{0}" already exists. Overwrite? |
| `molecularHubTplCodeCopied` | 模板码已复制（{0} 字节） | Template code copied ({0} bytes) |
| `molecularHubTplNoChange` | 模板与当前 8 槽配方一致 | Matches current 8 slots |
| `molecularHubTplApplied` | 已应用模板「{0}」：{1} 槽 | Applied "{0}": {1} slots |
| `molecularHubTplAppliedSkipped` | 已应用模板「{0}」：{1} 槽（跳过 {2} 槽） | Applied "{0}": {1} slots ({2} skipped) |
| `molecularHubTplBadCode` | 模板码无效 | Invalid template code |
| `molecularHubTplBadVersion` | 模板码版本不支持（需要 v1） | Unsupported template version (need v1) |
| `molecularHubTplCorrupt` | 模板码损坏或字段越界 | Corrupt template code or out-of-range field |
| `molecularHubTplNameInvalid` | 名称须为 1–24 个字符（UTF-8 ≤ 80 字节）且不含控制字符 | Name must be 1–24 chars (UTF-8 ≤ 80 bytes) with no control chars |
| `molecularHubTplLimit` | 模板数量已达上限（64） | Template limit reached (64) |
| `molecularHubTplIoFail` | 模板文件读写失败：{0} | Template file I/O failed: {0} |

---

## 6. 编译、离线测试与实机验收清单

### 6.1 自动化构建与离线测试（编码完成后必跑）
```powershell
dotnet build "c:\XCM\DSP MOD\DSP-MolecularHub\DSP-MolecularHub.csproj" -c Release
dotnet build "c:\XCM\DSP MOD\DSP-MolecularHub\DSP-MolecularHub.csproj" -c Debug
dotnet run --project "c:\XCM\DSP MOD\DSP-MolecularHub\tests\HubStateCodec.Tests\HubStateCodec.Tests.csproj" -c Release
```
通过标准：Release 与 Debug 均 **0 Error、0 Warning**；离线测试全部 **PASS**。

### 6.2 实机 GUI 验收清单
- [ ] 窗口尺寸 `1082×767`，1080p 下不遮挡底部建造栏；三 Tab 切换流畅无闪烁。
- [ ] 打开窗口自动选中首个异常槽（或首个非空槽）；单击卡片只选中不弹 `UIRecipePicker`；点图标/双击/点「更换配方」弹出配方选择器。
- [ ] 右键不再打开原版 `UIAssemblerWindow` 镜像；全仓库无残留镜像调用；`UIAssemblerWindow_OnAssemblerIdChange_Prefix` 保留生效。
- [ ] `productive == true` 的配方切换 `[额外产出]`（`forceAccMode=false`）/ `[生产加速]`（`forceAccMode=true`）立即生效并提示「下一批生效」，存读档后保持；`productive == false` 的配方禁用 `[额外产出]`。
- [ ] 4 种状态（运转/缺料/满仓/未供电）与顶栏异常胶囊跳转定位准确；`[全额外产出]` / `[全生产加速]` 批处理正常。
- [ ] `[60格仓库]` 打开后枢纽窗常驻联动；关闭枢纽窗连带关仓库窗。
- [ ] RecipeSlots 10+ 超宽输入在检查器与视图 B 均可纵向滚动查看，不截断、不溢出。
- [ ] 视图 B 的 60 格分配分段条与仓库实际筛选格一致，内部链式标签正确标记产消槽位。
- [ ] 视图 C 支持保存、搜索、详情差异预检、跳过无效槽应用、空模板二次确认、导出/导入 `MHT1:`、重名覆盖确认、删除确认，且重开游戏后模板仍在 `BepInEx/config`。
- [ ] 输入框聚焦时按 Esc 仅失焦，不误关窗口。
- [ ] 切语言（zh-CN / en-US）文案完整，无硬编码中文残留。
