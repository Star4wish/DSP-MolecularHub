using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text;
using UnityEngine;
using UnityEngine.UI;

// 开发期探针：Release 构建不编译本文件。
#if DEBUG
namespace DSPMolecularHub
{
	internal static class DiagProbe
	{
		private const int MaxTracked = 4;

		private const int MaxInserters = 8;

		private const int MaxAnimLines = 400;

		private const int MaxInsLines = 240;

		private const int MaxNeedsLines = 120;

		private static readonly int[] trackEnt = new int[4];

		private static readonly long[] trackSig = new long[4];

		private static readonly int[] trackFrame = new int[4];

		private static readonly string[] trackText = new string[4];

		private static int trackN;

		private static int trackedHub = -1;

		private static readonly int[] insEnt = new int[8];

		private static readonly long[] insSig = new long[8];

		private static readonly int[] insFrame = new int[8];

		private static readonly string[] insText = new string[8];

		private static int insN;

		private static int prevNeedsRef;

		private static long prevNeedsHash;

		private static int needsFrame;

		private static bool needsInited;

		private static int animLogged;

		private static int insLogged;

		private static int needsLogged;

		private static bool statsLogged;

		private static int tickFrame = -1;

		private static int errorLogged;

		private static readonly StringBuilder sb = new StringBuilder(512);

		public static void Tick()
		{
			try
			{
				if ((!HotTune.ProbeAnim && !HotTune.ProbeIns && !HotTune.ProbeStats) || GameMain.localPlanet == null)
				{
					return;
				}
				PlanetFactory factory = GameMain.localPlanet.factory;
				if (factory == null || factory.factorySystem == null || factory.entityPool == null)
				{
					return;
				}
				int frameCount = Time.frameCount;
				if (frameCount == tickFrame)
				{
					return;
				}
				tickFrame = frameCount;
				HubComponent hubComponent = FindHub(factory);
				if (hubComponent != null && hubComponent.entityId > 0)
				{
					if (HotTune.ProbeStats && !statsLogged)
					{
						statsLogged = true;
						DumpStats(factory, hubComponent);
					}
					if (HotTune.ProbeAnim)
					{
						ProbeAnim(factory, hubComponent, frameCount);
					}
					if (HotTune.ProbeIns)
					{
						ProbeInserter(factory, hubComponent, frameCount);
					}
				}
			}
			catch (Exception ex)
			{
				if (errorLogged < 5)
				{
					errorLogged++;
					Plugin.Log.LogWarning("[probe] 采样失败：" + ex.Message);
				}
			}
		}

		private static HubComponent FindHub(PlanetFactory pf)
		{
			List<HubComponent> all = HubRegistry.All;
			if (all == null)
			{
				return null;
			}
			for (int i = 0; i < all.Count; i++)
			{
				HubComponent hubComponent = all[i];
				if (hubComponent != null && hubComponent.Factory == pf && hubComponent.entityId > 0)
				{
					return hubComponent;
				}
			}
			return null;
		}

		private static void ProbeAnim(PlanetFactory pf, HubComponent hub, int frame)
		{
			if (trackedHub != hub.entityId || trackN <= 0)
			{
				RebuildTracking(pf, hub);
			}
			if (trackN <= 0)
			{
				return;
			}
			for (int i = 0; i < trackN; i++)
			{
				int num = trackEnt[i];
				if (num <= 0 || num >= pf.entityCursor)
				{
					continue;
				}
				long num2 = EntSig(pf, num);
				if (num2 != trackSig[i] || trackFrame[i] == 0)
				{
					int value = ((trackFrame[i] > 0) ? (frame - trackFrame[i]) : 0);
					trackSig[i] = num2;
					trackFrame[i] = frame;
					trackText[i] = EntText(pf, num);
					if (animLogged < 400)
					{
						animLogged++;
						sb.Length = 0;
						sb.Append("[probe-anim] +").Append(value).Append("f ")
							.Append(trackText[i]);
						Plugin.Log.LogDebug(sb.ToString());
					}
				}
			}
		}

