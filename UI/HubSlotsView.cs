using System;
using System.Collections.Generic;
using DSPCore;
using UnityEngine;
using UnityEngine.UI;

namespace DSPMolecularHub
{
	/// <summary>
	/// 视图 A：槽位控制台（左 662px 2×4 宽卡片矩阵 + 右 368px 单槽检查器）。
	/// 严格遵循：forceAccMode=false(额外产出) / true(生产加速) / productive==false(强制加速)；
	/// 单击/右键卡片仅选中刷新检查器，双击/点图标打开 UIRecipePicker；动态列表全对象池。
	/// </summary>
	internal sealed class HubSlotsView
	{
		private const int SlotCount = HubConst.SlotCount;
		private const float LeftWidth = 662f;
		private const float RightWidth = 368f;
		private const float ColGap = 12f;
		private const float ViewHeight = 607f;

		private const float InputRowHeight = 28f;
		private const float ProductRowHeight = 26f;

		private sealed class InputRowView
		{
			public RectTransform Root;
			public Image Dot;
			public Text Name;
			public Text Served;
			public Text Stock;
			public Text Level;
		}

		private sealed class ProductRowView
		{
			public RectTransform Root;
			public Image Dot;
			public Text Name;
			public Text PerBatch;
			public Text Backed;
			public Text Stock;
		}

		private readonly RectTransform _root;
		private readonly Action<int> _onSelectSlot;
		private readonly Action<int> _onPickRecipe;
		private readonly Action<int> _onClearSlot;
		private readonly Action _onClearAll;
		private readonly Action<bool> _onBatchMode;
		private readonly Action<int, bool> _onSetSlotMode;
		private readonly Action _onOpenTemplatesSave;
		private readonly Action _onOpenTemplates;

		// 左栏控件
		private Text _configuredText;
		private readonly RectTransform[] _slotCards = new RectTransform[SlotCount];
		private readonly Image[] _slotAccents = new Image[SlotCount];
		private readonly Text[] _slotIndexLabels = new Text[SlotCount];
		private readonly UiImageButton[] _slotIcons = new UiImageButton[SlotCount];
		private readonly Text[] _slotPlusTexts = new Text[SlotCount];
		private readonly Text[] _slotTitles = new Text[SlotCount];
		private readonly Image[] _slotStatusDots = new Image[SlotCount];
		private readonly Text[] _slotStatusTexts = new Text[SlotCount];
		private readonly UiProgressBar[] _slotBars = new UiProgressBar[SlotCount];
		private readonly Text[] _slotProgressTexts = new Text[SlotCount];
		private readonly Text[] _slotModeBadges = new Text[SlotCount];
		private readonly Text[] _slotTypeTexts = new Text[SlotCount];
		private readonly Text[] _slotStarTexts = new Text[SlotCount];
		private readonly int[] _slotShownRecipe = new int[SlotCount];
		private readonly int[] _slotShownCardState = new int[SlotCount];

		// 右栏检查器控件
		private RectTransform _emptyGroup;
		private RectTransform _detailGroup;

		private UiImageButton _insIcon;
		private int _insShownRecipe = -1;
		private Text _insSlotHeader;
		private Text _insRecipeId;
		private Text _insRecipeName;
		private Text _insStatusBadge;
		private Image _insStatusDot;
		private Text _insCycleInfo;
		private UiProgressBar _insProgressBar;
		private Text _insProgressText;
		private GameObject _insExtraBarRoot;
		private UiProgressBar _insExtraBar;
		private UiFlatButton _insModeExtraBtn;
		private UiFlatButton _insModeSpeedBtn;
		private Text _insFeedValue;
		private Text _insOutputValue;
		private Text _insInputsTitle;
		private Text _insInputsSummary;
		private RectTransform _insInputsContent;
		private float _insInputsViewportH;
		private Text _insProductsTitle;
		private Text _insProductsStatus;
		private RectTransform _insProductsContent;
		private float _insProductsViewportH;

		private readonly List<InputRowView> _inputPool = new List<InputRowView>(16);
		private readonly List<ProductRowView> _productPool = new List<ProductRowView>(8);

		private int _selectedSlot;
		private float _lastClearClick = -10f;
		private float _lastModeClick = -10f;

		internal HubSlotsView(
			RectTransform parent,
			Action<int> onSelectSlot,
			Action<int> onPickRecipe,
			Action<int> onClearSlot,
			Action onClearAll,
			Action<bool> onBatchMode,
			Action<int, bool> onSetSlotMode,
			Action onOpenTemplatesSave,
			Action onOpenTemplates)
		{
			_onSelectSlot = onSelectSlot;
			_onPickRecipe = onPickRecipe;
			_onClearSlot = onClearSlot;
			_onClearAll = onClearAll;
			_onBatchMode = onBatchMode;
			_onSetSlotMode = onSetSlotMode;
			_onOpenTemplatesSave = onOpenTemplatesSave;
			_onOpenTemplates = onOpenTemplates;

			for (int i = 0; i < SlotCount; i++)
			{
				_slotShownRecipe[i] = -1;
				_slotShownCardState[i] = -1;
			}

			_root = HubUiHelpers.CreateTopLeftRect(parent, "hub-view-slots", 0f, 0f, parent.sizeDelta.x, parent.sizeDelta.y);
			BuildLeftMatrix(_root);
			BuildRightInspector(_root);
		}

		internal void SetVisible(bool visible)
		{
			if (_root != null && _root.gameObject.activeSelf != visible)
			{
				_root.gameObject.SetActive(visible);
			}
		}

