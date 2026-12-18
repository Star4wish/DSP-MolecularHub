# 分子装配枢纽（Molecular Assembly Hub）v0.3.0

> **中文简介**：把 **8 个配方槽 + 60 格仓库**装进一台建筑。枢纽按配方缺口直接从仓库取料、产物自动回仓，
> 格子划分、格子筛选与「自动化输入限制」全部跟随配方；兼容原版分拣器、配送器与蓝图，存档内容由 DSPCore 侧车随 `.dsv` 一起走。
>
> **English**：One building that packs **8 recipe slots and a 60-grid storage**. The hub pulls ingredients
> from its own storage on demand, returns products automatically, and keeps grid allocation, per-grid filters
> and the vanilla automation-input limit in sync with every recipe. Works with vanilla sorters, dispensers and
> blueprints. Save data lives in DSPCore's `.dspcore` sidecar next to the `.dsv`.

> **0.3.0（DSPCore 0.2.0 原生重构）**：入口绑定改为 `DspCore.Bind(this)`；物品/模型/配方/科技/本地化改走 DSPCore `Data`/`DataPostLoad`、构建器与 `mod.Text`；设置改走 `OptionsSection`；每台枢纽是 DSPCore `CoreFactoryComponent`，挂载/拆除/存档由 DSPCore 托管到 `.dspcore`；槽位配方复制改为 DSPCore 蓝图参数块。**不再依赖 CommonAPI、LDBTool、HarmonyX NuGet 或旧 hot-tune.txt。旧 0.2.x 存档（`.dsv` 里的 `MHUBTRL1` 尾块）和旧 `MHUB1:` 剪贴板/蓝图配方不迁移，请开新档或接受旧枢纽降级为普通仓库。** 详见 [MIGRATION.md](MIGRATION.md)。

> **0.2.0 仓库化设计（延续）**：枢纽是**仓库类型**（模型与界面外观沿用制造台 Mk.IV）：**内建 60 格仓库 + 8 个脱离实体的配方槽 + 格子分配器**。八个槽共用同一座仓库：取料直接从仓库扣，产物优先回仓，仓库满时积压留在槽位。0.1.x 的内部总线已删除（`busItems/busCounts` 仅在旧存档迁移代码里保留，0.3.0 起新存档不读取它们）。

## 功能

- **8 个独立配方槽**：制造 / 化工 / 精炼 / 冶炼配方都能放；每槽按原版制造台 1× 速度生产（界面显示「每槽 1x」，八槽并行）。
- **内建 60 格仓库（10×6）**：枢纽本身按原版仓库类型工作，槽位不持有独立仓库；所有库存都在枢纽的 60 格里。
- **自动取放料**：取料把 `inc` 写进槽位 `served/incServed`；产物优先按批次增产点数回仓，仓库满就留在槽位里背压（不丢件、不报错）。
- **增产点数与品质联动**：产物继承有效喂入流等级，喂入等级快照随枢纽组件入档；安装 DSPQualitySystem 时按其品质曲线做产物升品 roll 与枢纽建筑品质加速，未安装时保持原版语义。
- **格子分配器**：每种输入物品占 1 格、产物按物品去重占格、最后留 2 格预留；换配方会预演容量，放不下整体拒绝且不改旧布局。仓库切到 `Filtered` 并逐格设筛选，同时校准原版「自动化输入限制」。
- **分拣器与配送器**：分拣器指向枢纽走原版仓库筛选格/自动化输入限制入库；也可直接装配配送器。可选的 needs 广告模式默认关闭（原版 `entityNeeds` 只有 6 格）。
- **配方复制 / 粘贴与蓝图**：`Shift` 复制建筑、`<` `>` 剪贴板、整厂蓝图均通过 DSPCore `BuildingParameters` 追加式参数块保存 8 槽配方；支持预建造落地、目标非枢纽不误改、空枢纽不写配方载荷。分享蓝图时配方 ID 经 DSPCore 映射。
- **自制界面**：点枢纽打开自绘窗口（原版仓库窗/制造台窗让位）；标题栏「仓库」按钮打开原版 60 格仓库界面，其中筛选/整理/容量按钮由本 MOD 接管以保护分配表。
- **IcarusII 调试字段（可选）**：安装 IcarusII 时 `game_get_entity` 返回体带 `molecularHub` 对象；未安装时跳过，不影响功能。该注入属于第三方可选联动，仍用反射 + Harmony。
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

- 点击枢纽打开枢纽窗口（原版仓库窗和原版制造台窗让位，避免两层窗口冲突）。
- **左键**槽位选配方；**右键**槽位打开原版制造台界面配置该槽（只读镜像）；槽位右上角 X 清空。
- **「仓库」按钮**：打开原版 60 格仓库界面；筛选器、容量滑块、整理按钮在枢纽仓库上被拦截，并强制保持 `Filtered` 类型。
- **原料行 / 产物行**：显示配方输入与仓库库存；左键可把原料/产物收进背包，背包放不下的部分退回仓库，点数成对清扣。
- **复制/粘贴**：空枢纽复制不带配方载荷；粘贴到已建成枢纽精确重排 8 槽（未解锁配方跳过），旧槽缓存按点数退回；蓝图/幽灵目标在实体落地并初始化后套用配方。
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
| `Diagnostics` / `debug` | `false` | 详细日志、自检探针与 `hub-debug.json`；设置页显示为「调试日志与探针」，即时生效。 |
| `Diagnostics` / `selftest`、`probeanim`、`probeins`、`probestats` | `false` | 开发诊断项，默认不在玩家设置页显示，可在配置文件中调整。 |

