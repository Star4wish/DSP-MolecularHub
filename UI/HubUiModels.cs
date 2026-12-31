using UnityEngine;

namespace DSPMolecularHub
{
	internal enum HubSlotStatus
	{
		Empty = 0,
		NoPower = 1,
		OutputFull = 2,
		Running = 3,
		MissingInput = 4
	}

	internal struct HubSlotUiSnapshot
	{
		public int Index;                // 0..7 物理槽号
		public int RecipeId;             // 0 = 空槽
		public ERecipeType RecipeType;
		public HubSlotStatus Status;
		public bool Ready;               // assemblerPool 组件有效且 id 匹配
		public bool Productive;          // recipeExecuteData.productive
		public bool ForceAccMode;        // false=额外产出, true=生产加速
		public bool Replicating;         // slot.replicating（当前批次正在生产）
		public int Time;
		public int TimeSpend;
		public int ExtraTime;
		public int ExtraTimeSpend;
		public int Speed;
		public int SpeedOverride;        // slot.speedOverride（当前周期实际速度）
		public int ExtraSpeed;           // slot.extraSpeed（额外产出进度速度）
		public int ProductCount0;        // 配方产物 0 的单批数量；缺失时 1
		public float PowerRatio;         // 枢纽 powerConId 对应电网 consumerRatio；0=不可用/断电
		public float Progress01;         // Clamp01(time / timeSpend)
		public float ExtraProgress01;    // extraTimeSpend > 0 ? Clamp01(extraTime / extraTimeSpend) : 0
		public int FeedLevel;            // SlotInputLevel；无有效输入时 -1
		public int LastOutputLevel;      // 运行时最近入库批次等级；未产 -1
		public int InputCount;           // requires.Length
		public int MissingInputCount;    // served[i] < requireCounts[i] 的项数
		public bool HasBuffer;           // served/incServed/produced 任一 > 0
	}

	/// <summary>
	/// 槽位理论产能（件/分钟），直接由快照字段推导，不再做墙钟采样。
	/// 与原版 UIAssemblerWindow 语义对齐：speedOverride 优先、speed 兜底、默认 10000（1×），
	/// 周期 = timeSpend / (600000 × 有效倍速)，速度模式下按 accTableMilli 加成，
	/// 额外产出模式下按 (1 + extraSpeed/extraTimeSpend × 周期速度) 追加副产物。
	/// </summary>
	internal static class HubSlotRateMath
	{
		public static float EffectiveSpeed(HubSlotUiSnapshot snap)
		{
			int raw = ((snap.SpeedOverride > 0) ? snap.SpeedOverride : ((snap.Speed > 0) ? snap.Speed : 10000));
			return Mathf.Max(0.01f, raw / 10000f);
		}

		public static float CycleSeconds(HubSlotUiSnapshot snap)
		{
			if (snap.TimeSpend <= 0)
			{
				return 0f;
			}
			return (float)snap.TimeSpend / (600000f * EffectiveSpeed(snap));
		}

		public static float ItemsPerMin(HubSlotUiSnapshot snap)
		{
			bool running = snap.Status == HubSlotStatus.Running || snap.Replicating;
			if (!running)
			{
				return 0f;
			}
			if (snap.Status == HubSlotStatus.NoPower || snap.Status == HubSlotStatus.OutputFull || snap.Status == HubSlotStatus.MissingInput || snap.Status == HubSlotStatus.Empty)
			{
				return 0f;
			}
			float cycleSec = CycleSeconds(snap);
			if (cycleSec <= 0f)
			{
				return 0f;
			}
			float pRatio = Mathf.Clamp01(snap.PowerRatio);
			if (snap.Status == HubSlotStatus.Running && pRatio <= 0f)
			{
				// Running 已由 IsHubPowered 确认有电；这里 <= 0 只可能是当帧读不到电网池。
				pRatio = 1f;
			}
			if (pRatio <= 0f)
			{
				return 0f;
			}
			int speedRaw = ((snap.SpeedOverride > 0) ? snap.SpeedOverride : snap.Speed);
			float ratePerMin = (60f / cycleSec) * Mathf.Max(1, snap.ProductCount0) * pRatio;
			if (snap.Productive && !snap.ForceAccMode && snap.ExtraTimeSpend > 0 && snap.ExtraSpeed > 0)
			{
				ratePerMin *= 1f + ((float)snap.ExtraSpeed / snap.ExtraTimeSpend) * ((float)snap.TimeSpend / Mathf.Max(1, speedRaw));
			}
			return ratePerMin;
		}
	}

	internal struct HubInventoryInputRow
	{
		public int ItemId;
		public int Stock;
		public int ConsumerMask;         // bit 0..7 = 槽 #1..#8
		public int ProducerMask;         // bit 0..7 = 槽 #1..#8
		public bool IsInternal;          // ProducerMask != 0
		public bool IsMissing;           // 任一消费槽 served < need
	}

	internal struct HubInventoryProductRow
	{
		public int ItemId;
		public int Stock;                // 仓内库存
		public int BackedUpCount;        // 各槽 produced 之和
		public int ProducerMask;         // bit 0..7 = 槽 #1..#8
		public int ConsumerMask;         // bit 0..7 = 槽 #1..#8
		public bool IsChainFeed;         // ConsumerMask != 0
	}
}
