using System;
using UnityEngine;

namespace DSPMolecularHub
{
	/// <summary>
	/// P1（仓库化）：枢纽 = 60 格仓库 + 8 个脱离实体的装配槽。
	/// 本文件负责“取料/放料/背压/退还”与 UI 需要的库存视图，取代旧的内部总线（bus[]/needs）。
	/// 约定：
	/// 1) 所有 storage.grids 改动都在 lock(StorageMutex(st)) 内；
	/// 2) 直接改过 grids 后必须 st.lastFullItem = -1，否则分拣器 InsertInto 会一直跳过该仓库；
	/// 3) 产物优先回仓库，仓库满就留在槽位 formed 背压，绝不丢弃。
	/// </summary>
	internal sealed partial class HubComponent
	{
		private readonly object feederMutexFallback = new object();

		private int feederTickLogs;

		// ===== 驱动 =====

		/// <summary>主驱动每 tick 调用：先给 8 个槽位补料，再把槽位产物推进仓库。返回本 tick 入库数量。</summary>
		public int StorageTick()
		{
			StorageComponent st = EnsureStorage();
			FactorySystem fs = ((factory != null) ? factory.factorySystem : null);
			if (st == null || fs == null)
			{
				return 0;
			}
			int num = 0;
			lock (StorageMutex(st))
			{
				for (int i = 0; i < slotIds.Length; i++)
				{
					if (!TryGetSlotRef(fs, i, out var slot) || slot.recipeId == 0 || slot.recipeExecuteData == null)
					{
						continue;
					}
					FeedSlotFromStorage(st, i, ref slot);
					num += PushSlotProductsToStorage(st, i, ref slot);
				}
				st.lastFullItem = -1;
			}
			if (feederTickLogs < 3)
			{
				feederTickLogs++;
				Plugin.Log.LogInfo($"[P1] 仓库驱动 tick：实体 {entityId}，size={st.size}，本 tick 入库 {num}");
			}
			return num;
		}

		/// <summary>取 storage 实体对应的工厂互斥量；传送带/分拣器等实体的 entityMutexs 项为 null，需要兜底锁。</summary>
		private object StorageMutex(StorageComponent st)
		{
			if (factory != null && factory.entityMutexs != null && st != null)
			{
				int num = st.entityId;
				if (num > 0 && num < factory.entityMutexs.Length && factory.entityMutexs[num] != null)
				{
					return factory.entityMutexs[num];
				}
			}
			return feederMutexFallback;
		}

		private void FeedSlotFromStorage(StorageComponent st, int index, ref AssemblerComponent slot)
		{
			int[] requires = slot.recipeExecuteData.requires;
			int[] requireCounts = slot.recipeExecuteData.requireCounts;
			if (requires == null || slot.served == null)
			{
				return;
			}
			bool flag = false;
			for (int i = 0; i < requires.Length && i < slot.served.Length; i++)
			{
				int num = requires[i];
				if (num <= 0)
				{
					continue;
				}
				int num2 = ServedHoldSizeAt(requireCounts, i) - slot.served[i];
				if (num2 <= 0)
				{
					continue;
				}
				int inc;
				int num3 = st.TakeItem(num, num2, out inc);
				if (num3 <= 0)
				{
					continue;
				}
				slot.served[i] += num3;
				if (slot.incServed != null && i < slot.incServed.Length)
				{
					slot.incServed[i] += inc;
				}
				flag = true;
			}
			if (flag)
			{
				WriteSlot(factory.factorySystem, index, ref slot);
			}
		}

		/// <summary>产物只写进它自己的筛选格：没筛选格就返回 0，由调用方把产物留在机器缓存里让生产自动停机。</summary>
		private int AddProductToFilteredGrid(StorageComponent st, int itemId, int count)
		{
			if (st == null || st.grids == null || itemId <= 0 || count <= 0)
			{
				return 0;
			}
			lock (StorageMutex(st))
			{
				int num = Mathf.Min(st.size, st.grids.Length);
				for (int i = 0; i < num; i++)
				{
					if (st.grids[i].filter != itemId)
					{
						continue;
					}
					int num2 = ((st.grids[i].stackSize > 0) ? st.grids[i].stackSize : 1);
					if (st.grids[i].count >= num2)
					{
						continue;
					}
					int num3 = Mathf.Min(count, num2 - st.grids[i].count);
					st.grids[i].itemId = itemId;
					st.grids[i].count += num3;
					st.lastFullItem = -1;
					st.NotifyStorageChange();
					return num3;
				}
			}
			return 0;
		}

