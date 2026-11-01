using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using BepInEx;
using BepInEx.Logging;
using CommonAPI;
using CommonAPI.Systems;
using CommonAPI.Systems.ModLocalization;
using HarmonyLib;
using UnityEngine;

namespace DSPMolecularHub
{
	[BepInPlugin("org.xcm.dsp.molecularhub", "Molecular Assembly Hub", HubConst.PluginVersion)]
	[BepInDependency("dsp.common-api.CommonAPI", BepInDependency.DependencyFlags.HardDependency)]
	[BepInDependency("me.xiaoye97.plugin.Dyson.LDBTool", BepInDependency.DependencyFlags.HardDependency)]
	[CommonAPISubmoduleDependency(new string[] { "ProtoRegistry", "LocalizationModule" })]
	public class Plugin : BaseUnityPlugin
	{
		internal static HubLog Log = new HubLog();

		private static bool modelReady;

		private static ItemProto hubItem;

		private bool recipeTierRechecked;

		private bool recipeTierAlignedInGame;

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
			Log.LogMessage(string.Format("{0} {1} loading...", "Molecular Assembly Hub", HubConst.VERSION));
			string location = Assembly.GetExecutingAssembly().Location;
			string text = "unknown";
			try
			{
				text = File.GetLastWriteTime(location).ToString("yyyy-MM-dd HH:mm:ss");
			}
			catch
			{
			}
			Log.LogMessage(string.Format("构建指纹 build={0} | 文件时间={1} | 路径={2} | ID 规划：物品 {3} / 模型 {4} / 配方 {5} / 科技 {6} | 注册结果见后续（debug=1 查看）", HubConst.BuildStamp, text, location, 6007, 666, 163, 1993));
			using (ProtoRegistry.StartModLoad("org.xcm.dsp.molecularhub"))
			{
				RegisterResources();
				RegisterLocalization();
				RegisterContent();
			}
			Harmony harmony = new Harmony("org.xcm.dsp.molecularhub");
			harmony.PatchAll(typeof(Plugin).Assembly);
			try
			{
				int patchedCount = 0;
				foreach (System.Reflection.MethodBase method in harmony.GetPatchedMethods())
				{
					patchedCount++;
				}
				Log.LogInfo($"[DRIVE] Harmony 补丁已应用 {patchedCount} 个方法。");
			}
			catch (Exception ex)
			{
				Log.LogWarning("[DRIVE] 统计 Harmony 补丁数失败：" + ex.Message);
			}
			HubCopyPaste.Install();
			HubText.Install();
			InserterBuildTipPatch.Install();
			Canvas.willRenderCanvases += Patches.ForceHubSignStableRender;
			CompatProbe.Install();
			ProtoRegistry.onLoadingFinished += OnLoadingFinished;
			IcarusInject.Install();
			Log.LogInfo(string.Format("{0} {1} loaded.", "Molecular Assembly Hub", HubConst.VERSION));
		}

		private void Update()
		{
			HotTune.Poll();
			Patches.ForceHubSignStable();
			CompatProbe.SelfTest();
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

		private void RegisterResources()
		{
			string directoryName = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location);
			Log.LogInfo("插件目录：" + directoryName);
		}

		private void RegisterLocalization()
		{
			HubText.Register();
		}

