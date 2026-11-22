using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using UnityEngine;

namespace DSPMolecularHub
{
	internal static class HubSaveStore
	{
		[Serializable]
		internal class PlanetSection
		{
			public int planetIndex = -1;

			public string key = "";

			public List<HubRegistry.HubSave> hubs = new List<HubRegistry.HubSave>();
		}

		[Serializable]
		internal class TrailerFile
		{
			public int version = 5;

			// 0.2.2：JsonUtility 会**静默丢弃“嵌套类的 List”**（本 MOD 从 v1 起尾块一直是
			// {"version":N}，planets 全丢，枢纽配置其实从来没真正进过存档）。所以 v5 改成纯
			// 扁平数组：只用 int[]/string[]，JsonUtility 一定能序列化/反序列化。
			//   planets：每个星球段一行（planetIndex/key 对齐）
			//   hubs   ：每台枢纽一行；recipes/slotPoolIds 每台 8 个、feedLevels 每台 64 个
			public int[] planetIndex = new int[0];
			public string[] key = new string[0];

			public int[] hubPlanetIndex = new int[0];
			public int[] hubEntityId = new int[0];
			public int[] hubRecipes = new int[0];
			public int[] hubSlotPoolIds = new int[0];
			public int[] hubFeedLevels = new int[0];
			public int[] hubBusLen = new int[0];
			public int[] hubBusItems = new int[0];
			public int[] hubBusCounts = new int[0];

			internal int SectionCount => ((planetIndex != null) ? planetIndex.Length : 0);

			private int FindSection(int sectionPlanetIndex)
			{
				if (planetIndex == null)
				{
					return -1;
				}
				for (int i = 0; i < planetIndex.Length; i++)
				{
					if (planetIndex[i] == sectionPlanetIndex)
					{
						return i;
					}
				}
				return -1;
			}

			private static T[] Grow<T>(T[] source, int extra)
			{
				int num = ((source != null) ? source.Length : 0);
				T[] array = new T[num + extra];
				if (num > 0)
				{
					Array.Copy(source, array, num);
				}
				return array;
			}

			/// <summary>删掉某个星球段的全部数据（保存时先删后加，避免同一星球重复段）。</summary>
			internal void RemoveSection(int sectionPlanetIndex)
			{
				int num = FindSection(sectionPlanetIndex);
				if (num < 0)
				{
					return;
				}
				List<int> list = new List<int>(planetIndex);
				List<string> list2 = new List<string>(key ?? new string[0]);
				list.RemoveAt(num);
				if (num < list2.Count)
				{
					list2.RemoveAt(num);
				}
				planetIndex = list.ToArray();
				key = list2.ToArray();

				// 重建 hub 行：只保留别的星球
				List<int> hi = new List<int>();
				List<int> he = new List<int>();
				List<int> hr = new List<int>();
				List<int> hp = new List<int>();
				List<int> hf = new List<int>();
				List<int> hn = new List<int>();
				List<int> hb = new List<int>();
				List<int> hc = new List<int>();
				int busOffset = 0;
				int hubCount = ((hubEntityId != null) ? hubEntityId.Length : 0);
				for (int i = 0; i < hubCount; i++)
				{
					int len = ((hubBusLen != null && i < hubBusLen.Length) ? hubBusLen[i] : 0);
					if (hubPlanetIndex[i] == sectionPlanetIndex)
					{
						busOffset += len;
						continue;
					}
					hi.Add(hubPlanetIndex[i]);
					he.Add(hubEntityId[i]);
					for (int j = 0; j < 8; j++)
					{
						hr.Add(((hubRecipes != null && i * 8 + j < hubRecipes.Length) ? hubRecipes[i * 8 + j] : 0));
						hp.Add(((hubSlotPoolIds != null && i * 8 + j < hubSlotPoolIds.Length) ? hubSlotPoolIds[i * 8 + j] : 0));
					}
					for (int k = 0; k < 64; k++)
					{
						hf.Add(((hubFeedLevels != null && i * 64 + k < hubFeedLevels.Length) ? hubFeedLevels[i * 64 + k] : (-1)));
					}
					hn.Add(len);
					for (int m = 0; m < len; m++)
					{
						hb.Add(((hubBusItems != null && busOffset + m < hubBusItems.Length) ? hubBusItems[busOffset + m] : 0));
						hc.Add(((hubBusCounts != null && busOffset + m < hubBusCounts.Length) ? hubBusCounts[busOffset + m] : 0));
					}
					busOffset += len;
				}
				hubPlanetIndex = hi.ToArray();
				hubEntityId = he.ToArray();
				hubRecipes = hr.ToArray();
				hubSlotPoolIds = hp.ToArray();
				hubFeedLevels = hf.ToArray();
				hubBusLen = hn.ToArray();
				hubBusItems = hb.ToArray();
				hubBusCounts = hc.ToArray();
			}