		private int PushSlotProductsToStorage(StorageComponent st, int index, ref AssemblerComponent slot)
		{
			int[] products = slot.recipeExecuteData.products;
			if (products == null || slot.produced == null)
			{
				return 0;
			}
			int num = 0;
			for (int i = 0; i < products.Length && i < slot.produced.Length; i++)
			{
				int num2 = products[i];
				int num3 = slot.produced[i];
				if (num2 <= 0 || num3 <= 0)
				{
					continue;
				}
				int num4 = AddProductToFilteredGrid(st, num2, num3);
				if (num4 <= 0)
				{
					// 用户要求（0.2.0 实机回归）：产物只能进它自己的筛选格；写不进去就留在槽位（机器缓存），
					// 由原版逻辑让生产自动停机，绝不挤占未筛选格。
					continue;
				}
				slot.produced[i] -= num4;
				num += num4;
			}
			if (num > 0)
			{
				WriteSlot(factory.factorySystem, index, ref slot);
			}
			return num;
		}

		// ===== 仓库读写原语 =====

		private int CountGrids(StorageComponent st, int itemId)
		{
			if (st == null || st.grids == null || itemId <= 0)
			{
				return 0;
			}
			int num = 0;
			int num2 = Mathf.Min(st.size, st.grids.Length);
			for (int i = 0; i < num2; i++)
			{
				if (st.grids[i].count > 0 && st.grids[i].itemId == itemId)
				{
					num += st.grids[i].count;
				}
			}
			return num;
		}

		private int TakeFromStorage(int itemId, int max, out int inc)
		{
			inc = 0;
			if (itemId <= 0 || max <= 0)
			{
				return 0;
			}
			StorageComponent st = EnsureStorage();
			if (st == null)
			{
				return 0;
			}
			lock (StorageMutex(st))
			{
				int num = st.TakeItem(itemId, max, out inc);
				if (num > 0)
				{
					st.lastFullItem = -1;
				}
				return num;
			}
		}

		private int AddToStorage(int itemId, int count, int inc)
		{
			if (itemId <= 0 || count <= 0)
			{
				return 0;
			}
			StorageComponent st = EnsureStorage();
			if (st == null)
			{
				return 0;
			}
			lock (StorageMutex(st))
			{
				int remainInc;
				int num = st.AddItem(itemId, count, inc, out remainInc, false);
				if (num > 0)
				{
					st.lastFullItem = -1;
				}
				return num;
			}
		}

		// ===== UI / 分拣器接口（统一按仓库语义） =====

		/// <summary>某物品当前可用库存 = 仓库格 + 各槽位已备料但尚未消耗的量。</summary>
		public int GetHubStock(int itemId)
		{
			return HubBuffered(itemId);
		}

		private int HubBuffered(int itemId)
		{
			int num = 0;
			if (itemId > 0)
			{
				StorageComponent st = EnsureStorage();
				if (st != null)
				{
					lock (StorageMutex(st))
					{
						num += CountGrids(st, itemId);
					}
				}
			}
			FactorySystem fs = ((factory != null) ? factory.factorySystem : null);
			if (fs == null)
			{
				return num;
			}
			for (int i = 0; i < slotIds.Length; i++)
			{
				if (!TryGetSlotRef(fs, i, out var slot) || slot.recipeExecuteData == null || slot.served == null)
				{
					continue;
				}
				int[] requires = slot.recipeExecuteData.requires;
				if (requires == null)
				{
					continue;
				}
				for (int j = 0; j < requires.Length && j < slot.served.Length; j++)
				{
					if (requires[j] == itemId)
					{
						num += slot.served[j];
					}
				}
			}
			return num;
		}

