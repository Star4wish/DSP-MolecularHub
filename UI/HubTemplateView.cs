using System;
using System.Collections.Generic;
using System.Text;
using DSPCore;
using UnityEngine;
using UnityEngine.UI;

namespace DSPMolecularHub
{
	/// <summary>
	/// 视图 C：配方模板工作台（44px 工具条 + 左 420px 本地模板库 + 右 610px 三态原地工作区）。
	/// 态 1：详情与套用预检；态 2：保存当前 8 槽；态 3：导入 MHT1: 模板码。
	/// 全部列表采用对象池；不弹二级/三级抽屉窗。
	/// </summary>
	internal sealed class HubTemplateView
	{
		private enum WorkspaceMode
		{
			Detail = 0,
			Save = 1,
			Import = 2
		}

		private const float ViewWidth = 1042f;
		private const float ViewHeight = 607f;
		private const float ToolBarH = 44f;
		private const float GapY = 10f;
		private const float GapX = 12f;
		private const float LeftW = 420f;
		private const float RowH = 62f;

		private sealed class TemplateListRow
		{
			public RectTransform Root;
			public RectTransform Card;
			public int BoundIndex = -1;
			public Text Name;
			public Text Meta;
			public Text DateText;
			public UiImageButton[] MiniIcons = new UiImageButton[HubConst.SlotCount];
			public int[] ShownRecipes = new int[HubConst.SlotCount];
		}

		private sealed class PreviewSlotCard
		{
			public RectTransform Card;
			public Image Accent;
			public Text IndexLabel;
			public UiImageButton Icon;
			public int ShownRecipe = -1;
			public Text Name;
			public Text DiffBadge;
			public Text StatusText;
		}

		private readonly UiWindow _window;
		private readonly RectTransform _root;
		private readonly Action _onApplied;

		private HubComponent _hub;
		private WorkspaceMode _mode = WorkspaceMode.Detail;
		private string _searchQuery = "";
		private string _selectedName = "";
		private bool _skipInvalid;
		private HubTemplateRecord _parsedImport;

		private readonly List<HubTemplateRecord> _allTemplates = new List<HubTemplateRecord>(16);
		private readonly List<HubTemplateRecord> _filteredTemplates = new List<HubTemplateRecord>(16);
		private readonly List<TemplateListRow> _rowPool = new List<TemplateListRow>(16);

		// 顶栏
		private InputField _searchInput;
		private Text _countText;
		private UiFlatButton _saveCurrentBtn;
		private UiFlatButton _importBtn;
		private UiFlatButton _copyCurrentBtn;

		// 左栏
		private Text _warnBanner;
		private RectTransform _listContent;
		private float _listViewportH;
		private Text _emptyLibHint;

		// 右栏三态
		private RectTransform _detailGroup;
		private RectTransform _detailEmptyHint;
		private RectTransform _detailBody;
		private Text _detailTitle;
		private UiFlatButton _exportBtn;
		private UiFlatButton _deleteBtn;
		private readonly PreviewSlotCard[] _detailCards = new PreviewSlotCard[HubConst.SlotCount];
		private Text _detailAllocText;
		private UiCheckBox _skipInvalidCheck;
		private UiFlatButton _applyBtn;

		private RectTransform _saveGroup;
		private InputField _saveNameInput;
		private readonly PreviewSlotCard[] _saveCards = new PreviewSlotCard[HubConst.SlotCount];
		private Text _saveHintText;
		private UiFlatButton _saveConfirmBtn;

		private RectTransform _importGroup;
		private InputField _importCodeInput;
		private Text _importErrorText;
		private RectTransform _importPreviewRoot;
		private readonly PreviewSlotCard[] _importCards = new PreviewSlotCard[HubConst.SlotCount];
		private UiFlatButton _importSaveOnlyBtn;
		private UiFlatButton _importSaveAndApplyBtn;

		private bool _suppressSkipEvent;
		private int _lastHubEntityId = -1;
		private int[] _lastHubRecipes = new int[HubConst.SlotCount];

		internal HubTemplateView(UiWindow window, RectTransform parent, Action onApplied)
		{
			_window = window;
			_onApplied = onApplied;
			_root = HubUiHelpers.CreateTopLeftRect(parent, "hub-view-templates", 0f, 0f, ViewWidth, ViewHeight);
			BuildToolbar(_root);
			BuildLibraryList(_root);
			BuildWorkspace(_root);
			SwitchMode(WorkspaceMode.Detail);
		}

		internal void SetVisible(bool visible)
		{
			if (_root != null && _root.gameObject.activeSelf != visible)
			{
				_root.gameObject.SetActive(visible);
			}
		}

		internal bool HasFocusedInput()
		{
			return (_searchInput != null && _searchInput.isFocused)
				|| (_saveNameInput != null && _saveNameInput.isFocused)
				|| (_importCodeInput != null && _importCodeInput.isFocused);
		}

		internal void DefocusInputs()
		{
			if (_searchInput != null && _searchInput.isFocused)
			{
				_searchInput.DeactivateInputField();
			}
			if (_saveNameInput != null && _saveNameInput.isFocused)
			{
				_saveNameInput.DeactivateInputField();
			}
			if (_importCodeInput != null && _importCodeInput.isFocused)
			{
				_importCodeInput.DeactivateInputField();
			}
		}

		internal void OpenSaveMode(HubComponent hub)
		{
			_hub = hub;
			HubTemplateStore.EnsureLoaded();
			ReloadLibrary();
			if (_saveNameInput != null)
			{
				_saveNameInput.text = SuggestTemplateName(hub);
			}
			SwitchMode(WorkspaceMode.Save);
			RefreshSaveWorkspace();
		}