			/// <summary>追加一个星球段（含其全部枢纽行）。</summary>
			internal void AppendSection(PlanetSection section)
			{
				if (section == null)
				{
					return;
				}
				int num = SectionCount;
				int[] array = Grow(planetIndex, 1);
				string[] array2 = Grow(key, 1);
				array[num] = section.planetIndex;
				array2[num] = ((section.key != null) ? section.key : "");
				planetIndex = array;
				key = array2;

				int hubCount = ((section.hubs != null) ? section.hubs.Count : 0);
				int num2 = ((hubEntityId != null) ? hubEntityId.Length : 0);
				int num3 = ((hubBusItems != null) ? hubBusItems.Length : 0);
				hubPlanetIndex = Grow(hubPlanetIndex, hubCount);
				hubEntityId = Grow(hubEntityId, hubCount);
				hubRecipes = Grow(hubRecipes, hubCount * 8);
				hubSlotPoolIds = Grow(hubSlotPoolIds, hubCount * 8);
				hubFeedLevels = Grow(hubFeedLevels, hubCount * 64);
				hubBusLen = Grow(hubBusLen, hubCount);
				for (int i = 0; i < hubCount; i++)
				{
					HubRegistry.HubSave hubSave = section.hubs[i];
					int num4 = num2 + i;
					hubPlanetIndex[num4] = section.planetIndex;
					hubEntityId[num4] = ((hubSave != null) ? hubSave.entityId : 0);
					for (int j = 0; j < 8; j++)
					{
						hubRecipes[num4 * 8 + j] = ((hubSave != null && hubSave.recipes != null && j < hubSave.recipes.Length) ? hubSave.recipes[j] : 0);
						hubSlotPoolIds[num4 * 8 + j] = ((hubSave != null && hubSave.slotPoolIds != null && j < hubSave.slotPoolIds.Length) ? hubSave.slotPoolIds[j] : 0);
					}
					for (int k = 0; k < 64; k++)
					{
						hubFeedLevels[num4 * 64 + k] = ((hubSave != null && hubSave.feedLevels != null && k < hubSave.feedLevels.Length) ? hubSave.feedLevels[k] : (-1));
					}
					int num5 = ((hubSave != null && hubSave.busItems != null) ? hubSave.busItems.Length : 0);
					hubBusLen[num4] = num5;
					hubBusItems = Grow(hubBusItems, num5);
					hubBusCounts = Grow(hubBusCounts, num5);
					for (int m = 0; m < num5; m++)
					{
						hubBusItems[num3 + m] = hubSave.busItems[m];
						hubBusCounts[num3 + m] = ((hubSave.busCounts != null && m < hubSave.busCounts.Length) ? hubSave.busCounts[m] : 0);
					}
					num3 += num5;
				}
			}

			/// <summary>把某个星球段的扁平行还原成运行期结构；没有该段返回 null。</summary>
			internal PlanetSection BuildSection(int sectionPlanetIndex)
			{
				int num = FindSection(sectionPlanetIndex);
				if (num < 0)
				{
					return null;
				}
				PlanetSection planetSection = new PlanetSection();
				planetSection.planetIndex = sectionPlanetIndex;
				planetSection.key = ((key != null && num < key.Length) ? key[num] : "");
				int busOffset = 0;
				int hubCount = ((hubEntityId != null) ? hubEntityId.Length : 0);
				for (int i = 0; i < hubCount; i++)
				{
					int num2 = ((hubBusLen != null && i < hubBusLen.Length) ? hubBusLen[i] : 0);
					if (hubPlanetIndex == null || i >= hubPlanetIndex.Length || hubPlanetIndex[i] != sectionPlanetIndex)
					{
						busOffset += num2;
						continue;
					}
					HubRegistry.HubSave hubSave = new HubRegistry.HubSave();
					hubSave.entityId = hubEntityId[i];
					hubSave.recipes = new int[8];
					hubSave.slotPoolIds = new int[8];
					hubSave.feedLevels = new int[64];
					for (int j = 0; j < 8; j++)
					{
						hubSave.recipes[j] = ((hubRecipes != null && i * 8 + j < hubRecipes.Length) ? hubRecipes[i * 8 + j] : 0);
						hubSave.slotPoolIds[j] = ((hubSlotPoolIds != null && i * 8 + j < hubSlotPoolIds.Length) ? hubSlotPoolIds[i * 8 + j] : 0);
					}
					for (int k = 0; k < 64; k++)
					{
						hubSave.feedLevels[k] = ((hubFeedLevels != null && i * 64 + k < hubFeedLevels.Length) ? hubFeedLevels[i * 64 + k] : (-1));
					}
					hubSave.busItems = new int[num2];
					hubSave.busCounts = new int[num2];
					for (int m = 0; m < num2; m++)
					{
						hubSave.busItems[m] = ((hubBusItems != null && busOffset + m < hubBusItems.Length) ? hubBusItems[busOffset + m] : 0);
						hubSave.busCounts[m] = ((hubBusCounts != null && busOffset + m < hubBusCounts.Length) ? hubBusCounts[busOffset + m] : 0);
					}
					busOffset += num2;
					planetSection.hubs.Add(hubSave);
				}
				return planetSection;
			}
		}

