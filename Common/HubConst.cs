using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

namespace DSPMolecularHub
{
	internal static class HubConst
	{
		public const string GUID = "org.xcm.dsp.molecularhub";

		public const string NAME = "Molecular Assembly Hub";

		public const string VERSION = "0.3.0";

		// BepInPlugin 的版本号必须是合法 System.Version 格式（不能带 -p0 之类的后缀），否则 BepInEx 会跳过整个插件类型。
		public const string PluginVersion = "0.3.0";

		public const string BuildStamp = "v0.3.0-dspcore";

		public static int RuntimeItemId = 6007;

		public static int RuntimeRecipeId = 163;

		/// <summary>运行期解析后的模型 ID。首选 1451（旧 666 已被原版占用，DSPCore 在干净基线自动分配 1451）；所有查找都用这里的实际值。</summary>
		public static int RuntimeModelId = 1451;

		// DSPCore 稳定键（只写一次，跨重排保持身份）。
		public const string StableItemKey = "molecular-hub";

		public const string StableRecipeKey = "molecular-hub-recipe";

		public const string StableTechKey = "molecular-hub-tech";

		public const string StableSpeedTechKey = "molecular-hub-speed-tech";

		public const int SpeedTechId = 3993;

		public static int RuntimeTechId = 1993;

		public static int RuntimeSpeedTechId = 3993;

		public const int SpeedTechMaxLevel = 10000;

		// 对标原版研究速度 Ⅳ（3904）：GetHashNeeded(level) = 0 + level × 14400000，每哈希 2 点白糖（Lv.1 = 8000 白糖）。
		public const int SpeedTechLevelCoef1 = 14400000;

		public const int SpeedTechMatrixPoints = 2;

		public static readonly Vector2 SpeedTechPosition = new Vector2(9f, -55f);

		public const string MechanicalDawnGuid = "org.xcm.dsp.mechdawn";

		public const long MechanicalDawnHashNeeded = 3600L;

		public const int MechanicalDawnItemPoints = 1;

		public const string EmbeddedItemIcon = "DSPMolecularHub.Resources.molecularhub-item.png";

		public const string EmbeddedTechIcon = "DSPMolecularHub.Resources.molecularhub-tech.png";

		public const string EmbeddedSpeedTechIcon = "DSPMolecularHub.Resources.molecularhub-speed-tech.png";

		private static bool? mechanicalDawnDetected;

		public static bool IsMechanicalDawnLoaded()
		{
			if (mechanicalDawnDetected.HasValue)
			{
				return mechanicalDawnDetected.Value;
			}
			bool found = false;
			try
			{
				found = BepInEx.Bootstrap.Chainloader.PluginInfos != null
					&& BepInEx.Bootstrap.Chainloader.PluginInfos.ContainsKey(MechanicalDawnGuid);
			}
			catch
			{
				found = false;
			}
			mechanicalDawnDetected = found;
			return found;
		}

		public const string BlueprintBlockId = GUID + ".blueprint.recipes";

		public const string KEYWORD = "molecularhub";

		public const int ItemId = 6007;

		public const int ModelId = 1451;

		public const int RecipeId = 163;

		public const int TechId = 1993;

		/// <summary>建造栏分类（从 1 开始；8 = 戴森球页）。</summary>
		public const int BuildBarCategory = 8;

		/// <summary>建造栏行（从 1 开始；1 = 原版第一排，>1 为 DSPCore 扩展行）。</summary>
		public const int BuildBarRow = 1;

		/// <summary>建造栏格位（从 1 开始；第 10 格对应 F10）。</summary>
		public const int BuildBarIndex = 10;

		/// <summary>原版 ItemProto.BuildIndex = 分类*100 + 格位。只作兼容兜底（其它 MOD 按它扫描占用），实际落格由 DSPCore 建造栏绑定投射。</summary>
		public const int BuildIndex = BuildBarCategory * 100 + BuildBarIndex;

		public const string ComponentKey = "MolecularAssemblyHub";

		public const int VanillaMk4ModelId = 456;

		public const int VanillaMk4ItemId = 2318;

		public const string VanillaMk4Prefab = "Entities/Prefabs/assembler-mk-4";

		public const string VanillaMk4Icon = "Icons/ItemRecipe/assembler-4";

		public const int BlueAssemblerId = 2305;

		public const int QuantumChipId = 1305;

		public const int WhiteClawId = 2014;

		public const int UniverseMatrixId = 6006;

		public const int UniverseMatrixTechId = 1508;

