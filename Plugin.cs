using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using BepInEx;
using DSPCore;
using HarmonyLib;
using UnityEngine;

namespace DSPMolecularHub
{
	/// <summary>
	/// 分子装配枢纽入口（DSPCore 0.2.0 原生版）。
	/// 生命周期：DspCore.Bind → OptionsSection 配置 → Data/DataPostLoad 原型、模型、图标与本地化
	/// → DSPCore Patch 平台安装游戏钩子 → Lifecycle.OnUpdate/OnDestroyed。
	/// 枢纽的每实体状态由 HubComponent : CoreFactoryComponent 自动挂载、持久化与拆除。
	/// </summary>
	[BepInPlugin(HubConst.GUID, HubConst.NAME, HubConst.PluginVersion)]
	[BepInDependency(DSPCorePlugin.PluginGuid)]
	public class Plugin : BaseUnityPlugin
	{
		internal static HubLog Log = new HubLog();

		internal static ModContext Mod;

		internal static Harmony Harmony;

		private static bool modelReady;

		private static ItemProto hubItem;

		private bool recipeTierRechecked;

		private bool recipeTierAlignedInGame;

		private bool mechDawnTechSynced;

		private string _lastTintedFields = "";

		public static string PluginDir
		{
			get
			{
				try
				{
					return Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location);
				}
				catch
				{
					return ".";
				}
			}
		}

		private void Awake()
		{
			HubLog.Raw = Logger;
			Log.LogMessage(string.Format("{0} {1} loading on DSPCore {2}...", HubConst.NAME, HubConst.VERSION, DspCore.Version));
			try
			{
				string location = Assembly.GetExecutingAssembly().Location;
				string fileTime = "unknown";
				try
				{
					fileTime = File.GetLastWriteTime(location).ToString("yyyy-MM-dd HH:mm:ss");
				}
				catch
				{
				}
				Log.LogMessage(string.Format("构建指纹 build={0} | 文件时间={1} | 路径={2} | 请求 ID：物品 {3} / 模型 {4} / 配方 {5} / 科技 {6}",
					HubConst.BuildStamp, fileTime, location, HubConst.ItemId, HubConst.ModelId, HubConst.RecipeId, HubConst.TechId));

				// 所有注册都挂在同一个 DSPCore ModContext 上，不再有 CommonAPI StartModLoad 作用域。
				Mod = DspCore.Bind(this);
				Mod.SetDisplayName("molecularHubName");
				HubText.Register(Mod);
				ModConfig.Init(Mod);

				// 图标目录：先把内嵌 Seedream 5.5 图标同步到插件目录下的 Resources\，再由 DSPCore 公开 API 挂载。
				try
				{
					string iconDir = Path.Combine(Mod.RootPath ?? PluginDir, "Resources");
					Directory.CreateDirectory(iconDir);
					ExtractEmbeddedIconIfMissing(HubConst.EmbeddedItemIcon, Path.Combine(iconDir, "molecularhub-item.png"));
					ExtractEmbeddedIconIfMissing(HubConst.EmbeddedTechIcon, Path.Combine(iconDir, "molecularhub-tech.png"));
					ExtractEmbeddedIconIfMissing(HubConst.EmbeddedSpeedTechIcon, Path.Combine(iconDir, "molecularhub-speed-tech.png"));
					Mod.Resources.MountIconDirectory(iconDir, "molecularhub/");
					Log.LogDebug("[icon] 已挂载虚拟图标目录 Resources -> molecularhub/");
				}
				catch (Exception exIcon)
				{
					Log.LogWarning("[icon] 挂载自定义图标目录失败（回退原版 Mk.IV 图标）：" + exIcon.Message);
				}

				// 原型：DSPCore Data/DataPostLoad 批量管线（稳定 ID + 模型/预制体深克隆 + 构建器）。
				Mod.Data(RegisterContent, o => o.Purpose = "MolecularHub 物品/模型/配方/科技");
				Mod.DataPostLoad(OnLoadingFinished, o => o.Purpose = "MolecularHub prefab 对齐/染色/图标");
				// 实体组件：按稳定物品键延迟解析运行期 ID；DSPCore 在实体创建/移除/存档时自动驱动 HubComponent。
				Mod.RegisterComponentForItem<HubComponent>(HubConst.ComponentKey, HubConst.StableItemKey);

				// 游戏级 Harmony 钩子统一经 DSPCore 条件补丁平台登记；安装顺序沿用旧版。
				Mod.Patch(HubConst.GUID + ".game-hooks", InstallGameHooks,
					p => p.Description = "MolecularHub 游戏运行时钩子（UI 接管/驱动/分拣器/仓库守护/配方显示）");

				// 每帧轮询与退出清理改由 DSPCore.Lifecycle 托管，不再由 BaseUnityPlugin.Update 驱动。
				Lifecycle.OnUpdate(OnDspCoreUpdate);
				Lifecycle.OnDestroyed(OnDspCoreDestroyed);
				Lifecycle.OnBeforeLoad(OnBeforeLoad);
				Lifecycle.OnAfterLoad(OnAfterLoad);
				Lifecycle.OnNewGame(OnNewGame);

				Log.LogDebug(string.Format("{0} {1} loaded on DSPCore {2} (mod={3}, root={4}).", HubConst.NAME, HubConst.VERSION, DspCore.Version, Mod.Guid, Mod.RootPath));
			}
			catch (Exception ex)
			{
				Log.LogError("初始化失败（DSPCore " + DspCore.Version + "）：" + ex);
			}
		}

