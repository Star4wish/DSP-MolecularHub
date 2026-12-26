using System;
using System.Collections.Generic;
using System.Text;
using HarmonyLib;
using UnityEngine;

namespace DSPMolecularHub
{
	/// <summary>
	/// P3：分拣器 needs。
	/// 背景：原版只对 assembler/lab/station/ejector/silo 目标置 careNeeds；枢纽是纯仓库（assemblerId=0），
	/// 分拣器会从混料带抓任意物品、插入失败后零回退，导致整条带永久卡死。
	/// 做法：patch FactorySystem.SetInserterInsertTarget（唯一重算入口）→ 命中枢纽目标就把 careNeeds=true；
	/// 同时把 factory.entityNeeds[hubEntity] 填成「当前最缺的 ≤6 种输入」，并在建/读档/换配方/低频时刷新。
	/// </summary>
	internal sealed partial class HubComponent
	{
		/// <summary>计算本枢纽最多 6 项「最缺的输入物品」（原版 entityNeeds 只有 6 格）。</summary>
		public int[] BuildAdvertisedNeeds()
		{
			int[] array = new int[6];
			FactorySystem fs = ((factory != null) ? factory.factorySystem : null);
			if (fs == null)
			{
				return array;
			}
			StorageComponent st = EnsureStorage();
			int[] array2 = new int[32];
			int[] array3 = new int[32];
			int num = 0;
			for (int i = 0; i < slotIds.Length; i++)
			{
				if (!TryGetSlotRef(fs, i, out var slot) || slot.recipeId == 0 || slot.recipeExecuteData == null)
				{
					continue;
				}
				int[] requires = slot.recipeExecuteData.requires;
				int[] requireCounts = slot.recipeExecuteData.requireCounts;
				if (requires == null)
				{
					continue;
				}
				for (int j = 0; j < requires.Length; j++)
				{
					int num2 = requires[j];
					if (num2 <= 0)
					{
						continue;
					}
					int num3 = ((requireCounts != null && j < requireCounts.Length && requireCounts[j] > 0) ? requireCounts[j] : 1);
					// 0.2.0 实机回归（用户要求）：广告不再按「配方一次备料量」把分拣器卡住，
					// 而是按仓库筛选格的剩余容量驱动——筛选格还有空位就继续广告，分拣器能一路抓到格子上限；
					// 没有筛选格（或已满）就不广告，免得物品落进未筛选格挤占空间。
					if (!HasAutomationInputSpace(num2))
					{
						continue;
					}
					int score = num3 * 4;
					if (st != null)
					{
						score -= CountGrids(st, num2);
					}
					if (score <= 0)
					{
						// 只用于排序优先级（库存越低越靠前），不再阻止广告。
						score = 1;
					}
					int num4 = -1;
					for (int k = 0; k < num; k++)
					{
						if (array2[k] == num2)
						{
							num4 = k;
							break;
						}
					}
					if (num4 < 0)
					{
						if (num >= array2.Length)
						{
							continue;
						}
						num4 = num++;
						array2[num4] = num2;
						array3[num4] = 0;
					}
					array3[num4] += score;
				}
			}
			for (int l = 0; l < 6; l++)
			{
				int num5 = -1;
				for (int m = 0; m < num; m++)
				{
					if (array3[m] <= 0)
					{
						continue;
					}
					if (num5 < 0 || array3[m] > array3[num5] || (array3[m] == array3[num5] && array2[m] < array2[num5]))
					{
						num5 = m;
					}
				}
				if (num5 < 0)
				{
					break;
				}
				array[l] = array2[num5];
				array3[num5] = 0;
			}
			return array;
		}

		/// <summary>枢纽仓库的实体 id（= storageComponent.entityId）；自动化输入拦截器据此确认是不是本枢纽的仓库。</summary>
		public int StorageEntityId
		{
			get
			{
				StorageComponent st = EnsureStorage();
				return ((st != null) ? st.entityId : 0);
			}
		}

