using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Reflection;
using System.Text;
using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;

namespace DSPMolecularHub
{
	internal static class HubCopyPaste
	{
		private const int PendingCap = 64;

		private static readonly Dictionary<PlanetFactory, Dictionary<int, string>> pending = new Dictionary<PlanetFactory, Dictionary<int, string>>();

		private static bool installed;

		private static bool enabled = true;

		private static bool lastPasteHitHub;

		private static bool lastCopyHitHub;

		public static void Install()
		{
			if (installed)
			{
				return;
			}
			installed = true;
			try
			{
				HotTune.Poll();
			}
			catch (Exception ex)
			{
				Plugin.Log.LogWarning("[copypaste] 读取 hot-tune 失败：" + ex.Message);
			}
			enabled = HotTune.CopyPaste;
			if (!enabled)
			{
				Plugin.Log.LogDebug("[copypaste] hot-tune copypaste=0：本次会话不安装复制/粘贴补丁。");
				return;
			}
			Harmony harmony;
			try
			{
				harmony = new Harmony("org.xcm.dsp.molecularhub.copypaste");
			}
			catch (Exception ex2)
			{
				Plugin.Log.LogError("[copypaste] 创建 Harmony 实例失败：" + ex2.Message);
				return;
			}
			int num = 0;
			int num2 = 0;
			if (InstallOne(harmony, "CopyFromFactoryObject", null, "Postfix_CopyFromFactoryObject"))
			{
				num++;
			}
			else
			{
				num2++;
			}
			if (InstallOne(harmony, "PasteToFactoryObject", "Prefix_PasteToFactoryObject", null))
			{
				num++;
			}
			else
			{
				num2++;
			}
			if (InstallOne(harmony, "ApplyPrebuildParametersToEntity", "Prefix_ApplyPrebuildParametersToEntity", null))
			{
				num++;
			}
			else
			{
				num2++;
			}
			if (InstallOne(harmony, "CopiedTipText", null, "Postfix_CopiedTipText"))
			{
				num++;
			}
			else
			{
				num2++;
			}
			if (InstallOne(harmony, "PastedTipText", null, "Postfix_PastedTipText"))
			{
				num++;
			}
			else
			{
				num2++;
			}
			if (InstallOneOn(harmony, typeof(PlayerAction_Build), "Close", null, "Postfix_BuildClosed"))
			{
				num++;
			}
			else
			{
				num2++;
			}
			if (InstallOneOn(harmony, typeof(PlayerAction_Build), "CloseWithoutResetAxes", null, "Postfix_BuildClosed"))
			{
				num++;
			}
			else
			{
				num2++;
			}
			if (InstallOne(harmony, "SetEmpty", null, "Postfix_SetEmpty"))
			{
				num++;
			}
			else
			{
				num2++;
			}
			Plugin.Log.LogDebug($"[copypaste] 补丁安装完成：成功 {num} / 失败 {num2}");
		}

		private static bool InstallOne(Harmony harmony, string methodName, string prefixName, string postfixName)
		{
			return InstallOneOn(harmony, typeof(BuildingParameters), methodName, prefixName, postfixName);
		}

		private static bool InstallOneOn(Harmony harmony, Type targetType, string methodName, string prefixName, string postfixName)
		{
			try
			{
				MethodInfo methodInfo = AccessTools.Method(targetType, methodName);
				if (methodInfo == null)
				{
					Plugin.Log.LogError("[copypaste] 目标方法不存在，跳过：" + methodName + "（该链路降级为原版）");
					return false;
				}
				HarmonyMethod prefix = null;
				HarmonyMethod postfix = null;
				if (prefixName != null)
				{
					MethodInfo methodInfo2 = AccessTools.Method(typeof(HubCopyPaste), prefixName);
					if (methodInfo2 == null)
					{
						Plugin.Log.LogError("[copypaste] prefix 方法不存在：" + prefixName);
						return false;
					}
					prefix = new HarmonyMethod(methodInfo2);
				}
				if (postfixName != null)
				{
					MethodInfo methodInfo3 = AccessTools.Method(typeof(HubCopyPaste), postfixName);
					if (methodInfo3 == null)
					{
						Plugin.Log.LogError("[copypaste] postfix 方法不存在：" + postfixName);
						return false;
					}
					postfix = new HarmonyMethod(methodInfo3);
				}
				harmony.Patch(methodInfo, prefix, postfix);
				Plugin.Log.LogDebug("[copypaste] 已安装 " + methodName + ((prefixName != null) ? " + prefix" : "") + ((postfixName != null) ? " + postfix" : ""));
				return true;
			}
			catch (Exception ex)
			{
				Plugin.Log.LogError("[copypaste] 安装 " + methodName + " 失败（降级为原版行为）：" + ex.GetType().Name + ": " + ex.Message);
				return false;
			}
		}