		private static void InstallGameHooks()
		{
			Harmony = new Harmony(HubConst.GUID);
			Harmony.PatchAll(typeof(Plugin).Assembly);
			try
			{
				int patchedCount = 0;
				foreach (MethodBase method in Harmony.GetPatchedMethods())
				{
					patchedCount++;
				}
				Log.LogDebug($"[DRIVE] Harmony 补丁已应用 {patchedCount} 个方法。");
			}
			catch (Exception ex)
			{
				Log.LogWarning("[DRIVE] 统计 Harmony 补丁数失败：" + ex.Message);
			}
			// 复制/粘贴的业务载荷与 Tip 仍按旧顺序紧随主补丁之后安装；文字补丁只装 GetPropValue，不装 Translate。
			HubCopyPaste.Install(Mod);
			HubText.Install();
			InserterBuildTipPatch.Install();
#if DEBUG
			// H-H3：Icarus 注入为开发期能力，且必须在主 Harmony 创建之后安装（统一单 Harmony 实例）。
			IcarusInject.Install();
#endif
			Canvas.willRenderCanvases += Patches.ForceHubSignStableRender;
		}

		private void OnDspCoreUpdate()
		{
			try
			{
				Patches.ForceHubSignStable();
				if (hubItem != null && !recipeTierRechecked && GameMain.history != null)
				{
					recipeTierRechecked = true;
					try
					{
						AlignRecipeTypeWithBlackMachine();
					}
					catch (Exception ex)
					{
						Log.LogWarning("运行时对齐配方等级失败（不影响生产）：" + ex.Message);
					}
				}
				if (!mechDawnTechSynced && GameMain.history != null && HubConst.IsMechanicalDawnLoaded())
				{
					mechDawnTechSynced = true;
					try
					{
						TechProto t = ((LDB.techs != null) ? LDB.techs.Select(HubConst.RuntimeTechId) : null);
						if (t != null)
						{
							EnforceMechanicalDawnTech1993(t);
						}
						if (GameMain.history.techStates != null && GameMain.history.techStates.TryGetValue(HubConst.RuntimeTechId, out TechState ts))
						{
							if (!ts.unlocked && ts.hashUploaded == 0L && ts.hashNeeded != HubConst.MechanicalDawnHashNeeded)
							{
								ts.hashNeeded = HubConst.MechanicalDawnHashNeeded;
								GameMain.history.techStates[HubConst.RuntimeTechId] = ts;
								Log.LogDebug($"[mechdawn] 已同步科技 {HubConst.RuntimeTechId} 运行期 hashNeeded={HubConst.MechanicalDawnHashNeeded}");
							}
						}
					}
					catch (Exception exMd)
					{
						Log.LogWarning("[mechdawn] 运行期同步科技 1993 失败：" + exMd.Message);
					}
				}
				if (hubItem != null && !recipeTierAlignedInGame && GameMain.mainPlayer != null)
				{
					recipeTierAlignedInGame = true;
					try
					{
						AlignRecipeTypeWithBlackMachine();
					}
					catch (Exception ex2)
					{
						Log.LogWarning("进游戏后对齐配方等级失败（不影响生产）：" + ex2.Message);
					}
				}
			}
			catch (Exception ex3)
			{
				Log.LogWarning("DSPCore Lifecycle.OnUpdate 异常：" + ex3.Message);
			}
		}

		private static void OnBeforeLoad(string saveName)
		{
			// DSPCore 将在读档后由组件自己的 Import 恢复；先清掉上一份世界的运行期镜像。
			HubCopyPaste.ClearPending(null);
			HubRegistry.ClearAll();
		}

