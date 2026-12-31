using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Text;
using UnityEngine;
using UnityEngine.UI;

namespace DSPMolecularHub
{
	internal sealed partial class HubComponent : DSPCore.CoreFactoryComponent
	{
		public int entityId;


		private StorageComponent storage;




		private int[] slotIds = new int[8];

		private readonly int[] lastSeenRecipe = new int[8];

		// §1：RecipeSlots 可把单配方输入扩到远超原版 6 种；需求广告表扩容到 8 槽 × 32 种。
		private readonly int[] uiReqTypes = new int[256];

		private int uiReqTypeCount;

		private readonly int[] uiUnadvExternalIds = new int[64];

		private int uiUnadvExternalCount;

		private int uiExternalInputCount;

		private int uiAllInputCount;

		private int hubPcId;

		private PlanetFactory factory;


		private int lastSignFirst = -1;

		private int signLogCount;





		private float hubAnimTime;

		private bool hubAnimInit;

		private int hubNormFrame = -1;

		private int hubNormErrorCount;


		public int ExternalInputTypeCount => uiExternalInputCount;

		public int AllInputTypeCount => uiAllInputCount;

		public int WorkingSlotCount
		{
			get
			{
				int num = 0;
				FactorySystem factorySystem = ((factory != null) ? factory.factorySystem : null);
				if (factorySystem == null)
				{
					return 0;
				}
				for (int i = 0; i < slotIds.Length; i++)
				{
					if (TryGetSlotRef(factorySystem, i, out var slot) && slot.recipeId != 0 && slot.replicating)
					{
						num++;
					}
				}
				return num;
			}
		}

		public int OccupiedSlotCount
		{
			get
			{
				int num = 0;
				for (int i = 0; i < 8; i++)
				{
					if (GetSlotRecipe(i) != 0)
					{
						num++;
					}
				}
				return num;
			}
		}

		/// <summary>P1：仓库化后不再有接口槽位概念，恒返回 -1；保留该属性是为了让旧调用点继续短路。</summary>
		public int InterfacePoolId => -1;











		public void OnAdded(PrebuildData data, PlanetFactory planet)
		{
			Init(planet);
		}



		internal static void GiveToPlayer(Player player, int itemId, int count, int objId)
		{
			GiveToPlayer(player, itemId, count, 0, objId);
		}

		/// <summary>0.2.2：退还物品时把品质点数一起交给玩家（旧版写死 inc=0，退款/拆除必丢点）。</summary>
		internal static void GiveToPlayer(Player player, int itemId, int count, int inc, int objId)
		{
			if (player == null || itemId <= 0 || count <= 0)
			{
				return;
			}
			try
			{
				if (inc < 0)
				{
					inc = 0;
				}
				int num = player.TryAddItemToPackage(itemId, count, inc, throwTrash: true, objId);
				if (num > 0)
				{
					UIItemup.Up(itemId, num);
				}
			}
			catch (Exception ex)
			{
				Plugin.Log.LogWarning("退还物品失败 item=" + itemId + "：" + ex.Message);
			}
		}


		private void RefreshHubSign()
		{
			if (factory == null || entityId <= 0 || !IsAlive())
			{
				return;
			}
			SignData[] entitySignPool = factory.entitySignPool;
			if (entitySignPool == null || entityId >= entitySignPool.Length)
			{
				return;
			}
			int num = 0;
			int num2 = 0;
			for (int i = 0; i < 8; i++)
			{
				int slotRecipe = GetSlotRecipe(i);
				if (slotRecipe != 0)
				{
					if (num == 0)
					{
						num = slotRecipe;
					}
					num2++;
				}
			}
			if (entitySignPool[entityId].signType != 0)
			{
				if (signLogCount < 120)
				{
					signLogCount++;
					Plugin.Log.LogDebug("[sign] 枢纽实体 signType=" + entitySignPool[entityId].signType + " → 压制为 0（隐藏）");
				}
				entitySignPool[entityId].signType = 0u;
			}
			if (entitySignPool[entityId].count0 != (float)num2 || lastSignFirst != num)
			{
				lastSignFirst = num;
				entitySignPool[entityId].iconType = ((num > 0) ? 2u : 0u);
				entitySignPool[entityId].iconId0 = (uint)num;
				entitySignPool[entityId].count0 = num2;
			}
		}

		// ===== P0 打样：储藏化 =====

