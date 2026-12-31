using System;
using System.Globalization;
using System.IO;
using System.Text;

namespace DSPMolecularHub
{
	/// <summary>
	/// 日志/调试辅助。调试总闸由 DSPCore Options 的 Diagnostics/debug 控制（默认关闭，修改后即时生效）。
	/// 快照写盘（hub-debug.json）只在 Debug 构建里存在；Release 只保留下面三个字符串辅助方法。
	/// </summary>
	internal static class HubDebug
	{
#if DEBUG
		/// <summary>每多少「驱动 tick」（每次 GameTick 的 prefix/postfix 各一次）写一份快照。</summary>
		internal const int SnapshotEveryDriveTicks = 300;

		private static long driveTicks;

		private static bool pendingSnapshot;

		private static int writeFailures;

		public static bool Enabled => HotTune.Debug;

		public static string SnapshotPath
		{
			get
			{
				try
				{
					return Path.Combine(Plugin.PluginDir, "hub-debug.json");
				}
				catch
				{
					return "hub-debug.json";
				}
			}
		}

		public static void RequestSnapshot()
		{
			pendingSnapshot = true;
		}

		/// <summary>由 Patches.DriveHubs 每 tick 调用一次。</summary>
		public static void Drive()
		{
			if (!HotTune.Debug)
			{
				pendingSnapshot = false;
				return;
			}
			driveTicks++;
			if (!pendingSnapshot && driveTicks % SnapshotEveryDriveTicks != 1)
			{
				return;
			}
			pendingSnapshot = false;
			try
			{
				WriteSnapshot();
				writeFailures = 0;
			}
			catch (Exception ex)
			{
				writeFailures++;
				if (writeFailures <= 3)
				{
					Plugin.Log.LogWarning("[dbg] 写枢纽调试快照失败（第 " + writeFailures + " 次）：" + ex.Message);
				}
			}
		}

		public static void WriteSnapshot()
		{
			if (!HotTune.Debug)
			{
				return;
			}
			StringBuilder sb = new StringBuilder(16384);
			BuildJson(sb);
			string text = SnapshotPath;
			File.WriteAllText(text, sb.ToString(), new UTF8Encoding(false));
			Plugin.Log.LogDebug("[dbg] 枢纽调试快照 -> " + text + "（" + sb.Length + " 字节，" + HubRegistry.All.Count + " 台枢纽）");
		}

		private static void BuildJson(StringBuilder sb)
		{
			sb.Append("{\"version\":\"").Append(HubConst.VERSION).Append("\",\"build\":\"").Append(HubConst.BuildStamp).Append("\",\"storageMode\":").Append(HubConst.StorageMode ? "true" : "false");
			sb.Append(",\"hubs\":[");
			var all = HubRegistry.All;
			bool first = true;
			for (int i = 0; i < all.Count; i++)
			{
				HubComponent hub = all[i];
				if (hub == null || hub.entityId <= 0)
				{
					continue;
				}
				if (!first)
				{
					sb.Append(',');
				}
				first = false;
				try
				{
					hub.AppendDebugJson(sb);
				}
				catch (Exception ex)
				{
					sb.Append("{\"entityId\":").Append(hub.entityId).Append(",\"error\":\"").Append(Escape(ex.Message)).Append("\"}");
				}
			}
			sb.Append("]}");
		}
#endif

		internal static void AppendIntArray(StringBuilder sb, int[] array)
		{
			if (array == null)
			{
				sb.Append("null");
				return;
			}
			sb.Append('[');
			for (int i = 0; i < array.Length; i++)
			{
				if (i > 0)
				{
					sb.Append(',');
				}
				sb.Append(array[i]);
			}
			sb.Append(']');
		}

		internal static void AppendFloat(StringBuilder sb, float value)
		{
			sb.Append(value.ToString("R", CultureInfo.InvariantCulture));
		}

		internal static string Escape(string s)
		{
			if (string.IsNullOrEmpty(s))
			{
				return "";
			}
			StringBuilder stringBuilder = new StringBuilder(s.Length + 8);
			foreach (char c in s)
			{
				switch (c)
				{
				case '"':
					stringBuilder.Append("\\\"");
					break;
				case '\\':
					stringBuilder.Append("\\\\");
					break;
				case '\n':
					stringBuilder.Append("\\n");
					break;
				case '\r':
					stringBuilder.Append("\\r");
					break;
				case '\t':
					stringBuilder.Append("\\t");
					break;
				default:
					if (c < ' ')
					{
						stringBuilder.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
					}
					else
					{
						stringBuilder.Append(c);
					}
					break;
				}
			}
			return stringBuilder.ToString();
		}
	}
}