		private void BuildToolbar(RectTransform parent)
		{
			RectTransform bar = UiPageLayout.CreateContentCard(parent, "tpl-toolbar", 0f, 0f, ViewWidth, ToolBarH, strong: false);

			_searchInput = _window.AddInputField(14f, ToolBarH / 2f, bar, "", 13, "tpl-search-input", val =>
			{
				_searchQuery = val ?? "";
				ApplyFilterAndRefreshList();
			}, null);
			UiRectTransformUtils.NormalizeRectWithMidLeft(_searchInput.transform, 14f, ToolBarH / 2f, bar);
			HubUiHelpers.StyleInputField(_searchInput, 290f, 28f, HubText.T("molecularHubTplSearchHint"));

			_countText = UiPageLayout.AddCenteredText(bar, "0 / 64", 12, HubUiPalette.Muted, TextAnchor.MiddleLeft,
				316f, 0f, 70f, ToolBarH, "tpl-count", wrap: false);

			float bx = ViewWidth - 14f;
			bx -= 116f;
			_copyCurrentBtn = HubUiHelpers.CreateFlatButton(bar, "tpl-btn-copy-cur", HubText.T("molecularHubTplExportCurrent"),
				bx, ToolBarH / 2f, 116f, 28f, OnCopyCurrentHubCode, fontSize: 12);
			bx -= 8f + 112f;
			_importBtn = HubUiHelpers.CreateFlatButton(bar, "tpl-btn-import", HubText.T("molecularHubTplImport"),
				bx, ToolBarH / 2f, 112f, 28f, OnOpenImportMode, fontSize: 12);
			bx -= 8f + 132f;
			_saveCurrentBtn = HubUiHelpers.CreateFlatButton(bar, "tpl-btn-save-cur", HubText.T("molecularHubTplSaveCurrent"),
				bx, ToolBarH / 2f, 132f, 28f, () => OpenSaveMode(_hub), fontSize: 12);
		}

		private void BuildLibraryList(RectTransform parent)
		{
			float top = ToolBarH + GapY;
			float h = ViewHeight - top;
			RectTransform card = UiPageLayout.CreateContentCard(parent, "tpl-library-card", 0f, top, LeftW, h, strong: false);

			const float padX = 12f;
			UiPageLayout.AddCenteredText(card, HubText.T("molecularHubTplLibraryTitle"), 14, UiTextTone.Title, TextAnchor.MiddleLeft,
				padX, 8f, 180f, 22f, "tpl-lib-title", wrap: false);
			UiPageLayout.AddCenteredText(card, HubText.T("molecularHubTplLibraryHint"), 11, HubUiPalette.Muted, TextAnchor.MiddleRight,
				padX + 180f, 8f, LeftW - padX * 2f - 180f, 22f, "tpl-lib-hint", wrap: false);
			UiPageLayout.AddHorizontalDivider(card, padX, 34f, LeftW - padX * 2f, UiPageLayout.CardHeaderSeparatorColor, 1f, "tpl-lib-div");

			_warnBanner = UiPageLayout.AddCenteredText(card, "", 11, HubUiPalette.Warning, TextAnchor.MiddleLeft,
				padX, 38f, LeftW - padX * 2f, 28f, "tpl-warn-banner", wrap: true);
			_warnBanner.gameObject.SetActive(false);

			_listViewportH = h - 48f;
			_listContent = UiPageLayout.CreateScrollableArea(card, "tpl-lib-scroll", padX, 40f, LeftW - padX * 2f, _listViewportH, _listViewportH, HubUiPalette.SurfaceDark);

			_emptyLibHint = UiPageLayout.AddCenteredText(card, HubText.T("molecularHubTplEmptyLibrary"), 13, HubUiPalette.Muted, TextAnchor.MiddleCenter,
				padX + 16f, 40f + _listViewportH / 2f - 28f, LeftW - padX * 2f - 32f, 56f, "tpl-lib-empty", wrap: true);
		}

		private void BuildWorkspace(RectTransform parent)
		{
			float top = ToolBarH + GapY;
			float h = ViewHeight - top;
			float w = ViewWidth - LeftW - GapX; // 610px
			RectTransform card = UiPageLayout.CreateContentCard(parent, "tpl-workspace-card", LeftW + GapX, top, w, h, strong: true);

			BuildDetailState(card, w, h);
			BuildSaveState(card, w, h);
			BuildImportState(card, w, h);
		}

		private void BuildDetailState(RectTransform parent, float w, float h)
		{
			_detailGroup = HubUiHelpers.CreateTopLeftRect(parent, "tpl-state-detail", 0f, 0f, w, h);
			_detailEmptyHint = HubUiHelpers.CreateTopLeftRect(_detailGroup, "tpl-detail-empty", 0f, 0f, w, h);
			UiPageLayout.AddCenteredText(_detailEmptyHint, HubText.T("molecularHubTplEmptyLibrary"), 14, HubUiPalette.Muted, TextAnchor.MiddleCenter,
				36f, h / 2f - 24f, w - 72f, 48f, "tpl-detail-empty-txt", wrap: true);

			_detailBody = HubUiHelpers.CreateTopLeftRect(_detailGroup, "tpl-detail-body", 0f, 0f, w, h);
			const float padX = 16f;
			float innerW = w - padX * 2f;

			_detailTitle = UiPageLayout.AddCenteredText(_detailBody, "", 16, UiTextTone.Title, TextAnchor.MiddleLeft,
				padX, 12f, innerW - 180f, 26f, "tpl-detail-title", wrap: false);
			_exportBtn = HubUiHelpers.CreateFlatButton(_detailBody, "tpl-btn-export", HubText.T("molecularHubTplExportBtn"),
				w - padX - 72f - 8f - 86f, 25f, 86f, 26f, OnExportSelected, fontSize: 12);
			_deleteBtn = HubUiHelpers.CreateFlatButton(_detailBody, "tpl-btn-delete", HubText.T("molecularHubTplDeleteBtn"),
				w - padX - 72f, 25f, 72f, 26f, OnDeleteSelected, fontSize: 12);
			UiPageLayout.AddHorizontalDivider(_detailBody, padX, 46f, innerW, UiPageLayout.CardHeaderSeparatorColor, 1f, "tpl-detail-div");

			BuildPreviewGrid(_detailBody, _detailCards, padX, 58f, innerW, 356f);

			RectTransform allocBar = UiPageLayout.CreateContentCard(_detailBody, "tpl-detail-alloc", padX, 426f, innerW, 38f, strong: false);
			_detailAllocText = UiPageLayout.AddCenteredText(allocBar, "", 13, HubUiPalette.Positive, TextAnchor.MiddleLeft,
				12f, 0f, innerW - 24f, 38f, "tpl-detail-alloc-txt", wrap: false);

			_skipInvalidCheck = HubUiFactory.CheckBox(padX, 482f, _detailBody, false, HubText.T("molecularHubTplSkipInvalid"), 13);
			_skipInvalidCheck.gameObject.name = "tpl-skip-invalid";
			UiRectTransformUtils.NormalizeRectWithMidLeft(_skipInvalidCheck, padX, 482f, _detailBody);
			_skipInvalidCheck.OnChecked += checkedNow =>
			{
				if (_suppressSkipEvent)
				{
					return;
				}
				_skipInvalid = checkedNow;
				RefreshDetailWorkspace();
			};
			_skipInvalidCheck.gameObject.SetActive(false);

			_applyBtn = HubUiHelpers.CreateFlatButton(_detailBody, "tpl-btn-apply", HubText.T("molecularHubTplApply"),
				w - padX - 168f, h - 30f, 168f, 34f, OnApplySelected, fontSize: 14);
		}