		/// <summary>UI 产物列表：槽位里的产出 + 仓库里同种物品（产物已推进仓库，这样显示才有意义）。</summary>
		public int CollectProducts(int[] items, int[] counts, int max)
		{
			if (items == null || counts == null || max <= 0 || items.Length < max || counts.Length < max)
			{
				return 0;
			}
			FactorySystem fs = ((factory != null) ? factory.factorySystem : null);
			int num = 0;
			if (fs != null)
			{
				for (int i = 0; i < slotIds.Length; i++)
				{
					if (!TryGetSlotRef(fs, i, out var slot) || slot.recipeExecuteData == null || slot.produced == null)
					{
						continue;
					}
					int[] products = slot.recipeExecuteData.products;
					if (products == null)
					{
						continue;
					}
					int num2 = Mathf.Min(products.Length, slot.produced.Length);
					for (int j = 0; j < num2; j++)
					{
						int num3 = products[j];
						if (num3 <= 0)
						{
							continue;
						}
						int num4 = IndexOf(items, num, num3);
						if (num4 < 0)
						{
							if (num >= max)
							{
								continue;
							}
							num4 = num;
							items[num4] = num3;
							counts[num4] = 0;
							num++;
						}
						counts[num4] += slot.produced[j];
					}
				}
			}
			StorageComponent st = EnsureStorage();
			if (st != null)
			{
				lock (StorageMutex(st))
				{
					for (int k = 0; k < num; k++)
					{
						counts[k] += CountGrids(st, items[k]);
					}
				}
			}
			for (int l = num; l < max; l++)
			{
				items[l] = 0;
				counts[l] = 0;
			}
			return num;
		}

		/// <summary>UI 需要的原料种数（同时刷新 uiReqTypes/uiUnadvExternalIds 等统计）。</summary>
		public int RequiredInputTypeCount()
		{
			uiReqTypeCount = 0;
			uiAllInputCount = 0;
			uiExternalInputCount = 0;
			uiUnadvExternalCount = 0;
			FactorySystem fs = ((factory != null) ? factory.factorySystem : null);
			if (fs != null)
			{
				for (int i = 0; i < slotIds.Length; i++)
				{
					if (!TryGetSlotRef(fs, i, out var slot) || slot.recipeExecuteData == null)
					{
						continue;
					}
					int[] requires = slot.recipeExecuteData.requires;
					if (requires == null)
					{
						continue;
					}
					for (int j = 0; j < requires.Length; j++)
					{
						int num = requires[j];
						if (num > 0 && uiReqTypeCount < uiReqTypes.Length && !Contains(uiReqTypes, uiReqTypeCount, num))
						{
							uiReqTypes[uiReqTypeCount++] = num;
						}
					}
				}
			}
			uiAllInputCount = uiReqTypeCount;
			StorageComponent st = EnsureStorage();
			for (int k = 0; k < uiReqTypeCount; k++)
			{
				int num2 = uiReqTypes[k];
				if (IsSlotProductItem(num2))
				{
					continue;
				}
				uiExternalInputCount++;
				int num3 = 0;
				if (st != null)
				{
					lock (StorageMutex(st))
					{
						num3 = CountGrids(st, num2);
					}
				}
				if (num3 <= 0 && uiUnadvExternalCount < uiUnadvExternalIds.Length)
				{
					uiUnadvExternalIds[uiUnadvExternalCount++] = num2;
				}
			}
			return uiReqTypeCount;
		}

		/// <summary>把原料种类拷给 UI（最多 max 个）。</summary>
		public int FillRequiredInputs(int[] items, int max)
		{
			if (items == null || max <= 0)
			{
				return 0;
			}
			RequiredInputTypeCount();
			int num = Mathf.Min(Mathf.Min(max, uiReqTypeCount), items.Length);
			for (int i = 0; i < num; i++)
			{
				items[i] = uiReqTypes[i];
			}
			return num;
		}

		/// <summary>该物品是否是“枢纽需要的原料”（UI 用来判断要不要显示为可投放）。</summary>
		public bool IsAdvertisedItem(int itemId)
		{
			if (itemId <= 0)
			{
				return false;
			}
			RequiredInputTypeCount();
			return IndexOf(uiReqTypes, uiReqTypeCount, itemId) >= 0 && !IsSlotProductItem(itemId);
		}