		private static void RebuildTracking(PlanetFactory pf, HubComponent hub)
		{
			trackedHub = hub.entityId;
			trackN = 0;
			for (int i = 0; i < 4; i++)
			{
				trackEnt[i] = 0;
				trackSig[i] = 0L;
				trackFrame[i] = 0;
				trackText[i] = null;
			}
			trackEnt[trackN++] = hub.entityId;
			Vector3 pos = pf.entityPool[hub.entityId].pos;
			float num = float.MaxValue;
			float num2 = float.MaxValue;
			float num3 = float.MaxValue;
			int num4 = 0;
			int num5 = 0;
			int num6 = 0;
			int num7 = Mathf.Min(pf.entityCursor, pf.entityPool.Length);
			for (int j = 1; j < num7; j++)
			{
				if (trackN >= 4)
				{
					break;
				}
				if (j == hub.entityId)
				{
					continue;
				}
				EntityData entityData = pf.entityPool[j];
				if (entityData.id <= 0 || entityData.protoId <= 0)
				{
					continue;
				}
				float num8 = entityData.pos.x - pos.x;
				float num9 = entityData.pos.y - pos.y;
				float num10 = entityData.pos.z - pos.z;
				float num11 = num8 * num8 + num9 * num9 + num10 * num10;
				if (!(num11 > 900f))
				{
					if (num11 < num)
					{
						num3 = num2;
						num6 = num5;
						num2 = num;
						num5 = num4;
						num = num11;
						num4 = j;
					}
					else if (num11 < num2)
					{
						num3 = num2;
						num6 = num5;
						num2 = num11;
						num5 = j;
					}
					else if (num11 < num3)
					{
						num3 = num11;
						num6 = j;
					}
				}
			}
			if (num4 > 0)
			{
				trackEnt[trackN++] = num4;
			}
			if (num5 > 0)
			{
				trackEnt[trackN++] = num5;
			}
			if (num6 > 0)
			{
				trackEnt[trackN++] = num6;
			}
		}

		private static int F2I(float f)
		{
			return BitConverter.ToInt32(BitConverter.GetBytes(f), 0);
		}

		private static long H(long h, long v)
		{
			return h * 31 + v;
		}

		private static long EntSig(PlanetFactory pf, int eid)
		{
			SignData signData = pf.entitySignPool[eid];
			AnimData animData = pf.entityAnimPool[eid];
			long h = 17L;
			h = H(h, signData.signType);
			h = H(h, signData.iconType);
			h = H(h, signData.iconId0);
			h = H(h, F2I(signData.count0));
			h = H(h, animData.state);
			h = H(h, F2I(animData.power * 100f));
			EntityData entityData = pf.entityPool[eid];
			if (entityData.assemblerId > 0 && entityData.assemblerId < pf.factorySystem.assemblerPool.Length)
			{
				AssemblerComponent assemblerComponent = pf.factorySystem.assemblerPool[entityData.assemblerId];
				h = H(h, assemblerComponent.recipeId);
				h = H(h, assemblerComponent.replicating ? 1 : 0);
			}
			if (entityData.inserterId > 0 && pf.factorySystem.inserterPool != null && entityData.inserterId < pf.factorySystem.inserterPool.Length)
			{
				InserterComponent inserterComponent = pf.factorySystem.inserterPool[entityData.inserterId];
				h = H(h, (int)inserterComponent.stage);
				h = H(h, inserterComponent.itemId);
				h = H(h, inserterComponent.pickTarget);
				h = H(h, inserterComponent.insertTarget);
				h = H(h, inserterComponent.careNeeds ? 1 : 0);
				h = H(h, inserterComponent.filter);
			}
			if (entityData.powerConId > 0 && pf.powerSystem != null && pf.powerSystem.consumerPool != null && entityData.powerConId < pf.powerSystem.consumerPool.Length)
			{
				PowerConsumerComponent powerConsumerComponent = pf.powerSystem.consumerPool[entityData.powerConId];
				h = H(h, powerConsumerComponent.requiredEnergy);
				h = H(h, powerConsumerComponent.networkId);
			}
			return h;
		}

