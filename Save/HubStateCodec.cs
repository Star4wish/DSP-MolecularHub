using System;
using System.IO;

namespace DSPMolecularHub
{
	/// <summary>
	/// 单台枢纽的 DSPCore 组件存档载荷（纯托管、无游戏类型，可离线单测）。
	/// Schema v1：版本 + 8 条槽位配方 + 8 个装配池下标 + 8×8 喂入等级快照（-1 = 未知）。
	/// 仓库格内容、槽位备料/在制/积压由原版游戏自己的存档字段保存，本载荷只补足枢纽绑定信息。
	/// </summary>
	internal static class HubStateCodec
	{
		internal const int CurrentVersion = 1;
		internal const int SlotCount = 8;
		internal const int FeedInputsPerSlot = 8;
		internal const int FeedLevelCount = SlotCount * FeedInputsPerSlot;

		internal sealed class Payload
		{
			internal int Version;
			internal int[] Recipes;
			internal int[] SlotPoolIds;
			internal int[] FeedLevels;
		}

		internal static void Write(BinaryWriter writer, int[] recipes, int[] slotPoolIds, int[] feedLevels)
		{
			if (writer == null)
			{
				throw new ArgumentNullException(nameof(writer));
			}
			writer.Write(CurrentVersion);
			WriteFixed(writer, recipes, SlotCount, nameof(recipes));
			WriteFixed(writer, slotPoolIds, SlotCount, nameof(slotPoolIds));
			WriteFixed(writer, feedLevels, FeedLevelCount, nameof(feedLevels));
		}

		internal static Payload Read(BinaryReader reader)
		{
			if (reader == null)
			{
				throw new ArgumentNullException(nameof(reader));
			}
			int version = reader.ReadInt32();
			if (version != CurrentVersion)
			{
				throw new InvalidDataException("Unsupported molecular hub component save schema " + version + " (expected " + CurrentVersion + ").");
			}
			Payload payload = new Payload();
			payload.Version = version;
			payload.Recipes = ReadFixed(reader, SlotCount, nameof(payload.Recipes));
			payload.SlotPoolIds = ReadFixed(reader, SlotCount, nameof(payload.SlotPoolIds));
			payload.FeedLevels = ReadFixed(reader, FeedLevelCount, nameof(payload.FeedLevels));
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
