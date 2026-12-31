using System;
using System.Collections.Generic;
using System.Reflection;
using System.Text;
using DSPCore;
using HarmonyLib;

namespace DSPMolecularHub
{
	internal static class HubText
	{
		// [key, zh-CN, en-US]
		private static readonly Dictionary<string, string[]> Table = new Dictionary<string, string[]>
		{
			{ "molecularHubName", new[] { "分子装配枢纽", "Molecular Assembly Hub" } },
			{ "molecularHubNameRecipe", new[] { "分子装配枢纽", "Molecular Assembly Hub" } },
			{ "molecularHubRecipeDesc", new[] { "分子装配枢纽", "Molecular Assembly Hub" } },
			{ "molecularHubDesc", new[] { "把八道工序折叠进一台建筑：八个配方槽共用一条分子级内部总线，任一槽的产物无需传送带即可被其它槽直接取用，八条工序并行运行。", "Folds eight production steps into one building. The eight recipe slots share a molecular-level internal bus: any slot's product feeds the other slots directly, without belts — eight processes run in parallel." } },
			{ "molecularHubTechDesc", new[] { "分子装配把宏观的物流问题降维成微观的搬运问题：分子筛先把原料拆解成分子单元，分子轨道再携带这些单元在八个装配腔之间转移、就位、键合，产物在同一腔内直接进入下一道工序。通道本身即分子级，因此不需要传送带。", "Molecular assembly reduces macro logistics to micro transport: molecular sieves break feedstock into molecular units, and molecular orbitals carry them between eight assembly chambers to be positioned and bonded. A product passes into the next step within the same chamber — the channel itself is molecular, so no belts are needed." } },
			{ "molecularHubTechConclusion", new[] { "解锁：分子装配枢纽——用分子轨道取代传送带，把八道工序装进一台机器。", "Unlocks: Molecular Assembly Hub — replacing belts with molecular orbitals to fit eight processes into one machine." } },
			{ "molecularHubSpeedTechName", new[] { "分子装配加速", "Molecular Assembly Speed" } },
			{ "molecularHubSpeedTechDesc", new[] { "通过超导分子轨道相位调谐与多腔共振同步，提升分子装配枢纽内部各装配腔的反应与传输速率。每一级研发使分子装配枢纽的每个配方槽位制造速度加算提升 +1×（1× → 2× → 3× …）。", "Tunes superconducting molecular orbital phase and multi-chamber resonance to accelerate reaction and transfer inside the Molecular Assembly Hub. Each level additively increases every recipe slot's manufacturing speed by +1x (1x -> 2x -> 3x ...)." } },
			{ "molecularHubSpeedTechConclusion", new[] { "分子装配枢纽每个槽位的制造速度加算提升 +1×。", "Molecular Assembly Hub slot manufacturing speed increased by +1x (additive)." } },
			{ "molecularHubSpeedTechUnlockFunc", new[] { "+1× 分子装配枢纽槽位制造速度", "+1x Molecular Hub slot speed" } },
			{ "molecularHubCopyMessage", new[] { "已复制分子装配枢纽的 8 条槽位配方", "Copied 8 slot recipes of the Molecular Assembly Hub" } },
			{ "molecularHubPasteMessage", new[] { "已粘贴 8 条槽位配方到分子装配枢纽", "Pasted 8 slot recipes to the Molecular Assembly Hub" } },

			// 顶栏与导航
			{ "molecularHubTabSlots", new[] { "槽位控制台", "Slot Console" } },
			{ "molecularHubTabInventory", new[] { "库存与分配", "Inventory & Grids" } },
			{ "molecularHubTabTemplates", new[] { "配方模板", "Templates" } },
			{ "molecularHubBtnStorage", new[] { "60格仓库", "60-Slot Storage" } },
			{ "molecularHubStorageBadge", new[] { "仓 {0}/{1} 格", "Grid {0}/{1}" } },
			{ "molecularHubStorageTip", new[] { "打开原版 60 格仓库界面", "Open the vanilla 60-slot storage window" } },
			{ "molecularHubPowerUnknown", new[] { "功率 --", "Power --" } },
			{ "molecularHubFooterSlots", new[] { "单击或右键卡片选中 · 点图标/双击选择配方 · 「60格仓库」常驻联动", "Click/right-click card to select · Click icon/double-click to pick recipe · Storage stays linked" } },
			{ "molecularHubFooterInventory", new[] { "60 格共享仓库实时分配视图 · 内部链式标签仅作只读展示", "Live 60-grid shared storage allocation · Internal chain tags are read-only" } },
			{ "molecularHubFooterTemplates", new[] { "模板跨存档保存在 BepInEx/config · 支持 MHT1: 交换码导入导出", "Templates persist across saves in BepInEx/config · Supports MHT1: share codes" } },
			{ "molecularHubFooterRate", new[] { "60Hz 驱动 · 10Hz UI 刷新", "60Hz sim · 10Hz UI" } },
			{ "molecularHubConfirm", new[] { "确定", "Confirm" } },
			{ "molecularHubCancel", new[] { "取消", "Cancel" } },
			{ "molecularHubClose", new[] { "关闭", "Close" } },

			// 按钮与增产模式
			{ "molecularHubBtnClearAll", new[] { "清空全部", "Clear all" } },
			{ "molecularHubBtnClearSlot", new[] { "清空槽位", "Clear slot" } },
			{ "molecularHubBtnChangeRecipe", new[] { "更换配方", "Change recipe" } },
			{ "molecularHubBtnPickRecipe", new[] { "选择配方", "Choose recipe" } },
			{ "molecularHubBtnApplyTemplate", new[] { "套用模板", "Use template" } },
			{ "molecularHubBtnSaveTemplate", new[] { "+ 存为模板", "+ Save template" } },
			{ "molecularHubBtnAllExtra", new[] { "全额外产出", "All extra" } },
			{ "molecularHubBtnAllSpeed", new[] { "全生产加速", "All speed" } },
			{ "molecularHubModeExtra", new[] { "额外产出", "Extra products" } },
			{ "molecularHubModeSpeed", new[] { "生产加速", "Production speed" } },
			{ "molecularHubModeOnlySpeed", new[] { "该配方仅支持生产加速", "This recipe only supports speed mode" } },
			{ "molecularHubModeNextBatch", new[] { "增产策略已切换，下一批生效", "Mode switched; applies to next batch" } },
			{ "molecularHubModeBatchUpdated", new[] { "已切换 {0} 个槽位至「{1}」", "Switched {0} slot(s) to {1}" } },
			{ "molecularHubModeBatchNoChange", new[] { "没有需要切换的槽位", "No slots needed switching" } },

			// 状态与胶囊
			{ "molecularHubStatusRunning", new[] { "运转", "Running" } },
			{ "molecularHubStatusMissing", new[] { "缺料", "Missing input" } },
			{ "molecularHubStatusFull", new[] { "满仓", "Output full" } },
			{ "molecularHubStatusNoPower", new[] { "未供电", "No power" } },
			{ "molecularHubStatusEmpty", new[] { "空槽", "Empty" } },
			{ "molecularHubPillMissing", new[] { "缺料 {0}", "Missing {0}" } },
			{ "molecularHubPillFull", new[] { "满仓 {0}", "Full {0}" } },
			{ "molecularHubPillNoPower", new[] { "未供电 {0}", "No power {0}" } },
			{ "molecularHubPillTip", new[] { "点击跳转至首个该状态槽位", "Jump to the first slot in this state" } },
			{ "molecularHubClearAllConfirm", new[] { "将清空 {0} 个槽位配方，槽内缓存与旧配方独占库存按增产点数退回玩家。确认？", "Clear {0} slot recipes? Buffered items and old-recipe stock will be refunded with points." } },
			{ "molecularHubClearDone", new[] { "配方已清空", "Recipes cleared" } },
			{ "molecularHubSlotNotReady", new[] { "槽位组件尚未就绪", "Slot component is not ready" } },
			{ "molecularHubSlotRecipeRejected", new[] { "分子装配枢纽不接受该类型配方", "This recipe type is not supported by the hub" } },
			{ "molecularHubSlotRecipeApplyFail", new[] { "无法套用配方：{0}", "Cannot apply recipe: {0}" } },

			// 视图 A：槽位控制台与检查器
			{ "molecularHubSlotsTitle", new[] { "配方槽位", "Recipe Slots" } },
			{ "molecularHubSlotsConfigured", new[] { "{0} / 8 已配置", "{0} / 8 configured" } },
			{ "molecularHubSlotLabel", new[] { "槽位 #{0}", "Slot #{0}" } },
			{ "molecularHubSlotEmptyHint", new[] { "点击「+」或右侧选择配方", "Click + or choose on the right" } },
			{ "molecularHubSlotNoInc", new[] { "无增产", "No spray" } },
			{ "molecularHubSlotEmptyGuide", new[] { "该槽位尚未配置配方", "No recipe assigned to this slot" } },
			{ "molecularHubSlotEmptyGuideSub", new[] { "选择配方后将自动分配仓库筛选格并开始驱动", "Assign a recipe to auto-allocate storage grids" } },
			{ "molecularHubSlotCycleInfo", new[] { "周期 {0:0.0}s · 槽速 {1:0.0}×", "Cycle {0:0.0}s · Speed {1:0.0}×" } },
			{ "molecularHubSlotModeTitle", new[] { "增产策略", "Proliferator Mode" } },
			{ "molecularHubSlotNextBatchHint", new[] { "下一批生效", "Next batch" } },
			{ "molecularHubSlotExtraBarLabel", new[] { "额外产出", "Extra" } },
			{ "molecularHubSlotFeedLevel", new[] { "喂入等级", "Feed level" } },
			{ "molecularHubSlotLastOutput", new[] { "最近产物", "Last output" } },
			{ "molecularHubSlotPointsFormat", new[] { "{0}★", "{0}★" } },
			{ "molecularHubSlotPointsZero", new[] { "0 点", "0 pt" } },
			{ "molecularHubSlotNoneDash", new[] { "—", "—" } },
			{ "molecularHubSlotInputsTitle", new[] { "输入原料（{0} 种）", "Inputs ({0})" } },
			{ "molecularHubSlotInputsMissing", new[] { "{0} 项缺料", "{0} missing" } },
			{ "molecularHubSlotInputsOk", new[] { "备料充足", "Sufficient" } },
			{ "molecularHubSlotProductsTitle", new[] { "产物输出", "Outputs" } },
			{ "molecularHubSlotPerBatch", new[] { "×{0}/批", "×{0}/batch" } },
			{ "molecularHubSlotServedShort", new[] { "备 {0}/{1}", "Buf {0}/{1}" } },
			{ "molecularHubSlotStockShort", new[] { "仓 {0}", "St {0}" } },
			{ "molecularHubSlotBackShort", new[] { "积 {0}", "Q {0}" } },
			{ "molecularHubSlotIconTip", new[] { "左键选择/更换配方", "Left-click to pick/change recipe" } },
			{ "molecularHubSlotEmptyCardTitle", new[] { "空槽", "Empty" } },

			// 配方类型名
			{ "molecularHubTypeAssemble", new[] { "制造", "Assemble" } },
			{ "molecularHubTypeChemical", new[] { "化工", "Chemical" } },
			{ "molecularHubTypeRefine", new[] { "精炼", "Refine" } },
			{ "molecularHubTypeSmelt", new[] { "冶炼", "Smelt" } },
			{ "molecularHubTypeOther", new[] { "其它", "Other" } },

			// 视图 B：库存与分配
			{ "molecularHubInvAllocTitle", new[] { "60 格共享仓库分配", "Shared 60-Grid Allocation" } },
			{ "molecularHubInvAllocOk", new[] { "分配正常", "Allocation OK" } },
			{ "molecularHubInvAllocFail", new[] { "分配失败：{0}", "Allocation failed: {0}" } },
			{ "molecularHubInvLegendInput", new[] { "输入筛选 {0} 格", "Input {0}" } },
			{ "molecularHubInvLegendProduct", new[] { "产物筛选 {0} 格", "Product {0}" } },
			{ "molecularHubInvLegendReserved", new[] { "预留缓冲 {0} 格", "Reserved {0}" } },
			{ "molecularHubInvLegendFree", new[] { "空闲可用 {0} 格", "Free {0}" } },
			{ "molecularHubInvLegendTotal", new[] { "总计 {0} / {1} 格", "Total {0}/{1}" } },
			{ "molecularHubInvInputsHeader", new[] { "需求原料清单", "Required Inputs" } },
			{ "molecularHubInvProductsHeader", new[] { "产物与内部流转", "Products & Chain Flow" } },
			{ "molecularHubInvProductsSummary", new[] { "共 {0} 种产物 · 背压 {1} 项", "{0} products · {1} buffered" } },
			{ "molecularHubInvFilterAll", new[] { "全部", "All" } },
			{ "molecularHubInvFilterMissing", new[] { "缺料", "Missing" } },
			{ "molecularHubInvFilterExternal", new[] { "外部输入", "External" } },
			{ "molecularHubInvFilterInternal", new[] { "内部链式", "Internal chain" } },
			{ "molecularHubInvChainOutput", new[] { "成品输出", "Final output" } },
			{ "molecularHubInvBackedUp", new[] { "槽积压 +{0}", "Buffered +{0}" } },
			{ "molecularHubInvSupplyTo", new[] { "供：{0}", "To: {0}" } },
			{ "molecularHubInvProducedBy", new[] { "产自：{0}", "From: {0}" } },
			{ "molecularHubInvChainFeed", new[] { "→ 供给 {0}", "→ Feeds {0}" } },
			{ "molecularHubInvTagMissing", new[] { "缺料", "Missing" } },
			{ "molecularHubInvSlotChip", new[] { "槽#{0}", "#{0}" } },
			{ "molecularHubInvEmptyInputs", new[] { "当前筛选下无需求原料", "No inputs match this filter" } },
			{ "molecularHubInvEmptyProducts", new[] { "当前没有已配置的产物", "No products configured" } },

			// 视图 C：配方模板
			{ "molecularHubTplSearchHint", new[] { "搜索模板名称或配方…", "Search name or recipe…" } },
			{ "molecularHubTplSaveCurrent", new[] { "+ 保存当前 8 槽", "+ Save current 8" } },
			{ "molecularHubTplImport", new[] { "导入模板码", "Import code" } },
			{ "molecularHubTplExportCurrent", new[] { "复制当前码", "Copy current code" } },
			{ "molecularHubTplApply", new[] { "套用到当前枢纽", "Apply to hub" } },
			{ "molecularHubTplSaveOnly", new[] { "仅保存到库", "Save to library" } },
			{ "molecularHubTplSaveAndApply", new[] { "保存并立即套用", "Save & apply" } },
			{ "molecularHubTplSkipInvalid", new[] { "跳过无效槽，仅套用其余有效槽位", "Skip invalid slots and apply the rest" } },
			{ "molecularHubTplEmptyLibrary", new[] { "还没有模板，点击上方「+ 保存当前 8 槽」创建。", "No templates yet. Click \"+ Save current 8\" to create one." } },
			{ "molecularHubTplEmptySaveBlock", new[] { "当前 8 个槽位全为空，无需保存为空模板。", "All 8 slots are empty; nothing to save." } },
			{ "molecularHubTplConfirmClear", new[] { "此模板会清空目标枢纽全部 8 个槽位，并退还有关库存与点数。确认继续？", "This template clears all 8 slots and refunds stock with points. Continue?" } },
			{ "molecularHubTplConfirmDelete", new[] { "确认永久删除模板「{0}」？此操作不可恢复。", "Permanently delete template \"{0}\"? This cannot be undone." } },
			{ "molecularHubTplOverwrite", new[] { "已存在同名模板「{0}」，是否覆盖？", "Template \"{0}\" already exists. Overwrite?" } },
			{ "molecularHubTplCodeCopied", new[] { "模板码已复制（{0} 字节）", "Template code copied ({0} bytes)" } },
			{ "molecularHubTplCodeManualCopy", new[] { "无法访问剪贴板，请手动复制以下模板码：", "Clipboard unavailable. Copy this code manually:" } },
			{ "molecularHubTplNoChange", new[] { "模板与当前 8 槽配方一致", "Matches current 8 slots" } },
			{ "molecularHubTplApplied", new[] { "已应用模板「{0}」：{1} 槽", "Applied \"{0}\": {1} slots" } },
			{ "molecularHubTplAppliedSkipped", new[] { "已应用模板「{0}」：{1} 槽（跳过 {2} 槽）", "Applied \"{0}\": {1} slots ({2} skipped)" } },
			{ "molecularHubTplBadCode", new[] { "模板码无效", "Invalid template code" } },
			{ "molecularHubTplBadVersion", new[] { "模板码版本不支持（需要 v1）", "Unsupported template version (need v1)" } },
			{ "molecularHubTplCorrupt", new[] { "模板码损坏或字段越界", "Corrupt template code or out-of-range field" } },
			{ "molecularHubTplNameInvalid", new[] { "名称须为 1–24 个字符（UTF-8 ≤ 80 字节）且不含控制字符", "Name must be 1–24 chars (UTF-8 ≤ 80 bytes) with no control chars" } },
			{ "molecularHubTplLimit", new[] { "模板数量已达上限（64）", "Template limit reached (64)" } },
			{ "molecularHubTplIoFail", new[] { "模板文件读写失败：{0}", "Template file I/O failed: {0}" } },
			{ "molecularHubTplLibraryTitle", new[] { "本地模板库", "Template Library" } },
			{ "molecularHubTplLibraryHint", new[] { "点击预览与预检", "Click to preview" } },
			{ "molecularHubTplSlotsCount", new[] { "{0} 槽", "{0} slots" } },
			{ "molecularHubTplEmptyTag", new[] { "空模板", "Empty" } },
			{ "molecularHubTplOkTag", new[] { "可用", "Ready" } },
			{ "molecularHubTplIssueTag", new[] { "含异常", "Issues" } },
			{ "molecularHubTplDetailTitle", new[] { "模板详情与套用预检", "Template Detail & Precheck" } },
			{ "molecularHubTplSaveTitle", new[] { "保存当前 8 槽为模板", "Save Current 8 Slots" } },
			{ "molecularHubTplImportTitle", new[] { "导入模板码（MHT1:）", "Import Template Code (MHT1:)" } },
			{ "molecularHubTplNameLabel", new[] { "模板名称（1–24 字符）", "Template name (1–24 chars)" } },
			{ "molecularHubTplSaveConfirm", new[] { "保存到模板库", "Save to library" } },
			{ "molecularHubTplPasteBtn", new[] { "从剪贴板粘贴", "Paste clipboard" } },
			{ "molecularHubTplParseBtn", new[] { "解析并预览", "Parse & preview" } },
			{ "molecularHubTplExportBtn", new[] { "导出码", "Export code" } },
			{ "molecularHubTplDeleteBtn", new[] { "删除", "Delete" } },
			{ "molecularHubTplDiffNew", new[] { "新增", "New" } },
			{ "molecularHubTplDiffReplace", new[] { "替换", "Replace" } },
			{ "molecularHubTplDiffClear", new[] { "将清空", "Clear" } },
			{ "molecularHubTplDiffSame", new[] { "不变", "Same" } },
			{ "molecularHubTplIssueMissing", new[] { "配方不存在", "Recipe missing" } },
			{ "molecularHubTplIssueType", new[] { "类型禁用", "Type blocked" } },
			{ "molecularHubTplIssueLocked", new[] { "未解锁", "Locked" } },
			{ "molecularHubTplIssueOk", new[] { "就绪", "Ready" } },
			{ "molecularHubTplAllocPreviewOk", new[] { "容量预检通过：需要 {0} / {1} 格", "Capacity OK: needs {0} / {1} grids" } },
			{ "molecularHubTplAllocPreviewFail", new[] { "容量预检失败：{0}", "Capacity failed: {0}" } },
			{ "molecularHubTplSaved", new[] { "已保存模板「{0}」", "Saved template \"{0}\"" } },
			{ "molecularHubTplDeleted", new[] { "已删除模板「{0}」", "Deleted template \"{0}\"" } },
			{ "molecularHubTplCodeInputHint", new[] { "粘贴 MHT1: 开头的模板码后点击「解析并预览」", "Paste an MHT1: code and click Parse & preview" } },
			{ "molecularHubTplDefaultName", new[] { "枢纽配方模板", "Hub Template" } },
			{ "molecularHubTplMenuDemoBlocked", new[] { "主菜单演示模式下禁止修改模板库", "Template edits are disabled in menu demo" } },
			{ "molecularHubTplNoHub", new[] { "未绑定枢纽实例，无法执行套用或保存", "No active hub instance" } },
			{ "molecularHubTplCorruptBackup", new[] { "模板库文件损坏，已备份至 {0} 并重建空库", "Corrupt template file backed up to {0}; created empty library" } },
			{ "molecularHubTplApplyFail", new[] { "套用失败：{0}", "Apply failed: {0}" } }
		};

