# DSP-MolecularHub 开发日志

> **版本**：0.1.9（构建指纹 `v0.1.9-release`，FileVersion 0.1.9.0）
> **定位**：本文件是唯一开发文档 —— 合并了原先的「开发交接」「在线调试报告」「复制/粘贴可行性分析」等分散文档。
> 玩家向文档见 `DSP-MolecularHub\README.md` 与 `CHANGELOG.md`；源码、测试与发布包见 `DSP-MolecularHub\` 与 `dist\`。

---

## 1. 这个 MOD 是什么

一台「分子装配枢纽」建筑，把 **8 条独立配方**折叠进一台机器：

- 8 个槽位各自选配方，速度按原版制造台 1×（每槽 `assemblerSpeed = 10000`）；
- 8 槽共用一条**内部总线**：任一槽的产物/原料都可以被其它槽直接取用，不需要传送带；
- 配方等级跟随当前存档解锁的黑台（Mk.IV / 工作台）等级，不依赖 `AssemblerRecipeType` 的硬编码；
- 支持 `<` / `>` 复制粘贴 8 条配方（Shift 复制建筑、蓝图保存/加载同样携带配方载荷）；
- 枢纽的槽位配方与总线存货**写进存档文件本身**，拷贝 `.dsv` 到别的机器/存档目录仍保留。

ID 规划（对外永不改动）：物品 6007（运行期可能被 LDBTool 分配为 6100，代码一律用 `HubConst.RuntimeItemId`）/ 模型 666 / 配方 163 / 科技 1993 / GridIndex 2114 / BuildIndex 810。

---

## 2. 环境与构建

| 项目 | 值 |
| --- | --- |
| 游戏 | Dyson Sphere Program 0.10.35.29151（Unity 2022.3.62f3c1，Mono） |
| BepInEx | 5.4.17（R2ModMan profile） |
| 依赖 | CommonAPI 1.6.7、LDBTool 3.0.3、DSPModSave 1.2.2、xiaoye97-BepInEx |
| 目标框架 | net472 |
| 构建环境 | 工作区内的便携 .NET SDK（系统未装 .NET SDK） |

### 2.1 构建（PowerShell）

```powershell
$root = 'C:\WorkWork\DSP MOD\DSP-MPD-runtime-debug\tools'
$env:DOTNET_ROOT        = "$root\dotnet-sdk"
$env:DOTNET_CLI_HOME    = "$root\dotnet-home"
$env:NUGET_PACKAGES     = "$root\nuget-packages"
$env:TMP                = "$root\tmp"
$env:TEMP               = "$root\tmp"
$env:APPDATA            = "$root\appdata"
$env:LOCALAPPDATA       = "$root\localappdata"

& "$env:DOTNET_ROOT\dotnet.exe" build 'C:\WorkWork\DSP MOD\DSP-MolecularHub\DSP-MolecularHub.csproj' `
  -c Release -p:GameDir="C:\Games\Steam\steamapps\common\Dyson Sphere Program" -v minimal
```

产物：`DSP-MolecularHub\bin\Release\DSP-MolecularHub.dll`。

要点：

- 必须内联上面这些环境变量，否则 `dotnet` 会去找 `C:\Program Files\dotnet` 并失败；
- 游戏运行时 DLL 被进程占用，覆盖会失败（先退游戏，`DSPGAME=0`）；
- 构建可复现：同一份源码 `-t:Rebuild` 两次得到同一 sha256。

### 2.2 部署

- R2ModMan / 游戏插件目录：`<profile>\BepInEx\plugins\DSP-DSP-MolecularHub\DSP-MolecularHub\DSP-MolecularHub.dll`；
- 人类本机 profile：`C:\Users\徐春明\AppData\Roaming\r2modmanPlus-local\DysonSphereProgram\profiles\OrbitalRing\...`；
- **替换人类 profile 的 DLL 前必须先报备**（本会话中人类一直自行安装）。

### 2.3 反编译（取证用，不随发布）

- `_tooling\Decomp\bin\Release\net10.0\Decomp.dll`：`list / type / method / methods-match`；
- 全量 dump：`_tooling\dump\Assembly-CSharp.full.cs`（657,548 行，行号是本文档取证引用的基准）；
- 依赖源码 dump：`_tooling\dump\commonapi-*.cs`。

---

## 3. 目录结构

```
DSP-MolecularHub/                 发布版源码（R2 包=dist\stage 的内容）
  DSP-MolecularHub.csproj
  Plugin.cs                       入口：注册/本地化/Harmony/Update
  HubConst.cs                     常量（ID/版本/载荷格式/配色/hot-tune key）
  HubComponent.cs                 核心：8 槽、总线、接口位、tick 数据
  HubRegistry.cs                  工厂→枢纽注册表、存档读写、孤儿组件清理
  HubSaveStore.cs                 .dsv 尾部 MHUBTRL1 读写（存档内嵌持久化）
  HubCopyPaste.cs                 复制/粘贴补丁组（P1–P7）
  InserterBuildTipPatch.cs        分拣器建造预览的产物快速筛选（问题 6）
  InsertFixPatch.cs               分拣器向枢纽投料短路 + entityNeeds 重绑
  Patches.cs                      其余 Harmony 补丁（UI/建造/拆除/签/电源/存档钩子）
  CompatProbe.cs                  CommonAPI 1.6.7 的 Select NRE 兼容修复（发布版保留）
  HubText.cs                      全部中英文案 + tooltip 速度行 1x8
  HotTune.cs                      hot-tune.txt 轮询与开关
  LogGate.cs                      发布版日志闸门（默认静默）
  UI/HubWindow.cs                 枢纽界面（8 槽、总线、复制/粘贴按钮）
  assets/ icon.png / manifest.json / hot-tune.example.txt
  CHANGELOG.md  README.md
  tests/                          独立 net10 单测源码（载荷编解码、trailer 扫描）
  DSP-MolecularHub-开发日志.md    本文件（发布源码 zip 内含）
```