		private void RegisterContent()
		{
			ModelProto modelProto = RegisterHubModel();
			if (modelProto == null)
			{
				Log.LogError("枢纽模型注册失败，已中止内容注册（避免注册出半残建筑把存档打崩）。");
				return;
			}
			ItemProto itemProto = (hubItem = ProtoRegistry.RegisterItem(6007, "molecularHubName", "molecularHubDesc", "Icons/ItemRecipe/assembler-4", ProtoRegistry.GetGridIndex(2, 14, 1), 50, EItemType.Production, ProtoRegistry.GetDefaultIconDesc(HubConst.TintTeal, HubConst.TintGold)));
			HubConst.RuntimeItemId = itemProto.ID;
			ProtoRegistry.AddModelToItemProto(modelProto, itemProto, new int[1] { 1 }, 810);
			RecipeProto recipeProto = ProtoRegistry.RegisterRecipe(163, ERecipeType.Assemble, 240, new int[3] { 2305, 1305, 2014 }, new int[3] { 8, 16, 20 }, new int[1] { itemProto.ID }, new int[1] { 1 }, "molecularHubRecipeDesc", 0, itemProto.GridIndex, "molecularHubName", "");
			HubConst.RuntimeRecipeId = recipeProto.ID;
			TechProto techProto = ProtoRegistry.RegisterTech(1993, "molecularHubName", "molecularHubTechDesc", "molecularHubTechConclusion", "Icons/ItemRecipe/assembler-4", new int[1] { HubConst.TechPreTechId }, new int[1] { HubConst.UniverseMatrixId }, new int[1] { HubConst.MatrixItemPoints }, HubConst.HashNeeded, new int[1] { recipeProto.ID }, HubConst.TechPosition);
			techProto.PreTechs = new int[1] { HubConst.TechPreTechId };
			techProto.PreTechsImplicit = new int[0];
			Log.LogInfo($"已注册：请求 ID 物品 {6007} / 配方 {163}；运行期真实 ID 物品 {itemProto.ID} / 配方 {recipeProto.ID}；模型 {666}；科技 {1993}");
			Log.LogInfo($"ID 自检：物品 {itemProto.ID} / 模型 {666}（原版模型数 {LDB.models.dataArray.Length}，安全上界 {LDB.models.dataArray.Length + 64}）/ 配方 {recipeProto.ID} / 科技 {1993}");
		}

		private ModelProto RegisterHubModel()
		{
			ModelProto modelProto = LDB.models.Select(456);
			if (modelProto == null)
			{
				Log.LogError("找不到制造台 Mk.IV 的模型（model " + 456 + "）！");
				return null;
			}
			if (!WarnIfModelIdTooLarge())
			{
				return null;
			}
			ModelProto modelProto2 = ProtoRegistry.RegisterModel(666, modelProto.PrefabPath);
			if (modelProto2 != null)
			{
				modelProto2.HpMax = modelProto.HpMax;
				modelProto2.HpUpgrade = modelProto.HpUpgrade;
				modelProto2.HpRecover = modelProto.HpRecover;
				modelProto2.ObjectType = modelProto.ObjectType;
				modelProto2.RendererType = modelProto.RendererType;
				modelProto2.RotSymmetry = modelProto.RotSymmetry;
				modelProto2.Order = modelProto.Order;
			}
			return modelProto2;
		}

		private bool WarnIfModelIdTooLarge()
		{
			int num = LDB.models.dataArray.Length + 64;
			if (666 < num)
			{
				return true;
			}
			Log.LogError(string.Format("模型 ID {0} 超出原版安全上界 {1}（= 原版模型数 {2} + 64）。继续注册会让进入存档时抛 IndexOutOfRangeException，已放弃注册模型。请把 HubConst.ModelId 改成一个小于 {1} 的空闲值（例如原版最大模型 ID + 1）。", 666, num, LDB.models.dataArray.Length));
			return false;
		}

		private void OnLoadingFinished()
		{
			if (modelReady)
			{
				return;
			}
			modelReady = true;
			try
			{
				AttachComponentDesc(hubItem);
			}
			catch (Exception ex)
			{
				Log.LogError("挂载枢纽自定义组件失败：" + ex);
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
				HubIcon.Apply(hubItem);
			}
			catch (Exception ex5)
			{
				Log.LogWarning("生成青金色图标失败（不影响功能）：" + ex5.Message);
			}
		}

		private void ApplyDescFields()
		{
			if (hubItem != null)
			{
				hubItem.DescFields = new int[4] { 23, 22, 11, 12 };
				Log.LogInfo("已设置枢纽属性表：耐久度 / 制造速度 / 工作功率 / 待机功率（DescFields=[23,22,11,12]）。");
			}
		}

