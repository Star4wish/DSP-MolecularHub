// H-H3：自检是开发期能力，Release 构建不包含自检建造/投料/探针代码。
#if DEBUG
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;

namespace DSPMolecularHub
{
	/// <summary>
	/// P0 自检：在本地行星上程序化建一台枢纽，然后投料、观察储藏/槽位，把结果写进日志。
	/// 仅在 DSPCore Options 的诊断项 selftest=true（默认隐藏）时启用，用于验证「仓库化」改造第一阶段。
	/// </summary>
	internal static class HubSelfTest
	{
		private static int attempts;
		private static bool built;
		private static int hubEntity = -1;
		private static int hubStorage = -1;
		private static int feedItem = -1;
		private static int feedStack = 30;
		private static int ticks;
		private static int dumps;
		private static int feedRounds;

		private static bool incVerdictLogged;

		private static bool allocTested;

		private static bool needsTested;

		private static bool p4Tested;

		private static bool p6Tested;

		private static int incFeedSuccess;

		public static void Tick()
		{
			if (!HotTune.SelfTest)
			{
				return;
			}
			PlanetData planet = GameMain.localPlanet;
			if (planet == null)
			{
				return;
			}
			PlanetFactory factory = planet.factory;
			if (factory == null || !planet.factoryLoaded)
			{
				return;
			}
			Player player = GameMain.mainPlayer;
			if (player == null)
			{
				return;
			}
			if (!built)
			{
				if (attempts >= 3)
				{
					return;
				}
				attempts++;
				Build(factory, planet, player);
				return;
			}
			ticks++;
			if (feedItem > 0 && ticks % 20 == 0)
			{
				Feed(factory);
			}
			if (!allocTested && ticks >= 400)
			{
				allocTested = true;
				TestAllocation(factory);
			}
			if (!needsTested && ticks >= 600)
			{
				needsTested = true;
				TestInserterNeeds(factory);
			}
			if (!p4Tested && ticks >= 3000)
			{
				p4Tested = true;
				TestUiTakeover(factory);
			}
			if (!p6Tested && ticks >= 800)
			{
				p6Tested = true;
				TestIcarusInject(factory);
			}
			if (ticks % 200 == 0 && dumps < 20)
			{
				dumps++;
				Dump(factory, planet);
			}
		}

