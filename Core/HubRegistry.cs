using System;
using System.Collections.Generic;
using DSPCore;

namespace DSPMolecularHub
{
	/// <summary>
	/// 枢纽运行期索引。权威状态是 DSPCore 的 CoreFactoryComponent（HubComponent），
	/// 由 DSPCore.EntityLifecycle 自动挂载、持久化与移除；这里只维护按工厂/实体的稀疏镜像供 UI、
	/// 分配器与分拣器逻辑快速遍历，不再负责创建组件或写存档尾块。
	/// </summary>
	internal static class HubRegistry
	{
		private static readonly Dictionary<PlanetFactory, Dictionary<int, HubComponent>> byFactory = new Dictionary<PlanetFactory, Dictionary<int, HubComponent>>();

		private static readonly List<HubComponent> all = new List<HubComponent>();

		public static List<HubComponent> All => all;

		internal static void HandleComponentAdded(HubComponent hub)
		{
			if (hub == null)
			{
				return;
			}
			PlanetFactory factory = hub.Factory;
			int id = hub.EntityId;
			if (factory == null || id <= 0)
			{
				Plugin.Log.LogError("DSPCore 枢纽组件上下文无效：factory=" + (factory != null) + " entity=" + id);
				return;
			}
			hub.entityId = id;
			Register(hub);
			try
			{
				hub.CompleteInitialization();
			}
			catch (Exception ex)
			{
				Plugin.Log.LogError("枢纽 DSPCore 组件初始化异常（实体 " + id + "）：" + ex);
			}
			try
			{
				InserterNeeds.MarkHub(factory, id);
			}
			catch (Exception ex2)
			{
				Plugin.Log.LogWarning("登记枢纽 needs 注入失败（实体 " + id + "）：" + ex2.Message);
			}
		}

		internal static void HandleComponentRemoved(HubComponent hub)
		{
			if (hub == null)
			{
				return;
			}
			PlanetFactory factory = hub.Factory;
			int id = hub.EntityId > 0 ? hub.EntityId : hub.entityId;
			try
			{
				// 旧版拆除逻辑：退还槽位/仓库物品，回收游离装配组件。
				hub.OnRemoved(factory);
			}
			catch (Exception ex)
			{
				Plugin.Log.LogError("枢纽 DSPCore 组件拆除异常（实体 " + id + "）：" + ex);
			}
			try
			{
				hub.ClearImportedState();
			}
			catch
			{
			}
			RemoveFromIndex(hub, factory, id);
			try
			{
				InserterNeeds.UnmarkHub(factory, id);
			}
			catch (Exception ex2)
			{
				Plugin.Log.LogWarning("注销枢纽 needs 注入失败（实体 " + id + "）：" + ex2.Message);
			}
		}

		private static void Register(HubComponent hub)
		{
			PlanetFactory factory = hub.Factory;
			int id = hub.entityId;
			if (factory == null || id <= 0)
			{
				return;
			}
			if (!byFactory.TryGetValue(factory, out Dictionary<int, HubComponent> value) || value == null)
			{
				value = new Dictionary<int, HubComponent>();
				byFactory[factory] = value;
			}
			if (value.TryGetValue(id, out HubComponent existing) && existing != null && !ReferenceEquals(existing, hub))
			{
				all.Remove(existing);
			}
			value[id] = hub;
			if (!all.Contains(hub))
			{
				all.Add(hub);
			}
		}

		private static void RemoveFromIndex(HubComponent hub, PlanetFactory factory, int entityId)
		{
			if (factory != null && byFactory.TryGetValue(factory, out Dictionary<int, HubComponent> value) && value != null)
			{
				if (value.TryGetValue(entityId, out HubComponent mapped) && ReferenceEquals(mapped, hub))
				{
					value.Remove(entityId);
				}
				if (value.Count == 0)
				{
					byFactory.Remove(factory);
				}
			}
			all.Remove(hub);
		}

		/// <summary>找存活枢纽；缺失时只从 DSPCore 组件注册表取回，绝不再手工 new 一个旁路组件。</summary>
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
				}
			}
		}

		public static void DropQuiet(HubComponent hub)
		{
			if (hub != null)
			{
				PlanetFactory factory = hub.Factory;
				int id = hub.entityId;
				RemoveFromIndex(hub, factory, id);
				try
				{
					InserterNeeds.UnmarkHub(factory, id);
				}
				catch
				{
				}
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
			if (byFactory.TryGetValue(factory, out Dictionary<int, HubComponent> value) && value.TryGetValue(entityId, out HubComponent hub) && hub != null)
			{
				if (hub.IsAlive())
				{
					return hub;
				}
				value.Remove(entityId);
				all.Remove(hub);
				InserterNeeds.UnmarkHub(factory, entityId);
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
			try
			{
				if (factory == null || factory.entityPool == null || entityId <= 0 || entityId >= factory.entityPool.Length)
				{
					return false;
				}
				if (factory.entityPool[entityId].id != entityId)
				{
					return false;
				}
				ItemProto itemProto = LDB.items.Select(factory.entityPool[entityId].protoId);
				return itemProto != null && itemProto.ID == HubConst.RuntimeItemId;
			}
			catch
			{
				return false;
			}
		}

		/// <summary>
		/// 取回 DSPCore 自动挂载的枢纽组件。读档时组件由 DSPCore.EntityLifecycle.Import 创建并恢复；
		/// 旧版 .dsv 尾块存档没有该组件（明确不迁移），原版仓库建筑保持普通仓库行为。
		/// </summary>
		public static HubComponent EnsureHub(PlanetFactory factory, int entityId)
		{
			if (factory == null || entityId <= 0)
			{
				return null;
			}
			if (!IsHubBuilding(factory, entityId))
			{
				return null;
			}
			if (!DSPCore.GameExtensions.TryGetComponent<HubComponent>(factory, entityId, out HubComponent hub) || hub == null)
			{
				return null;
			}
			hub.entityId = entityId;
			if (byFactory.TryGetValue(factory, out Dictionary<int, HubComponent> value) && value.TryGetValue(entityId, out HubComponent mapped) && ReferenceEquals(mapped, hub))
			{
				return hub;
			}
			if (!hub.IsAlive())
			{
				RemoveFromIndex(hub, factory, entityId);
				return null;
			}
			Register(hub);
			// UI 关闭时可能清过运行期镜像（例如 UIRoot.CloseGameUI），重新接回后补登记 needs。
			try
			{
				InserterNeeds.MarkHub(factory, entityId);
			}
			catch (Exception ex)
			{
				Plugin.Log.LogWarning("重新登记枢纽 needs 注入失败（实体 " + entityId + "）：" + ex.Message);
			}
			return hub;
		}

		public static void ClearFactory(PlanetFactory factory)
		{
			if (factory == null || !byFactory.TryGetValue(factory, out Dictionary<int, HubComponent> value) || value == null)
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
				if (item.Value == null)
				{
					continue;
				}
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
			if (factory == null || !byFactory.TryGetValue(factory, out Dictionary<int, HubComponent> value) || value == null)
			{
				return 0;
			}
			return value.Count;
		}
	}
}
