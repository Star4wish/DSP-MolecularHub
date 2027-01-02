# 分子装配枢纽（Molecular Assembly Hub）v0.3.0

> **0.3.1 R2 重打包（2027-01-01）**：只修正发布包（补齐根级 `icon.png`、重写 manifest 简介），程序集与玩法仍为 0.3.0，无存档影响。详见 [CHANGELOG.md](CHANGELOG.md)。

> **中文简介**：把 **8 个配方槽 + 60 格仓库**装进一台建筑。枢纽按配方缺口直接从仓库取料、产物自动回仓，
> 格子划分、格子筛选与「自动化输入限制」全部跟随配方；兼容原版分拣器、配送器与蓝图，存档内容由 DSPCore 侧车随 `.dsv` 一起走。
>
> **English**：One building that packs **8 recipe slots and a 60-grid storage**. The hub pulls ingredients
> from its own storage on demand, returns products automatically, and keeps grid allocation, per-grid filters
> and the vanilla automation-input limit in sync with every recipe. Works with vanilla sorters, dispensers and
> blueprints. Save data lives in DSPCore's `.dspcore` sidecar next to the `.dsv`.

> **0.3.0 建造栏落格修复与开发期能力清理批次（2026-12-31）**：枢纽改用 DSPCore 建造栏绑定落入原版建造菜单**戴森球页**（分类 8）第 1 排第 10 格（`BuildBar(8, 1, 10, KeepExisting)`，不抢占其它 MOD 已声明的槽位），修复原版 `UIBuildMenu.StaticLoad` 早于物品数据落库、只写 `item.BuildIndex` 导致枢纽不进建造栏的问题；`selftest` / `probe*` / `hub-debug.json` 等开发期能力改为仅在 DEBUG 构建编译，Release 设置页只保留默认关闭的「调试日志」。Release 构建 0 错 0 警（`244,736 B`，SHA256 `F755845C44361C2F631240A633B72ACB344861BF72FB5215ED72DC84D4A02035`），`verify-migration.ps1` 81 项 PASS，`HubStateCodec.Tests` 112 项 PASS；DSPCore 日志确认 `Applied build bar slot category 8, row 1, index 10 -> item 6007`。详见 [CHANGELOG.md](CHANGELOG.md)。

> **0.3.0 图标重制、白糖无限提速科技与机械黎明联动批次（2026-12-31）**：物品/配方图标与封面基于原版重组制造台 `assembler-4.png` 重新调色为深墨青 + 拉丝暗金并保持透明底，科技图标（1993/3993）改为与原版科技树一致的 80×80 纯白透明底剪影；新增升级页无限提速科技「分子装配加速」（`ID=3993`，白糖解锁、对标原版研究速度 Ⅳ，每级加算 `+1×` 槽速，属性面板动态 `Nx8`）；检测到机械黎明（`org.xcm.dsp.mechdawn`）时，科技 1993 自动改为仅手动研究、材料 `分子装配枢纽×1`、哈希 `3600`。Release 构建 0 错 0 警，`verify-migration.ps1` 81 项 PASS，`HubStateCodec.Tests` 112/112 PASS，已部署待实机验收。详见 [CHANGELOG.md](CHANGELOG.md)。

> **0.3.0 标签页合并与科技坐标同步批次（2026-12-29）**：取消独立「分子装配枢纽」页签（`Mod.RegisterTab=0`），物品 6007 与配方 163 并入原版**建筑页** `TabSlot.Vanilla(2)` 第 4 行第 10 格（R4C10，`GridIndex=2410`，配方 `GridIndex` 跟随物品）；科技 1993 坐标移至 `(125f, -4f)`；同步 `tools/verify-migration.ps1` 断言。Release 构建 0 Error / 0 Warning，`HubStateCodec.Tests` 100/100 PASS。详见 [CHANGELOG.md](CHANGELOG.md)。