		private void BuildLeftMatrix(RectTransform parent)
		{
			RectTransform left = HubUiHelpers.CreateTopLeftRect(parent, "slots-left", 0f, 0f, LeftWidth, ViewHeight);
			RectTransform card = UiPageLayout.CreateContentCard(left, "slots-matrix-card", 0f, 0f, LeftWidth, ViewHeight, strong: false);

			// 顶条 28px
			const float padX = 12f;
			const float padY = 10f;
			UiPageLayout.AddCenteredText(card, HubText.T("molecularHubSlotsTitle"), 15, UiTextTone.Title, TextAnchor.MiddleLeft,
				padX, padY, 96f, 24f, "slots-header-title", wrap: false);
			_configuredText = UiPageLayout.AddCenteredText(card, "", 12, UiTextTone.Muted, TextAnchor.MiddleLeft,
				padX + 86f, padY, 120f, 24f, "slots-header-count", wrap: false);

			// 批量按钮组（右对齐）
			float btnY = padY + 12f;
			float xClear = LeftWidth - padX - 76f;
			float xSave = xClear - 6f - 88f;
			float xAllSpeed = xSave - 6f - 84f;
			float xAllExtra = xAllSpeed - 6f - 84f;

			HubUiHelpers.CreateFlatButton(card, "slots-btn-all-extra", HubText.T("molecularHubBtnAllExtra"), xAllExtra, btnY, 84f, 24f,
				() => _onBatchMode?.Invoke(false), fontSize: 12);
			HubUiHelpers.CreateFlatButton(card, "slots-btn-all-speed", HubText.T("molecularHubBtnAllSpeed"), xAllSpeed, btnY, 84f, 24f,
				() => _onBatchMode?.Invoke(true), fontSize: 12);
			HubUiHelpers.CreateFlatButton(card, "slots-btn-save-tpl", HubText.T("molecularHubBtnSaveTemplate"), xSave, btnY, 88f, 24f,
				() => _onOpenTemplatesSave?.Invoke(), fontSize: 12);
			HubUiHelpers.CreateFlatButton(card, "slots-btn-clear-all", HubText.T("molecularHubBtnClearAll"), xClear, btnY, 76f, 24f,
				() => _onClearAll?.Invoke(), fontSize: 12);

			UiPageLayout.AddHorizontalDivider(card, padX, padY + 29f, LeftWidth - padX * 2f, UiPageLayout.CardHeaderSeparatorColor, 1f, "slots-header-line");

			// 2×4 宽卡片矩阵
			const float gridTop = 48f;
			const float gapX = 10f;
			const float gapY = 8f;
			float cardW = (LeftWidth - padX * 2f - gapX) / 2f; // ~314px
			float cardH = (ViewHeight - gridTop - 12f - gapY * 3f) / 4f; // ~131px

			for (int i = 0; i < SlotCount; i++)
			{
				int row = i / 2;
				int col = i % 2;
				float cx = padX + col * (cardW + gapX);
				float cy = gridTop + row * (cardH + gapY);
				BuildSlotCard(card, i, cx, cy, cardW, cardH);
			}
		}