		private void BuildSaveState(RectTransform parent, float w, float h)
		{
			_saveGroup = HubUiHelpers.CreateTopLeftRect(parent, "tpl-state-save", 0f, 0f, w, h);
			const float padX = 16f;
			float innerW = w - padX * 2f;

			UiPageLayout.AddCenteredText(_saveGroup, HubText.T("molecularHubTplSaveTitle"), 16, UiTextTone.Title, TextAnchor.MiddleLeft,
				padX, 12f, innerW - 84f, 26f, "tpl-save-title", wrap: false);
			HubUiHelpers.CreateFlatButton(_saveGroup, "tpl-save-cancel", HubText.T("molecularHubCancel"),
				w - padX - 72f, 25f, 72f, 26f, () => SwitchMode(WorkspaceMode.Detail), fontSize: 12);
			UiPageLayout.AddHorizontalDivider(_saveGroup, padX, 46f, innerW, UiPageLayout.CardHeaderSeparatorColor, 1f, "tpl-save-div");

			UiPageLayout.AddCenteredText(_saveGroup, HubText.T("molecularHubTplNameLabel"), 13, HubUiPalette.Body, TextAnchor.MiddleLeft,
				padX, 58f, innerW, 20f, "tpl-save-name-lbl", wrap: false);
			_saveNameInput = _window.AddInputField(padX, 98f, _saveGroup, "", 14, "tpl-save-name-input", null, null);
			UiRectTransformUtils.NormalizeRectWithMidLeft(_saveNameInput.transform, padX, 98f, _saveGroup);
			HubUiHelpers.StyleInputField(_saveNameInput, innerW, 32f, HubText.T("molecularHubTplDefaultName"));

			BuildPreviewGrid(_saveGroup, _saveCards, padX, 130f, innerW, 336f);

			_saveHintText = UiPageLayout.AddCenteredText(_saveGroup, "", 12, HubUiPalette.Warning, TextAnchor.MiddleLeft,
				padX, 480f, innerW - 180f, 34f, "tpl-save-hint", wrap: true);

			_saveConfirmBtn = HubUiHelpers.CreateFlatButton(_saveGroup, "tpl-save-confirm", HubText.T("molecularHubTplSaveConfirm"),
				w - padX - 168f, h - 30f, 168f, 34f, OnConfirmSaveCurrent, fontSize: 14);
		}

		private void BuildImportState(RectTransform parent, float w, float h)
		{
			_importGroup = HubUiHelpers.CreateTopLeftRect(parent, "tpl-state-import", 0f, 0f, w, h);
			const float padX = 16f;
			float innerW = w - padX * 2f;

			UiPageLayout.AddCenteredText(_importGroup, HubText.T("molecularHubTplImportTitle"), 16, UiTextTone.Title, TextAnchor.MiddleLeft,
				padX, 12f, innerW - 84f, 26f, "tpl-imp-title", wrap: false);
			HubUiHelpers.CreateFlatButton(_importGroup, "tpl-imp-cancel", HubText.T("molecularHubCancel"),
				w - padX - 72f, 25f, 72f, 26f, () => SwitchMode(WorkspaceMode.Detail), fontSize: 12);
			UiPageLayout.AddHorizontalDivider(_importGroup, padX, 46f, innerW, UiPageLayout.CardHeaderSeparatorColor, 1f, "tpl-imp-div");

			_importCodeInput = _window.AddInputField(padX, 88f, _importGroup, "", 12, "tpl-imp-input", null, null);
			UiRectTransformUtils.NormalizeRectWithMidLeft(_importCodeInput.transform, padX, 88f, _importGroup);
			HubUiHelpers.StyleInputField(_importCodeInput, innerW, 64f, HubText.T("molecularHubTplCodeInputHint"), multiline: true);

			HubUiHelpers.CreateFlatButton(_importGroup, "tpl-imp-paste", HubText.T("molecularHubTplPasteBtn"),
				padX, 140f, 130f, 26f, OnPasteFromClipboard, fontSize: 12);
			HubUiHelpers.CreateFlatButton(_importGroup, "tpl-imp-parse", HubText.T("molecularHubTplParseBtn"),
				padX + 138f, 140f, 130f, 26f, OnParseImportCode, fontSize: 12);

			_importErrorText = UiPageLayout.AddCenteredText(_importGroup, "", 12, HubUiPalette.Error, TextAnchor.MiddleLeft,
				padX + 278f, 127f, innerW - 278f, 26f, "tpl-imp-error", wrap: true);

			_importPreviewRoot = HubUiHelpers.CreateTopLeftRect(_importGroup, "tpl-imp-preview", padX, 166f, innerW, 326f);
			BuildPreviewGrid(_importPreviewRoot, _importCards, 0f, 0f, innerW, 320f);
			_importPreviewRoot.gameObject.SetActive(false);

			_importSaveOnlyBtn = HubUiHelpers.CreateFlatButton(_importGroup, "tpl-imp-save-only", HubText.T("molecularHubTplSaveOnly"),
				w - padX - 168f - 10f - 140f, h - 30f, 140f, 34f, () => SaveImportedTemplate(applyNow: false), fontSize: 13);
			_importSaveAndApplyBtn = HubUiHelpers.CreateFlatButton(_importGroup, "tpl-imp-save-apply", HubText.T("molecularHubTplSaveAndApply"),
				w - padX - 168f, h - 30f, 168f, 34f, () => SaveImportedTemplate(applyNow: true), fontSize: 13);
			HubUiHelpers.SetButtonInteractable(_importSaveOnlyBtn, false);
			HubUiHelpers.SetButtonInteractable(_importSaveAndApplyBtn, false);
		}