				/// <summary>缺料的外部输入（UI 用来提示优先级/需求）。</summary>
		public int GetUnadvertisedExternalInputs(int[] arr, int max)
		{
			if (arr == null || max <= 0)
			{
				return 0;
			}
			RequiredInputTypeCount();
			int num = Mathf.Min(Mathf.Min(max, uiUnadvExternalCount), arr.Length);
			for (int i = 0; i < num; i++)
			{
				arr[i] = uiUnadvExternalIds[i];
			}
			return num;
		}

		
public int TakeProductStock(int itemId, int max)
		{
			int num = TakeFromStorage(itemId, max, out var _);
			if (num >= max)
			{
				return num;
			}
			FactorySystem fs = ((factory != null) ? factory.factorySystem : null);
			StorageComponent st = EnsureStorage();
			if (fs == null || st == null)
			{
				return num;
			}
			for (int i = 0; i < slotIds.Length && num < max; i++)
			{
				if (!TryGetSlotRef(fs, i, out var slot) || slot.recipeExecuteData == null || slot.produced == null)
				{
					continue;
				}
				int[] products = slot.recipeExecuteData.products;
				if (products == null)
				{
					continue;
				}
				for (int j = 0; j < products.Length && j < slot.produced.Length && num < max; j++)
				{
					if (products[j] != itemId || slot.produced[j] <= 0)
					{
						continue;
					}
					int num2 = Mathf.Min(slot.produced[j], max - num);
					// 槽位产出的 inc 记在 slot.inc/incServed 体系里，这里按原样并入仓库再取出会打乱比例，直接用 0 交付。
					int num3 = AddToStorage(itemId, num2, 0);
					if (num3 > 0)
					{
						slot.produced[j] -= num3;
						num += num3;
						WriteSlot(fs, i, ref slot);
					}
				}
			}
			return num;
		}

		/// <summary>UI：取走某种原料（先取仓库，再取槽位已备料）。</summary>
		public int TakeStock(int itemId, int max)
		{
			int num = TakeFromStorage(itemId, max, out var inc);
			if (num > 0)
			{
				// TakeFromStorage 已经从仓库扣掉了，缺 inc 记录只影响后续文本显示，这里直接合并。
				_ = inc;
			}
			if (num >= max)
			{
				return num;
			}
			FactorySystem fs = ((factory != null) ? factory.factorySystem : null);
			if (fs == null)
			{
				return num;
			}
			StorageComponent st = EnsureStorage();
			for (int i = 0; i < slotIds.Length && num < max; i++)
			{
				if (!TryGetSlotRef(fs, i, out var slot) || slot.recipeExecuteData == null || slot.served == null)
				{
					continue;
				}
				int[] requires = slot.recipeExecuteData.requires;
				if (requires == null)
				{
					continue;
				}
				for (int j = 0; j < requires.Length && j < slot.served.Length && num < max; j++)
				{
					if (requires[j] != itemId || slot.served[j] <= 0)
					{
						continue;
					}
					int num2 = Mathf.Min(slot.served[j], max - num);
					int num3 = ((st != null) ? AddToStorage(itemId, num2, 0) : 0);
					if (num3 <= 0)
					{
						break;
					}
					slot.served[j] -= num3;
					num += num3;
					WriteSlot(fs, i, ref slot);
				}
			}
			return num;
		}

				/// <summary>UI：把没能塞进背包的物品退回枢纽仓库（返回实际接收数量）。</summary>
		public int GiveBack(int itemId, int count)
		{
			if (itemId <= 0 || count <= 0)
			{
				return 0;
			}
			return AddToStorage(itemId, count, 0);
		}

		// ===== 生命周期 =====

		/// <summary>枢纽实体就绪/读档后调用：挂仓库组件、复用已有槽位、补建缺失槽位。</summary>
		public void Init(PlanetFactory planet)
		{
			factory = planet;
			if (factory == null || factory.factorySystem == null)
			{
				return;
			}
			if (entityId > 0 && factory.entityPool != null && entityId < factory.entityPool.Length)
			{
				hubPcId = factory.entityPool[entityId].powerConId;
			}
			EnsureStorage();
			ReuseExistingSlots();
			for (int i = 0; i < slotIds.Length; i++)
			{
				EnsureSlot(i);
			}
			DetachEntityAssembler();
			ApplyHubEnergyDeclaration();
			DetectExternalRecipeChanges();
			string allocErr;
			if (!TryRebuildAllocation(out allocErr) && !string.IsNullOrEmpty(allocErr))
			{
				Plugin.Log.LogWarning($"[alloc] 实体 {entityId} 初始化时重建分配失败：" + allocErr);
			}
			LogInitDiag("init");
		}

