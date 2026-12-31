using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace DSPMolecularHub
{
	/// <summary>
	/// P2：60 格仓库的格子分配器（输入区 / 产物区 / 预留区）。
	/// 规则：
	/// - 输入：任一槽位引用的原料物品各占 1 格（同物品合并，按 itemId 升序，布局确定）；
	/// - 产物：默认「每槽每种产物 1 格」，同一产物被多槽产出时共用 1 格；容量不足时优先让「产物也是输入」的物品共用输入格；
	/// - 预留：最后 ReservedGrids（2）格不设 filter，承接退款/粘贴等杂项；
	/// - 容量不够时**拒绝配方变更并给出原因**，绝不静默降级；
	/// - 应用分配前先做「物品容量校验 + 搬迁」，搬不动就不动（保持旧布局），避免丢件。
	/// </summary>
	internal sealed partial class HubComponent
	{
		private bool allocOk;

		private string allocReason = "";

		private int allocRevision;

		private int[] allocFilters = new int[HubConst.GridCount];

		private int allocInputCount;

		private int allocProductCount;

		private int allocReservedCount = HubConst.ReservedGrids;

		/// <summary>最近一次分配是否成功（UI 用来提示原因）。</summary>
		public bool GridAllocationOk => allocOk;

		/// <summary>最近一次分配失败原因（成功时为空串）。</summary>
		public string GridAllocationReason => allocReason;

		/// <summary>当前所有槽位配方快照（0 = 空槽）。</summary>
		private int[] SnapshotRecipes()
		{
			int[] array = new int[HubConst.SlotCount];
			for (int i = 0; i < array.Length; i++)
			{
				array[i] = GetSlotRecipe(i);
			}
			return array;
		}

		/// <summary>按给定配方集计算格位分配（纯内存，不修改 storage）。filters[i]==0 表示预留/空格。</summary>
		private bool TryPlanAllocation(int[] recipes, out int[] filters, out string reason, out int inputCount, out int productCount)
		{
			filters = null;
			reason = "";
			inputCount = 0;
			productCount = 0;
			StorageComponent st = EnsureStorage();
			if (st == null || st.grids == null)
			{
				reason = "仓库组件不存在";
				return false;
			}
			int size = Mathf.Min(st.size, st.grids.Length);
			if (size <= 1)
			{
				reason = "仓库格数不足";
				return false;
			}
			int reserved = Mathf.Min(HubConst.ReservedGrids, size - 1);
			int usable = size - reserved;
			List<int> inputs = new List<int>(32);
			List<int> products = new List<int>(32);
			bool flag = false;
			for (int i = 0; i < HubConst.SlotCount; i++)
			{
				int num = ((recipes != null && i < recipes.Length) ? recipes[i] : 0);
				if (num <= 0)
				{
					continue;
				}
				RecipeProto recipeProto = LDB.recipes.Select(num);
				if (recipeProto == null)
				{
					continue;
				}
				if (recipeProto.Items != null)
				{
					for (int j = 0; j < recipeProto.Items.Length; j++)
					{
						int num2 = recipeProto.Items[j];
						if (num2 > 0 && !inputs.Contains(num2))
						{
							inputs.Add(num2);
						}
					}
				}
				if (recipeProto.Results == null)
				{
					continue;
				}
				for (int k = 0; k < recipeProto.Results.Length; k++)
				{
					int num3 = recipeProto.Results[k];
					if (num3 > 0 && !products.Contains(num3))
					{
						products.Add(num3);
						flag = true;
					}
				}
			}
			inputs.Sort();
			if (!CheckAllocationCapacity(inputs.Count, products.Count, size, reserved, out reason))
			{
				// 降级①：产物物品如果也被当作输入，共用输入格
				for (int num4 = products.Count - 1; num4 >= 0; num4--)
				{
					if (inputs.Contains(products[num4]))
					{
						products.RemoveAt(num4);
					}
				}
				if (!CheckAllocationCapacity(inputs.Count, products.Count, size, reserved, out reason))
				{
					return false;
				}
			}
			int[] array = new int[size];
			int num5 = 0;
			for (int num6 = 0; num6 < inputs.Count; num6++)
			{
				array[num5++] = inputs[num6];
			}
			for (int num7 = 0; num7 < products.Count; num7++)
			{
				array[num5++] = products[num7];
			}
			// 剩余格保持 0（预留区 + 未用空格）
			filters = array;
			inputCount = inputs.Count;
			productCount = products.Count;
			_ = flag;
			return true;
		}

		/// <summary>
		/// 把分配表应用到仓库：先做物品容量校验（装不下就整体放弃，不改旧布局），
		/// 再清空/重设 filter、把物品搬回仍接受它们的格子。全程持锁。
		/// </summary>
		private bool TryApplyAllocation(int[] filters, out string reason, bool returnOrphansToPlayer = false)
		{
			reason = "";
			StorageComponent st = EnsureStorage();
			if (st == null || st.grids == null || filters == null)
			{
				reason = "仓库组件或分配表为空";
				return false;
			}
			int size = Mathf.Min(st.size, st.grids.Length);
			if (filters.Length < size)
			{
				reason = "分配表长度小于仓库格数";
				return false;
			}
			lock (StorageMutex(st))
			{
				// 1) 收集现有物品并校验新布局容量
				List<int> itemIds = new List<int>(16);
				List<int> itemCounts = new List<int>(16);
				List<int> itemIncs = new List<int>(16);
				for (int i = 0; i < size; i++)
				{
					StorageComponent.GRID gRID = st.grids[i];
					if (gRID.count <= 0 || gRID.itemId <= 0)
					{
						continue;
					}
					int num = itemIds.IndexOf(gRID.itemId);
					if (num < 0)
					{
						itemIds.Add(gRID.itemId);
						itemCounts.Add(gRID.count);
						itemIncs.Add(gRID.inc);
					}
					else
					{
						itemCounts[num] += gRID.count;
						itemIncs[num] += gRID.inc;
					}
				}
				Player mainPlayer = GameMain.mainPlayer;
				// H-C3：先分离「新布局里没有筛选格」的孤儿库存（旧配方独占物品），再对剩余库存做共享格容量校验。
				// 旧版先按含孤儿的库存算容量，会把本来可以带点退回的库存误判成“装不下”。
				List<int> orphanItems = null;
				List<int> orphanCounts = null;
				List<int> orphanIncs = null;
				if (returnOrphansToPlayer)
				{
					for (int n = 0; n < itemIds.Count; n++)
					{
						if (itemCounts[n] <= 0)
						{
							continue;
						}
						bool accepted = false;
						for (int k = 0; k < size; k++)
						{
							if (filters[k] == itemIds[n])
							{
								accepted = true;
								break;
							}
						}
						if (accepted)
						{
							continue;
						}
						if (orphanItems == null)
						{
							orphanItems = new List<int>(4);
							orphanCounts = new List<int>(4);
							orphanIncs = new List<int>(4);
						}
						orphanItems.Add(itemIds[n]);
						orphanCounts.Add(itemCounts[n]);
						orphanIncs.Add(itemIncs[n]);
						itemCounts[n] = 0;
						itemIncs[n] = 0;
					}
				}
				int unfiltered = 0;
				for (int k0 = 0; k0 < size; k0++)
				{
					if (filters[k0] == 0)
					{
						unfiltered++;
					}
				}
				// 容量校验：每个物品先占自己的筛选格，装不下的部分共用一个“无筛选空格 / 其它空格”。
				// 这样旧库存（例如上一套配方的产物）只要仓库总体还装得下就不阻塞换配方，只是会进到共享空格里。
				int extraGridsNeeded = 0;
				for (int j = 0; j < itemIds.Count; j++)
				{
					if (itemCounts[j] <= 0)
					{
						continue;
					}
					int num2 = itemIds[j];
					int num3 = 0;
					for (int k1 = 0; k1 < size; k1++)
					{
						if (filters[k1] == num2)
						{
							num3++;
						}
					}
					ItemProto itemProto = LDB.items.Select(num2);
					int num4 = ((itemProto != null && itemProto.StackSize > 0) ? itemProto.StackSize : 1);
					int num5 = Math.Max(0, itemCounts[j] - num3 * num4);
					extraGridsNeeded += (num5 + num4 - 1) / num4;
				}
				// 容量兜底（用户定的策略）：仓库共享格装不下的旧库存**不阻塞换配方**，多出来的退回玩家背包，绝不丢件。
				int overflowGrids = extraGridsNeeded - unfiltered;
				List<int> giveItems = null;
				List<int> giveCounts = null;
				List<int> giveIncs = null;
				if (overflowGrids > 0)
				{
					for (int j2 = 0; j2 < itemIds.Count && overflowGrids > 0; j2++)
					{
						if (itemCounts[j2] <= 0)
						{
							continue;
						}
						int num22 = itemIds[j2];
						int num32 = 0;
						for (int k2 = 0; k2 < size; k2++)
						{
							if (filters[k2] == num22)
							{
								num32++;
							}
						}
						ItemProto itemProto3 = LDB.items.Select(num22);
						int num42 = ((itemProto3 != null && itemProto3.StackSize > 0) ? itemProto3.StackSize : 1);
						int num52 = Math.Max(0, itemCounts[j2] - num32 * num42);
						while (overflowGrids > 0 && num52 > 0 && itemCounts[j2] > 0)
						{
							int num62 = Math.Min(Math.Min(num52, num42), itemCounts[j2]);
							if (giveItems == null)
							{
								giveItems = new List<int>(4);
								giveCounts = new List<int>(4);
								giveIncs = new List<int>(4);
							}
							int takeInc;
							int remainInc;
							// H-C3：按件数比例拆分 inc（旧版直接 itemIncs -= 件数，单位都错了），余量点数留在仓内。
							HubPureMath.SplitIncForRemoval(itemIncs[j2], itemCounts[j2], num62, out takeInc, out remainInc);
							giveItems.Add(num22);
							giveCounts.Add(num62);
							giveIncs.Add(takeInc);
							itemCounts[j2] -= num62;
							itemIncs[j2] = remainInc;
							num52 -= num62;
							overflowGrids--;
						}
					}
					if (overflowGrids > 0)
					{
						reason = $"现有物品还需要 {extraGridsNeeded} 个共享空格，新布局只剩 {unfiltered} 个（仓库 {size} 格，其中筛选格 {size - unfiltered} 格）";
						return false;
					}
				}
				// H-C3：任何需要退给玩家或之后可能存在回填余量的路径都要求玩家存在；不存在就整单拒绝，
				// 绝不在清空仓库后再发现无法退款而丢件。
				if (mainPlayer == null)
				{
					reason = "玩家不存在，拒绝改动仓库（避免退还/回填余量丢失）";
					return false;
				}
				// 1.5) 重排期间先把自动化输入全禁掉（原版 bans=size），避免中途被分拣器塞进旧格里
				st.SetBans(size);
				// 2) 清空所有格子（先清再设 filter，避开 SetFilterDirect 的非法操作日志）
				for (int l = 0; l < size; l++)
				{
					st.grids[l].count = 0;
					st.grids[l].inc = 0;
					st.grids[l].itemId = 0;
					st.grids[l].stackSize = 0;
				}
				st.type = EStorageType.Filtered;
				for (int m = 0; m < size; m++)
				{
					int num6 = filters[m];
					ItemProto itemProto2 = ((num6 > 0) ? LDB.items.Select(num6) : null);
					int num7 = ((itemProto2 != null && itemProto2.StackSize > 0) ? itemProto2.StackSize : 0);
					st.SetFilterDirect(m, num6, num7);
				}
				// 2.5) 0.2.0 实机回归（用户要求）：按当前配方用到的格子数重设「自动化输入限制」——
				//      原版 StorageComponent.bans = 末尾禁止自动化输入的格数，AddItem(useBan:true) 只在前 size-bans 格找位。
				RefreshAutomationLimit();
				// 3) 物品搬回仍接受它们的格子
				// H-C3：记录回填部分失败（容量校验漏判）的余量及 remainInc，连同点数一起退玩家，绝不丢件。
				List<int> partialItems = null;
				List<int> partialCounts = null;
				List<int> partialIncs = null;
				for (int n = 0; n < itemIds.Count; n++)
				{
					if (itemCounts[n] <= 0)
					{
						continue;
					}
					int remainInc;
					int added = st.AddItem(itemIds[n], itemCounts[n], itemIncs[n], out remainInc, false);
					if (added < itemCounts[n])
					{
						int remainCount = itemCounts[n] - added;
						Plugin.Log.LogError($"[alloc] 回填物品 {itemIds[n]} 只装入 {added}/{itemCounts[n]}，余下 {remainCount} 件按 remainInc={remainInc} 退回玩家（容量校验漏判，属 BUG）");
						if (partialItems == null)
						{
							partialItems = new List<int>(4);
							partialCounts = new List<int>(4);
							partialIncs = new List<int>(4);
						}
						partialItems.Add(itemIds[n]);
						partialCounts.Add(remainCount);
						partialIncs.Add(remainInc < 0 ? 0 : remainInc);
					}
				}
				st.ResetOptimizationFlags();
				st.NotifyStorageChange();
				GiveOverflowToPlayer(giveItems, giveCounts, giveIncs);
				GiveOrphanItemsToPlayer(orphanItems, orphanCounts, orphanIncs);
				GiveBackfillRemainderToPlayer(partialItems, partialCounts, partialIncs);
			}
			return true;
		}

		/// <summary>H-C3：回填部分失败的余量按 remainInc 带点退玩家（日志/弹窗与溢出区分开）。</summary>
		private void GiveBackfillRemainderToPlayer(List<int> items, List<int> counts, List<int> incs)
		{
			if (items == null || counts == null || incs == null || items.Count == 0)
			{
				return;
			}
			Player mainPlayer = GameMain.mainPlayer;
			int num = 0;
			for (int i = 0; i < items.Count && i < counts.Count; i++)
			{
				if (counts[i] > 0)
				{
					int inc = ((i < incs.Count) ? incs[i] : 0);
					HubComponent.GiveToPlayer(mainPlayer, items[i], counts[i], inc, entityId);
					num += counts[i];
				}
			}
			if (num > 0)
			{
				Plugin.Log.LogWarning($"[alloc] 回填部分失败，{num} 件库存连同点数已退回玩家（实体 {entityId}）");
				try
				{
					UIRealtimeTip.Popup($"仓库回填余量 {num} 个已退回背包".Translate());
				}
				catch
				{
				}
			}
		}

		/// <summary>
		/// 0.2.0 实机回归（用户要求）：把仓库的「自动化输入限制」重设为「当前配方用到的格子数」。
		/// 原版语义：<c>StorageComponent.bans</c> = 末尾禁止自动化输入的格数；<c>AddItem(useBan:true)</c>
		/// 只在前 <c>size - bans</c> 格里找位（分拣器入库就是 useBan:true），所以取
		/// <c>bans = size - (输入格数 + 产物格数)</c>，未筛选的尾格与预留格就不会再被自动化塞东西。
		/// 清配方/无配方时（输入+产物=0）bans=size，自动化输入整体关闭。
		/// </summary>
		internal void RefreshAutomationLimit()
		{
			StorageComponent storageComponent = EnsureStorage();
			if (storageComponent == null || storageComponent.grids == null)
			{
				return;
			}
			int num = Mathf.Min(storageComponent.size, storageComponent.grids.Length);
			// 直接用仓库格的筛选状态算「用到的格子数」（分配表刚写完 filter，最可靠；
			// 不依赖 allocInputCount/allocProductCount——那两个字段在 apply 之后才由 RecordAllocation 更新）。
			int num2 = 0;
			for (int i = 0; i < num; i++)
			{
				if (storageComponent.grids[i].filter > 0)
				{
					num2 = i + 1;
				}
			}
			int num3 = num - num2;
			if (storageComponent.bans != num3)
			{
				storageComponent.SetBans(num3);
				Plugin.Log.LogDebug($"[alloc] 仓库自动化输入限制：实体 {entityId} 允许前 {num2}/{num} 格（bans={num3}，已筛选 {num2} 格）");
			}
		}

		/// <summary>把「共享格装不下」的多余库存与点数退回玩家背包（不丢件），并打日志 + UI 提示。</summary>
		private void GiveOverflowToPlayer(List<int> items, List<int> counts, List<int> incs)
		{
			if (items == null || counts == null || items.Count == 0)
			{
				return;
			}
			Player mainPlayer = GameMain.mainPlayer;
			int num = 0;
			if (mainPlayer != null)
			{
				for (int i = 0; i < items.Count; i++)
				{
					if (counts[i] > 0)
					{
						int inc = ((incs != null && i < incs.Count) ? incs[i] : 0);
						HubComponent.GiveToPlayer(mainPlayer, items[i], counts[i], inc, entityId);
						num += counts[i];
					}
				}
			}
			if (num > 0)
			{
				Plugin.Log.LogWarning($"[alloc] 仓库共享格不足：已把 {num} 个现有库存退回玩家背包，保证配方变更生效（实体 {entityId}）");
				try
				{
					UIRealtimeTip.Popup($"仓库格不足，{num} 个库存已退回背包".Translate());
				}
				catch
				{
				}
			}
		}

		/// <summary>把「改/清配方后旧配方独有、新布局里没有筛选格」的库存与点数退回玩家背包（不丢件），并打日志 + UI 提示。</summary>
		private void GiveOrphanItemsToPlayer(List<int> items, List<int> counts, List<int> incs)
		{
			if (items == null || counts == null || items.Count == 0)
			{
				return;
			}
			Player mainPlayer = GameMain.mainPlayer;
			int num = 0;
			if (mainPlayer != null)
			{
				for (int i = 0; i < items.Count; i++)
				{
					if (counts[i] > 0)
					{
						int inc = ((incs != null && i < incs.Count) ? incs[i] : 0);
						HubComponent.GiveToPlayer(mainPlayer, items[i], counts[i], inc, entityId);
						num += counts[i];
					}
				}
			}
			if (num > 0)
			{
				Plugin.Log.LogDebug($"[alloc] 改配方：旧配方独有的 {num} 个库存已退回玩家背包（实体 {entityId}）");
				try
				{
					UIRealtimeTip.Popup($"旧配方库存 {num} 个已退回背包".Translate());
				}
				catch
				{
				}
			}
		}

		/// <summary>容量规则：输入格 + 产物格 + 预留格 不能超过仓库格数；超了给明确原因。</summary>
		private static bool CheckAllocationCapacity(int inputCount, int productCount, int size, int reserved, out string reason)
		{
			if (inputCount + productCount + reserved > size)
			{
				reason = $"需要 {inputCount}（输入）+ {productCount}（产物）+ {reserved}（预留）= {inputCount + productCount + reserved} 格，超过仓库 {size} 格";
				return false;
			}
			reason = "";
			return true;
		}

		/// <summary>自检/调试用：合成数量直接验证容量上限分支（不依赖 LDB 里能否凑出超限配方）。</summary>
		public bool DebugPlanCapacity(int inputCount, int productCount, out string reason)
		{
			StorageComponent st = EnsureStorage();
			if (st == null)
			{
				reason = "仓库组件不存在";
				return false;
			}
			int size = Mathf.Min(st.size, st.grids.Length);
			int reserved = Mathf.Min(HubConst.ReservedGrids, size - 1);
			return CheckAllocationCapacity(inputCount, productCount, size, reserved, out reason);
		}

		/// <summary>v2→v3 迁移：把旧总线余量一次性灌进仓库（inc=0；仓库/共享空格装不下则退玩家），绝不丢件。</summary>
		public void ImportLegacyBus(int[] items, int[] counts)
		{
			if (items == null || counts == null)
			{
				return;
			}
			Player mainPlayer = GameMain.mainPlayer;
			int num = 0;
			int num2 = 0;
			for (int i = 0; i < items.Length && i < counts.Length; i++)
			{
				int num3 = items[i];
				int num4 = counts[i];
				if (num3 <= 0 || num4 <= 0)
				{
					continue;
				}
				int num5 = AddToStorage(num3, num4, 0);
				num += num5;
				int num6 = num4 - num5;
				if (num6 > 0 && mainPlayer != null)
				{
					GiveToPlayer(mainPlayer, num3, num6, entityId);
					num2 += num6;
				}
			}
			if (num > 0 || num2 > 0)
			{
				Plugin.Log.LogDebug($"[save] v2 总线余量迁移（实体 {entityId}）：入仓 {num}，退玩家 {num2}");
			}
		}

		/// <summary>P4 调试页文本：分配状态 / 需求广告 / 仓库格占用 / 槽位缓冲 / 驱动耗时。</summary>
		public string BuildDebugPanelText()
		{
			StringBuilder stringBuilder = new StringBuilder(768);
			stringBuilder.Append("分配：").Append(allocOk ? "ok" : "FAIL");
			if (!allocOk && !string.IsNullOrEmpty(allocReason))
			{
				stringBuilder.Append('（').Append(allocReason).Append('）');
			}
			stringBuilder.Append("；输入 ").Append(allocInputCount).Append(" 格 / 产物 ").Append(allocProductCount).Append(" 格 / 预留 ").Append(allocReservedCount).Append("；rev ").Append(allocRevision);
			stringBuilder.Append('\n').Append("需求广告：[").Append(InserterNeeds.JoinItems(BuildAdvertisedNeeds())).Append(']');
			int num;
			int num2 = CountCareInserters(out num);
			stringBuilder.Append("；指向本枢纽分拣器 ").Append(num).Append("（careNeeds ").Append(num2).Append("）");
			StorageComponent storageComponent = EnsureStorage();
			if (storageComponent != null)
			{
				int num3 = Mathf.Min(storageComponent.size, storageComponent.grids.Length);
				int num4 = 0;
				int num5 = 0;
				for (int i = 0; i < num3; i++)
				{
					if (storageComponent.grids[i].count > 0)
					{
						num4++;
						num5 += storageComponent.grids[i].count;
					}
				}
				stringBuilder.Append('\n').Append("仓库：").Append(num4).Append('/').Append(num3).Append(" 格有货，合计 ").Append(num5).Append(" 个；明细 ");
				int num6 = 0;
				for (int j = 0; j < num3 && num6 < 10; j++)
				{
					StorageComponent.GRID gRID = storageComponent.grids[j];
					if (gRID.count <= 0 && gRID.filter <= 0)
					{
						continue;
					}
					stringBuilder.Append('[').Append(j).Append("]f").Append(gRID.filter).Append('x').Append(gRID.count).Append(' ');
					num6++;
				}
			}
			FactorySystem factorySystem = ((factory != null) ? factory.factorySystem : null);
			if (factorySystem != null)
			{
				stringBuilder.Append('\n').Append("槽位：");
				for (int k = 0; k < slotIds.Length; k++)
				{
					if (!TryGetSlotRef(factorySystem, k, out var slot) || slot.recipeId == 0)
					{
						continue;
					}
					stringBuilder.Append('[').Append(k).Append("]r").Append(slot.recipeId).Append(" s=").Append(JoinInts(slot.served)).Append(" i=").Append(JoinInts(slot.incServed)).Append(" p=").Append(JoinInts(slot.produced)).Append(' ');
				}
			}
			stringBuilder.Append('\n').Append("驱动耗时：").Append(Patches.LastDriveMs.ToString("F2")).Append(" ms；累计 ").Append(Patches.DriveTicks).Append(" 次");
			return stringBuilder.ToString();
		}

		private static string JoinInts(int[] array)
		{
			if (array == null)
			{
				return "-";
			}
			StringBuilder stringBuilder = new StringBuilder(16);
			for (int i = 0; i < array.Length; i++)
			{
				if (i > 0)
				{
					stringBuilder.Append(',');
				}
				stringBuilder.Append(array[i]);
			}
			return stringBuilder.ToString();
		}

		/// <summary>自检/调试用：只预演分配（不修改仓库），返回是否放得下。</summary>
		public bool DebugPlanAllocation(int[] recipes, out string reason)
		{
			int[] array;
			int num;
			int num2;
			return TryPlanAllocation(recipes, out array, out reason, out num, out num2);
		}

		/// <summary>按当前 8 个槽位的配方重建分配（Init / 读档 / 粘贴后调用，失败只报警不改配方）。</summary>
		public bool TryRebuildAllocation(out string reason)
		{
			return TryRebuildAllocation(out reason, returnOrphansToPlayer: false);
		}

		/// <summary>H-C4：读档恢复时传 returnOrphansToPlayer=false，只重排不把其它槽库存退给玩家。</summary>
		public bool TryRebuildAllocation(out string reason, bool returnOrphansToPlayer)
		{
			reason = "";
			int[] array;
			int num;
			int num2;
			if (!TryPlanAllocation(SnapshotRecipes(), out array, out reason, out num, out num2))
			{
				RecordAllocation(null, 0, 0, false, reason);
				return false;
			}
			if (!TryApplyAllocation(array, out reason, returnOrphansToPlayer))
			{
				RecordAllocation(null, 0, 0, false, reason);
				return false;
			}
			RecordAllocation(array, num, num2, true, "");
			PushNeedsToEntity();
			Plugin.Log.LogDebug($"[alloc] 实体 {entityId} 分配重建：输入 {num} 格 / 产物 {num2} 格 / 预留 {HubConst.ReservedGrids} 格；仓库 type={(storage != null ? storage.type.ToString() : "null")}（r{allocRevision}）");
			return true;
		}

		/// <summary>设置槽位配方；分配器装不下时返回 false 并给出原因（配方保持不变）。</summary>
		public bool TrySetSlotRecipe(int index, int recipeId, out string reason, bool refund = true)
		{
			reason = "";
			if (factory == null || factory.factorySystem == null || index < 0 || index >= slotIds.Length)
			{
				reason = "枢纽尚未就绪";
				return false;
			}
			EnsureSlot(index);
			FactorySystem fs = factory.factorySystem;
			int num = slotIds[index];
			if (num <= 0 || num >= fs.assemblerPool.Length || fs.assemblerPool[num].id != num)
			{
				reason = "槽位组件无效";
				return false;
			}
			if (recipeId > 0)
			{
				RecipeProto recipeProto = LDB.recipes.Select(recipeId);
				if (recipeProto == null || !HubConst.IsRecipeTypeAllowed(recipeProto.Type))
				{
					reason = "配方不存在或类型不允许";
					return false;
				}
				if (RecipeProto.recipeExecuteData == null || !RecipeProto.recipeExecuteData.TryGetValue(recipeProto.ID, out RecipeExecuteData execData) || execData == null)
				{
					reason = "配方执行数据缺失";
					return false;
				}
			}
			int recipeId2 = fs.assemblerPool[num].recipeId;
			if (recipeId2 == recipeId)
			{
				lastSeenRecipe[index] = recipeId;
				return true;
			}
			// 1) 先退款（旧缓冲回仓库，符合旧布局）
			if (refund && recipeId2 > 0)
			{
				Player mainPlayer = GameMain.mainPlayer;
				if (mainPlayer != null)
				{
					RefundSlotToStorageOrPlayer(fs, mainPlayer, num);
				}
			}
			// 2) 预演新配方集下的分配
			int[] array = SnapshotRecipes();
			array[index] = recipeId;
			int[] array2;
			string text;
			int num2;
			int num3;
			if (!TryPlanAllocation(array, out array2, out text, out num2, out num3))
			{
				reason = text;
				RecordAllocation(null, 0, 0, false, text);
				Plugin.Log.LogWarning($"[alloc] 拒绝配方变更（槽位 {index}：{recipeId2} → {recipeId}）：{text}");
				return false;
			}
			// 3) 应用分配（容量校验不过就不会动 storage）
			string text2;
			if (!TryApplyAllocation(array2, out text2, returnOrphansToPlayer: true))
			{
				reason = text2;
				RecordAllocation(null, 0, 0, false, text2);
				Plugin.Log.LogWarning($"[alloc] 分配应用失败（槽位 {index}：{recipeId2} → {recipeId}）：{text2}");
				return false;
			}
			RecordAllocation(array2, num2, num3, true, "");
			// 4) 真正换配方
			if (!ApplyRecipeToPool(index, num, recipeId))
			{
				reason = "槽位写入配方失败";
				Plugin.Log.LogWarning($"[alloc] 槽位 {index} 写入配方 {recipeId} 失败，正在回滚仓库分配");
				TryRebuildAllocation(out _, returnOrphansToPlayer: false);
				return false;
			}
			Plugin.Log.LogDebug($"[alloc] 槽位 {index} 配方 {recipeId2} → {recipeId}；分配：输入 {num2} 格 / 产物 {num3} 格 / 预留 {HubConst.ReservedGrids} 格（r{allocRevision}）");
			return true;
		}

		/// <summary>直接写入游离槽位配方字段（绕过 DSPCore 0.3.0 的 AssemblerComponent.SetRecipe 前缀拦截，
		/// 并避免 entityId=0 时改写 entitySignPool[0]）。</summary>
		private static bool WriteDetachedSlotRecipe(ref AssemblerComponent slot, int recipeId)
		{
			slot.replicating = false;
			slot.time = 0;
			slot.extraTime = 0;
			slot.extraSpeed = 0;
			slot.extraPowerRatio = 0;
			slot.forceAccMode = false;
			slot.incUsed = false;
			slot.cycleCount = 0;
			slot.extraCycleCount = 0;
			if (slot.speed <= 0)
			{
				slot.speed = CurrentBaseSlotSpeedInt();
			}
			slot.speedOverride = slot.speed;

			RecipeProto recipeProto = ((recipeId > 0 && LDB.recipes != null) ? LDB.recipes.Select(recipeId) : null);
			if (recipeProto != null && RecipeProto.recipeExecuteData != null && RecipeProto.recipeExecuteData.TryGetValue(recipeProto.ID, out RecipeExecuteData execData) && execData != null)
			{
				int reqLen = ((execData.requireCounts != null) ? execData.requireCounts.Length : 0);
				int reqItemLen = ((execData.requires != null) ? execData.requires.Length : 0);
				int prodLen = ((execData.productCounts != null) ? execData.productCounts.Length : 0);
				int needsLen = Math.Max(HubConst.MaxNeedsPerSlot, Math.Max(reqLen, reqItemLen));
				slot.recipeId = recipeProto.ID;
				slot.recipeType = recipeProto.Type;
				slot.recipeExecuteData = execData;
				slot.served = new int[reqLen];
				slot.incServed = new int[reqLen];
				slot.produced = new int[prodLen];
				slot.needs = new int[needsLen];
				return true;
			}

			if (recipeId > 0)
			{
				Plugin.Log.LogWarning($"[recipe] 配方 {recipeId} 缺少执行数据或原型，已清空槽位");
			}
			slot.recipeId = 0;
			slot.recipeType = ERecipeType.None;
			slot.recipeExecuteData = null;
			slot.served = null;
			slot.incServed = null;
			slot.needs = null;
			slot.produced = null;
			return recipeId <= 0;
		}

		/// <summary>把配方写进装配组件（原有 SetSlotRecipe 的后半段）。</summary>
		private bool ApplyRecipeToPool(int index, int poolId, int recipeId)
		{
			FactorySystem fs = ((factory != null) ? factory.factorySystem : null);
			if (fs == null || fs.assemblerPool == null || poolId <= 0 || poolId >= fs.assemblerPool.Length)
			{
				return false;
			}
			bool ok = WriteDetachedSlotRecipe(ref fs.assemblerPool[poolId], recipeId);
			fs.assemblerPool[poolId].pcId = hubPcId;
			int appliedRecipe = fs.assemblerPool[poolId].recipeId;
			lastSeenRecipe[index] = appliedRecipe;
			// H-M1：换/清配方时清掉该槽喂入等级快照，避免旧配方等级污染新配方产物点数。
			ClearSlotFeedLevels(index);
			RefreshHubSign();
			PushNeedsToEntity();
			return ok && appliedRecipe == ((recipeId > 0) ? recipeId : 0);
		}

		private void RecordAllocation(int[] filters, int inputCount, int productCount, bool ok, string reason)
		{
			if (filters != null)
			{
				allocFilters = new int[filters.Length];
				Array.Copy(filters, allocFilters, filters.Length);
			}
			else
			{
				allocFilters = new int[HubConst.GridCount];
			}
			allocInputCount = inputCount;
			allocProductCount = productCount;
			allocReservedCount = HubConst.ReservedGrids;
			allocOk = ok;
			allocReason = reason ?? "";
			allocRevision++;
		}

		/// <summary>hub-debug.json 里的分配表。</summary>
		public void AppendAllocationJson(StringBuilder sb)
		{
			StorageComponent st = ((factory != null) ? EnsureStorage() : null);
			int num = ((st != null) ? Mathf.Min(st.size, st.grids.Length) : 0);
			sb.Append("{\"ok\":").Append(allocOk ? "true" : "false");
			sb.Append(",\"revision\":").Append(allocRevision);
			sb.Append(",\"size\":").Append(num);
			sb.Append(",\"inputCount\":").Append(allocInputCount);
			sb.Append(",\"productCount\":").Append(allocProductCount);
			sb.Append(",\"reservedCount\":").Append(allocReservedCount);
			if (!allocOk && !string.IsNullOrEmpty(allocReason))
			{
				sb.Append(",\"reason\":\"").Append(HubDebug.Escape(allocReason)).Append('"');
			}
			sb.Append(",\"grids\":[");
			int num2 = 0;
			for (int i = 0; i < num; i++)
			{
				int num3 = ((i < allocFilters.Length) ? allocFilters[i] : 0);
				if (num3 <= 0)
				{
					continue;
				}
				if (num2++ > 0)
				{
					sb.Append(',');
				}
				string text = ((i < allocInputCount) ? "input" : "product");
				sb.Append("{\"i\":").Append(i).Append(",\"item\":").Append(num3).Append(",\"role\":\"").Append(text).Append('"');
				if (st != null)
				{
					sb.Append(",\"count\":").Append(st.grids[i].count);
				}
				sb.Append('}');
			}
			sb.Append("],\"reservedGrids\":[");
			for (int j = 0; j < allocReservedCount && num - 1 - j >= 0; j++)
			{
				if (j > 0)
				{
					sb.Append(',');
				}
				sb.Append(num - 1 - j);
			}
			sb.Append("]}");
		}

		/// <summary>自检用：统计枢纽内物品总量（仓库 + 槽位 served + produced），用来验证换配方不丢件。</summary>
		public int DebugTotalItems()
		{
			int num = 0;
			StorageComponent st = ((factory != null) ? EnsureStorage() : null);
			if (st != null)
			{
				lock (StorageMutex(st))
				{
					int num2 = Mathf.Min(st.size, st.grids.Length);
					for (int i = 0; i < num2; i++)
					{
						if (st.grids[i].count > 0)
						{
							num += st.grids[i].count;
						}
					}
				}
			}
			FactorySystem fs = ((factory != null) ? factory.factorySystem : null);
			if (fs != null)
			{
				for (int j = 0; j < slotIds.Length; j++)
				{
					if (!TryGetSlotRef(fs, j, out var slot))
					{
						continue;
					}
					if (slot.served != null)
					{
						for (int k = 0; k < slot.served.Length; k++)
						{
							num += slot.served[k];
						}
					}
					if (slot.produced != null)
					{
						for (int l = 0; l < slot.produced.Length; l++)
						{
							num += slot.produced[l];
						}
					}
				}
			}
			return num;
		}
	}
}