		private static void BuildPreviewGrid(RectTransform parent, PreviewSlotCard[] cards, float left, float top, float width, float height)
		{
			const float gapX = 10f;
			const float gapY = 8f;
			float cw = (width - gapX) / 2f;
			float ch = (height - gapY * 3f) / 4f;
			for (int i = 0; i < HubConst.SlotCount; i++)
			{
				int r = i / 2;
				int c = i % 2;
				float x = left + c * (cw + gapX);
				float y = top + r * (ch + gapY);

				RectTransform card = UiPageLayout.CreateContentCard(parent, $"prev-slot-{i + 1}", x, y, cw, ch, strong: false);
				Image accent = HubUiHelpers.CreateSolidImage(card, "accent", 0f, 0f, 3f, ch, HubUiPalette.Empty);
				Text idxLabel = UiPageLayout.AddCenteredText(card, $"#{i + 1}", 11, HubUiPalette.Muted, TextAnchor.MiddleLeft, 10f, 4f, 28f, 16f, "idx", wrap: false);

				UiImageButton icon = HubUiFactory.ImageButton(10f, ch / 2f + 4f, card, null, 34f, 34f);
				icon.gameObject.name = "icon";
				icon.SpriteImage.enabled = false;

				Text name = UiPageLayout.AddCenteredText(card, "", 13, HubUiPalette.Title, TextAnchor.MiddleLeft, 52f, 10f, cw - 118f, 22f, "name", wrap: false);
				Text diff = UiPageLayout.AddCenteredText(card, "", 11, HubUiPalette.Accent, TextAnchor.MiddleRight, cw - 66f, 10f, 56f, 22f, "diff", wrap: false);
				Text status = UiPageLayout.AddCenteredText(card, "", 11, HubUiPalette.Muted, TextAnchor.MiddleLeft, 52f, ch - 28f, cw - 62f, 20f, "status", wrap: false);

				cards[i] = new PreviewSlotCard
				{
					Card = card,
					Accent = accent,
					IndexLabel = idxLabel,
					Icon = icon,
					Name = name,
					DiffBadge = diff,
					StatusText = status
				};
			}
		}

		private void SwitchMode(WorkspaceMode mode)
		{
			_mode = mode;
			_detailGroup.gameObject.SetActive(mode == WorkspaceMode.Detail);
			_saveGroup.gameObject.SetActive(mode == WorkspaceMode.Save);
			_importGroup.gameObject.SetActive(mode == WorkspaceMode.Import);
		}

		private void OnOpenImportMode()
		{
			_parsedImport = null;
			if (_importCodeInput != null)
			{
				_importCodeInput.text = "";
			}
			HubUiHelpers.SetText(_importErrorText, "");
			_importPreviewRoot.gameObject.SetActive(false);
			HubUiHelpers.SetButtonInteractable(_importSaveOnlyBtn, false);
			HubUiHelpers.SetButtonInteractable(_importSaveAndApplyBtn, false);
			SwitchMode(WorkspaceMode.Import);
		}

		internal void Refresh(HubComponent hub)
		{
			_hub = hub;
			HubTemplateStore.EnsureLoaded();
			bool hasHub = hub != null;
			bool canWrite = !DSPGame.IsMenuDemo && hasHub;
			HubUiHelpers.SetButtonInteractable(_saveCurrentBtn, canWrite);
			HubUiHelpers.SetButtonInteractable(_copyCurrentBtn, hasHub);
			HubUiHelpers.SetButtonInteractable(_importBtn, !DSPGame.IsMenuDemo);

			// 仅在模板库变化或枢纽配方变更时重绘预览
			ReloadLibrary();

			int[] cur = hasHub ? hub.ExportRecipes() : new int[HubConst.SlotCount];
			bool hubChanged = (hub != null ? hub.entityId : -1) != _lastHubEntityId;
			if (!hubChanged)
			{
				for (int i = 0; i < HubConst.SlotCount; i++)
				{
					if (cur[i] != _lastHubRecipes[i])
					{
						hubChanged = true;
						break;
					}
				}
			}
			if (hubChanged)
			{
				_lastHubEntityId = (hub != null ? hub.entityId : -1);
				Array.Copy(cur, _lastHubRecipes, HubConst.SlotCount);
			}

			if (_mode == WorkspaceMode.Detail)
			{
				RefreshDetailWorkspace();
			}
			else if (_mode == WorkspaceMode.Save)
			{
				RefreshSaveWorkspace();
			}
			else if (_mode == WorkspaceMode.Import && _parsedImport != null)
			{
				RefreshImportPreview();
			}
		}

		private void ReloadLibrary()
		{
			string warn = HubTemplateStore.LastWarning;
			bool showWarn = !string.IsNullOrEmpty(warn);
			if (_warnBanner.gameObject.activeSelf != showWarn)
			{
				_warnBanner.gameObject.SetActive(showWarn);
			}
			if (showWarn)
			{
				HubUiHelpers.SetText(_warnBanner, warn);
			}

			List<HubTemplateRecord> loaded = HubTemplateStore.GetAll();
			_allTemplates.Clear();
			_allTemplates.AddRange(loaded);
			HubUiHelpers.SetText(_countText, $"{_allTemplates.Count} / {HubTemplateCodec.MaxTemplates}");

			// 默认选中第一条
			if (!string.IsNullOrEmpty(_selectedName) && FindTemplateByName(_selectedName) == null)
			{
				_selectedName = "";
			}
			if (string.IsNullOrEmpty(_selectedName) && _allTemplates.Count > 0)
			{
				_selectedName = _allTemplates[0].Name;
			}
			ApplyFilterAndRefreshList();
		}