		private static string EntText(PlanetFactory pf, int eid)
		{
			EntityData entityData = pf.entityPool[eid];
			SignData signData = pf.entitySignPool[eid];
			AnimData animData = pf.entityAnimPool[eid];
			sb.Length = 0;
			sb.Append("e=").Append(eid).Append(" proto=")
				.Append(entityData.protoId);
			sb.Append(" sign=").Append(signData.signType).Append('/')
				.Append(signData.iconType)
				.Append('/')
				.Append(signData.iconId0);
			sb.Append("/c").Append(signData.count0.ToString("0"));
			sb.Append(" anim[st=").Append(animData.state).Append(" p=")
				.Append(animData.power.ToString("0.00"))
				.Append(" t=")
				.Append(animData.time.ToString("0.00"))
				.Append(" pre=")
				.Append(animData.prepare_length.ToString("0.0"))
				.Append(" wl=")
				.Append(animData.working_length.ToString("0.0"))
				.Append(']');
			if (entityData.assemblerId > 0 && entityData.assemblerId < pf.factorySystem.assemblerPool.Length)
			{
				AssemblerComponent assemblerComponent = pf.factorySystem.assemblerPool[entityData.assemblerId];
				sb.Append(" asm[pool=").Append(entityData.assemblerId).Append(" r=")
					.Append(assemblerComponent.recipeId)
					.Append(assemblerComponent.replicating ? " WORK" : " idle")
					.Append(" t=")
					.Append(assemblerComponent.time)
					.Append(']');
			}
			if (entityData.inserterId > 0 && pf.factorySystem.inserterPool != null && entityData.inserterId < pf.factorySystem.inserterPool.Length)
			{
				InserterComponent inserterComponent = pf.factorySystem.inserterPool[entityData.inserterId];
				sb.Append(" ins[pool=").Append(entityData.inserterId).Append(" st=")
					.Append((int)inserterComponent.stage)
					.Append(" item=")
					.Append(inserterComponent.itemId)
					.Append(" pick=")
					.Append(inserterComponent.pickTarget)
					.Append(" put=")
					.Append(inserterComponent.insertTarget)
					.Append(" care=")
					.Append(inserterComponent.careNeeds ? 1 : 0)
					.Append(" filter=")
					.Append(inserterComponent.filter)
					.Append(']');
			}
			if (entityData.powerConId > 0 && pf.powerSystem != null && pf.powerSystem.consumerPool != null && entityData.powerConId < pf.powerSystem.consumerPool.Length)
			{
				PowerConsumerComponent powerConsumerComponent = pf.powerSystem.consumerPool[entityData.powerConId];
				sb.Append(" pc[req=").Append(powerConsumerComponent.requiredEnergy).Append(" work=")
					.Append(powerConsumerComponent.workEnergyPerTick)
					.Append(" idle=")
					.Append(powerConsumerComponent.idleEnergyPerTick)
					.Append(" net=")
					.Append(powerConsumerComponent.networkId);
				int networkId = powerConsumerComponent.networkId;
				if (pf.powerSystem.netPool != null && networkId >= 0 && networkId < pf.powerSystem.netPool.Length && pf.powerSystem.netPool[networkId] != null)
				{
					PowerNetwork powerNetwork = pf.powerSystem.netPool[networkId];
					sb.Append(" ratio=").Append(powerNetwork.consumerRatio.ToString("0.000")).Append(" reqE=")
						.Append(powerNetwork.energyRequired)
						.Append(" servedE=")
						.Append(powerNetwork.energyServed);
				}
				if (pf.powerSystem.networkServes != null && networkId >= 0 && networkId < pf.powerSystem.networkServes.Length)
				{
					sb.Append(" serves=").Append(pf.powerSystem.networkServes[networkId].ToString("0.00"));
				}
				sb.Append(']');
			}
			return sb.ToString();
		}