> **0.3.0（DSPCore 0.2.0 原生重构）**：入口绑定改为 `DspCore.Bind(this)`；物品/模型/配方/科技/本地化改走 DSPCore `Data`/`DataPostLoad`、构建器与 `mod.Text`；设置改走 `OptionsSection`；每台枢纽是 DSPCore `CoreFactoryComponent`，挂载/拆除/存档由 DSPCore 托管到 `.dspcore`；槽位配方复制改为 DSPCore 蓝图参数块。**不再依赖 CommonAPI、LDBTool、HarmonyX NuGet 或旧 hot-tune.txt。旧 0.2.x 存档（`.dsv` 里的 `MHUBTRL1` 尾块）和旧 `MHUB1:` 剪贴板/蓝图配方不迁移，请开新档或接受旧枢纽降级为普通仓库。** 详见 [MIGRATION.md](MIGRATION.md)。
>
> **0.3.0 UI 重构落地批次（2026-12-26，离线构建与 100 项单测通过，待实机 GUI 验收）**：按 [UI重构开发规范与施工单](docs/UI重构开发规范与施工单.md) 一次性落地 `1082×767` DSPCore 原生三视图工作台——**槽位控制台**（`2×4` 宽卡片矩阵 + 单槽检查器 + 单槽/批量增产策略切换 + 超宽输入纵向滚动）、**库存与分配**（60 格四段比例可视化 + 双栏可滚动原料/产物与只读内部链式流转）、**配方模板**（跨存档本地模板库 + `MHT1:` 交换码导入导出 + 差异与容量预检）；**彻底废除右键借壳打开原版 `UIAssemblerWindow` 只读镜像的旧逻辑**（保留 `OnAssemblerIdChange` 安全前缀与延迟接管），补齐全部新增 `zh-CN` / `en-US` 双语词条。未改动槽速、功耗模型与 `.dspcore` 侧车 schema v2。
>
> **0.3.0 缺陷审阅修复批次（2026-12-25，部分实机验收）**：按施工方案修复 H-C1～H-C6、H-H1～H-H3、H-M1 与 §1 MH 侧；详见 [CHANGELOG.md](CHANGELOG.md)。2026-12-25 已补装 DSPCore 0.2.0 并完成**部分实机验收**（驱动/暂停、Harmony 挂点、5 次读档、动态 feed 持久化、H-C5 功率状态；报告见 [实机验收报告](docs/实机验收报告-2026-12-25.md)）；第二轮（2026-12-26，QS 0.21.0 / qs_quality_test）已确认 QS 侧车 4/4/10 点与 **10 点枢纽→槽速 20000**；快速投/取、粘贴/蓝图、4 点物品喂入、拆除退款、QS 8 槽产物筛选与新版三视图 GUI 仍待实机专项覆盖，详见报告 §5 与施工单 §6.2。

> **0.2.0 仓库化设计（延续）**：枢纽是**仓库类型**（模型与界面外观沿用制造台 Mk.IV）：**内建 60 格仓库 + 8 个脱离实体的配方槽 + 格子分配器**。八个槽共用同一座仓库：取料直接从仓库扣，产物优先回仓，仓库满时积压留在槽位。0.1.x 的内部总线已删除（`busItems/busCounts` 仅在旧存档迁移代码里保留，0.3.0 起新存档不读取它们）。

## 功能