		private void ApplyFilterAndRefreshList()
		{
			_filteredTemplates.Clear();
			string q = (_searchQuery ?? "").Trim();
			for (int i = 0; i < _allTemplates.Count; i++)
			{
				HubTemplateRecord rec = _allTemplates[i];
				if (q.Length == 0 || MatchesSearch(rec, q))
				{
					_filteredTemplates.Add(rec);
				}
			}

			int count = _filteredTemplates.Count;
			for (int i = 0; i < count; i++)
			{
				TemplateListRow row = GetOrCreateTemplateRow(i);
				row.Root.gameObject.SetActive(true);
				row.BoundIndex = i;
				HubUiHelpers.PositionStretchRow(row.Root, i * RowH, RowH);

				HubTemplateRecord rec = _filteredTemplates[i];
				bool selected = string.Equals(rec.Name, _selectedName, StringComparison.OrdinalIgnoreCase);
				UiPageLayout.SetCardState(row.Card, selected ? CardVisualState.Selected : CardVisualState.Normal);

				HubUiHelpers.SetText(row.Name, HubUiHelpers.Truncate(rec.Name, 16));
				int filled = CountNonEmpty(rec.Recipes);
				bool hasIssue = HasAnyRecipeIssue(rec.Recipes);
				string meta = filled == 0
					? HubText.T("molecularHubTplEmptyTag")
					: HubText.TF("molecularHubTplSlotsCount", filled);
				meta += " · " + HubText.T(hasIssue ? "molecularHubTplIssueTag" : "molecularHubTplOkTag");
				HubUiHelpers.SetText(row.Meta, meta);
				HubUiHelpers.SetColor(row.Meta, hasIssue ? HubUiPalette.Warning : HubUiPalette.Positive);

				string dateStr = rec.UpdatedAtUtc > 0 ? new DateTime(rec.UpdatedAtUtc, DateTimeKind.Utc).ToLocalTime().ToString("yyyy-MM-dd") : "";
				HubUiHelpers.SetText(row.DateText, dateStr);

				for (int s = 0; s < HubConst.SlotCount; s++)
				{
					int rid = (rec.Recipes != null && s < rec.Recipes.Length) ? rec.Recipes[s] : 0;
					if (row.ShownRecipes[s] != rid)
					{
						row.ShownRecipes[s] = rid;
						RecipeProto p = (rid > 0) ? LDB.recipes.Select(rid) : null;
						HubUiHelpers.SafeSetIcon(row.MiniIcons[s], p);
					}
				}
			}

			for (int i = count; i < _rowPool.Count; i++)
			{
				if (_rowPool[i].Root.gameObject.activeSelf)
				{
					_rowPool[i].Root.gameObject.SetActive(false);
				}
			}
			_emptyLibHint.gameObject.SetActive(_allTemplates.Count == 0);
			HubUiHelpers.SetScrollContentHeight(_listContent, _listViewportH, count * RowH);
		}

		private TemplateListRow GetOrCreateTemplateRow(int index)
		{
			if (index < _rowPool.Count)
			{
				return _rowPool[index];
			}
			RectTransform rowRt = HubUiHelpers.CreateStretchRowRect(_listContent, $"tpl-row-{index}", index * RowH, RowH);
			RectTransform card = UiPageLayout.CreateContentCard(rowRt, "card", 0f, 2f, LeftW - 36f, RowH - 4f, strong: false);
			Image bg = card.GetComponent<Image>();
			if (bg != null)
			{
				bg.raycastTarget = true;
			}
			TemplateListRow view = new TemplateListRow
			{
				Root = rowRt,
				Card = card,
				BoundIndex = index
			};
			for (int s = 0; s < HubConst.SlotCount; s++)
			{
				view.ShownRecipes[s] = -1;
			}
			HubCardPointerHandler handler = card.gameObject.AddComponent<HubCardPointerHandler>();
			handler.SlotIndex = index;
			handler.OnSelect = _ =>
			{
				if (view.BoundIndex >= 0 && view.BoundIndex < _filteredTemplates.Count)
				{
					_selectedName = _filteredTemplates[view.BoundIndex].Name;
					_skipInvalid = false;
					_suppressSkipEvent = true;
					_skipInvalidCheck.WithCheck(false);
					_suppressSkipEvent = false;
					SwitchMode(WorkspaceMode.Detail);
					ApplyFilterAndRefreshList();
					RefreshDetailWorkspace();
				}
			};

			view.Name = UiPageLayout.AddCenteredText(card, "", 13, HubUiPalette.Title, TextAnchor.MiddleLeft, 10f, 4f, 210f, 20f, "name", wrap: false);
			view.Name.raycastTarget = false;
			view.Meta = UiPageLayout.AddCenteredText(card, "", 11, HubUiPalette.Positive, TextAnchor.MiddleRight, 222f, 4f, LeftW - 36f - 232f, 20f, "meta", wrap: false);
			view.Meta.raycastTarget = false;

			for (int s = 0; s < HubConst.SlotCount; s++)
			{
				UiImageButton mini = HubUiFactory.ImageButton(10f + s * 23f, 40f, card, null, 20f, 20f);
				mini.gameObject.name = $"mini-{s}";
				mini.SpriteImage.enabled = false;
				if (mini.UiButton != null && mini.UiButton.button != null)
				{
					mini.UiButton.button.interactable = false;
				}
				view.MiniIcons[s] = mini;
			}
			view.DateText = UiPageLayout.AddCenteredText(card, "", 11, HubUiPalette.Muted, TextAnchor.MiddleRight, 250f, 30f, LeftW - 36f - 260f, 20f, "date", wrap: false);
			view.DateText.raycastTarget = false;

			_rowPool.Add(view);
			return view;
		}