		private static void ProbeInserter(PlanetFactory pf, HubComponent hub, int frame)
		{
			FactorySystem factorySystem = pf.factorySystem;
			if (factorySystem.inserterPool == null)
			{
				return;
			}
			int entityId = hub.entityId;
			int num = 0;
			int num2 = Mathf.Min(factorySystem.inserterCursor, factorySystem.inserterPool.Length);
			for (int i = 1; i < num2; i++)
			{
				if (num >= 8)
				{
					break;
				}
				InserterComponent inserterComponent = factorySystem.inserterPool[i];
				if (inserterComponent.id == i && inserterComponent.insertTarget == entityId)
				{
					insEnt[num] = i;
					num++;
				}
			}
			if (num != insN)
			{
				insN = num;
				for (int j = 0; j < 8; j++)
				{
					if (j >= insN)
					{
						insSig[j] = 0L;
						insFrame[j] = 0;
						insText[j] = null;
					}
				}
			}
			for (int k = 0; k < insN; k++)
			{
				int num3 = insEnt[k];
				if (num3 <= 0 || num3 >= factorySystem.inserterCursor)
				{
					continue;
				}
				InserterComponent ins = factorySystem.inserterPool[num3];
				long num4 = InsSig(pf, ins);
				if (num4 != insSig[k] || insFrame[k] == 0)
				{
					int value = ((insFrame[k] > 0) ? (frame - insFrame[k]) : 0);
					insSig[k] = num4;
					insFrame[k] = frame;
					insText[k] = InsText(pf, num3, ins);
					if (insLogged < 240)
					{
						insLogged++;
						sb.Length = 0;
						sb.Append("[probe-ins] +").Append(value).Append("f ")
							.Append(insText[k]);
						Plugin.Log.LogDebug(sb.ToString());
					}
				}
			}
			if (pf.entityNeeds == null || entityId <= 0 || entityId >= pf.entityNeeds.Length)
			{
				return;
			}
			int[] array = pf.entityNeeds[entityId];
			int interfacePoolId = hub.InterfacePoolId;
			int[] array2 = ((interfacePoolId > 0 && interfacePoolId < factorySystem.assemblerPool.Length) ? factorySystem.assemblerPool[interfacePoolId].needs : null);
			int num5 = ((array != null) ? RuntimeHelpers.GetHashCode(array) : 0);
			long num6 = 0L;
			if (array != null)
			{
				for (int l = 0; l < array.Length && l < 6; l++)
				{
					num6 = H(num6, array[l]);
				}
			}
			if (needsInited && num5 == prevNeedsRef && num6 == prevNeedsHash)
			{
				return;
			}
			int value2 = (needsInited ? (frame - needsFrame) : 0);
			needsInited = true;
			prevNeedsRef = num5;
			prevNeedsHash = num6;
			needsFrame = frame;
			if (needsLogged >= 120)
			{
				return;
			}
			needsLogged++;
			sb.Length = 0;
			sb.Append("[probe-needs] +").Append(value2).Append("f ref=")
				.Append(num5.ToString("x8"))
				.Append(" sameAsIface=")
				.Append(array == array2)
				.Append(" len=")
				.Append(array?.Length ?? (-1))
				.Append(" val=[");
			if (array != null)
			{
				for (int m = 0; m < array.Length && m < 6; m++)
				{
					if (m > 0)
					{
						sb.Append(',');
					}
					sb.Append(array[m]);
				}
			}
			sb.Append("] ifacePool=").Append(interfacePoolId);
			Plugin.Log.LogDebug(sb.ToString());
		}

		private static long InsSig(PlanetFactory pf, InserterComponent ins)
		{
			long h = 17L;
			h = H(h, ins.entityId);
			h = H(h, ins.careNeeds ? 1 : 0);
			h = H(h, ins.filter);
			h = H(h, ins.pickTarget);
			h = H(h, ins.insertTarget);
			if (ins.entityId > 0 && ins.entityId < pf.entitySignPool.Length)
			{
				SignData signData = pf.entitySignPool[ins.entityId];
				h = H(h, signData.signType);
				h = H(h, signData.iconType);
				h = H(h, signData.iconId0);
			}
			return h;
		}