工作区其它目录：`dist/`（发布包）、`开发文档/`（仅保留《矿物加工重构-MOD开发文档.md》）、`_tooling/`（反编译与调试工具，不发布）。

---

## 4. 架构与关键实现

### 4.1 一台建筑 = 9 个 AssemblerComponent

枢纽实体只对应 `entityPool[e].assemblerId` 这**一个**原版组件（接口位），另外 8 个槽位是额外的 `AssemblerComponent`，由 `HubComponent` 自己管理：

| 组件 | 用途 | 关键字段 |
| --- | --- | --- |
| 接口位（`entityPool[e].assemblerId`） | 对外的配方/输入中转，`recipeId` 恒 0 | `hubInputIds`、`served` |
| 8 个槽位 | 各自跑一条配方 | `recipeId`、`requireCounts`、`products`、`served` |

- 槽位创建：`HubComponent.Init` → `ReuseExistingSlots`（只收养「空」组件）→ `EnsureSlot` ×8 → `SetupHubInterfaceSlot`；
- 接口位必须**是池里 id 最大的那个**（原版某些逻辑取 `assemblerId` 后不再验证），代码里靠创建顺序 + `InterfaceSlotId()` 扫描保证；
- 拆除：`Patches.RemoveEntityWithComponents` prefix → `HubRegistry.RemoveEntity` → `OnRemoved`：先退款、删 8 槽组件、再删接口组件、把 `entityPool[e].assemblerId` 清 0。

### 4.2 内部总线

`HubComponent` 内 `bus[itemId] / busCount[]` 存总线存货；接口位组件的 `hubInputIds` 是「哪几种物品可以进总线」的索引，`served` 是接口位暂存。

- 分拣器投料 → `InsertFixPatch` 在 `PlanetFactory.InsertInto` 短路，直接加进总线；
- 槽位取料：优先总线，其次其它槽的 `served`（`TakeStock`/`GiveBack`/`TransferToSlots`）；
- 产出的 `products/produced` 留在槽位组件里，由 `ConsumeFromStock` 之类统一取。

### 4.3 生产推进

默认 `drive=vanilla`：MOD 只做物流，配方推进完全交给原版 `FactorySystem.GameTick` 的装配体循环（单写入者），避免重复推进。`drive=mod` 仅为调试开关。

### 4.4 分拣器投料（insertfix）

原版投料只看 `entityPool[e].assemblerId` 的组件；枢纽的接口位 `recipeId=0`，所以原版会拒收。`InsertFixPatch`：

1. `GameTickInserters` 前把 `entityNeeds[枢纽实体]` 重绑为「8 槽 + 接口位」的并集清单（`HubRegistry.BindEntityNeedsAll`）；
2. `InsertInto` 指向枢纽实体时直接入总线，返回成功。

### 4.5 配方复制/粘贴（`MHUB1:` 载荷）

用原版 `BuildingParameters.content`（string）承载 `MHUB1:r0,r1,…,r7`，全链路透传：Shift 复制建筑 → 建造预览/幽灵 → `PrebuildData.content` → 落地；蓝图保存/加载也带 `content`。

⚠️ 载荷**不能含 `\n`**：原版 marker 分支按 `content_splitter_0` 切分。

补丁点（`HubCopyPaste.cs`，共 7 组、8 个补丁点，独立 Harmony id `GUID + ".copypaste"`）：

| # | 目标 | 类型 | 作用 |
| --- | --- | --- | --- |
| P1 | `BuildingParameters.CopyFromFactoryObject` | postfix | 枢纽→导出 8 槽写载荷；非枢纽→**清掉旧载荷** |
| P2 | `BuildingParameters.PasteToFactoryObject` | prefix | 载荷+目标非枢纽→静默拒绝；枢纽→`ApplyRecipesExact` |
| P3 | `ApplyPrebuildParametersToEntity` | prefix | 记录 pending（幽灵落地的 content） |
| P4 | `PlanetFactory.AddEntityDataWithComponents` | postfix | 实体落成后消费 pending |
| P5 | `CopiedTipText` / `PastedTipText` | postfix | 只在「真的复制/粘贴了枢纽」时出文案 |
| P6 | `PlayerAction_Build.Close` ×2 | postfix | 清掉模板里残留的载荷（修「手拿枢纽默认带配方」） |
| P7 | `BuildingParameters.SetEmpty` | postfix | `SetEmpty` 不清 `content`（原版 bug），这里强制清 |

