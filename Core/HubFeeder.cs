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

		// 0.2.1（与 DSPQualitySystem 共存）：喂入流等级快照（每槽 × 每输入），
		// 供产物继承增产点数用。-1 = 该输入本会话尚未喂入过。
		// 不依赖 incServed/served 历史比值：镜像查看/手动收料等历史路径会留下孤儿点数，
		// 用历史比值会把产物等级算虚高（用户实测"稳定 5 点"）。
		private readonly int[][] slotFeedLevels = new int[8][];

		// 0.2.2：快照随存档保存（8 槽 × 8 输入扁平数组；原版单个配方最多 6 种输入，8 足够留余量）。
		private const int MaxInputsPerSlot = 8;

		// 0.2.1：QS 的产物升品 roll（R-2 建筑品质）。反射调用，QS 未安装/反射失败时回退为无升品。
		private static System.Reflection.MethodInfo qsRollCycleQuality;



		private static int qsUpgradeLogs;

		// 0.2.1：QS 建筑品质加速（P3 等价）。QS 的加速是改 AssemblerComponent.InternalUpdate 的 power 参数，
		// 按 __instance.entityId 查品质；本 MOD 的槽位是 entityId=0 的游离组件，QS 必然跳过 → 必须自己实现。
		private static bool qsSpeedLookupDone;
		private static System.Reflection.MethodInfo qsGetBuildingInc;
		private static System.Reflection.MethodInfo qsSpeedFactorFor;
		private static System.Reflection.MethodInfo qsSpeedBonusFrom;
		private static System.Reflection.PropertyInfo qsValueProp;
		private static object qsSpeedBonusSwitch;
		private static object qsSpeedMode;
		private static object qsSpeedPerPoint;
		private static object qsSpeedMaxBonus;
		private static int qsSpeedLogs;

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
				Plugin.Log.LogDebug($"[P1] 仓库驱动 tick：实体 {entityId}，size={st.size}，本 tick 入库 {num}");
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
				// 0.2.1：记录本 tick 喂入物品的实际平均点数（喂入流等级，免疫历史孤儿点数）。
				int num4 = ((inc + (num3 >> 1)) / num3);
				int num5 = MaxIncLevel();
				if (num4 > num5)
				{
					num4 = num5;
				}
				if (num4 < 0)
				{
					num4 = 0;
				}
				if (slotFeedLevels[index] == null)
				{
					int[] array2 = new int[8];
					for (int k = 0; k < 8; k++)
					{
						array2[k] = -1;
					}
					slotFeedLevels[index] = array2;
				}
				if (i < slotFeedLevels[index].Length)
				{
					slotFeedLevels[index][i] = num4;
				}
				flag = true;
			}
			if (flag)
			{
				WriteSlot(factory.factorySystem, index, ref slot);
			}
		}

		/// <summary>产物只写进它自己的筛选格，并携带批次增产点数（incLevel × 件数）。
		/// 没筛选格就返回 0，由调用方把产物留在机器缓存里让生产自动停机。</summary>
		private int AddProductToFilteredGrid(StorageComponent st, int itemId, int count, int incLevel)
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
					if (incLevel > 0)
					{
						// 0.2.1 修复（与 DSPQualitySystem 共存）：产物继承批次增产点数。
						// 原版 AssemblerComponent.produced[] 不携带 inc，QS 世界靠其品质池在
						// PickFrom 时附加；本 MOD 直接搬 produced[]，必须自己补上 inc。
						st.grids[i].inc += num3 * incLevel;
					}
					st.lastFullItem = -1;
					st.NotifyStorageChange();
					return num3;
				}
			}
			return 0;
		}

		/// <summary>运行期增产等级上限（原版 Cargo.incTable 长度-1；QS 会重写表为 0..10 刻度）。</summary>
		private static int MaxIncLevel()
		{
			try
			{
				if (Cargo.incTable != null && Cargo.incTable.Length > 0)
				{
					return Cargo.incTable.Length - 1;
				}
			}
			catch
			{
			}
			return Cargo.kIncLevelMax;
		}

		/// <summary>当前槽位的批次输入等级（基础值）：取该槽喂入流等级快照里各有效输入的最小值。
		/// 尚未喂入过的输入（-1）不参与；全部未喂入返回 0。</summary>
		private int SlotInputLevel(int slotIndex, ref AssemblerComponent slot)
		{
			RecipeExecuteData data = slot.recipeExecuteData;
			int[] requires = ((data != null) ? data.requires : null);
			if (requires == null)
			{
				return 0;
			}
			int[] array = slotFeedLevels[slotIndex];
			int num = MaxIncLevel();
			bool flag = false;
			for (int i = 0; i < requires.Length; i++)
			{
				if (requires[i] <= 0)
				{
					continue;
				}
				int num2 = ((array != null && i < array.Length) ? array[i] : -1);
				if (num2 < 0)
				{
					// 0.2.2：没有喂入快照（旧存档 / 读档后槽位已满料还没补过料）时，用槽位当前
					// served/incServed 推导一次等级。C 组修复保证 served/incServed 成对清扣，
					// 所以这个比值不会再被镜像/手动收料留下的孤儿点数污染。
					num2 = DerivedServedLevel(ref slot, i);
				}
				if (num2 < 0)
				{
					continue;
				}
				if (num2 > MaxIncLevel())
				{
					num2 = MaxIncLevel();
				}
				if (num2 < num)
				{
					num = num2;
				}
				flag = true;
			}
			if (!flag)
			{
				return 0;
			}
			return num;
		}

		/// <summary>0.2.2：用槽位已备料的 served/incServed 推导单件等级（四舍五入）；无法推导返回 -1。
		/// 这是 B 组兜底：旧存档没有 feedLevels，但槽位缓存本身是原版字段、读档一定在。</summary>
		private static int DerivedServedLevel(ref AssemblerComponent slot, int i)
		{
			if (slot.served == null || i < 0 || i >= slot.served.Length)
			{
				return -1;
			}
			int have = slot.served[i];
			if (have <= 0)
			{
				return -1;
			}
			int inc = ((slot.incServed != null && i < slot.incServed.Length) ? slot.incServed[i] : 0);
			if (inc <= 0)
			{
				return 0;
			}
			return (inc + (have >> 1)) / have;
		}

		/// <summary>0.2.2：导出喂入等级快照（8 × 8 扁平，-1 = 该输入没有喂入记录），写进存档尾块。</summary>
		public int[] ExportSlotFeedLevels()
		{
			int[] array = new int[8 * MaxInputsPerSlot];
			for (int i = 0; i < 8; i++)
			{
				int[] levels = slotFeedLevels[i];
				for (int j = 0; j < MaxInputsPerSlot; j++)
				{
					array[i * MaxInputsPerSlot + j] = ((levels != null && j < levels.Length) ? levels[j] : -1);
				}
			}
			return array;
		}

		/// <summary>0.2.2：读档恢复喂入等级快照；旧存档没有这个字段（空数组）时保持“未知”，
		/// 交给 <see cref="DerivedServedLevel"/> 从 served/incServed 推导。</summary>
		public void AdoptSlotFeedLevels(int[] flat)
		{
			if (flat == null || flat.Length < 8 * MaxInputsPerSlot)
			{
				return;
			}
			int max = MaxIncLevel();
			for (int i = 0; i < 8; i++)
			{
				int[] levels = slotFeedLevels[i];
				if (levels == null)
				{
					levels = new int[MaxInputsPerSlot];
					for (int k = 0; k < MaxInputsPerSlot; k++)
					{
						levels[k] = -1;
					}
					slotFeedLevels[i] = levels;
				}
				for (int j = 0; j < MaxInputsPerSlot && j < levels.Length; j++)
				{
					int value = flat[i * MaxInputsPerSlot + j];
					if (value < 0)
					{
						levels[j] = -1;
					}
					else
					{
						levels[j] = ((value > max) ? max : value);
					}
				}
			}
		}


		/// <summary>0.2.1：QS 的产物升品 roll（R-2 建筑品质升级，4 点建筑 10% 概率 +1）。
		/// 优先反射调用 DSPQualitySystem.QualityRules.RollCycleQuality(planetId, entityId, inputLevel)；
		/// 反射不可用时按 QS 完全相同的规则本地复刻（chance 取自 QS 的 SpeedBonusFrom 曲线、
		/// mode 取自 DoubleUpgradeAtClamped/ExtraUpgradeAboveClamped），保证与 QS 自家装配器同语义。</summary>
		private static int QsUpgradeQuality(int planetId, int entityId, int inputLevel)
		{
			if (inputLevel <= 0)
			{
				return inputLevel;
			}
			InitQsUpgradeReflection();
			if (qsRollCycleQuality != null)
			{
				try
				{
					object obj = qsRollCycleQuality.Invoke(null, new object[3] { planetId, entityId, inputLevel });
					if (obj is int)
					{
						return (int)obj;
					}
				}
				catch
				{
				}
			}
			return QsLocalCycleUpgrade(planetId, entityId, inputLevel);
		}

		private static bool qsUpgradeLookupDone;
		private static int qsUpgradeLookupTries;
		private static int qsUpgradeWarned;

		/// <summary>升品 roll 的反射查找：允许重试（QS 可能晚于本 MOD 加载），失败改用本地同规则 roll。</summary>
		private static void InitQsUpgradeReflection()
		{
			if (qsUpgradeLookupDone)
			{
				return;
			}
			if (qsUpgradeLookupTries >= 5)
			{
				qsUpgradeLookupDone = true;
				return;
			}
			qsUpgradeLookupTries++;
			try
			{
				Type type = null;
				System.Reflection.Assembly[] assemblies = AppDomain.CurrentDomain.GetAssemblies();
				for (int i = 0; i < assemblies.Length && type == null; i++)
				{
					try
					{
						if (assemblies[i] != null && !assemblies[i].IsDynamic)
						{
							type = assemblies[i].GetType("DSPQualitySystem.QualityRules", false);
						}
					}
					catch
					{
					}
				}
				if (type != null)
				{
					qsRollCycleQuality = type.GetMethod("RollCycleQuality", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static, null, new Type[3] { typeof(int), typeof(int), typeof(int) }, null);
				}
				if (qsRollCycleQuality != null)
				{
					qsUpgradeLookupDone = true;
					Plugin.Log.LogDebug("[inc] 已接入 DSPQualitySystem 的升品 roll（RollCycleQuality）");
				}
				else if (qsUpgradeWarned++ < 3)
				{
					Plugin.Log.LogWarning("[inc] 未找到 QualityRules.RollCycleQuality（第 " + qsUpgradeLookupTries + " 次），改用本地同规则升品 roll");
				}
			}
			catch
			{
			}
		}

		/// <summary>QS 的升品概率百分比（与 SpeedBonusFrom 同一张曲线表：4 点 = 10%）。</summary>
		private static float QsUpgradeChancePercent(int buildingInc)
		{
			if (qsSpeedBonusFrom == null)
			{
				InitQsQualityReflection();
			}
			if (qsSpeedBonusFrom != null)
			{
				try
				{
					object obj = qsSpeedBonusFrom.Invoke(null, new object[1] { buildingInc });
					if (obj is double)
					{
						return (float)(double)obj;
					}
				}
				catch
				{
				}
			}
			return 0f;
		}

		/// <summary>本地复刻 QS 的 RollCycleLevelCurve：mode0 单 roll / mode1 双 roll / mode2 确定性 +2。</summary>
		private static int QsLocalCycleUpgrade(int planetId, int entityId, int inputLevel)
		{
			int num = QsBuildingInc(planetId, entityId);
			if (num <= 0)
			{
				return inputLevel;
			}
			float num2 = QsUpgradeChancePercent(num);
			int num3 = MaxIncLevel();
			int num4 = ((inputLevel < 0) ? 0 : inputLevel);
			if (num4 > num3)
			{
				num4 = num3;
			}
			if (num4 >= num3)
			{
				return num4;
			}
			int num5 = QsIntConfig("DoubleUpgradeAtClamped", 10);
			int num6 = QsIntConfig("ExtraUpgradeAboveClamped", 6);
			int num7 = ((num5 > 0 && num >= num5) ? 2 : ((num6 > 0 && num > num6) ? 1 : 0));
			if (num7 >= 2)
			{
				num4 += 2;
			}
			else
			{
				if (num2 > 0f && UnityEngine.Random.Range(0f, 100f) < num2)
				{
					num4++;
				}
				if (num7 >= 1 && num4 < num3 && num2 > 0f && UnityEngine.Random.Range(0f, 100f) < num2)
				{
					num4++;
				}
			}
			if (num4 > num3)
			{
				num4 = num3;
			}
			if (num4 < 0)
			{
				num4 = 0;
			}
			return num4;
		}

		/// <summary>读 QS 配置的 int 属性（QualityConfig.DoubleUpgradeAtClamped 等），失败用 defaultValue。</summary>
		private static int QsIntConfig(string propName, int defaultValue)
		{
			try
			{
				Type type = null;
				System.Reflection.Assembly[] assemblies = AppDomain.CurrentDomain.GetAssemblies();
				for (int i = 0; i < assemblies.Length && type == null; i++)
				{
					try
					{
						if (assemblies[i] != null && !assemblies[i].IsDynamic)
						{
							type = assemblies[i].GetType("DSPQualitySystem.QualityConfig", false);
						}
					}
					catch
					{
					}
				}
				if (type != null)
				{
					System.Reflection.PropertyInfo property = type.GetProperty(propName, System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static);
					if (property != null)
					{
						object value = property.GetValue(null, null);
						if (value is int)
						{
							return (int)value;
						}
					}
				}
			}
			catch
			{
			}
			return defaultValue;
		}

		// ===== 0.2.1（与 DSPQualitySystem 共存）：建筑品质 → 生产加速 =====

		private static void InitQsQualityReflection()
		{
			if (qsSpeedLookupDone)
			{
				return;
			}
			qsSpeedLookupDone = true;
			try
			{
				Type dataType = null;
				Type mathType = null;
				Type cfgType = null;
				System.Reflection.Assembly[] assemblies = AppDomain.CurrentDomain.GetAssemblies();
				for (int i = 0; i < assemblies.Length; i++)
				{
					try
					{
						System.Reflection.Assembly assembly = assemblies[i];
						if (assembly == null || assembly.IsDynamic)
						{
							continue;
						}
						if (dataType == null)
						{
							dataType = assembly.GetType("DSPQualitySystem.QualityData", false);
						}
						if (mathType == null)
						{
							mathType = assembly.GetType("DSPQualitySystem.QualityMath", false);
						}
						if (cfgType == null)
						{
							cfgType = assembly.GetType("DSPQualitySystem.QualityConfig", false);
						}
					}
					catch
					{
					}
				}
				if (dataType != null)
				{
					qsGetBuildingInc = dataType.GetMethod("GetBuildingInc", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static, null, new Type[2] { typeof(int), typeof(int) }, null);
				}
				if (mathType != null)
				{
					qsSpeedFactorFor = mathType.GetMethod("SpeedFactorFor", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static, null, new Type[4] { typeof(int), typeof(bool), typeof(float), typeof(float) }, null);
					qsSpeedBonusFrom = mathType.GetMethod("SpeedBonusFrom", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static, null, new Type[1] { typeof(int) }, null);
				}
				if (cfgType != null)
				{
					System.Reflection.FieldInfo field = cfgType.GetField("SpeedBonus", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static);
					if (field != null)
					{
						qsSpeedBonusSwitch = field.GetValue(null);
					}
					field = cfgType.GetField("SpeedBonusMode", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static);
					if (field != null)
					{
						qsSpeedMode = field.GetValue(null);
					}
					field = cfgType.GetField("SpeedPerPoint", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static);
					if (field != null)
					{
						qsSpeedPerPoint = field.GetValue(null);
					}
					field = cfgType.GetField("MaxSpeedBonus", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static);
					if (field != null)
					{
						qsSpeedMaxBonus = field.GetValue(null);
					}
				}
			}
			catch
			{
			}
			if (qsGetBuildingInc != null && (qsSpeedFactorFor != null || qsSpeedBonusFrom != null))
			{
				Plugin.Log.LogDebug("[inc] 已接入 DSPQualitySystem 的建筑品质加速（ReadBuildingInc + SpeedFactor）");
			}
		}

		private static object QsValueOf(object holder)
		{
			if (holder == null)
			{
				return null;
			}
			try
			{
				if (qsValueProp == null)
				{
					qsValueProp = holder.GetType().GetProperty("Value");
				}
				if (qsValueProp != null)
				{
					return qsValueProp.GetValue(holder, null);
				}
			}
			catch
			{
			}
			return null;
		}

		/// <summary>枢纽建筑自身的 QS 品质点数（0 = 未记录/未装 QS）。</summary>
		internal static int QsBuildingInc(int planetId, int entityId)
		{
			InitQsQualityReflection();
			if (qsGetBuildingInc == null || planetId <= 0 || entityId <= 0)
			{
				return 0;
			}
			try
			{
				object obj = qsGetBuildingInc.Invoke(null, new object[2] { planetId, entityId });
				if (obj is byte)
				{
					return (byte)obj;
				}
				if (obj is int)
				{
					return (int)obj;
				}
			}
			catch
			{
			}
			return 0;
		}

		/// <summary>QS 的倍速因子：与 QS 自身 P3 加速同源（读其配置的 curve/每点/上限）。</summary>
		private static float QsSpeedFactor(int buildingInc)
		{
			if (buildingInc <= 0)
			{
				return 1f;
			}
			try
			{
				object sw = QsValueOf(qsSpeedBonusSwitch);
				if (sw is bool && !(bool)sw)
				{
					return 1f;
				}
				if (qsSpeedFactorFor != null)
				{
					bool curve = true;
					object mode = QsValueOf(qsSpeedMode);
					if (mode is string)
					{
						curve = !string.Equals((string)mode, "linear", StringComparison.OrdinalIgnoreCase);
					}
					object per = QsValueOf(qsSpeedPerPoint);
					object max = QsValueOf(qsSpeedMaxBonus);
					float perPoint = ((per is float) ? (float)per : 2f);
					float maxBonus = ((max is float) ? (float)max : 50f);
					object obj = qsSpeedFactorFor.Invoke(null, new object[4] { buildingInc, curve, perPoint, maxBonus });
					if (obj is float)
					{
						float factor = (float)obj;
						if (factor > 0f)
						{
							return factor;
						}
					}
				}
				if (qsSpeedBonusFrom != null)
				{
					object obj2 = qsSpeedBonusFrom.Invoke(null, new object[1] { buildingInc });
					if (obj2 is double)
					{
						return (float)(1.0 + (double)obj2 / 100.0);
					}
				}
			}
			catch
			{
			}
			return 1f;
		}

		/// <summary>每 tick（幂等）把枢纽建筑品质折算成槽位生产速度：speed = 基准 × 品质倍数。</summary>
		internal void ApplyQualitySpeedBonus()
		{
			FactorySystem fs = ((factory != null) ? factory.factorySystem : null);
			if (fs == null || factory.planet == null)
			{
				return;
			}
			InitQsQualityReflection();
			if (qsGetBuildingInc == null)
			{
				return;
			}
			int num = QsBuildingInc(factory.planet.id, entityId);
			float num2 = QsSpeedFactor(num);
			int num3 = HubConst.SlotSpeedInt;
			int num4 = ((num2 > 1.0001f) ? ((int)((float)num3 * num2 + 0.5f)) : num3);
			for (int i = 0; i < slotIds.Length; i++)
			{
				if (!TryGetSlotRef(fs, i, out var slot) || slot.speed == num4)
				{
					continue;
				}
				slot.speed = num4;
				WriteSlot(fs, i, ref slot);
				if (HotTune.Debug && qsSpeedLogs < 20)
				{
					qsSpeedLogs++;
					Plugin.Log.LogDebug($"[inc] 枢纽 {entityId} 品质 {num} 点 → 槽位 {i} 速度 {num3} → {num4}（×{num2:0.###}）");
				}
			}
		}

		private int PushSlotProductsToStorage(StorageComponent st, int index, ref AssemblerComponent slot)
		{
			int[] products = slot.recipeExecuteData.products;
			if (products == null || slot.produced == null)
			{
				return 0;
			}
			int num = 0;
			int baseLevel = SlotInputLevel(index, ref slot);
			int level = baseLevel;
			if (baseLevel > 0)
			{
				// 0.2.1 修复：QS 的品质表用 PlanetFactory.planetId（= planet.id），不是 planet.index；
				// 传错会查不到 buildingInc，升品 roll 永远不触发（用户实测"4 点枢纽不升品"）。
				int planetId = ((factory != null && factory.planet != null) ? factory.planet.id : (-1));
				if (planetId > 0)
				{
					level = QsUpgradeQuality(planetId, entityId, baseLevel);
				}
			}
			if (level != baseLevel && HotTune.Debug && qsUpgradeLogs < 30)
			{
				qsUpgradeLogs++;
				Plugin.Log.LogDebug($"[inc] 槽位 {index} 升品命中：输入等级 {baseLevel} → 产物等级 {level}（枢纽 {entityId}）");
			}
			for (int i = 0; i < products.Length && i < slot.produced.Length; i++)
			{
				int num2 = products[i];
				int num3 = slot.produced[i];
				if (num2 <= 0 || num3 <= 0)
				{
					continue;
				}
				int num4 = AddProductToFilteredGrid(st, num2, num3, level);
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
			int inc;
			return TakeProductStock(itemId, max, out inc);
		}

		/// <summary>0.2.2：取产物保持点数。旧版把积压产物以 0 点写进仓库、又把仓库取出的 inc 丢掉，
		/// 一次点击就能把整批产物的点数抹掉。现在：仓库部分带 inc 取出，积压部分按当前产物等级
		/// （含 QS 升品 roll）直接计入 inc，调用方拿到的就是「件数 + 总点数」。</summary>
		public int TakeProductStock(int itemId, int max, out int inc)
		{
			inc = 0;
			int num = TakeFromStorage(itemId, max, out inc);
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
					int level = SlotInputLevel(i, ref slot);
					if (level > 0)
					{
						int planetId = ((factory != null && factory.planet != null) ? factory.planet.id : (-1));
						if (planetId > 0)
						{
							level = QsUpgradeQuality(planetId, entityId, level);
						}
					}
					slot.produced[j] -= num2;
					num += num2;
					inc += level * num2;
					WriteSlot(fs, i, ref slot);
				}
			}
			return num;
		}

		/// <summary>UI：取走某种原料（先取仓库，再取槽位已备料）。0.2.2：整条路径保持点数，
		/// 不再把扣下来的 incServed 丢掉、也不再以 0 点写回仓库。</summary>
		public int TakeStock(int itemId, int max)
		{
			int inc;
			return TakeStock(itemId, max, out inc);
		}

		public int TakeStock(int itemId, int max, out int inc)
		{
			inc = 0;
			int num = TakeFromStorage(itemId, max, out inc);
			if (num >= max)
			{
				return num;
			}
			FactorySystem fs = ((factory != null) ? factory.factorySystem : null);
			if (fs == null)
			{
				return num;
			}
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
					int before = slot.served[j];
					int takeInc = 0;
					if (slot.incServed != null && j < slot.incServed.Length && before > 0)
					{
						takeInc = (slot.incServed[j] * num2 + (before >> 1)) / before;
						if (takeInc > slot.incServed[j])
						{
							takeInc = slot.incServed[j];
						}
						slot.incServed[j] -= takeInc;
					}
					slot.served[j] -= num2;
					num += num2;
					inc += takeInc;
					WriteSlot(fs, i, ref slot);
				}
			}
			return num;
		}

		/// <summary>UI：把没能塞进背包的物品退回枢纽仓库（返回实际接收数量）。0.2.2：带上物品点数。</summary>
		public int GiveBack(int itemId, int count)
		{
			return GiveBack(itemId, count, 0);
		}

		public int GiveBack(int itemId, int count, int inc)
		{
			if (itemId <= 0 || count <= 0)
			{
				return 0;
			}
			int added = AddToStorage(itemId, count, inc < 0 ? 0 : inc);
			return added;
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
					int gridInc = st.grids[j].inc;
					st.grids[j].count = 0;
					st.grids[j].inc = 0;
					st.grids[j].itemId = st.grids[j].filter;
					if (st.grids[j].filter == 0)
					{
						st.grids[j].stackSize = 0;
					}
					// 0.2.2：拆除/清空退款必须带上格子里的点数，旧版这里传 0 会把库存点数全丢掉。
					GiveToPlayer(mainPlayer, num3, count, gridInc, objId);
				}
				st.lastFullItem = -1;
				st.NotifyStorageChange();
			}
		}

		/// <summary>0.2.2：把单个槽位组件的缓存（已备料 + 在制品原料 + 积压产物）连点数一起退还。
		/// 旧版有两处丢点：① 积压产物按 0 点写回；② 在制品原料交给原版
		/// <c>TakeBackItems_Assembler</c> 补发，那条路径把 inc 写死成 0。现在全部自己退，
		/// 并在清缓冲后不再调用原版退款接口（避免二次发放）。</summary>
		private void RefundSlotToStorageOrPlayer(FactorySystem fs, Player mainPlayer, int poolId)
		{
			if (fs == null || poolId <= 0 || poolId >= fs.assemblerPool.Length)
			{
				return;
			}
			AssemblerComponent assemblerComponent = fs.assemblerPool[poolId];
			if (assemblerComponent.id != poolId)
			{
				return;
			}
			int slotIndex = SlotIndexOfPool(poolId);
			int level = ((slotIndex >= 0) ? SlotInputLevel(slotIndex, ref assemblerComponent) : 0);
			RecipeExecuteData data = assemblerComponent.recipeExecuteData;
			if (data != null)
			{
				int[] requires = data.requires;
				int[] requireCounts = data.requireCounts;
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
							int remain = num - num2;
							GiveToPlayer(mainPlayer, requires[i], remain, inc * remain / num, entityId);
						}
					}
				}
				// 在制品：这一批的原料在开工时已经从 served 扣掉，原版靠 requireCounts 补发。
				if (assemblerComponent.time > 0 && requires != null && requireCounts != null)
				{
					for (int i = 0; i < requires.Length && i < requireCounts.Length; i++)
					{
						int num = requireCounts[i];
						if (requires[i] <= 0 || num <= 0)
						{
							continue;
						}
						int inc = level * num;
						int num2 = AddToStorage(requires[i], num, inc);
						if (num2 < num)
						{
							int remain = num - num2;
							GiveToPlayer(mainPlayer, requires[i], remain, inc * remain / num, entityId);
						}
					}
				}
				int[] products = data.products;
				if (products != null && assemblerComponent.produced != null)
				{
					for (int j = 0; j < products.Length && j < assemblerComponent.produced.Length; j++)
					{
						int num3 = assemblerComponent.produced[j];
						if (products[j] <= 0 || num3 <= 0)
						{
							continue;
						}
						int inc = level * num3;
						int num4 = AddToStorage(products[j], num3, inc);
						if (num4 < num3)
						{
							int remain = num3 - num4;
							GiveToPlayer(mainPlayer, products[j], remain, inc * remain / num3, entityId);
						}
					}
				}
			}
			AssemblerComponent cleared = fs.assemblerPool[poolId];
			if (cleared.served != null)
			{
				Array.Clear(cleared.served, 0, cleared.served.Length);
			}
			if (cleared.incServed != null)
			{
				Array.Clear(cleared.incServed, 0, cleared.incServed.Length);
			}
			if (cleared.produced != null)
			{
				Array.Clear(cleared.produced, 0, cleared.produced.Length);
			}
			// 在制品已由上面按 requireCounts 退过，这里停掉生产，避免原版再补发一次。
			cleared.time = 0;
			cleared.replicating = false;
			fs.assemblerPool[poolId] = cleared;
		}

		private int SlotIndexOfPool(int poolId)
		{
			for (int i = 0; i < slotIds.Length; i++)
			{
				if (slotIds[i] == poolId)
				{
					return i;
				}
			}
			return -1;
		}

		/// <summary>0.2.2：供 UI/镜像收尾调用——按 assemblerPool 下标把该槽位缓存连点数退回仓库/玩家。</summary>
		public bool RefundSlotBufferByPool(int poolId)
		{
			FactorySystem fs = ((factory != null) ? factory.factorySystem : null);
			if (fs == null || poolId <= 0 || poolId >= fs.assemblerPool.Length || fs.assemblerPool[poolId].id != poolId)
			{
				return false;
			}
			try
			{
				RefundSlotToStorageOrPlayer(fs, GameMain.mainPlayer, poolId);
				return true;
			}
			catch (Exception ex)
			{
				Plugin.Log.LogWarning("[P1] 槽位 " + poolId + " 缓存物品退还失败：" + ex.Message);
				return false;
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
				Plugin.Log.LogDebug($"[recipe] 槽位 {i}（池 {num}）配方被外部改为 {recipeId}：已清空缓冲");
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