		/// <summary>复用读档时已存在、但还挂在实体上的装配组件，避免每次读档都新建 8 个组件。</summary>
		private void ReuseExistingSlots()
		{
			FactorySystem fs = ((factory != null) ? factory.factorySystem : null);
			if (fs == null || fs.assemblerPool == null)
			{
				return;
			}
			for (int i = 1; i < Mathf.Min(fs.assemblerCount, fs.assemblerPool.Length); i++)
			{
				if (fs.assemblerPool[i].id != i || IsSlotRegistered(i))
				{
					continue;
				}
				bool flag = fs.assemblerPool[i].entityId == entityId;
				if (!flag && HubConst.StorageMode)
				{
					flag = fs.assemblerPool[i].entityId == 0 && fs.assemblerPool[i].pcId == hubPcId;
				}
				if (!flag)
				{
					continue;
				}
				int num = Array.IndexOf(slotIds, 0);
				if (num < 0)
				{
					return;
				}
				if (fs.assemblerPool[i].entityId > 0 && fs.assemblerPool[i].entityId < factory.entityPool.Length)
				{
					factory.entityPool[fs.assemblerPool[i].entityId].assemblerId = 0;
				}
				slotIds[num] = i;
				lastSeenRecipe[num] = fs.assemblerPool[i].recipeId;
				fs.assemblerPool[i].entityId = 0;
				fs.assemblerPool[i].pcId = hubPcId;
			}
		}

		private bool IsSlotRegistered(int poolId)
		{
			for (int i = 0; i < slotIds.Length; i++)
			{
				if (slotIds[i] == poolId)
				{
					return true;
				}
			}
			return false;
		}

		/// <summary>枢纽被删除时调用：先把物品全部退给玩家，再回收槽位组件。</summary>
		public void OnRemoved(PlanetFactory planet)
		{
			FactorySystem fs = ((planet != null) ? planet.factorySystem : null);
			try
			{
				RefundAllToPlayer(fs);
			}
			catch (Exception ex)
			{
				Plugin.Log.LogWarning("[P1] 拆除枢纽退还物品失败（可能部分丢失）：" + ex);
			}
			if (fs != null)
			{
				for (int i = 0; i < slotIds.Length; i++)
				{
					if (slotIds[i] > 0)
					{
						fs.RemoveAssemblerComponent(slotIds[i]);
						slotIds[i] = 0;
					}
				}
			}
			try
			{
				if (factory != null && factory.entityPool != null && entityId > 0 && entityId < factory.entityPool.Length)
				{
					factory.entityPool[entityId].assemblerId = 0;
				}
			}
			catch
			{
			}
			factory = null;
		}

		public void Free()
		{
			factory = null;
			hubPcId = 0;
			storage = null;
			if (slotIds != null)
			{
				Array.Clear(slotIds, 0, slotIds.Length);
			}
			if (lastSeenRecipe != null)
			{
				Array.Clear(lastSeenRecipe, 0, lastSeenRecipe.Length);
			}
		}

		/// <summary>仓库是否还有空格（自检复用枢纽前判断，避免复用满仓枢纽导致背压假死）。</summary>
		public bool HasFreeGrid()
		{
			StorageComponent st = EnsureStorage();
			if (st == null || st.grids == null)
			{
				return false;
			}
			int num = Mathf.Min(st.size, st.grids.Length);
			for (int i = 0; i < num; i++)
			{
				if (st.grids[i].count <= 0)
				{
					return true;
				}
			}
			return false;
		}
		/// <summary>把枢纽内的所有物品退还给玩家：槽位缓冲 + 仓库格。</summary>
		private void RefundAllToPlayer(FactorySystem fs)
		{
			Player mainPlayer = GameMain.mainPlayer;
			if (mainPlayer == null)
			{
				return;
			}
			int objId = entityId;
			if (fs != null)
			{
				for (int i = 0; i < slotIds.Length; i++)
				{
					int num = slotIds[i];
					if (num > 0 && num < fs.assemblerPool.Length && fs.assemblerPool[num].id == num)
					{
						RefundSlotToStorageOrPlayer(fs, mainPlayer, num);
					}
				}
			}
			StorageComponent st = EnsureStorage();
			if (st == null)
			{
				return;
			}
			lock (StorageMutex(st))
			{
				int num2 = Mathf.Min(st.size, st.grids.Length);
				for (int j = 0; j < num2; j++)
				{
					if (st.grids[j].count <= 0 || st.grids[j].itemId <= 0)
					{
						continue;
					}
					int num3 = st.grids[j].itemId;
					int count = st.grids[j].count;
					st.grids[j].count = 0;
					st.grids[j].inc = 0;
					st.grids[j].itemId = st.grids[j].filter;
					if (st.grids[j].filter == 0)
					{
						st.grids[j].stackSize = 0;
					}
					GiveToPlayer(mainPlayer, num3, count, objId);
				}
				st.lastFullItem = -1;
				st.NotifyStorageChange();
			}
		}