		private const string TrailerMagic = "MHUBTRL1";

		private const int TrailerScanWindow = 4194304;

		private const int HeaderLengthOffset = 6;

		private static TrailerFile pending;

		private static string pendingPath;

		private static TrailerFile loaded;

		private static string loadedPath;

		internal static bool HasPending => pending != null;

		internal static string SaveFilePath(string saveName)
		{
			try
			{
				if (string.IsNullOrEmpty(saveName))
				{
					return null;
				}
				string text = (GameSave.AllowRecursive ? saveName.ValidPathedFileName() : saveName.ValidFileName());
				return GameConfig.gameSaveFolder + text + GameSave.saveExt;
			}
			catch (Exception ex)
			{
				Plugin.Log.LogWarning("解析存档路径失败：" + ex.Message);
				return null;
			}
		}

		internal static void BeginLoad(string saveName)
		{
			pending = null;
			pendingPath = null;
			loaded = null;
			loadedPath = null;
			try
			{
				string text = SaveFilePath(saveName);
				if (!string.IsNullOrEmpty(text) && File.Exists(text))
				{
					TrailerFile trailerFile = ReadTrailer(text);
					if (trailerFile != null && trailerFile.SectionCount != 0)
					{
						pending = trailerFile;
						pendingPath = text;
						loaded = trailerFile;
						loadedPath = text;
						Plugin.Log.LogDebug($"存档附加数据已读到：{trailerFile.SectionCount} 个星球段，version={trailerFile.version}（{Path.GetFileName(text)}）。");
					}
				}
			}
			catch (Exception ex)
			{
				Plugin.Log.LogWarning("读取存档附加数据失败：" + ex.Message);
			}
		}

		internal static void EndLoad()
		{
			if (pending != null)
			{
				Plugin.Log.LogDebug($"读档附加数据解析完成：{pending.SectionCount} 个星球段。");
			}
		}

		internal static PlanetSection PendingSection(int planetIndex)
		{
			if (pending == null && !string.IsNullOrEmpty(pendingPath))
			{
				pending = ReadTrailer(pendingPath);
			}
			if (pending == null || pending.SectionCount == 0)
			{
				return null;
			}
			return pending.BuildSection(planetIndex);
		}

		internal static bool SaveTrailer(string savePath, PlanetSection section)
		{
			if (string.IsNullOrEmpty(savePath) || section == null)
			{
				return false;
			}
			try
			{
				if (!File.Exists(savePath))
				{
					return false;
				}
				TrailerFile trailerFile = ((loaded != null && loadedPath == savePath) ? loaded : (ReadTrailer(savePath) ?? new TrailerFile()));
				// 0.2.2：v5 = 纯扁平数组（JSON 里不再有嵌套类 List），先删同星球旧段再追加。
				trailerFile.RemoveSection(section.planetIndex);
				trailerFile.AppendSection(section);
				trailerFile.version = 5;
				string text = JsonUtility.ToJson(trailerFile);
				if (string.IsNullOrEmpty(text))
				{
					return false;
				}
				Plugin.Log.LogDebug($"[save] 附加数据序列化：{section.hubs?.Count ?? 0} 台枢纽，{text.Length} 字符，version={trailerFile.version}");
				bool flag = AppendTrailer(savePath, text);
				if (flag)
				{
					loaded = trailerFile;
					loadedPath = savePath;
					pending = null;
				}
				return flag;
			}
			catch (Exception ex)
			{
				Plugin.Log.LogWarning("写入存档附加数据失败：" + ex.Message);
				return false;
			}
		}

