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
	}
}