- **8 个独立配方槽**：制造 / 化工 / 精炼 / 冶炼配方都能放；基础每槽 1× 速度，可通过升级页白糖无限科技「分子装配加速」（`ID=3993`）每级加算提升 +1×（对标原版研究速度 Ⅳ 消耗曲线，属性面板动态显示 `Nx8`）。
- **内建 60 格仓库（10×6）**：枢纽本身按原版仓库类型工作，槽位不持有独立仓库；所有库存都在枢纽的 60 格里。
- **自动取放料**：取料把 `inc` 写进槽位 `served/incServed`；产物优先按批次增产点数回仓，仓库满就留在槽位里背压（不丢件、不报错）。
- **增产点数与品质联动**：产物继承有效喂入流等级，喂入等级快照按槽位动态长度随枢纽组件入档（`HubStateCodec` v2，旧 v1 8×8 载荷仍可读）；安装 DSPQualitySystem 时按其品质曲线做产物升品 roll 与枢纽建筑品质加速，未安装时保持原版语义。
- **格子分配器**：每种输入物品占 1 格、产物按物品去重占格、最后留 2 格预留；换配方会预演容量，放不下整体拒绝且不改旧布局。仓库切到 `Filtered` 并逐格设筛选，同时校准原版「自动化输入限制」。
- **分拣器与配送器**：分拣器指向枢纽走原版仓库筛选格/自动化输入限制入库；也可直接装配配送器。可选的 needs 广告模式默认关闭（原版 `entityNeeds` 只有 6 格）。
- **配方复制 / 粘贴与蓝图**：`Shift` 复制建筑、`<` `>` 剪贴板、整厂蓝图均通过 DSPCore `BuildingParameters` 追加式参数块保存 8 槽配方；支持预建造落地、目标非枢纽不误改；**空枢纽也编码为 8 个 0**，粘贴到已建枢纽会清空目标槽位并退还有关库存/点数。分享蓝图时配方 ID 经 DSPCore 映射；粘贴采用整套预检、带点退款、批量写入与单次重排。
- **每槽独立增产策略（天然跨存读档）**：直接读写原版 `AssemblerComponent.forceAccMode`（随 `.dsv` 自动持久化，无需升级 `.dspcore` 侧车）；可增产配方支持切换「额外产出」（默认）/「生产加速」，仅加速配方自动锁定生产加速，并支持一键全槽切换。
- **跨存档配方模板与 `MHT1:` 交换码**：内建本地模板库（上限 64 条，原子落盘于 `BepInEx/config/org.xcm.dsp.molecularhub.templates.dat`）与纯文本 `MHT1:` Base64 交换码；套用前自动对比当前 8 槽差异、校验解锁/类型白名单并预演 60 格仓库分配容量，可选跳过无效槽。
- **自制三视图工作台（`1082×767`）**：点枢纽打开 DSPCore 原生壳体窗口（原版仓库窗/制造台窗让位，已彻底废除旧版右键借壳原版制造台镜像窗）；顶栏集成 `槽位控制台` / `库存与分配` / `配方模板` 三大视图切换、缺料/满仓/未供电快捷定位胶囊、实时功率、`仓 X/60 格` 指示与常驻联动的「60格仓库」主按钮（原版仓库的筛选/容量/整理及格子右键筛选均受保护拦截）；全面兼容 RecipeSlots 等 10~20+ 种超宽配方输入滚动浏览与中英双语切换。
- **IcarusII 调试字段（可选，仅 DEBUG 构建）**：`#if DEBUG` 构建在安装 IcarusII 时给 `game_get_entity` 返回体加 `molecularHub` 对象；Release 构建不编译这段反射注入，自检 `HubSelfTest` 同样只在 DEBUG 构建中存在。
- **视觉与动画修正**：模型染成青金色；同一实体挂多个脱离逻辑组件的动画在渲染前归一为单倍速并隐藏乱闪标志。
- **DSPCore 原生配置**：设置在游戏「设置 → 模组设置 → 分子装配枢纽」中修改，保存到 BepInEx `.cfg`。

## 安装

### r2modman / Thunderstore 方式（推荐）

1. 在 R2 的 **Online** 列表里安装前置（本地 zip 导入不会自动补齐依赖）：
   - `xiaoye97-BepInEx`（**5.4.17**；DSPCore 0.2.0 本身硬依赖此运行时版本）
   - **`DSPModding-DSPCore`（0.2.0）** ← 本 MOD 唯一硬模组依赖；缺少会报缺 `org.dspmodding.dspcore`
2. 把本 mod 的 zip 导入 R2 profile（或下载安装）。
3. 启动游戏；在**仓储建造页**找到「分子装配枢纽」（科技 1993，需要 10000 宇宙矩阵，即 10.0K）。

> 不再安装或要求 `CommonAPI`、`LDBTool`；即使 profile 里因别的模组保留了它们，本 MOD 也不引用其程序集或子模块。
> `IcarusII`、`DSPQualitySystem` 都是可选联动，不属于依赖。

### 手动安装

1. 按 DSPCore 0.2.0 官方包说明安装其 `BepInEx/plugins/DSPCore/DSPCore.dll` 与 `patchers/DSPCore.Preloader.dll`（以及 BepInEx 5.4.17）。**不要把本仓库的 `refs/DSPCore.dll` 当成本 MOD 的产物打包**——它只是开发期编译引用，`Private=false`。
2. 把本压缩包解压到游戏根目录，最终结构应为：

   ```
   <游戏目录>\BepInEx\plugins\DSP-MolecularHub\DSP-MolecularHub.dll
   ```

   本 MOD 不再附带 `hot-tune.example.txt`，也不再写游戏安装目录。

