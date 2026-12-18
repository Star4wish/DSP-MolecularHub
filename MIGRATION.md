# MolecularHub 0.2.2 → 0.3.0：DSPCore 0.2.0 迁移记录

日期：2026-12-18／19。范围：`DSP-MolecularHub` 源码、工程、清单与文档；依赖审计、隔离实机与跨进程存档验收由本轮迁移的测试探针执行。旧 0.2.2 的历史实机记录仅代表旧实现，不是 0.3.0 的验证结果。

## 1. 结果摘要

- 运行基线：**BepInEx 5.4.17 + DSPCore 0.2.0**（DSPCore 官方包自身要求 BepInEx 5.4.17）。已移除 CommonAPI、LDBTool、HarmonyX 2.7、BepInEx.Core 5.4.21 NuGet 依赖及全部旧框架接线，唯一硬依赖为 `org.dspmodding.dspcore`。
- 版本：`0.3.0`（Assembly/File `0.3.0.0`）；manifest `0.3.0`，依赖 `xiaoye97-BepInEx-5.4.17` 与 `DSPModding-DSPCore-0.2.0`。
- 最终 Release 产物：`bin/Release/DSP-MolecularHub.dll`，**167,424 B**，SHA256 **`C9D89D943654D223DEFDE2AFD8CAD6DE270CF63F57B9803DC910ABA8DD2E68CC`**。
- 构建：**0 个警告 / 0 个错误**。离线迁移守卫 **77 项通过**；纯托管编解码测试 **18 项通过**。
- 隔离实机：已在仅含官方 DSPCore、DSPCore 原生 MechanicalDawn 测试驱动、四个已迁移模组（含本模组）与临时观察探针的干净游戏中，**真实新开 64 星存档 → 放置枢纽 → 写入状态 → 保存 → 停游重启 → 读档核对**通过；目标四仓代码路径零 Warning/Error。范围与边界见第 6 节。

## 2. 架构与 API 映射