		private void BuildSlotCard(RectTransform parent, int index, float x, float y, float w, float h)
		{
			RectTransform card = UiPageLayout.CreateContentCard(parent, $"slot-card-{index + 1}", x, y, w, h, strong: false);
			_slotCards[index] = card;

			// 整卡点击：单击/右键仅选中，双击打开配方选择器
			Image hitBg = card.GetComponent<Image>();
			if (hitBg != null)
			{
				hitBg.raycastTarget = true;
			}
			HubCardPointerHandler handler = card.gameObject.AddComponent<HubCardPointerHandler>();
			handler.SlotIndex = index;
			handler.OnSelect = idx => _onSelectSlot?.Invoke(idx);
			handler.OnDoubleClick = idx => _onPickRecipe?.Invoke(idx);

			// 左侧 3px 状态强调色条
			_slotAccents[index] = HubUiHelpers.CreateSolidImage(card, $"slot-accent-{index + 1}", 0f, 0f, 3f, h, HubUiPalette.Empty);

			// 槽号角标
			_slotIndexLabels[index] = UiPageLayout.AddCenteredText(card, $"#{index + 1}", 12, UiTextTone.Muted, TextAnchor.MiddleLeft,
				12f, 8f, 36f, 18f, $"slot-idx-{index + 1}", wrap: false);

			// 配方图标按钮（左键直接弹选择器）
			int captured = index;
			UiImageButton icon = HubUiFactory.ImageButton(12f, 64f, card, null, 48f, 48f);
			icon.gameObject.name = $"slot-icon-{index + 1}";
			icon.SpriteImage.enabled = false;
			icon.WithClickEvent(() => _onPickRecipe?.Invoke(captured), () => _onSelectSlot?.Invoke(captured));
			icon.WithTip(HubText.T("molecularHubSlotIconTip"), 0.4f);
			_slotIcons[index] = icon;

			_slotPlusTexts[index] = UiPageLayout.AddCenteredText(card, "+", 24, HubUiPalette.Muted, TextAnchor.MiddleCenter,
				12f, 40f, 48f, 48f, $"slot-plus-{index + 1}", wrap: false);
			_slotPlusTexts[index].raycastTarget = false;

			// 标题与状态
			float tx = 70f;
			float tw = w - tx - 12f;
			_slotTitles[index] = UiPageLayout.AddCenteredText(card, "", 14, UiTextTone.Title, TextAnchor.MiddleLeft,
				tx, 10f, tw - 66f, 22f, $"slot-title-{index + 1}", wrap: false);
			_slotTitles[index].raycastTarget = false;

			_slotStatusDots[index] = HubUiHelpers.CreateSolidImage(card, $"slot-dot-{index + 1}", w - 68f, 17f, 7f, 7f, HubUiPalette.Empty);
			_slotStatusTexts[index] = UiPageLayout.AddCenteredText(card, "", 12, HubUiPalette.Muted, TextAnchor.MiddleRight,
				w - 60f, 10f, 48f, 22f, $"slot-status-{index + 1}", wrap: false);
			_slotStatusTexts[index].raycastTarget = false;

			// 进度条与数值
			_slotBars[index] = HubUiFactory.ProgressBar(card, $"slot-bar-{index + 1}", tx, 50f, tw, 8f, HubUiPalette.Positive, null);
			_slotProgressTexts[index] = UiPageLayout.AddCenteredText(card, "", 12, UiTextTone.Body, TextAnchor.MiddleLeft,
				tx, 64f, tw, 20f, $"slot-prog-{index + 1}", wrap: false);
			_slotProgressTexts[index].raycastTarget = false;

			// 底行：增产策略徽章 + 配方类型 + 星级变化
			UiPageLayout.AddHorizontalDivider(card, 12f, h - 32f, w - 24f, UiPageLayout.RowDividerColor, 1f, $"slot-line-{index + 1}");
			_slotModeBadges[index] = UiPageLayout.AddCenteredText(card, "", 12, HubUiPalette.Accent, TextAnchor.MiddleLeft,
				12f, h - 27f, 96f, 22f, $"slot-mode-{index + 1}", wrap: false);
			_slotModeBadges[index].raycastTarget = false;

			_slotTypeTexts[index] = UiPageLayout.AddCenteredText(card, "", 12, UiTextTone.Muted, TextAnchor.MiddleCenter,
				112f, h - 27f, 68f, 22f, $"slot-type-{index + 1}", wrap: false);
			_slotTypeTexts[index].raycastTarget = false;

			_slotStarTexts[index] = UiPageLayout.AddCenteredText(card, "", 12, HubUiPalette.Gold, TextAnchor.MiddleRight,
				w - 110f, h - 27f, 98f, 22f, $"slot-star-{index + 1}", wrap: false);
			_slotStarTexts[index].raycastTarget = false;
		}