		private static bool AppendTrailer(string path, string json)
		{
			byte[] bytes = Encoding.UTF8.GetBytes(json);
			byte[] bytes2 = Encoding.ASCII.GetBytes("MHUBTRL1");
			byte[] bytes3 = BitConverter.GetBytes(bytes.Length);
			using FileStream fileStream = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.Read);
			long length = fileStream.Length;
			if (length <= 14)
			{
				return false;
			}
			byte[] array = new byte[8];
			fileStream.Seek(6L, SeekOrigin.Begin);
			if (fileStream.Read(array, 0, 8) != 8)
			{
				return false;
			}
			if (BitConverter.ToInt64(array, 0) != length)
			{
				return false;
			}
			fileStream.Seek(length, SeekOrigin.Begin);
			fileStream.Write(bytes, 0, bytes.Length);
			fileStream.Write(bytes3, 0, 4);
			fileStream.Write(bytes2, 0, bytes2.Length);
			long length2 = fileStream.Length;
			byte[] bytes4 = BitConverter.GetBytes(length2);
			fileStream.Seek(6L, SeekOrigin.Begin);
			fileStream.Write(bytes4, 0, 8);
			fileStream.Flush(flushToDisk: true);
			bool flag = false;
			try
			{
				fileStream.Seek(length2 - 12, SeekOrigin.Begin);
				byte[] array2 = new byte[12];
				if (fileStream.Read(array2, 0, 12) == 12)
				{
					bool flag2 = true;
					for (int i = 0; i < 8; i++)
					{
						if (array2[4 + i] != bytes2[i])
						{
							flag2 = false;
							break;
						}
					}
					int num = BitConverter.ToInt32(array2, 0);
					fileStream.Seek(6L, SeekOrigin.Begin);
					byte[] array3 = new byte[8];
					fileStream.Read(array3, 0, 8);
					long num2 = BitConverter.ToInt64(array3, 0);
					flag = flag2 && num == bytes.Length && num2 == length2;
				}
			}
			catch
			{
				flag = false;
			}
			if (!flag)
			{
				try
				{
					fileStream.Seek(6L, SeekOrigin.Begin);
					fileStream.Write(array, 0, 8);
					fileStream.SetLength(length);
					fileStream.Flush(flushToDisk: true);
				}
				catch
				{
				}
				Plugin.Log.LogWarning("存档附加数据写入后自校验失败，已回滚（存档本身未受影响）。");
				return false;
			}
			return true;
		}

		private static TrailerFile ReadTrailer(string path)
		{
			try
			{
				using FileStream fileStream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
				long length = fileStream.Length;
				if (length < 21)
				{
					return null;
				}
				int num = (int)Math.Min(4194304L, length);
				long offset = length - num;
				byte[] array = new byte[num];
				fileStream.Seek(offset, SeekOrigin.Begin);
				int i;
				int num2;
				for (i = 0; i < num; i += num2)
				{
					num2 = fileStream.Read(array, i, num - i);
					if (num2 <= 0)
					{
						break;
					}
				}
				if (i != num)
				{
					return null;
				}
				byte[] bytes = Encoding.ASCII.GetBytes("MHUBTRL1");
				for (int num3 = num - bytes.Length; num3 >= 12; num3--)
				{
					bool flag = true;
					for (int j = 0; j < bytes.Length; j++)
					{
						if (array[num3 + j] != bytes[j])
						{
							flag = false;
							break;
						}
					}
					if (!flag)
					{
						continue;
					}
					int num4 = num3 - 4;
					if (num4 < 0)
					{
						continue;
					}
					int num5 = BitConverter.ToInt32(array, num4);
					int num6 = num4 - num5;
					if (num5 <= 0 || num6 < 0)
					{
						continue;
					}
					string text;
					try
					{
						text = Encoding.UTF8.GetString(array, num6, num5);
					}
					catch
					{
						continue;
					}
					if (text.Length != 0 && text[0] == '{')
					{
						TrailerFile trailerFile;
						try
						{
							trailerFile = JsonUtility.FromJson<TrailerFile>(text);
						}
						catch
						{
							continue;
						}
						if (trailerFile != null)
						{
							return trailerFile;
						}
					}
				}
				return null;
			}
			catch (Exception ex)
			{
				Plugin.Log.LogDebug("未读到存档附加数据（当作旧存档）：" + ex.Message);
				return null;
			}
		}
	}
}
