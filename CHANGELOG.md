# Changelog

## 0.3.1 R2 重打包 — 2027-01-01

本批次只改发布包，不改程序集（`DSP-MolecularHub.dll` 仍为 0.3.0.0）、不改物品/配方/科技 ID、不改 `.dspcore` 侧车存档格式。

- 发布包补齐根级 `icon.png`（256×256）；`manifest.json` 的 `description` 重写为 127 字符摘要，版本号升为 0.3.1（R2 不允许覆盖已发布版本）。
- 三张图标仍是内嵌资源，启动时自动解压到插件目录 `Resources\`，无需随包分发。

## 0.3.0 建造栏落格修复与开发期能力清理批次 — 2026-12-31

本批次不改版本号（仍为 `0.3.0`）、不改物品/配方/科技 ID、不改仓库与 `.dspcore` 侧车存档格式。

- **修复：枢纽没有出现在建造菜单第 8 页第 10 格**：
  - 根因：原版 `UIBuildMenu.StaticLoad()` 只执行一次，且早于 DSPCore 应用本物品数据（实机取证：StaticLoad 时物品 6007 的 `BuildIndex` 仍为 0、名称仍是 `Unknown Item`），所以只在 `Configure` 里写 `item.BuildIndex = 810` 不会让枢纽进入 `protos`，枢纽在建造栏任何位置都不显示。
  - 修法：改用 DSPCore 0.3.0 建造栏绑定 `ItemProtoBuilder.BuildBar(8, 1, 10, BuildBarConflictPolicy.KeepExisting)`（分类 8 / 原版第 1 排 / 第 10 格；不抢占其它作者已声明的槽位），由 DSPCore 在 `StaticLoad` 之后投射并同步 `BuildIndex`；`item.BuildIndex` 保留为兼容兜底（其它 MOD 按它扫描占用）。
  - 实机验证：DSPCore 日志出现 `Applied build bar slot category 8, row 1, index 10 -> item 6007.`，`UIBuildMenu.protos[8,10]` 为物品 6007（取证用的临时探针验证后已删除，未随包发布）。
- **清理开发期能力（Release 不再包含）**：
  - `selftest` / `probeanim` / `probeins` / `probestats` 四个隐藏诊断开关及其绑定、`Common/DiagProbe.cs` 探针全部改为 `#if DEBUG`。
  - `hub-debug.json` 状态快照写盘、枢纽仓库格子拦截的 `debug=1` 放行改为 `#if DEBUG`。
  - 设置页诊断项「调试日志与探针」改名为「调试日志」，Release 下只保留详细日志。
- **验证**：Release 构建 0 警告 / 0 错误（`244,736 B`，SHA256 `F755845C44361C2F631240A633B72ACB344861BF72FB5215ED72DC84D4A02035`）；实机加载、进最新存档、建造栏投射两次均无异常；成品 DLL 内不含 `bbprobe` / `hub-debug.json` / `selftest` / `probe*` / `IcarusInject` / `HubSelfTest` / `DiagProbe` 字符串。

## 0.3.0 图标重制、白糖无限提速科技与机械黎明联动批次 — 2026-12-31

本批次不改版本号（仍为 `0.3.0`）、不改既有物品/配方/科技 1993 ID、不改仓库与 `.dspcore` 侧车存档格式。