		private static string InsText(PlanetFactory pf, int poolId, InserterComponent ins)
		{
			sb.Length = 0;
			sb.Append("pool=").Append(poolId).Append(" ent=")
				.Append(ins.entityId)
				.Append(" care=")
				.Append(ins.careNeeds ? 1 : 0)
				.Append(" filter=")
				.Append(ins.filter)
				.Append(" item=")
				.Append(ins.itemId)
				.Append(" stage=")
				.Append((int)ins.stage)
				.Append(" pick=")
				.Append(ins.pickTarget)
				.Append(" put=")
				.Append(ins.insertTarget)
				.Append(" typed=")
				.Append(ins.insertTargetTypedId.ToString("x8"));
			if (ins.entityId > 0 && ins.entityId < pf.entitySignPool.Length)
			{
				SignData signData = pf.entitySignPool[ins.entityId];
				sb.Append(" sign=").Append(signData.signType).Append('/')
					.Append(signData.iconType)
					.Append('/')
					.Append(signData.iconId0);
			}
			return sb.ToString();
		}

		private static void DumpPools(PlanetFactory pf, HubComponent hub)
		{
			FactorySystem factorySystem = pf.factorySystem;
			int entityId = hub.entityId;
			sb.Length = 0;
			sb.Append("[probe-slots] hub=").Append(entityId).Append(" iface=")
				.Append(hub.InterfacePoolId)
				.Append(" slots:");
			for (int i = 0; i < 8; i++)
			{
				int slotPoolId = hub.GetSlotPoolId(i);
				if (slotPoolId > 0 && slotPoolId < factorySystem.assemblerPool.Length)
				{
					AssemblerComponent assemblerComponent = factorySystem.assemblerPool[slotPoolId];
					int value = ((assemblerComponent.entityId > 0 && assemblerComponent.entityId < pf.entityPool.Length) ? pf.entityPool[assemblerComponent.entityId].protoId : (-1));
					sb.Append(" [").Append(i).Append("]池")
						.Append(slotPoolId)
						.Append(":e")
						.Append(assemblerComponent.entityId)
						.Append(":p")
						.Append(value)
						.Append(":r")
						.Append(assemblerComponent.recipeId);
				}
			}
			Plugin.Log.LogDebug(sb.ToString());
			DumpPool("assembler", factorySystem, "assemblerPool", "assemblerCursor", pf, entityId);
			DumpPool("lab", factorySystem, "labPool", "labCursor", pf, entityId);
			DumpPool("miner", factorySystem, "minerPool", "minerCursor", pf, entityId);
			DumpPool("ejector", factorySystem, "ejectorPool", "ejectorCursor", pf, entityId);
			DumpPool("silo", factorySystem, "siloPool", "siloCursor", pf, entityId);
			DumpPool("fractionator", factorySystem, "fractionatorPool", "fractionatorCursor", pf, entityId);
			if (pf.powerSystem != null)
			{
				DumpPool("gen", pf.powerSystem, "genPool", "genCursor", pf, entityId);
			}
			DumpEntity(pf, entityId);
			DumpOwners(pf, entityId);
			if (factorySystem.inserterPool == null)
			{
				return;
			}
			int num = Mathf.Min(factorySystem.inserterCursor, factorySystem.inserterPool.Length);
			int num2 = 0;
			for (int j = 1; j < num; j++)
			{
				if (num2 >= 8)
				{
					break;
				}
				InserterComponent inserterComponent = factorySystem.inserterPool[j];
				if (inserterComponent.id == j && inserterComponent.insertTarget == entityId)
				{
					num2++;
					DumpEntity(pf, inserterComponent.entityId);
					DumpOwners(pf, inserterComponent.entityId);
				}
			}
		}