| 旧实现（0.2.2） | 新实现（0.3.0 DSPCore 原生） | 位置 |
| --- | --- | --- |
| `[BepInDependency(CommonAPI)]`、`[BepInDependency(LDBTool)]`、`[CommonAPISubmoduleDependency]` | 唯一 `[BepInDependency(DSPCorePlugin.PluginGuid)]`；`DspCore.Bind(this)` → `ModContext`；`Mod.SetDisplayName("molecularHubName")` | `Plugin.cs` |
| `ProtoRegistry.StartModLoad(...)`、`RegisterItem/RegisterModel/AddModelToItemProto`、`onLoadingFinished` | `Mod.Data(RegisterContent)` + `Mod.DataPostLoad(OnLoadingFinished)`；`ctx.CloneBuilding("molecular-hub", 2318, preferredId: 6007, modelIndex: 1451)` + 链式 `.Description/.StackSize/.Type/.Grid/.CargoColors/.Configure/.ConfigurePrefab`；运行期 ID/模型从实际注册结果读取 | `Plugin.cs` |
| 物品/配方的旧格位与图标 | `Icons.FromResources(...)` 注册分页图标，`Mod.AddTab("molecular-assembly-hub", "molecularHubName", ...)` 返回运行期槽位；`.Grid(RuntimeTab, row:4,index:5)` → 独立槽3为 `3405`，与 Photon 同场槽4为 `4405`（两值均经 MechanicalDawn 162 个生成配方 GridIndex 核对为空闲）。物品/配方/科技的原版 Mk.IV 图标由 `Icons.BindToProto(...)` 保留原始 Unity Resources 路径；`DataPostLoad` 仍由 `HubIcon.Apply` 输出青金染色图标 | `Plugin.cs` |
| `ProtoRegistry.RegisterRecipe` | `ctx.CreateRecipe("molecular-hub-recipe", Assemble, 240, preferredId: 163).Handcraft(true).Input×3.Output.Build()`，`Configure` 写入描述、`GridIndex=hubItem.GridIndex`、`Explicit=false` | `Plugin.cs` |
| `ProtoRegistry.RegisterTech` | `ctx.CreateTech("molecular-hub-tech", preferredId: 1993).Description(...).AsTechnology().PreTech(1705).Matrix(6006,2000).UnlockRecipe(...).Position(...)` | `Plugin.cs` |
| `LocalizationModule.RegisterTranslation` + Harmony `Localization.Translate` | `mod.Localization.SetDefaultLanguage("zh-CN")` + 8 key × zh-CN/en-US 的 `mod.Text(...)`；语言回退由 DSPCore `LocalizationRuntime` 处理 | `Common/HubText.cs` |
| `hot-tune.txt` 自主解析/轮询 | `ModConfig.Init(Mod)`：`OptionsSection("General"/"Compatibility").ForSettingsPage()` 与 `Diagnostics`（仅 `debug` 公开到设置页）；`BindBool/BindInt` 返回 `OptionEntry<T>`；`HotTune` 仅做强类型读取/兜底，`Debug.Changed` 即时同步探针 | `Common/ModConfig.cs`、`Common/HotTune.cs` |
| `BaseUnityPlugin.Update`、`CompatProbe.SelfTest` | `Lifecycle.OnUpdate(OnDspCoreUpdate)`；旧 CommonAPI 兼容垫片删除 | `Plugin.cs` |
| 无退出清理 | `Lifecycle.OnDestroyed` 退订 `Canvas.willRenderCanvases`、解绑手动投料事件、清理索引/暂存与 `UnpatchSelf`；另接 `OnBeforeLoad/OnAfterLoad/OnNewGame` | `Plugin.cs` |
| 静态 `new HubComponent()` 旁路注册 | `Mod.ComponentForItem<HubComponent>(HubConst.ComponentKey, "molecular-hub")`；`HubComponent : DSPCore.CoreFactoryComponent` 覆写 `OnAdded/OnRemoved/Export/Import/IntoOtherSave`，`HubRegistry` 为运行期只读索引，丢失时通过 `DSPCore.Components.TryGet<HubComponent>` 取回 | `Plugin.cs`、`Core/HubComponent.DspCore.cs`、`Core/HubRegistry.cs` |
| `.dsv` 追加 `MHUBTRL1`、手写 GameSave/PlanetFactory 生命周期 Harmony | DSPCore `EntityLifecycleRuntime` 自动托管组件；`HubStateCodec` v1 二进制载荷落入同 GUID 的 `.dspcore` 块：`version(int32) → recipes[8] → slotPoolIds[8] → feedLevels[64]`，每数组带长度前缀，读端校验版本、长度与非负配方 | `Core/HubComponent.DspCore.cs`、`Save/HubStateCodec.cs` |
| `BuildingParameters.content="MHUB1:..."`、8 个旧剪贴板搬运 Harmony | `BuildingParameterDescriptor` + `DspCore.Blueprints.Register`，块 `org.xcm.dsp.molecularhub.blueprint.recipes`，载荷 `[version=1,r0..r7]`；copy/paste/canPaste/applyPrebuild 与 `RemapIds` 配方 ID 重映射；空枢纽不写块、非枢纽不粘贴、预建造在组件初始化后消费配方 | `Core/HubCopyPaste.cs` |
| 直接 `harmony.PatchAll(assembly)` | `Mod.Patch(GUID+".game-hooks", InstallGameHooks, ...)` 由 DSPCore 补丁平台登记/装配并诊断；仍保留游戏级 Harmony（见第 4 节） | `Plugin.cs` |
| 手写新旧存档兼容/清理 `Cleanup*` | 旧 `.dsv` 尾块、旧 `MHUB1:` 剪贴板/旧蓝图、旧 `hot-tune.txt` 明确不迁移；相关垫片和钩子删除 | `Core/HubRegistry.cs`、`Patches/Patches.cs` |

### 2.1 实机发现并已修正的迁移细节