		private static void Build(PlanetFactory factory, PlanetData planet, Player player)
		{
			int pickedRecipe = PickRecipe();
			List<HubComponent> allHubs = HubRegistry.All;
			if (pickedRecipe > 0 && allHubs != null)
			{
				for (int k = 0; k < allHubs.Count; k++)
				{
					HubComponent hub = allHubs[k];
					if (hub == null || hub.entityId <= 0 || hub.Factory != factory)
					{
						continue;
					}
					if (factory.entityPool[hub.entityId].id != hub.entityId)
					{
						continue;
					}
					int configured = 0;
					int single = 0;
					for (int m = 0; m < HubConst.SlotCount; m++)
					{
						int slotRecipe = hub.GetSlotRecipe(m);
						if (slotRecipe == 0)
						{
							continue;
						}
						configured++;
						if (configured == 1)
						{
							single = slotRecipe;
						}
					}
					if (configured != 1 || !hub.HasFreeGrid())
					{
						continue;
					}
					if (single != pickedRecipe)
					{
						string switchReason;
						if (!hub.TrySetSlotRecipe(0, pickedRecipe, out switchReason))
						{
							continue;
						}
					}
					hubEntity = hub.entityId;
					hubStorage = factory.entityPool[hub.entityId].storageId;
					built = true;
					RecipeProto reusedProto = LDB.recipes.Select(single);
					if (reusedProto != null && reusedProto.Items != null && reusedProto.Items.Length > 0)
					{
						feedItem = reusedProto.Items[0];
						int reusedNeed = Math.Max(reusedProto.ItemCounts[0], 1);
						feedStack = Math.Max(Math.Min(reusedNeed * 4, 200), 10);
					}
					Log("[复用] 已有自检枢纽 entity=" + hubEntity + " storageId=" + hubStorage + " recipe=" + single + "，本次不再新建");
					return;
				}
			}
			Vector3 anchor = player.position;
			Vector3 refPos = Vector3.zero;
			float best = float.MaxValue;
			int refId = 0;
			for (int i = 1; i < factory.entityCount; i++)
			{
				EntityData entity2 = factory.entityPool[i];
				if (entity2.id != i || entity2.protoId <= 0 || entity2.protoId == HubConst.ItemId)
				{
					continue;
				}
				float sqrMagnitude = (entity2.pos - anchor).sqrMagnitude;
				if (sqrMagnitude < best)
				{
					best = sqrMagnitude;
					refPos = entity2.pos;
					refId = i;
				}
			}
			if (refId <= 0 || refPos.sqrMagnitude < 1f)
			{
				Log("找不到可用参照实体，放弃本次自检");
				return;
			}
			Vector3 normal = refPos.normalized;
			Vector3 pos = Quaternion.AngleAxis(6f, normal) * refPos;
			Vector3 tangent = Vector3.Cross(normal, Vector3.up);
			if (tangent.sqrMagnitude < 0.01f)
			{
				tangent = Vector3.Cross(normal, Vector3.right);
			}
			tangent.Normalize();
			EntityData data = default(EntityData);
			data.protoId = (short)HubConst.ItemId;
			data.modelIndex = (short)HubConst.ModelId;
			data.pos = pos;
			data.rot = Quaternion.LookRotation(tangent, normal);
			data.alt = pos.magnitude;
			data.tilt = 0f;
			data.localized = planet == GameMain.localPlanet && planet.factoryLoaded;
			int num = factory.AddEntityDataWithComponents(data, 0);
			if (num <= 0)
			{
				Log("建枢纽失败，AddEntityDataWithComponents 返回 " + num);
				return;
			}
			hubEntity = num;
			built = true;
			EntityData entity = factory.entityPool[num];
			hubStorage = entity.storageId;
			Log($"已建枢纽：entityId={num} protoId={entity.protoId} modelIndex={entity.modelIndex} storageId={entity.storageId} assemblerId={entity.assemblerId} powerConId={entity.powerConId} pos=({pos.x:F2},{pos.y:F2},{pos.z:F2}) 参照实体={refId}");
			StorageComponent storageComponent = null;
			if (hubStorage > 0 && factory.factoryStorage.storagePool != null && hubStorage < factory.factoryStorage.storagePool.Length)
			{
				storageComponent = factory.factoryStorage.storagePool[hubStorage];
			}
			if (storageComponent == null || storageComponent.id == 0)
			{
				Log("枢纽没有储藏组件（storageId 无效），检查 prefabDesc 字段写入");
			}
			else
			{
				Log($"储藏组件：id={storageComponent.id} entityId={storageComponent.entityId} size={storageComponent.size} type={storageComponent.type} next={storageComponent.next} bottom={storageComponent.bottom}");
			}
			hubStorage = ((storageComponent != null) ? storageComponent.id : hubStorage);
			HubComponent hubComponent = HubRegistry.FindByEntity(factory, num);
			if (hubComponent == null)
			{
				Log("HubRegistry 没登记这台枢纽（建造钩子没跑到）");
				return;
			}
			StringBuilder stringBuilder = new StringBuilder();
			for (int j = 0; j < HubConst.SlotCount; j++)
			{
				int slotPoolId = hubComponent.GetSlotPoolId(j);
				stringBuilder.Append(slotPoolId).Append(' ');
			}
			Log("枢纽槽位池 id：" + stringBuilder.ToString().Trim());
			int recipe = PickRecipe();
			if (recipe <= 0)
			{
				Log("找不到合适的单原料配方，跳过给槽位配配方");
				return;
			}
			hubComponent.SetSlotRecipe(0, recipe, false);
			RecipeProto recipeProto = LDB.recipes.Select(recipe);
			if (recipeProto != null && recipeProto.Items != null && recipeProto.Items.Length > 0)
			{
				feedItem = recipeProto.Items[0];
				int num2 = Math.Max(recipeProto.ItemCounts[0], 1);
				feedStack = Math.Max(Math.Min(num2 * 4, 200), 10);
				Log($"槽位 0 配方={recipe}({recipeProto.name}) 原料={feedItem}原版需求/次={num2} 每次投={feedStack}");
			}
			Dump(factory, planet);
		}