		private static bool installed;

		internal static string T(string key)
		{
			if (string.IsNullOrEmpty(key))
			{
				return "";
			}
			try
			{
				string translated = key.Translate();
				if (!string.IsNullOrEmpty(translated) && !string.Equals(translated, key, StringComparison.Ordinal))
				{
					return translated;
				}
			}
			catch
			{
			}
			if (Table.TryGetValue(key, out string[] row) && row != null && row.Length > 0)
			{
				return row[0];
			}
			return key;
		}

		internal static string TF(string key, params object[] args)
		{
			string fmt = T(key);
			if (args == null || args.Length == 0)
			{
				return fmt;
			}
			try
			{
				return string.Format(fmt, args);
			}
			catch
			{
				return fmt;
			}
		}

		internal static string RecipeTypeLabel(ERecipeType type)
		{
			switch (type)
			{
				case ERecipeType.Assemble:
					return T("molecularHubTypeAssemble");
				case ERecipeType.Chemical:
					return T("molecularHubTypeChemical");
				case ERecipeType.Refine:
					return T("molecularHubTypeRefine");
				case ERecipeType.Smelt:
					return T("molecularHubTypeSmelt");
				default:
					return T("molecularHubTypeOther");
			}
		}

		/// <summary>通过 DSPCore 本地化表登记词条（默认语言 zh-CN，提供 zh-CN / en-US）。</summary>
		internal static void Register(ModContext mod)
		{
			mod.Localization.SetDefaultLanguage("zh-CN");
			int registered = 0;
			foreach (KeyValuePair<string, string[]> item in Table)
			{
				try
				{
					mod.Localization.SetText(item.Key, "zh-CN", item.Value[0]);
					mod.Localization.SetText(item.Key, "en-US", item.Value[1]);
					registered += 2;
				}
				catch (Exception ex)
				{
					Plugin.Log.LogWarning("注册文案失败 " + item.Key + "：" + ex.Message);
				}
			}
			Plugin.Log.LogDebug($"[text] DSPCore 本地化登记 {registered} 条词条（{Table.Count} 个 key × zh-CN/en-US）");
		}