		private void BuildRightInspector(RectTransform parent)
		{
			RectTransform right = HubUiHelpers.CreateTopLeftRect(parent, "slots-right", LeftWidth + ColGap, 0f, RightWidth, ViewHeight);
			RectTransform card = UiPageLayout.CreateContentCard(right, "slot-inspector-card", 0f, 0f, RightWidth, ViewHeight, strong: true);

			// 空槽态
			_emptyGroup = HubUiHelpers.CreateTopLeftRect(card, "inspector-empty", 0f, 0f, RightWidth, ViewHeight);
			UiPageLayout.AddCenteredText(_emptyGroup, HubText.T("molecularHubSlotEmptyGuide"), 16, UiTextTone.Title, TextAnchor.MiddleCenter,
				24f, 210f, RightWidth - 48f, 28f, "ins-empty-title", wrap: false);
			UiPageLayout.AddCenteredText(_emptyGroup, HubText.T("molecularHubSlotEmptyGuideSub"), 12, UiTextTone.Muted, TextAnchor.MiddleCenter,
				24f, 244f, RightWidth - 48f, 36f, "ins-empty-sub", wrap: true);
			HubUiHelpers.CreateFlatButton(_emptyGroup, "ins-empty-pick", HubText.T("molecularHubBtnPickRecipe"),
				RightWidth / 2f - 116f, 308f, 108f, 32f, () => _onPickRecipe?.Invoke(_selectedSlot), fontSize: 13);
			HubUiHelpers.CreateFlatButton(_emptyGroup, "ins-empty-tpl", HubText.T("molecularHubBtnApplyTemplate"),
				RightWidth / 2f + 8f, 308f, 108f, 32f, () => _onOpenTemplates?.Invoke(), fontSize: 13);

			// 非空态
			_detailGroup = HubUiHelpers.CreateTopLeftRect(card, "inspector-detail", 0f, 0f, RightWidth, ViewHeight);
			const float padX = 14f;
			float innerW = RightWidth - padX * 2f;

			// 1. 身份头（0..92）
			_insSlotHeader = UiPageLayout.AddCenteredText(_detailGroup, "", 12, UiTextTone.Muted, TextAnchor.MiddleLeft,
				padX, 10f, innerW - 76f, 18f, "ins-slot-header", wrap: false);
			_insRecipeId = UiPageLayout.AddCenteredText(_detailGroup, "", 12, UiTextTone.Muted, TextAnchor.MiddleRight,
				RightWidth - padX - 72f, 10f, 72f, 18f, "ins-recipe-id", wrap: false);

			_insIcon = HubUiFactory.ImageButton(padX, 60f, _detailGroup, null, 52f, 52f);
			_insIcon.gameObject.name = "ins-icon";
			_insIcon.WithClickEvent(() => _onPickRecipe?.Invoke(_selectedSlot), null);

			_insRecipeName = UiPageLayout.AddCenteredText(_detailGroup, "", 16, UiTextTone.Title, TextAnchor.MiddleLeft,
				padX + 62f, 30f, innerW - 62f, 24f, "ins-recipe-name", wrap: false);

			HubUiHelpers.CreateFlatButton(_detailGroup, "ins-btn-change", HubText.T("molecularHubBtnChangeRecipe"),
				padX + 62f, 72f, 96f, 26f, () => _onPickRecipe?.Invoke(_selectedSlot), fontSize: 12);
			HubUiHelpers.CreateFlatButton(_detailGroup, "ins-btn-clear", HubText.T("molecularHubBtnClearSlot"),
				padX + 62f + 104f, 72f, 88f, 26f, () =>
				{
					float now = Time.realtimeSinceStartup;
					if (now - _lastClearClick < 0.35f)
					{
						return;
					}
					_lastClearClick = now;
					_onClearSlot?.Invoke(_selectedSlot);
				}, fontSize: 12);

			UiPageLayout.AddHorizontalDivider(_detailGroup, padX, 96f, innerW, UiPageLayout.CardHeaderSeparatorColor, 1f, "ins-div-1");

			// 2. 状态与进度（96..166）
			_insStatusDot = HubUiHelpers.CreateSolidImage(_detailGroup, "ins-status-dot", padX, 113f, 8f, 8f, HubUiPalette.Empty);
			_insStatusBadge = UiPageLayout.AddCenteredText(_detailGroup, "", 13, HubUiPalette.Title, TextAnchor.MiddleLeft,
				padX + 14f, 105f, 100f, 22f, "ins-status-text", wrap: false);
			_insCycleInfo = UiPageLayout.AddCenteredText(_detailGroup, "", 12, UiTextTone.Muted, TextAnchor.MiddleRight,
				padX + 114f, 105f, innerW - 114f, 22f, "ins-cycle-info", wrap: false);

			_insProgressBar = HubUiFactory.ProgressBar(_detailGroup, "ins-progress", padX, 132f, innerW - 64f, 10f, HubUiPalette.Positive, null);
			_insProgressText = UiPageLayout.AddCenteredText(_detailGroup, "", 12, UiTextTone.Body, TextAnchor.MiddleRight,
				RightWidth - padX - 60f, 127f, 60f, 20f, "ins-progress-text", wrap: false);

			RectTransform extraRt = HubUiHelpers.CreateTopLeftRect(_detailGroup, "ins-extra-row", padX, 148f, innerW, 14f);
			_insExtraBarRoot = extraRt.gameObject;
			UiPageLayout.AddCenteredText(extraRt, HubText.T("molecularHubSlotExtraBarLabel"), 11, HubUiPalette.Accent, TextAnchor.MiddleLeft,
				0f, 0f, 58f, 14f, "ins-extra-lbl", wrap: false);
			_insExtraBar = HubUiFactory.ProgressBar(extraRt, "ins-extra-bar", 60f, 4f, innerW - 60f, 5f, HubUiPalette.Accent, null);

			UiPageLayout.AddHorizontalDivider(_detailGroup, padX, 168f, innerW, UiPageLayout.CardHeaderSeparatorColor, 1f, "ins-div-2");

			// 3. 增产策略与品质（168..264）
			UiPageLayout.AddCenteredText(_detailGroup, HubText.T("molecularHubSlotModeTitle"), 13, UiTextTone.Title, TextAnchor.MiddleLeft,
				padX, 175f, 120f, 20f, "ins-mode-title", wrap: false);
			UiPageLayout.AddCenteredText(_detailGroup, HubText.T("molecularHubSlotNextBatchHint"), 11, UiTextTone.Muted, TextAnchor.MiddleRight,
				RightWidth - padX - 110f, 175f, 110f, 20f, "ins-mode-hint", wrap: false);

			float halfBtnW = (innerW - 8f) / 2f;
			_insModeExtraBtn = HubUiHelpers.CreateFlatButton(_detailGroup, "ins-mode-extra", "✦ " + HubText.T("molecularHubModeExtra"),
				padX, 212f, halfBtnW, 26f, () => TrySwitchMode(forceAcc: false), fontSize: 12);
			_insModeSpeedBtn = HubUiHelpers.CreateFlatButton(_detailGroup, "ins-mode-speed", "⚡ " + HubText.T("molecularHubModeSpeed"),
				padX + halfBtnW + 8f, 212f, halfBtnW, 26f, () => TrySwitchMode(forceAcc: true), fontSize: 12);

			RectTransform feedBox = UiPageLayout.CreateContentCard(_detailGroup, "ins-feed-box", padX, 232f, halfBtnW, 28f, strong: false);
			UiPageLayout.AddCenteredText(feedBox, HubText.T("molecularHubSlotFeedLevel"), 11, UiTextTone.Muted, TextAnchor.MiddleLeft,
				8f, 0f, 82f, 28f, "ins-feed-lbl", wrap: false);
			_insFeedValue = UiPageLayout.AddCenteredText(feedBox, "—", 13, HubUiPalette.Gold, TextAnchor.MiddleRight,
				84f, 0f, halfBtnW - 92f, 28f, "ins-feed-val", wrap: false);

			RectTransform outBox = UiPageLayout.CreateContentCard(_detailGroup, "ins-out-box", padX + halfBtnW + 8f, 232f, halfBtnW, 28f, strong: false);
			UiPageLayout.AddCenteredText(outBox, HubText.T("molecularHubSlotLastOutput"), 11, UiTextTone.Muted, TextAnchor.MiddleLeft,
				8f, 0f, 82f, 28f, "ins-out-lbl", wrap: false);
			_insOutputValue = UiPageLayout.AddCenteredText(outBox, "—", 13, HubUiPalette.Body, TextAnchor.MiddleRight,
				84f, 0f, halfBtnW - 92f, 28f, "ins-out-val", wrap: false);

			UiPageLayout.AddHorizontalDivider(_detailGroup, padX, 268f, innerW, UiPageLayout.CardHeaderSeparatorColor, 1f, "ins-div-3");

			// 4. 输入原料区（268..500，可滚动 + 对象池）
			_insInputsTitle = UiPageLayout.AddCenteredText(_detailGroup, "", 13, UiTextTone.Title, TextAnchor.MiddleLeft,
				padX, 274f, 180f, 20f, "ins-inputs-title", wrap: false);
			_insInputsSummary = UiPageLayout.AddCenteredText(_detailGroup, "", 12, HubUiPalette.Positive, TextAnchor.MiddleRight,
				padX + 180f, 274f, innerW - 180f, 20f, "ins-inputs-sum", wrap: false);

			_insInputsViewportH = 198f;
			_insInputsContent = UiPageLayout.CreateScrollableArea(_detailGroup, "ins-inputs-scroll", padX, 298f, innerW, _insInputsViewportH, _insInputsViewportH, HubUiPalette.SurfaceDark);

			UiPageLayout.AddHorizontalDivider(_detailGroup, padX, 504f, innerW, UiPageLayout.CardHeaderSeparatorColor, 1f, "ins-div-4");

			// 5. 产物输出区（504..598，可滚动 + 对象池）
			_insProductsTitle = UiPageLayout.AddCenteredText(_detailGroup, HubText.T("molecularHubSlotProductsTitle"), 13, UiTextTone.Title, TextAnchor.MiddleLeft,
				padX, 510f, 130f, 20f, "ins-prods-title", wrap: false);
			_insProductsStatus = UiPageLayout.AddCenteredText(_detailGroup, "", 12, HubUiPalette.Positive, TextAnchor.MiddleRight,
				padX + 130f, 510f, innerW - 130f, 20f, "ins-prods-status", wrap: false);

			_insProductsViewportH = 60f;
			_insProductsContent = UiPageLayout.CreateScrollableArea(_detailGroup, "ins-prods-scroll", padX, 534f, innerW, _insProductsViewportH, _insProductsViewportH, HubUiPalette.SurfaceDark);
		}