		private static void OnAfterLoad()
		{
			Log.LogDebug("[save] DSPCore 组件读档完成：运行期枢纽 " + HubRegistry.All.Count + " 台。");
		}

		private static void OnNewGame()
		{
			HubCopyPaste.ClearPending(null);
			HubRegistry.ClearAll();
		}

		private static void OnDspCoreDestroyed()
		{
			try
			{
				Canvas.willRenderCanvases -= Patches.ForceHubSignStableRender;
				Patches.HookFastTransfer(false);
				ModConfig.Shutdown();
				HubCopyPaste.ClearPending(null);
				HubRegistry.ClearAll();
				Harmony?.UnpatchSelf();
			}
			catch (Exception ex)
			{
				Log.LogWarning("[destroy] 清理失败：" + ex.Message);
			}
		}

		/// <summary>DSPCore CoreDataPhase.Data：全部原型通过构建器创建/克隆并绑定稳定键。物品与配方并入原版建筑页 2 号页签（new TabSlot(2)）第 4 行第 10 格（GridIndex 2410）。</summary>
		private void RegisterContent(ProtoPhaseContext ctx)
		{
			Log.LogDebug("DSPCore 插件目录：" + Mod.RootPath);

			ItemProtoBuilder hubBuilder = ctx.CloneBuilding(
					new ProtoStableId(HubConst.StableItemKey, HubConst.ItemId),
					HubConst.VanillaMk4ItemId,
					modelIndex: HubConst.ModelId)
				.Name("molecularHubName")
				.Icon("molecularhub/molecularhub-item", HubConst.VanillaMk4Icon);
			hubBuilder
				.Description("molecularHubDesc")
				.StackSize(50)
				.Type(EItemType.Production)
				.Grid(new TabSlot(2), 4, 10)
				// 0.3.0 修复：原版 UIBuildMenu.StaticLoad 早于本物品数据落库（实测 StaticLoad 时 BuildIndex 还是 0），
				// 只写 item.BuildIndex 进不了 protos；必须用 DSPCore 建造栏绑定，由 DSPCore 在 StaticLoad 之后投射。
				.BuildBar(HubConst.BuildBarCategory, HubConst.BuildBarRow, HubConst.BuildBarIndex, BuildBarConflictPolicy.KeepExisting)
				.CargoColors(HubConst.TintTeal, HubConst.TintGold)
				.Configure(item =>
				{
					// 兼容兜底：其它 MOD（如机械黎明）按 LDB 的 BuildIndex 扫描占用；DSPCore 投射时会同步写回同一值。
					item.BuildIndex = HubConst.BuildIndex;
					item.BuildMode = 1;
					item.IsEntity = true;
					item.CanBuild = true;
					// 旧版是全新 ItemProto：不继承 Mk.IV 的等级、可增产标记或升级链。
					item.Grade = 0;
					item.Productive = false;
					item.Upgrades = Array.Empty<int>();
					item.DescFields = new int[4] { 23, 22, 11, 12 };
				})
				.ConfigurePrefab(prefab =>
				{
					// CloneBuilding 深克隆原版 Mk.IV 预制体；这里把实例布局替换为 60 格仓库 + 8 游离槽所需的 prefab 字段。
					WriteEnergy(prefab, "模型 " + HubConst.RuntimeModelId);
				});
			hubItem = hubBuilder.Proto;
			HubConst.RuntimeItemId = hubItem.ID;
			HubConst.RuntimeModelId = hubItem.ModelIndex;
			Log.LogDebug($"DSPCore 已登记枢纽物品：稳定键 {HubConst.StableItemKey} → 运行期 ID {hubItem.ID}，模型 {HubConst.RuntimeModelId}，请求模型 ID {HubConst.ModelId}");

			ItemAmount[] recipeInputs =
			{
				new ItemAmount(HubConst.BlueAssemblerId, 8),
				new ItemAmount(HubConst.QuantumChipId, 16),
				new ItemAmount(HubConst.WhiteClawId, 20)
			};
			ItemAmount[] recipeOutputs = { new ItemAmount(hubItem.ID, 1) };
			RecipeProtoBuilder recipeBuilder = DspCoreCompat.CreateRecipe(
					ctx,
					new ProtoStableId(HubConst.StableRecipeKey, HubConst.RecipeId),
					ERecipeType.Assemble,
					4.0,
					recipeInputs,
					recipeOutputs)
				.Name("molecularHubName")
				.Icon("molecularhub/molecularhub-item", HubConst.VanillaMk4Icon)
				.Handcraft(true)
				.Configure(r =>
				{
					r.Description = "molecularHubRecipeDesc";
					r.GridIndex = hubItem.GridIndex;
					r.Handcraft = true;
					// 旧 CommonAPI 新建的配方没有置 Explicit；保持其图标/提示走产物物品的原始行为。
					r.Explicit = false;
				});
			RecipeProto recipeProto = recipeBuilder.Proto;
			HubConst.RuntimeRecipeId = recipeProto.ID;
			Log.LogDebug($"DSPCore 已登记枢纽配方：稳定键 {HubConst.StableRecipeKey} → 运行期 ID {recipeProto.ID}（材料 {HubConst.BlueAssemblerId}×8 / {HubConst.QuantumChipId}×16 / {HubConst.WhiteClawId}×20 → 枢纽×1，{4.0} 秒）");

			bool mechDawn = HubConst.IsMechanicalDawnLoaded();
			ResearchCost techCost = mechDawn
				? ResearchCost.Hash(HubConst.MechanicalDawnHashNeeded, new[] { new ItemAmount(hubItem.ID, HubConst.MechanicalDawnItemPoints) })
				: ResearchCost.Hash(HubConst.HashNeeded, new[] { new ItemAmount(HubConst.UniverseMatrixId, HubConst.MatrixItemPoints) });
			TechProtoBuilder techBuilder = ctx.CreateTech(
					new ProtoStableId(HubConst.StableTechKey, HubConst.TechId),
					techCost)
				.Name("molecularHubName")
				.Page(TechPage.Technology)
				.Icon("molecularhub/molecularhub-tech", HubConst.VanillaMk4Icon)
				.Description("molecularHubTechDesc", "molecularHubTechConclusion")
				.PreTech(HubConst.TechPreTechId)
				.UnlockRecipe(recipeProto.ID)
				.Position(HubConst.TechPosition.x, HubConst.TechPosition.y)
				.LabTech(!mechDawn)
				.Configure(t =>
				{
					t.PreTechs = new[] { HubConst.TechPreTechId };
					t.PreTechsImplicit = Array.Empty<int>();
					if (mechDawn)
					{
						t.PropertyOverrideItems = new[] { hubItem.ID };
						t.PropertyItemCounts = new[] { 1 };
					}
				});
			TechProto techProto = techBuilder.Proto;
			HubConst.RuntimeTechId = techProto.ID;
			if (mechDawn)
			{
				Log.LogMessage($"[mechdawn] 检测到机械黎明 MOD：科技 {techProto.ID} 改为手动研究，材料 {hubItem.ID}×1，Hash={HubConst.MechanicalDawnHashNeeded}");
			}
			else
			{
				Log.LogDebug($"DSPCore 已登记枢纽科技：稳定键 {HubConst.StableTechKey} → 运行期 ID {techProto.ID}（前置 {HubConst.TechPreTechId}，矩阵 {HubConst.UniverseMatrixId}×{HubConst.MatrixItemPoints}，Hash {HubConst.HashNeeded}，解锁配方 {techProto.UnlockRecipes[0]}）");
			}

			TechProtoBuilder speedTechBuilder = ctx.CreateTech(
					new ProtoStableId(HubConst.StableSpeedTechKey, HubConst.SpeedTechId),
					ResearchCost.Hash(HubConst.SpeedTechLevelCoef1, new[] { new ItemAmount(HubConst.UniverseMatrixId, HubConst.SpeedTechMatrixPoints) }))
				.Name("molecularHubSpeedTechName")
				.Page(TechPage.Upgrade)
				.Icon("molecularhub/molecularhub-speed-tech", HubConst.VanillaMk4Icon)
				.Description("molecularHubSpeedTechDesc", "molecularHubSpeedTechConclusion")
				.LabTech(true)
				.Position(HubConst.SpeedTechPosition.x, HubConst.SpeedTechPosition.y)
				.Configure(t =>
				{
					t.Level = 1;
					t.MaxLevel = HubConst.SpeedTechMaxLevel;
					t.HashNeeded = 0L;
					t.LevelCoef1 = HubConst.SpeedTechLevelCoef1;
					t.LevelCoef2 = 0;
					t.PreTechs = Array.Empty<int>();
					t.PreTechsImplicit = new[] { techProto.ID, HubConst.UniverseMatrixTechId };
					t.Published = true;
					t.IsHiddenTech = false;
					t.IsObsolete = false;
				});
			TechProto speedTechProto = speedTechBuilder.Proto;
			HubConst.RuntimeSpeedTechId = speedTechProto.ID;
			Log.LogDebug($"DSPCore 已登记枢纽提速科技：稳定键 {HubConst.StableSpeedTechKey} → 运行期 ID {speedTechProto.ID}（Lv.1..{HubConst.SpeedTechMaxLevel}，Coef1={HubConst.SpeedTechLevelCoef1}，白糖×{HubConst.SpeedTechMatrixPoints}/hash，每级 +1× 槽速）");
		}