		private static void DumpPool(string tag, object holder, string poolField, string cursorField, PlanetFactory pf, int hubEntity)
		{
			if (holder == null)
			{
				return;
			}
			try
			{
				Type type = holder.GetType();
				FieldInfo field = type.GetField(poolField, BindingFlags.Instance | BindingFlags.Public);
				if (field == null)
				{
					Plugin.Log.LogWarning("[probe-pool] 找不到字段 " + poolField);
				}
				else
				{
					if (!(field.GetValue(holder) is Array { Length: var num } array))
					{
						return;
					}
					FieldInfo field2 = type.GetField(cursorField, BindingFlags.Instance | BindingFlags.Public);
					if (field2 != null && field2.FieldType == typeof(int))
					{
						int num2 = (int)field2.GetValue(holder);
						if (num2 > 0)
						{
							num = num2;
						}
					}
					int num3 = Mathf.Min(num, array.Length);
					sb.Length = 0;
					sb.Append("[probe-pool] ").Append(tag).Append(" cursor=")
						.Append(num)
						.Append(':');
					int num4 = 0;
					for (int i = 1; i < num3; i++)
					{
						if (num4 >= 120)
						{
							break;
						}
						object value = array.GetValue(i);
						if (value == null)
						{
							continue;
						}
						Type type2 = value.GetType();
						FieldInfo field3 = type2.GetField("id");
						FieldInfo field4 = type2.GetField("entityId");
						FieldInfo field5 = type2.GetField("recipeId");
						if (((field3 != null) ? ((int)field3.GetValue(value)) : (-1)) == i)
						{
							int num5 = ((field4 != null) ? ((int)field4.GetValue(value)) : (-1));
							int value2 = ((num5 > 0 && num5 < pf.entityPool.Length && pf.entityPool[num5].id > 0) ? pf.entityPool[num5].protoId : (-1));
							sb.Append(" i").Append(i).Append(":e")
								.Append(num5)
								.Append(":p")
								.Append(value2);
							if (field5 != null)
							{
								sb.Append(":r").Append((int)field5.GetValue(value));
							}
							if (num5 == hubEntity)
							{
								sb.Append("<<HUB");
							}
							num4++;
						}
					}
					if (num4 == 0)
					{
						sb.Append(" (空)");
					}
					Plugin.Log.LogDebug(sb.ToString());
				}
			}
			catch (Exception ex)
			{
				Plugin.Log.LogWarning("[probe-pool] " + tag + " dump 失败：" + ex.Message);
			}
		}

		private static void DumpEntity(PlanetFactory pf, int eid)
		{
			try
			{
				if (eid <= 0 || eid >= pf.entityPool.Length)
				{
					return;
				}
				EntityData entityData = pf.entityPool[eid];
				if (entityData.id <= 0)
				{
					return;
				}
				sb.Length = 0;
				sb.Append("[probe-entity] e=").Append(eid).Append(" proto=")
					.Append(entityData.protoId)
					.Append(" model=")
					.Append(entityData.modelIndex)
					.Append(" fields:");
				FieldInfo[] fields = typeof(EntityData).GetFields(BindingFlags.Instance | BindingFlags.Public);
				foreach (FieldInfo fieldInfo in fields)
				{
					if (!(fieldInfo.FieldType != typeof(int)))
					{
						int num = (int)fieldInfo.GetValue(entityData);
						if (num != 0)
						{
							sb.Append(' ').Append(fieldInfo.Name).Append('=')
								.Append(num);
						}
					}
				}
				Plugin.Log.LogDebug(sb.ToString());
			}
			catch (Exception ex)
			{
				Plugin.Log.LogWarning("[probe-entity] dump 失败：" + ex.Message);
			}
		}