		private StorageComponent EnsureStorage()
		{
			try
			{
				if (factory == null || factory.entityPool == null || factory.factoryStorage == null || entityId <= 0 || entityId >= factory.entityPool.Length)
				{
					return null;
				}
				StorageComponent[] array = factory.factoryStorage.storagePool;
				int num = factory.entityPool[entityId].storageId;
				if (num > 0 && array != null && num < array.Length && array[num] != null && array[num].id == num)
				{
					storage = array[num];
					return storage;
				}
				StorageComponent storageComponent = factory.factoryStorage.NewStorageComponent(entityId, HubConst.GridCount);
				if (storageComponent == null)
				{
					Plugin.Log.LogError("[P0] 枢纽实体 " + entityId + " 补建储藏组件失败（返回空）");
					return null;
				}
				storage = storageComponent;
				try
				{
					storageComponent.InitConn();
				}
				catch (Exception ex)
				{
					Plugin.Log.LogWarning("[P0] 储藏组件 InitConn 失败：" + ex.Message);
				}
				Plugin.Log.LogDebug($"[P0] 为枢纽实体 {entityId} 补建储藏组件：storageId={factory.entityPool[entityId].storageId}，size={storageComponent.size}");
				return storage;
			}
			catch (Exception ex2)
			{
				Plugin.Log.LogError("[P0] EnsureStorage 异常：" + ex2);
				return null;
			}
		}

		private void DetachEntityAssembler()
		{
			if (factory == null || factory.entityPool == null || entityId <= 0 || entityId >= factory.entityPool.Length)
			{
				return;
			}
			if (factory.entityPool[entityId].assemblerId != 0)
			{
				factory.entityPool[entityId].assemblerId = 0;
			}
		}


		/// <summary>调试总闸打开时，由 HubDebug 调用，把本枢纽的运行时状态序列化成一段 JSON（不含外层大括号）。</summary>
		public void AppendDebugJson(StringBuilder sb)
		{
			FactorySystem factorySystem = ((factory != null) ? factory.factorySystem : null);
			bool hasEntity = factory != null && factory.entityPool != null && entityId > 0 && entityId < factory.entityPool.Length;
			EntityData entityData = (hasEntity ? factory.entityPool[entityId] : default(EntityData));
			sb.Append("{\"entityId\":").Append(entityId);
			sb.Append(",\"planet\":").Append((factory != null && factory.planet != null) ? factory.planet.id : (-1));
			sb.Append(",\"protoId\":").Append(entityData.protoId);
			sb.Append(",\"assemblerId\":").Append(entityData.assemblerId);
			sb.Append(",\"storageId\":").Append(entityData.storageId);
			sb.Append(",\"powerConId\":").Append(entityData.powerConId);
			sb.Append(",\"pos\":[");
			HubDebug.AppendFloat(sb, entityData.pos.x);
			sb.Append(',');
			HubDebug.AppendFloat(sb, entityData.pos.y);
			sb.Append(',');
			HubDebug.AppendFloat(sb, entityData.pos.z);
			sb.Append("],\"storage\":");
			StorageComponent storageComponent = storage;
			if (storageComponent == null && factory != null && factory.factoryStorage != null && factory.factoryStorage.storagePool != null && entityData.storageId > 0 && entityData.storageId < factory.factoryStorage.storagePool.Length)
			{
				storageComponent = factory.factoryStorage.storagePool[entityData.storageId];
			}
			if (storageComponent == null)
			{
				sb.Append("null");
			}
			else
			{
				sb.Append("{\"id\":").Append(storageComponent.id);
				sb.Append(",\"size\":").Append(storageComponent.size);
				sb.Append(",\"type\":").Append((int)storageComponent.type);
				sb.Append(",\"bans\":").Append(storageComponent.bans);
				sb.Append(",\"grids\":[");
				int num = 0;
				int num2 = Math.Min(storageComponent.size, (storageComponent.grids != null) ? storageComponent.grids.Length : 0);
				for (int i = 0; i < num2; i++)
				{
					StorageComponent.GRID gRID = storageComponent.grids[i];
					if (gRID.itemId <= 0 && gRID.filter <= 0 && gRID.count <= 0)
					{
						continue;
					}
					if (num++ > 0)
					{
						sb.Append(',');
					}
					sb.Append("{\"i\":").Append(i);
					sb.Append(",\"item\":").Append(gRID.itemId);
					sb.Append(",\"filter\":").Append(gRID.filter);
					sb.Append(",\"count\":").Append(gRID.count);
					sb.Append(",\"inc\":").Append(gRID.inc);
					sb.Append(",\"stack\":").Append(gRID.stackSize).Append('}');
				}
				sb.Append("]}");
			}
			sb.Append(",\"slots\":[");
			for (int j = 0; j < 8; j++)
			{
				if (j > 0)
				{
					sb.Append(',');
				}
				int num3 = slotIds[j];
				sb.Append("{\"i\":").Append(j).Append(",\"pool\":").Append(num3);
				if (factorySystem != null && num3 > 0 && num3 < factorySystem.assemblerPool.Length && factorySystem.assemblerPool[num3].id == num3)
				{
					AssemblerComponent assemblerComponent = factorySystem.assemblerPool[num3];
					sb.Append(",\"poolEntityId\":").Append(assemblerComponent.entityId);
					sb.Append(",\"pcId\":").Append(assemblerComponent.pcId);
					sb.Append(",\"recipe\":").Append(assemblerComponent.recipeId);
					sb.Append(",\"recipeType\":").Append((int)assemblerComponent.recipeType);
					sb.Append(",\"time\":").Append(assemblerComponent.time);
					sb.Append(",\"speed\":").Append(assemblerComponent.speed);
					sb.Append(",\"served\":");
					HubDebug.AppendIntArray(sb, assemblerComponent.served);
					sb.Append(",\"incServed\":");
					HubDebug.AppendIntArray(sb, assemblerComponent.incServed);
					sb.Append(",\"produced\":");
					HubDebug.AppendIntArray(sb, assemblerComponent.produced);
					// 0.2.2：喂入等级快照与最终取用的批次等级（读档后应来自存档 fast feedLevels，
					// 旧存档则由 served/incServed 推导），排查丢点时可直接看这两个字段。
					sb.Append(",\"feed\":");
					HubDebug.AppendIntArray(sb, slotFeedLevels[j]);
					sb.Append(",\"inputLevel\":").Append(SlotInputLevel(j, ref assemblerComponent));
					sb.Append(",\"needs\":");
					HubDebug.AppendIntArray(sb, assemblerComponent.needs);
					if (assemblerComponent.recipeExecuteData != null)
					{
						sb.Append(",\"requires\":");
						HubDebug.AppendIntArray(sb, assemblerComponent.recipeExecuteData.requires);
						sb.Append(",\"requireCounts\":");
						HubDebug.AppendIntArray(sb, assemblerComponent.recipeExecuteData.requireCounts);
						sb.Append(",\"products\":");
						HubDebug.AppendIntArray(sb, assemblerComponent.recipeExecuteData.products);
						sb.Append(",\"productCounts\":");
						HubDebug.AppendIntArray(sb, assemblerComponent.recipeExecuteData.productCounts);
					}
				}
				sb.Append('}');
			}
			sb.Append("],\"alloc\":");
			AppendAllocationJson(sb);
			sb.Append(",\"needs\":");
			HubDebug.AppendIntArray(sb, BuildAdvertisedNeeds());
			int numNeedCare = CountCareInserters(out int numNeedTargets);
			sb.Append(",\"careInserters\":").Append(numNeedCare).Append(",\"inserterTargets\":").Append(numNeedTargets);
			sb.Append('}');
		}


