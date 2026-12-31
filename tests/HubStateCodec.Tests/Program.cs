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
				CopyPayloadEncodesEmptyHubAsEightZeros();
				LegacyV1PayloadIsStillReadable();
				RejectsInvalidWriteArguments();
				RejectsUnknownVersion();
				RejectsTruncatedPayload();
				RejectsMalformedLengths();
				RejectsOversizedOrNegativeFeedLevels();
				RejectsNegativeRecipe();
				PureMathSplitsIncByCount();
				PureMathFeedLevelDerivation();
				PureMathSpeedTechCurves();
				TemplateCodeRoundTripsChineseAndEnglish();
				TemplateCodeToleratesWhitespaceAndNewlines();
				TemplateCodeEmptyTemplateRoundTrip();
				TemplateCodeRejectsInvalidPayloadsAndNames();
				TemplateLibraryRoundTripsAndBounds();
				Console.WriteLine("PASS HubStateCodec/offline checks: " + checks);
				return 0;
			}
			catch (Exception ex)
			{
				Console.Error.WriteLine("FAIL HubStateCodec/offline checks: " + ex);
				return 1;
			}
		}

		private static void RoundTripPreservesAllFields()
		{
			int[] recipes = { 2306, 0, 163, 121, 1, 1000000, 0, 9 };
			int[] slots = { 11, 12, 13, 14, 15, 16, 17, 18 };
			// H-M1：每槽长度跟随配方输入数（含 0/1/3/6/12 等）；不能再用固定 8×8。
			int[][] feed =
			{
				new int[0],
				new[] { -1 },
				new[] { -1, 3, 4 },
				new[] { 0, 1, 2, 3, 4, 5 },
				new int[8],
				new[] { 2, 2, 2, 2, 2, 2, 2, 2, 2, 2, 2, 2 },
				new[] { -1, -1 },
				new[] { 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16, 17, 18, 19, 20 }
			};
			for (int i = 0; i < feed[4].Length; i++)
			{
				feed[4][i] = i % 3 == 0 ? -1 : i % 11;
			}
			byte[] blob = Write(recipes, slots, feed);
			HubStateCodec.Payload restored = Read(blob);
			Check(restored.Version == HubStateCodec.CurrentVersion, "version");
			Check(Same(restored.Recipes, recipes), "recipes round-trip");
			Check(Same(restored.SlotPoolIds, slots), "slot pool ids round-trip");
			Check(Same(restored.FeedLevels, feed), "dynamic per-slot feed levels round-trip");
			int expectedLength = 4 + (4 + 8 * 4) * 2;
			for (int i = 0; i < feed.Length; i++)
			{
				expectedLength += 4 + feed[i].Length * 4;
			}
			Check(blob.Length == expectedLength, "schema v2 byte layout matches dynamic lengths (" + blob.Length + " == " + expectedLength + ")");
			Check(restored.FeedLevels[0].Length == 0 && restored.FeedLevels[5].Length == 12 && restored.FeedLevels[7].Length == 20, "per-slot lengths preserved");
			HubStateCodec.Payload second = Read(blob);
			Check(second.FeedLevels[2][0] == -1 && second.FeedLevels[2][1] == 3, "sentinel -1 preserved in middle of array");
			Check(second.FeedLevels[7][19] == 20, "tail element preserved");
		}

		private static void EmptyHubRoundTrips()
		{
			int[] recipes = new int[HubStateCodec.SlotCount];
			int[] slots = new int[HubStateCodec.SlotCount];
			int[][] feed = new int[HubStateCodec.SlotCount][];
			for (int i = 0; i < feed.Length; i++)
			{
				feed[i] = new int[0];
			}
			byte[] blob = Write(recipes, slots, feed);
			HubStateCodec.Payload restored = Read(blob);
			Check(Same(restored.Recipes, recipes), "empty hub 8 zero recipes");
			Check(Same(restored.SlotPoolIds, slots), "empty hub 8 zero pool ids");
			Check(Same(restored.FeedLevels, feed), "empty hub zero-length feed arrays");
			Check(blob.Length == 4 + (4 + 8 * 4) * 2 + 4 * 8, "empty hub layout includes 8 feed lengths");
		}

		private static void CopyPayloadEncodesEmptyHubAsEightZeros()
		{
			int[] payload = HubCopyPayloadCodec.Encode(new int[8]);
			Check(payload != null && payload.Length == 9, "empty hub copy payload length = 9");
			Check(payload[0] == HubCopyPayloadCodec.PayloadVersion, "copy payload version");
			for (int i = 1; i < payload.Length; i++)
			{
				Check(payload[i] == 0, "empty hub copy payload recipe " + (i - 1) + " is 0");
			}
			Check(HubCopyPayloadCodec.TryDecode(payload, out int[] decoded) && Same(decoded, new int[8]), "empty hub copy payload decodes to 8 zeros");
			int[] recipes = { 2306, 0, 163, 121, 1, 1000000, 0, 9 };
			int[] round = HubCopyPayloadCodec.Encode(recipes);
			Check(HubCopyPayloadCodec.TryDecode(round, out int[] decoded2) && Same(decoded2, recipes), "copy payload recipe round-trip");
			Check(HubCopyPayloadCodec.Encode(new int[7]) == null, "copy payload requires 8 recipes");
			int[] negative = new int[8];
			negative[3] = -1;
			Check(HubCopyPayloadCodec.Encode(negative) == null, "copy payload rejects negative recipe id");
			int[] tooBig = new int[8];
			tooBig[0] = HubCopyPayloadCodec.MaxRecipeId + 1;
			Check(HubCopyPayloadCodec.Encode(tooBig) == null, "copy payload rejects oversized recipe id");
		}

		private static void LegacyV1PayloadIsStillReadable()
		{
			int[] recipes = { 11, 0, 12, 0, 0, 0, 0, 13 };
			int[] slots = { 1, 2, 3, 4, 5, 6, 7, 8 };
			int[] flat = new int[HubStateCodec.LegacyFeedLevelCount];
			for (int i = 0; i < flat.Length; i++)
			{
				flat[i] = (i % 5 == 0) ? -1 : (i % 7);
			}
			using MemoryStream ms = new MemoryStream();
			using (BinaryWriter writer = new BinaryWriter(ms, System.Text.Encoding.UTF8, true))
			{
				writer.Write(HubStateCodec.LegacyVersion);
				writer.Write(recipes.Length);
				for (int i = 0; i < recipes.Length; i++)
				{
					writer.Write(recipes[i]);
				}
				writer.Write(slots.Length);
				for (int i = 0; i < slots.Length; i++)
				{
					writer.Write(slots[i]);
				}
				writer.Write(flat.Length);
				for (int i = 0; i < flat.Length; i++)
				{
					writer.Write(flat[i]);
				}
			}
			HubStateCodec.Payload restored = Read(ms.ToArray());
			Check(restored.Version == HubStateCodec.LegacyVersion, "legacy version reported");
			Check(restored.FeedLevels.Length == 8 && restored.FeedLevels[0].Length == 8, "legacy 8x8 expanded to per-slot arrays");
			Check(restored.FeedLevels[3][5] == flat[3 * 8 + 5], "legacy flat value mapped to correct slot/input");
			Check(Same(restored.Recipes, recipes) && Same(restored.SlotPoolIds, slots), "legacy recipes and pools preserved");
		}

		private static void RejectsInvalidWriteArguments()
		{
			Expect<ArgumentNullException>(() => HubStateCodec.Write(null, new int[8], new int[8], EmptyFeed()), "null writer");
			Expect<ArgumentNullException>(() => HubStateCodec.Read(null), "null reader");
			using MemoryStream ms = new MemoryStream();
			using BinaryWriter writer = new BinaryWriter(ms);
			Expect<ArgumentException>(() => HubStateCodec.Write(writer, null, new int[8], EmptyFeed()), "null recipes on write");
			Expect<ArgumentException>(() => HubStateCodec.Write(writer, new int[7], new int[8], EmptyFeed()), "short recipes on write");
			Expect<ArgumentException>(() => HubStateCodec.Write(writer, new int[8], new int[8], null), "null feed levels on write");
			Expect<ArgumentException>(() => HubStateCodec.Write(writer, new int[8], new int[8], new int[7][]), "short feed level slot count on write");
			int[][] tooLong = EmptyFeed();
			tooLong[1] = new int[HubStateCodec.MaxFeedInputsPerSlot + 1];
			Expect<ArgumentException>(() => HubStateCodec.Write(writer, new int[8], new int[8], tooLong), "too long feed level array on write");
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
			byte[] blob = Write(new int[8], new int[8], EmptyFeed());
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
				writer.Write(HubStateCodec.LegacyVersion);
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
				writer.Write(HubStateCodec.LegacyFeedLevelCount);
				for (int i = 0; i < HubStateCodec.LegacyFeedLevelCount; i++)
				{
					writer.Write(-1);
				}
			}
			ms.Position = 0;
			using BinaryReader reader = new BinaryReader(ms);
			Expect<InvalidDataException>(() => HubStateCodec.Read(reader), "wrong recipe array length");
		}

		private static void RejectsOversizedOrNegativeFeedLevels()
		{
			byte[] good = Write(new int[8], new int[8], EmptyFeed());
			// 伪造 slot 0 的 feed length = Max+1
			using (MemoryStream ms = new MemoryStream())
			{
				ByteArrayToStream(good, ms);
				BinaryWriter writer = new BinaryWriter(ms);
				// 结构：version(4) + recipes(4+32) + pools(4+32) = 76 字节，之后是 slot0 的 length
				ms.Position = 76;
				writer.Write(HubStateCodec.MaxFeedInputsPerSlot + 1);
				byte[] bad = ms.ToArray();
				Expect<InvalidDataException>(() => Read(bad), "oversized feed length in payload");
			}
			int[][] negative = EmptyFeed();
			negative[0] = new[] { -1, -2 };
			Expect<ArgumentException>(() => Write(new int[8], new int[8], negative), "negative feed level below -1 on write");
			// 直接伪造 v2 载荷中的 -2
			byte[] blob = Write(new int[8], new int[8], new int[][] { new[] { -1, 1 }, new int[0], new int[0], new int[0], new int[0], new int[0], new int[0], new int[0] });
			using (MemoryStream ms2 = new MemoryStream())
			{
				ByteArrayToStream(blob, ms2);
				ms2.Position = 76;
				using BinaryWriter writer2 = new BinaryWriter(ms2);
				writer2.Write(2); // slot0 length
				writer2.Write(-2); // slot0[0] 非法
				byte[] bad2 = ms2.ToArray();
				Expect<InvalidDataException>(() => Read(bad2), "negative feed level < -1 in payload");
			}
		}

		private static void RejectsNegativeRecipe()
		{
			int[] recipes = new int[8];
			recipes[3] = -2;
			byte[] blob = Write(recipes, new int[8], EmptyFeed());
			Expect<InvalidDataException>(() => Read(blob), "negative recipe id");
		}

		private static void PureMathSplitsIncByCount()
		{
			HubPureMath.SplitIncForRemoval(400, 50, 50, out int take, out int remain);
			Check(take == 400 && remain == 0, "remove whole stack keeps all points");
			HubPureMath.SplitIncForRemoval(400, 50, 25, out take, out remain);
			Check(take == 200 && remain == 200, "remove half keeps half points");
			// 连续拆分：每次拆出的点数之和必须等于原总点数（守恒）
			int totalInc = 1000;
			int totalCount = 37;
			int remainInc = totalInc;
			int remainCount = totalCount;
			int movedInc = 0;
			int step = 1;
			while (remainCount > 0)
			{
				int remove = Math.Min(step, remainCount);
				HubPureMath.SplitIncForRemoval(remainInc, remainCount, remove, out take, out remain);
				Check(take + remain == remainInc, "split preserves total inc at step " + step);
				movedInc += take;
				remainInc = remain;
				remainCount -= remove;
				step++;
			}
			Check(movedInc == totalInc && remainInc == 0, "sequential splits conserve the total inc (" + movedInc + " == " + totalInc + ")");
			HubPureMath.SplitIncForRemoval(0, 10, 5, out take, out remain);
			Check(take == 0 && remain == 0, "zero inc stays zero");
			HubPureMath.SplitIncForRemoval(10, 0, 3, out take, out remain);
			Check(take == 0 && remain == 10, "zero count keeps inc untouched");
		}

		private static void PureMathFeedLevelDerivation()
		{
			Check(HubPureMath.FeedLevelFromBatch(400, 50, 10) == 8, "batch average 400/50 = 8");
			Check(HubPureMath.FeedLevelFromBatch(0, 50, 10) == 0, "zero-point batch -> 0");
			Check(HubPureMath.FeedLevelFromBatch(500, 50, 10) == 10, "batch level clamped to max");
			Check(HubPureMath.DerivedServedLevel(12, 48) == 4, "served 12 / incServed 48 -> 4");
			Check(HubPureMath.DerivedServedLevel(0, 48) == -1, "no served -> unknown");
			Check(HubPureMath.DerivedServedLevel(50, 0) == 0, "served without inc -> 0");
		}

		private static void TemplateCodeRoundTripsChineseAndEnglish()
		{
			int[] recipes = { 1, 2, 50, 0, 163, 1000000, 2306, 9 };
			string enCode = HubTemplateCodec.EncodeCode("  Circuit & Coil  ", recipes);
			Check(enCode.StartsWith(HubTemplateCodec.CodePrefix, StringComparison.Ordinal), "MHT1 prefix on en code");
			Check(HubTemplateCodec.TryDecodeCode(enCode, out HubTemplateRecord enRec, out string enErr), "decode en code: " + enErr);
			Check(enRec.Name == "Circuit & Coil", "en name trimmed");
			Check(Same(enRec.Recipes, recipes), "en recipes round-trip");

			// 24 个中文字符 = 72 字节 UTF-8（合法上限）
			string zh24 = new string('铁', 24);
			string zhCode = HubTemplateCodec.EncodeCode(zh24, recipes);
			Check(HubTemplateCodec.TryDecodeCode(zhCode, out HubTemplateRecord zhRec, out string zhErr), "decode 24 zh chars (72B): " + zhErr);
			Check(zhRec.Name == zh24 && Same(zhRec.Recipes, recipes), "24 zh chars round-trip");

			// 25 字符 / 27 中文超 80B 拒绝
			Check(!HubTemplateCodec.ValidateName(new string('铁', 27), out _, out string err27), "27 zh chars rejected");
			Check(err27 == HubTemplateCodec.ErrNameInvalid, "27 zh chars error key");
			Check(!HubTemplateCodec.ValidateName("a\nb", out _, out _), "control char newline rejected");
			Check(!HubTemplateCodec.ValidateName("   ", out _, out _), "whitespace-only name rejected");
			Check(!HubTemplateCodec.ValidateName(new string('a', 25), out _, out _), "25 ascii chars rejected");
		}

		private static void TemplateCodeToleratesWhitespaceAndNewlines()
		{
			int[] recipes = { 11, 22, 33, 44, 0, 0, 0, 55 };
			string code = HubTemplateCodec.EncodeCode("带空格换行测试", recipes);
			string messy = "  " + code.Substring(0, 12) + "\r\n  \t" + code.Substring(12, 16) + " \n " + code.Substring(28) + "  ";
			Check(HubTemplateCodec.TryDecodeCode(messy, out HubTemplateRecord rec, out string err), "decode messy whitespace code: " + err);
			Check(rec.Name == "带空格换行测试" && Same(rec.Recipes, recipes), "messy whitespace round-trip");
		}

		private static void TemplateCodeEmptyTemplateRoundTrip()
		{
			int[] empty = new int[HubTemplateCodec.SlotCount];
			Check(HubTemplateCodec.IsAllEmpty(empty), "IsAllEmpty true for 8 zeros");
			string code = HubTemplateCodec.EncodeCode("清空模板", empty);
			Check(HubTemplateCodec.TryDecodeCode(code, out HubTemplateRecord rec, out string err), "decode empty template: " + err);
			Check(HubTemplateCodec.IsAllEmpty(rec.Recipes) && Same(rec.Recipes, empty), "empty template round-trips to 8 zeros");
			int[] nonEmpty = new int[8];
			nonEmpty[7] = 1;
			Check(!HubTemplateCodec.IsAllEmpty(nonEmpty), "IsAllEmpty false when any slot > 0");
		}

		private static void TemplateCodeRejectsInvalidPayloadsAndNames()
		{
			Check(!HubTemplateCodec.TryDecodeCode("MHUB1:AAAA", out _, out string badPrefix), "reject wrong prefix");
			Check(badPrefix == HubTemplateCodec.ErrBadCode, "wrong prefix error key");
			Check(!HubTemplateCodec.TryDecodeCode("MHT1:!!!notbase64!!!", out _, out _), "reject invalid base64");

			// 错误版本
			using (MemoryStream ms = new MemoryStream())
			using (BinaryWriter w = new BinaryWriter(ms))
			{
				w.Write(new[] { (byte)'M', (byte)'H', (byte)'T', (byte)'1' });
				w.Write(2); // unsupported version
				w.Write((short)1);
				w.Write((byte)'a');
				for (int i = 0; i < 8; i++) w.Write(0);
				string badVerCode = HubTemplateCodec.CodePrefix + Convert.ToBase64String(ms.ToArray());
				Check(!HubTemplateCodec.TryDecodeCode(badVerCode, out _, out string verErr), "reject version 2");
				Check(verErr == HubTemplateCodec.ErrBadVersion, "version error key");
			}

			// 截断字节
			string valid = HubTemplateCodec.EncodeCode("ok", new int[8]);
			byte[] raw = Convert.FromBase64String(valid.Substring(HubTemplateCodec.CodePrefix.Length));
			byte[] truncated = new byte[raw.Length - 4];
			Buffer.BlockCopy(raw, 0, truncated, 0, truncated.Length);
			Check(!HubTemplateCodec.TryDecodeCode(HubTemplateCodec.CodePrefix + Convert.ToBase64String(truncated), out _, out _), "reject truncated payload");

			// 负 recipeId 与超上限 recipeId
			using (MemoryStream ms = new MemoryStream())
			using (BinaryWriter w = new BinaryWriter(ms))
			{
				w.Write(new[] { (byte)'M', (byte)'H', (byte)'T', (byte)'1' });
				w.Write(1);
				w.Write((short)1);
				w.Write((byte)'a');
				w.Write(-1);
				for (int i = 1; i < 8; i++) w.Write(0);
				Check(!HubTemplateCodec.TryDecodeCode(HubTemplateCodec.CodePrefix + Convert.ToBase64String(ms.ToArray()), out _, out _), "reject negative recipeId");
			}
			using (MemoryStream ms = new MemoryStream())
			using (BinaryWriter w = new BinaryWriter(ms))
			{
				w.Write(new[] { (byte)'M', (byte)'H', (byte)'T', (byte)'1' });
				w.Write(1);
				w.Write((short)1);
				w.Write((byte)'a');
				w.Write(HubTemplateCodec.MaxRecipeId + 1);
				for (int i = 1; i < 8; i++) w.Write(0);
				Check(!HubTemplateCodec.TryDecodeCode(HubTemplateCodec.CodePrefix + Convert.ToBase64String(ms.ToArray()), out _, out _), "reject oversized recipeId");
			}

			// 名称含控制字符
			using (MemoryStream ms = new MemoryStream())
			using (BinaryWriter w = new BinaryWriter(ms))
			{
				w.Write(new[] { (byte)'M', (byte)'H', (byte)'T', (byte)'1' });
				w.Write(1);
				w.Write((short)2);
				w.Write((byte)'a');
				w.Write((byte)0x07);
				for (int i = 0; i < 8; i++) w.Write(0);
				Check(!HubTemplateCodec.TryDecodeCode(HubTemplateCodec.CodePrefix + Convert.ToBase64String(ms.ToArray()), out _, out _), "reject control char in name");
			}
		}

		private static void TemplateLibraryRoundTripsAndBounds()
		{
			// 0 条
			using (MemoryStream ms = new MemoryStream())
			{
				HubTemplateCodec.WriteLibrary(ms, new HubTemplateRecord[0]);
				ms.Position = 0;
				var list = HubTemplateCodec.ReadLibrary(ms);
				Check(list.Count == 0, "empty library round-trip");
			}

			// 多条
			var multi = new[]
			{
				new HubTemplateRecord { Name = "铁块线圈", Recipes = new[] { 1, 2, 0, 0, 0, 0, 0, 0 }, UpdatedAtUtc = 123456789L },
				new HubTemplateRecord { Name = "Circuit Bus", Recipes = new[] { 50, 51, 52, 53, 54, 55, 56, 57 }, UpdatedAtUtc = 987654321L }
			};
			byte[] multiBytes;
			using (MemoryStream ms = new MemoryStream())
			{
				HubTemplateCodec.WriteLibrary(ms, multi);
				multiBytes = ms.ToArray();
			}
			using (MemoryStream ms = new MemoryStream(multiBytes, false))
			{
				var list = HubTemplateCodec.ReadLibrary(ms);
				Check(list.Count == 2, "multi count");
				Check(list[0].Name == "铁块线圈" && list[0].UpdatedAtUtc == 123456789L && Same(list[0].Recipes, multi[0].Recipes), "multi[0]");
				Check(list[1].Name == "Circuit Bus" && list[1].UpdatedAtUtc == 987654321L && Same(list[1].Recipes, multi[1].Recipes), "multi[1]");
			}

			// 尾随脏字节拒绝
			byte[] withGarbage = new byte[multiBytes.Length + 1];
			Buffer.BlockCopy(multiBytes, 0, withGarbage, 0, multiBytes.Length);
			withGarbage[withGarbage.Length - 1] = 0xAA;
			using (MemoryStream ms = new MemoryStream(withGarbage, false))
			{
				Expect<InvalidDataException>(() => HubTemplateCodec.ReadLibrary(ms), "trailing garbage rejected");
			}

			// 64 条上限往返
			var full = new HubTemplateRecord[HubTemplateCodec.MaxTemplates];
			for (int i = 0; i < full.Length; i++)
			{
				full[i] = new HubTemplateRecord
				{
					Name = "tpl-" + i,
					Recipes = new[] { i, 0, 0, 0, 0, 0, 0, 0 },
					UpdatedAtUtc = i + 100
				};
			}
			using (MemoryStream ms = new MemoryStream())
			{
				HubTemplateCodec.WriteLibrary(ms, full);
				ms.Position = 0;
				var list = HubTemplateCodec.ReadLibrary(ms);
				Check(list.Count == 64 && list[63].Name == "tpl-63" && list[63].Recipes[0] == 63, "64-template max round-trip");
			}

			// 65 条拒绝
			var tooMany = new HubTemplateRecord[HubTemplateCodec.MaxTemplates + 1];
			Array.Copy(full, tooMany, full.Length);
			tooMany[64] = new HubTemplateRecord { Name = "overflow", Recipes = new int[8], UpdatedAtUtc = 1 };
			using (MemoryStream ms = new MemoryStream())
			{
				Expect<ArgumentException>(() => HubTemplateCodec.WriteLibrary(ms, tooMany), "65 templates rejected on write");
			}
		}

		private static int[][] EmptyFeed()
		{
			int[][] feed = new int[HubStateCodec.SlotCount][];
			for (int i = 0; i < feed.Length; i++)
			{
				feed[i] = new int[0];
			}
			return feed;
		}

		private static byte[] Write(int[] recipes, int[] slots, int[][] feed)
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

		private static void ByteArrayToStream(byte[] source, MemoryStream target)
		{
			target.Write(source, 0, source.Length);
		}

		private static void PureMathSpeedTechCurves()
		{
			Check(HubPureMath.CompletedSpeedTechLevels(false, 1, 10000) == 0, "speed tech lv1 not started => 0 completed");
			Check(HubPureMath.CompletedSpeedTechLevels(false, 2, 10000) == 1, "speed tech lv2 in progress => 1 completed");
			Check(HubPureMath.CompletedSpeedTechLevels(false, 5, 10000) == 4, "speed tech lv5 in progress => 4 completed");
			Check(HubPureMath.CompletedSpeedTechLevels(true, 10000, 10000) == 10000, "speed tech unlocked => max completed");
			Check(HubPureMath.ComputeBaseSlotSpeedInt(0) == 10000, "0 levels => 1x slot speed");
			Check(HubPureMath.ComputeBaseSlotSpeedInt(1) == 20000, "1 level => 2x slot speed (additive +1x)");
			Check(HubPureMath.ComputeBaseSlotSpeedInt(2) == 30000, "2 levels => 3x slot speed (additive +1x)");
			Check(HubPureMath.ComputeBaseSlotSpeedInt(10000) == 100010000, "10000 levels => 10001x slot speed");
			Check(HubPureMath.SpeedTechHashNeeded(1) == 14400000L, "speed tech lv1 hash = 14.4M (matches vanilla 3904)");
			Check(HubPureMath.SpeedTechHashNeeded(2) == 28800000L, "speed tech lv2 hash = 28.8M");
			Check(HubPureMath.SpeedTechWhiteMatrices(1) == 8000L, "speed tech lv1 white cubes = 8000");
			Check(HubPureMath.SpeedTechWhiteMatrices(2) == 16000L, "speed tech lv2 white cubes = 16000");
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

		private static bool Same(int[][] a, int[][] b)
		{
			if (a == null || b == null || a.Length != b.Length)
			{
				return false;
			}
			for (int i = 0; i < a.Length; i++)
			{
				if (!Same(a[i], b[i]))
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