		private void TrySwitchMode(bool forceAcc)
		{
			float now = Time.realtimeSinceStartup;
			if (now - _lastModeClick < 0.5f)
			{
				return;
			}
			_lastModeClick = now;
			_onSetSlotMode?.Invoke(_selectedSlot, forceAcc);
		}

		internal void Refresh(HubComponent hub, int selectedSlot, HubSlotUiSnapshot[] snapshots, float[] ratesPerMin)
		{
			_selectedSlot = Mathf.Clamp(selectedSlot, 0, SlotCount - 1);
			int configured = 0;

			for (int i = 0; i < SlotCount; i++)
			{
				HubSlotUiSnapshot snap = snapshots[i];
				if (snap.RecipeId > 0)
				{
					configured++;
				}
				RefreshSlotCard(i, snap, ratesPerMin[i], i == _selectedSlot);
			}
			HubUiHelpers.SetText(_configuredText, HubText.TF("molecularHubSlotsConfigured", configured));
			RefreshInspector(hub, snapshots[_selectedSlot], ratesPerMin[_selectedSlot]);
		}

		private void RefreshSlotCard(int i, HubSlotUiSnapshot snap, float ratePerMin, bool selected)
		{
			Color statusColor = HubUiHelpers.StatusColor(snap.Status);
			HubUiHelpers.SetColor(_slotAccents[i], statusColor);
			HubUiHelpers.SetColor(_slotStatusDots[i], statusColor);

			int desiredCardState = selected ? 2 : (snap.RecipeId > 0 ? 1 : 0);
			if (_slotShownCardState[i] != desiredCardState)
			{
				_slotShownCardState[i] = desiredCardState;
				CardVisualState vis = selected ? CardVisualState.Selected : (snap.RecipeId > 0 ? CardVisualState.Strong : CardVisualState.Normal);
				UiPageLayout.SetCardState(_slotCards[i], vis);
			}

			if (snap.RecipeId <= 0)
			{
				if (_slotShownRecipe[i] != 0)
				{
					_slotShownRecipe[i] = 0;
					HubUiHelpers.SafeSetIcon(_slotIcons[i], null);
				}
				if (!_slotPlusTexts[i].gameObject.activeSelf)
				{
					_slotPlusTexts[i].gameObject.SetActive(true);
				}
				HubUiHelpers.SetText(_slotTitles[i], HubText.T("molecularHubSlotEmptyCardTitle"));
				HubUiHelpers.SetColor(_slotTitles[i], HubUiPalette.Muted);
				HubUiHelpers.SetText(_slotStatusTexts[i], "");
				_slotBars[i].SetProgress(0f);
				_slotBars[i].SetFillColor(HubUiPalette.Empty);
				HubUiHelpers.SetText(_slotProgressTexts[i], HubText.T("molecularHubSlotEmptyHint"));
				HubUiHelpers.SetColor(_slotProgressTexts[i], HubUiPalette.Muted);
				HubUiHelpers.SetText(_slotModeBadges[i], "");
				HubUiHelpers.SetText(_slotTypeTexts[i], "");
				HubUiHelpers.SetText(_slotStarTexts[i], "");
				return;
			}

			RecipeProto proto = LDB.recipes.Select(snap.RecipeId);
			if (_slotShownRecipe[i] != snap.RecipeId)
			{
				_slotShownRecipe[i] = snap.RecipeId;
				HubUiHelpers.SafeSetIcon(_slotIcons[i], proto);
			}
			if (_slotPlusTexts[i].gameObject.activeSelf)
			{
				_slotPlusTexts[i].gameObject.SetActive(false);
			}

			string rName = (proto != null) ? proto.name : snap.RecipeId.ToString();
			HubUiHelpers.SetText(_slotTitles[i], HubUiHelpers.Truncate(rName, 12));
			HubUiHelpers.SetColor(_slotTitles[i], HubUiPalette.Title);

			HubUiHelpers.SetText(_slotStatusTexts[i], HubUiHelpers.StatusLabel(snap.Status));
			HubUiHelpers.SetColor(_slotStatusTexts[i], statusColor);

			_slotBars[i].SetProgress(snap.Progress01);
			_slotBars[i].SetFillColor(statusColor);
			HubUiHelpers.SetText(_slotProgressTexts[i], $"{snap.Progress01 * 100f:0}% · {ratePerMin:0.0}/m");
			HubUiHelpers.SetColor(_slotProgressTexts[i], HubUiPalette.Body);

			// forceAccMode 真值表：!productive 强制加速；productive && !forceAccMode = 额外产出；productive && forceAccMode = 生产加速
			bool isSpeedMode = !snap.Productive || snap.ForceAccMode;
			HubUiHelpers.SetText(_slotModeBadges[i], isSpeedMode ? ("⚡ " + HubText.T("molecularHubModeSpeed")) : ("✦ " + HubText.T("molecularHubModeExtra")));
			HubUiHelpers.SetColor(_slotModeBadges[i], isSpeedMode ? HubUiPalette.Gold : HubUiPalette.Accent);

			HubUiHelpers.SetText(_slotTypeTexts[i], HubText.RecipeTypeLabel(snap.RecipeType));

			if (snap.FeedLevel <= 0 && snap.LastOutputLevel <= 0)
			{
				HubUiHelpers.SetText(_slotStarTexts[i], HubText.T("molecularHubSlotNoInc"));
				HubUiHelpers.SetColor(_slotStarTexts[i], HubUiPalette.Muted);
			}
			else
			{
				string starText = $"{HubUiHelpers.FormatPoints(snap.FeedLevel)}→{HubUiHelpers.FormatPoints(snap.LastOutputLevel)}";
				HubUiHelpers.SetText(_slotStarTexts[i], starText);
				bool upgraded = snap.LastOutputLevel > snap.FeedLevel && snap.FeedLevel >= 0;
				HubUiHelpers.SetColor(_slotStarTexts[i], upgraded ? HubUiPalette.Positive : HubUiPalette.Gold);
			}
		}