		private void EnsureSlot(int index)
		{
			if (factory == null || factory.factorySystem == null)
			{
				return;
			}
			FactorySystem factorySystem = factory.factorySystem;
			if (index < 0 || index >= 8)
			{
				return;
			}
			int num = slotIds[index];
			if (num > 0 && num < factorySystem.assemblerPool.Length && factorySystem.assemblerPool[num].id == num && (factorySystem.assemblerPool[num].entityId == entityId || (HubConst.StorageMode && factorySystem.assemblerPool[num].entityId == 0)))
			{
				if (HubConst.StorageMode)
				{
					factorySystem.assemblerPool[num].pcId = hubPcId;
				}
				return;
			}
			if (HubConst.StorageMode)
			{
				int assemblerId0 = factory.entityPool[entityId].assemblerId;
				int num3 = factorySystem.NewAssemblerComponent(entityId, CurrentBaseSlotSpeedInt());
				factory.entityPool[entityId].assemblerId = assemblerId0;
				if (num3 <= 0)
				{
					Plugin.Log.LogError($"[P0] 枢纽槽位 {index} 分配 assemblerPool 组件失败（返回 {num3}），该槽位本次不可用。");
					return;
				}
				factorySystem.assemblerPool[num3].entityId = 0;
				factorySystem.assemblerPool[num3].pcId = hubPcId;
				slotIds[index] = num3;
				Plugin.Log.LogDebug($"[P0] 槽位 {index} 组件已脱离实体：pool={num3}，entityId=0，pcId={hubPcId}");
				return;
			}
			int num2 = -1;
			int assemblerId = factory.entityPool[entityId].assemblerId;
			num = factorySystem.NewAssemblerComponent(entityId, CurrentBaseSlotSpeedInt());
			if (num <= 0)
			{
				Plugin.Log.LogError($"枢纽槽位 {index} 分配 assemblerPool 组件失败（返回 {num}），该槽位本次不可用。");
				return;
			}
			if (num2 > 0 && num2 < factorySystem.assemblerPool.Length && factorySystem.assemblerPool[num2].id == num2)
			{
				factory.entityPool[entityId].assemblerId = num2;
				_ = num2;
			}
			else
			{
				factory.entityPool[entityId].assemblerId = assemblerId;
			}
			factorySystem.assemblerPool[num].pcId = hubPcId;
			slotIds[index] = num;
		}