关键语义：`ApplyRecipesExact` 逐槽「有存货先 `TakeBackItems_Assembler` 退款 → `SetSlotRecipe`」，**精确覆盖**（源 0 清目标槽）；未解锁配方跳过并记日志。

### 4.6 存档持久化（`MHUBTRL1` trailer）

原版存档只保存实体自己那个组件，枢纽的 8 槽/总线不在原版结构里。做法：

- 存档尾追加 `[json UTF-8][int32 jsonLen][8 字节 magic "MHUBTRL1"]`；
- 改写文件头 `offset 6` 的 Int64 总长度，使原版 `LoadCurrentGame` 的长度校验仍通过；
- 载入：`LoadCurrentGame` prefix 读 trailer，每个 `PlanetFactory.Import` 后按 `seed<galaxySeed>-planet<index>` 套回对应星球；
- 读取**必须倒序扫描文件尾 4MB** 找 magic，并校验长度自洽（其它 MOD 也可能在存档尾追加自己的块，不能只看最后 12 字节）；
- 追加是事务性的：进入时要求头部长度 == 文件长度，追加后重验 magic/长度/头部，失败则截断回滚；
- 发布版**不再生成插件目录下的任何文件**（旧 `save\molecularhub.json` 已删除，可直接删）。

### 4.7 文案、本地化与 tooltip

- 所有文案集中在 `HubText.cs`（`key → 中文/英文`），按当前语言选择，非中文一律回退英文；
- `molecularHub.json` 已不存在：插件目录不再有 save 子目录；
- 建筑 tooltip 的数值表由 `ItemProto.DescFields` 驱动：`OnLoadingFinished` 里把枢纽的 `DescFields` 设为 `[23,22,11,12]`（耐久/速度/工作功率/待机功率）；
- 速度行显示 `1x8`：`HubText` 里对 `ItemProto.GetPropValue` 做 postfix，`DescFields[index] == 22` 时输出 `1x8`（纯显示，不改生产数值）。

### 4.8 分拣器产物快速筛选（问题 6）

原版 `UIInserterBuildTip` 只在建造预览期出现，且只从 `assemblerPool[id].recipeExecuteData.products` 取列表；枢纽接口位 `recipeId=0` 所以原本不显示。`InserterBuildTipPatch` 对 `SetOutputEntity` 做 postfix：

- 目标实体若是枢纽 → 用枢纽「8 槽产物并集」重填 `filterItems`（保留 0 号哨兵），复刻渲染尾巴；
- 列表相同则早退；重建时优先保住玩家当前选择（`selectedFilter` 仍有效则保留），修「选择框总被重置回第一项」。

---

## 5. Harmony 补丁清单（发布版）

| 文件 | 目标（简） | 作用 |
| --- | --- | --- |
| `Patches.cs` | `UIGame._OnUpdate` 等 | 时钟/窗口 tick、sign 压制、视觉归一 |
| `Patches.cs` | `PlanetFactory.AddEntityDataWithComponents` / `RemoveEntityWithComponents` | 枢纽组件落地/拆除生命周期 |
| `Patches.cs` | `UIAssemblerWindow` 系列 | 禁止原版制造台窗口挂到枢纽；右键打开枢纽窗口 |
| `Patches.cs` | `ItemProto` tooltip 相关 | 见 4.7 |
| `Patches.cs` | `GameSave.SaveCurrentGame` / `LoadCurrentGame` | 存档 trailer 钩子 |
| `Patches.cs` | `EntitySignRenderer` / `FactorySystem` 电力等 | sign/功耗稳定 |
| `InsertFixPatch.cs` | `FactorySystem.GameTickInserters` / `PlanetFactory.InsertInto` | 分拣器投料 |
| `HubCopyPaste.cs` | 见 4.5 | 配方复制/粘贴 |
| `InserterBuildTipPatch.cs` | `UIInserterBuildTip.SetOutputEntity` | 快速筛选 |
| `CompatProbe.cs` | `ProtoSet<T>.Select` | 停用 CommonAPI 1.6.7 在 29151 上必崩的后缀（兼容修复，发布版保留） |

补丁安装原则：能用 `[HarmonyPatch]` 的走 assembly 级 `PatchAll`；复制/粘贴与 UI 补丁组用**独立 Harmony id + 每点独立 try/catch**，某个目标签名漂移只让该链路降级为原版，不至于整个 MOD 不加载。

---

## 6. hot-tune.txt（`<插件目录>\hot-tune.txt`，按需创建）

| 键 | 默认 | 说明 |
| --- | --- | --- |
| `debug` | 0 | 1 = 打开全部调试日志（发布版默认只输出 ≤5 行/会话） |
| `copypaste` | 1 | 0 = 本次会话不装复制/粘贴补丁（改完要重启） |
| `insertfix` | 1 | 0 = 分拣器投料回退原版行为 |
| `drive` | vanilla | `mod` = 由 MOD 自己推进配方（仅调试） |
| `slotSpeed` | 10000 | 每槽推进速度（10000 = 1×） |
| `busCap` / `tickEnabled` 等 | 见 `hot-tune.example.txt` | 见文件内注释 |