		private void RefreshInspector(HubComponent hub, HubSlotUiSnapshot snap, float ratePerMin)
		{
			bool isEmpty = snap.RecipeId <= 0;
			if (_emptyGroup.gameObject.activeSelf != isEmpty)
			{
				_emptyGroup.gameObject.SetActive(isEmpty);
			}
			if (_detailGroup.gameObject.activeSelf == isEmpty)
			{
				_detailGroup.gameObject.SetActive(!isEmpty);
			}
			if (isEmpty || hub == null)
			{
				return;
			}

			RecipeProto proto = LDB.recipes.Select(snap.RecipeId);
			if (_insShownRecipe != snap.RecipeId)
			{
				_insShownRecipe = snap.RecipeId;
				HubUiHelpers.SafeSetIcon(_insIcon, proto);
			}
			HubUiHelpers.SetText(_insSlotHeader, $"{HubText.TF("molecularHubSlotLabel", snap.Index + 1)} · {HubText.RecipeTypeLabel(snap.RecipeType)}");
			HubUiHelpers.SetText(_insRecipeId, $"ID {snap.RecipeId}");
			HubUiHelpers.SetText(_insRecipeName, (proto != null) ? proto.name : snap.RecipeId.ToString());

			Color statusColor = HubUiHelpers.StatusColor(snap.Status);
			HubUiHelpers.SetColor(_insStatusDot, statusColor);
			HubUiHelpers.SetText(_insStatusBadge, HubUiHelpers.StatusLabel(snap.Status));
			HubUiHelpers.SetColor(_insStatusBadge, statusColor);

			float speedMul = (snap.Speed > 0 ? snap.Speed / 10000f : 1f);
			// 原版 timeSpend 单位为 tick×10000（1s = 60 tick × 10000 = 600000）
			float cycleSec = (snap.TimeSpend > 0 ? (float)snap.TimeSpend / (600000f * Mathf.Max(0.01f, speedMul)) : 0f);
			HubUiHelpers.SetText(_insCycleInfo, HubText.TF("molecularHubSlotCycleInfo", cycleSec, speedMul));

			_insProgressBar.SetProgress(snap.Progress01);
			_insProgressBar.SetFillColor(statusColor);
			HubUiHelpers.SetText(_insProgressText, $"{snap.Progress01 * 100f:0}% · {ratePerMin:0.0}/m");

			// 额外产出副进度条：仅 productive && !forceAccMode && feedLevel > 0 && extraTimeSpend > 0 时显示
			bool showExtra = snap.Productive && !snap.ForceAccMode && snap.FeedLevel > 0 && snap.ExtraTimeSpend > 0;
			if (_insExtraBarRoot.activeSelf != showExtra)
			{
				_insExtraBarRoot.SetActive(showExtra);
			}
			if (showExtra)
			{
				_insExtraBar.SetProgress(snap.ExtraProgress01);
			}

			// 增产策略互斥按钮（严格遵守 forceAccMode 真值表）
			bool effectiveSpeed = !snap.Productive || snap.ForceAccMode;
			HubUiHelpers.SetButtonInteractable(_insModeExtraBtn, snap.Productive);
			_insModeExtraBtn.WithTip(snap.Productive ? HubText.T("molecularHubModeExtra") : HubText.T("molecularHubModeOnlySpeed"), 0.25f);
			HubUiHelpers.SetButtonActiveStyle(_insModeExtraBtn, !effectiveSpeed, HubUiPalette.ModeExtraTint, HubUiPalette.PillBg);
			HubUiHelpers.SetButtonActiveStyle(_insModeSpeedBtn, effectiveSpeed, HubUiPalette.ModeSpeedTint, HubUiPalette.PillBg);

			HubUiHelpers.SetText(_insFeedValue, HubUiHelpers.FormatPoints(snap.FeedLevel));
			HubUiHelpers.SetText(_insOutputValue, HubUiHelpers.FormatPoints(snap.LastOutputLevel));
			bool upgraded = snap.LastOutputLevel > snap.FeedLevel && snap.FeedLevel >= 0;
			HubUiHelpers.SetColor(_insOutputValue, upgraded ? HubUiPalette.Positive : (snap.LastOutputLevel >= 0 ? HubUiPalette.Gold : HubUiPalette.Muted));

			// 输入原料与产物列表（对象池）
			bool hasSlot = hub.TryGetSlot(snap.Index, out var slot);
			RecipeExecuteData data = hasSlot ? slot.recipeExecuteData : null;
			RefreshInspectorInputs(hub, snap, ref slot, data);
			RefreshInspectorProducts(hub, ref slot, data);
		}