兼容：戴森球计划 `0.10.35`（GameLibs `0.10.35.29088`）、BepInEx `5.4.17`、DSPCore `0.2.0`。本 MOD 直接引用游戏 `BepInEx/core` 下的 `BepInEx.dll`（5.4.17）与 `0Harmony.dll`（2.5.5），不再带入 BepInEx.Core 5.4.21 / HarmonyX 2.7。

## 使用

- 点击枢纽打开枢纽窗口（`1082×767` 三视图工作台，打开时自动定位首个满仓/缺料异常槽或首个非空槽）。
- **槽位控制台（Tab 1）**：
  - **单击或右键**槽位卡片：选中该槽并在右侧检查器查看周期、速率、喂入/最近产物星级及完整输入/产物滚动清单（不再弹出原版制造台镜像窗）。
  - **点击配方图标、双击卡片或点右侧「更换配方」**：弹出原版配方选择器；支持单槽清空与「清空全部」（二次确认后带增产点数退回玩家）。
  - **增产策略**：在右侧检查器切换当前槽「额外产出 / 生产加速」（下一批生效），或用左栏顶条「全额外产出 / 全生产加速」批量设置。
- **库存与分配（Tab 2）**：查看 60 格共享仓库的输入/产物/预留/空闲四段比例条，按「全部 / 缺料 / 外部输入 / 内部链式」筛选需求原料，并查看各产物的槽内积压与内部供料流向（只读展示）。
- **配方模板（Tab 3）**：搜索本地模板、将当前非空 8 槽保存为跨存档模板、复制或粘贴导入 `MHT1:` 模板交换码；右侧原地预检 8 槽差异与所需仓库格数，支持勾选「跳过无效槽」后一键套用。
- **「60格仓库」按钮**：顶栏右端常驻，打开原版 60 格仓库界面（开启期间枢纽窗口常驻保留，关闭枢纽窗口时连带关闭仓库窗口）；手动取放物品在原版仓库界面或通过手拿物品快速投/取完成，筛选器、容量滑块与整理操作被自动拦截以保护分配表。
- **复制/粘贴**：空枢纽也编码为 8 个 0（粘贴可清空目标槽位）；粘贴到已建成枢纽精确重排 8 槽（未解锁/类型不允许配方跳过），旧槽缓存按点数退回；蓝图/幽灵目标在实体落地并初始化后套用配方。
- **堆叠**：默认写原版多层字段（层高 5），可装配送器；枢纽自身多层建造仍可能提示碰撞，关闭 `Compatibility/stack` 可回单层。

## 配置（DSPCore OptionsSection）

原 `hot-tune.txt` 解析器已删除，修改该文件不再有任何效果。所有开关由 DSPCore `OptionEntry` 托管，在游戏内「设置 → 模组设置 → 分子装配枢纽」即时修改；文件位于 `BepInEx/config/org.xcm.dsp.molecularhub.cfg`。

| 区块 / 键 | 默认 | 说明 |
| --- | --- | --- |
| `General` / `tick` | `true` | 生产驱动总开关。关闭 = 就地冻结，不取料/不出货；即时生效。 |
| `General` / `holdmul` | `4` | 槽位单次取料上限 = 单次需求件数 × 该倍数（与 `holdfloor` 取大者）。必须 >0，无效值回退 4；即时生效。 |
| `General` / `holdfloor` | `4` | 槽位单次取料上限下限（件）。必须 ≥0，无效值回退 4；即时生效。 |
| `Compatibility` / `stack` | `true` | 给枢纽 prefab 写 `multiLevel/lapJoint=(0,5,0)/allowPorts`。`false` = 单层退路；**启动时读取一次，改后重启**。 |
| `Compatibility` / `copypaste` | `true` | 启用 DSPCore 蓝图配方块与复制提示。`false` = 本会话不注册该块；**启动时读取一次，改后重启**。 |
| `Compatibility` / `animfix` | `true` | 渲染前归一枢纽实体动画（修 8~9 倍速/标志乱闪）；即时生效。 |
| `Compatibility` / `powerfix` | `false` | 按「任一槽在工作」稳定写工作/待机耗电；即时生效。 |
| `Compatibility` / `extraRecipeTypes` | `""` | 额外允许的 `ERecipeType` 数值白名单（逗号分隔，如 `5,6`），用于兼容 DSP-PyPort 等第三方配方类型；默认只允许原版 Assemble/Chemical/Refine/Smelt。**启动时读取一次，改后重启**。 |
| `Diagnostics` / `debug` | `false` | 详细日志、自检探针与 `hub-debug.json`；设置页显示为「调试日志与探针」，即时生效。 |
| `Diagnostics` / `selftest`、`probeanim`、`probeins`、`probestats` | `false` | 开发诊断项，默认不在玩家设置页显示，可在配置文件中调整。 |