		private void LogInitDiag(string tag)
		{
			try
			{
				FactorySystem factorySystem = ((factory != null) ? factory.factorySystem : null);
				if (factorySystem == null)
				{
					Plugin.Log.LogDebug("[F1] " + tag + "：factorySystem=null");
					return;
				}
				int assemblerId = factory.entityPool[entityId].assemblerId;
				StringBuilder stringBuilder = new StringBuilder(320);
				stringBuilder.Append("[F1] ").Append(tag).Append("：entityPool.assemblerId=")
					.Append(assemblerId)
					.Append("，assemblerCursor=")
					.Append(factorySystem.assemblerCursor)
					.Append("，slotIds=[");
				for (int i = 0; i < 8; i++)
				{
					if (i > 0)
					{
						stringBuilder.Append(',');
					}
					stringBuilder.Append(slotIds[i]);
				}
				stringBuilder.Append("]，slotRecipes=[");
				for (int j = 0; j < 8; j++)
				{
					if (j > 0)
					{
						stringBuilder.Append(',');
					}
					stringBuilder.Append(GetSlotRecipe(j));
				}
				stringBuilder.Append(']');
				stringBuilder.Append("，同实体组件=[");
				bool flag = true;
				int num = Mathf.Min(factorySystem.assemblerCursor, factorySystem.assemblerPool.Length);
				for (int k = 1; k < num; k++)
				{
					if (factorySystem.assemblerPool[k].id == k && factorySystem.assemblerPool[k].entityId == entityId)
					{
						if (!flag)
						{
							stringBuilder.Append(',');
						}
						flag = false;
						stringBuilder.Append(k).Append(':').Append(factorySystem.assemblerPool[k].recipeId)
							.Append(':')
							.Append((factorySystem.assemblerPool[k].served == null) ? (-1) : factorySystem.assemblerPool[k].served.Length);
					}
				}
				stringBuilder.Append(']');
				int value = -1;
				int num2 = Mathf.Min(factorySystem.assemblerCursor, factorySystem.assemblerPool.Length);
				for (int l = 1; l < num2; l++)
				{
					if (factorySystem.assemblerPool[l].id == l && factorySystem.assemblerPool[l].entityId == entityId && l != assemblerId && factorySystem.assemblerPool[l].recipeId == 0 && factorySystem.assemblerPool[l].served == null)
					{
						value = l;
						break;
					}
				}
				if (assemblerId > 0 && assemblerId < factorySystem.assemblerPool.Length && factorySystem.assemblerPool[assemblerId].id == assemblerId)
				{
					AssemblerComponent assemblerComponent = factorySystem.assemblerPool[assemblerId];
					stringBuilder.Append("，接口有效性：id=").Append(assemblerId).Append(" recipeId=")
						.Append(assemblerComponent.recipeId)
						.Append(" entityId=")
						.Append(assemblerComponent.entityId)
						.Append(" servedLen=")
						.Append((assemblerComponent.served == null) ? (-1) : assemblerComponent.served.Length)
						.Append(" needsLen=")
						.Append((assemblerComponent.needs == null) ? (-1) : assemblerComponent.needs.Length)
						.Append(" assemblerId字段=")
						.Append(factory.entityPool[entityId].assemblerId)
						.Append(" entityNeeds同引用=");
					bool value2 = false;
					try
					{
						int[][] entityNeeds = factory.entityNeeds;
						value2 = entityNeeds != null && entityId > 0 && entityId < entityNeeds.Length && entityNeeds[entityId] == assemblerComponent.needs;
					}
					catch
					{
					}
					stringBuilder.Append(value2);
				}
				stringBuilder.Append("，原生装配候选(recipeId=0且served=null)=").Append(value);
				bool flag2 = false;
				for (int m = 0; m < 8; m++)
				{
					if (slotIds[m] == assemblerId)
					{
						flag2 = true;
					}
				}
				stringBuilder.Append("，接口位与槽位冲突=").Append(flag2);
				if (flag2)
				{
					Plugin.Log.LogDebug(stringBuilder.ToString());
				}
				else
				{
					Plugin.Log.LogDebug(stringBuilder.ToString());
				}
			}
			catch (Exception ex)
			{
				Plugin.Log.LogDebug("[F1] 诊断日志失败：" + ex.Message);
			}
		}

		public int GetSlotRecipe(int index)
		{
			if (!TryGetSlotRef((factory != null) ? factory.factorySystem : null, index, out var slot))
			{
				return 0;
			}
			return slot.recipeId;
		}