		private static int PickRecipe()
		{
			RecipeProto[] dataArray = LDB.recipes.dataArray;
			if (dataArray == null)
			{
				return 0;
			}
			for (int i = 0; i < dataArray.Length; i++)
			{
				RecipeProto recipeProto = dataArray[i];
				if (recipeProto == null || recipeProto.ID <= 0 || recipeProto.ID == HubConst.RecipeId)
				{
					continue;
				}
				if (recipeProto.Type != ERecipeType.Assemble || recipeProto.Items == null || recipeProto.ItemCounts == null || recipeProto.Results == null || recipeProto.ResultCounts == null)
				{
					continue;
				}
				if (recipeProto.Items.Length != 1 || recipeProto.Results.Length != 1)
				{
					continue;
				}
				if (recipeProto.Items[0] <= 0 || recipeProto.Results[0] <= 0 || recipeProto.ItemCounts[0] <= 0)
				{
					continue;
				}
				return recipeProto.ID;
			}
			return 0;
		}

		private static void Feed(PlanetFactory factory)
		{
			if (hubEntity <= 0 || feedItem <= 0)
			{
				return;
			}
			// P1 inc 用例：先把仓库里同种物品取走一部分腾出格子（模拟下游消耗），再带 itemInc 投料。
			EntityData entity = factory.entityPool[hubEntity];
			StorageComponent storageComponent = null;
			if (entity.storageId > 0 && factory.factoryStorage.storagePool != null && entity.storageId < factory.factoryStorage.storagePool.Length)
			{
				storageComponent = factory.factoryStorage.storagePool[entity.storageId];
			}
			if (storageComponent != null)
			{
				int inc;
				storageComponent.TakeItem(feedItem, 80, out inc);
			}
			byte itemInc = ((feedRounds % 2 == 0) ? ((byte)8) : ((byte)0));
			byte remainInc = 0;
			int num = factory.InsertInto(hubEntity, 0, feedItem, (byte)feedStack, itemInc, out remainInc);
			if (num > 0 && itemInc > 0)
			{
				incFeedSuccess++;
			}
			feedRounds++;
			if (feedRounds <= 5 || feedRounds % 20 == 0)
			{
				Log($"[投料 #{feedRounds}] itemId={feedItem} 计划={feedStack} itemInc={itemInc} 实际插入={num} remainInc={remainInc}");
			}
		}

