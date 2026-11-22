using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Reflection;
using System.Text;
using CommonAPI.Systems.ModLocalization;
using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;

namespace DSPMolecularHub
{
	internal static class HubText
	{
		private static readonly Dictionary<string, string[]> Table = new Dictionary<string, string[]>
		{
			{
				"molecularHubName",
				new string[2] { "分子装配枢纽", "Molecular Assembly Hub" }
			},
			{
				"molecularHubNameRecipe",
				new string[2] { "分子装配枢纽", "Molecular Assembly Hub" }
			},
			{
				"molecularHubRecipeDesc",
				new string[2] { "分子装配枢纽", "Molecular Assembly Hub" }
			},
			{
				"molecularHubDesc",
				new string[2] { "把八道工序折叠进一台建筑：八个配方槽共用一条分子级内部总线，任一槽的产物无需传送带即可被其它槽直接取用，八条工序并行运行。", "Folds eight production steps into one building. The eight recipe slots share a molecular-level internal bus: any slot's product feeds the other slots directly, without belts — eight processes run in parallel." }
			},
			{
				"molecularHubTechDesc",
				new string[2] { "分子装配把宏观的物流问题降维成微观的搬运问题：分子筛先把原料拆解成分子单元，分子轨道再携带这些单元在八个装配腔之间转移、就位、键合，产物在同一腔内直接进入下一道工序。通道本身即分子级，因此不需要传送带。", "Molecular assembly reduces macro logistics to micro transport: molecular sieves break feedstock into molecular units, and molecular orbitals carry them between eight assembly chambers to be positioned and bonded. A product passes into the next step within the same chamber — the channel itself is molecular, so no belts are needed." }
			},
			{
				"molecularHubTechConclusion",
				new string[2] { "解锁：分子装配枢纽——用分子轨道取代传送带，把八道工序装进一台机器。", "Unlocks: Molecular Assembly Hub — replacing belts with molecular orbitals to fit eight processes into one machine." }
			},
			{
				"molecularHubCopyMessage",
				new string[2] { "已复制分子装配枢纽的 8 条槽位配方", "Copied 8 slot recipes of the Molecular Assembly Hub" }
			},
			{
				"molecularHubPasteMessage",
				new string[2] { "已粘贴 8 条槽位配方到分子装配枢纽", "Pasted 8 slot recipes to the Molecular Assembly Hub" }
			}
		};

		private const int PropIndexAssemblerSpeed = 22;

		private static bool installed;

		internal static void Register()
		{
			foreach (KeyValuePair<string, string[]> item in Table)
			{
				try
				{
					LocalizationModule.RegisterTranslation(item.Key, item.Value[1], item.Value[0], "");
				}
				catch (Exception ex)
				{
					Plugin.Log.LogWarning("注册文案失败 " + item.Key + "：" + ex.Message);
				}
			}
		}

		internal static void Install()
		{
			if (!installed)
			{
				installed = true;
				Harmony harmony = new Harmony("org.xcm.dsp.molecularhub.text");
				TryInstall(harmony, typeof(Localization), "Translate", new Type[1] { typeof(string) }, "PostfixTranslate");
				TryInstall(harmony, typeof(ItemProto), "GetPropValue", new Type[3]
				{
					typeof(int),
					typeof(StringBuilder),
					typeof(int)
				}, "PostfixGetPropValue");
			}
		}

		private static void TryInstall(Harmony harmony, Type type, string method, Type[] args, string postfix)
		{
			try
			{
				MethodInfo methodInfo = AccessTools.Method(type, method, args);
				if (methodInfo == null)
				{
					Plugin.Log.LogWarning("[text] 找不到补丁目标：" + type.Name + "." + method);
					return;
				}
				MethodInfo method2 = typeof(HubText).GetMethod(postfix, BindingFlags.Static | BindingFlags.NonPublic);
				harmony.Patch(methodInfo, null, new HarmonyMethod(method2));
				Plugin.Log.LogDebug("[text] 已补丁：" + type.Name + "." + method);
			}
			catch (Exception ex)
			{
				Plugin.Log.LogWarning("[text] 补丁 " + method + " 失败（该功能降级）：" + ex.Message);
			}
		}

		private static void PostfixTranslate(string s, ref string __result)
		{
			if (s != null && Table.TryGetValue(s, out var value))
			{
				__result = ((Localization.CurrentLanguageLCID == 2052) ? value[0] : value[1]);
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
