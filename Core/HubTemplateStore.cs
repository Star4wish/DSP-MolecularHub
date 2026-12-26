using System;
using System.Collections.Generic;
using System.IO;
using BepInEx;

namespace DSPMolecularHub
{
	/// <summary>
	/// 本地配方模板库（跨存档共享），存储于 BepInEx/config/org.xcm.dsp.molecularhub.templates.dat。
	/// 损坏文件只重命名备份，绝不静默删除；写入走 .tmp + Flush(true) + File.Replace 原子落盘，失败回滚内存。
	/// </summary>
	internal static class HubTemplateStore
	{
		private const string FileName = "org.xcm.dsp.molecularhub.templates.dat";

		private static readonly object Sync = new object();
		private static readonly List<HubTemplateRecord> Records = new List<HubTemplateRecord>();
		private static bool loaded;
		private static string lastWarning = "";

		internal static string StorePath => Path.Combine(Paths.ConfigPath, FileName);

		internal static string LastWarning
		{
			get
			{
				lock (Sync)
				{
					return lastWarning;
				}
			}
		}

		internal static void ClearWarning()
		{
			lock (Sync)
			{
				lastWarning = "";
			}
		}

		internal static void EnsureLoaded()
		{
			lock (Sync)
			{
				if (loaded)
				{
					return;
				}
				loaded = true;
				Records.Clear();
				string path = StorePath;
				if (!File.Exists(path))
				{
					return;
				}
				try
				{
					using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
					{
						List<HubTemplateRecord> read = HubTemplateCodec.ReadLibrary(fs);
						Records.AddRange(read);
					}
				}
				catch (Exception ex)
				{
					string backupPath = BuildCorruptBackupPath(path);
					try
					{
						File.Move(path, backupPath);
						lastWarning = HubText.TF("molecularHubTplCorruptBackup", Path.GetFileName(backupPath));
						Plugin.Log.LogWarning($"[template] 模板库损坏（{ex.Message}），已备份至：{backupPath}");
					}
					catch (Exception moveEx)
					{
						lastWarning = HubText.TF("molecularHubTplIoFail", moveEx.Message);
						Plugin.Log.LogError($"[template] 模板库损坏且备份失败：{moveEx.Message}");
					}
					Records.Clear();
				}
			}
		}

		internal static List<HubTemplateRecord> GetAll()
		{
			EnsureLoaded();
			lock (Sync)
			{
				List<HubTemplateRecord> copy = new List<HubTemplateRecord>(Records.Count);
				for (int i = 0; i < Records.Count; i++)
				{
					copy.Add(Records[i].Clone());
				}
				return copy;
			}
		}

		internal static bool ExistsByName(string name)
		{
			EnsureLoaded();
			if (string.IsNullOrEmpty(name))
			{
				return false;
			}
			string trimmed = name.Trim();
			lock (Sync)
			{
				return FindIndexUnlocked(trimmed) >= 0;
			}
		}

		internal static bool SaveOrOverwrite(string rawName, int[] recipes, bool overwrite, out bool conflict, out string error)
		{
			conflict = false;
			error = "";
			if (DSPGame.IsMenuDemo)
			{
				error = HubText.T("molecularHubTplMenuDemoBlocked");
				return false;
			}
			if (!HubTemplateCodec.ValidateName(rawName, out string name, out string nameErrKey))
			{
				error = HubText.T(nameErrKey);
				return false;
			}
			int[] normalizedRecipes = new int[HubTemplateCodec.SlotCount];
			if (recipes != null)
			{
				for (int i = 0; i < HubTemplateCodec.SlotCount && i < recipes.Length; i++)
				{
					int rid = recipes[i];
					if (rid < 0 || rid > HubTemplateCodec.MaxRecipeId)
					{
						error = HubText.T(HubTemplateCodec.ErrCorrupt);
						return false;
					}
					normalizedRecipes[i] = rid;
				}
			}

			EnsureLoaded();
			lock (Sync)
			{
				int existingIdx = FindIndexUnlocked(name);
				if (existingIdx >= 0 && !overwrite)
				{
					conflict = true;
					return false;
				}
				if (existingIdx < 0 && Records.Count >= HubTemplateCodec.MaxTemplates)
				{
					error = HubText.T(HubTemplateCodec.ErrLimit);
					return false;
				}

				List<HubTemplateRecord> snapshot = CloneListUnlocked();
				HubTemplateRecord next = new HubTemplateRecord
				{
					Name = name,
					Recipes = normalizedRecipes,
					UpdatedAtUtc = DateTime.UtcNow.Ticks
				};
				if (existingIdx >= 0)
				{
					Records.RemoveAt(existingIdx);
				}
				Records.Insert(0, next);

				if (!TryPersistAtomicUnlocked(out error))
				{
					Records.Clear();
					Records.AddRange(snapshot);
					return false;
				}
				return true;
			}
		}