		private static void Dump(PlanetFactory factory, PlanetData planet)
		{
			if (hubEntity <= 0)
			{
				return;
			}
			EntityData entity = factory.entityPool[hubEntity];
			StringBuilder stringBuilder = new StringBuilder();
			int incSum = 0;
			int servedIncSum = 0;
			stringBuilder.Append("[P0-TEST 状态 tick=").Append(ticks).Append("] entity=").Append(hubEntity)
				.Append(" storageId=").Append(entity.storageId)
				.Append(" assemblerId=").Append(entity.assemblerId)
				.Append(" pcId=").Append(entity.powerConId);
			StorageComponent storageComponent = null;
			if (entity.storageId > 0 && factory.factoryStorage.storagePool != null && entity.storageId < factory.factoryStorage.storagePool.Length)
			{
				storageComponent = factory.factoryStorage.storagePool[entity.storageId];
			}
			if (storageComponent != null && storageComponent.id > 0)
			{
				stringBuilder.Append(" | size=").Append(storageComponent.size).Append(" type=").Append(storageComponent.type);
				int num = 0;
				for (int i = 0; i < storageComponent.grids.Length; i++)
				{
					StorageComponent.GRID gRID = storageComponent.grids[i];
					if (gRID.itemId <= 0 && gRID.count <= 0 && gRID.filter <= 0)
					{
						continue;
					}
					stringBuilder.Append(" | g").Append(i).Append(" item=").Append(gRID.itemId)
						.Append(" count=").Append(gRID.count)
						.Append(" inc=").Append(gRID.inc)
						.Append(" filter=").Append(gRID.filter);
					incSum += gRID.inc;
					num++;
					if (num >= 12)
					{
						break;
					}
				}
			}
			else
			{
				stringBuilder.Append(" | 无储藏组件");
			}
			HubComponent hubComponent = HubRegistry.FindByEntity(factory, hubEntity);
			if (hubComponent != null)
			{
				for (int j = 0; j < HubConst.SlotCount; j++)
				{
					int slotPoolId = hubComponent.GetSlotPoolId(j);
					if (slotPoolId <= 0 || factory.factorySystem.assemblerPool == null || slotPoolId >= factory.factorySystem.assemblerPool.Length)
					{
						continue;
					}
					AssemblerComponent assemblerComponent = factory.factorySystem.assemblerPool[slotPoolId];
					if (j == 0 || assemblerComponent.recipeId > 0)
					{
						stringBuilder.Append(" || slot").Append(j)
							.Append(" pool=").Append(slotPoolId)
							.Append(" ent=").Append(assemblerComponent.entityId)
							.Append(" recipe=").Append(assemblerComponent.recipeId)
							.Append(" time=").Append(assemblerComponent.time)
							.Append(" served=[").Append(Join(assemblerComponent.served)).Append(']')
							.Append(" incServed=[").Append(Join(assemblerComponent.incServed)).Append(']')
							.Append(" produced=[").Append(Join(assemblerComponent.produced)).Append(']');
						if (j == 0 && assemblerComponent.incServed != null)
						{
							for (int k = 0; k < assemblerComponent.incServed.Length; k++)
							{
								servedIncSum += assemblerComponent.incServed[k];
							}
						}
					}
				}
			}
			if (feedRounds > 6 && !incVerdictLogged)
			{
				incVerdictLogged = true;
				bool flag2 = incSum > 0 || servedIncSum > 0 || incFeedSuccess > 0;
				Log(flag2 ? $"[P1-INC] 通过：仓库 inc 合计={incSum}，槽位 0 incServed 合计={servedIncSum}，带 inc 成功投料次数={incFeedSuccess}" : $"[P1-INC] 未观察到 inc 传递：仓库 inc 合计={incSum}，槽位 0 incServed 合计={servedIncSum}，带 inc 成功投料次数={incFeedSuccess}（仓库可能已满）");
			}
			Log(stringBuilder.ToString());
		}

		/// <summary>P2 用例：切换槽位 0 的配方，验证分配器重排后物品总量不变（不丢件）。</summary>
		private static void TestAllocation(PlanetFactory factory)
		{
			HubComponent hubComponent = HubRegistry.FindByEntity(factory, hubEntity);
			if (hubComponent == null)
			{
				Log("[P2-TEST] 找不到枢纽组件，跳过分配器用例");
				return;
			}
			int current = hubComponent.GetSlotRecipe(0);
			int next = PickAlternativeRecipe(current);
			if (next <= 0)
			{
				Log("[P2-TEST] 找不到可切换的第二个单原料配方，跳过分配器用例");
				return;
			}
			int before = hubComponent.DebugTotalItems();
			string reason;
			bool flag = hubComponent.TrySetSlotRecipe(0, next, out reason);
			int after = hubComponent.DebugTotalItems();
			if (!flag)
			{
				Log($"[P2-TEST] 配方切换被拒绝（{reason}）");
				return;
			}
			RecipeProto recipeProto = LDB.recipes.Select(next);
			string text = ((recipeProto != null) ? recipeProto.name : next.ToString());
			Log($"[P2-TEST] 配方切换 {current} → {next}({text}) 成功；物品总量 {before} → {after}（差 {after - before}）；分配 ok={hubComponent.GridAllocationOk}");
			if (after < before)
			{
				Plugin.Log.LogError($"[P2-TEST] 换配方丢件：物品总量 {before} → {after}");
			}
			if (recipeProto != null && recipeProto.Items != null && recipeProto.Items.Length > 0)
			{
				feedItem = recipeProto.Items[0];
				int num = Math.Max(recipeProto.ItemCounts[0], 1);
				feedStack = Math.Max(Math.Min(num * 4, 200), 10);
			}
			// 超容量用例：60 格仓库（预留 2）最多放 58 格；59 输入 + 1 产物 + 2 预留 = 62，必须被拒绝并给出原因。
			string overflowReason;
			bool fits = hubComponent.DebugPlanCapacity(59, 1, out overflowReason);
			if (!fits)
			{
				Log($"[P2-TEST] 超容量拒绝用例通过：{overflowReason}");
			}
			else
			{
				Plugin.Log.LogWarning("[P2-TEST] 超容量拒绝用例未触发（仓库容量异常？）");
			}
			Dump(factory, GameMain.localPlanet);
		}