1. **模型首选号**：旧 `666` 与本机游戏/内容冲突，DSPCore 安全回退分配 `1451`。最终首选 `1451`，运行时仍始终读取 `hubItem.ModelIndex`。最终实机实际模型 `1451`，无回退告警。
2. **原版 Resources 图标**：构建器 `.Icon("Icons/ItemRecipe/assembler-4")` 会把路径解析进插件资源目录并产生三条图标告警；物品/配方/科技改由 `DSPCore.Icons.BindToProto` 绑定原始 Resources 路径，分页图标由 `Icons.FromResources` 提供。最终物品图标非空并由 `HubIcon.Apply` 覆盖为青金染色版。
3. **分页/格位**：DSPCore `GridIndexes.From` 为 `tab*1000 + row*100 + index`。旧 `Grid(2,14,1)` 的 row=14 进位得到3401，被诊断解释为未声明分页；改用 `Mod.AddTab` 的真实槽位并规范 row/index。与 Photon 同场时 Photon 先取得槽3、Hub 得槽4；最终 `row=4,index=5` 编码为 `4405`（单独运行时槽3为 `3405`），不会与 Photon 的 3101/3102 或4101/4102、也不会与 MechanicalDawn 已生成配方格位撞格。最终实机日志中本模组无 `proto.gridIndex.*` 告警。

## 3. 存档语义

- `Import` 在 `OnAdded` 前将快照读入暂存字段；`OnAdded` → `HubRegistry.HandleComponentAdded` → `CompleteInitialization` 先执行原有 `Init`（挂仓库/复用/补建游离装配槽），再按旧 `ApplySaved` 顺序 `AdoptSlotPoolIds → ImportRecipes（内部重建分配）→ AdoptSlotFeedLevels`。
- `IntoOtherSave` 清空暂存快照；新造组件或无本模组组件记录的存档不会套用旧快照。仓库 `StorageComponent.grids` 与各游离 `AssemblerComponent` 的原版字段仍由 `.dsv` 保存；本模组只补足原版 `.dsv` 不保存的绑定/喂入等级，并写入 DSPCore `.dspcore` 侧车。复制/备份须同时带 `.dsv` 与 `.dspcore`。
- **旧档策略（允许不兼容）**：旧 `.dsv` 的 `MHUBTRL1` 不读取；旧建筑没有 DSPCore 组件记录，仍按普通仓库存在，不恢复 8 槽配方/喂入等级。旧 `MHUB1:` 剪贴板/蓝图不识别，旧 `hot-tune.txt` 不读取。

## 4. 保留的 Harmony 范围

DSPCore 0.2.0 不提供以下游戏方法/渲染层能力，因此保留由 BepInEx 5.4.17 自带 `0Harmony 2.5.5.0` 执行的补丁：

- `Patches`：`UIGame._OnCreate/_OnUpdate/ShutAllFunctionWindows/OnPlayerInspecteeChange`、`UIRoot.CloseGameUI`、制造台/仓库窗关闭与重入守护、仓库筛选/整理/容量拦截、`Inspect` 点击接管、手动投料事件挂接、渲染前标志/动画归一、建筑菜单空槽修补、`UIButton.LateUpdate` 稳定性修补。每帧生产驱动仍经 `UIGame._OnUpdate`（保持旧时序）；框架生命周期已由 DSPCore 托管。
- `HubCopyPaste`：仅两条提示 postfix（`BuildingParameters.CopiedTipText/PastedTipText`）；搬运、序列化、预建造分发均改用 DSPCore.Blueprints。
- `HubText`：仅 `ItemProto.GetPropValue` 属性列 22 显示「1x8」；本地化本身已由 DSPCore 负责。
- `InserterBuildTipPatch`、`InserterNeedsPatch`、可选 `IcarusInject`：保留原游戏方法/可选第三方反射行为，不作为依赖。
- 主 Harmony 隔离主菜单实机 `GetPatchedMethods` 为 22 个；独立辅助 Harmony 的提示/文案补丁按需安装。

## 5. 变更文件

- 新增：`Common/ModConfig.cs`、`Core/HubComponent.DspCore.cs`、`Save/HubStateCodec.cs`、`refs/DSPCore.dll`（开发期引用，不进包）、`tests/HubStateCodec.Tests/*`、`tools/verify-migration.ps1`、`MIGRATION.md`。
- 重写/修改：`Plugin.cs`、`Common/HotTune.cs`、`Common/HubText.cs`、`Common/HubConst.cs`、`Common/HubDebug.cs`、`Common/HubSelfTest.cs`、`Core/HubRegistry.cs`、`Core/HubCopyPaste.cs`、`Core/HubComponent.cs`、`Patches/Patches.cs`、`Patches/StorageWindowGuardPatch.cs`、`DSP-MolecularHub.csproj`、`nuget.config`、`manifest.json`、`README.md`、`CHANGELOG.md`。
- 删除：`Save/HubSaveStore.cs`、`Common/CompatProbe.cs`、`Common/EntityCustom.cs`、`hot-tune.example.txt`。
- `Common/CompilerAttributes.cs` 保留为 net472 编译器 polyfill；`GridAllocator/HubFeeder/UI` 等玩法核心未重写。