		/// <summary>
		/// 该物品是否还有「已筛选且未满」的格子接收自动化输入。
		/// 0.2.0 实机回归（用户要求）：未设置筛选的格位禁用自动化输入；筛选格由分配器在换配方时按当前用量重算，
		/// 所以「允许自动化输入的格子数」天然等于「当前配方的输入筛选格数」。
		/// </summary>
		public bool HasAutomationInputSpace(int itemId)
		{
			if (itemId <= 0)
			{
				return false;
			}
			StorageComponent st = EnsureStorage();
			if (st == null || st.grids == null)
			{
				return false;
			}
			int num = Mathf.Min(st.size, st.grids.Length);
			for (int i = 0; i < num; i++)
			{
				StorageComponent.GRID gRID = st.grids[i];
				if (gRID.filter != itemId)
				{
					continue;
				}
				int num2 = ((gRID.stackSize > 0) ? gRID.stackSize : 1);
				if (gRID.count < num2)
				{
					return true;
				}
			}
			return false;
		}

		/// <summary>把广告表写进 factory.entityNeeds[hubEntity]（原版分拣器 PickFrom 直接读这张表）。</summary>
		public void PushNeedsToEntity()
		{
			if (factory == null || factory.entityNeeds == null || entityId <= 0 || entityId >= factory.entityNeeds.Length)
			{
				return;
			}
			factory.entityNeeds[entityId] = BuildAdvertisedNeeds();
		}

		/// <summary>统计指向本枢纽的分拣器数量与其中 careNeeds 已打开的数量（调试/验收用）。</summary>
		public int CountCareInserters(out int targetCount)
		{
			targetCount = 0;
			int num = 0;
			FactorySystem fs = ((factory != null) ? factory.factorySystem : null);
			if (fs == null || fs.inserterPool == null)
			{
				return 0;
			}
			int num2 = Mathf.Min(fs.inserterCursor, fs.inserterPool.Length);
			for (int i = 1; i < num2; i++)
			{
				if (fs.inserterPool[i].id != i || fs.inserterPool[i].insertTarget != entityId)
				{
					continue;
				}
				targetCount++;
				if (fs.inserterPool[i].careNeeds)
				{
					num++;
				}
			}
			return num;
		}
	}

	/// <summary>枢纽 storageId / entityId 登记表 + needs 刷新/分拣器重绑的静态管理器。</summary>
	internal static class InserterNeeds
	{
		/// <summary>
		/// 0.2.0 实机回归（用户拍板）：枢纽仓库的入库完全走原版分拣器逻辑——按筛选格与「自动化输入限制」直接输入，
		/// 不再用 needs 广告驱动（原版 entityNeeds 只有 6 格，会把入库卡在 6 种原料上）。
		/// 需要恢复 needs 行为时把这里改成 true 即可。
		/// </summary>
		internal static readonly bool NeedsEnabled = false;

		private static readonly Dictionary<PlanetFactory, HashSet<int>> hubs = new Dictionary<PlanetFactory, HashSet<int>>();

		private static int errorLogs;

		private static int rebindLogs;

		/// <summary>把枢纽的广告表清零，并让指向它的分拣器回到原版行为（careNeeds=false）。</summary>
		internal static void RestoreVanillaInserters(PlanetFactory factory, int hubEntityId)
		{
			if (factory == null || factory.factorySystem == null || hubEntityId <= 0)
			{
				return;
			}
			if (factory.entityNeeds != null && hubEntityId < factory.entityNeeds.Length && factory.entityNeeds[hubEntityId] != null)
			{
				for (int i = 0; i < factory.entityNeeds[hubEntityId].Length; i++)
				{
					factory.entityNeeds[hubEntityId][i] = 0;
				}
			}
			FactorySystem fs = factory.factorySystem;
			if (fs.inserterPool == null)
			{
				return;
			}
			int num = Mathf.Min(fs.inserterCursor, fs.inserterPool.Length);
			int num2 = 0;
			for (int j = 1; j < num; j++)
			{
				InserterComponent inserterComponent = fs.inserterPool[j];
				if (inserterComponent.id != j || inserterComponent.insertTarget != hubEntityId || !inserterComponent.careNeeds)
				{
					continue;
				}
				inserterComponent.careNeeds = false;
				fs.inserterPool[j] = inserterComponent;
				num2++;
			}
			if (num2 > 0 && rebindLogs++ < 20)
			{
				Plugin.Log.LogDebug($"[needs] 枢纽 {hubEntityId}：{num2} 个分拣器恢复原版入库逻辑（careNeeds=false，广告已清空）");
			}
		}

