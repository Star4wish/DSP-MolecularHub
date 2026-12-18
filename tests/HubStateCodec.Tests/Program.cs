using System;
using System.IO;
using DSPMolecularHub;

namespace DSPMolecularHub.Tests
{
	internal static class Program
	{
		private static int checks;

		private static int Main()
		{
			try
			{
				RoundTripPreservesAllFields();
				EmptyHubRoundTrips();
				RejectsInvalidWriteArguments();
				RejectsUnknownVersion();
				RejectsTruncatedPayload();
				RejectsMalformedLengths();
				RejectsNegativeRecipe();
				Console.WriteLine("PASS HubStateCodec offline checks: " + checks);
				return 0;
			}
			catch (Exception ex)
			{
				Console.Error.WriteLine("FAIL HubStateCodec offline checks: " + ex);
				return 1;
			}
		}

		private static void RoundTripPreservesAllFields()
		{
			int[] recipes = { 2306, 0, 163, 121, 1, 1000000, 0, 9 };
			int[] slots = { 11, 12, 13, 14, 15, 16, 17, 18 };
			int[] feed = new int[HubStateCodec.FeedLevelCount];
			for (int i = 0; i < feed.Length; i++)
			{
				feed[i] = (i % 3 == 0) ? -1 : (i % 11);
			}
			byte[] blob = Write(recipes, slots, feed);
			HubStateCodec.Payload restored = Read(blob);
			Check(restored.Version == HubStateCodec.CurrentVersion, "version");
			Check(Same(restored.Recipes, recipes), "recipes round-trip");
			Check(Same(restored.SlotPoolIds, slots), "slot pool ids round-trip");
			Check(Same(restored.FeedLevels, feed), "feed levels round-trip");
			Check(blob.Length == 4 + 3 * 4 + (8 + 8 + 64) * 4, "schema v1 byte layout is stable (" + blob.Length + " bytes)");
			// 1.. feed -1 values must survive as two's-complement int32, not be clamped or lost.
			HubStateCodec.Payload second = Read(blob);
			Check(second.FeedLevels[0] == -1 && second.FeedLevels[1] == 1, "sentinel -1 preserved");
		}

		private static void EmptyHubRoundTrips()
		{
			int[] recipes = new int[HubStateCodec.SlotCount];
			int[] slots = new int[HubStateCodec.SlotCount];
			int[] feed = new int[HubStateCodec.FeedLevelCount];
			for (int i = 0; i < feed.Length; i++)
			{
				feed[i] = -1;
			}
			byte[] blob = Write(recipes, slots, feed);
			HubStateCodec.Payload restored = Read(blob);
			Check(Same(restored.Recipes, recipes) && Same(restored.SlotPoolIds, slots) && Same(restored.FeedLevels, feed), "empty hub round-trip");
		}

		private static void RejectsInvalidWriteArguments()
		{
			Expect<ArgumentNullException>(() => HubStateCodec.Write(null, new int[8], new int[8], new int[64]), "null writer");
			Expect<ArgumentNullException>(() => HubStateCodec.Read(null), "null reader");
			using MemoryStream ms = new MemoryStream();
			using BinaryWriter writer = new BinaryWriter(ms);
			Expect<ArgumentException>(() => HubStateCodec.Write(writer, null, new int[8], new int[64]), "null recipes on write");
			Expect<ArgumentException>(() => HubStateCodec.Write(writer, new int[7], new int[8], new int[64]), "short recipes on write");
			Expect<ArgumentException>(() => HubStateCodec.Write(writer, new int[8], new int[8], new int[63]), "short feed levels on write");
		}

		private static void RejectsUnknownVersion()
		{
			using MemoryStream ms = new MemoryStream();
			using (BinaryWriter writer = new BinaryWriter(ms, System.Text.Encoding.UTF8, true))
			{
				writer.Write(HubStateCodec.CurrentVersion + 1);
			}
			ms.Position = 0;
			using BinaryReader reader = new BinaryReader(ms);
			Expect<InvalidDataException>(() => HubStateCodec.Read(reader), "unknown schema version");
		}

		private static void RejectsTruncatedPayload()
		{
			byte[] blob = Write(new int[8], new int[8], new int[64]);
			for (int cut = 1; cut <= 12; cut += 5)
			{
				byte[] truncated = new byte[blob.Length - cut];
				Buffer.BlockCopy(blob, 0, truncated, 0, truncated.Length);
				Expect<EndOfStreamException>(() => Read(truncated), "truncated payload -" + cut);
			}
		}

		private static void RejectsMalformedLengths()
		{
			using MemoryStream ms = new MemoryStream();
			using (BinaryWriter writer = new BinaryWriter(ms, System.Text.Encoding.UTF8, true))
			{
				writer.Write(HubStateCodec.CurrentVersion);
				writer.Write(9); // recipes must be exactly 8
				for (int i = 0; i < 9; i++)
				{
					writer.Write(0);
				}
				writer.Write(8);
				for (int i = 0; i < 8; i++)
				{
					writer.Write(0);
				}
				writer.Write(64);
				for (int i = 0; i < 64; i++)
				{
					writer.Write(-1);
				}
			}
			ms.Position = 0;
			using BinaryReader reader = new BinaryReader(ms);
			Expect<InvalidDataException>(() => HubStateCodec.Read(reader), "wrong recipe array length");
		}

		private static void RejectsNegativeRecipe()
		{
			int[] recipes = new int[8];
			recipes[3] = -2;
			byte[] blob = Write(recipes, new int[8], new int[64]);
			Expect<InvalidDataException>(() => Read(blob), "negative recipe id");
		}

		private static byte[] Write(int[] recipes, int[] slots, int[] feed)
		{
			using MemoryStream ms = new MemoryStream();
			using (BinaryWriter writer = new BinaryWriter(ms, System.Text.Encoding.UTF8, true))
			{
				HubStateCodec.Write(writer, recipes, slots, feed);
			}
			return ms.ToArray();
		}

		private static HubStateCodec.Payload Read(byte[] blob)
		{
			using MemoryStream ms = new MemoryStream(blob, false);
			using BinaryReader reader = new BinaryReader(ms);
			return HubStateCodec.Read(reader);
		}

		private static bool Same(int[] a, int[] b)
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

		private static void Expect<TException>(Action action, string label) where TException : Exception
		{
			try
			{
				action();
			}
			catch (TException)
			{
				checks++;
				return;
			}
			throw new Exception("Expected " + typeof(TException).Name + " for " + label);
		}

		private static void Check(bool condition, string label)
		{
			if (!condition)
			{
				throw new Exception("Check failed: " + label);
			}
			checks++;
		}
	}
}
