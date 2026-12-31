namespace DSPMolecularHub
{
	/// <summary>
	/// 玩法层的强类型读取门面。真正的配置存储、.cfg 持久化与原版设置页都由
	/// <see cref="ModConfig"/> 的 DSPCore OptionsSection 完成；这里只做无效数值兜底，
	/// 保留既有调用点语义。旧的 hot-tune.txt 文件轮询已删除。
	/// </summary>
	internal static class HotTune
	{
		public static bool TickEnabled => ModConfig.TickEnabled.Value;

		public static int HoldMul => ModConfig.EffectiveHoldMul;

		public static int HoldFloor => ModConfig.EffectiveHoldFloor;

		public static bool CopyPaste => ModConfig.CopyPaste.Value;

		public static bool AnimFix => ModConfig.AnimFix.Value;

		public static bool PowerFix => ModConfig.PowerFix.Value;

		public static bool Stack => ModConfig.Stack.Value;

		public static bool Debug => ModConfig.Debug.Value;

#if DEBUG
		public static bool SelfTest => ModConfig.SelfTest.Value;

		public static bool ProbeAnim => ModConfig.ProbeAnim.Value;

		public static bool ProbeIns => ModConfig.ProbeIns.Value;

		public static bool ProbeStats => ModConfig.ProbeStats.Value;
#endif

		/// <summary>历史调参键 drive=vanilla：当前版本槽位速度始终走原版槽位驱动。</summary>
		public static bool VanillaDrive => true;
	}
}
