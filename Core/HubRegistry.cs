using System;
using System.Collections.Generic;
using System.Diagnostics;

namespace DSPMolecularHub
{
	internal static class HubRegistry
	{
		[Serializable]
		internal class HubSave
		{
			public int entityId;

			public int[] recipes = new int[0];

			/// <summary>0.2.0 实机回归修复：记录 8 个配方槽在 assemblerPool 里的池下标，读档时优先按它重连，避免槽位重连失败导致配方丢失。</summary>
			public int[] slotPoolIds = new int[0];

			/// <summary>0.2.2：8 槽 × 8 输入的喂入等级快照（-1 = 未知）。不存这个的话，读档后
			/// 槽位已满料、喂料器不再补料，饱和槽位推回仓库的积压产物会按 0 点入仓。</summary>
			public int[] feedLevels = new int[0];

			public int[] busItems = new int[0];

			public int[] busCounts = new int[0];
		}

		private static readonly Dictionary<PlanetFactory, Dictionary<int, HubComponent>> byFactory = new Dictionary<PlanetFactory, Dictionary<int, HubComponent>>();

		private static readonly List<HubComponent> all = new List<HubComponent>();

		private static readonly List<int> pendingRemoval = new List<int>();

		public static List<HubComponent> All => all;

		public static void BindEntityNeedsAll()
		{
			for (int num = all.Count - 1; num >= 0; num--)
			{
				HubComponent hubComponent = all[num];
				if (hubComponent != null && hubComponent.Factory != null)
				{
					if (!hubComponent.IsAlive())
					{
						DropQuiet(hubComponent);
					}
					else
					{
						
					}
				}
			}
		}

		public static int CleanupOrphanAssemblers(PlanetFactory factory)
		{
			if (factory == null || factory.factorySystem == null || factory.entityPool == null)
			{
				return 0;
			}
			FactorySystem factorySystem = factory.factorySystem;
			if (factorySystem.assemblerPool == null)
			{
				return 0;
			}
			List<int> list = new List<int>(16);
			for (int i = 0; i < all.Count; i++)
			{
				HubComponent hubComponent = all[i];
				if (hubComponent == null || hubComponent.Factory != factory)
				{
					continue;
				}
				for (int j = 0; j < 8; j++)
				{
					int slotPoolId = hubComponent.GetSlotPoolId(j);
					if (slotPoolId > 0)
					{
						list.Add(slotPoolId);
					}
				}
				int interfacePoolId = hubComponent.InterfacePoolId;
				if (interfacePoolId > 0)
				{
					list.Add(interfacePoolId);
				}
			}
			int num = 0;
			int num2 = Math.Min(factorySystem.assemblerCursor, factorySystem.assemblerPool.Length);
			for (int k = 1; k < num2; k++)
			{
				AssemblerComponent assemblerComponent = factorySystem.assemblerPool[k];
				if (assemblerComponent.id == k && !list.Contains(k))
				{
					int entityId = assemblerComponent.entityId;
					if (assemblerComponent.recipeId > 0 && entityId <= 0)
					{
						// 0.2.0 实机回归修复：带配方的「脱离实体」槽位不再当孤儿删掉——此前这一步会把玩家配方一起删了。
						Plugin.Log.LogDebug($"[cleanup] 保留带配方的游离装配组件：池 {k} recipe={assemblerComponent.recipeId}（等枢纽重连）");
						continue;
					}
					if ((entityId <= 0 || entityId >= factory.entityPool.Length || factory.entityPool[entityId].id <= 0 || factory.entityPool[entityId].assemblerId != k) && (entityId <= 0 || entityId >= factory.entityPool.Length || factory.entityPool[entityId].id <= 0 || factory.entityPool[entityId].protoId != HubConst.RuntimeItemId || FindByEntity(factory, entityId) != null))
					{
						int num3 = ((entityId > 0 && entityId < factory.entityPool.Length) ? factory.entityPool[entityId].protoId : (-1));
						int recipeId = assemblerComponent.recipeId;
						factorySystem.RemoveAssemblerComponent(k);
						num++;
						Plugin.Log.LogDebug($"[cleanup] 删除孤儿装配组件：池 {k} entityId={entityId} proto={num3} recipe={recipeId}（实体并不拥有它，旧版 bug 遗留）");
					}
				}
			}
			if (num > 0)
			{
				Plugin.Log.LogWarning($"[cleanup] 本次共删除 {num} 个孤儿装配组件（它们此前把标志/生产统计写到错误实体上）。");
			}
			return num;
		}