		/// <summary>H-H3：只处理指定的一台分拣器（不扫全池），用于 SetInserterInsertTarget 的关闭 needs 分支。</summary>
		internal static void ClearCareNeedsForInserter(FactorySystem fs, int inserterId)
		{
			if (fs == null || fs.inserterPool == null || inserterId <= 0 || inserterId >= fs.inserterPool.Length)
			{
				return;
			}
			InserterComponent inserterComponent = fs.inserterPool[inserterId];
			if (inserterComponent.id == inserterId && inserterComponent.careNeeds)
			{
				inserterComponent.careNeeds = false;
				fs.inserterPool[inserterId] = inserterComponent;
			}
		}

		internal static void MarkHub(PlanetFactory factory, int entityId)
		{
			if (factory == null || entityId <= 0)
			{
				return;
			}
			if (!hubs.TryGetValue(factory, out var value))
			{
				value = new HashSet<int>();
				hubs[factory] = value;
			}
			if (value.Add(entityId))
			{
				RebindInserters(factory, entityId);
			}
		}

		internal static void UnmarkHub(PlanetFactory factory, int entityId)
		{
			if (factory != null && hubs.TryGetValue(factory, out var value))
			{
				value.Remove(entityId);
			}
		}

		internal static void ClearAll()
		{
			hubs.Clear();
		}

		internal static void ClearFactory(PlanetFactory factory)
		{
			if (factory != null)
			{
				hubs.Remove(factory);
			}
		}

		internal static bool IsHubTarget(PlanetFactory factory, int entityId)
		{
			return factory != null && entityId > 0 && hubs.TryGetValue(factory, out var value) && value.Contains(entityId);
		}

		/// <summary>把指向某枢纽的分拣器补开 careNeeds，并刷新该枢纽的 needs 表（新建枢纽/读档用）。</summary>
		internal static void RebindInserters(PlanetFactory factory, int hubEntityId)
		{
			if (factory == null || factory.factorySystem == null || hubEntityId <= 0)
			{
				return;
			}
			FactorySystem fs = factory.factorySystem;
			if (fs.inserterPool == null)
			{
				return;
			}
			HubComponent hub = HubRegistry.FindByEntity(factory, hubEntityId);
			if (hub == null)
			{
				return;
			}
			if (!NeedsEnabled)
			{
				RestoreVanillaInserters(factory, hubEntityId);
				return;
			}
			hub.PushNeedsToEntity();
			int num = 0;
			int num2 = Mathf.Min(fs.inserterCursor, fs.inserterPool.Length);
			for (int i = 1; i < num2; i++)
			{
				InserterComponent inserterComponent = fs.inserterPool[i];
				if (inserterComponent.id != i || inserterComponent.insertTarget != hubEntityId || inserterComponent.careNeeds)
				{
					continue;
				}
				inserterComponent.careNeeds = true;
				fs.inserterPool[i] = inserterComponent;
				num++;
			}
			if (num > 0 && rebindLogs++ < 20)
			{
				Plugin.Log.LogDebug($"[needs] 枢纽 {hubEntityId}：为 {num} 个分拣器打开 careNeeds，广告={JoinItems(hub.BuildAdvertisedNeeds())}");
			}
		}