		private void RefundSlotToStorageOrPlayer(FactorySystem fs, Player mainPlayer, int poolId)
		{
			AssemblerComponent assemblerComponent = fs.assemblerPool[poolId];
			bool flag = false;
			if (assemblerComponent.recipeExecuteData != null)
			{
				int[] requires = assemblerComponent.recipeExecuteData.requires;
				if (requires != null && assemblerComponent.served != null)
				{
					for (int i = 0; i < requires.Length && i < assemblerComponent.served.Length; i++)
					{
						int num = assemblerComponent.served[i];
						if (requires[i] <= 0 || num <= 0)
						{
							continue;
						}
						int inc = ((assemblerComponent.incServed != null && i < assemblerComponent.incServed.Length) ? assemblerComponent.incServed[i] : 0);
						int num2 = AddToStorage(requires[i], num, inc);
						if (num2 < num)
						{
							GiveToPlayer(mainPlayer, requires[i], num - num2, entityId);
						}
						flag = true;
					}
				}
				int[] products = assemblerComponent.recipeExecuteData.products;
				if (products != null && assemblerComponent.produced != null)
				{
					for (int j = 0; j < products.Length && j < assemblerComponent.produced.Length; j++)
					{
						int num3 = assemblerComponent.produced[j];
						if (products[j] <= 0 || num3 <= 0)
						{
							continue;
						}
						int num4 = AddToStorage(products[j], num3, 0);
						if (num4 < num3)
						{
							GiveToPlayer(mainPlayer, products[j], num3 - num4, entityId);
						}
						flag = true;
					}
				}
			}
			if (flag)
			{
				AssemblerComponent assemblerComponent2 = fs.assemblerPool[poolId];
				if (assemblerComponent2.served != null)
				{
					Array.Clear(assemblerComponent2.served, 0, assemblerComponent2.served.Length);
				}
				if (assemblerComponent2.incServed != null)
				{
					Array.Clear(assemblerComponent2.incServed, 0, assemblerComponent2.incServed.Length);
				}
				if (assemblerComponent2.produced != null)
				{
					Array.Clear(assemblerComponent2.produced, 0, assemblerComponent2.produced.Length);
				}
				fs.assemblerPool[poolId] = assemblerComponent2;
			}
			try
			{
				fs.TakeBackItems_Assembler(mainPlayer, poolId);
			}
			catch (Exception ex)
			{
				Plugin.Log.LogWarning("[P1] 槽位 " + poolId + " 缓存物品退还失败：" + ex.Message);
			}
		}

		// ===== 配方 =====

		/// <summary>设置槽位配方：先经分配器预演（装不下则配方保持不变），原因写入 GridAllocationReason。</summary>
		public void SetSlotRecipe(int index, int recipeId, bool refund = true)
		{
			string reason;
			if (!TrySetSlotRecipe(index, recipeId, out reason, refund) && !string.IsNullOrEmpty(reason))
			{
				Plugin.Log.LogWarning($"[alloc] 槽位 {index} 设为配方 {recipeId} 失败：{reason}");
			}
		}
		/// <summary>槽位配方被外部（存档/其他 MOD/直接改组件）改动时，清缓冲并记录。</summary>
		private void DetectExternalRecipeChanges()
		{
			if (HubWindow.IsSlotMirrorActive)
			{
				return;
			}
			FactorySystem fs = ((factory != null) ? factory.factorySystem : null);
			if (fs == null || fs.assemblerPool == null)
			{
				return;
			}
			bool flag = false;
			for (int i = 0; i < slotIds.Length; i++)
			{
				int num = slotIds[i];
				if (num <= 0 || num >= fs.assemblerPool.Length || fs.assemblerPool[num].id != num)
				{
					continue;
				}
				int recipeId = fs.assemblerPool[num].recipeId;
				if (recipeId == lastSeenRecipe[i])
				{
					continue;
				}
				lastSeenRecipe[i] = recipeId;
				AssemblerComponent assemblerComponent = fs.assemblerPool[num];
				if (assemblerComponent.served != null)
				{
					Array.Clear(assemblerComponent.served, 0, assemblerComponent.served.Length);
				}
				if (assemblerComponent.incServed != null)
				{
					Array.Clear(assemblerComponent.incServed, 0, assemblerComponent.incServed.Length);
				}
				if (assemblerComponent.produced != null)
				{
					Array.Clear(assemblerComponent.produced, 0, assemblerComponent.produced.Length);
				}
				assemblerComponent.time = 0;
				fs.assemblerPool[num] = assemblerComponent;
				flag = true;
				Plugin.Log.LogInfo($"[recipe] 槽位 {i}（池 {num}）配方被外部改为 {recipeId}：已清空缓冲");
			}
			if (flag)
			{
				RefreshHubSign();
			}
		}