		public int GetSlotPoolId(int index)
		{
			if (slotIds == null || index < 0 || index >= slotIds.Length)
			{
				return -1;
			}
			return slotIds[index];
		}

		public bool IsAlive()
		{
			if (factory == null || factory.entityPool == null)
			{
				return false;
			}
			if (entityId <= 0 || entityId >= factory.entityPool.Length)
			{
				return false;
			}
			if (factory.entityPool[entityId].id != entityId)
			{
				return false;
			}
			try
			{
				ItemProto itemProto = LDB.items.Select(factory.entityPool[entityId].protoId);
				return itemProto != null && itemProto.ID == HubConst.RuntimeItemId;
			}
			catch
			{
				return false;
			}
		}

		public bool TryGetSlot(int index, out AssemblerComponent slot)
		{
			return TryGetSlotRef((factory != null) ? factory.factorySystem : null, index, out slot);
		}

		private bool TryGetSlotRef(FactorySystem fs, int index, out AssemblerComponent slot)
		{
			slot = default;
			if (fs == null || slotIds == null || index < 0 || index >= slotIds.Length)
			{
				return false;
			}
			int num = slotIds[index];
			if (num <= 0 || fs.assemblerPool == null || num >= fs.assemblerPool.Length)
			{
				return false;
			}
			if (fs.assemblerPool[num].id != num)
			{
				return false;
			}
			slot = fs.assemblerPool[num];
			return true;
		}


		private static int ServedHoldSizeAt(int[] requireCounts, int k)
		{
			int num = ((k >= requireCounts.Length) ? 1 : requireCounts[k]);
			if (num < 1)
			{
				num = 1;
			}
			return Mathf.Max(num * HotTune.HoldMul, HotTune.HoldFloor);
		}


		private void WriteSlot(FactorySystem fs, int index, ref AssemblerComponent slot)
		{
			int num = slotIds[index];
			if (num > 0 && fs.assemblerPool != null && num < fs.assemblerPool.Length)
			{
				fs.assemblerPool[num] = slot;
			}
		}


		public void ApplyHubEnergyDeclaration()
		{
			if (factory == null)
			{
				return;
			}
			if (hubPcId <= 0)
			{
				hubPcId = factory.entityPool[entityId].powerConId;
			}
			if (hubPcId > 0)
			{
				PowerConsumerComponent[] consumerPool = factory.powerSystem.consumerPool;
				if (consumerPool != null && hubPcId < consumerPool.Length && consumerPool[hubPcId].id == hubPcId)
				{
					consumerPool[hubPcId].workEnergyPerTick = 360000L;
					consumerPool[hubPcId].idleEnergyPerTick = 7200L;
				}
			}
		}




		private static bool Contains(int[] arr, int length, int value)
		{
			for (int i = 0; i < length; i++)
			{
				if (arr[i] == value)
				{
					return true;
				}
			}
			return false;
		}

		private static int IndexOf(int[] arr, int length, int value)
		{
			for (int i = 0; i < length; i++)
			{
				if (arr[i] == value)
				{
					return i;
				}
			}
			return -1;
		}






