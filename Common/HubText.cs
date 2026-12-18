using System;
using System.Collections.Generic;
using System.Reflection;
using System.Text;
using DSPCore;
using HarmonyLib;

namespace DSPMolecularHub
{
	internal static class HubText
	{
		// [key, zh-CN, en-US]
		private static readonly Dictionary<string, string[]> Table = new Dictionary<string, string[]>
		{
			{ "molecularHubName", new[] { "分子装配枢纽", "Molecular Assembly Hub" } },
			{ "molecularHubNameRecipe", new[] { "分子装配枢纽", "Molecular Assembly Hub" } },
			{ "molecularHubRecipeDesc", new[] { "分子装配枢纽", "Molecular Assembly Hub" } },
			{ "molecularHubDesc", new[] { "把八道工序折叠进一台建筑：八个配方槽共用一条分子级内部总线，任一槽的产物无需传送带即可被其它槽直接取用，八条工序并行运行。", "Folds eight production steps into one building. The eight recipe slots share a molecular-level internal bus: any slot's product feeds the other slots directly, without belts — eight processes run in parallel." } },
			{ "molecularHubTechDesc", new[] { "分子装配把宏观的物流问题降维成微观的搬运问题：分子筛先把原料拆解成分子单元，分子轨道再携带这些单元在八个装配腔之间转移、就位、键合，产物在同一腔内直接进入下一道工序。通道本身即分子级，因此不需要传送带。", "Molecular assembly reduces macro logistics to micro transport: molecular sieves break feedstock into molecular units, and molecular orbitals carry them between eight assembly chambers to be positioned and bonded. A product passes into the next step within the same chamber — the channel itself is molecular, so no belts are needed." } },
			{ "molecularHubTechConclusion", new[] { "解锁：分子装配枢纽——用分子轨道取代传送带，把八道工序装进一台机器。", "Unlocks: Molecular Assembly Hub — replacing belts with molecular orbitals to fit eight processes into one machine." } },
			{ "molecularHubCopyMessage", new[] { "已复制分子装配枢纽的 8 条槽位配方", "Copied 8 slot recipes of the Molecular Assembly Hub" } },
			{ "molecularHubPasteMessage", new[] { "已粘贴 8 条槽位配方到分子装配枢纽", "Pasted 8 slot recipes to the Molecular Assembly Hub" } }
		};

		private static bool installed;

		/// <summary>通过 DSPCore 本地化表登记词条（默认语言 zh-CN，提供 zh-CN / en-US）。</summary>
		internal static void Register(ModContext mod)
		{
			mod.Localization.SetDefaultLanguage("zh-CN");
			int registered = 0;
			foreach (KeyValuePair<string, string[]> item in Table)
			{
				try
				{
					mod.Text(item.Key, "zh-CN", item.Value[0]);
					mod.Text(item.Key, "en-US", item.Value[1]);
					registered += 2;
				}
				catch (Exception ex)
				{
					Plugin.Log.LogWarning("注册文案失败 " + item.Key + "：" + ex.Message);
				}
			}
			Plugin.Log.LogDebug($"[text] DSPCore 本地化登记 {registered} 条词条（{Table.Count} 个 key × zh-CN/en-US）");
		}

		/// <summary>
		/// DSPCore 的 SetPropertyDisplay 只允许自定义属性槽位（descField ≥ 80）；枢纽沿用原版
		/// 制造台属性列 22 显示「1x8」，这是游戏方法 ItemProto.GetPropValue 的专属覆盖，保留极小 Harmony 补丁。
		/// 文本 fallback / 切换语言由 DSPCore LocalizationRuntime 负责，不再补丁 Localization.Translate。
		/// </summary>
		internal static void Install()
		{
			if (installed)
			{
				return;
			}
			installed = true;
			try
			{
				Harmony harmony = new Harmony("org.xcm.dsp.molecularhub.text");
				MethodInfo target = AccessTools.Method(typeof(ItemProto), "GetPropValue", new[] { typeof(int), typeof(StringBuilder), typeof(int) });
				MethodInfo postfix = typeof(HubText).GetMethod("PostfixGetPropValue", BindingFlags.Static | BindingFlags.NonPublic);
				if (target == null || postfix == null)
				{
					Plugin.Log.LogWarning("[text] 找不到补丁目标 ItemProto.GetPropValue，速度列显示「1x8」降级为原版值");
					return;
				}
				harmony.Patch(target, null, new HarmonyMethod(postfix));
				Plugin.Log.LogDebug("[text] 已补丁：ItemProto.GetPropValue（仅属性显示「1x8」）");
			}
			catch (Exception ex)
			{
				Plugin.Log.LogWarning("[text] 补丁 ItemProto.GetPropValue 失败（该显示降级）：" + ex.Message);
			}
		}

		private static void PostfixGetPropValue(ItemProto __instance, int index, ref string __result)
		{
			if (__instance != null && __instance.ID == HubConst.RuntimeItemId)
			{
				int[] descFields = __instance.DescFields;
				if (descFields != null && index >= 0 && index < descFields.Length && descFields[index] == 22)
				{
					__result = "1x8";
				}
			}
		}
	}
}
