using System;

namespace DSPMolecularHub
{
	/// <summary>
	/// 0.3.0：与游戏类型无关的纯数学/点数守恒辅助，供 HubComponent 与离线单测共用。
	/// 不引用 UnityEngine / LDB / DSPCore，Confirm by tests\HubStateCodec.Tests。
	/// </summary>
	internal static class HubPureMath
	{
		/// <summary>从 totalCount 件 / totalInc 点中移走 removeCount 件，按件数比例拆出应随行的点数；
		/// 余下的点数留在原处（旧版溢出退包直接 itemIncs -= 件数，单位错误导致点数先膨胀后被 4 参 Give 丢掉）。</summary>
		internal static void SplitIncForRemoval(int totalInc, int totalCount, int removeCount, out int removeInc, out int remainInc)
		{
			if (totalInc < 0)
			{
				totalInc = 0;
			}
			removeInc = 0;
			remainInc = totalInc;
			if (totalCount <= 0 || totalInc <= 0 || removeCount <= 0)
			{
				return;
			}
			if (removeCount >= totalCount)
			{
				removeInc = totalInc;
				remainInc = 0;
				return;
			}
			long value = (long)totalInc * removeCount / totalCount;
			removeInc = (int)value;
			if (removeInc > totalInc)
			{
				removeInc = totalInc;
			}
			remainInc = totalInc - removeInc;
		}

		/// <summary>用槽位已备料的 served/incServed 推导单件点数（四舍五入）；无法推导返回 -1。</summary>
		internal static int DerivedServedLevel(int have, int inc)
		{
			if (have <= 0)
			{
				return -1;
			}
			if (inc <= 0)
			{
				return 0;
			}
			return (inc + (have >> 1)) / have;
		}

		/// <summary>一批喂入（count 件 / inc 点）的平均单件点数（四舍五入），并夹在 [0, maxLevel]。</summary>
		internal static int FeedLevelFromBatch(int inc, int count, int maxLevel)
		{
			if (count <= 0)
			{
				return 0;
			}
			if (inc < 0)
			{
				inc = 0;
			}
			int level = (inc + (count >> 1)) / count;
			if (level < 0)
			{
				level = 0;
			}
			if (maxLevel >= 0 && level > maxLevel)
			{
				level = maxLevel;
			}
			return level;
		}

		/// <summary>计算无限提速科技「分子装配加速」已完成的等级数（未解锁时 curLevel 从 1 起算）。</summary>
		internal static int CompletedSpeedTechLevels(bool unlocked, int curLevel, int maxLevel)
		{
			int cap = Math.Max(0, maxLevel);
			if (unlocked)
			{
				return Math.Max(1, cap);
			}
			int done = curLevel - 1;
			if (done < 0)
			{
				done = 0;
			}
			if (cap > 0 && done > cap)
			{
				done = cap;
			}
			return done;
		}

		/// <summary>按已完成提速科技等级加算每槽制造速度（基准 1× = 10000，每级 +1×）。</summary>
		internal static int ComputeBaseSlotSpeedInt(int completedLevels)
		{
			int lvl = Math.Max(0, completedLevels);
			if (lvl > 10000)
			{
				lvl = 10000;
			}
			return 10000 * (1 + lvl);
		}

		/// <summary>提速科技第 level 级（1 起算）所需哈希数，对标原版 3904 研究速度 Ⅳ。</summary>
		internal static long SpeedTechHashNeeded(int level)
		{
			int lvl = Math.Max(1, level);
			return (long)lvl * 14400000L;
		}

		/// <summary>提速科技第 level 级（1 起算）所需宇宙矩阵（白糖）数量。</summary>
		internal static long SpeedTechWhiteMatrices(int level)
		{
			return SpeedTechHashNeeded(level) * 2L / 3600L;
		}
	}
}