完整键表以 `DSP-MolecularHub\assets\hot-tune.example.txt` 为准。

---

## 7. 已修问题索引（踩过的坑）

| 现象 | 根因 | 修法 |
| --- | --- | --- |
| 分拣器不往枢纽投料 | 原版只看接口位组件，`recipeId=0` 拒收 | `InsertFixPatch` 短路 + `entityNeeds` 重绑 |
| 枢纽动画 8~9× / 标志闪烁 | 同实体 9 个组件互相覆盖 anim/needs | 渲染前 `NormalizeVisuals` + sign 压制 |
| 生产统计把产物记到「分拣器×6」 | 旧版遗留孤儿装配组件 | `CleanupOrphanAssemblers` 清理 |
| 复制/粘贴无效果 | 0.10.35 上 CommonAPI `PlanetExtensionSystem` 初始化失败，`ICopyPasteSettings` 不通 | 改用 `BuildingParameters.content` 载荷 |
| 粘贴后手拿枢纽默认带配方 | `SetEmpty` 不清 `content`（原版 bug） | P6/P7 清模板载荷 |
| 粘空地/别家建筑也弹「已粘贴」 | 提示只看剪贴板不看目标 | P2 静默拒绝 + P5 用 `lastPasteHitHub` |
| 拆枢纽后新枢纽继承配方/材料 | 拆除补丁参数签名错→组件泄漏；实体 id 回收后被 `ReuseExistingSlots` 收养 | 修 prefix 参数、只收养空组件、拆除时删全部组件并清 `assemblerId` |
| 蓝图第 3 台枢纽分拣器不抓料 | 接口位组件不是最大 id / `assemblerId` 指向槽位 | `Init` 顺序 + `InterfaceSlotId` 扫描 + 无条件回填 |
| 复制粘贴后分拣器显示枢纽配方标识、点开是枢纽窗口 | 注册表缓存绑定到被回收的 entity id（脏 IsHubEntity） | 缓存 `IsAlive` 校验 + `CleanupDanglingComponents` |
| 物品 tooltip 没有数值行 | `DescFields` 为空 | `OnLoadingFinished` 设 `DescFields` |
| 存档里配方丢失（只拷 `.dsv`） | 配置原先在插件目录 JSON | trailer 写进 `.dsv` |
| 其它 MOD 存档尾追加后我们的配置丢失 | 读 trailer 只看最后 12 字节 | 文件尾 4MB 倒序扫描 + 长度自洽 |
| 建分拣器时看不到产物筛选 | 原版只读接口位 `recipeId` 的产物 | `InserterBuildTipPatch` 填 8 槽并集 |
| 筛选项无法选择/被重置 | postfix 每帧重建列表并清零选择 | 列表幂等早退 + 保住 `selectedFilter` |

---

## 8. 测试

- **载荷编解码单测**：`tests\v0.1.9-payload-test.cs`（独立 net10 控制台工程编译运行），38/38；
- **trailer 扫描单测**：`tests\v0.1.9-r7-trailer-scan-test.cs`，11/11（帧+外来帧、垃圾尾、重复追加、假魔数/非 JSON 拒绝、不完整存档拒绝、追加后头部自洽等）；
- 构建：0 警告 0 错误，`-t:Rebuild` 两次同 sha256；
- 实机：人类按每轮清单验证（v0.1.8 正式版、0.1.9 r2/r3/r4/r4b/r5/r6/r7 各轮），问题记录见 CHANGELOG。

跑单测（临时工程）：

```powershell
# 把 tests\*.cs 复制进一个 net10.0 控制台工程，然后
& "$env:DOTNET_ROOT\dotnet.exe" run -c Release --project <临时工程>\test.csproj
```

---

## 9. 发布流程

### 9.1 R2ModMan 包（`dist\DSP-MolecularHub-<ver>.zip`）