		private void AlignRecipeTypeWithBlackMachine()
		{
			ERecipeType eRecipeType = ERecipeType.Assemble;
			ItemProto itemProto = LDB.items.Select(2318);
			if (itemProto != null && itemProto.prefabDesc != null)
			{
				eRecipeType = itemProto.prefabDesc.assemblerRecipeType;
			}
			else
			{
				ModelProto modelProto = LDB.models.Select(456);
				if (modelProto != null && modelProto.prefabDesc != null)
				{
					eRecipeType = modelProto.prefabDesc.assemblerRecipeType;
				}
			}
			HubConst.HubRecipeType = eRecipeType;
			int num = 0;
			if (hubItem != null && hubItem.prefabDesc != null)
			{
				hubItem.prefabDesc.assemblerRecipeType = eRecipeType;
				num++;
			}
			ModelProto modelProto2 = LDB.models.Select(666);
			if (modelProto2 != null && modelProto2.prefabDesc != null)
			{
				modelProto2.prefabDesc.assemblerRecipeType = eRecipeType;
				num++;
			}
			Log.LogInfo(string.Format("配方等级对齐黑台：Mk.IV(物品{0}/模型{1}) 运行期 assemblerRecipeType={2}({3})，已写入枢纽 PrefabDesc {4} 处；生产速度仍为 slotSpeed={5}（1×，drive={6}，未改动）", 2318, 456, (int)eRecipeType, eRecipeType, num, 10000, HotTune.VanillaDrive ? "vanilla" : "mod"));
			try
			{
				int[] array = new int[6] { 2318, 2305, 2315, 2317, 2319, 6215 };
				string text = "";
				for (int i = 0; i < array.Length; i++)
				{
					ItemProto itemProto2 = LDB.items.Select(array[i]);
					string text2 = text;
					object arg = array[i];
					string arg2;
					if (itemProto2 == null || itemProto2.prefabDesc == null)
					{
						arg2 = "null";
					}
					else
					{
						int assemblerRecipeType = (int)itemProto2.prefabDesc.assemblerRecipeType;
						arg2 = assemblerRecipeType.ToString();
					}
					text = text2 + $"{arg}={arg2} ";
				}
				Log.LogInfo("各制造台运行期 assemblerRecipeType：" + text.Trim());
			}
			catch
			{
			}
		}