		public void NormalizeVisuals()
		{
			try
			{
				if (factory == null || entityId <= 0)
				{
					return;
				}
				FactorySystem factorySystem = factory.factorySystem;
				if (factorySystem == null)
				{
					return;
				}
				AnimData[] entityAnimPool = factory.entityAnimPool;
				if (entityAnimPool == null || entityId >= entityAnimPool.Length)
				{
					return;
				}
				int frameCount = Time.frameCount;
				if (frameCount == hubNormFrame)
				{
					return;
				}
				hubNormFrame = frameCount;
				bool flag = false;
				int num = 0;
				int num2 = 0;
				for (int i = 0; i < 8; i++)
				{
					int num3 = slotIds[i];
					if (num3 <= 0 || num3 >= factorySystem.assemblerPool.Length)
					{
						continue;
					}
					AssemblerComponent assemblerComponent = factorySystem.assemblerPool[num3];
					if (assemblerComponent.id != num3)
					{
						continue;
					}
					// H-C5：仓储化后槽位是 entityId=0 的游离组件，旧判定把它们全跳过，
					// 导致枢纽动画/“正在工作”状态永远为 idle。只放行 StorageMode 的游离槽，
					// 其它挂到别处的组件仍不参与；槽速与功耗数值模型未改。
					if (assemblerComponent.entityId != entityId && !(HubConst.StorageMode && assemblerComponent.entityId == 0))
					{
						continue;
					}
					if (assemblerComponent.replicating)
					{
						flag = true;
					}
					if (assemblerComponent.recipeId > 0)
					{
						if (num == 0)
						{
							num = assemblerComponent.recipeId;
						}
						num2++;
					}
				}
				float num4 = 1f;
				PowerSystem powerSystem = factory.powerSystem;
				int num5 = ((factory.entityPool != null) ? factory.entityPool[entityId].powerConId : 0);
				if (powerSystem != null && powerSystem.consumerPool != null && num5 > 0 && num5 < powerSystem.consumerPool.Length && powerSystem.consumerPool[num5].id == num5)
				{
					PowerConsumerComponent powerConsumerComponent = powerSystem.consumerPool[num5];
					int networkId = powerConsumerComponent.networkId;
					if (powerSystem.networkServes != null && networkId >= 0 && networkId < powerSystem.networkServes.Length)
					{
						num4 = powerSystem.networkServes[networkId];
					}
					if (HotTune.PowerFix)
					{
						if (powerConsumerComponent.workEnergyPerTick <= 0)
						{
							powerConsumerComponent.workEnergyPerTick = 360000L;
						}
						if (powerConsumerComponent.idleEnergyPerTick <= 0)
						{
							powerConsumerComponent.idleEnergyPerTick = 7200L;
						}
						powerConsumerComponent.SetRequiredEnergy(flag, 1000);
						powerSystem.consumerPool[num5] = powerConsumerComponent;
					}
				}
				if (HotTune.AnimFix)
				{
					AnimData animData = entityAnimPool[entityId];
					if (!hubAnimInit)
					{
						hubAnimInit = true;
						hubAnimTime = animData.time;
					}
					float num6 = 1f / 60f * num4;
					uint num7 = (flag ? 1u : 0u);
					if (num7 == 1)
					{
						hubAnimTime += num6;
						float num8 = animData.prepare_length + animData.working_length;
						if (num8 > 0.001f && hubAnimTime > num8)
						{
							if (animData.working_length > 0.001f)
							{
								hubAnimTime -= animData.working_length;
							}
							else
							{
								hubAnimTime = animData.prepare_length;
							}
						}
					}
					else if (hubAnimTime > 0f)
					{
						if (hubAnimTime <= animData.prepare_length)
						{
							hubAnimTime -= num6;
							if (hubAnimTime < 0f)
							{
								hubAnimTime = 0f;
							}
						}
						else
						{
							hubAnimTime += num6;
							if (hubAnimTime > animData.prepare_length + animData.working_length)
							{
								hubAnimTime = animData.prepare_length;
							}
						}
					}
					animData.state = num7;
					animData.power = num4;
					animData.time = hubAnimTime;
					entityAnimPool[entityId] = animData;
				}
				SignData[] entitySignPool = factory.entitySignPool;
				if (entitySignPool != null && entityId < entitySignPool.Length)
				{
					if (entitySignPool[entityId].signType != 0)
					{
						entitySignPool[entityId].signType = 0u;
					}
					uint num9 = ((num > 0) ? 2u : 0u);
					if (entitySignPool[entityId].iconType != num9 || entitySignPool[entityId].iconId0 != (uint)num || entitySignPool[entityId].count0 != (float)num2)
					{
						entitySignPool[entityId].iconType = num9;
						entitySignPool[entityId].iconId0 = (uint)num;
						entitySignPool[entityId].count0 = num2;
					}
				}
			}
			catch (Exception ex)
			{
				if (hubNormErrorCount < 3)
				{
					hubNormErrorCount++;
					Plugin.Log.LogWarning("[visual] 归一失败：" + ex.Message);
				}
			}
		}


		public int[] ExportRecipes()
		{
			int[] array = new int[8];
			for (int i = 0; i < 8; i++)
			{
				array[i] = GetSlotRecipe(i);
			}
			return array;
		}

		/// <summary>导出 8 个配方槽的 assemblerPool 池下标（读档时按它优先重连，避免配方丢失）。</summary>
		public int[] ExportSlotPoolIds()
		{
			int[] array = new int[8];
			for (int i = 0; i < 8; i++)
			{
				array[i] = GetSlotPoolId(i);
			}
			return array;
		}

		/// <summary>按存档记录的池下标重连配方槽（池下标在存/读档之间稳定）。
		/// H-C4：必须在 Init 之前调用，并同步 lastSeenRecipe，否则 Init 的 DetectExternalRecipeChanges
		/// 会把读档后的槽位缓存（served/incServed/produced）当成“外部改配方”清空。</summary>
		public void AdoptSlotPoolIds(int[] ids)
		{
			if (ids == null || factory == null || factory.factorySystem == null)
			{
				return;
			}
			FactorySystem factorySystem = factory.factorySystem;
			if (factorySystem.assemblerPool == null)
			{
				return;
			}
			int num = 0;
			for (int i = 0; i < 8 && i < ids.Length; i++)
			{
				int num2 = ids[i];
				if (num2 <= 0 || num2 >= factorySystem.assemblerPool.Length)
				{
					continue;
				}
				if (factorySystem.assemblerPool[num2].id != num2 || factorySystem.assemblerPool[num2].entityId > 0)
				{
					continue;
				}
				if (IsSlotRegistered(num2))
				{
					continue;
				}
				slotIds[i] = num2;
				lastSeenRecipe[i] = factorySystem.assemblerPool[num2].recipeId;
				factorySystem.assemblerPool[num2].pcId = hubPcId;
				num++;
			}
			if (num > 0)
			{
				Plugin.Log.LogDebug($"[save] 实体 {entityId}：按存档槽位下标重连 {num} 个配方槽");
			}
		}

