using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;

namespace DSPMolecularHub
{
	internal static class HotTune
	{
		/// <summary>全局调试总闸：debug=1 打开后统一启用详细日志、自检探针与枢纽状态快照。</summary>
		public static bool Debug;

		public static bool TickEnabled = true;

		public static bool VanillaDrive = true;

		public static bool Rebalance = true;

		public static bool Chain = true;

		public static int HoldMul = 4;

		public static int HoldFloor = 4;

		public static int ProductCap = 60;

		public static int ChainReserve = 4;

		public static bool ExportIntermediates = true;

		public static int SlotSpeedInt = 10000;

		public static int BusCap = 2000;

		public static int RequestMul = 4;

		public static int RequestFloor = 50;

		public static bool InsertFix = true;

		public static bool CopyPaste = true;

		public static bool AnimFix = true;

		public static bool PowerFix = false;

		public static bool ProbeAnim = false;

		public static bool ProbeIns = false;

		public static bool ProbeStats = false;

		/// <summary>P0 自检开关：自动在本地行星建一台枢纽并投料观察（见 HubSelfTest）。</summary>
		public static bool SelfTest = false;

		/// <summary>P5：是否给枢纽 prefabDesc 打开多层堆叠（multiLevel/lapJoint）。默认开，stack=0 可关闭。</summary>
		public static bool Stack = true;

		private static DateTime lastWriteUtc = DateTime.MinValue;

		private static DateTime nextPollUtc = DateTime.MinValue;

		private static bool firstPoll = true;

		private static bool absentLogged;

		public static string FilePath => Path.Combine(Plugin.PluginDir, "hot-tune.txt");

		public static void Poll()
		{
			DateTime utcNow = DateTime.UtcNow;
			if (utcNow < nextPollUtc)
			{
				return;
			}
			nextPollUtc = utcNow.AddMilliseconds(250.0);
			try
			{
				if (!File.Exists(FilePath))
				{
					if (!absentLogged)
					{
						absentLogged = true;
						Plugin.Log.LogTune("[hot-tune] 未发现 " + FilePath + " —— 使用编译期默认值；写入该文件即可在线调参，无需重启游戏。");
					}
					return;
				}
				DateTime lastWriteTimeUtc = File.GetLastWriteTimeUtc(FilePath);
				if (firstPoll || !(lastWriteTimeUtc == lastWriteUtc))
				{
					lastWriteUtc = lastWriteTimeUtc;
					bool first = firstPoll;
					firstPoll = false;
					Apply(File.ReadAllLines(FilePath), first);
				}
			}
			catch (Exception ex)
			{
				Plugin.Log.LogWarning("[hot-tune] 读取失败：" + ex.Message);
			}
		}

