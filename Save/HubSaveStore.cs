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
			public int version = 3;

			public List<PlanetSection> planets = new List<PlanetSection>();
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
					if (trailerFile != null && trailerFile.planets != null && trailerFile.planets.Count != 0)
					{
						pending = trailerFile;
						pendingPath = text;
						loaded = trailerFile;
						loadedPath = text;
						Plugin.Log.LogInfo($"存档附加数据已读到：{trailerFile.planets.Count} 个星球段，version={trailerFile.version}（{Path.GetFileName(text)}）。");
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
			if (pending != null && pending.planets != null)
			{
				Plugin.Log.LogInfo($"读档附加数据解析完成：{pending.planets.Count} 个星球段。");
			}
		}

		internal static PlanetSection PendingSection(int planetIndex)
		{
			if (pending == null && !string.IsNullOrEmpty(pendingPath))
			{
				pending = ReadTrailer(pendingPath);
			}
			if (pending == null || pending.planets == null)
			{
				return null;
			}
			for (int i = 0; i < pending.planets.Count; i++)
			{
				PlanetSection planetSection = pending.planets[i];
				if (planetSection != null && planetSection.planetIndex == planetIndex)
				{
					return planetSection;
				}
			}
			return null;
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
				if (trailerFile.planets == null)
				{
					trailerFile.planets = new List<PlanetSection>();
				}
				trailerFile.planets.RemoveAll((PlanetSection x) => x != null && (x.planetIndex == section.planetIndex || (x.key == section.key && section.key.Length > 0)));
				trailerFile.planets.Add(section);
				trailerFile.version = 3;
				string text = JsonUtility.ToJson(trailerFile);
				if (string.IsNullOrEmpty(text))
				{
					return false;
				}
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
				Plugin.Log.LogInfo("未读到存档附加数据（当作旧存档）：" + ex.Message);
				return null;
			}
		}
	}
}