> 注册内容（物品/模型/配方/科技/材质/图标）受 DSPCore `Data` 加载阶段约束，不能在线修改，改代码或配置原型后必须重启游戏。

## 存档与兼容

- 每台枢纽的 8 槽配方、槽位在 `assemblerPool` 的下标、**每槽按 `requires.Length` 保存的喂入等级数组**由 **DSPCore 组件存档**（`DSPCore.EntityLifecycle` 块，单枢纽 schema **v2**，二进制；仍可读旧 v1 的 8×8 扁平载荷）写入同目录的 **`<存档名>.dspcore`**。仓库格内容、槽位备料/在制/积压以及每槽**增产策略（`AssemblerComponent.forceAccMode`）**仍由原版 `.dsv` 天然保存。
- **跨存档本地配方模板库**：保存在 `BepInEx/config/org.xcm.dsp.molecularhub.templates.dat`（纯托管二进制 `MHTF` v1，上限 64 条，原子替换落盘；遇损坏文件自动备份为 `.corrupt-<时间戳>`，绝不写入游戏安装目录或插件目录），可跨存档复用，也可通过 `MHT1:` 文本码在玩家间分享。
- **迁移/备份存档时必须把同名 `.dsv` 与 `.dspcore` 一起复制**。`.dsv` 尾部不再追加本 MOD 的 `MHUBTRL1` 数据；只复制 `.dsv` 会丢枢纽绑定状态。新游戏、手动/自动保存、自动存档轮换与删档由 DSPCore 侧车统一处理。
- **旧版 0.2.x 存档不迁移**：0.3.0 忽略旧 `.dsv` 的 `MHUBTRL1` 尾块，也不会把旧存档里的仓库升级成带配方的 DSPCore 组件；那些建筑会作为普通仓储存在，旧 8 槽配方/喂入等级/总线清退均不恢复。请新开存档体验 0.3.0。
- **旧剪贴板/蓝图不迁移**：旧 `BuildingParameters.content` 里的 `MHUB1:...` 文本不再识别；0.3.0 起新复制的配方块可随新蓝图、预建造与 Shift 复制保存在 DSPCore 参数数组尾部。
- 不再需要 `DSPModSave`，也不再写 `.moddsv`。

## 已知限制 / 说明

- 入库按原版分拣器的筛选格与自动化输入限制进行；needs 广告模式默认关闭。
- 生产统计里枢纽的 8 个槽仍显示为装配组件计数，参考速率数值沿用旧版逻辑。
- 旧版遗留的孤儿/游离装配组件清理钩子（`PlanetFactory.Import` 清理）已随旧存档迁移一并移除；新架构中玩家拆除退款由 `PlanetFactory.TakeBackItemsInEntity` 前缀接管（含 8 槽缓存与点数），DSPCore 组件 `OnRemoved` 只校验并回收槽池；黑雾摧毁/卸载不向玩家退背包（与原版仓储一致）。旧档异常残留不在支持范围。
- 复制/粘贴若异常，可在 DSPCore 设置 `Compatibility/copypaste=false` 后重启关闭；堆叠若异常同理关闭 `Compatibility/stack`。
- 开原版仓库窗时其内置筛选/整理/容量按钮以及格子的右键筛选/粘贴筛选/整理会被拦截；需要手动整理请经其它仓库中转。
- 快速反复「打开原版仓库窗 → 关 → 立即打开枢纽窗口」历史上触发过原生崩溃；自绘 UI、原版制造台/仓库窗互操作仍属需实机回归的边界。
- 1 tick = 1 游戏帧；`Patches.DriveHubs` 挂在 `GameLogic.FactoryStorageGameTick` 后置（主线程逻辑帧汇合点），遍历全星系登记枢纽并受 `GameMain.isPaused`/菜单演示限制，不再依赖 `UIGame._OnUpdate` 或本地星球；`Lifecycle.OnUpdate` 只负责原 `Plugin.Update` 的稳定标志与配方等级对齐。
- 0.3.0 已完成离线构建、IL 接线审计、纯托管编解码测试与隔离实机验收：在干净 DSPCore 环境中真实新开 64 星档、放置枢纽（实体1，物品6007/模型1451/网格位置4405）、自动挂载 `HubComponent`，写入并保存进度123/槽位配方1/喂入等级7/品质点7，停游重启后从 `.dsv + .dspcore` 全部读回且四仓代码路径零告警/错误。**长期生产、拆除、蓝图按键操作、完整 UI 与其它模组联动尚未逐项实机验收**，范围与证据见 [MIGRATION.md](MIGRATION.md)。