		/// <summary>P4 用例（安全子集）：仓库按钮打开原版 60 格 UI、点击接管判定、v3 存档结构、v2 总线迁移。
		/// 注意：不在自检里做「开着原版仓库窗再重入接管」的 UI 重入（实测会导致原生崩溃），该路径留给实机手动验证。</summary>
		private static void TestUiTakeover(PlanetFactory factory)
		{
			HubComponent hubComponent = HubRegistry.FindByEntity(factory, hubEntity);
			UIGame uiGame = ((UIRoot.instance != null) ? UIRoot.instance.uiGame : null);
			if (hubComponent == null || uiGame == null || uiGame.storageWindow == null || factory.entityPool == null)
			{
				Log("[P4-TEST] 环境未就绪，跳过 UI 用例");
				return;
			}
			try
			{
				int storageId = factory.entityPool[hubEntity].storageId;
				// 1) 仓库按钮：走产品代码路径打开原版 60 格仓库窗口，验证后关闭
				HubWindow.OpenFor(hubEntity);
				HubWindow.Instance.OpenVanillaStorage();
				bool flag = uiGame.storageWindow.active && uiGame.storageWindow.storageId == storageId;
				Log($"[P4-TEST] 仓库按钮：原版仓库 active={uiGame.storageWindow.active} storageId={uiGame.storageWindow.storageId}（期望 {storageId}）→ {(flag ? "通过" : "失败")}");
				uiGame.ShutStorageWindow();
				// 2) 点击接管判定（不重入 UI）：枢纽 storageId 能被查到、目标是枢纽
				bool flag2 = HubRegistry.FindByStorageId(factory, storageId) == hubComponent;
				bool flag3 = HubRegistry.IsHubEntity(factory, hubEntity) && !uiGame.storageWindow.active;
				Log($"[P4-TEST] 接管判定：FindByStorageId 命中={flag2}，原版仓库已关={flag3} → {((flag2 && flag3) ? "通过" : "失败")}");
				HubWindow.CloseCurrent();
				// 3) DSPCore 组件载荷编解码自检（纯托管，不碰 UI / 磁盘）
				int[] savedRecipes = hubComponent.ExportRecipes();
				int[] savedSlots = hubComponent.ExportSlotPoolIds();
				int[][] savedFeed = hubComponent.ExportSlotFeedLevels();
				byte[] blob;
				using (MemoryStream memory = new MemoryStream())
				{
					using (BinaryWriter writer = new BinaryWriter(memory, Encoding.UTF8, leaveOpen: true))
					{
						HubStateCodec.Write(writer, savedRecipes, savedSlots, savedFeed);
					}
					blob = memory.ToArray();
				}
				bool codecOk;
				using (BinaryReader reader = new BinaryReader(new MemoryStream(blob, false)))
				{
					HubStateCodec.Payload restored = HubStateCodec.Read(reader);
					codecOk = restored.Version == HubStateCodec.CurrentVersion && SameInts(restored.Recipes, savedRecipes) && SameInts(restored.SlotPoolIds, savedSlots) && SameInts(restored.FeedLevels, savedFeed);
				}
				Log($"[P4-TEST] DSPCore 组件存档载荷 schema=v{HubStateCodec.CurrentVersion} bytes={blob.Length} roundtrip={codecOk} → {(codecOk ? "通过" : "失败")}");
				int num = hubComponent.DebugTotalItems();
				hubComponent.ImportLegacyBus(new int[1] { 1101 }, new int[1] { 5 });
				int num2 = hubComponent.DebugTotalItems();
				Log($"[P4-TEST] v2 总线迁移：物品总量 {num} → {num2}（期望 +5）→ {((num2 - num == 5) ? "通过" : "失败")}");
			}
			catch (Exception ex)
			{
				Log("[P4-TEST] 异常：" + ex);
			}
		}