		private void RefreshDetailWorkspace()
		{
			HubTemplateRecord rec = FindTemplateByName(_selectedName);
			bool hasRec = rec != null;
			_detailEmptyHint.gameObject.SetActive(!hasRec);
			_detailBody.gameObject.SetActive(hasRec);
			if (!hasRec)
			{
				return;
			}

			HubUiHelpers.SetText(_detailTitle, rec.Name);
			bool canWrite = !DSPGame.IsMenuDemo;
			HubUiHelpers.SetButtonInteractable(_deleteBtn, canWrite);
			HubUiHelpers.SetButtonInteractable(_exportBtn, true);

			int[] curRecipes = (_hub != null) ? _hub.ExportRecipes() : new int[HubConst.SlotCount];
			string[] issues = new string[HubConst.SlotCount];
			bool hasAnyIssue = false;
			bool allocOk = true;
			string allocReason = "";
			int reqGrids = 0;
			int totalGrids = HubConst.GridCount;
			bool identical = true;

			if (_hub != null)
			{
				_hub.PreviewTemplateRecipes(
					rec.Recipes,
					_skipInvalid,
					out _,
					out issues,
					out allocOk,
					out allocReason,
					out reqGrids,
					out totalGrids,
					out _,
					out identical);
				for (int i = 0; i < issues.Length; i++)
				{
					if (!string.IsNullOrEmpty(issues[i]))
					{
						hasAnyIssue = true;
						break;
					}
				}
			}
			else
			{
				hasAnyIssue = ValidateRecipesOffline(rec.Recipes, issues);
			}

			PopulatePreviewGrid(_detailCards, rec.Recipes, curRecipes, issues);

			if (_hub == null)
			{
				HubUiHelpers.SetText(_detailAllocText, HubText.T("molecularHubTplNoHub"));
				HubUiHelpers.SetColor(_detailAllocText, HubUiPalette.Warning);
				HubUiHelpers.SetButtonInteractable(_applyBtn, false);
			}
			else if (allocOk)
			{
				string txt = identical
					? HubText.T("molecularHubTplNoChange")
					: HubText.TF("molecularHubTplAllocPreviewOk", reqGrids, totalGrids);
				HubUiHelpers.SetText(_detailAllocText, txt);
				HubUiHelpers.SetColor(_detailAllocText, identical ? HubUiPalette.Muted : HubUiPalette.Positive);
				HubUiHelpers.SetButtonInteractable(_applyBtn, canWrite && !identical);
			}
			else
			{
				HubUiHelpers.SetText(_detailAllocText, HubText.TF("molecularHubTplAllocPreviewFail", allocReason));
				HubUiHelpers.SetColor(_detailAllocText, HubUiPalette.Error);
				HubUiHelpers.SetButtonInteractable(_applyBtn, false);
			}

			_skipInvalidCheck.gameObject.SetActive(hasAnyIssue);
		}

		private void RefreshSaveWorkspace()
		{
			if (_hub == null)
			{
				HubUiHelpers.SetText(_saveHintText, HubText.T("molecularHubTplNoHub"));
				HubUiHelpers.SetButtonInteractable(_saveConfirmBtn, false);
				return;
			}
			int[] cur = _hub.ExportRecipes();
			string[] issues = new string[HubConst.SlotCount];
			PopulatePreviewGrid(_saveCards, cur, cur, issues);

			bool allEmpty = HubTemplateCodec.IsAllEmpty(cur);
			bool canSave = !DSPGame.IsMenuDemo && !allEmpty;
			HubUiHelpers.SetText(_saveHintText, allEmpty ? HubText.T("molecularHubTplEmptySaveBlock") : "");
			HubUiHelpers.SetButtonInteractable(_saveConfirmBtn, canSave);
		}

		private void RefreshImportPreview()
		{
			if (_parsedImport == null)
			{
				_importPreviewRoot.gameObject.SetActive(false);
				HubUiHelpers.SetButtonInteractable(_importSaveOnlyBtn, false);
				HubUiHelpers.SetButtonInteractable(_importSaveAndApplyBtn, false);
				return;
			}
			_importPreviewRoot.gameObject.SetActive(true);
			int[] cur = (_hub != null) ? _hub.ExportRecipes() : new int[HubConst.SlotCount];
			string[] issues = new string[HubConst.SlotCount];
			ValidateRecipesOffline(_parsedImport.Recipes, issues);
			PopulatePreviewGrid(_importCards, _parsedImport.Recipes, cur, issues);

			bool canWrite = !DSPGame.IsMenuDemo;
			HubUiHelpers.SetButtonInteractable(_importSaveOnlyBtn, canWrite);
			HubUiHelpers.SetButtonInteractable(_importSaveAndApplyBtn, canWrite && _hub != null);
		}

		private static void PopulatePreviewGrid(PreviewSlotCard[] cards, int[] recipes, int[] currentRecipes, string[] issues)
		{
			for (int i = 0; i < HubConst.SlotCount; i++)
			{
				int target = (recipes != null && i < recipes.Length) ? recipes[i] : 0;
				int cur = (currentRecipes != null && i < currentRecipes.Length) ? currentRecipes[i] : 0;
				string issue = (issues != null && i < issues.Length) ? issues[i] : null;
				PreviewSlotCard card = cards[i];

				RecipeProto proto = (target > 0) ? LDB.recipes.Select(target) : null;
				if (card.ShownRecipe != target)
				{
					card.ShownRecipe = target;
					HubUiHelpers.SafeSetIcon(card.Icon, proto);
				}

				if (target <= 0)
				{
					HubUiHelpers.SetText(card.Name, HubText.T("molecularHubSlotEmptyCardTitle"));
					HubUiHelpers.SetColor(card.Name, HubUiPalette.Muted);
				}
				else
				{
					HubUiHelpers.SetText(card.Name, HubUiHelpers.Truncate((proto != null) ? proto.name : $"ID {target}", 10));
					HubUiHelpers.SetColor(card.Name, HubUiPalette.Title);
				}

				if (target == cur)
				{
					HubUiHelpers.SetText(card.DiffBadge, HubText.T("molecularHubTplDiffSame"));
					HubUiHelpers.SetColor(card.DiffBadge, HubUiPalette.Muted);
				}
				else if (cur <= 0 && target > 0)
				{
					HubUiHelpers.SetText(card.DiffBadge, HubText.T("molecularHubTplDiffNew"));
					HubUiHelpers.SetColor(card.DiffBadge, HubUiPalette.Positive);
				}
				else if (cur > 0 && target <= 0)
				{
					HubUiHelpers.SetText(card.DiffBadge, HubText.T("molecularHubTplDiffClear"));
					HubUiHelpers.SetColor(card.DiffBadge, HubUiPalette.Warning);
				}
				else
				{
					HubUiHelpers.SetText(card.DiffBadge, HubText.T("molecularHubTplDiffReplace"));
					HubUiHelpers.SetColor(card.DiffBadge, HubUiPalette.Accent);
				}

				if (!string.IsNullOrEmpty(issue))
				{
					HubUiHelpers.SetColor(card.Accent, HubUiPalette.Error);
					HubUiHelpers.SetText(card.StatusText, "✕ " + issue);
					HubUiHelpers.SetColor(card.StatusText, HubUiPalette.Error);
				}
				else if (target <= 0)
				{
					HubUiHelpers.SetColor(card.Accent, HubUiPalette.Empty);
					HubUiHelpers.SetText(card.StatusText, "");
				}
				else
				{
					HubUiHelpers.SetColor(card.Accent, HubUiPalette.Positive);
					HubUiHelpers.SetText(card.StatusText, "✓ " + HubText.T("molecularHubTplIssueOk"));
					HubUiHelpers.SetColor(card.StatusText, HubUiPalette.Positive);
				}
			}
		}