- **图标重制（克制青金配色，对齐游戏内模型）**：
  - 物品/配方图标（`Resources/molecularhub-item.png`，80×80 RGBA 透明底）与模组封面（`icon.png`，256×256 RGBA）基于原版重组制造台图标 `assembler-4.png` 保留完整外观轮廓与透明通道，按模型青金配色重新调色（深墨青机身 + 拉丝暗金边饰 + 柔和青绿光束，预乘 Alpha 缩放避免白/黑晕）。
  - 解锁科技 1993 图标（`Resources/molecularhub-tech.png`，80×80 RGBA 透明底）与提速科技 3993 图标（`Resources/molecularhub-speed-tech.png`，80×80 RGBA 透明底）改为与原版科技树风格一致的纯白剪影（`RGB=255,255,255`，8× 超采样抗锯齿 Alpha：1993 为八节点轨道环与三原子分子核心，3993 为同源分子核心 + 双向上加速箭头）。
  - 三张图作为 `EmbeddedResource` 内嵌进程序集，在 `Awake` 时逐字节比对解压至插件目录 `Resources\`，经 DSPCore 0.3.0 公开 API `Mod.Resources.MountIconDirectory` 挂载为 `molecularhub/*`（注：DSPCore 0.3.0 `6C438A30...` 中 `IconFromEmbedded` 为 `internal`）。移除对默认图标的旧青金强染色覆盖，保留 `Resources/molecularhub-hub.png` 磁盘覆写退路。
- **新增无限提速科技「分子装配加速」（`ID=3993`，稳定键 `molecular-hub-speed-tech`）**：
  - 位于升级页 `TechPage.Upgrade` `(9, -55)`（紧邻原版研究速度 `3901–3904` 下方），隐式前置 `[1993, 1508]`（需分子装配枢纽与宇宙矩阵解锁）。
  - 哈希与白糖消耗完全对标原版研究速度 Ⅳ（`3904`）：`Level=1..10000`、`HashNeeded=0`、`LevelCoef1=14400000`、`Items=[6006]`、`ItemPoints=[2]`（Lv.1 = 14.4M hash / 8,000 白糖，每级线性 +14.4M hash / +8,000 白糖）。
  - 每级**加算**提升 `+1×` 槽位制造速度（1× → 2× → 3× …）；移除 `ApplyQualitySpeedBonus` 中未装 `DSPQualitySystem` 时提前返回的限制，等级变化立即应用并同步写入 `slot.speed` 与 `slot.speedOverride`；属性面板速度行改为动态 `Nx8`，并补丁 `TechProto.UnlockFunctionText` 显示双语加成说明。
- **机械黎明 MOD 联动（`org.xcm.dsp.mechdawn`）**：
  - 通过 `Chainloader.PluginInfos` 运行时检测（不添加 `BepInDependency`，保持单硬依赖 `DSPCore`）。
  - 检测到机械黎明时，科技 `1993` 的研究材料改为 `分子装配枢纽(6007)×1`（`ItemPoints=1`、`PropertyOverrideItems=[6007]`）、仅允许手动研究（`IsLabTech=false`）、研究哈希降至 `3600`；通过注册阶段、`TechProto.Preload` `Postfix(Priority.Last)`、`OnLoadingFinished` 与运行期 `GameMain.history` 初始化守卫确保覆盖优先级。
- **UI 实际生产速度显示与 `DSPQualitySystem` 共存修复（#8）**：
  - 修复原料充足时 UI 实际生产速度略低于配方速度的问题（原用 `Time.realtimeSinceStartup` 2 秒墙钟差除以整数 `CycleCount`）：在 `UI/HubUiModels.cs`、`UI/HubWindow.cs`、`UI/HubSlotsView.cs` 中引入 `HubSlotRateMath`，改按逻辑 tick 精确口径计算速率。
  - 修复与 `DSPQualitySystem` 共存时的建筑品质增速 Bug（`Core/HubFeeder.cs`）：`QsValueOf` 改为按类型字典缓存 `Dictionary<Type, PropertyInfo> qsValueProps`（修复单类型缓存遇到 `QualityFixedString`/`QualityFixedFloat` 抛 `TargetException`）；`ApplyQualitySpeedBonus` 更新 `slot.speed` 时同步调用 `SyncSlotSpeedOverride` 保持 `speedOverride`/`extraSpeed` 一致并保留提速科技缩放。
- **离线与实机验证**：Release 构建 **0 警告 / 0 错误**（`282,624 B`，SHA256 `E7328339D3AB28C852AB4D0178C49A3CF963A53ECD96CB6A96C4876DDE3654F9`）；`tools/verify-migration.ps1` **81 项 PASS**；`HubStateCodec.Tests` **112 项 PASS**（新增提速科技等级/槽速/哈希/白糖单测）；已部署 DLL、`icon.png` 与 `Resources/*.png` 至游戏 `BepInEx\plugins\DSP-MolecularHub\`，并在 `TESTMD` 完成实机加载与窗口渲染验收（0 异常，槽位控制台 UI 显示正常）。

## 0.3.0 标签页合并与科技坐标同步批次 — 2026-12-29

本批次只调整内容注册位置与对应校验，版本仍为 `0.3.0`，不改物品/配方/科技 ID、槽位与存档格式。

- **取消独立「分子装配枢纽」页签**：删除 `Plugin.RegisterHubTab()` 及 `HubConst.TabId` / `HubConst.TabIconId` / `HubConst.RuntimeTab` 等自定义 `TabSlot` 定义，全仓不再调用 `Mod.RegisterTab`（`Mod.RegisterTab=0`）。
- **物品/配方并入原版建筑页**：物品 6007 与配方 163 改挂 `TabSlot.Vanilla(2)` 第 4 行第 10 格（R4C10），`GridIndex=2410`；配方仍以 `r.GridIndex = hubItem.GridIndex` 跟随物品格位。
- **科技坐标同步**：科技 1993 的 `HubConst.TechPosition` 由 `(72f, -4f)` 移至 `(125f, -4f)`。
- **校验脚本同步**：`tools/verify-migration.ps1` 移除旧的 `Mod.RegisterTab(...)` 源码断言与 `DSPCore.ModExtensions::RegisterTab` IL 元数据检查，新增 `TabSlot.Vanilla(2), 4, 10` 与 `r.GridIndex = hubItem.GridIndex` 两条 `Plugin.cs` 断言。
- **验证**：Release 构建 0 Error / 0 Warning；`HubStateCodec.Tests` 100/100 PASS。

## 0.3.0 UI 重构落地批次 — 2026-12-26（版本仍 0.3.0，**离线构建与单测通过，待实机 GUI 验收**）

按《UI重构开发规范与施工单》（v2 定稿）及配套设计稿（`docs/UI设计稿-槽位控制台.md`、`docs/UI设计稿-链式配方模板.md`）一次性落地全部 4 个模块，彻底废除右键借壳原版制造台只读镜像，升级为 DSPCore 原生 `1082×767` 三视图工作台。未修改 `HubConst.SlotSpeedInt`（`10000`）、功耗模型（`360000` / `7200`）与 `.dspcore` 组件侧车 schema v2。

- **模块 A｜核心数据接口与增产策略契约（`UI/HubUiModels.cs`、`Core/HubFeeder.cs`、`Core/HubComponent.cs`）**：
  - 新增 `HubSlotStatus`（按 `Empty → NoPower → OutputFull → Running → MissingInput` 优先级判定）与 `HubSlotUiSnapshot` 只读快照；新增无副作用 `IsSlotOutputBlocked(int)` 与 `IsHubPowered()`，新增运行时 `lastOutputLevel[]`（仅实际向筛选格入库时记录，`ClearSlotFeedLevels` 同步归 `-1`，不入档）。
  - 纠正并严格落地原版 `AssemblerComponent.forceAccMode` 真值表（`productive == false` 强制生产加速；`productive == true` 时 `forceAccMode == false` 为额外产出、`true` 为生产加速），直接写回 `assemblerPool` 值类型数组元素（天然随 `.dsv` 持久化）；提供单槽 `TrySetSlotForceAccMode` 与批量 `SetAllSlotsForceAccMode`。
  - 新增 `GetAllocationSummary` 与无 8 项上限的 `CollectInventoryOverview`（聚合产消槽位掩码、缺料标记、槽内积压与内部链式流转）。
  - 新增模板专用 `PreviewTemplateRecipes` 与 `TryApplyTemplateRecipes`，与蓝图/剪贴板 `ApplyRecipesExact` 共用同一套预检、分配、带点退孤儿、受影响槽带点退款与批量写入流程，区分「配方一致（0 改动）」与「预检失败」。
- **模块 B｜纯托管模板编解码与本地库（`Save/HubTemplateCodec.cs`、`Core/HubTemplateStore.cs`）**：
  - 新增零 Unity/游戏依赖的 `HubTemplateCodec`：实现 `MHT1:` Base64 交换码（小端二进制载荷 ≤256 B，兼容空白/换行粘贴，名称 1–24 字符且 UTF-8 ≤80 B、禁止控制字符，严格 UTF-8 解码）与 `MHTF` v1 本地模板库格式（上限 64 条、≤16 KiB，拒绝尾随脏字节）。
  - 新增 `HubTemplateStore`：跨存档存放于 `BepInEx/config/org.xcm.dsp.molecularhub.templates.dat`；支持懒加载、`DSPGame.IsMenuDemo` 写保护、损坏文件自动重命名为 `.corrupt-<时间戳>` 备份并重建空库，以及 `.tmp` + `Flush(true)` + `File.Replace` 原子落盘与异常内存回滚。
- **模块 C｜废除右键原版制造台只读镜像（`UI/HubWindow.cs`、`Plugin.cs`、`Patches/Patches.cs`、`Core/HubFeeder.cs`、`Core/HubComponent.cs`）**：
  - 彻底移除 `OnSlotRightClick` 借壳逻辑、`mirror*` 状态字段、`EndSlotMirror*`、`CloseMirrorVanillaWindow*`、`RestoreVanillaWindowPos`、`NoteSlotRecipeRestored`、`ShowDetailFallback`/`BuildDetailText` 及 `Patches.UIAssemblerWindow_OnClose_Postfix`（全仓镜像符号零残留）。
  - 保留 `UIAssemblerWindow_OnAssemblerIdChange_Prefix`（零成本防御游离 `entityId==0` 组件被外部途径重入原版窗 NRE）、`ProcessPendingTakeover` 下一帧延迟接管与 `OpenVanillaStorage(true)` 常驻联动逻辑。
- **模块 D｜主窗口壳体、三大视图与双语词条（`UI/HubWindow.cs`、`UI/HubSlotsView.cs`、`UI/HubInventoryView.cs`、`UI/HubTemplateView.cs`、`UI/HubUiHelpers.cs`、`Common/HubText.cs`）**：
  - **主壳体（`1082×767`）**：顶栏常驻一级三 Tab（`槽位控制台` / `库存与分配` / `配方模板`）、异常快捷胶囊（`缺料` / `满仓` / `未供电`，点击直达对应槽位）、实时功率、`仓 X/60 格` 分配状态入口与 `[60格仓库]` 主按钮；打开窗口智能选中首个异常槽或非空槽；保持 10Hz 节流刷新，动态列表全部采用只增不减对象池；输入框聚焦时按 `Esc` 优先失焦不误关窗口。
  - **视图 A · 槽位控制台**：左 `662px` `2×4` 宽卡片矩阵（3px 状态色条、进度、速率、增产徽章、星级流转；单击/右键仅选中，双击或点图标弹 `UIRecipePicker`；顶部支持 `[全额外产出]`/`[全生产加速]`/`[+ 存为模板]`/`[清空全部]` 二次确认）+ 右 `368px` 单槽检查器（身份头、主/额外产出双进度条、0.5s 防抖增产策略切换、喂入/最近产物星级、可纵向滚动的超宽输入原料与产物对象池清单）。
  - **视图 B · 库存与分配**：顶部 60 格四段水平比例条（输入筛选/产物筛选/预留缓冲/空闲可用）+ 下方左右双栏可滚动需求原料（含 `全部`/`缺料`/`外部输入`/`内部链式` 筛选）与产物内部流转只读清单。
  - **视图 C · 配方模板工作台**：顶栏搜索过滤与快捷操作 + 左侧本地模板库列表（含 8 格迷你图标条）+ 右侧三态原地工作区（详情差异预检与「跳过无效槽」可选应用 / 保存当前 8 槽并拦截全空保存与重名覆盖确认 / `MHT1:` 导入解析预览与「仅保存」「保存并立即套用」双动作，附剪贴板异常手动复制回退）。
  - **双语本地化**：`HubText` 补齐全部新增 UI 词条（`zh-CN` / `en-US`），界面零硬编码未登记中文。
- **离线验证**：`dotnet build -c Release` 与 `dotnet build -c Debug` 均 **0 警告 / 0 错误**；`HubStateCodec.Tests` 离线单测扩充至 **100 项全部 PASS**（新增 `MHT1:` 中英文与 24 字/72B 边界、空白换行容错、空模板往返、非法前缀/版本/截断/越界/控制字符拒绝、`MHTF` 0/多/64/65 条上限与尾随脏字节校验）。实机 GUI 验收清单见 `docs/UI重构开发规范与施工单.md` §6.2。

## 0.3.0 缺陷审阅修复批次 — 2026-12-25（版本仍 0.3.0，**部分实机验收**）

按《DS施工总方案》H-C1～H-C6 / H-H1～H-H3 / H-M1 与 §1（MH 侧）修复，**源码改动仅在 DSP-MolecularHub**；实机阶段补装了缺失的 DSPCore 0.2.0 并部署 MH，未改其它 MOD 源码。**UI 4.3-1/4.3-2 仅产出设计稿，未写 UI 代码**（见 `docs/UI设计稿-槽位控制台.md`、`docs/UI设计稿-链式配方模板.md`，待审阅）。

- **H-C1 驱动**：`DriveHubs` 从 `UIGame._OnUpdate` 移到 `GameLogic.FactoryStorageGameTick` 后置补丁（主线程逻辑帧汇合点），遍历 `HubRegistry.All` 全星系存活枢纽（按各自 `Factory`），受 `GameMain.isPaused`/菜单演示限制；不再依赖本地星球/窗口开关，不再用 realtime 节流。
- **H-C2 分拣器缓存**：`AddProductToFilteredGrid` 同时清 `lastEmptyItem`/`lastFullItem`；`StorageTick` 仅在本 tick 真实取料/入库时清 `lastFullItem`（旧版每 tick 无条件清 → 分拣器重扫整仓）。
- **H-C3 分配器退包**：先分离孤儿库存再算共享格容量；溢出/孤儿按件数比例拆分 `inc` 并全部走 5 参 `GiveToPlayer`；`mainPlayer == null` 整单拒绝；回填部分失败时按 `AddItem` 的 `remainInc` 带点退回；不再出现「itemIncs -= 件数」的单位错误。
- **H-C4 读档重连**：`CompleteInitialization` 先设置字段并 `AdoptSlotPoolIds`（写入 `lastSeenRecipe`）再 `Init`；`ReuseExistingSlots` 改扫 `assemblerCursor` 且要求 `hubPcId > 0`；`ImportRecipes` 批量恢复（存活槽以池内原版/DSPCore 重映射配方为准），之后**单次**重建分配且 `returnOrphansToPlayer=false`，不驱逐其余槽库存。
- **H-C5 视觉/状态**：`NormalizeVisuals` 允许 `StorageMode && entityId == 0` 的游离槽参与动画与「正在工作」判定；未改槽速/功耗数值模型。
- **H-C6 点数守恒**：`AddToStorage` 返回 `out remainInc` 并由 QuickFill 退回；`QuickTakeOut`/`QuickFill` 改 5 参 `GiveToPlayer`；`QuickFillCache` 在快速投料前按玩家背包填充（旧版从未填充 → QuickFill 恒 0）；快速取出保留 inc；槽位退款三处改精确 `remainInc`。
- **H-H1 镜像安全（临时保留镜像窗）**：保存 `mirrorFactory`；切档（OnBeforeLoad/OnNewGame）、切枢纽、拆除/切换前退出镜像；`EndSlotMirror` 与 `mirrorSavedRecipeId` 正确比较，仅在配方确实被改时退款并 `SetRecipe` 完整还原 `recipeExecuteData`；`recipeType` 以当前 LDB 配方修正。4.3-1 废除镜像窗的 UI 改造**未做**。
- **H-H2 日志/复制粘贴**：`HubLog` 删除全局 load/tune/alert 上限（警告/错误不再被静默吞）；复制/粘贴提示校验 `itemId == 枢纽物品`；删除 `UIButton.LateUpdate` 全局 Finalizer；`ApplyRecipesExact` 改为整套预检（存在/类型/解锁/容量）→ 带点退款 → 批量写 → 单次重排；空枢纽复制也写 8 个 0（可清空目标）。
- **H-H3 共存/清理**：`InserterBuildTipPatch` 改取 8 槽产物并集；`SetInserterInsertTarget` 只处理单台分拣器；`RebindAll` 单遍扫描；QS 反射改用缓存 `Func` 委托并每 60 逻辑 tick 重试/刷新建筑品质→槽速；玩家退款移到 `PlanetFactory.TakeBackItemsInEntity` 前缀，`OnRemoved` 只校验并回收槽池；HubText/HubCopyPaste/InserterBuildTip/IcarusInject 统一用主 `Plugin.Harmony`；`IcarusInject`/`HubSelfTest` 包进 `#if DEBUG`（Release 不编入）。
- **H-M1 + §1**：`UIStorageGrid` 的筛选/粘贴筛选/整理拦截（原只拦窗口按钮）；换配方/清配方/外部改配方清 `slotFeedLevels`；`HubWindow` 的 `rate*` 改实例字段、UI 刷新 10Hz 节流；移除 `PendingCap` 满时全清；**修复 `IsRecipeTypeAllowed` 旧判定把所有原版四类配方都拒绝的 bug**（默认放行 Assemble/Chemical/Refine/Smelt，`Compatibility/extraRecipeTypes` 逗号整数白名单放行第三方类型）；`slotFeedLevels` 改为按 `requires.Length` 动态长度并随组件侧车按槽保存（`HubStateCodec` **v2**，仍可读 v1 的 8×8 旧载荷）；需求广告表扩至 256，兼容 RecipeSlots 超宽输入。
- **实机验收（2026-12-25，详见 `docs/实机验收报告-2026-12-25.md`）**：先补装缺失的 DSPCore 0.2.0，再用 Debug 自检建造枢纽（实体 25）后换 Release；**5 次成功读档**（1 次 Debug 写→Release 读 + 4 次 Release 写→Release 读），槽池 `[5..12]`/配方 11/动态 `feed[0]` 全部保持；`.dspcore` 无枢纽 559 B / 有枢纽 704 B；`set_pause`+`game_step_ticks(5)` 通过；`powerfix=true` 时槽在制 `requiredKw=21600`、空闲 `432` 实际切换；9 个目标 Harmony 挂点确认，`UIButton.LateUpdate` 无 Finalizer；无 MH 异常。**以下仍未实机验证，需人工/GUI 或 QS 新版本部署后复测**：4 点品质/非零喂入等级、快速投料/取出、粘贴/蓝图、镜像窗、拆除退款、仓库格子筛选拦截、QS 8 槽产物缓存/60 tick 反射刷新、全星系多枢纽驱动。**不要把这些未验项当成已通过。**
- **第二轮实机（2026-12-26，QS 0.21.0 / qs_quality_test）**：QS 侧车 `planets[103].buildings` 确认制造台 2=4 点、分拣器 21=4 点、枢纽 25=10 点；`hub-debug` 槽 0 在配方 11 时槽速 **20000**（基准 10000）→ MH 的 QS 反射升速生效；QS 0.21 下 9 个 MH 目标 Harmony 挂点仍在，`UIButton.LateUpdate` 无 Finalizer，无 MH 异常。**未覆盖**：4 点物品喂入/存读档（当前存档未找到 4 点物品，QS `inputs/storages` 为空，桥接无插入/写配方 op）、QS 8 槽产物筛选（当前仅 1 个配方，无法区分并集）、QS 制造台/分拣器加速的可见行为（制造台空配方；4 点/0 点分拣器 `delay` 字段均为 40000）、多数 GUI 项（H-H1/H-H2/H-M1/H-C6/H-C3；当前镜头无枢纽、无相机/拖拽/打开枢纽窗口 op）与全星系多枢纽。最终已恢复 MH 默认配置（`debug=false`、`powerfix=false`）并重新加载 `qs_quality_test`；详见 `docs/实机验收报告-2026-12-25.md` §5。
- **离线验证**：`dotnet build -c Release` 与 `-c Debug` 均 0 警告/0 错误；`tests/HubStateCodec.Tests` 通过 67 项（新增 v2 动态长度、v1 兼容、空枢纽 8 个 0 的复制载荷、点数拆分守恒、喂入等级推导）。

## 0.3.0 — 2026-12-18

**DSPCore 0.2.0 原生重构（框架迁移，不改变仓库化玩法）**。

- **入口/依赖**：`[BepInDependency(DSPCorePlugin.PluginGuid)]` + `DspCore.Bind(this)`；manifest 只保留 `xiaoye97-BepInEx-5.4.17` 与 `DSPModding-DSPCore-0.2.0`；csproj 删除 BepInEx.Core 5.4.21 / HarmonyX 2.7 / CommonAPI / LDBTool NuGet，改引用游戏内 BepInEx 5.4.17 + 0Harmony 2.5.5 及 dev-only `refs/DSPCore.dll`（`Private=false`）。移除 `CommonAPISubmoduleDependency`、`ProtoRegistry.StartModLoad/onLoadingFinished`、`LocalizationModule` 与 CommonAPI 兼容垫片。
- **原型/本地化**：物品/模型/配方/科技改由 `ProtoPhaseContext.CloneBuilding/CreateRecipe/CreateTech` 构建（稳定键 `molecular-hub`、`molecular-hub-recipe`、`molecular-hub-tech`，首选物品 6007 / 模型 1451 / 配方 163 / 科技 1993；旧 666 已占用，运行期始终读取实际 ID）；显式注册 DSPCore 原生分页 `molecular-assembly-hub`，物品与配方使用第4行第5格（独立槽3为 `GridIndex=3405`，与 Photon 同场槽4为 `4405`，均避开 MechanicalDawn 生成配方的格位）；原版 Mk.IV 图标经 `Icons.BindToProto` 绑定（不用会解析到模组目录的 `.Icon` 路径），文案改 `mod.Text`（zh-CN/en-US）；属性「1x8」保留 `ItemProto.GetPropValue` 后置补丁，物品图标仍生成青金染色并在 `DataPostLoad` 应用。
- **配置/生命周期**：`Common/HotTune.cs` 的 txt 轮询删除，改为 `Common/ModConfig.cs` 的 DSPCore `OptionsSection`/`OptionEntry`（`General`、`Compatibility` 显示在模组设置页；`Diagnostics` 托管调试项）。`BaseUnityPlugin.Update` 改为 `Lifecycle.OnUpdate`；退出清理、读档前/后、新游戏走 `Lifecycle.OnDestroyed/OnBeforeLoad/OnAfterLoad/OnNewGame`；游戏钩子经 `Mod.Patch` 登记。
- **组件与存档**：`HubComponent : DSPCore.CoreFactoryComponent`，由 `Mod.ComponentForItem<HubComponent>` 自动挂载；覆写 `OnAdded/OnRemoved/Export/Import/IntoOtherSave`。单枢纽 schema v1 二进制存入 DSPCore `.dspcore` 侧车的 `DSPCore.EntityLifecycle` 块，保存配方、槽池下标、8×8 喂入等级。删除 `HubSaveStore`（`MHUBTRL1` 尾块与手写 GameSave Harmony），删除 PlanetFactory 落地/拆除/Import 三对旧生命周期钩子。**旧 0.2.x 存档不迁移。**
- **蓝图复制/粘贴**：`HubCopyPaste` 改用 DSPCore `BuildingParameterDescriptor` + `BuildingParameterRegistry.Register`（块 `org.xcm.dsp.molecularhub.blueprint.recipes`，v1 载荷 = 版本 + 8 配方；`RemapIds` 映射配方 ID）；原 `BuildingParameters.content` 的 `MHUB1:` 文本协议、8 个搬运补丁与旧蓝图兼容移除，只保留两条提示文案 postfix。
- **验证**：Release 构建 0 警告 / 0 错误（最终 DLL 167,424 B，SHA256 `C9D89D94…D2E68CC`）；`tools/verify-migration.ps1` 离线守卫 77 项 + `tests/HubStateCodec.Tests` 18 项通过。隔离干净游戏中使用 DSPCore 原生 MechanicalDawn 测试驱动真实新开 64 星档、放置枢纽（实体1/物品6007/模型1451），DSPCore 自动挂载 `HubComponent`；真实保存为 `.dsv` + `.dspcore` 后停游重启，从磁盘恢复槽位配方1、喂入等级7、突变进度123（2级）、星球103实体1品质点7，组件载荷336 B；整个重启日志无 Error/Fatal、四仓代码路径无 Warning。**长期生产、拆除、蓝图交互与完整 UI 仍未逐项实机回归**，范围见 `MIGRATION.md`。

## 0.2.2 — 2026-11-22

**修复「饱合枢纽存读档后新入仓产物丢品质点数」（用户实机报告，dspqsnew 两台枢纽复现）**。排查结论见 `开发文档\品质点数-存读档丢失-排查结论.md`：丢点**不在存档层**——原版 `AssemblerComponent.Export` v6 会把槽位 `served/incServed/produced/recipeId` 全写进 `.dsv`，读档后与存档前逐字节一致；真正丢的是本 MOD 0.2.1 引入的「喂入流等级快照」（纯运行时字段）。本版按 A/B/C 三组修复：

- **A｜喂入等级快照入档（根治）**：`HubSave` 新增 `feedLevels`（8 槽 × 8 输入扁平数组，-1 = 未知），随存档尾块保存/恢复。饱合槽位读档后仍是满料、喂料器不会补料，旧版因此拿不到等级，把积压产物按 **0 点** 推进仓库；现在等级直接从存档恢复。
- **A2｜尾块 schema v5（同时修掉一个从 v1 起就存在的隐藏 bug）**：反编译+实测确认 `JsonUtility` 会**静默丢弃“嵌套类的 List”**——`TrailerFile.planets` 永远序列化不出来，所以本 MOD 历史存档尾块一直是 13 字节的 `{"version":N}`（配方/槽位下标从来没真正落盘，只是靠原版槽位组件自带的 `recipeId` 撑着，因此一直没被发现）。v5 把尾块改成纯扁平数组（`int[]`/`string[]`）：`planetIndex/key` + 每台枢纽一行的 `hubEntityId/hubRecipes/hubSlotPoolIds/hubFeedLevels`。v2/v3/v4 旧档照常可读（旧档本来就是空段，不丢任何数据），首次保存自动升 v5。
- **B｜旧存档回退推导**：没有 `feedLevels` 的旧档，槽位又已经满料时，用原版字段 `served/incServed` 推导单件等级（四舍五入）——`24/6=4`，读档后立刻就是 4 点，不必等第一次补料；产物升品 roll 也随之恢复。C 组修复保证 `served/incServed` 成对清扣，这条回退不会再被“孤儿点数”污染。
- **C｜把其余 0 点交付路径全部修掉**（这些路径当前多为死代码，但恢复调用即丢点）：
  - `RefundAllToPlayer`：拆除/清空枢纽时仓库格里的点数不再被丢弃（旧版传 `inc=0`）；
  - `RefundSlotToStorageOrPlayer`：积压 `produced[]` 按当前产物等级回仓（旧版 0 点）；**在制品**（`time>0`，原料已从 `served` 扣掉）由本 MOD 按 `requireCounts` 自己补发并带等级，不再交给原版 `TakeBackItems_Assembler`（那条路径把 inc 写死成 0），随后清空缓冲并停批，避免二次发放；
  - `TakeProductStock` / `TakeStock`：按比例带上点数并把 inc 交还调用方（旧版把取出的 inc 丢掉、积压写 0）；
  - `GiveBack`：退回仓库时带点数；
  - `EndSlotMirror`：只读镜像期间配方被改过时，**先连点数退款**再切配方（0.2.1 只清 `served/incServed`，物品和点数一起丢）。
- **调试字段**：`hub-debug.json` 每槽新增 `feed`（存档快照）与 `inputLevel`（最终取用等级，含回退推导），排查丢点时可直接对照。
- **实机验证（dspqsnew，2 台枢纽 18958/19209，DSP 0.10.35.29151 + QS 0.20.1）**：
  - 旧档（无 feedLevels）读档后 `feed=[-1,…]`、`inputLevel=4`（B 回退），取 50 件 1204 后回填 50 件 +200 点 → 产物格 **100/400 = 4.00 点/件**（修复前同场景回填为 **2.00**）；
  - 退出存盘后尾块变为 702 字符的 v5：`{"version":5,"planetIndex":[1],…,"hubEntityId":[18958,19209],"hubRecipes":[…],"hubSlotPoolIds":[…],"hubFeedLevels":[4,4,4,-1,…]}`；
  - 再次读档，`feed` 直接为 `[4,4,4,-1,…]`（不需要先补料），取 50 件后回填仍 **4.00 点/件**；`[inc] 升品命中：输入等级 4 → 产物等级 5` 正常。
- **版本号**：`0.2.2` / 构建指纹 `v0.2.2-feedpersist` / `AssemblyVersion 0.2.2.0`；`manifest.json` 同步 `0.2.2`。

## 0.2.1 — 2026-11-22

**修复与 DSPQualitySystem 共存时的增产点数（inc/品质点）问题**（用户实机报告，dspqsnew 存档复现）：

- **产物继承增产点数（R-1）**：原版 `AssemblerComponent.produced[]` 不携带 inc，本 MOD 直接搬 `produced[]` 进仓库时从不写 inc → 枢纽产物恒为 0 点。现在产物入库时按「喂入流等级」附加点数：喂料器每 tick 记录该槽各输入**实际喂入物品的平均点数**（每槽×每输入的快照，不受 incServed 历史比值污染），产物基础等级 = 各输入的最小值。
- **建筑升品（R-2，与 QS 同语义）**：产物入库前反射调用 DSPQualitySystem 的 `QualityRules.RollCycleQuality(planetId, entityId, 基础等级)` 做品质升品 roll（例：4 点建筑 10% 概率 +1 → 产物均值 4.1），与 QS 自家装配器完全一致；反射不可用时按 QS 相同规则本地复刻（chance 取自 QS 的 `SpeedBonusFrom` 曲线、mode 取自 `DoubleUpgradeAtClamped`/`ExtraUpgradeAboveClamped`）；未装 QS 时回退为基础等级。产物总点数 = 等级 × 件数，写进产物筛选格的 `grid.inc`。
- **建筑品质带来的生产加速（QS P3 等价）**：QS 的加速是改 `AssemblerComponent.InternalUpdate` 的 `power` 参数并按 `__instance.entityId` 查品质；本 MOD 的槽位是 `entityId=0` 的游离组件，QS 必然跳过 → 由本 MOD 自己按 QS 的 `SpeedFactorFor` 曲线换算倍数，幂等地把槽位 `speed = 基准 × 倍数`（4 点 → ×1.10，速度 10000 → 11000）。品质为 0 点的枢纽不受影响。
- **两个"为什么之前没生效"的根因**：① 品质表键是 `PlanetFactory.planetId`（= `planet.id`），此前误用 `planet.index`，查表错位导致 `buildingInc` 读成 0、升品与加速全部失效；② `RollCycleQuality` 的反射查找原为"只查一次"，若首次早于 QS 程序集可解析就永久锁定为 null；现在改为可重试（最多 5 次）并在失败时走本地同规则 roll。
- **"原料点数重新分配/虚高"（两种 0 点、一种 10 点）**：三个来源全部修复——
  ① 右键配方槽开原版制造台窗（只读镜像）关闭时 `EndSlotMirror` 只清 `served[]` 不清 `incServed[]`，旧点数孤留叠加 → 现在只在配方真正变更时才清，且两个数组一起清；
  ② 手动收料 `TakeStock` 从槽位扣 `served` 时不扣 `incServed` → 现在按比例同步扣除；
  ③ 产物等级不再依赖 `incServed/served` 历史比值（改用喂入流快照），历史存档里的遗留虚高也不会再影响产物点数。
- 全部修复在本 MOD 内，DSPQualitySystem 零改动；除产物点数与槽位速度外不对 QS 其它系统产生任何调用。
- **界面简化（用户要求）**：删除「点击原料/产物槽位收入背包」功能（现统一走右上角「仓库」按钮打开原版 60 格仓库取放物品），底部说明同步更新；同时移除开发用的 `devload` 自动读档键（发布版从不包含）。
- **发布整理（0.2.1）**：默认关闭全部调试输出——所有诊断日志由 `LogInfo` 降级为 `LogDebug`（需 `debug=1` 且 BepInEx 日志级别为 Debug 才输出），发布版启动只留「加载 / 构建指纹 / hot-tune 配置」3 行；`hot-tune` 日志只打印玩家有效键（不再输出已失效的旧总线键）；`[BepInPlugin]` 版本号同步为 `0.2.1`（消除 BepInEx 的旧版本告警显示）；`hot-tune.example.txt` 不含任何调试/诊断键。
- 实机验证（dspqsnew，2 台枢纽：18958 品质 0 点、19209 品质 4 点）：`[inc] 枢纽 19209 品质 4 点 → 槽位速度 10000 → 11000（×1.1）`；`[inc] 槽位 N 升品命中：输入等级 4 → 产物等级 5`（3 分钟内 30 次）；产物格 `1205` 11 件 46 点 = **4.18 点/件**（10% 升品，样本小），品质 0 的枢纽产物保持 4.00 点/件。

## 0.2.0 — 2026-11-01

**仓库化改造（发布）**：枢纽从「制造台类型」改为「仓库类型」（模型/UI 外观不变）：内建 60 格原生仓库 + 8 个脱离实体的配方槽 + 格子分配器 + 分拣器 needs 广告 + 点击接管界面 + 存档 v3 + 可选多层堆叠。旧总线的取放料逻辑（`bus[]`）、接口位、`UpdateNeeds` 重逻辑已删除；`busItems/busCounts` 仅保留用于读 v2 存档迁移，`InterfacePoolId` 等为恒 -1 的历史残留字段，不再参与逻辑。

**升级提示**：这是架构级改动。存档尾块 v2→v3，读档会自动迁移；原版客户端会忽略存档尾部的附加数据（原理如此，未在纯原版环境实测），因此不装本 MOD 也应能正常读档。`hot-tune.txt` 的旧键大多已失效，请改用 `hot-tune.example.txt` 里的新键（其中 `holdmul`/`holdfloor` 仍生效）。

### P0 — 仓库实体打样（0.2.0-p0，实机验证）
- `WriteEnergy`/`EnsureStorage` 让枢纽带 `StorageComponent`（10×6=60 格），`isAssembler=false`、`assemblerId=0`。
- 8 个配方槽改为 `entityId=0` 的游离装配组件（共享 `pcId`），`Init` 时复用/重建；原版仓储组件字段回读校验。

### P1 — 取放料与去总线（0.2.0-p1，实机验证）
- 删除 `HubComponent` 旧总线/接口位/needs 体系（3743→902 行），新增 `Core\HubFeeder.cs`（`StorageTick`）。
- 每 tick 按槽位 `requireCounts` 缺口从仓库 `TakeItem`（inc 写入 `served/incServed`），产物 `AddItem` 回仓，满即停（背压不丢件）。
- tick 驱动收敛为唯一一条：`UIGame._OnUpdate` postfix；删掉从未生效的 `FactorySystem.GameTick` 补丁。
- `[P1-INC]` 自检通过：槽位 `incServed` 合计=2，inc 全链路保留。
- **0.2.0 实机回归修复（配方槽 UI）**：槽位组件是「脱离实体」的（`assemblerPool[i].entityId = 0`），右键原先进原版制造台窗口会空引用（详见 P4 的两轮修复：只读镜像 + `OnAssemblerIdChange` Prefix 守护）。现在右键优先打开原版制造台窗口的只读镜像；实在打不开时退回自绘详情面板（配方/运行状态/进度/本槽产量/库存缺口），左键仍打开配方选择器改配方。

### P2 — 格子分配器（0.2.0-p2，实机验证）
- 新增 `Core\GridAllocator.cs`：按配方输入/产物规划 60 格（输入每物品 1 格、产物每物品共用格、最后 2 格预留），
  `storage.type=Filtered` + 逐格 `SetFilter`；改配方时整表重排、物品按原 count/inc 回填，容量不足整体拒绝并给出原因。
- `TrySetSlotRecipe` 先预演分配再切配方，失败不破坏旧布局；`hub-debug.json` 增加 `alloc` 分配表。
- `[P2-TEST]` 通过：换配方物品总量守恒（差 0），超 60 格用例明确拒绝。
- **策略调整（0.2.0 实机回归，用户拍板）**：换配方时若「旧库存装不进新布局的共享格」，不再整体拒绝，而是把多出来的那部分库存**退回玩家背包**（`GiveOverflowToPlayer`，日志 `[alloc] 仓库共享格不足：已把 N 个现有库存退回玩家背包…` + UI 提示），保证配方变更总能生效且绝不丢件。真正规划不出布局（如配方类型不允许、格数超限）仍会拒绝并在 UI 提示原因。
- **仓库「自动化输入限制」按配方自动重设（0.2.0 实机回归，用户要求）**：分配器每次重排布局后，把原版 `StorageComponent.bans` 设为 `60 - 用到的筛选格数`（原版 `AddItem(useBan:true)`——分拣器入库——只在前 `size-bans` 格找位），未筛选的尾格与预留格不再被自动化塞物品；清空配方时允许格数为 0。重排期间先 `bans=size` 挡住中途插入；打开原版仓库窗、读档重建也会重新校准（日志 `[alloc] 仓库自动化输入限制：实体 N 允许前 X/60 格（bans=…）`），`hub-debug.json` 的 `storage.bans` 可直接核对。

### P3 — 分拣器 needs（0.2.0-p3，实机验证）
- 新增 `Patches\InserterNeedsPatch.cs`：`SetInserterInsertTarget` postfix 给指向枢纽的分拣器置 `careNeeds=true`，
  并把枢纽需求的 ≤6 种物品写进 `entityNeeds`（按缺口打分，库存够就不广告）；读档/建造后重绑。
- `[P3-TEST]` 通过：`careNeeds=True`、`needs=[…]`。
- **实机回归结论**：needs 广告模式已被下面的回滚取代；改为原版分拣器入库后，混料带 → 分拣器 → 枢纽的入库路径实机正常（用户验收：分拣器输入正常）。
- **策略回滚（0.2.0 实机回归，用户拍板）**：needs 广告在实机上把入库卡在「最多 6 种原料」（原版 `entityNeeds` 只有 6 格），且广告撤销时已手持物料的分拣器会悬着。现在入库**完全走原版分拣器逻辑**：`InserterNeeds.NeedsEnabled=false`，把此前置 `careNeeds=true` 的分拣器恢复为 `careNeeds=false`、广告表清零（日志 `[needs] 枢纽 N：M 个分拣器恢复原版入库逻辑（careNeeds=false，广告已清空）`），按原版筛选格 + 原版自动化输入限制直接输入，不再按配方需求卡料。needs 实现保留，把 `NeedsEnabled` 改回 `true` 即可恢复广告模式。

### P4 — 点击接管 + 仓库按钮 + 存档 v3（0.2.0-p4 实现 / 0.2.0 修 UI 重入崩溃，实机验证）
- 点枢纽 → 打开枢纽窗口并关掉原版制造台/仓库窗（`UIGame.OnPlayerInspecteeChange`/`PlayerAction_Inspect` postfix）。
- 枢纽窗口标题栏加「仓库」按钮，按原版顺序打开 60 格原版仓库界面；`StorageWindowGuardPatch` 拦截原版筛选/整理按钮并强制 `type=Filtered`。
- 存档尾块升级 v3：`TrailerFile.version=3`（读档兼容 v2，`busItems/busCounts` 迁移进仓库，装不下退玩家）。
- `[P4-TEST]`：仓库按钮 / 接管判定 / version=3 / v2 迁移 +5 全部通过。
- **崩溃修复（0.2.0 实机回归发现）**：`Patches.TryTakeoverHubWindow` 关掉原版仓库窗之后，又用相同参数**递归调用自己**（`TryTakeoverHubWindow(EObjectType.None, objId)`）→ 无限递归栈溢出 → CLR fail-fast，Windows 事件日志只留 `0xc0000005 / ntdll.dll`，BepInEx 日志无托管堆栈。修复：点击接管只在原版事件回调里**登记** `pendingTakeoverEntity`，由下一帧 `UIGame._OnUpdate` 的 `ProcessPendingTakeover()` 统一「关原版仓库窗 → 开自绘枢纽窗」，不再在原版 UI 事件中途改 UI；新增日志 `[takeover] 已接管枢纽窗口：entity=…`。已实机验证「开着原版仓库窗再点枢纽」不再崩溃；全工程方法体扫描未发现第二处自递归。

- **配方槽右键修复（0.2.0 实机回归发现）**：原来右键配方槽会临时把槽位组件的 `entityId` 借给枢纽实体再开原版制造台窗口，脱离实体的槽位（`assemblerPool[i].entityId == 0`）会让原版 `UIAssemblerWindow.OnAssemblerIdChange` 里 `LDB.items.Select(factory.entityPool[assembler.entityId].protoId).name` 空引用崩溃（`NullReferenceException`，报错框会误指第三方 AssemblerUI 的 postfix）。修复：右键改为**只读镜像**——把枢纽实体临时借给该槽位组件、打开原版制造台窗口供查看配方/进度/库存，关窗时 `EndSlotMirror()` 还原（日志 `[mirror] 右键槽位 N → 原版制造台窗口…` / `[mirror] 已还原槽位 N…`），改配方仍走左键 `UIRecipePicker`。踩坑：`AssemblerComponent` 是 **struct**，`var c = pool[i]; c.entityId = x;` 只改副本，必须直接对 `factorySystem.assemblerPool[i].entityId` 赋值。
- **仓库窗关闭自动回开**：点「仓库」按钮会触发原版 `ShutAllFunctionWindow()` 连带关掉自绘枢纽窗；现在关掉原版仓库窗后自动把枢纽窗开回来（`UIStorageWindow._OnClose` postfix → `HubWindow.OnVanillaStorageClosed()`，日志 `[ui] 原版仓库窗关闭 → 重新打开枢纽窗口：entity=N`），仓库↔枢纽来回切不用重新点建筑。
- **仓库界面开着时枢纽窗口常驻（0.2.0 实机回归，用户要求）**：原版开仓库会 `ShutAllFunctionWindow()` 把枢纽窗关掉；现在仓库界面开着期间（`HubWindow.ShouldKeepOpenWithStorage`），`UIGame.ShutAllFunctionWindow` / `UIGame.ShutInventoryConflictsWindows` 的 postfix 直接跳过枢纽窗，枢纽 UI 不再跟着关。
- **点枢纽窗口右上角 X 连带关仓库（用户要求）**：`HubWindow.Close()` 发现原版仓库窗还开着就一并 `ShutStorageWindow()`（日志 `[ui] 枢纽窗口关闭 → 连带关闭原版仓库窗口`），两个窗口一起收。
- **点枢纽时制造台窗重入的 NRE（第二轮修复）**：只读镜像期间枢纽实体被临时借给槽位组件，此时再点同一台枢纽，原版会重开制造台窗并在 `OnAssemblerIdChange` 里撞空引用。现在给 `UIAssemblerWindow.OnAssemblerIdChange` 加 Harmony **Prefix**：绑定无效（池 id 不符 / `entityId<=0` / `entityPool[entityId].protoId<=0`）时 `assemblerId=0`、隐藏窗口并跳过原方法（日志 `[mirror] 拦截制造台窗重入…`），有效时正常放行。已实机验证「右键槽位后再点枢纽」不再报错。
- **存读档后个别枢纽配方丢失（0.2.0 实机回归发现，已修）**：根因是 `HubRegistry.CleanupOrphanAssemblers` 把「带配方、`entityId=0`」的游离槽位组件当旧版遗留删掉（日志 `[cleanup] 删除孤儿装配组件 … recipe=158/83/99…`），配方随之消失；且存档原先没记槽位池下标，删一次就永久丢。修复三处：①带配方（`recipeId>0`）的游离组件不再删，改为保留等枢纽重连（`[cleanup] 保留带配方的游离装配组件：池 N recipe=…`）；②`HubSave.slotPoolIds` 记录 8 个槽的 `assemblerPool` 池下标，读档按它精确重连（`[save] 实体 N：按存档槽位下标重连 M 个配方槽`）；③存档前先扫全工厂把未登记的枢纽补登，避免漏存。已实机验证连续存读档后 5 台枢纽配方全部保留。

### P5 — 堆叠 + 配送器（0.2.0-p5，字段级实机验证）
- `HotTune.Stack`（`hot-tune.txt` 的 `stack=0/1`）+ `Plugin.WriteEnergy` 写 `multiLevel=true`、`lapJoint=(0,5,0)`、`multiLevelAllowPortsOrSlots=true`、`multiLevelAllowRotate=false`（层高按 `buildCollider` 实测 5）。
- 配送器：`BuildTool_Addon` 对 `isStorage` 建筑即可装配，无需额外字段。
- **实机回归结论**：配送器能正确装配在枢纽上并正常投递；枢纽自身往上叠会被原版判「与其他物品碰撞」（`multiLevel` 字段生效但不做多层吸附），用户确认**保持现状即 0.2.0 预期行为**，需要单层可在 `hot-tune.txt` 写 `stack=0` 后重启。
- 调试：`hot-tune.txt` 新增 `selftest`、`stack`；`hub-debug.json` 输出分配表/needs/分拣器/仓库格。

### P6 — IcarusII 调试字段注入（0.2.0 最终构建 v0.2.0-storage，实机验证）
- 新增 `Common\IcarusInject.cs`：反射给 IcarusII 的 `EntityTool.BuildData` 装 Harmony postfix，命中枢纽实体时在返回体里加一个 `molecularHub` 对象（字段与 `hub-debug.json` 的枢纽条目一致：`storage` 格明细、`alloc` 分配表、各槽 `served/incServed/produced`、`needs` 广告等）。
- 全反射实现、无编译期依赖（IcarusII 的 `EntityTool` 是 internal sealed）：优先按参数名装 postfix，参数名对不上时退回 `__args` 版本；不装 IcarusII 时插件照常加载、只打一行跳过日志，IcarusII 晚加载会自动补装。
- 实机（TEST 档，IcarusII 1.0.0.0）：`[icarus] BuildData postfix 已安装（IcarusII 1.0.0.0 → IcarusII.Common.Json.JsonValue）`，按参数名安装、未走兜底；自检反射调用 `BuildData` 触发注入 `[icarus] BuildData 注入：entity=564 storageId=17`，`[P6-TEST] 通过：返回体含 molecularHub（entity=564，长度=3766）`；同一用例三次运行长度 3515/3579/3766 不同，长度随仓库格与分配表内容变化；插件加载日志正常、无异常。
- 待验证：游戏内 IcarusII 对话直接查询 `game_get_entity`（本轮环境被 IcarusII sidecar 端口占用挡住，尚未做）。

### 发布整理（0.2.0 发布版）
- **UI 文案精简**：枢纽窗口底部说明只保留两行操作提示；删除「占用槽位 x/8 · 每槽位速度为 1x」「分拣器需求广告上限 6 种，本建筑产物不占用原料输入位置」等调试/过期说明；原料与产物面板标题简化为「原料」「产物」，去掉「外部最多 6 种 · 游戏限制」「本建筑产物，不占原料输入位」。
- **调试显示关闭**：发布版枢纽窗口不再追加调试面板文本（原 `debug=1` 时的 `BuildDebugPanelText` 追加逻辑已移除），调试/自检/探针全部保持默认关闭；`hot-tune.example.txt` 不再列出 `debug`/`selftest`/`probeAnim`/`probeIns`/`probeStats`（代码仍支持，供开发者排查）。
- **原料提示**：缺料时显示 `仓库缺料：<物品名>`，齐全时显示 `原料已齐`；不再出现「分拣器广告」相关措辞。
- **弹出提示精简**：删除右键配方槽时的「只读镜像：改配方请左键」气泡；删除枢纽仓库里点筛选/禁用/整理按钮时弹出的「枢纽仓库的筛选/容量/整理由分配器接管」气泡（拦截本身保留，仅在日志里按原规则记录，`debug=1` 仍可放行）。
- **仓库整理**：新增 `.gitignore`（构建产物与本地调试输出不入库）、删除编辑器残留的 `README.md.broken-backup`；README 顶部新增中英双语简介，并配套 `开发文档\R2发布文案.md`（Thunderstore 表单可直接粘贴的 Name/Summary/Description 中英两版）。

### 升级与兼容（0.1.10 → 0.2.0）
- 存档尾块 v3：读 v2 存档时把旧 `busItems/busCounts` 一次性迁入仓库（inc=0，装不下退玩家），新档写空数组。
- `hot-tune.example.txt` 已清理：只保留有效键；旧总线键 `drive/rebalance/chain/productcap/chainreserve/exportintermediates/slotspeed/buscap/requestmul/requestfloor/insertfix/stackfix` 已删除。其中 `holdmul`/`holdfloor`（默认 4/4）仍影响槽位单次取料上限，已保留在示例里；`drive` 只剩下 `Plugin.cs` 里的日志文案；其余旧键已无作用对象，`HotTune.cs` 里对它们的解析代码清理延后到后续版本。
- 新增 `stack`（默认 1）：可关闭多层堆叠字段、回到单层行为；启动期读一次，需重启游戏生效。

## 0.1.10-release — 2026-10-31

**科技解锁成本下调：宇宙矩阵 10.0M → 10.0K**（构建指纹 `v0.1.10-release`）。

- 解锁需求由游戏按 `HashNeeded × ItemPoints ÷ 3600` 计算。0.1.9 及以前是 `18,000,000 × 2000 ÷ 3600 = 10,000,000`（显示 **10.0M** 个宇宙矩阵）。
- 本版把 `HubConst.HashNeeded` 降到 `18,000`（`ItemPoints` 仍为 2000）：`18,000 × 2000 ÷ 3600 = 10,000`，科技节点显示 **10.0K** 个宇宙矩阵；科技的研究哈希显示同步从 18.0M 变成 18.0K（研究大幅变快）。
- 其余功能、存档格式（`MHUBTRL1` 尾块）、ID 规划（物品 6007 / 模型 666 / 配方 163 / 科技 1993）与 0.1.9-release 完全一致。
- 前置科技仍是 1705（引力矩阵），科技位置仍是 `(72,-4)`；已解锁 1993 的存档不受影响。

## 0.1.9-release — 2026-10-28

**发布定稿：关闭全部调试钩子**（构建指纹 `v0.1.9-release`，版本号仍是 0.1.9）。

- 不再读取插件目录下的 `selftest.txt`，不再自动开窗；诊断采样（DiagProbe）只在 hot-tune `debug=1` 时运行。
- `CompatProbe`（停用 CommonAPI 1.6.7 在 0.10.35 上必崩的 `ProtoSet<T>.Select` 后缀）属于兼容修复，发布版保留。
- 行为与此前 r7 完全一致：存档 trailer（`MHUBTRL1`）倒序扫描、插件目录不生成任何文件、复制粘贴全链路。
- 调试开关（可选，按需创建 `<插件目录>\hot-tune.txt`）：`debug=1` 打开日志；`copypaste=0` 关闭复制粘贴补丁；`insertfix=0` 关闭分拣器投料短路。

## 0.1.9-r7 — 2026-10-27

**存档尾块读取兼容其它 MOD**（构建指纹 `v0.1.9-r7`，版本号仍是 0.1.9）。别的 MOD（如品质系统 QSystem）也会往同一个 `.dsv` 末尾追加自己的尾块；如果它在我们的 `MHUBTRL1` 之后写入，我们的帧就不再位于文件最后 12 字节，旧读法会**静默丢掉 8 槽配方与总线存货**。现在读档改为**文件尾 4MB 内倒序扫描**本 MOD 魔数，并对「长度字段自洽 + JSON 可解析」双重校验，取最靠后（最新）的一个自洽帧；窗口内找不到才当作旧存档。写入逻辑不变（仍是追加 + 改写头部文件长度 + 自校验失败回滚）。独立测试 11/11（含「我们的帧 + 外来帧 + 垃圾字节」「重复追加取最新」「长度字段不自洽拒绝」等）。

**顺带审计**（同类越界问题）：本 MOD 源码没有 `entityId + 1` 这类算术，所有拿游戏 id 索引 `entityPool` / `entitySignPool` / `assemblerPool` 的位置都有 `id <= 0 || id >= pool.Length` 护栏，因此不存在哨兵值溢出导致的数组越界。

## 0.1.9-r6 — 2026-10-27

**插件目录不再生成任何额外文件**（构建指纹 `v0.1.9-r6`，版本号仍是 0.1.9）。r5 让配置跟着存档走后，插件目录的 `save\molecularhub.json` 仍被双写作为降级兜底；按用户要求已**彻底移除**——现在只往 `.dsv` 末尾写附加段，插件目录不会再多出 `save` 文件夹或任何文件。以前生成的 `save\molecularhub.json` 可以直接删除，不影响任何存档数据。注意：本版起旧 DLL（r5 及以前）不再有新写入的 JSON 可用，降级前请确认。

## 0.1.9-r5 — 2026-10-27

**枢纽配置跟着存档文件走**（构建指纹 `v0.1.9-r5`，版本号仍是 0.1.9）。之前 8 槽配方与内部总线存货存在插件目录的 `save\molecularhub.json`，只把 `.dsv` 存档拷到别的机器/存档目录时会失效；现在改为写进存档文件本身：

- 游戏存档完成后，在 `.dsv` 末尾追加一段隐蔽数据 `[json][长度]["MHUBTRL1"]`，并把文件头记录的总长度改成新长度——原版读档校验通过，**不装本 mod 也能正常读/存**。
- 读档时解析这段数据，按「星系种子 + 星球 index」把每颗星球的 8 槽配方与总线存货套回，所以**拷贝存档 = 带走配置**。
- 不完整/损坏的存档不会被追加；写入失败会自动回滚，存档文件不受影响。
- 存档是唯一持久化位置：配置不再在插件目录留任何文件（旧版曾写 `save\molecularhub.json`，自 0.1.9-r6 起已移除）。

## 0.1.9-r4b — 2026-10-27

**补原版属性表（DescFields）**。上一版描述/文案已换新，但原版建筑 tooltip 的数值行来自 `ItemProto.DescFields`，CommonAPI 注册的物品默认不带这张表，所以只显示描述与「制造于 / 手动制造」，看起来"没改成制造台格式"。现在补上 `DescFields = [23,22,11,12]`：**耐久度 / 制造速度 / 工作功率 / 待机功率**，顺序与原版制造台一致；「制造速度」显示 **`1x8`**（`GetPropValue` postfix 只改显示，且按 `DescFields[index]` 判定，不会误伤功率行）。构建指纹 `v0.1.9-r4b`，版本号仍是 0.1.9。

## 0.1.9-r4 — 2026-10-26

**文案 / 本地化 / 发布格式轮（上一轮 5 条实机问题全部通过后的收尾）**。版本号仍是 0.1.9，构建指纹 `v0.1.9-r4`。

- **建筑 / 物品描述改成原版制造台格式**：先用一两句话讲清「这台机器解决什么问题」，具体数值（耐久、功率、速度）交给自动属性表，不再在描述里重复。
- **「制造速度」显示为 `1x8`**：八槽并行，但生产数值仍是每槽 1×（`assemblerSpeed=10000` 不动）；通过 `ItemProto.GetPropValue` 的 postfix 只改提示显示。
- **物品描述重写为分子装配视角**：「八道工序折叠进一台建筑 + 分子级内部总线直连」。
- **科技描述 / 结论改成科技风味的原理说明**：分子筛拆解原料、分子轨道在八个装配腔之间搬运与键合，通道本身是分子级所以不需要传送带。
- **补齐英文并按语言回退**：全部文案都有中文 / English 两套；CommonAPI 只支持 en(1033)/cn(2052)/fr(1036) 三个语言桶，其它语言原本会显示空白 —— 现在在翻译出口统一兜底：**中文环境显示中文，其它任何语言显示英文**。
- **打包按 r2modman / Thunderstore 格式**：`manifest.json` 描述重写（更生动、讲清玩法），整个清单 511 字符，远低于 2556 字符的检测上限；zip 结构与 0.1.8 一致（根 `manifest.json`/`README.md`/`CHANGELOG.md`/`icon.png` + `BepInEx/plugins/DSP-MolecularHub/`）。
- 开发文档同步更新，清理过期状态描述。

## 0.1.9-r3 — 2026-10-21

**第二轮实机反馈修复（拆除继承 / 蓝图第 3 台 / 分拣器误标 / 空地粘贴提示 / 筛选条选择）**。版本号仍是 0.1.9，构建指纹 `v0.1.9-copypaste-r3`。

- **修「鼠标指空地按 `>` 也弹『已粘贴』」**：根因不是粘贴补丁误判，而是**原版查看焦点没清**——点枢纽打开自绘窗口时我们抑制了原版制造台窗口，绕过了原版 `UIAssemblerWindow._OnClose` 里的 `InspectNothing()`，于是 `inspectId` 一直停在上次点过的枢纽上；原版 `<`/`>` 在光标下没有实体时会**回退到 inspectId**，空地按 `>` 实际粘到了那台枢纽（真的写入并弹提示）。修复：`HubWindow.Close()` 带守卫调用 `InspectNothing()`；另外枢纽幽灵（未落地）的粘贴保持静默，不写内容也不弹提示。
- **修「拆掉设过配方的枢纽后，新枢纽继承旧配方和材料（拆 3 个继承 3 个）」**：四条根因叠加——①原版拆除只回收 `entityPool[id].assemblerId` 指向的**那 1 个**组件，枢纽有 9 个；②r2 之前拆除补丁签名写错（`int __1` = bool），清理逻辑从未执行；③实体 id 会被 LIFO 回收复用，新枢纽 `Init` 的 `ReuseExistingSlots` 把旧组件（带 recipe/served/produced）无条件收编；④JSON 存档按 entityId 合并且从不剔除已拆记录。修复：拆除补丁签名改 `int __0`；`OnRemoved` 退物品后删 8 槽 + 接口组件并清 `assemblerId`；**新建筑落地前** `CleanupStaleForNewEntity` 清掉同 id 的残留组件（先退款再删）；`ForgetSavedEntity` 在拆除/新建时同步删 JSON 旧记录；读档初始化前 `CleanupDanglingComponents` 清挂错实体的组件。
- **修「蓝图 / Shift 复制到第 3 台起分拣器不抓料、且继承上一台部分产物」**：与上一条同源（id 复用 + 旧组件被收编）。落地前清理切断收编后，新枢纽只用自己的新组件。**已建坏的枢纽不会再自我扩散；修复后重新放的建筑是干净的。**
- **修「分拣器出现枢纽配方图标、点它打开独立枢纽界面」**：实体 id 被回收后，注册表里的旧 `HubComponent` 仍在每 tick 驱动那台分拣器（`DriveHubs`/`BindEntityNeedsAll`/标志压制都没有「实体是否还是枢纽」校验，`RefreshHubSign` 直接写 `signs[entityId]`）。修复：新增 `HubComponent.IsAlive()`（实体在、proto 仍是枢纽）+ `HubRegistry.DropQuiet()` 软摘除；`DriveHubs`（倒序遍历）、`BindEntityNeedsAll`、`ForceHubSignStableCore`、`RefreshHubSign` 全部加实体校验。
- **修「分拣器产物筛选条可以出现但不能选择（左右移动后立刻弹回第一个空白项）」**：原版 `SetOutputEntity` 在目标实体没变时**早退**、刻意不动 `selectedIndex`；我们的 postfix 每次都会执行，并用 `tryFindFilter`（每帧被 `buildPreview.filterId` 重置成 0）重算选中项 → 选择被打回 0。修复：postfix 保留实例上已有的 `selectedFilter/selectedIndex`，列表未变化时直接返回，不再覆盖玩家的选择。
- 出问题时 `hot-tune.txt` 写 `copypaste=0` 并重启，可整组关闭复制/粘贴补丁（分拣器筛选 UI 无开关、始终可用）。

## 0.1.9-r2 — 2026-10-21

**实机反馈修复轮（复制/粘贴 + 套用语义 + 分拣器投料）**。版本号仍是 0.1.9，构建指纹 `v0.1.9-copypaste-r2`。

- **修复「复制非枢纽建筑也提示已复制枢纽配方 / 粘到枢纽时误套上一次的配方」**：原版 `BuildingParameters.SetEmpty()`
  并不会清 `content`，上一次复制留下的载荷会一直残留。现在在 `SetEmpty` 的 postfix 统一清洗本 MOD 载荷（P7），
  复制出口（P1）复制到非枢纽时也主动清陈旧载荷；提示文案改为按"最近一次复制/粘贴是否真的命中枢纽"决定。
- **修复「粘贴不按类型」**：目标是普通建筑（或枢纽幽灵）而剪贴板里是枢纽载荷时，**直接不执行粘贴**（静默、不弹提示），
  不再退化成原版"改它那一条配方"；只有剪贴板里没有枢纽载荷时，普通建筑才走原版逻辑。
- **修复「从背包/快捷栏拿出的枢纽自带配方」**：关闭建造工具（P6）以及任何 `SetEmpty` 都会清掉建造模板里的载荷。
- **修复「槽里有物品时换/清配方、拆建筑不返还物品」**：`SetSlotRecipe` 换配方前先 `TakeBackItems_Assembler`
  退还该槽全部缓存（产物/半成品/原料）；拆除枢纽时 8 槽 + 接口逐槽退还，全部走原版左下角物品提示（`UIItemup.Up`）。
- **界面取料反馈改为原版样式**：左键原料行/产物行取料不再弹一行小字，改为原版左下角物品浮动提示；清空槽位也不再弹文字。
- **修复「蓝图复制多台枢纽后只有前两台能被分拣器投料」**：根因是 9 个装配组件共用同一个 `entityPool[hub].assemblerId`，
  接口位解析会误把槽位当接口、接口位 id 不是最大时 `entityNeeds` 每帧被原版抢走、原版装配体窗口的抑制逻辑用**全局静态**
  保存/恢复 `assemblerId` 会把它写成 0。修复：`InterfaceSlotId()` 排除 8 槽并回填 `assemblerId`；`EnsureSlot`
  分配失败即报错且无条件回填接口位；`Init` 改为「先复用读档槽位 → 分配 8 槽 → 最后建接口位」（接口 id 必为最大）；
  `InsertFix` 门禁改用自愈解析，`assemblerId<=0` 时不再放行原版（原版必然吞料）；装配体窗口抑制改为按 entityId 的字典；
  孤儿组件清理不再误删"挂在枢纽实体上的组件"。**已建坏的枢纽会在下次载入 / 下次分拣器 tick 的自愈路径里被修正，
  不必拆掉重造。**
- **新增：分拣器建造预览的「快速筛选」UI**：给枢纽放分拣器、分拣器指向枢纽后，会出现原版多产物配方那样的产物图标条，
  可直接点选要输出哪一条槽位产物（纯 UI，不影响存档与生产；与原版多产物配方共用同一控件，6 个图标上限）。
- 出问题时 `hot-tune.txt` 写 `copypaste=0` 并重启，可整组关闭复制/粘贴补丁（分拣器筛选 UI 无开关、始终可用）。

## 0.1.9 — 2026-10-19

**配方复制 / 粘贴（A 方案：走原版 `BuildingParameters.content` 载荷通道）。**

- 三条链路一次打通，全部不依赖 CommonAPI 的 `ICopyPasteSettings`（那套在 0.10.35 已失效）：
  - **`Shift` 复制建筑 → 幽灵 → 落地**：`BuildingParameters.CopyFromFactoryObject` postfix 写载荷 →
    `ApplyPrebuildParametersToEntity` prefix 暂存 → `AddEntityDataWithComponents` postfix 套用。
  - **`<` / `>`（原版复制/粘贴建筑设置）**：`PasteToFactoryObject` prefix 直接套用到已有枢纽。
  - **蓝图**：载荷随 `BlueprintBuilding.content` 存档/读档，旧蓝图（无载荷）行为不变。
- 载荷格式 `MHUB1:r0,r1,...,r7`（纯 ASCII，刻意避开 marker 分隔符 `\n`）；解码失败
  （null / 无 magic / 字段数不对 / 数字越界）一律**放行原版**，普通制造台/仓储/分拣器的复制粘贴行为完全不变。
- **防丢物品**：套用前逐槽 `TakeBackItems_Assembler` 把槽内缓存物品退还玩家背包，再 `SetSlotRecipe`
  （`SetSlotRecipe` 会清 served/produced/incServed，不退就等于吞物品）。
- **解锁校验**：未解锁的配方跳过该槽（粘贴不能绕过科技进度）。
- **精确覆盖**：目标槽位多余的配方清 0（新增 `HubComponent.ApplyRecipesExact`；读档用的 `ImportRecipes` 语义不变）。
- **空枢纽不写载荷**：避免“复制一个空枢纽 → 粘贴”把目标 8 槽全清空。
- 提示文案：复制/粘贴成功时显示「已复制 / 已粘贴分子装配枢纽的 8 条槽位配方」（en/zh/fr 已注册）。
- 清理：删除 `HubComponent` 里 CommonAPI `ICopyPasteSettings` 的 4 个空壳方法（该接口在本版本不会被调用，留着误导）。
- hot-tune 新键 `copypaste`（默认 1）：`0` = 本次会话不安装复制/粘贴补丁。**启动期读一次，改了要重启游戏。**
- 补丁隔离：`HubCopyPaste` 不使用 `[HarmonyPatch]` 特性（避免被 `Plugin.Awake` 的 assembly 级 `PatchAll` 扫到），
  改为 `AccessTools.Method` + 逐点 `harmony.Patch`，**每个 patch 独立 try/catch** —— 任一目标方法签名漂移只让
  那一条链路降级为原版行为，不会导致整个 MOD 加载失败。
- 不新增常态日志行：安装结果/细节全部走 `debug=1`。

## 0.1.8 — 2026-10-18

**对外发布版：默认静默日志（修刷屏）。**

- 人类反馈发布版持续输出日志（OrbitalRing profile 一次会话 657 行，其中 `[sign]` 434 行）。
- 新增统一日志闸门 `HubLog`（`LogGate.cs`）：全部 `Plugin.Log.LogX(...)` 经它过滤。
  - 默认（hot-tune `debug=0`）：只输出 加载 2 行 + hot-tune 1 行 + 真正的 Warning/Error（合计硬上限 **≤5 行/会话**）；
  - `debug=1`：恢复全部调试/探针/UI 交互日志（`[sign]` 额外 cap 20）。
- 已门控：`[sign]`、生产/缓冲/守恒/接口位探针、`TransferToSlots` 入口、生产循环、`[needs]`/`[R1]`、`[probe-*]`、
  `[visual]`、`[insertfix]`、`[F1]`/`[cleanup]`、配方等级对齐/各制造台类型、超限提示、UI 交互（SetSlotRecipe/
  打开配方选择器/回读/打开窗口/挂事件）、收料/收产物成功日志。
- `[loss]` 守恒异常保留 Warning（计入 2 条预算），明细仅 `debug=1`。

## 0.1.7 — 2026-10-18

**产物消失修复 + 科技位置微调。**

- 修复产物定期凭空减少：`HubComponent.RebuildInterfaceRecipe` 每次接口映射变化都重建
  `produced = new int[...]`（清零），但快照 `slotLastProduced[]` 未清零；下一 tick 的
  “分拣器取走量 = slotLastProduced - produced”把清零误判为取走，`ConsumeFromStock` 随即从
  真实库存（槽位 produced + 内部总线）扣掉对应数量 → 产物定时消失（与是否有出库分拣器无关）。
  修复：形状/产物顺序不变时复用原数组；换数组时同步清零 `slotLastProduced`；`ConsumeFromStock`
  先按真实可用量夹紧，异常时打 `[loss] ConsumeFromStock …`；输出快照处对不上也打 `[loss]`。
- 科技位置按人类要求改为 **(72,-4)**（前置引力矩阵 1705(68,0)，|ΔY|=4 < 10 仍满足 `UITechNode.UpdateConnDynamic` 画线条件；该格已核实空闲）。
- 其余与 0.1.6 一致（insertfix、科技 1993、GridIndex=2114、BuildIndex=810、tooltip 名称等）。

## 0.1.6 — 2026-10-18

**日志/诊断打磨（功能不变）。**

- insertfix 开启时，输入种类超过 6 的告警从 Warning 改为 Info，并注明“已由 insertfix 接管，分拣器仍可直接送入内部总线”，
  不再误导为“送不进来”。
- 修正调试探针 `needsLinkedToEntityNeeds` 误报：insertfix 会把 `entityNeeds[枢纽实体]` 指向 8 槽去重清单
  （sorterNeeds），探针同时接受该引用，不再刷 `[R1] 接口位 needs/requires 断言失败` 错误。
- 其余行为与 0.1.5 完全一致（insertfix=1、1× 速度、科技 (72,0)+前置 1705、GridIndex=2114、BuildIndex=810）。

## 0.1.5 — 2026-10-18

**分拣器投料修复（重点）。**

- 根因（反编译实锤）：原版 `FactorySystem.GameTick` 的装配体循环按 assemblerPool 顺序写
  `entityNeeds[entityId] = 组件.needs`（`Assembly-CSharp.full.cs:99082/99105`）。枢纽实体有
  1 个接口位 + 8 个槽位组件共用 entityId，最后处理的是槽位组件（needs 通常全 0）；
  分拣器 careNeeds 读 `entityNeeds[insertTarget]`（`InserterComponent.InternalUpdate:54252`）→
  指向枢纽的分拣器永远不抓料。原版 `InsertInto` 对装配体还硬编码只匹配 `requires[0..5]`（`:217108-217177`），
  星环(POR) 亦 patch 了 `InserterComponent.InternalUpdate_*`。
- 修复：Harmony Prefix（`Priority.First`）
  1) `FactorySystem.GameTickInserters`：插入器并行派发前把所有枢纽 `entityNeeds[实体]` 重绑到
     「8 槽全部 requires 去重清单」（前 6 个保持原申报顺序）；
  2) `PlanetFactory.InsertInto`：目标是枢纽接口实体且物品属于该清单时，直接写内部总线并
     `return false` 短路原版/POR；`busCap` 满返回 0；`remainInc`/`__result` 语义保持原版。
- 线程安全：总线读写加 `busLock`（并行插入器线程 vs 主线程 TransferToSlots）。
- hot-tune 新增 `insertfix=0/1`（默认 1；兼容旧键 `stackfix`），0 = 完全回退 A/B。
- 同时包含 0.1.4 的显示修复（科技 (72,0)+前置 1705、配方 tooltip 名称）。

## 0.1.4 — 2026-10-18

**两处显示修复。**

- 科技树：位置改为 `(72,0)`，可见前置改为 **引力矩阵 1705**。根因是 `UITechNode.UpdateConnDynamic`
  只在「前置节点与本节点 Y 差 <10」时绘制依赖连线（`Assembly-CSharp.full.cs:460692`），
  原 (80,4) 与 1508(80,0) 跨行只剩斜箭头；1705(68,0) 正右相邻可画完整引导线。
  另外 1508 在星环 profile 里被改名为「T任务完成」，不再适合作为常规前置。成本仍为 2000 宇宙矩阵。
- 配方名：CommonAPI `RegisterRecipe` 短重载会自动拼 `产物名+"Recipe"` 作为 key，
  tooltip 显示成 `molecularHubNameRecipe`；改为显式传 name `molecularHubName`，并补注册兜底 key。

## 0.1.3 — 2026-10-17

**科技节点可见性 + 高阶配方等级修复（兼容星环 OrbitalRing）。**

- 科技 ID `4801 → 1993`：根因是 `TechProto.page` 在 `ID>=2000` 时返回 1（升级科技页），
  `UITechTree` 按 page 把节点分别实例化到 `graphGroup0/graphGroup1`；原 4801 的节点在升级页，
  主科技页只显示 1508→(80,4) 的依赖箭头。改回 <2000 后节点回到主科技页 (80,4)（1508 正上方）。
- 配方等级对齐黑台（制造台 Mk.IV）：星环用 `prefabDesc.assemblerRecipeType` 给不同机器分级
  （Mk.IV 模型 456 → 12 物质重组），并把高阶配方重新归到这些类型；枢纽克隆 Mk.IV 的 PrefabDesc 早于星环覆写，
  类型停在 4（Assemble）→ 只看到最低阶配方。现在在 `ProtoRegistry.onLoadingFinished` 与读档后
  回读 Mk.IV 运行期类型并写入枢纽模型/物品 PrefabDesc；枢纽自己的配方选择器改为不按类型过滤（显示全部已解锁配方）。
  **生产速度不变：仍为 1×（slotSpeed=10000、drive=vanilla）**。
- ⚠️ 科技 ID 变更：旧存档里该科技需要重新研究（物品/建筑/配方不受影响）。

## 0.1.2 — 2026-10-17

**显示位置调整（按玩家反馈）。**

- 科技树：科技位置改为 `TechPosition = (80, 4)`（原 (73,1)）。
- 物品/配方选择器：网格位置改为 `GridIndex = 2114`（14×8 网格的 tab2 第一行第 14 列，右上角；原 2608）。
  依据：`UIItemPicker`/`UIRecipePicker` 的网格为 14 列×8 行（`Assembly-CSharp.full.cs:427358/435390`），
  GridIndex 解码为 `tab=idx/1000, row=(idx%1000)/100-1, col=idx%100-1`。
- 建造菜单：`BuildIndex = 810`（category 8 / child 10，即第 8 页第 10 个位置；原 404）。
  依据：`UIBuildMenu.StaticLoad` 用 `protos[BuildIndex/100, BuildIndex%100]`（数组 `ItemProto[16,13]`）。

## 0.1.1 — 2026-10-17

**兼容性修复：科技 ID 从 1999 迁到 4801。**

- 背景：同时安装「深空来敌 / DSP_Battle」时，对方也注册了科技 **1999**（玻色子操控），
  CommonAPI 在 LDBTool PreAdd 阶段对重复科技 ID 抛 `ArgumentException`，游戏启动即崩溃。
- 本版把解锁科技改为 **4801**（避开原版 ≤1992、更多巨构 1918、深空来敌 1997-1999/6601-6608、星环 2108/3151-3153/5406-5407）。
- 物品 6007 / 模型 666 / 配方 163 **不变**，老存档的建筑/物品/配方不受影响。
- ⚠️ **已解锁 1999 号科技的旧存档需要重新研究 4801 号科技**（科技解锁状态按科技 ID 保存，不会自动迁移）。

## 0.1.0 — 2026-10-17

首个公开发布版本。

### 新增
- 「分子装配枢纽」建筑：8 个独立配方槽（制造/化工/精炼/冶炼），槽间内部总线直连，产物自动喂给下游槽。
- 自制界面：8 槽网格（左键选配方、右键打开原版制造台、右上角 X 清空、可拖动）；原料行/产物行各 8 格；
  左键原料/产物收入背包（背包满自动退回总线）；每槽 /min 产量。
- 缓存/速度热调：`hot-tune.txt` 在线生效（BepInEx 插件目录），含 `holdMul/holdFloor/productCap/requestMul/requestFloor/slotSpeed/drive` 等键。
- 旧存档自动清理：读档时清理历史遗留的“孤儿装配组件”（实体不认领的组件），修复标志闪烁与统计显示。

### 修复
- 指向枢纽的分拣器标志每帧 4↔6 闪烁（根因：8 个 entityId 指向分拣器的孤儿装配组件被原版 GameTick 循环写 sign）。
- 生产统计“设施”分组出现分拣器图标（同一批孤儿的 `entityId` 被统计当成分组原型）。
- 9 个同实体装配组件的 anim/sign/needs 互相覆盖：渲染前归一，动画不再 8~9 倍速、枢纽标志稳定。
- 换配方后旧料残留导致“重设配方不生效”：清缓冲 + 外部（原版窗口）改配方也会兜底清理。
- 缓存无限增长：修正 needs 申报的 keep-mapped 自持逻辑，单物品原料总缓存回落到 ≈50。

### 其他
- 明确 1× 语义：`drive=vanilla` 单写入者，速度等价原版制造台（slotSpeed=10000）。
- 明确并 UI 提示原版“最多 6 种外部输入”的硬限制。