		private void RefreshInspectorInputs(HubComponent hub, HubSlotUiSnapshot snap, ref AssemblerComponent slot, RecipeExecuteData data)
		{
			HubUiHelpers.SetText(_insInputsTitle, HubText.TF("molecularHubSlotInputsTitle", snap.InputCount));
			if (snap.MissingInputCount > 0)
			{
				HubUiHelpers.SetText(_insInputsSummary, HubText.TF("molecularHubSlotInputsMissing", snap.MissingInputCount));
				HubUiHelpers.SetColor(_insInputsSummary, HubUiPalette.Warning);
			}
			else
			{
				HubUiHelpers.SetText(_insInputsSummary, HubText.T("molecularHubSlotInputsOk"));
				HubUiHelpers.SetColor(_insInputsSummary, HubUiPalette.Positive);
			}

			int count = 0;
			if (data != null && data.requires != null)
			{
				for (int i = 0; i < data.requires.Length; i++)
				{
					int itemId = data.requires[i];
					if (itemId <= 0)
					{
						continue;
					}
					InputRowView row = GetOrCreateInputRow(count);
					row.Root.gameObject.SetActive(true);
					HubUiHelpers.PositionStretchRow(row.Root, count * InputRowHeight, InputRowHeight);

					int need = ((data.requireCounts != null && i < data.requireCounts.Length && data.requireCounts[i] > 0) ? data.requireCounts[i] : 1);
					int have = ((slot.served != null && i < slot.served.Length) ? slot.served[i] : 0);
					int inc = ((slot.incServed != null && i < slot.incServed.Length) ? slot.incServed[i] : 0);
					int lv = HubPureMath.DerivedServedLevel(have, inc);
					int stock = hub.GetHubStock(itemId);
					bool missing = have < need;

					ItemProto item = LDB.items.Select(itemId);
					HubUiHelpers.SetColor(row.Dot, missing ? HubUiPalette.Warning : HubUiPalette.Positive);
					HubUiHelpers.SetText(row.Name, HubUiHelpers.Truncate((item != null) ? item.name : itemId.ToString(), 9));
					HubUiHelpers.SetColor(row.Name, missing ? HubUiPalette.Warning : HubUiPalette.Body);
					HubUiHelpers.SetText(row.Served, HubText.TF("molecularHubSlotServedShort", have, need));
					HubUiHelpers.SetColor(row.Served, missing ? HubUiPalette.Warning : HubUiPalette.Body);
					HubUiHelpers.SetText(row.Stock, HubText.TF("molecularHubSlotStockShort", stock));
					HubUiHelpers.SetText(row.Level, HubUiHelpers.FormatPoints(lv));
					HubUiHelpers.SetColor(row.Level, lv > 0 ? HubUiPalette.Gold : HubUiPalette.Muted);
					count++;
				}
			}
			for (int i = count; i < _inputPool.Count; i++)
			{
				if (_inputPool[i].Root.gameObject.activeSelf)
				{
					_inputPool[i].Root.gameObject.SetActive(false);
				}
			}
			HubUiHelpers.SetScrollContentHeight(_insInputsContent, _insInputsViewportH, count * InputRowHeight);
		}