1. `dotnet build -c Release`（见 §2.1）；
2. DLL 覆盖到 `dist\stage\BepInEx\plugins\DSP-MolecularHub\DSP-MolecularHub.dll`；
3. 同步 `dist\stage\` 下的 `README.md / CHANGELOG.md / manifest.json / icon.png / hot-tune.example.txt`；
4. `Compress-Archive -Path dist\stage\* -DestinationPath dist\DSP-MolecularHub-0.1.9.zip -Force`；
5. 校验 zip 内 DLL 与构建产物同 sha256、7 个条目齐全；
6. `manifest.json` 的 `name` 只能含 `a-z A-Z 0-9 _`（**不能有连字符**，如 `DSP_MolecularHub`）；`version_number` 必须是 `x.y.z`；`website_url` 可为空；`description` 有 2556 字符硬上限，改前先数。

### 9.2 GitHub 源码包（`dist\DSP-MolecularHub-0.1.9-source.zip`）

仓库根 = 源码目录内容（`DSP-MolecularHub.csproj / *.cs / UI\ / assets\ / tests\ / README.md / CHANGELOG.md / DSP-MolecularHub-开发日志.md`），不含 `bin/obj`、`.vs`、`dist`。

### 9.3 BUILD-INFO

`dist\BUILD-INFO.txt` 记录本轮 DLL/zip 的 sha256、大小、BuildStamp、manifest 字符数、版本要点与升级注意事项。

---

## 10. 已知限制

- 8 槽产物并集最多 6 种（`MaxNeedsPerSlot = 6`）：一台枢纽若 8 槽产出超过 6 种不同物品，第 7 种之后的产物**抓不出来**（原版驱动上限，会记日志）；
- 已损坏的枢纽（旧版本 bug 留下的脏组件）不会自愈，需要拆掉重建；
- 复制粘贴的目标必须是「无载荷/同载荷语义」的枢纽；把枢纽载荷粘到普通制造台会被静默忽略（设计如此）；
- 与其它修改存档尾部的 MOD 共存时，依赖对方「追加后修正文件头长度」；若对方不修，原版读档会报 incomplete save（这不是本 MOD 能单方面规避的）；
- Nebula 联机未测试。

---

## 11. 版本历史（摘要，详见 CHANGELOG.md）

| 版本 | 要点 |
| --- | --- |
| 0.1.0 – 0.1.3 | 8 槽本体、注册、科技、基础 UI、配方等级跟随黑台 |
| 0.1.4 – 0.1.6 | 分拣器投料、电力/视觉归一、窗口与日志治理 |
| 0.1.7 | 游戏兼容修复（CommonAPI Select NRE） |
| 0.1.8 | 发布版日志静默、孤儿组件清理、正式交付 |
| 0.1.9-r2 | 复制/粘贴、退款、按目标类型静默拒绝、蓝图/剪贴板链路 |
| 0.1.9-r3 | 拆建继承、蓝图第 3 台、分拣器误判为枢纽、快速筛选选择被重置 |
| 0.1.9-r4 / r4b | 中英文案重写、tooltip 数值行与 `1x8`、R2 打包格式 |
| 0.1.9-r5 / r6 | 配置写进 `.dsv` trailer；不再生成插件目录 JSON |
| 0.1.9-r7 | trailer 倒序扫描（与其它 MOD 尾部块共存）；越界审计（`entityId+1` 类问题不存在） |
| **0.1.9-release** | 关闭全部调试钩子（selftest 自动开窗、DiagProbe 采样），发布定稿 |

---

## 12. 2026-12-29 标签页合并与科技坐标同步（WP3/WP4）

- **取消独立页签**：移除 `Plugin.RegisterHubTab()` 及 `HubConst.TabId` / `TabIconId` / `RuntimeTab` 自定义 `TabSlot` 定义，插件入口不再注册分页，全仓 `Mod.RegisterTab=0`。
- **物品/配方落格**：物品 6007、配方 163 并入原版建筑页 `TabSlot.Vanilla(2)` 第 4 行第 10 格，`GridIndex=2410`（`2×1000 + 4×100 + 10`）；配方继续以 `r.GridIndex = hubItem.GridIndex` 与物品同格。
- **科技 1993 坐标**：`HubConst.TechPosition` 由 `(72f, -4f)` 改为 `(125f, -4f)`。
- **校验脚本同步**：`tools/verify-migration.ps1` 删除 `Mod.RegisterTab(...)` 源码断言与 `DSPCore.ModExtensions::RegisterTab` IL 元数据检查，新增 `TabSlot.Vanilla(2), 4, 10` 与 `r.GridIndex = hubItem.GridIndex` 两条 `Plugin.cs` 断言。
- **验证结论**：Release 构建 0 Error / 0 Warning；`HubStateCodec.Tests` 100/100 PASS。本批次未改物品/配方/科技 ID、槽位与存档格式。

---

## 13. 2026-12-31 图标重制、白糖无限提速科技与机械黎明联动

### 13.1 图标重制与挂载方式
- **物品/配方图标** `Resources/molecularhub-item.png`（80×80 RGBA 透明底）与封面 `icon.png`（256×256 RGBA）：直接基于原版重组制造台 `tools/icons/assembler-4.png`（64×64 RGBA）保持原轮廓与透明通道，通过 HSV/明度平滑掩码调色为深墨青钢体 + 拉丝暗金边饰 + 柔和青绿光束，并使用预乘 Alpha Lanczos 重采样消除边缘白/黑晕。
- **科技图标**：`Resources/molecularhub-tech.png`（1993）与 `Resources/molecularhub-speed-tech.png`（3993）改为与原版科技树风格一致的 80×80 RGBA 纯白透明底剪影（`RGB=(255,255,255)` + 8× 超采样抗锯齿 Alpha；1993 为八节点轨道环 + 八边形三原子分子核心，3993 为同源分子核心 + 双向上加速箭头）。旧 Seedream 5.5 1K 原图仅保留于 `assets/seedream-raw/` 备查。
- **DSPCore 0.3.0 公开 API 约束**：当前 `refs/DSPCore.dll`（SHA256 `6C438A30...CF906E`）的 `ItemProtoBuilder/RecipeProtoBuilder/TechProtoBuilder.IconFromEmbedded` 均为 `internal`。因此改为将三张 PNG 以 `EmbeddedResource` 编入 DLL，启动时经 `ExtractEmbeddedIconIfMissing`（逐字节比对覆盖更新）同步至插件目录 `Resources\`，再用公开 API `Mod.Resources.MountIconDirectory(iconDir, "molecularhub/")` 挂载并绑定为 `molecularhub/*`；`OnLoadingFinished` 仅在存在 `Resources/molecularhub-hub.png` 磁盘覆写文件时调用旧 `HubIcon.Apply`。

### 13.2 无限提速科技「分子装配加速」（`ID=3993`）
- **常量/稳定键**（`Common/HubConst.cs`）：`StableSpeedTechKey = "molecular-hub-speed-tech"`、`SpeedTechId = 3993`、`SpeedTechMaxLevel = 10000`、`SpeedTechLevelCoef1 = 14400000`、`SpeedTechMatrixPoints = 2`、`SpeedTechPosition = (9f, -55f)`（`TechPage.Upgrade`，紧邻原版研究速度 `3901–3904` 的 `Y=-51` 行）；`PreTechsImplicit = [RuntimeTechId, 1508]`。
- **曲线公式**（`Core/HubPureMath.cs`）：`GetHashNeeded(level) = 0 + level × 14400000`，白糖 = `hash × 2 ÷ 3600`（Lv.1 = 14.4M hash / 8,000 白糖，Lv.2 = 28.8M / 16,000）；每完成 1 级加算 `+10000`（`+1×`），`ComputeBaseSlotSpeedInt(n) = 10000 × (1 + n)`。
- **运行时同步**（`Core/HubFeeder.cs`、`Core/HubComponent.cs`、`Core/GridAllocator.cs`）：`ApplyQualitySpeedBonus()` 不再因缺少 `DSPQualitySystem` 早退；记录 `lastAppliedSpeedTechLevels`，科技等级变化时立即刷新全部 8 槽并同步写入 `slot.speed` 与 `slot.speedOverride`（若装有 QS 则继续叠乘品质倍率）；新建/重置槽位默认读取 `CurrentBaseSlotSpeedInt()`。
- **显示与本地化**（`Common/HubText.cs`）：`ItemProto.GetPropValue` 动态返回 `(1 + completed) + "x8"`；新增 `TechProto.UnlockFunctionText` 后置补丁显示双语 `+1× 分子装配枢纽槽位制造速度`。

### 13.3 机械黎明 MOD 联动（`org.xcm.dsp.mechdawn`）
- **检测方式**：`HubConst.IsMechanicalDawnLoaded()` 读取 `Chainloader.PluginInfos`（不新增 `[BepInDependency]`，维持 `verify-migration.ps1` 的单硬依赖 `org.dspmodding.dspcore` 契约）。
- **覆写目标**：检测到机械黎明时，将科技 `1993` 设为 `Items=[RuntimeItemId]`、`ItemPoints=[1]`、`HashNeeded=3600L`、`IsLabTech=false`（仅手动研究）、`PropertyOverrideItems=[RuntimeItemId]`、`PropertyItemCounts=[1]`，并同步重建 `itemArray` / `PropertyOverrideItemArray`。
- **覆盖优先级**：在 `RegisterContent`、`OnLoadingFinished`、`Patches.TechProto_Preload_Postfix`（`Priority.Last`，确保晚于机械黎明的 `TechProto.Preload` Prefix）以及 `OnDspCoreUpdate` 首次 `GameMain.history != null` 时（若未解锁且 `hashUploaded==0` 则同步 `techStates[id].hashNeeded = 3600L`）四处一致兜底。

### 13.4 验证与部署状态
- Release 构建：`0` 警告 / `0` 错误；产物 `bin/Release/DSP-MolecularHub.dll`（`282,624 B`，SHA256 `E7328339D3AB28C852AB4D0178C49A3CF963A53ECD96CB6A96C4876DDE3654F9`）。
- 离线校验：`tools/verify-migration.ps1` **81 项 PASS**；`HubStateCodec.Tests` **112 项 PASS**（新增 `PureMathSpeedTechCurves` 12 条断言）。
- 部署与实机：已复制 DLL、`icon.png`、`Resources/*.png` 至游戏 `BepInEx\plugins\DSP-MolecularHub\`，并在 `TESTMD` 实机验证加载与槽位控制台 UI（`verify_md_5.png`）通过，`0` 运行期异常。

### 13.5 2026-12-31 UI 实际生产速度与 `DSPQualitySystem` 共存修复
- **实际速率显示修复**（`UI/HubUiModels.cs`、`UI/HubWindow.cs`、`UI/HubSlotsView.cs`）：新增 `HubSlotRateMath`，取代原先基于 `Time.realtimeSinceStartup` 2s 墙钟窗口与整数 `CycleCount` 差值的估算方法，确保原料充足时 UI 实际生产速度与配方速度精确一致。
- **`DSPQualitySystem` 建筑品质增速修复**（`Core/HubFeeder.cs`）：
  1. `QsValueOf` 由单类型 `PropertyInfo` 缓存改为 `Dictionary<Type, PropertyInfo> qsValueProps`，修复在 `QualityFixedString` / `QualityFixedFloat` 上抛 `TargetException` 的问题；
  2. `ApplyQualitySpeedBonus` 新增 `SyncSlotSpeedOverride`，在更新 `slot.speed` 后同步更新 `slot.speedOverride` 与 `extraSpeed`，同时保留 `3993` 提速科技的基准倍率缩放。

---

## 14. 2026-12-31 建造栏落格修复与开发期能力清理

### 14.1 现象与根因
- **现象**：枢纽没有出现在建造菜单「戴森球」分类（分类 8）第 1 排第 10 格（`BuildIndex=810`），建造栏里任何位置都找不到它。
- **实机取证**：`UIBuildMenu.StaticLoad` 执行时物品 `6007` 的 `BuildIndex` 仍为 `0`、名称为 `Unknown Item`，`protos[8,10]` 为空；等 DSPCore 数据落库后 `BuildIndex` 才变成 `810`，但 `protos` 的投射时机已经过去。
- **根因**：原版 `UIBuildMenu.StaticLoad()` 只执行一次且早于 DSPCore 应用本物品数据；只在 `Configure` 里写 `item.BuildIndex = 810` 不会触发建造栏重新投射。

### 14.2 修法（DSPCore 0.3.0 建造栏绑定）
- `Common/HubConst.cs` 新增 `BuildBarCategory = 8`、`BuildBarRow = 1`、`BuildBarIndex = 10`；`BuildIndex` 改为 `8*100+10=810`，保留作兼容兜底（其它 MOD 按它扫描占用）。
- `Plugin.cs` 构建器链新增 `.BuildBar(HubConst.BuildBarCategory, HubConst.BuildBarRow, HubConst.BuildBarIndex, BuildBarConflictPolicy.KeepExisting)`；`Configure` 里的 `item.BuildIndex` 保留。
- 选 `KeepExisting`：不抢占其它作者已声明的槽位；若该格被他人占用，DSPCore 会记 `buildbar.bind.failed`，需要硬占时改 `ReplaceExisting`。

### 14.3 开发期能力清理（Release 不再编译）
- `Common/ModConfig.cs`：`SelfTest` / `ProbeAnim` / `ProbeIns` / `ProbeStats` 四个隐藏诊断开关及其绑定、`Describe()` 里的 `selftest` 字段用 `#if DEBUG` 包裹；Diagnostics 段仅保留 `debug`，玩家可见名改为「调试日志」，说明改为只开详细日志。
- `Common/HotTune.cs`：`SelfTest` / `ProbeAnim` / `ProbeIns` / `ProbeStats` 属性 `#if DEBUG`。
- `Common/DiagProbe.cs`：整文件 `#if DEBUG`。
- `Common/HubDebug.cs`：`hub-debug.json` 快照相关常量与方法 `#if DEBUG`；Release 仅保留 `AppendIntArray` 等字符串辅助。
- `Patches/Patches.cs`：`DiagProbe.Tick()` / `HubDebug.Drive()` / `HubSelfTest.Tick()` 调用处 `#if DEBUG`。
- `Patches/StorageWindowGuardPatch.cs`：仓库格子拦截的 `debug=1` 放行改为 `#if DEBUG`（Release 下一律拦截）。

### 14.4 验证与产物
- Release 构建：`0` 警告 / `0` 错误；产物 `bin/Release/DSP-MolecularHub.dll`（`244,736 B`，SHA256 `F755845C44361C2F631240A633B72ACB344861BF72FB5215ED72DC84D4A02035`）。**本节取代 §13.4 中当批产物的哈希记录。**
- 离线校验：`tools/verify-migration.ps1 -GameDir <本机游戏目录>` **81 项 PASS**（含 112 项离线编解码）；注意脚本默认 `-GameDir` 为另一台机器的 `C:\Games\...`，本机需显式传参。
- 实机：DSPCore 日志两次出现 `Applied build bar slot category 8, row 1, index 10 -> item 6007.`；`UIBuildMenu.protos[8,10]` 为物品 6007（第 9 格为机械黎明 2706）。取证用临时探针验证后已删除，未随包发布。
- 成品 DLL 字符串检查：不含 `bbprobe` / `hub-debug.json` / `selftest` / `probe*` / `IcarusInject` / `HubSelfTest` / `DiagProbe`。
- 打包：Thunderstore 包 `DSP_MolecularHub-0.3.0-r2modman.zip`（211,600 B，sha256 `b443eacc…`，条目全为正斜杠，manifest 描述 211 字符，图标 256×256）。

## 15. DSPCore 双版本兼容（2027-01-01，临时）

- **背景与策略**：R2 现存 `DSPModding-DSPCore-0.3.0`（2026-12-23，Size `1,756,160 B`，`AssemblyVersion=0.0.0.0`，SHA256 `BB60A6F6EB24083CFBE13B55060B4C161286BC5B99F504D5685D67F9ECB394CB`）与本地新版 `DSPCore 0.3.0+27ea419`（Size `1,835,520 B`，`AssemblyVersion=0.3.0.0`，SHA256 `6C438A3042DDC9305547763DA9E377075DAE1778BCDDBA18CB132896E8CF906E`）存在 API/二进制差异；按 R2 参考库编译可自动消除 `DSPCore.UiWindow::_OnClose` 直接引用，并对签名变更的 `CreateRecipe` 做缓存反射桥接，使同一份 DLL 同时运行于两版 DSPCore。
- **改动清单（临时，后期可回滚）**：
  1. `refs\DSPCore.dll` & `refs\DSPCore.xml`：原新版文件备份至 `refs\_backup_0.3.0_dev\`（SHA256 `6C438A30…CF906E`），替换为 R2 版（`BB60A6F6…394CB`）。
  2. 新建 `Common\DspCoreCompat.cs`（`DSPMolecularHub.DspCoreCompat`）：`Lazy<RecipeBinding>` 缓存反射桥接 `CreateRecipe(ProtoPhaseContext, ProtoStableId, ERecipeType, double, ItemAmount[], ItemAmount[])`，新版 5 参分支先调用 `op_Implicit(ERecipeType)` 转 `DSPCore.RecipeType` 再 Invoke；R2 4 参分支按 `(id, inputs, outputs, recipeType)` 调用并补 `.TimeSpend(Math.Max(1, (int)Math.Round(seconds * 60.0)))`；`ExceptionDispatchInfo` 解包 `TargetInvocationException`。
  3. `Plugin.cs`（3 处）：
     - `.Grid(TabSlot.Vanilla(2), 4, 10)` → `.Grid(new TabSlot(2), 4, 10)`（两版均公开）；
     - `ctx.CreateRecipe(...)` → `DspCoreCompat.CreateRecipe(ctx, ...)`；
     - `ctx.TryGetItem(HubConst.RuntimeItemId, out hubItem)` → `hubItem = LDB.items != null ? LDB.items.Select(HubConst.RuntimeItemId) : null;`（位于 `DataPostLoad`，`LDB.items` 已就绪）。
  4. `UI\HubWindow.cs:476`：`protected override void _OnClose()` → `public override void _OnClose()`。
     - **原因说明**：GameLibs 引用程序集把 `ManualBehaviour._OnClose()` 公开化为 `public`；新版 `DSPCore.UiWindow` 自行以 `protected` 重写了 `_OnClose()`，掩盖了差异；R2 版 `UiWindow` 未重写，故直接继承 `public` 基方法引发 `CS0507`。同文件 `_OnCreate`/`_OnOpen`/`_OnDestroy` 已全部为 `public override`，按 ECMA-335 / Mono 规则 `Public` 覆盖 `Family` 对两版运行时均合法，且 `base._OnClose()` 指向 `ManualBehaviour._OnClose()`，两版均无 `MissingMethodException`。
- **验证结果**：
  - 编译（便携 SDK，Release）：**0 编译错误 / 0 编译警告**；产出新 `obj\Release\DSP-MolecularHub.dll`（`247,296 B`，`2027-01-01 12:10:27`，SHA256 `7804244CD90A6C910A62971E7E8982BB3E81D62AAF0B2E15FF1CB61A07D56017`）。
  - 产物已同步：`obj\Release\DSP-MolecularHub.dll` 已成功复制到 `bin\Release\DSP-MolecularHub.dll`（`247,296 B`，SHA256 `7804244CD90A6C910A62971E7E8982BB3E81D62AAF0B2E15FF1CB61A07D56017`；`bin\Release\` 未拷入 `DSPCore.dll`）。构建期 `bin\Release\` 曾被空闲 DSH `pwsh.exe`（PID `21160`）短暂占用触发 `MSB3027`/`MSB3021`，解锁后已完成同步。
  - 双版本精确二进制 IL 审计（`obj\Release\DSP-MolecularHub.dll`，校验类型 + 可见性 + static/instance + 泛型参数数 + 形参数量）：
    - vs R2 (`0.0.0.0`)：`types=33 | missTypes=0 | missMethods=0 | missFields=0`
    - vs New (`0.3.0.0`)：`types=33 | missTypes=0 | missMethods=0 | missFields=0`
    - AssemblyRef 为 `DSPCore 0.0.0.0`。
- **`tools/verify-migration.ps1` 说明**：该脚本中 5 项硬编码断言（`0.3.0.0` / `6C438A30…` / `TabSlot.Vanilla` / `CreateRecipe` / `TryGetItem`）**故意保留未改**，待后期回滚到官方新版 DSPCore 后继续作为验收脚本复用。
- **后期回滚步骤**（等 R2 官方更新新版 DSPCore 后执行）：
  1. 将 `refs\_backup_0.3.0_dev\DSPCore.dll`（及 `DSPCore.xml`，若有）还原到 `refs\`；
  2. 删除 `Common\DspCoreCompat.cs`；
  3. 还原 `Plugin.cs` 3 处调用（`TabSlot.Vanilla(2)`、`ctx.CreateRecipe(...)`、`ctx.TryGetItem(...)`）；
  4. 将 `UI\HubWindow.cs:476` 改回 `protected override void _OnClose()`；
  5. 重新 Release 构建并执行 `tools/verify-migration.ps1 -GameDir <游戏目录>` 验收。
- **交叉引用**：三仓库完整施工与回滚主文档位于 `DSPMechanicalDawn/docs/机械黎明-DSPCore双版本兼容与原油单质铜修复-开发文档.md`。