		public static int CleanupDanglingComponents(PlanetFactory factory)
		{
			if (factory == null || factory.factorySystem == null || factory.entityPool == null)
			{
				return 0;
			}
			FactorySystem factorySystem = factory.factorySystem;
			if (factorySystem.assemblerPool == null)
			{
				return 0;
			}
			int num = 0;
			int num2 = Math.Min(factorySystem.assemblerCursor, factorySystem.assemblerPool.Length);
			for (int i = 1; i < num2; i++)
			{
				AssemblerComponent assemblerComponent = factorySystem.assemblerPool[i];
				if (assemblerComponent.id != i)
				{
					continue;
				}
				int entityId = assemblerComponent.entityId;
				if (entityId > 0 && entityId < factory.entityPool.Length && factory.entityPool[entityId].id > 0 && factory.entityPool[entityId].assemblerId != i)
				{
					bool flag;
					try
					{
						ItemProto itemProto = LDB.items.Select(factory.entityPool[entityId].protoId);
						flag = itemProto != null && itemProto.ID == HubConst.RuntimeItemId;
					}
					catch
					{
						flag = false;
					}
					if (!flag)
					{
						factorySystem.RemoveAssemblerComponent(i);
						num++;
					}
				}
			}
			if (num > 0)
			{
				Plugin.Log.LogWarning($"[cleanup] 清理了 {num} 个挂在非枢纽实体上的残留装配组件（旧版拆除 bug 遗留）。");
			}
			return num;
		}

		public static int CleanupStaleForNewEntity(PlanetFactory factory, int entityId)
		{
			if (factory == null || factory.factorySystem == null || factory.entityPool == null)
			{
				return 0;
			}
			if (entityId <= 0 || entityId >= factory.entityPool.Length)
			{
				return 0;
			}
			FactorySystem factorySystem = factory.factorySystem;
			if (factorySystem.assemblerPool == null)
			{
				return 0;
			}
			int assemblerId = factory.entityPool[entityId].assemblerId;
			int num = 0;
			int num2 = Math.Min(factorySystem.assemblerCursor, factorySystem.assemblerPool.Length);
			for (int i = 1; i < num2; i++)
			{
				AssemblerComponent a = factorySystem.assemblerPool[i];
				if (a.id != i || a.entityId != entityId || i == assemblerId || IsOwnedByLiveHub(factory, i))
				{
					continue;
				}
				Player mainPlayer = GameMain.mainPlayer;
				if (mainPlayer != null && (a.recipeId > 0 || a.time > 0 || HasStock(a)))
				{
					try
					{
						factorySystem.TakeBackItems_Assembler(mainPlayer, i);
					}
					catch
					{
					}
				}
				factorySystem.RemoveAssemblerComponent(i);
				num++;
			}
			if (num > 0)
			{
				Plugin.Log.LogWarning($"[cleanup] 新枢纽（实体 {entityId}）落地前清理了 {num} 个同 id 残留装配组件（旧版拆除 bug 遗留，避免继承配方/材料）。");
			}
			return num;
		}

		private static bool HasStock(AssemblerComponent a)
		{
			if (!AnyPositive(a.served) && !AnyPositive(a.incServed))
			{
				return AnyPositive(a.produced);
			}
			return true;
		}

		private static bool AnyPositive(int[] arr)
		{
			if (arr == null)
			{
				return false;
			}
			for (int i = 0; i < arr.Length; i++)
			{
				if (arr[i] > 0)
				{
					return true;
				}
			}
			return false;
		}

		private static bool IsOwnedByLiveHub(PlanetFactory factory, int poolId)
		{
			for (int i = 0; i < all.Count; i++)
			{
				HubComponent hubComponent = all[i];
				if (hubComponent == null || hubComponent.Factory != factory)
				{
					continue;
				}
				for (int j = 0; j < 8; j++)
				{
					if (hubComponent.GetSlotPoolId(j) == poolId)
					{
						return true;
					}
				}
				if (hubComponent.InterfacePoolId == poolId)
				{
					return true;
				}
			}
			return false;
		}

		public static void DropQuiet(HubComponent hub)
		{
			if (hub != null)
			{
				PlanetFactory factory = hub.Factory;
				if (factory != null && byFactory.TryGetValue(factory, out var value) && value.TryGetValue(hub.entityId, out var value2) && value2 == hub)
				{
					value.Remove(hub.entityId);
				}
				all.Remove(hub);
				InserterNeeds.UnmarkHub(factory, hub.entityId);
			}
		}