		/// <summary>
		/// DSPCore 的 SetPropertyDisplay 只允许自定义属性槽位（descField ≥ 80）；枢纽沿用原版
		/// 制造台属性列 22 显示「1x8」，这是游戏方法 ItemProto.GetPropValue 的专属覆盖，保留极小 Harmony 补丁。
		/// 文本 fallback / 切换语言由 DSPCore LocalizationRuntime 负责，不再补丁 Localization.Translate。
		/// </summary>
		internal static void Install()
		{
			if (installed)
			{
				return;
			}
			installed = true;
			try
			{
				// H-H3：统一用主 Harmony 实例，卸载时随 Plugin.Harmony.UnpatchSelf 一并回收。
				Harmony harmony = Plugin.Harmony;
				if (harmony == null)
				{
					Plugin.Log.LogWarning("[text] 主 Harmony 尚未创建，速度列显示「1x8」降级为原版值");
					return;
				}
				MethodInfo target = AccessTools.Method(typeof(ItemProto), "GetPropValue", new[] { typeof(int), typeof(StringBuilder), typeof(int) });
				MethodInfo postfix = typeof(HubText).GetMethod("PostfixGetPropValue", BindingFlags.Static | BindingFlags.NonPublic);
				if (target == null || postfix == null)
				{
					Plugin.Log.LogWarning("[text] 找不到补丁目标 ItemProto.GetPropValue，速度列显示「1x8」降级为原版值");
					return;
				}
				harmony.Patch(target, null, new HarmonyMethod(postfix));
				Plugin.Log.LogDebug("[text] 已补丁：ItemProto.GetPropValue（动态显示 Nx8 槽位速度）");
			}
			catch (Exception ex)
			{
				Plugin.Log.LogWarning("[text] 补丁 ItemProto.GetPropValue 失败（该显示降级）：" + ex.Message);
			}
			try
			{
				Harmony harmony = Plugin.Harmony;
				MethodInfo techTarget = AccessTools.Method(typeof(TechProto), "UnlockFunctionText", new[] { typeof(StringBuilder) });
				MethodInfo techPostfix = typeof(HubText).GetMethod("PostfixUnlockFunctionText", BindingFlags.Static | BindingFlags.NonPublic);
				if (harmony != null && techTarget != null && techPostfix != null)
				{
					harmony.Patch(techTarget, null, new HarmonyMethod(techPostfix));
					Plugin.Log.LogDebug("[text] 已补丁：TechProto.UnlockFunctionText（分子装配加速说明）");
				}
			}
			catch (Exception ex2)
			{
				Plugin.Log.LogWarning("[text] 补丁 TechProto.UnlockFunctionText 失败（该显示降级）：" + ex2.Message);
			}
		}

		private static void PostfixGetPropValue(ItemProto __instance, int index, ref string __result)
		{
			if (__instance != null && __instance.ID == HubConst.RuntimeItemId)
			{
				int[] descFields = __instance.DescFields;
				if (descFields != null && index >= 0 && index < descFields.Length && descFields[index] == 22)
				{
					__result = (1 + HubComponent.GetSpeedTechCompletedLevels()) + "x8";
				}
			}
		}

		private static void PostfixUnlockFunctionText(TechProto __instance, ref string __result)
		{
			if (__instance != null && __instance.ID == HubConst.RuntimeSpeedTechId)
			{
				__result = T("molecularHubSpeedTechUnlockFunc");
			}
		}
	}
}
