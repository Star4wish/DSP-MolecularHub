using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace DSPMolecularHub
{
	internal sealed class HubTemplateRecord
	{
		public string Name;
		public int[] Recipes;
		public long UpdatedAtUtc;

		public HubTemplateRecord Clone()
		{
			int[] copy = new int[HubTemplateCodec.SlotCount];
			if (Recipes != null)
			{
				int len = Math.Min(copy.Length, Recipes.Length);
				Array.Copy(Recipes, copy, len);
			}
			return new HubTemplateRecord
			{
				Name = Name ?? "",
				Recipes = copy,
				UpdatedAtUtc = UpdatedAtUtc
			};
		}
	}

	/// <summary>
	/// 纯托管、零 Unity/游戏依赖的配方模板编解码器（供离线单测与模组共用）。
	/// 交换码格式（小端 + Base64）：MHT1: + Base64("MHT1" | version=1 int32 | nameLen int16 | nameUtf8 | recipes[8] int32)
	/// 本地库格式（小端）："MHTF" | version=1 int32 | count int32 | record*(nameLen int16 | nameUtf8 | recipes[8] int32 | updatedAtUtc int64)
	/// </summary>
	internal static class HubTemplateCodec
	{
		public const string CodePrefix = "MHT1:";
		public const int CodeVersion = 1;
		public const int SlotCount = 8;
		public const int MaxNameChars = 24;
		public const int MaxNameUtf8Bytes = 80;
		public const int MaxRecipeId = 1000000;
		public const int MaxCodePayloadBytes = 256;

		public const int FileVersion = 1;
		public const int MaxTemplates = 64;
		public const int MaxFileBytes = 16384;

		public const string ErrBadCode = "molecularHubTplBadCode";
		public const string ErrBadVersion = "molecularHubTplBadVersion";
		public const string ErrCorrupt = "molecularHubTplCorrupt";
		public const string ErrNameInvalid = "molecularHubTplNameInvalid";
		public const string ErrLimit = "molecularHubTplLimit";

		private static readonly byte[] CodeMagic = { (byte)'M', (byte)'H', (byte)'T', (byte)'1' };
		private static readonly byte[] FileMagic = { (byte)'M', (byte)'H', (byte)'T', (byte)'F' };
		private static readonly UTF8Encoding StrictUtf8 = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

		public static bool IsAllEmpty(int[] recipes)
		{
			if (recipes == null)
			{
				return true;
			}
			for (int i = 0; i < SlotCount && i < recipes.Length; i++)
			{
				if (recipes[i] > 0)
				{
					return false;
				}
			}
			return true;
		}

		public static bool ValidateName(string rawName, out string normalized, out string errorKey)
		{
			normalized = "";
			errorKey = "";
			if (rawName == null)
			{
				errorKey = ErrNameInvalid;
				return false;
			}
			string trimmed = rawName.Trim();
			if (trimmed.Length < 1 || trimmed.Length > MaxNameChars)
			{
				errorKey = ErrNameInvalid;
				return false;
			}
			for (int i = 0; i < trimmed.Length; i++)
			{
				if (char.IsControl(trimmed[i]))
				{
					errorKey = ErrNameInvalid;
					return false;
				}
			}
			int byteCount;
			try
			{
				byteCount = StrictUtf8.GetByteCount(trimmed);
			}
			catch
			{
				errorKey = ErrNameInvalid;
				return false;
			}
			if (byteCount < 1 || byteCount > MaxNameUtf8Bytes)
			{
				errorKey = ErrNameInvalid;
				return false;
			}
			normalized = trimmed;
			return true;
		}

		public static string EncodeCode(string name, int[] recipes)
		{
			if (!ValidateName(name, out string normalized, out string errorKey))
			{
				throw new ArgumentException("Invalid template name: " + errorKey, nameof(name));
			}
			ValidateRecipesStrict(recipes);

			byte[] nameBytes = StrictUtf8.GetBytes(normalized);
			int payloadLen = 4 + 4 + 2 + nameBytes.Length + SlotCount * 4;
			if (payloadLen > MaxCodePayloadBytes)
			{
				throw new ArgumentException("Template payload exceeds max byte limit", nameof(name));
			}

			using (MemoryStream ms = new MemoryStream(payloadLen))
			using (BinaryWriter writer = new BinaryWriter(ms, StrictUtf8, leaveOpen: true))
			{
				writer.Write(CodeMagic);
				writer.Write(CodeVersion);
				writer.Write((short)nameBytes.Length);
				writer.Write(nameBytes);
				for (int i = 0; i < SlotCount; i++)
				{
					writer.Write(recipes[i]);
				}
				writer.Flush();
				return CodePrefix + Convert.ToBase64String(ms.ToArray(), Base64FormattingOptions.None);
			}
		}

		public static bool TryDecodeCode(string rawCode, out HubTemplateRecord record, out string errorKey)
		{
			record = null;
			errorKey = ErrBadCode;
			if (string.IsNullOrEmpty(rawCode))
			{
				return false;
			}

			// 兼容聊天软件自动换行与空白字符
			StringBuilder sb = new StringBuilder(rawCode.Length);
			for (int i = 0; i < rawCode.Length; i++)
			{
				char c = rawCode[i];
				if (!char.IsWhiteSpace(c))
				{
					sb.Append(c);
				}
			}
			string compact = sb.ToString();
			if (!compact.StartsWith(CodePrefix, StringComparison.Ordinal))
			{
				errorKey = ErrBadCode;
				return false;
			}

			string b64 = compact.Substring(CodePrefix.Length);
			if (b64.Length == 0 || b64.Length > ((MaxCodePayloadBytes + 2) / 3) * 4 + 4)
			{
				errorKey = ErrCorrupt;
				return false;
			}

			byte[] payload;
			try
			{
				payload = Convert.FromBase64String(b64);
			}
			catch
			{
				errorKey = ErrBadCode;
				return false;
			}

			const int minPayload = 4 + 4 + 2 + SlotCount * 4;
			if (payload.Length < minPayload || payload.Length > MaxCodePayloadBytes)
			{
				errorKey = ErrCorrupt;
				return false;
			}

			try
			{
				using (MemoryStream ms = new MemoryStream(payload, writable: false))
				using (BinaryReader reader = new BinaryReader(ms, StrictUtf8, leaveOpen: true))
				{
					byte[] magic = reader.ReadBytes(4);
					if (!BytesEqual(magic, CodeMagic))
					{
						errorKey = ErrBadCode;
						return false;
					}
					int version = reader.ReadInt32();
					if (version != CodeVersion)
					{
						errorKey = ErrBadVersion;
						return false;
					}
					short nameLen = reader.ReadInt16();
					if (nameLen < 1 || nameLen > MaxNameUtf8Bytes)
					{
						errorKey = ErrCorrupt;
						return false;
					}
					int expectedLength = 4 + 4 + 2 + nameLen + SlotCount * 4;
					if (payload.Length != expectedLength)
					{
						errorKey = ErrCorrupt;
						return false;
					}
					byte[] nameBytes = reader.ReadBytes(nameLen);
					if (nameBytes.Length != nameLen)
					{
						errorKey = ErrCorrupt;
						return false;
					}
					string decodedName = StrictUtf8.GetString(nameBytes);
					if (!ValidateName(decodedName, out string normalized, out string nameErr))
					{
						errorKey = nameErr;
						return false;
					}
					int[] recipes = new int[SlotCount];
					for (int i = 0; i < SlotCount; i++)
					{
						int rid = reader.ReadInt32();
						if (rid < 0 || rid > MaxRecipeId)
						{
							errorKey = ErrCorrupt;
							return false;
						}
						recipes[i] = rid;
					}
					if (ms.Position != ms.Length)
					{
						errorKey = ErrCorrupt;
						return false;
					}
					record = new HubTemplateRecord
					{
						Name = normalized,
						Recipes = recipes,
						UpdatedAtUtc = DateTime.UtcNow.Ticks
					};
					errorKey = "";
					return true;
				}
			}
			catch (DecoderFallbackException)
			{
				errorKey = ErrCorrupt;
				return false;
			}
			catch
			{
				errorKey = ErrCorrupt;
				return false;
			}
		}

		public static void WriteLibrary(Stream stream, IList<HubTemplateRecord> records)
		{
			if (stream == null)
			{
				throw new ArgumentNullException(nameof(stream));
			}
			if (records == null)
			{
				throw new ArgumentNullException(nameof(records));
			}
			if (records.Count > MaxTemplates)
			{
				throw new ArgumentException("Template count exceeds max limit " + MaxTemplates, nameof(records));
			}

			using (MemoryStream buffer = new MemoryStream(256))
			using (BinaryWriter writer = new BinaryWriter(buffer, StrictUtf8, leaveOpen: true))
			{
				writer.Write(FileMagic);
				writer.Write(FileVersion);
				writer.Write(records.Count);
				for (int i = 0; i < records.Count; i++)
				{
					HubTemplateRecord rec = records[i];
					if (rec == null)
					{
						throw new ArgumentException("Null template record at index " + i, nameof(records));
					}
					if (!ValidateName(rec.Name, out string normalized, out string errKey))
					{
						throw new ArgumentException("Invalid template name at index " + i + ": " + errKey, nameof(records));
					}
					ValidateRecipesStrict(rec.Recipes);
					byte[] nameBytes = StrictUtf8.GetBytes(normalized);
					writer.Write((short)nameBytes.Length);
					writer.Write(nameBytes);
					for (int s = 0; s < SlotCount; s++)
					{
						writer.Write(rec.Recipes[s]);
					}
					writer.Write(rec.UpdatedAtUtc);
				}
				writer.Flush();
				if (buffer.Length > MaxFileBytes)
				{
					throw new InvalidDataException("Template library exceeds max file size " + MaxFileBytes);
				}
				buffer.Position = 0;
				buffer.CopyTo(stream);
			}
		}

		public static List<HubTemplateRecord> ReadLibrary(Stream stream)
		{
			if (stream == null)
			{
				throw new ArgumentNullException(nameof(stream));
			}
			byte[] allBytes = ReadBoundedBytes(stream, MaxFileBytes);
			if (allBytes.Length < 12)
			{
				throw new InvalidDataException("Template library too short");
			}
			using (MemoryStream ms = new MemoryStream(allBytes, writable: false))
			using (BinaryReader reader = new BinaryReader(ms, StrictUtf8, leaveOpen: true))
			{
				byte[] magic = reader.ReadBytes(4);
				if (!BytesEqual(magic, FileMagic))
				{
					throw new InvalidDataException("Invalid template library magic");
				}
				int version = reader.ReadInt32();
				if (version != FileVersion)
				{
					throw new InvalidDataException("Unsupported template library version: " + version);
				}
				int count = reader.ReadInt32();
				if (count < 0 || count > MaxTemplates)
				{
					throw new InvalidDataException("Invalid template count: " + count);
				}
				List<HubTemplateRecord> list = new List<HubTemplateRecord>(count);
				for (int i = 0; i < count; i++)
				{
					if (ms.Length - ms.Position < 2)
					{
						throw new InvalidDataException("Truncated template name length");
					}
					short nameLen = reader.ReadInt16();
					if (nameLen < 1 || nameLen > MaxNameUtf8Bytes)
					{
						throw new InvalidDataException("Invalid template name length: " + nameLen);
					}
					int recordBytes = nameLen + SlotCount * 4 + 8;
					if (ms.Length - ms.Position < recordBytes)
					{
						throw new InvalidDataException("Truncated template record");
					}
					byte[] nameBytes = reader.ReadBytes(nameLen);
					string name;
					try
					{
						name = StrictUtf8.GetString(nameBytes);
					}
					catch (DecoderFallbackException ex)
					{
						throw new InvalidDataException("Invalid UTF-8 in template name", ex);
					}
					if (!ValidateName(name, out string normalized, out string errKey))
					{
						throw new InvalidDataException("Invalid template name in library: " + errKey);
					}
					int[] recipes = new int[SlotCount];
					for (int s = 0; s < SlotCount; s++)
					{
						int rid = reader.ReadInt32();
						if (rid < 0 || rid > MaxRecipeId)
						{
							throw new InvalidDataException("Out-of-range recipe id: " + rid);
						}
						recipes[s] = rid;
					}
					long updatedAt = reader.ReadInt64();
					list.Add(new HubTemplateRecord
					{
						Name = normalized,
						Recipes = recipes,
						UpdatedAtUtc = updatedAt
					});
				}
				if (ms.Position != ms.Length)
				{
					throw new InvalidDataException("Trailing bytes detected in template library");
				}
				return list;
			}
		}

		private static void ValidateRecipesStrict(int[] recipes)
		{
			if (recipes == null || recipes.Length != SlotCount)
			{
				throw new ArgumentException("Recipes array must have length " + SlotCount, nameof(recipes));
			}
			for (int i = 0; i < SlotCount; i++)
			{
				if (recipes[i] < 0 || recipes[i] > MaxRecipeId)
				{
					throw new ArgumentException($"Recipe id out of range at slot {i}: {recipes[i]}", nameof(recipes));
				}
			}
		}

		private static bool BytesEqual(byte[] a, byte[] b)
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

		private static byte[] ReadBoundedBytes(Stream stream, int maxBytes)
		{
			if (stream.CanSeek && stream.Length - stream.Position > maxBytes)
			{
				throw new InvalidDataException("Template library exceeds max file size " + maxBytes);
			}
			using (MemoryStream ms = new MemoryStream())
			{
				byte[] chunk = new byte[1024];
				int total = 0;
				while (true)
				{
					int read = stream.Read(chunk, 0, chunk.Length);
					if (read <= 0)
					{
						break;
					}
					total += read;
					if (total > maxBytes)
					{
						throw new InvalidDataException("Template library exceeds max file size " + maxBytes);
					}
					ms.Write(chunk, 0, read);
				}
				return ms.ToArray();
			}
		}
	}
}
