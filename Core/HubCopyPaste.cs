using System;
using System.Collections.Generic;
using System.Reflection;
using DSPCore;
using HarmonyLib;

namespace DSPMolecularHub
{
	/// <summary>
	/// 槽位配方复制/粘贴。搬运、蓝图序列化、预建造落地分发全部交给 DSPCore.Blueprints；
	/// 本类只实现业务：把存活枢纽的 8 条配方编码成 int[] 参数块，在目标枢纽上精确套用。
	/// 旧版写入 BuildingParameters.content 的 MHUB1: 文本协议与 8 个 Harmony 钩子已移除。
	/// 仅保留两条提示文案的 Harmony postfix（DSPCore 未暴露 Tip 定制入口）。
	/// </summary>
	internal static class HubCopyPaste
	{
		private const int PayloadVersion = 1;

		private const int RecipeCount = 8;

		private const int PayloadLength = RecipeCount + 1;

		private const int PendingCap = 64;

		private static readonly Dictionary<PlanetFactory, Dictionary<int, int[]>> pending = new Dictionary<PlanetFactory, Dictionary<int, int[]>>();

		private static bool installed;

		private static bool lastPasteHitHub;

		private static bool lastCopyHitHub;

		public static void Install(ModContext mod)
		{
			if (installed)
			{
				return;
			}
			installed = true;
			if (!HotTune.CopyPaste)
			{
				Plugin.Log.LogDebug("[copypaste] DSPCore Options copypaste=false：本会话不注册蓝图配方块，复制/粘贴不携带槽位配方。");
				return;
			}
			try
			{
				BuildingParameterDescriptor descriptor = new BuildingParameterDescriptor(
					blockId: HubConst.BlueprintBlockId,
					ownerModGuid: mod.Guid,
					copy: Copy,
					paste: Paste,
					canPaste: CanPaste,
					applyPrebuild: ApplyPrebuild)
				{
					// 槽位配方号是原版 RecipeProto ID；分享蓝图到原型编号不同的机器时由 DSPCore 调用重映射。
					RemapIds = RemapRecipeIds
				};
				DspCore.Blueprints.Register(descriptor);

				// 提示文案：DSPCore 没有公开 CopiedTipText/PastedTipText 的定制 API，保留游戏方法级 postfix。
				Harmony tips = new Harmony(HubConst.GUID + ".blueprint-tips");
				InstallTip(tips, "CopiedTipText", "Postfix_CopiedTipText");
				InstallTip(tips, "PastedTipText", "Postfix_PastedTipText");
				Plugin.Log.LogDebug("[copypaste] DSPCore.Blueprints 已注册块 " + HubConst.BlueprintBlockId + "（v1：8 槽配方）");
			}
			catch (Exception ex)
			{
				Plugin.Log.LogError("[copypaste] 注册 DSPCore 蓝图配方块失败：" + ex.Message);
			}
		}

		private static void InstallTip(Harmony harmony, string methodName, string postfixName)
		{
			try
			{
				MethodInfo target = AccessTools.Method(typeof(BuildingParameters), methodName);
				MethodInfo postfix = typeof(HubCopyPaste).GetMethod(postfixName, BindingFlags.Static | BindingFlags.NonPublic);
				if (target == null || postfix == null)
				{
					Plugin.Log.LogWarning("[copypaste] 找不到提示补丁目标或回调：" + methodName);
					return;
				}
				harmony.Patch(target, null, new HarmonyMethod(postfix));
				Plugin.Log.LogDebug("[copypaste] 已安装提示 postfix：" + methodName);
			}
			catch (Exception ex)
			{
				Plugin.Log.LogWarning("[copypaste] 安装提示 postfix " + methodName + " 失败：" + ex.Message);
			}
		}

		internal static int[] EncodePayload(int[] recipes)
		{
			if (recipes == null || recipes.Length < RecipeCount)
			{
				return null;
			}
			int[] payload = new int[PayloadLength];
			payload[0] = PayloadVersion;
			for (int i = 0; i < RecipeCount; i++)
			{
				int recipe = recipes[i];
				if (recipe < 0 || recipe > HubConst.CopyPayloadMaxRecipeId)
				{
					return null;
				}
				payload[i + 1] = recipe;
			}
			return payload;
		}

