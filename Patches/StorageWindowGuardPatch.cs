using System;
using HarmonyLib;
using UnityEngine;

namespace DSPMolecularHub
{
	/// <summary>
	/// P4：枢纽仓库复用了原版 60 格 UI，但筛选/禁用/整理按钮会破坏 P2 的分配表（原版筛选按钮会清 type + 全部 filter）。
	/// 这里拦截这几个入口：目标是枢纽仓库时一律禁止（仅 Debug 构建下 Diagnostics/debug=true 可临时放行）。
	/// </summary>
	[HarmonyPatch]
	internal static class StorageWindowGuardPatch
	{
		private static int blockedLogs;

		private static AccessTools.FieldRef<UIStorageGrid, StorageComponent> gridStorageRef;

		private static StorageComponent GridStorage(UIStorageGrid grid)
		{
			if (grid == null)
			{
				return null;
			}
			try
			{
				if (gridStorageRef == null)
				{
					gridStorageRef = AccessTools.FieldRefAccess<UIStorageGrid, StorageComponent>("storage");
				}
				return (gridStorageRef != null) ? gridStorageRef(grid) : null;
			}
			catch
			{
				return null;
			}
		}

		/// <summary>H-M1：原版格子的右键筛选/粘贴筛选/整理会绕过窗口级按钮拦截，直接改仓库 filter，必须一起拦。</summary>
		private static bool IsHubGrid(UIStorageGrid grid)
		{
			StorageComponent storage = GridStorage(grid);
			if (storage == null || storage.id <= 0)
			{
				return false;
			}
			PlanetFactory factory = ((GameMain.mainPlayer != null) ? GameMain.mainPlayer.factory : ((GameMain.localPlanet != null) ? GameMain.localPlanet.factory : null));
			if (factory == null)
			{
				return false;
			}
			return HubRegistry.FindByStorageId(factory, storage.id) != null;
		}

		private static bool AllowGrid(UIStorageGrid grid, string what)
		{
			try
			{
				bool bypass = false;
#if DEBUG
				bypass = HotTune.Debug;
#endif
				if (!IsHubGrid(grid) || bypass)
				{
					return true;
				}
				if (blockedLogs++ < 20)
				{
					Plugin.Log.LogDebug($"[ui] 已拦截枢纽仓库格子的「{what}」操作（避免破坏分配表）");
				}
				return false;
			}
			catch (Exception ex)
			{
				if (blockedLogs++ < 20)
				{
					Plugin.Log.LogWarning("[ui] 拦截仓库格子操作失败：" + ex.Message);
				}
				return true;
			}
		}

		private static bool IsHubStorage(UIStorageWindow window)
		{
			if (window == null || window.storageId <= 0)
			{
				return false;
			}
			PlanetFactory factory = ((GameMain.mainPlayer != null) ? GameMain.mainPlayer.factory : ((GameMain.localPlanet != null) ? GameMain.localPlanet.factory : null));
			if (factory == null)
			{
				return false;
			}
			return HubRegistry.FindByStorageId(factory, window.storageId) != null;
		}

		private static bool Allow(UIStorageWindow window, string what)
		{
			try
			{
				bool bypass = false;
#if DEBUG
				bypass = HotTune.Debug;
#endif
				if (!IsHubStorage(window) || bypass)
				{
					return true;
				}
				if (blockedLogs++ < 20)
				{
					Plugin.Log.LogDebug($"[ui] 已拦截枢纽仓库的「{what}」操作（避免破坏分配表）");
				}
				return false;
			}
			catch (Exception ex)
			{
				if (blockedLogs++ < 20)
				{
					Plugin.Log.LogWarning("[ui] 拦截仓库操作失败：" + ex.Message);
				}
				return true;
			}
		}

		[HarmonyPatch(typeof(UIStorageWindow), "OnFilterButton0Click")]
		[HarmonyPrefix]
		public static bool OnFilterButton0Click_Prefix(UIStorageWindow __instance, int obj)
		{
			return Allow(__instance, "筛选器");
		}

		[HarmonyPatch(typeof(UIStorageWindow), "OnFilterButton1Click")]
		[HarmonyPrefix]
		public static bool OnFilterButton1Click_Prefix(UIStorageWindow __instance, int obj)
		{
			return Allow(__instance, "筛选器");
		}

		[HarmonyPatch(typeof(UIStorageWindow), "OnFilterButton2Click")]
		[HarmonyPrefix]
		public static bool OnFilterButton2Click_Prefix(UIStorageWindow __instance, int obj)
		{
			return Allow(__instance, "筛选器");
		}

		[HarmonyPatch(typeof(UIStorageWindow), "OnFilterButton3Click")]
		[HarmonyPrefix]
		public static bool OnFilterButton3Click_Prefix(UIStorageWindow __instance, int obj)
		{
			return Allow(__instance, "筛选器");
		}

		[HarmonyPatch(typeof(UIStorageWindow), "OnBansSliderValueChange")]
		[HarmonyPrefix]
		public static bool OnBansSliderValueChange_Prefix(UIStorageWindow __instance, float value)
		{
			return Allow(__instance, "容量滑块");
		}

		[HarmonyPatch(typeof(UIStorageWindow), "OnSortClick")]
		[HarmonyPrefix]
		public static bool OnSortClick_Prefix(UIStorageWindow __instance)
		{
			return Allow(__instance, "整理");
		}

		[HarmonyPatch(typeof(UIStorageGrid), "SetItemFilter")]
		[HarmonyPrefix]
		public static bool UIStorageGrid_SetItemFilter_Prefix(UIStorageGrid __instance)
		{
			return AllowGrid(__instance, "格子筛选");
		}

		[HarmonyPatch(typeof(UIStorageGrid), "PasteGridFilter")]
		[HarmonyPrefix]
		public static bool UIStorageGrid_PasteGridFilter_Prefix(UIStorageGrid __instance)
		{
			return AllowGrid(__instance, "粘贴格子筛选");
		}

		[HarmonyPatch(typeof(UIStorageGrid), "OnSort")]
		[HarmonyPrefix]
		public static bool UIStorageGrid_OnSort_Prefix(UIStorageGrid __instance)
		{
			return AllowGrid(__instance, "格子整理");
		}

		[HarmonyPatch(typeof(UIStorageWindow), "OnStorageIdChange")]
		[HarmonyPostfix]
		public static void OnStorageIdChange_Postfix(UIStorageWindow __instance)
		{
			// 防止原版在打开仓库时把 type 从 Filtered 改回 Default（会静默清除全部分配）
			try
			{
				if (!IsHubStorage(__instance))
				{
					return;
				}
				PlanetFactory factory = ((GameMain.mainPlayer != null) ? GameMain.mainPlayer.factory : ((GameMain.localPlanet != null) ? GameMain.localPlanet.factory : null));
				if (factory == null || factory.factoryStorage == null || factory.factoryStorage.storagePool == null)
				{
					return;
				}
				int storageId = __instance.storageId;
				if (storageId > 0 && storageId < factory.factoryStorage.storagePool.Length && factory.factoryStorage.storagePool[storageId] != null && factory.factoryStorage.storagePool[storageId].type != EStorageType.Filtered)
				{
					factory.factoryStorage.storagePool[storageId].type = EStorageType.Filtered;
					Plugin.Log.LogWarning($"[ui] 枢纽仓库 storageId={storageId} 的 type 被原版改回，已恢复 Filtered");
				}
			}
			catch (Exception ex)
			{
				if (blockedLogs++ < 20)
				{
					Plugin.Log.LogWarning("[ui] 恢复仓库 type 失败：" + ex.Message);
				}
			}
		}
	}
}