		internal static void EnforceMechanicalDawnTech1993(TechProto tech)
		{
			if (!HubConst.IsMechanicalDawnLoaded() || tech == null || tech.ID != HubConst.RuntimeTechId)
			{
				return;
			}
			int itemId = HubConst.RuntimeItemId;
			tech.Items = new[] { itemId };
			tech.ItemPoints = new[] { HubConst.MechanicalDawnItemPoints };
			tech.HashNeeded = HubConst.MechanicalDawnHashNeeded;
			tech.IsLabTech = false;
			tech.PropertyOverrideItems = new[] { itemId };
			tech.PropertyItemCounts = new[] { 1 };
			if (LDB.items != null)
			{
				ItemProto hub = LDB.items.Select(itemId);
				if (hub != null)
				{
					tech.itemArray = new[] { hub };
				}
			}
			tech.PropertyOverrideItemArray = new[] { new IDCNT(itemId, 1) };
		}

		private static void ExtractEmbeddedIconIfMissing(string resourceName, string targetPath)
		{
			Assembly asm = typeof(Plugin).Assembly;
			using (Stream stream = asm.GetManifestResourceStream(resourceName))
			{
				if (stream == null)
				{
					Log.LogWarning("[icon] 找不到内嵌资源：" + resourceName);
					return;
				}
				byte[] embedded;
				using (MemoryStream ms = new MemoryStream())
				{
					stream.CopyTo(ms);
					embedded = ms.ToArray();
				}
				if (File.Exists(targetPath))
				{
					byte[] existing = File.ReadAllBytes(targetPath);
					if (existing.Length == embedded.Length)
					{
						bool same = true;
						for (int i = 0; i < embedded.Length; i++)
						{
							if (existing[i] != embedded[i])
							{
								same = false;
								break;
							}
						}
						if (same)
						{
							return;
						}
					}
				}
				File.WriteAllBytes(targetPath, embedded);
			}
		}