		/// <summary>H-C4：读档批量恢复配方。存活槽（池内已有配方，含 DSPCore 重映射后的 ID）以池内为准；
		/// 空槽才套用存档配方。全部写完后仅重建一次分配，且 returnOrphansToPlayer=false 不驱逐其它槽库存。</summary>
		public void ImportRecipes(int[] recipes)
		{
			FactorySystem fs = ((factory != null) ? factory.factorySystem : null);
			if (recipes == null || fs == null || fs.assemblerPool == null)
			{
				return;
			}
			for (int i = 0; i < 8; i++)
			{
				if (!TryGetSlotRef(fs, i, out var slot))
				{
					continue;
				}
				int poolId = slotIds[i];
				int saved = ((i < recipes.Length) ? recipes[i] : 0);
				if (saved < 0)
				{
					saved = 0;
				}
				int current = fs.assemblerPool[poolId].recipeId;
				lastSeenRecipe[i] = current;
				if (current > 0)
				{
					// 已重连的存活槽：配方与缓冲都是原版存档刚恢复的，保持不动。
					continue;
				}
				if (saved <= 0 || LDB.recipes.Select(saved) == null)
				{
					continue;
				}
				ApplyRecipeToPool(i, poolId, saved);
			}
			string allocErr;
			if (!TryRebuildAllocation(out allocErr, returnOrphansToPlayer: false) && !string.IsNullOrEmpty(allocErr))
			{
				Plugin.Log.LogWarning($"[alloc] 实体 {entityId} 读档恢复配方后重建分配失败：" + allocErr);
			}
		}

		/// <summary>H-H2：复制/粘贴整套配方。内部复用统一的模板预检与原子套用逻辑。</summary>
		public int ApplyRecipesExact(int[] recipes)
		{
			if (!TryApplyTemplateRecipes(recipes, skipInvalid: true, out int changed, out int skipped, out string failReason))
			{
				if (!string.IsNullOrEmpty(failReason))
				{
					Plugin.Log.LogWarning($"[copypaste] 目标配方集应用失败：{failReason}");
				}
				return 0;
			}
			if (skipped > 0)
			{
				Plugin.Log.LogDebug("[copypaste] 有 " + skipped + " 条配方不存在/类型不允许/尚未解锁，已跳过对应槽位");
			}
			return changed;
		}

		private bool EvaluateTemplateRecipes(
			int[] templateRecipes,
			bool skipInvalid,
			out int[] current,
			out int[] effectiveRecipes,
			out string[] slotIssues,
			out bool allocOk,
			out string allocReason,
			out int[] plannedFilters,
			out int plannedInputCount,
			out int plannedProductCount,
			out int requiredGrids,
			out int totalGrids,
			out int skippedCount,
			out int changedCount,
			out bool identical)
		{
			current = SnapshotRecipes();
			effectiveRecipes = new int[HubConst.SlotCount];
			slotIssues = new string[HubConst.SlotCount];
			allocOk = false;
			allocReason = "";
			plannedFilters = null;
			plannedInputCount = 0;
			plannedProductCount = 0;
			requiredGrids = 0;
			StorageComponent st = ((factory != null) ? EnsureStorage() : null);
			totalGrids = ((st != null && st.size > 0) ? st.size : HubConst.GridCount);
			skippedCount = 0;
			changedCount = 0;
			identical = true;

			if (templateRecipes == null)
			{
				allocReason = HubText.T("molecularHubTplBadCode");
				return false;
			}

			GameHistoryData history = GameMain.history;
			bool hasBlockingIssue = false;
			for (int i = 0; i < HubConst.SlotCount; i++)
			{
				int wanted = ((i < templateRecipes.Length) ? templateRecipes[i] : 0);
				if (wanted < 0)
				{
					wanted = 0;
				}
				if (wanted > 0)
				{
					RecipeProto proto = LDB.recipes.Select(wanted);
					if (proto == null || RecipeProto.recipeExecuteData == null || !RecipeProto.recipeExecuteData.ContainsKey(wanted))
					{
						slotIssues[i] = HubText.T("molecularHubTplIssueMissing");
					}
					else if (!HubConst.IsRecipeTypeAllowed(proto.Type))
					{
						slotIssues[i] = HubText.T("molecularHubTplIssueType");
					}
					else if (history != null && !history.RecipeUnlocked(wanted))
					{
						slotIssues[i] = HubText.T("molecularHubTplIssueLocked");
					}
				}
				if (!string.IsNullOrEmpty(slotIssues[i]))
				{
					if (skipInvalid)
					{
						skippedCount++;
						effectiveRecipes[i] = current[i];
					}
					else
					{
						hasBlockingIssue = true;
						effectiveRecipes[i] = wanted;
					}
				}
				else
				{
					effectiveRecipes[i] = wanted;
				}
				if (effectiveRecipes[i] != current[i])
				{
					changedCount++;
					identical = false;
				}
			}

			if (hasBlockingIssue)
			{
				allocOk = false;
				allocReason = BuildSlotIssueSummary(slotIssues);
				return false;
			}

			allocOk = TryPlanAllocation(effectiveRecipes, out plannedFilters, out allocReason, out plannedInputCount, out plannedProductCount);
			if (allocOk)
			{
				int reserved = Mathf.Min(HubConst.ReservedGrids, Mathf.Max(0, totalGrids - 1));
				requiredGrids = plannedInputCount + plannedProductCount + reserved;
			}
			return allocOk;
		}