		private void FinalizeHubModel()
		{
			ModelProto modelProto = LDB.models.Select(666);
			if (modelProto == null || modelProto.prefabDesc == null || modelProto.prefabDesc.prefab == null)
			{
				Log.LogError("枢纽模型没有加载出 PrefabDesc，无法染色。");
				return;
			}
			PrefabDesc prefabDesc = modelProto.prefabDesc;
			int num = 0;
			if (prefabDesc.materials != null)
			{
				for (int i = 0; i < prefabDesc.materials.Length; i++)
				{
					Material material = TintClone(prefabDesc.materials[i], i, prefabDesc.materials.Length);
					if (material != null)
					{
						prefabDesc.materials[i] = material;
						num++;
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
							num++;
						}
					}
				}
			}
			Log.LogInfo($"枢纽模型已染成青金色（材质 {num} 份，含颜色字段 {_lastTintedFields}）");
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
				Log.LogError("枢纽物品为空，无法覆写耗电/速度！");
				return;
			}
			ModelProto modelProto = LDB.models.Select(666);
			int num = 0;
			if (modelProto != null && modelProto.prefabDesc != null)
			{
				num += WriteEnergy(modelProto.prefabDesc, "模型 " + 666);
			}
			if (item.prefabDesc != null)
			{
				num += WriteEnergy(item.prefabDesc, "物品 " + item.ID);
			}
			if (num == 0)
			{
				Log.LogError("枢纽 PrefabDesc 全都为空，耗电/速度无法覆写！");
				return;
			}
			Log.LogInfo($"枢纽：物品 {item.ID}，模型中 {666}，耗电 {360000L} J/tick（{21.6:0.0} MW），待机 {7200L} J/tick（{432.0:0.0} kW），每槽速度 {10000}");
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
				int num = 0;
				if (dataArray != null)
				{
					for (int i = 1; i < dataArray.Length && num < 8; i++)
					{
						ModelProto modelProto = dataArray[i];
						if (modelProto == null || modelProto.prefabDesc == null || !modelProto.prefabDesc.multiLevel)
						{
							continue;
						}
						PrefabDesc prefabDesc = modelProto.prefabDesc;
						Log.LogInfo($"[stack-probe] 原版 model={i} lapJoint=({prefabDesc.lapJoint.x:0.###},{prefabDesc.lapJoint.y:0.###},{prefabDesc.lapJoint.z:0.###}) height={prefabDesc.buildCollider.ext.y * 2f:0.###} ext=({prefabDesc.buildCollider.ext.x:0.###},{prefabDesc.buildCollider.ext.y:0.###},{prefabDesc.buildCollider.ext.z:0.###}) allowPorts={prefabDesc.multiLevelAllowPortsOrSlots} allowRotate={prefabDesc.multiLevelAllowRotate} isStorage={prefabDesc.isStorage}({prefabDesc.storageCol}x{prefabDesc.storageRow}) isAssembler={prefabDesc.isAssembler}");
						num++;
					}
				}
				ModelProto modelProto2 = LDB.models.Select(666);
				if (modelProto2 != null && modelProto2.prefabDesc != null)
				{
					PrefabDesc prefabDesc2 = modelProto2.prefabDesc;
					Log.LogInfo($"[stack-probe] hub model=666 multiLevel={prefabDesc2.multiLevel} lapJoint=({prefabDesc2.lapJoint.x:0.###},{prefabDesc2.lapJoint.y:0.###},{prefabDesc2.lapJoint.z:0.###}) height={prefabDesc2.buildCollider.ext.y * 2f:0.###} ext=({prefabDesc2.buildCollider.ext.x:0.###},{prefabDesc2.buildCollider.ext.y:0.###},{prefabDesc2.buildCollider.ext.z:0.###}) allowPorts={prefabDesc2.multiLevelAllowPortsOrSlots} allowRotate={prefabDesc2.multiLevelAllowRotate}");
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
				desc.workEnergyPerTick = 360000L;
				desc.idleEnergyPerTick = 7200L;
				desc.isPowerConsumer = true;
				desc.assemblerSpeed = 10000;
				if (HubConst.StorageMode)
				{
					// P0 打样：把枢纽从「制造台」改成「仓库」。游戏只在 ModelProto.Preload/ReadPrefab 里
					// 用 storageCol*storageRow 计算 isStorage，所以这里必须同时写三个字段。
					desc.isAssembler = false;
					desc.isStorage = true;
					desc.storageCol = HubConst.StorageCol;
					desc.storageRow = HubConst.StorageRow;
					if (HotTune.Stack)
					{
						// P5：允许像原版储物箱一样向上堆叠；lapJoint 决定层高。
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
						Log.LogInfo($"[P0] 仓库字段已写入 {what}：isStorage={desc.isStorage} 格数={desc.storageCol}x{desc.storageRow}={desc.storageCol * desc.storageRow}，isAssembler={desc.isAssembler}，耗电 {desc.workEnergyPerTick}/{desc.idleEnergyPerTick}；堆叠 fields: multiLevel={desc.multiLevel} lapJoint=({desc.lapJoint.x:0.#},{desc.lapJoint.y:0.#},{desc.lapJoint.z:0.#}) allowPorts={desc.multiLevelAllowPortsOrSlots} allowRotate={desc.multiLevelAllowRotate} stack={HotTune.Stack}");
						ProbeStackPrefabs();
						return 1;
					}
					Log.LogError($"[P0] {what} 的仓库字段回读不一致：isStorage={desc.isStorage} {desc.storageCol}x{desc.storageRow}");
					return 0;
				}
				desc.isAssembler = true;
				if (desc.workEnergyPerTick == 360000 && desc.idleEnergyPerTick == 7200)
				{
					Log.LogInfo($"耗电已写入 {what} 的 PrefabDesc：工作 {desc.workEnergyPerTick} J/tick（{(double)desc.workEnergyPerTick * 60.0 / 1000000.0:0.0} MW），待机 {desc.idleEnergyPerTick} J/tick（{(double)desc.idleEnergyPerTick * 60.0 / 1000.0:0.0} kW）");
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