		private void OnConfirmSaveCurrent()
		{
			if (_hub == null)
			{
				UIRealtimeTip.Popup(HubText.T("molecularHubTplNoHub"));
				return;
			}
			int[] recipes = _hub.ExportRecipes();
			if (HubTemplateCodec.IsAllEmpty(recipes))
			{
				UIRealtimeTip.Popup(HubText.T("molecularHubTplEmptySaveBlock"));
				return;
			}
			string rawName = (_saveNameInput != null) ? _saveNameInput.text : "";
			TrySaveTemplateWithOverwriteConfirm(rawName, recipes, applyAfterSave: false);
		}

		private void TrySaveTemplateWithOverwriteConfirm(string rawName, int[] recipes, bool applyAfterSave)
		{
			if (!HubTemplateCodec.ValidateName(rawName, out string normalized, out string errKey))
			{
				UIRealtimeTip.Popup(HubText.T(errKey));
				return;
			}
			if (!HubTemplateStore.SaveOrOverwrite(normalized, recipes, overwrite: false, out bool conflict, out string err))
			{
				if (conflict)
				{
					HubDialogs.ShowConfirm(
						HubText.T("molecularHubTabTemplates"),
						HubText.TF("molecularHubTplOverwrite", normalized),
						onConfirm: () =>
						{
							if (!HubTemplateStore.SaveOrOverwrite(normalized, recipes, overwrite: true, out _, out string err2))
							{
								UIRealtimeTip.Popup(err2);
								return;
							}
							OnTemplateSavedSuccess(normalized, recipes, applyAfterSave);
						},
						onCancel: null,
						confirmText: HubText.T("molecularHubConfirm"),
						cancelText: HubText.T("molecularHubCancel"));
					return;
				}
				UIRealtimeTip.Popup(err);
				return;
			}
			OnTemplateSavedSuccess(normalized, recipes, applyAfterSave);
		}

		private void OnTemplateSavedSuccess(string name, int[] recipes, bool applyAfterSave)
		{
			_selectedName = name;
			_skipInvalid = false;
			_suppressSkipEvent = true;
			_skipInvalidCheck.WithCheck(false);
			_suppressSkipEvent = false;
			UIRealtimeTip.Popup(HubText.TF("molecularHubTplSaved", name));
			ReloadLibrary();
			SwitchMode(WorkspaceMode.Detail);
			RefreshDetailWorkspace();
			if (applyAfterSave)
			{
				ApplyTemplateRecord(name, recipes, skipInvalid: false);
			}
		}

		private void OnExportSelected()
		{
			HubTemplateRecord rec = FindTemplateByName(_selectedName);
			if (rec == null)
			{
				return;
			}
			ExportToClipboard(rec.Name, rec.Recipes);
		}

		private void OnCopyCurrentHubCode()
		{
			if (_hub == null)
			{
				UIRealtimeTip.Popup(HubText.T("molecularHubTplNoHub"));
				return;
			}
			string name = SuggestTemplateName(_hub);
			ExportToClipboard(name, _hub.ExportRecipes());
		}

		private static void ExportToClipboard(string name, int[] recipes)
		{
			try
			{
				string code = HubTemplateCodec.EncodeCode(name, recipes);
				int bytes = Encoding.UTF8.GetByteCount(code);
				try
				{
					GUIUtility.systemCopyBuffer = code;
					UIRealtimeTip.Popup(HubText.TF("molecularHubTplCodeCopied", bytes));
				}
				catch
				{
					HubDialogs.ShowMessage(HubText.T("molecularHubTabTemplates"), HubText.T("molecularHubTplCodeManualCopy") + "\n\n" + code, HubText.T("molecularHubClose"), null);
				}
			}
			catch (Exception ex)
			{
				UIRealtimeTip.Popup(HubText.TF("molecularHubTplIoFail", ex.Message));
			}
		}

		private void OnDeleteSelected()
		{
			HubTemplateRecord rec = FindTemplateByName(_selectedName);
			if (rec == null)
			{
				return;
			}
			string targetName = rec.Name;
			HubDialogs.ShowConfirm(
				HubText.T("molecularHubTabTemplates"),
				HubText.TF("molecularHubTplConfirmDelete", targetName),
				onConfirm: () =>
				{
					if (!HubTemplateStore.Delete(targetName, out string err))
					{
						UIRealtimeTip.Popup(err);
						return;
					}
					UIRealtimeTip.Popup(HubText.TF("molecularHubTplDeleted", targetName));
					_selectedName = "";
					ReloadLibrary();
					RefreshDetailWorkspace();
				},
				onCancel: null,
				confirmText: HubText.T("molecularHubConfirm"),
				cancelText: HubText.T("molecularHubCancel"));
		}

		private void OnApplySelected()
		{
			HubTemplateRecord rec = FindTemplateByName(_selectedName);
			if (rec == null)
			{
				return;
			}
			ApplyTemplateRecord(rec.Name, rec.Recipes, _skipInvalid);
		}