		private static void EnforceSpeedTechFields()
		{
			if (LDB.techs == null)
			{
				return;
			}
			TechProto speedTech = LDB.techs.Select(HubConst.RuntimeSpeedTechId);
			if (speedTech == null)
			{
				return;
			}
			speedTech.Level = 1;
			speedTech.MaxLevel = HubConst.SpeedTechMaxLevel;
			speedTech.HashNeeded = 0L;
			speedTech.LevelCoef1 = HubConst.SpeedTechLevelCoef1;
			speedTech.LevelCoef2 = 0;
			speedTech.IsLabTech = true;
			speedTech.Published = true;
			speedTech.IsHiddenTech = false;
			speedTech.IsObsolete = false;
			if (speedTech.Items == null || speedTech.Items.Length != 1 || speedTech.Items[0] != HubConst.UniverseMatrixId)
			{
				speedTech.Items = new[] { HubConst.UniverseMatrixId };
			}
			if (speedTech.ItemPoints == null || speedTech.ItemPoints.Length != 1 || speedTech.ItemPoints[0] != HubConst.SpeedTechMatrixPoints)
			{
				speedTech.ItemPoints = new[] { HubConst.SpeedTechMatrixPoints };
			}
			speedTech.PreTechsImplicit = new[] { HubConst.RuntimeTechId, HubConst.UniverseMatrixTechId };
		}