		public static string Encode(int[] recipes)
		{
			if (recipes == null || recipes.Length < 8)
			{
				return null;
			}
			StringBuilder stringBuilder = new StringBuilder("MHUB1:".Length + 56);
			stringBuilder.Append("MHUB1:");
			for (int i = 0; i < 8; i++)
			{
				if (i > 0)
				{
					stringBuilder.Append(',');
				}
				int num = recipes[i];
				if (num < 0)
				{
					num = 0;
				}
				if (num > 1000000)
				{
					return null;
				}
				stringBuilder.Append(num.ToString(CultureInfo.InvariantCulture));
			}
			return stringBuilder.ToString();
		}

		public static bool TryDecode(string content, out int[] recipes)
		{
			recipes = null;
			if (string.IsNullOrEmpty(content))
			{
				return false;
			}
			if (content.Length <= "MHUB1:".Length)
			{
				return false;
			}
			if (string.CompareOrdinal(content, 0, "MHUB1:", 0, "MHUB1:".Length) != 0)
			{
				return false;
			}
			int[] array = new int[8];
			int num = 0;
			int num2 = "MHUB1:".Length;
			while (true)
			{
				int num3 = content.IndexOf(',', num2);
				int num4 = ((num3 < 0) ? content.Length : num3);
				if (num4 <= num2)
				{
					return false;
				}
				long num5 = 0L;
				for (int i = num2; i < num4; i++)
				{
					char c = content[i];
					if (c < '0' || c > '9')
					{
						return false;
					}
					num5 = num5 * 10 + (c - 48);
					if (num5 > 1000000)
					{
						return false;
					}
				}
				if (num >= 8)
				{
					return false;
				}
				array[num++] = (int)num5;
				if (num3 < 0)
				{
					break;
				}
				num2 = num3 + 1;
				if (num2 >= content.Length)
				{
					return false;
				}
			}
			if (num != 8)
			{
				return false;
			}
			recipes = array;
			return true;
		}

		public static bool IsPayload(string content)
		{
			try
			{
				int[] recipes;
				return TryDecode(content, out recipes);
			}
			catch
			{
				return false;
			}
		}

		private static void Postfix_CopyFromFactoryObject(ref BuildingParameters __instance, int objectId, PlanetFactory factory, ref bool __result)
		{
			if (!enabled)
			{
				return;
			}
			try
			{
				HubComponent hubComponent = ((objectId > 0 && factory != null) ? HubRegistry.FindByEntity(factory, objectId) : null);
				if (hubComponent == null)
				{
					if (IsPayload(__instance.content))
					{
						__instance.content = string.Empty;
					}
					lastCopyHitHub = false;
					return;
				}
				int[] array = hubComponent.ExportRecipes();
				bool flag = false;
				for (int i = 0; i < array.Length; i++)
				{
					if (array[i] > 0)
					{
						flag = true;
						break;
					}
				}
				if (!flag)
				{
					__instance.content = string.Empty;
					lastCopyHitHub = false;
					Plugin.Log.LogDebug("[copypaste] 复制到的是空枢纽（8 槽全空），不写载荷");
					return;
				}
				string text = Encode(array);
				if (text == null)
				{
					lastCopyHitHub = false;
					return;
				}
				__instance.content = text;
				__result = true;
				lastCopyHitHub = true;
				Plugin.Log.LogDebug("[copypaste] 已复制枢纽 " + objectId + " 的配方：" + text);
			}
			catch (Exception ex)
			{
				lastCopyHitHub = false;
				Plugin.Log.LogWarning("[copypaste] 复制配方失败（本次按原版行为）：" + ex.Message);
			}
		}