		private static void DumpOwners(PlanetFactory pf, int eid)
		{
			try
			{
				FactorySystem factorySystem = pf.factorySystem;
				sb.Length = 0;
				sb.Append("[probe-owners] e=").Append(eid);
				if (eid > 0 && eid < pf.entityPool.Length)
				{
					sb.Append(" proto=").Append(pf.entityPool[eid].protoId);
				}
				sb.Append(" owners:");
				string[] array = new string[6] { "asm", "lab", "miner", "ejector", "silo", "gen" };
				foreach (string text in array)
				{
					string name = text switch
					{
						"silo" => "siloPool", 
						"ejector" => "ejectorPool", 
						"miner" => "minerPool", 
						"lab" => "labPool", 
						"asm" => "assemblerPool", 
						_ => "genPool", 
					};
					object obj = ((text == "gen" && pf.powerSystem != null) ? ((object)pf.powerSystem) : ((object)factorySystem));
					FieldInfo field = obj.GetType().GetField(name, BindingFlags.Instance | BindingFlags.Public);
					if (field == null || !(field.GetValue(obj) is Array array2))
					{
						continue;
					}
					for (int j = 1; j < array2.Length; j++)
					{
						object value = array2.GetValue(j);
						if (value != null)
						{
							Type type = value.GetType();
							FieldInfo field2 = type.GetField("id");
							FieldInfo field3 = type.GetField("entityId");
							if (!(field2 == null) && !(field3 == null) && (int)field2.GetValue(value) == j && (int)field3.GetValue(value) == eid)
							{
								FieldInfo field4 = type.GetField("recipeId");
								sb.Append(' ').Append(text).Append(j)
									.Append(":r")
									.Append((field4 != null) ? ((int)field4.GetValue(value)) : (-1));
							}
						}
					}
				}
				Plugin.Log.LogDebug(sb.ToString());
			}
			catch (Exception ex)
			{
				Plugin.Log.LogWarning("[probe-owners] dump 失败：" + ex.Message);
			}
		}