## 6. 验证与剩余风险

### 6.1 构建与离线验证

```powershell
dotnet build DSP-MolecularHub.csproj -c Release -t:Rebuild
# → 0 warning / 0 error；167,424 B
# SHA256 C9D89D943654D223DEFDE2AFD8CAD6DE270CF63F57B9803DC910ABA8DD2E68CC
.\tools\verify-migration.ps1
# → VERIFY PASS (77 checks)，内含 PASS HubStateCodec offline checks: 18
```

- `nuget.config` 由硬编码不存在的 `C:\XCM\…` 改为可移植离线配置（清空在线源、使用标准缓存或 `-p:RestorePackagesPath=…`）；普通 `dotnet build` 已在本机成功且哈希确定。
- `refs/DSPCore.dll` 为官方 0.2.0（1,425,920 B，SHA256 `C012B06B72F70F653664C62D83BAD51D5BDFA228CE8E560ACE36D8FB9052BCB2`），`Private=false`，未复制到 `bin\Release`。
- 离线守卫覆盖：输出只有目标 DLL；`BepInPlugin(org.xcm.dsp.molecularhub, 0.3.0)` 与唯一硬依赖 `org.dspmodding.dspcore`；无 CommonAPI/LDBTool/HarmonyX/BepInEx.Core 引用、属性或成员调用；`HubComponent` IL 基类及五个 override；实际调用 `DspCore.Bind`、`OptionsSection/BindBool/BindInt`、`Data/DataPostLoad/ComponentForItem/Patch`、`Lifecycle.OnUpdate/OnDestroyed`、`CloneBuilding/CreateRecipe/CreateTech`、`BuildingParameterRegistry.Register = DspCore.Blueprints.Register`。纯托管 codec 测试覆盖正常/空载荷、`-1` 哨兵、错误长度/null/未知版本/截断/负配方拒绝。

### 6.2 真实新档 → 首次保存（隔离环境）

环境：官方 DSPCore 0.2.0 与 Preloader、已迁移 MechanicalDawn 0.14.1（仅作测试驱动）、PhotonStockExchange 0.2.0、DSPMutators 0.4.0、DSPQualitySystem 0.21.0、MolecularHub 0.3.0 及只读/播种用临时探针。原 BepInEx 与 Save 目录全程备份隔离，结束后已还原（19 个原插件、18 个原存档文件、0 游戏进程）。

- 资产/注入门禁：等待新进程报告 `fullyReady=True`（LDB items=259/recipes=311/techs=360/models=695/missingPrefabs=0，四模组运行上下文就绪）并稳定12秒后才调用驱动 `newgame 20261218 64 1`，避免主菜单资产未加载完时触发游戏自身 `GPUInstancingManager.Init` NRE。
- 驱动输出：`newgame` 进入新宇宙；`place 6007` → `AddEntityDataWithComponents -> entityId=1 protoId=6007 modelIndex=1451`（真实星球 `planetId=103`，实体1）。DSPCore 自动挂载 `DSPMolecularHub.HubComponent`（基类 `DSPCore.CoreFactoryComponent`），`HubRegistry.FindByEntity` 命中；无任何 Error/Fatal，目标四仓归属的 Warning 为 **NONE**。
- 在真实对象上播种可辨识状态并读回：Mutators `GrantExperience(123)` → `state.Experience=123, Level=2`；解锁并 `ApplyRecipesExact` → Hub 槽0 `recipeId=1`，槽0输入0 `feedLevel=7`；Quality `SetBuildingInc(103,1,7)` → 真实星球品质表读回7。Photon 程序集正常在场加载并运行 DSPCore Lifecycle。
- 驱动 `save DSPCORE_F4_FINAL` → `SaveCurrentGame -> True`。结果：
  - `DSPCORE_F4_FINAL.dsv`：2,794,731 B，SHA256 `6A0EADB430BFB205ABDC8AF258E135EE9A5865B49FA18C4C1AEB6FD86B676741`。
  - `DSPCORE_F4_FINAL.dspcore`：14,538 B，SHA256 `4E9310775E025E55A3B4D42062D961884515664C5521C3971E5D20E1AB3DA843`。二进制中可检出 `DSPCore.EntityLifecycle`、`MolecularAssemblyHub`、`dot.dsp.mutators`、`dsp.qualitysystem`、`DSPCore.StableProtoIds`、`org.xcm.dsp.mechdawn`。
  - Quality 日志：`DSPCore sidecar quality block written ('')`: planets=1 buildings=1 pools=0 storages=0 splitters=0 sorters=0 bytes=158（这里空游戏名来自机械黎明测试驱动新建的测试档；真实星球 id=103）。