		/// <summary>DSPCore CoreDataPhase.PostLoad：缓存/图标已重建完成后的收尾（对齐黑台配方等级、材质染色、自定义图标）。</summary>
		private void OnLoadingFinished(ProtoPhaseContext ctx)
		{
			if (modelReady)
			{
				return;
			}
			modelReady = true;
			if (hubItem == null)
			{
				hubItem = LDB.items != null ? LDB.items.Select(HubConst.RuntimeItemId) : null;
			}
			if (hubItem == null)
			{
				Log.LogError("枢纽物品在 DSPCore PostLoad 阶段不可解析，跳过运行时收尾（不写半残状态）。");
				return;
			}
			try
			{
				AttachComponentDesc(hubItem);
			}
			catch (Exception ex)
			{
				Log.LogWarning("复核枢纽 PrefabDesc 失败（不影响已由构建器写入的字段）：" + ex.Message);
			}
			try
			{
				ApplyDescFields();
			}
			catch (Exception ex2)
			{
				Log.LogWarning("设置物品属性表失败（不影响功能）：" + ex2.Message);
			}
			try
			{
				AlignRecipeTypeWithBlackMachine();
			}
			catch (Exception ex3)
			{
				Log.LogWarning("对齐黑台配方等级失败（不影响生产）：" + ex3.Message);
			}
			try
			{
				FinalizeHubModel();
			}
			catch (Exception ex4)
			{
				Log.LogError("枢纽模型染色失败：" + ex4);
			}
			try
			{
				string diskOverride = Path.Combine(Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location), "Resources", "molecularhub-hub.png");
				if (File.Exists(diskOverride))
				{
					HubIcon.Apply(hubItem);
				}
			}
			catch (Exception ex5)
			{
				Log.LogWarning("应用磁盘自定义图标失败（保留内嵌图标）：" + ex5.Message);
			}
			try
			{
				EnforceSpeedTechFields();
				if (HubConst.IsMechanicalDawnLoaded() && LDB.techs != null)
				{
					EnforceMechanicalDawnTech1993(LDB.techs.Select(HubConst.RuntimeTechId));
				}
			}
			catch (Exception ex6)
			{
				Log.LogWarning("复核枢纽科技参数失败：" + ex6.Message);
			}
		}

		private void ApplyDescFields()
		{
			if (hubItem != null)
			{
				hubItem.DescFields = new int[4] { 23, 22, 11, 12 };
				Log.LogDebug("已设置枢纽属性表：耐久度 / 制造速度 / 工作功率 / 待机功率（DescFields=[23,22,11,12]）。");
			}
		}

		private void AlignRecipeTypeWithBlackMachine()
		{
			ERecipeType eRecipeType = ERecipeType.Assemble;
			ItemProto itemProto = LDB.items.Select(HubConst.VanillaMk4ItemId);
			if (itemProto != null && itemProto.prefabDesc != null)
			{
				eRecipeType = itemProto.prefabDesc.assemblerRecipeType;
			}
			else
			{
				ModelProto modelProto = LDB.models.Select(HubConst.VanillaMk4ModelId);
				if (modelProto != null && modelProto.prefabDesc != null)
				{
					eRecipeType = modelProto.prefabDesc.assemblerRecipeType;
				}
			}
			HubConst.HubRecipeType = eRecipeType;
			int count = 0;
			if (hubItem != null && hubItem.prefabDesc != null)
			{
				hubItem.prefabDesc.assemblerRecipeType = eRecipeType;
				count++;
			}
			ModelProto hubModel = LDB.models.Select(HubConst.RuntimeModelId);
			if (hubModel != null && hubModel.prefabDesc != null)
			{
				hubModel.prefabDesc.assemblerRecipeType = eRecipeType;
				count++;
			}
			Log.LogDebug(string.Format("配方等级对齐黑台：Mk.IV(物品{0}/模型{1}) 运行期 assemblerRecipeType={2}({3})，已写入枢纽 PrefabDesc {4} 处；生产速度仍为 slotSpeed={5}（1×，drive={6}，未改动）",
				HubConst.VanillaMk4ItemId, HubConst.VanillaMk4ModelId, (int)eRecipeType, eRecipeType, count, 10000, HotTune.VanillaDrive ? "vanilla" : "mod"));
			try
			{
				int[] array = new int[6] { 2318, 2305, 2315, 2317, 2319, 6215 };
				string text = "";
				foreach (int id in array)
				{
					ItemProto itemProto2 = LDB.items.Select(id);
					string arg2;
					if (itemProto2 == null || itemProto2.prefabDesc == null)
					{
						arg2 = "null";
					}
					else
					{
						arg2 = ((int)itemProto2.prefabDesc.assemblerRecipeType).ToString();
					}
					text = text + $"{id}={arg2} ";
				}
				Log.LogDebug("各制造台运行期 assemblerRecipeType：" + text.Trim());
			}
			catch
			{
			}
		}

		private void FinalizeHubModel()
		{
			ModelProto modelProto = LDB.models.Select(HubConst.RuntimeModelId);
			if (modelProto == null || modelProto.prefabDesc == null || modelProto.prefabDesc.prefab == null)
			{
				Log.LogError("枢纽模型没有加载出 PrefabDesc，无法染色。");
				return;
			}
			PrefabDesc prefabDesc = modelProto.prefabDesc;
			int count = 0;
			if (prefabDesc.materials != null)
			{
				for (int i = 0; i < prefabDesc.materials.Length; i++)
				{
					Material material = TintClone(prefabDesc.materials[i], i, prefabDesc.materials.Length);
					if (material != null)
					{
						prefabDesc.materials[i] = material;
						count++;
					}
				}
			}
			if (prefabDesc.lodMaterials != null)
			{
				for (int j = 0; j < prefabDesc.lodMaterials.Length; j++)
				{
					Material[] array = prefabDesc.lodMaterials[j];
					if (array == null)
					{
						continue;
					}
					for (int k = 0; k < array.Length; k++)
					{
						Material material2 = TintClone(array[k], k, array.Length);
						if (material2 != null)
						{
							array[k] = material2;
							count++;
						}
					}
				}
			}
			Log.LogDebug($"枢纽模型已染成青金色（材质 {count} 份，含颜色字段 {_lastTintedFields}）");
		}

		private Material TintClone(Material src, int index, int count)
		{
			if (src == null)
			{
				return null;
			}
			Material material = new Material(src);
			Color color = ((count > 1 && index == count - 1) ? HubConst.TintGold : HubConst.TintTeal);
			List<string> list = new List<string>();
			string[] array = new string[7] { "_Color", "_BaseColor", "_TintColor", "_TintColor1", "_RimColor", "_EmissionColor", "_LabColor7" };
			foreach (string text in array)
			{
				try
				{
					if (material.HasProperty(text))
					{
						Color value = ((text == "_TintColor" || text == "_TintColor1") ? (color * 1.35f) : color);
						material.SetColor(text, value);
						list.Add(text);
					}
				}
				catch
				{
				}
			}
			if (_lastTintedFields.Length < 200)
			{
				_lastTintedFields = ((_lastTintedFields.Length == 0) ? "" : (_lastTintedFields + ",")) + string.Join("/", list.ToArray());
			}
			material.name = src.name + "-molecularhub";
			return material;
		}

		private void AttachComponentDesc(ItemProto item)
		{
			if (item == null)
			{
				Log.LogError("枢纽物品为空，无法复核耗电/速度！");
				return;
			}
			ModelProto modelProto = LDB.models.Select(HubConst.RuntimeModelId);
			int count = 0;
			if (modelProto != null && modelProto.prefabDesc != null)
			{
				count += WriteEnergy(modelProto.prefabDesc, "模型 " + HubConst.RuntimeModelId);
			}
			if (item.prefabDesc != null)
			{
				count += WriteEnergy(item.prefabDesc, "物品 " + item.ID);
			}
			if (count == 0)
			{
				Log.LogError("枢纽 PrefabDesc 全都为空，耗电/速度无法写入！");
				return;
			}
			Log.LogDebug($"枢纽：物品 {item.ID}，模型 {HubConst.RuntimeModelId}，耗电 {360000L} J/tick（{21.6:0.0} MW），待机 {7200L} J/tick（{432.0:0.0} kW），每槽速度 {10000}");
		}

		private static bool stackProbed;

		/// <summary>P5：打印原版可堆叠模型的 lapJoint 参考值（核对枢纽堆叠层高）与枢纽自身字段。</summary>
		private static void ProbeStackPrefabs()
		{
			if (stackProbed)
			{
				return;
			}
			stackProbed = true;
			try
			{
				ModelProto[] dataArray = LDB.models.dataArray;
				int count = 0;
				if (dataArray != null)
				{
					for (int i = 1; i < dataArray.Length && count < 8; i++)
					{
						ModelProto modelProto = dataArray[i];
						if (modelProto == null || modelProto.prefabDesc == null || !modelProto.prefabDesc.multiLevel)
						{
							continue;
						}
						PrefabDesc prefabDesc = modelProto.prefabDesc;
						Log.LogDebug($"[stack-probe] 原版 model={i} lapJoint=({prefabDesc.lapJoint.x:0.###},{prefabDesc.lapJoint.y:0.###},{prefabDesc.lapJoint.z:0.###}) height={prefabDesc.buildCollider.ext.y * 2f:0.###} ext=({prefabDesc.buildCollider.ext.x:0.###},{prefabDesc.buildCollider.ext.y:0.###},{prefabDesc.buildCollider.ext.z:0.###}) allowPorts={prefabDesc.multiLevelAllowPortsOrSlots} allowRotate={prefabDesc.multiLevelAllowRotate} isStorage={prefabDesc.isStorage}({prefabDesc.storageCol}x{prefabDesc.storageRow}) isAssembler={prefabDesc.isAssembler}");
						count++;
					}
				}
				ModelProto hubModel = LDB.models.Select(HubConst.RuntimeModelId);
				if (hubModel != null && hubModel.prefabDesc != null)
				{
					PrefabDesc prefabDesc2 = hubModel.prefabDesc;
					Log.LogDebug($"[stack-probe] hub model={HubConst.RuntimeModelId} multiLevel={prefabDesc2.multiLevel} lapJoint=({prefabDesc2.lapJoint.x:0.###},{prefabDesc2.lapJoint.y:0.###},{prefabDesc2.lapJoint.z:0.###}) height={prefabDesc2.buildCollider.ext.y * 2f:0.###} ext=({prefabDesc2.buildCollider.ext.x:0.###},{prefabDesc2.buildCollider.ext.y:0.###},{prefabDesc2.buildCollider.ext.z:0.###}) allowPorts={prefabDesc2.multiLevelAllowPortsOrSlots} allowRotate={prefabDesc2.multiLevelAllowRotate}");
				}
			}
			catch (Exception ex)
			{
				Log.LogWarning("[stack-probe] 探测失败：" + ex.Message);
			}
		}

		private int WriteEnergy(PrefabDesc desc, string what)
		{
			try
			{
				if (desc == null)
				{
					Log.LogError(what + " 的 PrefabDesc 为空，无法写入耗电/布局字段。");
					return 0;
				}
				desc.workEnergyPerTick = 360000L;
				desc.idleEnergyPerTick = 7200L;
				desc.isPowerConsumer = true;
				desc.assemblerSpeed = 10000;
				if (HubConst.StorageMode)
				{
					// 枢纽是「仓库」：制造台字段关闭，写入原版仓库容量与 Filtered 布局所需基础字段。
					desc.isAssembler = false;
					desc.isStorage = true;
					desc.storageCol = HubConst.StorageCol;
					desc.storageRow = HubConst.StorageRow;
					if (HotTune.Stack)
					{
						desc.multiLevel = true;
						desc.lapJoint = new Vector3(0f, HubConst.StackLapJointY, 0f);
						desc.multiLevelAllowPortsOrSlots = true;
						desc.multiLevelAllowRotate = false;
					}
					else
					{
						desc.multiLevel = false;
						desc.lapJoint = Vector3.zero;
						desc.multiLevelAllowPortsOrSlots = false;
						desc.multiLevelAllowRotate = false;
					}
					if (desc.isStorage && desc.storageCol == HubConst.StorageCol && desc.storageRow == HubConst.StorageRow)
					{
						Log.LogDebug($"[P0] 仓库字段已写入 {what}：isStorage={desc.isStorage} 格数={desc.storageCol}x{desc.storageRow}={desc.storageCol * desc.storageRow}，isAssembler={desc.isAssembler}，耗电 {desc.workEnergyPerTick}/{desc.idleEnergyPerTick}；堆叠 fields: multiLevel={desc.multiLevel} lapJoint=({desc.lapJoint.x:0.#},{desc.lapJoint.y:0.#},{desc.lapJoint.z:0.#}) allowPorts={desc.multiLevelAllowPortsOrSlots} allowRotate={desc.multiLevelAllowRotate} stack={HotTune.Stack}");
						ProbeStackPrefabs();
						return 1;
					}
					Log.LogError($"[P0] {what} 的仓库字段回读不一致：isStorage={desc.isStorage} {desc.storageCol}x{desc.storageRow}");
					return 0;
				}
				desc.isAssembler = true;
				if (desc.workEnergyPerTick == 360000 && desc.idleEnergyPerTick == 7200)
				{
					Log.LogDebug($"耗电已写入 {what} 的 PrefabDesc：工作 {desc.workEnergyPerTick} J/tick（{(double)desc.workEnergyPerTick * 60.0 / 1000000.0:0.0} MW），待机 {desc.idleEnergyPerTick} J/tick（{(double)desc.idleEnergyPerTick * 60.0 / 1000.0:0.0} kW）");
					return 1;
				}
				Log.LogError($"{what} 的耗电回读不一致：期望 {360000L}/{7200L}，实际 {desc.workEnergyPerTick}/{desc.idleEnergyPerTick}");
			}
			catch (Exception ex)
			{
				Log.LogError("覆写 " + what + " 的 PrefabDesc 失败：" + ex.Message);
			}
			return 0;
		}
	}
}