		// 科技 1993 的解锁材料点数。游戏按 HashNeeded × 本值 ÷ 3600 计算「需要多少个宇宙矩阵」：
		// 18000 × 2000 ÷ 3600 = 10000（显示 10.0K）。0.1.9 及以前为 18000000 × 2000 ÷ 3600 = 10000000（10.0M）。
		public const int MatrixItemPoints = 2000;

		public const long HashNeeded = 18000L;

		public const int TechPreTechId = 1705;

		public static readonly Vector2 TechPosition = new Vector2(125f, -4f);

		public const int SlotCount = 8;

		public const float SlotSpeed = 1f;

		public const int SlotSpeedInt = 10000;

		public const long WorkEnergyPerTick = 360000L;

		public const long IdleEnergyPerTick = 7200L;

		public const int MaxItemId = 12000;

		public const int BusCapPerItem = 2000;

		public const int MaxNeedsPerSlot = 6;

		// ===== P0 打样（储藏化改造）=====
		// 打开后：枢纽改登记为 60 格仓库（isStorage），不再挂实体级 assemblerId，
		// 8 个槽位制造台以 entityId=0 独立存在，取放料由 HubComponent.StorageTick 直连仓库。
		// 用 static readonly 而不是 const：const 会在编译期折叠，导致另一条分支被判为「无法访问的代码」（CS0162）。
		// 同时它也是运行时开关，方便改热调配置做 A/B 对比。
		public static bool StorageMode = true;

		public const int StorageCol = 10;

		public const int StorageRow = 6;

		public const int GridCount = 60;

		public const int ReservedGrids = 2;

		// P5 堆叠：lapJoint 层高（对齐原版储物箱，实机探测值见日志 [stack-probe]）
		public const float StackLapJointY = 5f;

		public const int AllocVersion = 1;

		public const int MaxAdvertisedNeeds = 6;

		public const int UiRowCells = 8;

		public const string CopyPayloadMagic = "MHUB1:";

		public const int CopyPayloadFieldCount = 8;

		public const int CopyPayloadMaxRecipeId = 1000000;

		public const string CopyPasteTuneKey = "copypaste";

		public const string CopyTipKey = "molecularHubCopyMessage";

		public const string PasteTipKey = "molecularHubPasteMessage";

		public static readonly Color TintTeal = new Color(0.043f, 0.549f, 0.478f, 1f);

		public static readonly Color TintGold = new Color(0.925f, 0.741f, 0.204f, 1f);

		public const string TintHexTeal = "#0B8C7A";

		public const string TintHexGold = "#ECBD34";

		/// <summary>默认白名单：原版四类可加工配方（制造/化工/精炼/冶炼）。</summary>
		public static readonly HashSet<ERecipeType> DefaultAllowedRecipeTypes = new HashSet<ERecipeType>
		{
			ERecipeType.Assemble,
			ERecipeType.Chemical,
			ERecipeType.Refine,
			ERecipeType.Smelt
		};

		// 0.3.0（与 DSP-PyPort / RecipeSlots 等共存）：额外放行的 ERecipeType 数值白名单。
		// 由 ModConfig 的 Compatibility/extraRecipeTypes 配置键（逗号分隔整数）在启动时装载。
		// 原版不想接受 Particle/Exchange/PhotonStore/Fractionate 这些非制造类，默认不放行。
		private static readonly HashSet<ERecipeType> extraAllowedRecipeTypes = new HashSet<ERecipeType>();

		public static ERecipeType HubRecipeType = ERecipeType.Assemble;

		/// <summary>装载额外的 ERecipeType 白名单（只接受非负整数，0/Research/非法值忽略）。</summary>
		public static void ConfigureExtraRecipeTypes(string spec)
		{
			extraAllowedRecipeTypes.Clear();
			if (string.IsNullOrEmpty(spec))
			{
				return;
			}
			string[] parts = spec.Split(new char[] { ',', ';', ' ', '|', '，', '；' }, StringSplitOptions.RemoveEmptyEntries);
			for (int i = 0; i < parts.Length; i++)
			{
				int value;
				if (int.TryParse(parts[i].Trim(), out value) && value > 0 && value != (int)ERecipeType.None && value != (int)ERecipeType.Research)
				{
					extraAllowedRecipeTypes.Add((ERecipeType)value);
				}
			}
		}

		public static bool IsRecipeTypeAllowed(ERecipeType type)
		{
			if (type == ERecipeType.None || type == ERecipeType.Research)
			{
				return false;
			}
			if (DefaultAllowedRecipeTypes.Contains(type))
			{
				return true;
			}
			return extraAllowedRecipeTypes.Contains(type);
		}
	}
}