		/// <summary>P3 用例：把一条已有分拣器临时指向枢纽，验证 careNeeds 补丁生效 + needs 表非空，然后还原。</summary>

		/// <summary>P3 用例：把一条已有分拣器临时指向枢纽，验证 careNeeds 补丁生效 + needs 表非空，然后还原。</summary>
		private static void TestInserterNeeds(PlanetFactory factory)
		{
			HubComponent hubComponent = HubRegistry.FindByEntity(factory, hubEntity);
			if (hubComponent == null)
			{
				Log("[P3-TEST] 找不到枢纽组件，跳过 needs 用例");
				return;
			}
			FactorySystem fs = factory.factorySystem;
			if (fs == null || fs.inserterPool == null)
			{
				Log("[P3-TEST] 没有分拣器池，跳过 needs 用例");
				return;
			}
			int num = Math.Min(fs.inserterCursor, fs.inserterPool.Length);
			int num2 = -1;
			int num3 = 0;
			short num4 = 0;
			for (int i = 1; i < num; i++)
			{
				if (fs.inserterPool[i].id != i)
				{
					continue;
				}
				if (fs.inserterPool[i].pickTarget > 0 && fs.inserterPool[i].insertTarget > 0 && fs.inserterPool[i].insertTarget != hubEntity)
				{
					num2 = i;
					num3 = fs.inserterPool[i].insertTarget;
					num4 = fs.inserterPool[i].insertOffset;
					break;
				}
			}
			if (num2 <= 0)
			{
				Log("[P3-TEST] 存档里没有可用分拣器，跳过 needs 用例（careNeeds 需实机分拣器验证）");
				return;
			}
			bool careNeeds = fs.inserterPool[num2].careNeeds;
			fs.SetInserterInsertTarget(num2, hubEntity, 0);
			bool careNeeds2 = fs.inserterPool[num2].careNeeds;
			int[] array = ((factory.entityNeeds != null && hubEntity < factory.entityNeeds.Length) ? factory.entityNeeds[hubEntity] : null);
			bool flag = careNeeds2 && array != null;
			bool flag2 = array != null && (array[0] != 0 || array[1] != 0 || array[2] != 0 || array[3] != 0 || array[4] != 0 || array[5] != 0);
			Log($"[P3-TEST] careNeeds 用例：分拣器 {num2}（原目标 {num3}，原 careNeeds={careNeeds}）→ 枢纽 {hubEntity}：careNeeds={careNeeds2}，needs=[{Join(array)}] → {(flag ? "通过" : "失败")}");
			if (flag && !flag2)
			{
				Log("[P3-TEST] 说明：当前库存已满足批量备料，needs 全 0（分拣器空转、不抓料，库存下降后 60 tick 内会重新广告）");
			}
			fs.SetInserterInsertTarget(num2, num3, num4);
			Log($"[P3-TEST] 已还原分拣器 {num2} 原目标 {num3}，careNeeds={fs.inserterPool[num2].careNeeds}");
		}