		private static void DumpStats(PlanetFactory pf, HubComponent hub)
		{
			try
			{
				FactorySystem factorySystem = pf.factorySystem;
				int entityId = hub.entityId;
				DumpPools(pf, hub);
				sb.Length = 0;
				sb.Append("[probe-stats] hub=").Append(entityId).Append(" iface=")
					.Append(hub.InterfacePoolId)
					.Append(" cursor=")
					.Append(factorySystem.assemblerCursor)
					.Append(" slots=[");
				for (int i = 0; i < 8; i++)
				{
					if (i > 0)
					{
						sb.Append(',');
					}
					sb.Append(hub.GetSlotPoolId(i));
				}
				sb.Append("] sameEntity=[");
				int num = Mathf.Min(factorySystem.assemblerCursor, factorySystem.assemblerPool.Length);
				for (int j = 1; j < num; j++)
				{
					AssemblerComponent assemblerComponent = factorySystem.assemblerPool[j];
					if (assemblerComponent.id == j && assemblerComponent.entityId == entityId)
					{
						sb.Append(j).Append(":r").Append(assemblerComponent.recipeId)
							.Append(assemblerComponent.replicating ? ":W" : ":I")
							.Append(":cc")
							.Append(assemblerComponent.cycleCount)
							.Append(":pc")
							.Append(assemblerComponent.pcId)
							.Append(":n")
							.Append((assemblerComponent.needs == null) ? (-1) : assemblerComponent.needs.Length)
							.Append(":s")
							.Append((assemblerComponent.served == null) ? (-1) : assemblerComponent.served.Length)
							.Append(' ');
					}
				}
				sb.Append(']');
				Plugin.Log.LogDebug(sb.ToString());
				int powerConId = pf.entityPool[entityId].powerConId;
				if (powerConId > 0 && pf.powerSystem != null && powerConId < pf.powerSystem.consumerPool.Length)
				{
					PowerConsumerComponent powerConsumerComponent = pf.powerSystem.consumerPool[powerConId];
					sb.Length = 0;
					sb.Append("[probe-stats] power pc=").Append(powerConId).Append(" entity=")
						.Append(powerConsumerComponent.entityId)
						.Append(" net=")
						.Append(powerConsumerComponent.networkId)
						.Append(" req=")
						.Append(powerConsumerComponent.requiredEnergy)
						.Append(" work=")
						.Append(powerConsumerComponent.workEnergyPerTick)
						.Append(" idle=")
						.Append(powerConsumerComponent.idleEnergyPerTick);
					int networkId = powerConsumerComponent.networkId;
					if (pf.powerSystem.netPool != null && networkId >= 0 && networkId < pf.powerSystem.netPool.Length && pf.powerSystem.netPool[networkId] != null)
					{
						PowerNetwork powerNetwork = pf.powerSystem.netPool[networkId];
						sb.Append(" ratio=").Append(powerNetwork.consumerRatio.ToString("0.000000")).Append(" genRatio=")
							.Append(powerNetwork.generaterRatio.ToString("0.000000"))
							.Append(" reqE=")
							.Append(powerNetwork.energyRequired)
							.Append(" servedE=")
							.Append(powerNetwork.energyServed)
							.Append(" capE=")
							.Append(powerNetwork.energyCapacity)
							.Append(" consumers=")
							.Append((powerNetwork.consumers != null) ? powerNetwork.consumers.Count : (-1));
					}
					Plugin.Log.LogDebug(sb.ToString());
				}
				if (GameMain.statistics == null || GameMain.statistics.production == null || GameMain.statistics.production.factoryStatPool == null || pf.index < 0 || pf.index >= GameMain.statistics.production.factoryStatPool.Length)
				{
					return;
				}
				FactoryProductionStat factoryProductionStat = GameMain.statistics.production.factoryStatPool[pf.index];
				if (factoryProductionStat == null)
				{
					return;
				}
				sb.Length = 0;
				sb.Append("[probe-stats] stat fields: ");
				FieldInfo[] fields = typeof(FactoryProductionStat).GetFields(BindingFlags.Instance | BindingFlags.Public);
				for (int k = 0; k < fields.Length; k++)
				{
					object obj = null;
					try
					{
						obj = fields[k].GetValue(factoryProductionStat);
					}
					catch
					{
					}
					Array array = obj as Array;
					StringBuilder stringBuilder = sb.Append(fields[k].Name).Append('=');
					string value;
					if (array != null)
					{
						value = "arr" + array.Length;
					}
					else
					{
						value = ((obj == null) ? "null" : obj.ToString());
					}
					stringBuilder.Append(value).Append(' ');
				}
				Plugin.Log.LogDebug(sb.ToString());
				sb.Length = 0;
				sb.Append("[probe-stats] stat reg: productCursor=").Append(factoryProductionStat.productCursor);
				int[] array2 = new int[8] { 1101, 1102, 1104, 1201, 1202, 1203, 1204, 1301 };
				foreach (int num2 in array2)
				{
					int value2 = ((factoryProductionStat.productRegister != null && num2 < factoryProductionStat.productRegister.Length) ? factoryProductionStat.productRegister[num2] : (-1));
					int value3 = ((factoryProductionStat.consumeRegister != null && num2 < factoryProductionStat.consumeRegister.Length) ? factoryProductionStat.consumeRegister[num2] : (-1));
					sb.Append(' ').Append(num2).Append(":p")
						.Append(value2)
						.Append("/c")
						.Append(value3);
				}
				Plugin.Log.LogDebug(sb.ToString());
				sb.Length = 0;
				sb.Append("[probe-stats] productPool:");
				int num3 = 0;
				if (factoryProductionStat.productPool != null)
				{
					for (int m = 1; m < factoryProductionStat.productCursor && m < factoryProductionStat.productPool.Length; m++)
					{
						if (num3 >= 24)
						{
							break;
						}
						ProductStat productStat = factoryProductionStat.productPool[m];
						if (productStat != null && productStat.itemId > 0 && (productStat.productionCount != 0 || productStat.consumptionCount != 0 || !(productStat.refProductSpeed <= 0f) || !(productStat.refConsumeSpeed <= 0f)))
						{
							sb.Append(" [i").Append(productStat.itemId).Append(" prod")
								.Append(productStat.productionCount)
								.Append("/cons")
								.Append(productStat.consumptionCount)
								.Append("/refP")
								.Append(productStat.refProductSpeed.ToString("0.0"))
								.Append("/refC")
								.Append(productStat.refConsumeSpeed.ToString("0.0"))
								.Append("/sto")
								.Append(productStat.storageCount)
								.Append(']');
							num3++;
						}
					}
				}
				sb.Append(" nonzero=").Append(num3);
				Plugin.Log.LogDebug(sb.ToString());
			}
			catch (Exception ex)
			{
				if (errorLogged < 5)
				{
					errorLogged++;
					Plugin.Log.LogWarning("[probe-stats] dump 失败：" + ex.Message);
				}
			}
		}
	}
}
#endif
