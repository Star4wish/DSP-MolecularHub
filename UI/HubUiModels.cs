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
		public int Time;
		public int TimeSpend;
		public int ExtraTime;
		public int ExtraTimeSpend;
		public int Speed;
		public int CycleCount;
		public float Progress01;         // Clamp01(time / timeSpend)
		public float ExtraProgress01;    // extraTimeSpend > 0 ? Clamp01(extraTime / extraTimeSpend) : 0
		public int FeedLevel;            // SlotInputLevel；无有效输入时 -1
		public int LastOutputLevel;      // 运行时最近入库批次等级；未产 -1
		public int InputCount;           // requires.Length
		public int MissingInputCount;    // served[i] < requireCounts[i] 的项数
		public bool HasBuffer;           // served/incServed/produced 任一 > 0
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