> 注册内容（物品/模型/配方/科技/材质/图标）受 DSPCore `Data` 加载阶段约束，不能在线修改，改代码或配置原型后必须重启游戏。

## 存档与兼容

- 每台枢纽的 8 槽配方、槽位在 `assemblerPool` 的下标、8×8 喂入等级快照由 **DSPCore 组件存档**（`DSPCore.EntityLifecycle` 块，单枢纽 schema v1，二进制）写入同目录的 **`<存档名>.dspcore`**。仓库格内容、槽位备料/在制/积压仍由原版 `.dsv` 保存。
- **迁移/备份存档时必须把同名 `.dsv` 与 `.dspcore` 一起复制**。`.dsv` 尾部不再追加本 MOD 的 `MHUBTRL1` 数据；只复制 `.dsv` 会丢枢纽绑定状态。新游戏、手动/自动保存、自动存档轮换与删档由 DSPCore 侧车统一处理。
- **旧版 0.2.x 存档不迁移**：0.3.0 忽略旧 `.dsv` 的 `MHUBTRL1` 尾块，也不会把旧存档里的仓库升级成带配方的 DSPCore 组件；那些建筑会作为普通仓储存在，旧 8 槽配方/喂入等级/总线清退均不恢复。请新开存档体验 0.3.0。
- **旧剪贴板/蓝图不迁移**：旧 `BuildingParameters.content` 里的 `MHUB1:...` 文本不再识别；0.3.0 起新复制的配方块可随新蓝图、预建造与 Shift 复制保存在 DSPCore 参数数组尾部。
- 不再需要 `DSPModSave`，也不再写 `.moddsv`。

## 已知限制 / 说明

- 入库按原版分拣器的筛选格与自动化输入限制进行；needs 广告模式默认关闭。
- 生产统计里枢纽的 8 个槽仍显示为装配组件计数，参考速率数值沿用旧版逻辑。
- 旧版遗留的孤儿/游离装配组件清理钩子（`PlanetFactory.Import` 清理）已随旧存档迁移一并移除；新架构由 DSPCore 组件 `OnRemoved` 负责退还与回收，旧档异常残留不在支持范围。
- 复制/粘贴若异常，可在 DSPCore 设置 `Compatibility/copypaste=false` 后重启关闭；堆叠若异常同理关闭 `Compatibility/stack`。
- 开原版仓库窗时其内置筛选/整理/容量按钮会被拦截；需要手动整理请经其它仓库中转。
- 快速反复「打开原版仓库窗 → 关 → 立即打开枢纽窗口」历史上触发过原生崩溃；自绘 UI、原版制造台/仓库窗互操作仍属需实机回归的边界。
- 1 tick = 1 游戏帧；`Patches.DriveHubs` 仍挂 `UIGame._OnUpdate` 驱动当前星球枢纽（保持旧行为），`Lifecycle.OnUpdate` 只负责原 `Plugin.Update` 的稳定标志与配方等级对齐。
- 0.3.0 已完成离线构建、IL 接线审计、纯托管编解码测试与隔离实机验收：在干净 DSPCore 环境中真实新开 64 星档、放置枢纽（实体1，物品6007/模型1451/网格位置4405）、自动挂载 `HubComponent`，写入并保存进度123/槽位配方1/喂入等级7/品质点7，停游重启后从 `.dsv + .dspcore` 全部读回且四仓代码路径零告警/错误。**长期生产、拆除、蓝图按键操作、完整 UI 与其它模组联动尚未逐项实机验收**，范围与证据见 [MIGRATION.md](MIGRATION.md)。

## 版本

- **v0.3.0（2026-12-18）**：DSPCore 0.2.0 原生迁移（构建器、原生分页与图标绑定、选项页、组件、侧车存档、蓝图参数块、本地化）；移除 CommonAPI/LDBTool/HarmonyX 依赖、旧尾块存档和 hot-tune 文件；模型首选号改为 1451、分页位置改为第4行第5格；真实新档放置+保存+重启读档验收通过。
- v0.2.2（2026-11-22）修复饱合枢纽存读档后新入仓产物丢品质点数；尾块 v5 扁平数组（旧版尾块实际为空段）。
- v0.2.1（2026-11-22）产物继承增产点数，接入 DSPQualitySystem 升品 roll 与建筑品质加速，修手动收料孤儿点数。
- v0.2.0（2026-11-01）仓库化改造：60 格仓库 + 8 个脱离实体的配方槽 + 格子分配器 + 点击接管与仓库按钮 + 可选多层堆叠/配送器 + IcarusII `molecularHub` 调试字段。
- v0.1.10（2026-10-31）解锁成本宇宙矩阵 10.0M → 10.0K。
- v0.1.9（2026-10-19）配方复制/粘贴（Shift、`<` `>`、蓝图）与产物快速筛选 UI。

问题反馈：见 Thunderstore 包页面（或 r2modman 内 mod 页面）。