### 6.3 停游重启 → 真实读档核对

- 停止原进程（PID 4132），配置测试驱动 `AutoLoadSave=DSPCORE_F4_FINAL` 后重启，新进程 PID 8908 从磁盘读取该存档。探针使用新进程 PID 门禁，只有 `state.pid != currentPid` 才执行 reload 断言，排除同进程内存假阳性。
- 整个重启运行日志无任何 Error/Fatal；目标四仓归属的 Warning 为 **NONE**。实际加载列表为 DSPCore、PhotonStockExchange、DSPMutators、DSPQualitySystem、临时探针、MechanicalDawn 驱动、MolecularHub；无 CommonAPI/LDBTool/DSPModSave。
- 读档后 `tick=2193`、实际星球103、实体1仍存在且仍关联 `HubComponent`；组件 `Export` 336 B。读回值全部等于存档前：
  - `hubRecipeSlot0=1`（预期1）、`hubFeedLevel0_0=7`（预期7）；
  - `mutatorsExperience=123`（预期123），`progressionLevel=2`（预期≥2）；
  - `qualityBuildingInc=7`（预期7）；
  - Quality 日志确认 `DSPCore sidecar quality block used`: planets=1 entries=1 buildings=1 pools=0 storages=0 splitters=0 sorters=0 bytes=158；
  - PhotonAssemblyLoaded=True。
- 原生保存记录证据位于总迁移目录 `_analysis/four-mods-dspcore-migration/logs/four-mod-e2e-seeded-final.txt`、`four-mod-e2e-run1-save.log`、`four-mod-e2e-run2-reload.log`、`four-mod-e2e-run2-reload-BepInEx.log`；工作区 `runtime/` 保存隔离/探针源码与原始证据。

### 6.4 尚未覆盖 / 剩余风险

1. **玩法行为未逐一实机回归**：实机证明真实新档可进入、实体能创建并自动挂上 DSPCore 组件、保存后重启能恢复组件/配方/喂入等级/进度/品质字段；但尚未在真实新档里运行一整条配送链来验证 60 格仓库长期自动取放料、8 槽并行生产、产物增产点数继承、拆除退款和库存跨存档逐项守恒。原生 `.dsv` 中 Assembler/Storage 字段保持旧代码路径不变。
2. **蓝图/剪贴板交互未实机操作**：DSPCore.Blueprints 注册与非空回调已实测，旧文本协议已删；Shift 复制、`<` `>`、整厂蓝图放置、幽灵预建造落地、目标非枢纽拒绝、跨原型重映射及 UI 提示需真人按键回归。
3. **UI 与热更新**：自绘枢纽窗口、原版仓库窗保护、只读制造台镜像、Options 设置页显示与 `tick/holdmul/holdfloor/animfix/powerfix/debug` 即时切换未逐页截图验收；`stack/copypaste` 启动期读取后需重启。
4. **玩法联动边界**：与 QualitySystem 的品质联动只在代码/加载与手动写入品质字段层面验证，长时增产/升品/速度、与 IcarusII 调试字段、Nebula 联机及其它模组未验收。
5. **旧存档不迁移**：0.2.x 枢纽及旧剪贴板/蓝图/`hot-tune.txt` 不回放。其它模组若占用模型编号，DSPCore 可自动重映射；代码只使用运行期解析的 ID 与稳定键。分页位置使用 `RuntimeTab` 实际槽位，若第三方先占用槽位会相应进位到下一槽（3xxx→4xxx→…），数值与所示3405/4405的对应关系仅在当前槽位分配下成立。
