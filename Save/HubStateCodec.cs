using System;
using System.IO;

namespace DSPMolecularHub
{
	/// <summary>
	/// 单台枢纽的 DSPCore 组件存档载荷（纯托管、无游戏类型，可离线单测）。
	/// Schema v2：版本 + 8 条槽位配方 + 8 个装配池下标 + 每个槽位按 requires.Length 保存的喂入等级数组
	/// （0 长度 = 该槽没有快照，读档后用 served/incServed 推导）。
	/// 仍可读取旧 v1（8 槽 × 8 输入的扁平 64 项），迁移为每槽 8 项。
	/// 仓库格内容、槽位备料/在制/积压由原版游戏自己的存档字段保存，本载荷只补足枢纽绑定信息。
	/// </summary>
	internal static class HubStateCodec
	{
		internal const int CurrentVersion = 2;

		internal const int LegacyVersion = 1;

		internal const int SlotCount = 8;

		/// <summary>v1 的固定喂入输入数（保留用于读旧档与测试换算）。</summary>
		internal const int LegacyFeedInputsPerSlot = 8;

		internal const int LegacyFeedLevelCount = SlotCount * LegacyFeedInputsPerSlot;

		/// <summary>单个槽位喂入等级数组的合理上限（防损坏/恶意存档导致超大分配）。</summary>
		internal const int MaxFeedInputsPerSlot = 128;

		internal sealed class Payload
		{
			internal int Version;
			internal int[] Recipes;
			internal int[] SlotPoolIds;
			internal int[][] FeedLevels;
		}

		internal static void Write(BinaryWriter writer, int[] recipes, int[] slotPoolIds, int[][] feedLevels)
		{
			if (writer == null)
			{
				throw new ArgumentNullException(nameof(writer));
			}
			if (feedLevels == null || feedLevels.Length != SlotCount)
			{
				throw new ArgumentException("Hub save field feedLevels must contain exactly " + SlotCount + " slot arrays.", nameof(feedLevels));
			}
			writer.Write(CurrentVersion);
			WriteFixed(writer, recipes, SlotCount, nameof(recipes));
			WriteFixed(writer, slotPoolIds, SlotCount, nameof(slotPoolIds));
			for (int i = 0; i < SlotCount; i++)
			{
				int[] levels = feedLevels[i] ?? new int[0];
				if (levels.Length > MaxFeedInputsPerSlot)
				{
					throw new ArgumentException("Hub save field feedLevels[" + i + "] has " + levels.Length + " entries (max " + MaxFeedInputsPerSlot + ").", nameof(feedLevels));
				}
				writer.Write(levels.Length);
				for (int j = 0; j < levels.Length; j++)
				{
					if (levels[j] < -1)
					{
						throw new ArgumentException("Hub save field feedLevels[" + i + "][" + j + "] must be >= -1.", nameof(feedLevels));
					}
					writer.Write(levels[j]);
				}
			}
		}

		internal static Payload Read(BinaryReader reader)
		{
			if (reader == null)
			{
				throw new ArgumentNullException(nameof(reader));
			}
			int version = reader.ReadInt32();
			if (version != CurrentVersion && version != LegacyVersion)
			{
				throw new InvalidDataException("Unsupported molecular hub component save schema " + version + " (expected " + CurrentVersion + ").");
			}
			Payload payload = new Payload();
			payload.Version = version;
			payload.Recipes = ReadFixed(reader, SlotCount, nameof(payload.Recipes));
			payload.SlotPoolIds = ReadFixed(reader, SlotCount, nameof(payload.SlotPoolIds));
			if (version == LegacyVersion)
			{
				int[] legacy = ReadFixed(reader, LegacyFeedLevelCount, nameof(payload.FeedLevels));
				payload.FeedLevels = new int[SlotCount][];
				for (int i = 0; i < SlotCount; i++)
				{
					int[] slot = new int[LegacyFeedInputsPerSlot];
					Array.Copy(legacy, i * LegacyFeedInputsPerSlot, slot, 0, LegacyFeedInputsPerSlot);
					payload.FeedLevels[i] = slot;
				}
			}
			else
			{
				payload.FeedLevels = new int[SlotCount][];
				for (int i = 0; i < SlotCount; i++)
				{
					int length = reader.ReadInt32();
					if (length < 0 || length > MaxFeedInputsPerSlot)
					{
						throw new InvalidDataException("Invalid feed level length " + length + " for hub save slot " + i + ".");
					}
					int[] slot = new int[length];
					for (int j = 0; j < length; j++)
					{
						int value = reader.ReadInt32();
						if (value < -1)
						{
							throw new InvalidDataException("Invalid feed level " + value + " at hub save slot " + i + " input " + j + ".");
						}
						slot[j] = value;
					}
					payload.FeedLevels[i] = slot;
				}
			}
			for (int i = 0; i < payload.Recipes.Length; i++)
			{
				if (payload.Recipes[i] < 0)
				{
					throw new InvalidDataException("Negative recipe id in hub save payload at slot " + i + ".");
				}
			}
			return payload;
		}

		private static void WriteFixed(BinaryWriter writer, int[] values, int expectedLength, string field)
		{
			if (values == null || values.Length != expectedLength)
			{
				throw new ArgumentException("Hub save field " + field + " must contain exactly " + expectedLength + " ints.", nameof(values));
			}
			writer.Write(values.Length);
			for (int i = 0; i < values.Length; i++)
			{
				writer.Write(values[i]);
			}
		}

		private static int[] ReadFixed(BinaryReader reader, int expectedLength, string field)
		{
			int length = reader.ReadInt32();
			if (length != expectedLength)
			{
				throw new InvalidDataException("Invalid length " + length + " for hub save field " + field + " (expected " + expectedLength + ").");
			}
			int[] values = new int[length];
			for (int i = 0; i < length; i++)
			{
				values[i] = reader.ReadInt32();
			}
			return values;
		}
	}
}