## 版本

- **v0.3.0 建造栏落格修复与开发期能力清理批次（2026-12-31）**：枢纽经 DSPCore `BuildBar` 绑定落入戴森球页第 1 排第 10 格（修复 `UIBuildMenu.StaticLoad` 时机导致的不显示）；Release 不再编译自检、探针与 `hub-debug.json` 快照，设置页只保留默认关闭的「调试日志」。Release 0 错 0 警、81 项迁移校验与 112 项离线编解码测试 PASS，实机验证建造栏投射（`Applied build bar slot category 8, row 1, index 10 -> item 6007`）。
- **v0.3.0 图标重制、白糖无限提速科技与机械黎明联动批次（2026-12-31）**：原版制造台外观重新调色图标 + 原版风格纯白剪影双科技图标；新增白糖无限提速科技 `3993`（每级加算 +1× 槽速）；机械黎明同装时科技 `1993` 改为手动研究 `枢纽×1 / 3600 hash`。Release 0 错 0 警、`verify-migration.ps1` 81 项与 `HubStateCodec.Tests` 112 项 PASS（待实机验收）。
- **v0.3.0 UI 重构落地批次（2026-12-26）**：落地 `1082×767` 原生三视图工作台（`槽位控制台` / `库存与分配` / `配方模板`）、单槽与批量增产策略切换、`MHT1:` 模板码与 `MHTF` 跨存档本地模板库、全量双语词条；彻底废除右键原版制造台只读镜像逻辑；Release/Debug 构建 0 错 0 警，离线单测 100 项 PASS（待实机 GUI 验收）。
- **v0.3.0 缺陷审阅修复批次（2026-12-25，部分实机验收）**：H-C1～H-C6、H-H1～H-H3、H-M1、§1 MH 侧修复；喂入等级改为动态长度 codec v2；Release/Debug 构建 0 错 0 警、离线测试 67 项通过。实机阶段已补装 DSPCore 0.2.0，完成 5 次读档（槽池/配方/`feed` 保持）、暂停步进、H-C5 功率状态切换等部分验收；2026-12-26 QS 0.21.0 下确认 10 点枢纽→槽速 20000；未验项见 [实机验收报告](docs/实机验收报告-2026-12-25.md) §3/§5。
- **v0.3.0（2026-12-18）**：DSPCore 0.2.0 原生迁移（构建器、原生分页与图标绑定、选项页、组件、侧车存档、蓝图参数块、本地化）；移除 CommonAPI/LDBTool/HarmonyX 依赖、旧尾块存档和 hot-tune 文件；模型首选号改为 1451、分页位置改为第4行第5格；真实新档放置+保存+重启读档验收通过。
- v0.2.2（2026-11-22）修复饱合枢纽存读档后新入仓产物丢品质点数；尾块 v5 扁平数组（旧版尾块实际为空段）。
- v0.2.1（2026-11-22）产物继承增产点数，接入 DSPQualitySystem 升品 roll 与建筑品质加速，修手动收料孤儿点数。
- v0.2.0（2026-11-01）仓库化改造：60 格仓库 + 8 个脱离实体的配方槽 + 格子分配器 + 点击接管与仓库按钮 + 可选多层堆叠/配送器 + IcarusII `molecularHub` 调试字段。
- v0.1.10（2026-10-31）解锁成本宇宙矩阵 10.0M → 10.0K。
- v0.1.9（2026-10-19）配方复制/粘贴（Shift、`<` `>`、蓝图）与产物快速筛选 UI。

问题反馈：见 Thunderstore 包页面（或 r2modman 内 mod 页面）。