		/// <summary>读档/进图后全量兜底：扫描 inserterPool，找出所有指向枢纽的分拣器并补 careNeeds。</summary>
		internal static void RebindAll(PlanetFactory factory)
		{
			if (factory == null || factory.factorySystem == null)
			{
				return;
			}
			FactorySystem fs = factory.factorySystem;
			if (fs.inserterPool == null)
			{
				return;
			}
			if (!NeedsEnabled)
			{
				// H-H3：读档兜底改为单遍扫描 inserterPool（旧版对每个枢纽各扫一遍 = O(枢纽×分拣器)）。
				int cleared = 0;
				int limit = Mathf.Min(fs.inserterCursor, fs.inserterPool.Length);
				for (int j = 1; j < limit; j++)
				{
					InserterComponent inserterComponent = fs.inserterPool[j];
					if (inserterComponent.id != j || inserterComponent.insertTarget <= 0 || !inserterComponent.careNeeds)
					{
						continue;
					}
					if (!InserterNeeds.IsHubTarget(factory, inserterComponent.insertTarget) && HubRegistry.FindByEntity(factory, inserterComponent.insertTarget) == null)
					{
						continue;
					}
					inserterComponent.careNeeds = false;
					fs.inserterPool[j] = inserterComponent;
					cleared++;
				}
				if (cleared > 0)
				{
					Plugin.Log.LogDebug($"[needs] 读档兜底（单遍）：{cleared} 个指向枢纽的分拣器恢复原版入库逻辑");
				}
				return;
			}
			int num = 0;
			int num2 = Mathf.Min(fs.inserterCursor, fs.inserterPool.Length);
			for (int i = 1; i < num2; i++)
			{
				InserterComponent inserterComponent = fs.inserterPool[i];
				if (inserterComponent.id != i || inserterComponent.insertTarget <= 0)
				{
					continue;
				}
				HubComponent hub = HubRegistry.FindByEntity(factory, inserterComponent.insertTarget);
				if (hub == null)
				{
					continue;
				}
				hub.PushNeedsToEntity();
				if (!inserterComponent.careNeeds)
				{
					inserterComponent.careNeeds = true;
					fs.inserterPool[i] = inserterComponent;
					num++;
				}
			}
			if (num > 0)
			{
				Plugin.Log.LogDebug($"[needs] 读档兜底：为 {num} 个指向枢纽的分拣器补开 careNeeds");
			}
		}

		/// <summary>低频刷新所有枢纽的 needs 广告（主驱动每 60 tick 调一次）。</summary>
		internal static void RefreshAll()
		{
			if (!NeedsEnabled)
			{
				return;
			}
			List<HubComponent> all = HubRegistry.All;
			if (all == null)
			{
				return;
			}
			for (int i = 0; i < all.Count; i++)
			{
				HubComponent hub = all[i];
				if (hub == null || hub.entityId <= 0)
				{
					continue;
				}
				try
				{
					hub.PushNeedsToEntity();
				}
				catch (Exception ex)
				{
					if (errorLogs++ < 5)
					{
						Plugin.Log.LogWarning("[needs] 刷新广告失败：" + ex.Message);
					}
				}
			}
		}

		internal static string JoinItems(int[] array)
		{
			if (array == null || array.Length == 0)
			{
				return "空";
			}
			StringBuilder stringBuilder = new StringBuilder(48);
			for (int i = 0; i < array.Length; i++)
			{
				if (array[i] <= 0)
				{
					continue;
				}
				if (stringBuilder.Length > 0)
				{
					stringBuilder.Append(',');
				}
				stringBuilder.Append(array[i]);
			}
			return stringBuilder.ToString();
		}
	}

	[HarmonyPatch]
	internal static class InserterNeedsPatch
	{
		[HarmonyPatch(typeof(FactorySystem), "SetInserterInsertTarget")]
		[HarmonyPostfix]
		public static void SetInserterInsertTarget_Postfix(FactorySystem __instance, int inserterId, int insertTarget, int offset)
		{
			try
			{
				if (__instance == null || inserterId <= 0 || insertTarget <= 0)
				{
					return;
				}
				PlanetFactory factory = __instance.factory;
				if (factory == null || factory.entityPool == null || insertTarget >= factory.entityPool.Length)
				{
					return;
				}
				if (factory.entityPool[insertTarget].id != insertTarget)
				{
					return;
				}
				HubComponent hub = HubRegistry.FindByEntity(factory, insertTarget);
				if (hub == null)
				{
					return;
				}
				if (!InserterNeeds.NeedsEnabled)
				{
					// H-H3：只清这一台分拣器的 careNeeds，不再每次重绑都全池扫描。
					InserterNeeds.ClearCareNeedsForInserter(__instance, inserterId);
					return;
				}
				hub.PushNeedsToEntity();
				if (__instance.inserterPool != null && inserterId < __instance.inserterPool.Length && __instance.inserterPool[inserterId].id == inserterId && !__instance.inserterPool[inserterId].careNeeds)
				{
					InserterComponent inserterComponent = __instance.inserterPool[inserterId];
					inserterComponent.careNeeds = true;
					__instance.inserterPool[inserterId] = inserterComponent;
					_ = offset;
				}
			}
			catch (Exception ex)
			{
				if (InsertPatchErrors++ < 5)
				{
					Plugin.Log.LogWarning("[needs] SetInserterInsertTarget postfix 失败：" + ex.Message);
				}
			}
		}

		private static int InsertPatchErrors;
	}
}