		/// <summary>按 storageId 找枢纽（原版仓库窗口拦截用）。</summary>
		public static HubComponent FindByStorageId(PlanetFactory factory, int storageId)
		{
			if (factory == null || storageId <= 0 || factory.entityPool == null)
			{
				return null;
			}
			for (int i = 0; i < all.Count; i++)
			{
				HubComponent hubComponent = all[i];
				if (hubComponent == null || hubComponent.Factory != factory)
				{
					continue;
				}
				int entityId = hubComponent.entityId;
				if (entityId > 0 && entityId < factory.entityPool.Length && factory.entityPool[entityId].id == entityId && factory.entityPool[entityId].storageId == storageId)
				{
					return hubComponent;
				}
			}
			return null;
		}

		public static HubComponent FindByEntity(PlanetFactory factory, int entityId)
		{
			if (factory == null || entityId <= 0)
			{
				return null;
			}
			if (factory.entityPool == null || entityId >= factory.entityPool.Length)
			{
				return null;
			}
			if (factory.entityPool[entityId].id <= 0)
			{
				return null;
			}
			if (byFactory.TryGetValue(factory, out var value) && value.TryGetValue(entityId, out var value2) && value2 != null)
			{
				if (value2.IsAlive())
				{
					return value2;
				}
				value.Remove(entityId);
				all.Remove(value2);
			}
			if (!IsHubBuilding(factory, entityId))
			{
				return null;
			}
			return EnsureHub(factory, entityId);
		}

		public static bool IsHubEntity(PlanetFactory factory, int entityId)
		{
			return FindByEntity(factory, entityId) != null;
		}

		public static bool IsHubBuilding(PlanetFactory factory, int entityId)
		{
			ItemProto itemProto = LDB.items.Select(factory.entityPool[entityId].protoId);
			if (itemProto != null)
			{
				return itemProto.ID == HubConst.RuntimeItemId;
			}
			return false;
		}

		public static HubComponent EnsureHub(PlanetFactory factory, int entityId)
		{
			if (factory == null || entityId <= 0)
			{
				return null;
			}
			if (factory.entityPool == null || entityId >= factory.entityPool.Length)
			{
				return null;
			}
			if (factory.entityPool[entityId].id <= 0)
			{
				return null;
			}
			if (factory.factorySystem == null)
			{
				return null;
			}
			if (!IsHubBuilding(factory, entityId))
			{
				return null;
			}
			if (!byFactory.TryGetValue(factory, out var value))
			{
				value = new Dictionary<int, HubComponent>();
				byFactory[factory] = value;
			}
			if (value.TryGetValue(entityId, out var value2) && value2 != null)
			{
				if (value2.IsAlive())
				{
					return value2;
				}
				value.Remove(entityId);
				all.Remove(value2);
			}
			value2 = new HubComponent();
			value2.entityId = entityId;
			value[entityId] = value2;
			try
			{
				value2.Init(factory);
			}
			catch (Exception ex)
			{
				Plugin.Log.LogError("枢纽初始化异常：" + ex);
			}
			if (!all.Contains(value2))
			{
				all.Add(value2);
			}
			InserterNeeds.MarkHub(factory, entityId);
			return value2;
		}

		public static void RemoveEntity(PlanetFactory factory, int entityId)
		{
			if (factory != null && byFactory.TryGetValue(factory, out var value) && value.TryGetValue(entityId, out var value2) && value2 != null)
			{
				try
				{
					value2.OnRemoved(factory);
				}
				catch (Exception ex)
				{
					Plugin.Log.LogError("枢纽拆除异常：" + ex);
				}
				value.Remove(entityId);
				all.Remove(value2);
				InserterNeeds.UnmarkHub(factory, entityId);
			}
		}

		public static void ClearFactory(PlanetFactory factory)
		{
			if (factory == null || !byFactory.TryGetValue(factory, out var value))
			{
				return;
			}
			foreach (KeyValuePair<int, HubComponent> item in value)
			{
				if (item.Value != null)
				{
					all.Remove(item.Value);
				}
			}
			byFactory.Remove(factory);
			InserterNeeds.ClearFactory(factory);
		}

		public static void ClearAll()
		{
			foreach (KeyValuePair<PlanetFactory, Dictionary<int, HubComponent>> item in byFactory)
			{
				foreach (KeyValuePair<int, HubComponent> item2 in item.Value)
				{
					if (item2.Value != null)
					{
						all.Remove(item2.Value);
					}
				}
			}
			byFactory.Clear();
			all.Clear();
			InserterNeeds.ClearAll();
		}