		internal static bool TryDecode(int[] data, out int[] recipes)
		{
			recipes = null;
			if (data == null || data.Length != PayloadLength || data[0] != PayloadVersion)
			{
				return false;
			}
			int[] array = new int[RecipeCount];
			for (int i = 0; i < RecipeCount; i++)
			{
				int recipe = data[i + 1];
				if (recipe < 0 || recipe > HubConst.CopyPayloadMaxRecipeId)
				{
					return false;
				}
				array[i] = recipe;
			}
			recipes = array;
			return true;
		}

		private static void RemapRecipeIds(int[] data, Func<ProtoKind, int, int> map)
		{
			if (map == null || data == null || data.Length != PayloadLength || data[0] != PayloadVersion)
			{
				return;
			}
			for (int i = 0; i < RecipeCount; i++)
			{
				int recipeId = data[i + 1];
				if (recipeId > 0)
				{
					data[i + 1] = map(ProtoKind.Recipe, recipeId);
				}
			}
		}

		private static BuildingParameterBlock Copy(PlanetFactory factory, int entityId)
		{
			lastCopyHitHub = false;
			try
			{
				HubComponent hub = ((entityId > 0 && factory != null) ? HubRegistry.FindByEntity(factory, entityId) : null);
				if (hub == null)
				{
					return null;
				}
				int[] recipes = hub.ExportRecipes();
				bool nonEmpty = false;
				for (int i = 0; i < recipes.Length; i++)
				{
					if (recipes[i] > 0)
					{
						nonEmpty = true;
						break;
					}
				}
				if (!nonEmpty)
				{
					Plugin.Log.LogDebug("[copypaste] 复制到的是空枢纽（8 槽全空），不写 DSPCore 配方块");
					return null;
				}
				int[] payload = EncodePayload(recipes);
				if (payload == null)
				{
					return null;
				}
				lastCopyHitHub = true;
				Plugin.Log.LogDebug("[copypaste] 已复制枢纽 " + entityId + " 的配方到 DSPCore 蓝图参数块：" + string.Join(",", recipes));
				return new BuildingParameterBlock(HubConst.BlueprintBlockId, payload);
			}
			catch (Exception ex)
			{
				lastCopyHitHub = false;
				Plugin.Log.LogWarning("[copypaste] 复制配方失败（本次按原版行为）：" + ex.Message);
				return null;
			}
		}

		private static void Paste(PlanetFactory factory, int entityId, BuildingParameterBlock block)
		{
			lastPasteHitHub = false;
			if (!TryDecode(block?.Data, out int[] recipes))
			{
				return;
			}
			if (entityId < 0)
			{
				// 目标是未落地的幽灵：DSPCore 已把块写入 prebuildPool.parameters，落地时由 ApplyPrebuild 接管。
				Plugin.Log.LogDebug("[copypaste] 目标是枢纽幽灵（未落地），不直接粘贴：" + (-entityId));
				return;
			}
			try
			{
				HubComponent hub = ((entityId > 0 && factory != null) ? HubRegistry.FindByEntity(factory, entityId) : null);
				if (hub == null)
				{
					if (HubRegistry.IsHubBuilding(factory, entityId))
					{
						Plugin.Log.LogDebug("[copypaste] 目标枢纽没有 DSPCore 组件（旧版存档不迁移），忽略配方块：" + entityId);
					}
					return;
				}
				if (!HotTune.CopyPaste)
				{
					return;
				}
				int count = hub.ApplyRecipesExact(recipes);
				lastPasteHitHub = true;
				Plugin.Log.LogDebug("[copypaste] 通过 DSPCore 蓝图参数块粘贴到已建成枢纽 " + entityId + "，写入 " + count + " 个槽位");
			}
			catch (Exception ex)
			{
				Plugin.Log.LogWarning("[copypaste] 粘贴配方失败（本次按原版行为）：" + ex.Message);
			}
		}