		private void ApplyTemplateRecord(string name, int[] recipes, bool skipInvalid)
		{
			if (_hub == null)
			{
				UIRealtimeTip.Popup(HubText.T("molecularHubTplNoHub"));
				return;
			}
			Action execute = () =>
			{
				if (!_hub.TryApplyTemplateRecipes(recipes, skipInvalid, out int changed, out int skipped, out string failReason))
				{
					UIRealtimeTip.Popup(HubText.TF("molecularHubTplApplyFail", failReason));
					return;
				}
				if (changed == 0)
				{
					UIRealtimeTip.Popup(HubText.T("molecularHubTplNoChange"));
				}
				else if (skipped > 0)
				{
					UIRealtimeTip.Popup(HubText.TF("molecularHubTplAppliedSkipped", name, changed, skipped));
				}
				else
				{
					UIRealtimeTip.Popup(HubText.TF("molecularHubTplApplied", name, changed));
				}
				_onApplied?.Invoke();
				RefreshDetailWorkspace();
			};

			if (HubTemplateCodec.IsAllEmpty(recipes))
			{
				HubDialogs.ShowConfirm(
					HubText.T("molecularHubTabTemplates"),
					HubText.T("molecularHubTplConfirmClear"),
					onConfirm: execute,
					onCancel: null,
					confirmText: HubText.T("molecularHubConfirm"),
					cancelText: HubText.T("molecularHubCancel"));
				return;
			}
			execute();
		}

		private void OnPasteFromClipboard()
		{
			try
			{
				string text = GUIUtility.systemCopyBuffer;
				if (_importCodeInput != null)
				{
					_importCodeInput.text = text ?? "";
				}
				OnParseImportCode();
			}
			catch (Exception ex)
			{
				HubUiHelpers.SetText(_importErrorText, HubText.TF("molecularHubTplIoFail", ex.Message));
			}
		}

		private void OnParseImportCode()
		{
			_parsedImport = null;
			string raw = (_importCodeInput != null) ? _importCodeInput.text : "";
			if (!HubTemplateCodec.TryDecodeCode(raw, out HubTemplateRecord rec, out string errKey))
			{
				HubUiHelpers.SetText(_importErrorText, HubText.T(errKey));
				RefreshImportPreview();
				return;
			}
			HubUiHelpers.SetText(_importErrorText, "");
			_parsedImport = rec;
			RefreshImportPreview();
		}

		private void SaveImportedTemplate(bool applyNow)
		{
			if (_parsedImport == null)
			{
				return;
			}
			TrySaveTemplateWithOverwriteConfirm(_parsedImport.Name, _parsedImport.Recipes, applyAfterSave: applyNow);
		}

		private HubTemplateRecord FindTemplateByName(string name)
		{
			if (string.IsNullOrEmpty(name))
			{
				return null;
			}
			for (int i = 0; i < _allTemplates.Count; i++)
			{
				if (string.Equals(_allTemplates[i].Name, name, StringComparison.OrdinalIgnoreCase))
				{
					return _allTemplates[i];
				}
			}
			return null;
		}

		private static bool MatchesSearch(HubTemplateRecord rec, string query)
		{
			if (rec == null)
			{
				return false;
			}
			if (!string.IsNullOrEmpty(rec.Name) && rec.Name.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0)
			{
				return true;
			}
			if (rec.Recipes != null)
			{
				for (int i = 0; i < rec.Recipes.Length; i++)
				{
					int rid = rec.Recipes[i];
					if (rid <= 0)
					{
						continue;
					}
					RecipeProto p = LDB.recipes.Select(rid);
					if (p != null && !string.IsNullOrEmpty(p.name) && p.name.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0)
					{
						return true;
					}
				}
			}
			return false;
		}

		private static int CountNonEmpty(int[] recipes)
		{
			if (recipes == null)
			{
				return 0;
			}
			int n = 0;
			for (int i = 0; i < HubConst.SlotCount && i < recipes.Length; i++)
			{
				if (recipes[i] > 0)
				{
					n++;
				}
			}
			return n;
		}

		private static bool ValidateRecipesOffline(int[] recipes, string[] issues)
		{
			GameHistoryData history = GameMain.history;
			bool any = false;
			for (int i = 0; i < HubConst.SlotCount; i++)
			{
				int rid = (recipes != null && i < recipes.Length) ? recipes[i] : 0;
				issues[i] = null;
				if (rid <= 0)
				{
					continue;
				}
				RecipeProto proto = LDB.recipes.Select(rid);
				if (proto == null)
				{
					issues[i] = HubText.T("molecularHubTplIssueMissing");
					any = true;
				}
				else if (!HubConst.IsRecipeTypeAllowed(proto.Type))
				{
					issues[i] = HubText.T("molecularHubTplIssueType");
					any = true;
				}
				else if (history != null && !history.RecipeUnlocked(rid))
				{
					issues[i] = HubText.T("molecularHubTplIssueLocked");
					any = true;
				}
			}
			return any;
		}

		private static bool HasAnyRecipeIssue(int[] recipes)
		{
			string[] tmp = new string[HubConst.SlotCount];
			return ValidateRecipesOffline(recipes, tmp);
		}

		private static string SuggestTemplateName(HubComponent hub)
		{
			if (hub == null)
			{
				return HubText.T("molecularHubTplDefaultName");
			}
			int[] recipes = hub.ExportRecipes();
			List<string> names = new List<string>(2);
			for (int i = 0; i < recipes.Length && names.Count < 2; i++)
			{
				if (recipes[i] <= 0)
				{
					continue;
				}
				RecipeProto p = LDB.recipes.Select(recipes[i]);
				if (p != null && !string.IsNullOrEmpty(p.name))
				{
					names.Add(p.name);
				}
			}
			if (names.Count == 0)
			{
				return HubText.T("molecularHubTplDefaultName");
			}
			string combined = string.Join("+", names);
			if (combined.Length > HubTemplateCodec.MaxNameChars)
			{
				combined = combined.Substring(0, HubTemplateCodec.MaxNameChars);
			}
			return combined;
		}
	}
}