		private static void Apply(string[] lines, bool first)
		{
			List<string> list = new List<string>();
			List<string> list2 = new List<string>();
			for (int i = 0; i < lines.Length; i++)
			{
				string text = lines[i];
				if (text == null)
				{
					continue;
				}
				text = text.Trim();
				if (text.Length == 0 || text[0] == '#' || text[0] == ';')
				{
					continue;
				}
				int num = text.IndexOf('=');
				if (num <= 0)
				{
					continue;
				}
				string text2 = text.Substring(0, num).Trim().ToLowerInvariant();
				string text3 = text.Substring(num + 1).Trim();
				if (text3.Length == 0)
				{
					continue;
				}
				bool v;
				int v2;
				switch (text2)
				{
				case "tick":
					if (TryBool(text3, out v) && v != TickEnabled)
					{
						TickEnabled = v;
						list.Add("tick=" + (int)(v ? 1 : 0));
					}
					break;
				case "debug":
					if (TryBool(text3, out v) && v != Debug)
					{
						Debug = v;
						HubWindow.DebugEnabled = v;
						list.Add("debug=" + (int)(v ? 1 : 0));
						if (v)
						{
							HubDebug.RequestSnapshot();
						}
						Plugin.Log.LogInfo(v ? "[dbg] 调试总闸已打开：详细日志 + 自检探针 + 每 300 tick 写枢纽状态快照。" : "[dbg] 调试总闸已关闭。");
					}
					break;
				case "selftest":
					if (TryBool(text3, out v) && v != SelfTest)
					{
						SelfTest = v;
						list.Add("selftest=" + (int)(v ? 1 : 0));
						Plugin.Log.LogInfo(v ? "[P0-TEST] 自检已打开：将在本地行星自动建造一台枢纽并投料观察。" : "[P0-TEST] 自检已关闭。");
					}
					break;
				case "drive":
					if (TryDrive(text3, out v) && v != VanillaDrive)
					{
						VanillaDrive = v;
						list.Add("drive=" + (v ? "vanilla" : "mod"));
					}
					break;
				case "rebalance":
					if (TryBool(text3, out v) && v != Rebalance)
					{
						Rebalance = v;
						list.Add("rebalance=" + (int)(v ? 1 : 0));
					}
					break;
				case "chain":
					if (TryBool(text3, out v) && v != Chain)
					{
						Chain = v;
						list.Add("chain=" + (int)(v ? 1 : 0));
					}
					break;
				case "holdmul":
					if (TryInt(text3, out v2) && v2 > 0 && v2 != HoldMul)
					{
						HoldMul = v2;
						list.Add("holdMul=" + v2);
					}
					break;
				case "holdfloor":
					if (TryInt(text3, out v2) && v2 >= 0 && v2 != HoldFloor)
					{
						HoldFloor = v2;
						list.Add("holdFloor=" + v2);
					}
					break;
				case "productcap":
					if (TryInt(text3, out v2) && v2 > 0 && v2 != ProductCap)
					{
						ProductCap = v2;
						list.Add("productCap=" + v2);
					}
					break;
				case "chainreserve":
					if (TryInt(text3, out v2) && v2 > 0 && v2 != ChainReserve)
					{
						ChainReserve = v2;
						list.Add("chainReserve=" + v2);
					}
					break;
				case "exportintermediates":
					if (TryBool(text3, out v) && v != ExportIntermediates)
					{
						ExportIntermediates = v;
						list.Add("exportIntermediates=" + (int)(v ? 1 : 0));
					}
					break;
				case "slotspeed":
					if (TryInt(text3, out v2) && v2 > 0 && v2 != SlotSpeedInt)
					{
						SlotSpeedInt = v2;
						list.Add("slotSpeed=" + v2);
					}
					break;
				case "buscap":
					if (TryInt(text3, out v2) && v2 > 0 && v2 != BusCap)
					{
						BusCap = v2;
						list.Add("busCap=" + v2);
					}
					break;
				case "requestmul":
					if (TryInt(text3, out v2) && v2 > 0 && v2 != RequestMul)
					{
						RequestMul = v2;
						list.Add("requestMul=" + v2);
					}
					break;
				case "requestfloor":
					if (TryInt(text3, out v2) && v2 >= 0 && v2 != RequestFloor)
					{
						RequestFloor = v2;
						list.Add("requestFloor=" + v2);
					}
					break;
				case "animfix":
					if (TryBool(text3, out v) && v != AnimFix)
					{
						AnimFix = v;
						list.Add("animFix=" + (int)(v ? 1 : 0));
					}
					break;
				case "copypaste":
					if (TryBool(text3, out v) && v != CopyPaste)
					{
						CopyPaste = v;
						list.Add("copypaste=" + (int)(v ? 1 : 0));
					}
					break;
				case "powerfix":
					if (TryBool(text3, out v) && v != PowerFix)
					{
						PowerFix = v;
						list.Add("powerFix=" + (int)(v ? 1 : 0));
					}
					break;
				case "probeanim":
					if (TryBool(text3, out v) && v != ProbeAnim)
					{
						ProbeAnim = v;
						list.Add("probeAnim=" + (int)(v ? 1 : 0));
					}
					break;
				case "probeins":
					if (TryBool(text3, out v) && v != ProbeIns)
					{
						ProbeIns = v;
						list.Add("probeIns=" + (int)(v ? 1 : 0));
					}
					break;
				case "probestats":
					if (TryBool(text3, out v) && v != ProbeStats)
					{
						ProbeStats = v;
						list.Add("probeStats=" + (int)(v ? 1 : 0));
					}
					break;
				case "insertfix":
				case "stackfix":
					if (TryBool(text3, out v) && v != InsertFix)
					{
						InsertFix = v;
						list.Add("insertfix=" + (int)(v ? 1 : 0));
					}
					break;
				case "stack":
					if (TryBool(text3, out v) && v != Stack)
					{
						Stack = v;
						list.Add("stack=" + (int)(v ? 1 : 0));
					}
					break;
				default:
					list2.Add(text2);
					break;
				}
			}
			string text4 = string.Format("tick={0} debug={1} drive={2} rebalance={3} chain={4} holdMul={5} holdFloor={6} productCap={7} chainReserve={8} exportIntermediates={9} slotSpeed={10} busCap={11} requestMul={12} requestFloor={13} animFix={14} powerFix={15} probeAnim={16} probeIns={17} probeStats={18} copypaste={19} stack={20}", TickEnabled ? 1 : 0, Debug ? 1 : 0, VanillaDrive ? "vanilla" : "mod", Rebalance ? 1 : 0, Chain ? 1 : 0, HoldMul, HoldFloor, ProductCap, ChainReserve, ExportIntermediates ? 1 : 0, SlotSpeedInt, BusCap, RequestMul, RequestFloor, AnimFix ? 1 : 0, PowerFix ? 1 : 0, ProbeAnim ? 1 : 0, ProbeIns ? 1 : 0, ProbeStats ? 1 : 0, CopyPaste ? 1 : 0, Stack ? 1 : 0);
			if (first)
			{
				HubWindow.DebugEnabled = Debug;
				Plugin.Log.LogTune("[hot-tune] 已加载 " + FilePath + " -> " + text4);
			}
			else if (list.Count > 0)
			{
				Plugin.Log.LogInfo("[hot-tune] 在线更新（无需重启游戏）：" + string.Join(", ", list.ToArray()) + " | 当前 " + text4);
			}
			if (list2.Count > 0)
			{
				Plugin.Log.LogInfo("[hot-tune] 忽略未知键：" + string.Join(", ", list2.ToArray()));
			}
		}

		private static bool TryInt(string s, out int v)
		{
			return int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out v);
		}

		private static bool TryBool(string s, out bool v)
		{
			v = false;
			if (s == "1" || s.Equals("true", StringComparison.OrdinalIgnoreCase) || s.Equals("on", StringComparison.OrdinalIgnoreCase))
			{
				v = true;
				return true;
			}
			if (s == "0" || s.Equals("false", StringComparison.OrdinalIgnoreCase) || s.Equals("off", StringComparison.OrdinalIgnoreCase))
			{
				v = false;
				return true;
			}
			return false;
		}

		private static bool TryDrive(string s, out bool vanilla)
		{
			vanilla = false;
			if (s.Equals("vanilla", StringComparison.OrdinalIgnoreCase))
			{
				vanilla = true;
				return true;
			}
			if (s.Equals("mod", StringComparison.OrdinalIgnoreCase))
			{
				vanilla = false;
				return true;
			}
			return TryBool(s, out vanilla);
		}
	}
}