		private static bool CanPaste(PlanetFactory factory, int entityId, BuildingParameterBlock block)
		{
			if (!TryDecode(block?.Data, out int[] _))
			{
				return false;
			}
			if (factory == null || entityId == 0)
			{
				return false;
			}
			if (entityId > 0)
			{
				return HubRegistry.FindByEntity(factory, entityId) != null;
			}
			int prebuildId = -entityId;
			try
			{
				return factory.prebuildPool != null && prebuildId > 0 && prebuildId < factory.prebuildPool.Length
					&& factory.prebuildPool[prebuildId].id == prebuildId && factory.prebuildPool[prebuildId].protoId == HubConst.RuntimeItemId;
			}
			catch
			{
				return false;
			}
		}

		private static void ApplyPrebuild(PlanetFactory factory, int entityId, BuildingParameterBlock block)
		{
			if (factory == null || entityId <= 0 || !TryDecode(block?.Data, out int[] recipes))
			{
				return;
			}
			try
			{
				if (!HubRegistry.IsHubBuilding(factory, entityId))
				{
					return;
				}
				SetPending(factory, entityId, recipes);
				Plugin.Log.LogDebug("[copypaste] DSPCore 预建造参数落地：暂存枢纽 " + entityId + " 的 8 槽配方");
			}
			catch (Exception ex)
			{
				Plugin.Log.LogWarning("[copypaste] 暂存预建造配方失败：" + ex.Message);
			}
		}

		/// <summary>新枢纽完成 Init 后调用：套用同一实体在预建造阶段暂存的配方块。</summary>
		internal static void Consume(PlanetFactory factory, int entityId, HubComponent hub)
		{
			if (!installed || factory == null || entityId <= 0 || hub == null || !TryTakePending(factory, entityId, out int[] recipes))
			{
				return;
			}
			try
			{
				int count = hub.ApplyRecipesExact(recipes);
				Plugin.Log.LogDebug("[copypaste] 预建造落地消费：实体 " + entityId + " 写入 " + count + " 个槽位");
			}
			catch (Exception ex)
			{
				Plugin.Log.LogWarning("[copypaste] 预建造配方套用失败（该建筑保持原版状态）：" + ex.Message);
			}
		}

		private static void Postfix_CopiedTipText(ref BuildingParameters __instance, ref string __result)
		{
			if (lastCopyHitHub)
			{
				__result = Tip("molecularHubCopyMessage", "已复制分子装配枢纽的 8 条槽位配方");
			}
		}

		private static void Postfix_PastedTipText(ref BuildingParameters __instance, ref string __result)
		{
			if (lastPasteHitHub)
			{
				__result = Tip("molecularHubPasteMessage", "已粘贴 8 条槽位配方到分子装配枢纽");
			}
		}

		private static string Tip(string key, string fallback)
		{
			try
			{
				string text = key.Translate();
				if (!string.IsNullOrEmpty(text) && text != key)
				{
					return text;
				}
			}
			catch
			{
			}
			return fallback;
		}

		private static void SetPending(PlanetFactory factory, int entityId, int[] recipes)
		{
			if (!pending.TryGetValue(factory, out Dictionary<int, int[]> value) || value == null)
			{
				value = new Dictionary<int, int[]>();
				pending[factory] = value;
			}
			if (value.Count >= PendingCap)
			{
				value.Clear();
			}
			value[entityId] = recipes;
		}

		private static bool TryTakePending(PlanetFactory factory, int entityId, out int[] recipes)
		{
			recipes = null;
			if (!pending.TryGetValue(factory, out Dictionary<int, int[]> value) || value == null)
			{
				return false;
			}
			if (!value.TryGetValue(entityId, out recipes))
			{
				return false;
			}
			value.Remove(entityId);
			if (value.Count == 0)
			{
				pending.Remove(factory);
			}
			return recipes != null;
		}

		public static void ClearPending(PlanetFactory factory)
		{
			try
			{
				if (factory == null)
				{
					pending.Clear();
				}
				else
				{
					pending.Remove(factory);
				}
			}
			catch
			{
			}
		}
	}
}