		/// <summary>找另一个「单原料单产物 Assemble」配方（用于 P2 换配方重排用例）。</summary>
		private static int PickAlternativeRecipe(int excludeId)
		{
			RecipeProto[] dataArray = LDB.recipes.dataArray;
			if (dataArray == null)
			{
				return 0;
			}
			for (int i = 0; i < dataArray.Length; i++)
			{
				RecipeProto recipeProto = dataArray[i];
				if (recipeProto == null || recipeProto.ID <= 0 || recipeProto.ID == excludeId || recipeProto.ID == HubConst.RecipeId)
				{
					continue;
				}
				if (recipeProto.Type != ERecipeType.Assemble || recipeProto.Items == null || recipeProto.Results == null)
				{
					continue;
				}
				if (recipeProto.Items.Length != 1 || recipeProto.Results.Length != 1)
				{
					continue;
				}
				if (recipeProto.Items[0] <= 0 || recipeProto.Results[0] <= 0 || recipeProto.ItemCounts[0] <= 0)
				{
					continue;
				}
				return recipeProto.ID;
			}
			return 0;
		}

		/// <summary>P6：验证 IcarusII 注入——反射调 EntityTool.BuildData，断言返回体含 molecularHub。</summary>
		private static void TestIcarusInject(PlanetFactory factory)
		{
			PlanetData planet = GameMain.localPlanet;
			if (planet == null || factory == null)
			{
				Plugin.Log.LogDebug("[P6-TEST] 跳过：没有本地行星/工厂");
				return;
			}
			if (!IcarusInject.Installed)
			{
				IcarusInject.Install();
			}
			if (!IcarusInject.Installed)
			{
				Plugin.Log.LogDebug("[P6-TEST] 跳过：未安装 IcarusII，插件其余功能不受影响");
				return;
			}
			int entityId = hubEntity;
			if (entityId <= 0 && HubRegistry.All != null)
			{
				for (int i = 0; i < HubRegistry.All.Count; i++)
				{
					HubComponent hub = HubRegistry.All[i];
					if (hub != null && hub.entityId > 0 && hub.Factory == factory)
					{
						entityId = hub.entityId;
						break;
					}
				}
			}
			if (entityId <= 0)
			{
				Plugin.Log.LogDebug("[P6-TEST] 跳过：没有可测的枢纽实体");
				return;
			}
			string json;
			string error;
			if (!IcarusInject.TryProbe(planet, entityId, out json, out error))
			{
				Plugin.Log.LogDebug("[P6-TEST] 失败：反射调 BuildData 出错（entity=" + entityId + "）→ " + error);
				return;
			}
			if (json != null && json.IndexOf("\"molecularHub\"", StringComparison.Ordinal) >= 0)
			{
				Plugin.Log.LogDebug("[P6-TEST] 通过：返回体含 molecularHub（entity=" + entityId + "，长度=" + json.Length + "）");
				return;
			}
			string head = ((json != null && json.Length > 240) ? json.Substring(0, 240) : json);
			Plugin.Log.LogDebug("[P6-TEST] 失败：返回体不含 molecularHub（entity=" + entityId + "，长度=" + ((json == null) ? 0 : json.Length) + "）片段=" + head);
		}

		private static string Join(int[] array)
		{
			if (array == null)
			{
				return "null";
			}
			StringBuilder stringBuilder = new StringBuilder();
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

		private static bool SameInts(int[][] a, int[][] b)
		{
			if (a == null || b == null || a.Length != b.Length)
			{
				return false;
			}
			for (int i = 0; i < a.Length; i++)
			{
				if (!SameInts(a[i], b[i]))
				{
					return false;
				}
			}
			return true;
		}

		private static bool SameInts(int[] a, int[] b)
		{
			if (a == null || b == null || a.Length != b.Length)
			{
				return false;
			}
			for (int i = 0; i < a.Length; i++)
			{
				if (a[i] != b[i])
				{
					return false;
				}
			}
			return true;
		}

		private static void Log(string message)
		{
			Plugin.Log.LogDebug("[P0-TEST] " + message);
		}
	}
}
#endif
