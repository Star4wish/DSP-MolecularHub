using System;
using System.Diagnostics;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;

namespace DSPMolecularHub
{
	internal static class CompatProbe
	{
		private static bool installed;

		private static bool selfTestDone;

		private static int frames;

		private static DateTime startedUtc = DateTime.MinValue;

		public static void Install()
		{
			if (installed)
			{
				return;
			}
			installed = true;
			try
			{
				Type type = AccessTools.TypeByName("CommonAPI.Patches.ProtoSet_Patch");
				if (type == null)
				{
					Plugin.Log.LogWarning("[compat-probe] 未找到 CommonAPI.Patches.ProtoSet_Patch（CommonAPI 未安装？），跳过");
					return;
				}
				MethodInfo methodInfo = AccessTools.Method(type, "ChangeSelectDefault");
				if (methodInfo == null)
				{
					Plugin.Log.LogWarning("[compat-probe] 未找到 ChangeSelectDefault，跳过");
					return;
				}
				new Harmony("org.xcm.dsp.molecularhub.compatprobe").Patch(methodInfo, new HarmonyMethod(AccessTools.Method(typeof(CompatProbe), "SkipBrokenPostfix")));
				Plugin.Log.LogDebug("[compat-probe] 已停用 CommonAPI 的 Select 后缀 ChangeSelectDefault（它在 0.10.35.29151 上无条件抛 NRE；本环境没有移除任何原版 proto，停用无副作用）");
			}
			catch (Exception ex)
			{
				Plugin.Log.LogError("[compat-probe] 安装失败：" + ex);
			}
		}

		public static bool SkipBrokenPostfix()
		{
			return false;
		}

		public static void SelfTest()
		{
			if (selfTestDone)
			{
				return;
			}
			if (startedUtc == DateTime.MinValue)
			{
				startedUtc = DateTime.UtcNow;
			}
			if (frames++ % 30 != 0)
			{
				return;
			}
			double totalSeconds = (DateTime.UtcNow - startedUtc).TotalSeconds;
			bool flag = false;
			try
			{
				flag = GameMain.data != null;
			}
			catch
			{
			}
			if (!flag && totalSeconds < 10.0)
			{
				return;
			}
			int num = 0;
			ItemProto itemProto = null;
			ItemProto itemProto2 = null;
			RecipeProto recipeProto = null;
			try
			{
				itemProto = LDB.items.Select(1001);
			}
			catch
			{
				num++;
			}
			try
			{
				itemProto2 = LDB.items.Select(HubConst.RuntimeItemId);
			}
			catch
			{
				num++;
			}
			try
			{
				recipeProto = LDB.recipes.Select(HubConst.RuntimeRecipeId);
			}
			catch
			{
				num++;
			}
			if (itemProto2 == null && totalSeconds < 60.0)
			{
				return;
			}
			selfTestDone = true;
			try
			{
				Plugin.Log.LogDebug("[compat-probe] Select 自检：异常 " + num + " 次（关键指标，应为 0）；铁块1001=" + ((itemProto == null) ? "null" : "ok") + "；枢纽物品" + HubConst.RuntimeItemId + "=" + ((itemProto2 == null) ? "null" : "ok") + "；枢纽配方" + HubConst.RuntimeRecipeId + "=" + ((recipeProto == null) ? "null" : "ok") + "；游戏内=" + flag + "，用时 " + (int)totalSeconds + "s");
			}
			catch (Exception ex)
			{
				Plugin.Log.LogError("[compat-probe] 自检输出失败：" + ex);
			}
		}
	}
}
