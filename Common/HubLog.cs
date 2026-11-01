using System;
using BepInEx.Logging;

namespace DSPMolecularHub
{
	internal sealed class HubLog
	{
		internal static ManualLogSource Raw;

		private static int loadUsed;

		private static int tuneUsed;

		private static int alertUsed;

		private const int LoadCap = 2;

		private const int TuneCap = 1;

		private const int AlertCap = 2;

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

		public void LogMessage(object data)
		{
			if (Raw != null && (DebugOn || loadUsed < 2))
			{
				loadUsed++;
				Raw.LogInfo(data);
			}
		}

		public void LogTune(object data)
		{
			if (Raw != null && (DebugOn || tuneUsed < 1))
			{
				tuneUsed++;
				Raw.LogInfo(data);
			}
		}

		public void LogWarning(object data)
		{
			if (Raw != null && (DebugOn || alertUsed < 2))
			{
				alertUsed++;
				Raw.LogWarning(data);
			}
		}

		public void LogError(object data)
		{
			if (Raw != null && (DebugOn || alertUsed < 2))
			{
				alertUsed++;
				Raw.LogError(data);
			}
		}
	}
}