		internal static bool Delete(string name, out string error)
		{
			error = "";
			if (DSPGame.IsMenuDemo)
			{
				error = HubText.T("molecularHubTplMenuDemoBlocked");
				return false;
			}
			EnsureLoaded();
			lock (Sync)
			{
				int idx = FindIndexUnlocked(name);
				if (idx < 0)
				{
					return true;
				}
				List<HubTemplateRecord> snapshot = CloneListUnlocked();
				Records.RemoveAt(idx);
				if (!TryPersistAtomicUnlocked(out error))
				{
					Records.Clear();
					Records.AddRange(snapshot);
					return false;
				}
				return true;
			}
		}

		private static int FindIndexUnlocked(string name)
		{
			if (string.IsNullOrEmpty(name))
			{
				return -1;
			}
			for (int i = 0; i < Records.Count; i++)
			{
				if (string.Equals(Records[i].Name, name, StringComparison.OrdinalIgnoreCase))
				{
					return i;
				}
			}
			return -1;
		}

		private static List<HubTemplateRecord> CloneListUnlocked()
		{
			List<HubTemplateRecord> copy = new List<HubTemplateRecord>(Records.Count);
			for (int i = 0; i < Records.Count; i++)
			{
				copy.Add(Records[i].Clone());
			}
			return copy;
		}

		private static bool TryPersistAtomicUnlocked(out string error)
		{
			error = "";
			string path = StorePath;
			string dir = Path.GetDirectoryName(path);
			string tmp = path + ".tmp";
			string bak = path + ".bak";
			try
			{
				if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
				{
					Directory.CreateDirectory(dir);
				}
				using (FileStream fs = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None))
				{
					HubTemplateCodec.WriteLibrary(fs, Records);
					fs.Flush(flushToDisk: true);
				}
				if (File.Exists(path))
				{
					try
					{
						File.Replace(tmp, path, bak);
					}
					catch
					{
						if (File.Exists(bak))
						{
							try { File.Delete(bak); } catch { }
						}
						try { File.Move(path, bak); } catch { File.Delete(path); }
						File.Move(tmp, path);
					}
				}
				else
				{
					File.Move(tmp, path);
				}
				return true;
			}
			catch (Exception ex)
			{
				try
				{
					if (File.Exists(tmp))
					{
						File.Delete(tmp);
					}
				}
				catch
				{
				}
				error = HubText.TF("molecularHubTplIoFail", ex.Message);
				Plugin.Log.LogError("[template] 写入模板库失败：" + ex.Message);
				return false;
			}
		}

		private static string BuildCorruptBackupPath(string path)
		{
			string stamp = DateTime.UtcNow.ToString("yyyyMMddHHmmss");
			string candidate = path + ".corrupt-" + stamp;
			int suffix = 1;
			while (File.Exists(candidate))
			{
				candidate = path + ".corrupt-" + stamp + "-" + suffix;
				suffix++;
			}
			return candidate;
		}
	}
}
