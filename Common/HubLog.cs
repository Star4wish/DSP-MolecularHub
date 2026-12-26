using System;
using BepInEx.Logging;

namespace DSPMolecularHub
{
	/// <summary>
	/// 日志门面。H-H2：解除旧版 loadUsed/tuneUsed/alertUsed 的全局禁言——那些上限让除前两条外
	/// 所有警告/错误（包括数据丢失、退款失败）都静默消失。LogInfo/LogDebug 仍由 DebugOn 控制，
	/// 警告与错误始终输出。
	/// </summary>
	internal sealed class HubLog
	{
		internal static ManualLogSource Raw;

		internal static bool DebugOn
		{
			get
			{
				try
				{
					return HubWindow.DebugEnabled;
				}
				catch
				{
					return false;
				}
			}
		}

		public void LogInfo(object data)
		{
			if (Raw != null && DebugOn)
			{
				Raw.LogInfo(data);
			}
		}

		public void LogDebug(object data)
		{
			if (Raw != null && DebugOn)
			{
				Raw.LogDebug(data);
			}
		}

		/// <summary>启动/存档级关键信息，始终输出，不依赖 debug 开关。</summary>
		public void LogMessage(object data)
		{
			if (Raw != null)
			{
				Raw.LogInfo(data);
			}
		}

		/// <summary>配置/调参摘要，始终输出。</summary>
		public void LogTune(object data)
		{
			if (Raw != null)
			{
				Raw.LogInfo(data);
			}
		}

		public void LogWarning(object data)
		{
			if (Raw != null)
			{
				Raw.LogWarning(data);
			}
		}

		public void LogError(object data)
		{
			if (Raw != null)
			{
				Raw.LogError(data);
			}
		}
	}
}