		private void RefreshInspectorProducts(HubComponent hub, ref AssemblerComponent slot, RecipeExecuteData data)
		{
			hub.GetAllocationSummary(out bool allocOk, out _, out _, out _, out _, out _, out _);
			HubUiHelpers.SetText(_insProductsStatus, allocOk ? HubText.T("molecularHubInvAllocOk") : HubText.T("molecularHubStatusFull"));
			HubUiHelpers.SetColor(_insProductsStatus, allocOk ? HubUiPalette.Positive : HubUiPalette.Error);

			int count = 0;
			if (data != null && data.products != null)
			{
				for (int i = 0; i < data.products.Length; i++)
				{
					int itemId = data.products[i];
					if (itemId <= 0)
					{
						continue;
					}
					ProductRowView row = GetOrCreateProductRow(count);
					row.Root.gameObject.SetActive(true);
					HubUiHelpers.PositionStretchRow(row.Root, count * ProductRowHeight, ProductRowHeight);

					int perBatch = ((data.productCounts != null && i < data.productCounts.Length && data.productCounts[i] > 0) ? data.productCounts[i] : 1);
					int backed = ((slot.produced != null && i < slot.produced.Length && slot.produced[i] > 0) ? slot.produced[i] : 0);
					int stock = hub.GetHubStock(itemId);

					ItemProto item = LDB.items.Select(itemId);
					HubUiHelpers.SetColor(row.Dot, backed > 0 ? HubUiPalette.Error : HubUiPalette.Positive);
					HubUiHelpers.SetText(row.Name, HubUiHelpers.Truncate((item != null) ? item.name : itemId.ToString(), 9));
					HubUiHelpers.SetText(row.PerBatch, HubText.TF("molecularHubSlotPerBatch", perBatch));
					HubUiHelpers.SetText(row.Backed, HubText.TF("molecularHubSlotBackShort", backed));
					HubUiHelpers.SetColor(row.Backed, backed > 0 ? HubUiPalette.Error : HubUiPalette.Muted);
					HubUiHelpers.SetText(row.Stock, HubText.TF("molecularHubSlotStockShort", stock));
					count++;
				}
			}
			for (int i = count; i < _productPool.Count; i++)
			{
				if (_productPool[i].Root.gameObject.activeSelf)
				{
					_productPool[i].Root.gameObject.SetActive(false);
				}
			}
			HubUiHelpers.SetScrollContentHeight(_insProductsContent, _insProductsViewportH, count * ProductRowHeight);
		}

		private InputRowView GetOrCreateInputRow(int index)
		{
			if (index < _inputPool.Count)
			{
				return _inputPool[index];
			}
			RectTransform rowRt = HubUiHelpers.CreateStretchRowRect(_insInputsContent, $"ins-in-row-{index}", index * InputRowHeight, InputRowHeight);
			Image dot = HubUiHelpers.CreateSolidImage(rowRt, "dot", 8f, 10f, 7f, 7f, HubUiPalette.Positive);
			Text name = UiPageLayout.AddCenteredText(rowRt, "", 12, HubUiPalette.Body, TextAnchor.MiddleLeft, 22f, 0f, 126f, InputRowHeight, "name", wrap: false);
			Text served = UiPageLayout.AddCenteredText(rowRt, "", 12, HubUiPalette.Body, TextAnchor.MiddleRight, 148f, 0f, 72f, InputRowHeight, "served", wrap: false);
			Text stock = UiPageLayout.AddCenteredText(rowRt, "", 12, HubUiPalette.Muted, TextAnchor.MiddleRight, 224f, 0f, 64f, InputRowHeight, "stock", wrap: false);
			Text level = UiPageLayout.AddCenteredText(rowRt, "", 12, HubUiPalette.Gold, TextAnchor.MiddleRight, 290f, 0f, 38f, InputRowHeight, "level", wrap: false);
			InputRowView view = new InputRowView
			{
				Root = rowRt,
				Dot = dot,
				Name = name,
				Served = served,
				Stock = stock,
				Level = level
			};
			_inputPool.Add(view);
			return view;
		}

		private ProductRowView GetOrCreateProductRow(int index)
		{
			if (index < _productPool.Count)
			{
				return _productPool[index];
			}
			RectTransform rowRt = HubUiHelpers.CreateStretchRowRect(_insProductsContent, $"ins-out-row-{index}", index * ProductRowHeight, ProductRowHeight);
			Image dot = HubUiHelpers.CreateSolidImage(rowRt, "dot", 8f, 9f, 7f, 7f, HubUiPalette.Positive);
			Text name = UiPageLayout.AddCenteredText(rowRt, "", 12, HubUiPalette.Body, TextAnchor.MiddleLeft, 22f, 0f, 120f, ProductRowHeight, "name", wrap: false);
			Text perBatch = UiPageLayout.AddCenteredText(rowRt, "", 12, HubUiPalette.Muted, TextAnchor.MiddleRight, 144f, 0f, 62f, ProductRowHeight, "batch", wrap: false);
			Text backed = UiPageLayout.AddCenteredText(rowRt, "", 12, HubUiPalette.Muted, TextAnchor.MiddleRight, 208f, 0f, 54f, ProductRowHeight, "back", wrap: false);
			Text stock = UiPageLayout.AddCenteredText(rowRt, "", 12, HubUiPalette.Body, TextAnchor.MiddleRight, 264f, 0f, 64f, ProductRowHeight, "stock", wrap: false);
			ProductRowView view = new ProductRowView
			{
				Root = rowRt,
				Dot = dot,
				Name = name,
				PerBatch = perBatch,
				Backed = backed,
				Stock = stock
			};
			_productPool.Add(view);
			return view;
		}
	}
}