		/// <summary>P1 主驱动入口（Patches 主驱动与兜底驱动都调这里）：仓储模式下等价于 StorageTick。</summary>
		public void TransferToSlots()
		{
			StorageTick();
		}

		// ===== 手动投料（分拣器/玩家快速操作） =====

		/// <summary>快速投料：把玩家背包里（packageCache 列出的）枢纽需要的原料塞进仓库，返回实际入库数量。</summary>
		public int QuickFill(Player player, System.Collections.Generic.IList<int> packageCache)
		{
			if (player == null || packageCache == null || factory == null || player.package == null)
			{
				return 0;
			}
			RequiredInputTypeCount();
			int num = 0;
			for (int i = 0; i < packageCache.Count; i++)
			{
				int num2 = packageCache[i];
				if (num2 <= 0 || !IsAdvertisedItem(num2))
				{
					continue;
				}
				int itemCount = player.package.GetItemCount(num2);
				if (itemCount <= 0)
				{
					continue;
				}
				int inc;
				int num3 = player.package.TakeItem(num2, itemCount, out inc);
				if (num3 <= 0)
				{
					continue;
				}
				int num4 = AddToStorage(num2, num3, inc);
				num += num4;
				if (num4 < num3)
				{
					GiveToPlayer(player, num2, num3 - num4, entityId);
				}
			}
			return num;
		}

		/// <summary>快速取出：把仓库里的物品种类逐个塞进玩家背包，返回实际取出数量。</summary>
		public int QuickTakeOut(Player player)
		{
			if (player == null || player.package == null)
			{
				return 0;
			}
			StorageComponent st = EnsureStorage();
			if (st == null)
			{
				return 0;
			}
			int[] array = new int[st.size];
			int num = 0;
			lock (StorageMutex(st))
			{
				int num2 = Mathf.Min(st.size, st.grids.Length);
				for (int i = 0; i < num2; i++)
				{
					int itemId = st.grids[i].itemId;
					if (st.grids[i].count > 0 && itemId > 0 && !Contains(array, num, itemId))
					{
						if (num >= array.Length)
						{
							break;
						}
						array[num++] = itemId;
					}
				}
			}
			int num3 = 0;
			for (int j = 0; j < num; j++)
			{
				int itemId2 = array[j];
				int inc;
				int num4 = TakeFromStorage(itemId2, HubConst.BusCapPerItem, out inc);
				if (num4 > 0)
				{
					GiveToPlayer(player, itemId2, num4, entityId);
					num3 += num4;
				}
			}
			return num3;
		}

		/// <summary>该物品是否是某个槽位的原料（供分拣器/手动投料判断）。</summary>
		public bool IsSlotInput(int itemId)
		{
			if (itemId <= 0)
			{
				return false;
			}
			RequiredInputTypeCount();
			return IndexOf(uiReqTypes, uiReqTypeCount, itemId) >= 0;
		}

		/// <summary>该物品是否是某个槽位当前会产出的物品（内部中间品不该被当成外部原料广告出去）。</summary>
		private bool IsSlotProductItem(int itemId)
		{
			if (itemId <= 0)
			{
				return false;
			}
			FactorySystem fs = ((factory != null) ? factory.factorySystem : null);
			if (fs == null)
			{
				return false;
			}
			for (int i = 0; i < slotIds.Length; i++)
			{
				if (!TryGetSlotRef(fs, i, out var slot) || slot.recipeExecuteData == null)
				{
					continue;
				}
				int[] products = slot.recipeExecuteData.products;
				if (products != null && IndexOf(products, products.Length, itemId) >= 0)
				{
					return true;
				}
			}
			return false;
		}
	}
}