		private static string BuildSlotIssueSummary(string[] slotIssues)
		{
			StringBuilder sb = new StringBuilder(96);
			for (int i = 0; i < slotIssues.Length; i++)
			{
				if (string.IsNullOrEmpty(slotIssues[i]))
				{
					continue;
				}
				if (sb.Length > 0)
				{
					sb.Append(" · ");
				}
				sb.Append('#').Append(i + 1).Append(' ').Append(slotIssues[i]);
			}
			return sb.ToString();
		}

		internal bool PreviewTemplateRecipes(
			int[] templateRecipes,
			bool skipInvalid,
			out int[] effectiveRecipes,
			out string[] slotIssues,
			out bool allocOk,
			out string allocReason,
			out int requiredGrids,
			out int totalGrids,
			out int skippedCount,
			out bool identical)
		{
			return EvaluateTemplateRecipes(
				templateRecipes,
				skipInvalid,
				out _,
				out effectiveRecipes,
				out slotIssues,
				out allocOk,
				out allocReason,
				out _,
				out _,
				out _,
				out requiredGrids,
				out totalGrids,
				out skippedCount,
				out _,
				out identical);
		}

		internal bool TryApplyTemplateRecipes(
			int[] templateRecipes,
			bool skipInvalid,
			out int changedCount,
			out int skippedCount,
			out string failReason)
		{
			changedCount = 0;
			skippedCount = 0;
			failReason = "";
			if (factory == null || factory.factorySystem == null)
			{
				failReason = HubText.T("molecularHubSlotNotReady");
				return false;
			}
			if (templateRecipes == null)
			{
				failReason = HubText.T("molecularHubTplBadCode");
				return false;
			}
			bool ok = EvaluateTemplateRecipes(
				templateRecipes,
				skipInvalid,
				out int[] current,
				out int[] targets,
				out string[] slotIssues,
				out bool allocOk,
				out string allocReason,
				out int[] filters,
				out int inputCount,
				out int productCount,
				out _,
				out _,
				out skippedCount,
				out changedCount,
				out _);
			if (!ok || !allocOk)
			{
				failReason = (!string.IsNullOrEmpty(allocReason) ? allocReason : BuildSlotIssueSummary(slotIssues));
				changedCount = 0;
				return false;
			}
			if (changedCount == 0)
			{
				return true;
			}
			Player mainPlayer = GameMain.mainPlayer;
			if (mainPlayer == null)
			{
				failReason = HubText.T("molecularHubSlotNotReady");
				changedCount = 0;
				return false;
			}
			if (!TryApplyAllocation(filters, out string applyErr, returnOrphansToPlayer: true))
			{
				failReason = applyErr;
				changedCount = 0;
				return false;
			}
			RecordAllocation(filters, inputCount, productCount, true, "");
			FactorySystem fs = factory.factorySystem;
			for (int i = 0; i < HubConst.SlotCount; i++)
			{
				if (targets[i] == current[i])
				{
					continue;
				}
				int poolId = slotIds[i];
				if (poolId <= 0 || poolId >= fs.assemblerPool.Length || fs.assemblerPool[poolId].id != poolId)
				{
					continue;
				}
				RefundSlotToStorageOrPlayer(fs, mainPlayer, poolId);
			}
			for (int i = 0; i < HubConst.SlotCount; i++)
			{
				if (targets[i] != current[i])
				{
					ApplyRecipeToPool(i, slotIds[i], targets[i]);
				}
			}
			return true;
		}


	}
}