		private static bool Prefix_PasteToFactoryObject(ref BuildingParameters __instance, int objectId, PlanetFactory factory, ref bool __result)
		{
			if (!enabled)
			{
				return true;
			}
			lastPasteHitHub = false;
			if (objectId == 0 || factory == null)
			{
				return true;
			}
			bool flag = TryDecode(__instance.content, out var recipes);
			try
			{
				if (objectId > 0)
				{
					HubComponent hubComponent = HubRegistry.FindByEntity(factory, objectId);
					if (hubComponent == null)
					{
						if (flag)
						{
							Plugin.Log.LogDebug("[copypaste] 粘贴目标不是枢纽，忽略枢纽配方载荷");
							return false;
						}
						return true;
					}
					if (!flag)
					{
						Plugin.Log.LogDebug("[copypaste] 粘贴目标枢纽，但剪贴板不是枢纽配方载荷：忽略");
						return false;
					}
					int num = hubComponent.ApplyRecipesExact(recipes);
					__result = true;
					lastPasteHitHub = true;
					Plugin.Log.LogDebug("[copypaste] 粘贴到已建成枢纽 " + objectId + "，写入 " + num + " 个槽位");
					return false;
				}
				int num2 = -objectId;
				bool flag2 = false;
				if (factory.prebuildPool != null && num2 > 0 && num2 < factory.prebuildPool.Length && factory.prebuildPool[num2].id == num2)
				{
					flag2 = factory.prebuildPool[num2].protoId == HubConst.RuntimeItemId;
				}
				if (!flag2)
				{
					return !flag;
				}
				if (!flag)
				{
					return false;
				}
				Plugin.Log.LogDebug("[copypaste] 目标是枢纽幽灵（未落地），不执行粘贴：" + num2);
				return false;
			}
			catch (Exception ex)
			{
				Plugin.Log.LogWarning("[copypaste] 粘贴配方失败（本次按原版行为）：" + ex.Message);
				return true;
			}
		}

		private static void Prefix_ApplyPrebuildParametersToEntity(int entityId, string content, PlanetFactory factory)
		{
			if (!enabled || factory == null || entityId <= 0)
			{
				return;
			}
			try
			{
				if (IsPayload(content))
				{
					SetPending(factory, entityId, content);
					Plugin.Log.LogDebug("[copypaste] 暂存载荷：实体 " + entityId);
				}
			}
			catch (Exception ex)
			{
				Plugin.Log.LogWarning("[copypaste] 暂存载荷失败：" + ex.Message);
			}
		}

		public static void Consume(PlanetFactory factory, int entityId)
		{
			if (!enabled || factory == null || entityId <= 0 || !TryTakePending(factory, entityId, out var payload))
			{
				return;
			}
			try
			{
				if (TryDecode(payload, out var recipes))
				{
					HubComponent hubComponent = HubRegistry.EnsureHub(factory, entityId);
					if (hubComponent == null)
					{
						Plugin.Log.LogDebug("[copypaste] 落地消费：实体 " + entityId + " 不是枢纽，丢弃载荷");
						return;
					}
					int num = hubComponent.ApplyRecipesExact(recipes);
					Plugin.Log.LogDebug("[copypaste] 落地消费：实体 " + entityId + " 写入 " + num + " 个槽位");
				}
			}
			catch (Exception ex)
			{
				Plugin.Log.LogWarning("[copypaste] 落地套用配方失败（该建筑保持原版状态）：" + ex.Message);
			}
		}

		private static void Postfix_CopiedTipText(ref BuildingParameters __instance, ref string __result)
		{
			if (enabled && lastCopyHitHub)
			{
				__result = Tip("molecularHubCopyMessage", "已复制分子装配枢纽的 8 条槽位配方");
			}
		}

		private static void Postfix_PastedTipText(ref BuildingParameters __instance, ref string __result)
		{
			if (enabled && lastPasteHitHub)
			{
				__result = Tip("molecularHubPasteMessage", "已粘贴 8 条槽位配方到分子装配枢纽");
			}
		}

		private static void Postfix_BuildClosed()
		{
			if (!enabled)
			{
				return;
			}
			try
			{
				if (IsPayload(BuildingParameters.template.content))
				{
					BuildingParameters.template.content = string.Empty;
				}
				lastCopyHitHub = false;
			}
			catch (Exception ex)
			{
				Plugin.Log.LogWarning("[copypaste] 清理建造模板残留载荷失败：" + ex.Message);
			}
		}

		private static void Postfix_SetEmpty(ref BuildingParameters __instance)
		{
			if (!enabled)
			{
				return;
			}
			try
			{
				if (IsPayload(__instance.content))
				{
					__instance.content = string.Empty;
				}
			}
			catch
			{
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

		private static void SetPending(PlanetFactory factory, int entityId, string payload)
		{
			if (!pending.TryGetValue(factory, out var value) || value == null)
			{
				value = new Dictionary<int, string>();
				pending[factory] = value;
			}
			if (value.Count >= 64)
			{
				value.Clear();
			}
			value[entityId] = payload;
		}

		private static bool TryTakePending(PlanetFactory factory, int entityId, out string payload)
		{
			payload = null;
			if (!pending.TryGetValue(factory, out var value) || value == null)
			{
				return false;
			}
			if (!value.TryGetValue(entityId, out payload))
			{
				return false;
			}
			value.Remove(entityId);
			if (value.Count == 0)
			{
				pending.Remove(factory);
			}
			return true;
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