		public static int CountIn(PlanetFactory factory)
		{
			if (factory == null || !byFactory.TryGetValue(factory, out var value))
			{
				return 0;
			}
			return value.Count;
		}

		private static string KeyFor(int planetIndex)
		{
			try
			{
				return "seed" + ((GameMain.data != null && GameMain.data.gameDesc != null) ? GameMain.data.gameDesc.galaxySeed : 0) + "-planet" + planetIndex;
			}
			catch
			{
			}
			return "default";
		}

		private static int PlanetIndexOf(PlanetFactory factory)
		{
			try
			{
				return (factory != null && factory.planet != null) ? factory.planet.index : (-1);
			}
			catch
			{
				return -1;
			}
		}

		public static void Save(PlanetFactory factory, string saveFilePath)
		{
			try
			{
				if (factory == null)
				{
					return;
				}
				int num = PlanetIndexOf(factory);
				string text = KeyFor(num);
				// 0.2.0 实机回归修复：存档前先扫描全工厂，把没点开过的枢纽也登记进来，否则它们的配方会漏存。
				if (factory.entityPool != null && factory.factorySystem != null)
				{
					int num3 = Math.Min(factory.entityCursor, factory.entityPool.Length);
					for (int i = 1; i < num3; i++)
					{
						if (factory.entityPool[i].id == i && factory.entityPool[i].protoId == HubConst.RuntimeItemId)
						{
							EnsureHub(factory, i);
						}
					}
				}
				List<HubSave> list = new List<HubSave>();
				if (byFactory.TryGetValue(factory, out var value) && value != null)
				{
					foreach (KeyValuePair<int, HubComponent> item in value)
					{
						HubComponent value2 = item.Value;
						if (value2 != null)
						{
							HubSave hubSave = new HubSave();
							hubSave.entityId = item.Key;
							hubSave.recipes = value2.ExportRecipes();
							hubSave.slotPoolIds = value2.ExportSlotPoolIds();
							hubSave.feedLevels = value2.ExportSlotFeedLevels();
							hubSave.busItems = new int[0]; hubSave.busCounts = new int[0];
							list.Add(hubSave);
						}
					}
				}
				bool flag = false;
				if (!string.IsNullOrEmpty(saveFilePath))
				{
					HubSaveStore.PlanetSection planetSection = new HubSaveStore.PlanetSection();
					planetSection.planetIndex = num;
					planetSection.key = text;
					planetSection.hubs = list;
					flag = HubSaveStore.SaveTrailer(saveFilePath, planetSection);
				}
				Plugin.Log.LogDebug(string.Format("枢纽存档已写入（{0} 台，planet={1}，key={2}，存档附加数据={3}）。", list.Count, num, text, flag ? "成功" : "未写入"));
			}
			catch (Exception ex)
			{
				Plugin.Log.LogError("枢纽存档写入失败：" + ex);
			}
		}

		public static void ApplySaved(PlanetFactory factory)
		{
			try
			{
				if (factory == null)
				{
					return;
				}
				int num = PlanetIndexOf(factory);
				HubSaveStore.PlanetSection planetSection = HubSaveStore.PendingSection(num);
				if (planetSection == null || planetSection.key != KeyFor(num))
				{
					return;
				}
				List<HubSave> list = planetSection.hubs ?? new List<HubSave>();
				int num2 = 0;
				for (int i = 0; i < list.Count; i++)
				{
					HubSave hubSave = list[i];
					if (hubSave != null && hubSave.entityId > 0)
					{
						HubComponent hubComponent = EnsureHub(factory, hubSave.entityId);
						if (hubComponent != null)
						{
							hubComponent.AdoptSlotPoolIds(hubSave.slotPoolIds);
							hubComponent.ImportRecipes(hubSave.recipes);
							// 0.2.2：恢复喂入等级快照。旧存档没有这个字段（空数组）时保持“未知”，
							// 由 HubFeeder.SlotInputLevel 从 served/incServed 回退推导。
							hubComponent.AdoptSlotFeedLevels(hubSave.feedLevels);
							if (hubSave.busItems != null && hubSave.busCounts != null && hubSave.busItems.Length > 0)
							{
								hubComponent.ImportLegacyBus(hubSave.busItems, hubSave.busCounts);
							}
							num2++;
						}
					}
				}
				if (num2 > 0)
				{
					Plugin.Log.LogDebug($"已从存档附加数据恢复 {num2} 台配置（planet={num}）。");
				}
			}
			catch (Exception ex)
			{
				Plugin.Log.LogError("枢纽存档套用失败：" + ex);
			}
		}
	}
}
