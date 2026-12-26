using System;
using DSPCore;

namespace DSPMolecularHub
{
	/// <summary>
	/// 全部可调参数由 DSPCore OptionsSection 托管：强类型 OptionEntry、独立的 BepInEx .cfg，
	/// 并显示在原版「设置 → 模组设置 → 分子装配枢纽」页。旧的 hot-tune.txt 轮询已移除。
	/// 除 stack / copypaste 只在启动期读取外，其余参数修改后即时生效。
	/// </summary>
	internal static class ModConfig
	{
		internal static OptionEntry<bool> TickEnabled;
		internal static OptionEntry<int> HoldMul;
		internal static OptionEntry<int> HoldFloor;
		internal static OptionEntry<bool> Stack;
		internal static OptionEntry<bool> CopyPaste;
		internal static OptionEntry<bool> AnimFix;
		internal static OptionEntry<bool> PowerFix;
		internal static OptionEntry<string> ExtraRecipeTypes;

		internal static OptionEntry<bool> Debug;
		internal static OptionEntry<bool> SelfTest;
		internal static OptionEntry<bool> ProbeAnim;
		internal static OptionEntry<bool> ProbeIns;
		internal static OptionEntry<bool> ProbeStats;
		private static IDisposable _debugChangedSubscription;

		internal static void Init(ModContext mod)
		{
			OptionSection general = mod.OptionsSection("General").ShowInSettings();
			TickEnabled = general.BindBool("tick", true, "总开关。关闭 = 就地冻结枢纽生产驱动（不取料/不出货），重新打开即可恢复；即时生效。");
			HoldMul = general.BindInt("holdmul", 4, "槽位单次取料上限 = 单次需求件数 × 该倍数（与 holdfloor 取大者）；必须大于 0，无效值回退为 4。");
			HoldFloor = general.BindInt("holdfloor", 4, "槽位单次取料上限的下限（件）；必须大于等于 0，无效值回退为 4。");

			OptionSection compat = mod.OptionsSection("Compatibility").ShowInSettings();
			Stack = compat.BindBool("stack", true, "允许枢纽 prefab 写入原版多层堆叠字段（层高 5）。0 = 回到单层；只在启动加载时读取一次，改动后需重启游戏。");
			CopyPaste = compat.BindBool("copypaste", true, "启用配方复制/粘贴（Shift 复制建筑、< > 剪贴板、蓝图预建造）。关闭后本会话不注册 DSPCore 蓝图配方块；只在启动加载时读取一次，改动后需重启游戏。");
			AnimFix = compat.BindBool("animfix", true, "渲染前把枢纽实体动画归一为单倍速（修同一实体多组件导致的 8~9 倍速与标志闪烁）；即时生效。");
			PowerFix = compat.BindBool("powerfix", false, "把枢纽耗电按「任一槽正在工作」稳定写成工作/待机功率；即时生效。");
			ExtraRecipeTypes = compat.BindString("extraRecipeTypes", "", "额外允许的 ERecipeType 数值白名单（逗号分隔，如 5,6），用于兼容 DSP-PyPort 等自定义配方类型；默认只允许原版制造/化工/精炼/冶炼。改动后需重启游戏。");
			// 0.3.0：修复旧判定把所有原版四类都拒绝的问题，并按配置键放行第三方配方类型。
			HubConst.ConfigureExtraRecipeTypes(ExtraRecipeTypes.Value);

			// 诊断项同样通过 DSPCore Options 托管，但默认不显示在玩家设置页，避免误触自检建造。
			OptionSection diagnostics = mod.OptionsSection("Diagnostics");
			Debug = diagnostics.BindBool("debug", false, "打开详细日志、自检探针与枢纽状态快照（hub-debug.json）。")
				.DisplayName("调试日志与探针")
				.Order(100)
				.CanReset(true)
				.ShowInSettings();
			SelfTest = diagnostics.BindBool("selftest", false, "开发自检：自动在本地行星建一台枢纽并投料观察。默认关闭。");
			ProbeAnim = diagnostics.BindBool("probeanim", false, "开发探针：输出枢纽实体动画归一化采样。");
			ProbeIns = diagnostics.BindBool("probeins", false, "开发探针：输出分拣器/需求绑定采样。");
			ProbeStats = diagnostics.BindBool("probestats", false, "开发探针：输出工厂生产统计采样。");

			// 与旧 hot-tune 的 debug 开关一致：初始化和变更时把状态同步给 UI/探针。
			HubWindow.DebugEnabled = Debug.Value;
			_debugChangedSubscription = Debug.OnChanged(OnDebugChanged);

			Plugin.Log.LogTune("[config] DSPCore Options 已加载 -> " + Describe());
		}

		private static void OnDebugChanged(bool enabled)
		{
			HubWindow.DebugEnabled = enabled;
			if (enabled)
			{
				HubDebug.RequestSnapshot();
				Plugin.Log.LogDebug("[dbg] 调试总闸已打开：详细日志 + 自检探针 + 每 300 tick 写枢纽状态快照。");
			}
		}

		internal static void Shutdown()
		{
			IDisposable subscription = _debugChangedSubscription;
			_debugChangedSubscription = null;
			if (subscription != null)
			{
				try
				{
					subscription.Dispose();
				}
				catch (Exception)
				{
				}
			}
		}

		internal static int EffectiveHoldMul
		{
			get
			{
				int v = HoldMul.Value;
				return v > 0 ? v : 4;
			}
		}

		internal static int EffectiveHoldFloor
		{
			get
			{
				int v = HoldFloor.Value;
				return v >= 0 ? v : 4;
			}
		}

		private static string Describe()
		{
			return string.Format("tick={0} debug={1} selftest={2} stack={3} holdmul={4} holdfloor={5} copypaste={6} animfix={7} powerfix={8} extraRecipeTypes={9}",
				TickEnabled.Value ? 1 : 0, Debug.Value ? 1 : 0, SelfTest.Value ? 1 : 0, Stack.Value ? 1 : 0,
				EffectiveHoldMul, EffectiveHoldFloor, CopyPaste.Value ? 1 : 0, AnimFix.Value ? 1 : 0, PowerFix.Value ? 1 : 0,
				ExtraRecipeTypes.Value ?? "");
		}
	}
}
