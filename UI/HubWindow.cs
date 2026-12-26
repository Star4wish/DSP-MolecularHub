using System;
using System.Text;
using DSPCore;
using UnityEngine;
using UnityEngine.UI;

namespace DSPMolecularHub
{
	/// <summary>
	/// 分子装配枢纽主窗口壳体（DSPCore 原生 1082×767）。
	/// 负责顶栏三 Tab 导航、异常胶囊快捷跳转、全局遥测、60格仓库联动与 10Hz 刷新调度。
	/// 已彻底废除右键借壳打开原版 UIAssemblerWindow 只读镜像逻辑。
	/// </summary>
	internal sealed class HubWindow : UiWindow
	{
		private enum HubTab
		{
			Slots = 0,
			Inventory = 1,
			Templates = 2
		}

		private const int SlotCount = HubConst.SlotCount;
		private const float RootTopInset = 54f;
		private const float RootSideInset = 20f;
		private const float RootBottomInset = 14f;

		public static HubWindow Instance;
		public static bool DebugEnabled;

		private PlanetFactory factory;
		private HubComponent hub;
		private int entityId;

		private HubTab _activeTab = HubTab.Slots;
		private int _selectedSlot;
		private int _pickingSlot = -1;

		// 顶栏控件
		private readonly UiFlatButton[] _tabButtons = new UiFlatButton[3];
		private UiFlatButton _pillMissing;
		private UiFlatButton _pillFull;
		private UiFlatButton _pillNoPower;
		private Text _powerText;
		private Image _storageDot;
		private UiFlatButton _storageBadgeBtn;
		private Text _footerHintText;

		// 三大子视图
		private HubSlotsView _slotsView;
		private HubInventoryView _inventoryView;
		private HubTemplateView _templateView;

		// 10Hz 数据与速率采样（实例字段，避免跨档污染）
		private readonly HubSlotUiSnapshot[] _snapshots = new HubSlotUiSnapshot[SlotCount];
		private readonly float[] rateStamp = new float[SlotCount];
		private readonly int[] rateCycle = new int[SlotCount];
		private readonly float[] ratePerMin = new float[SlotCount];
		private readonly int[] rateLastRecipe = new int[SlotCount];
		private float _nextUiRefresh;

		private int _firstMissingSlot = -1;
		private int _firstFullSlot = -1;
		private int _firstNoPowerSlot = -1;

		private static int reopenAfterStorageEntity;
		private static int keepOpenWithStorageEntity;

		private StringBuilder _dbgSb;
		private float _dbgNext;

		public bool IsOpen => active && gameObject.activeSelf;

		internal static bool ShouldKeepOpenWithStorage => keepOpenWithStorageEntity > 0;

		/// <summary>原版仓库窗开着期间保持枢纽窗常驻；其它功能窗口仍按原版 ShutAllFunctionWindow 一起关闭。</summary>
		public override bool IsWindowFunctional()
		{
			return keepOpenWithStorageEntity <= 0;
		}

		public static void EnsureCreated()
		{
			if (Instance != null && !Instance.destroyed)
			{
				return;
			}
			if (UIRoot.instance == null || UIRoot.instance.uiGame == null)
			{
				Plugin.Log.LogWarning("创建枢纽窗口：UI 系统尚未就绪，稍后重试。");
				return;
			}
			Instance = Plugin.Mod.CreateWindow<HubWindow>("molecularhub-window", HubText.T("molecularHubName"));
			if (Instance == null)
			{
				Plugin.Log.LogError("创建枢纽窗口失败：DSPCore UiWindowManager.CreateWindow 返回 null。");
				return;
			}
			Plugin.Log.LogDebug("枢纽窗口已由 DSPCore UiWindow 创建。");
		}

		public static void OpenFor(int newEntityId)
		{
			EnsureCreated();
			if (Instance == null)
			{
				Plugin.Log.LogError("打开枢纽窗口失败：窗口对象创建失败。");
				return;
			}
			Instance.OpenForEntity(newEntityId);
		}

		public static void CloseCurrent()
		{
			if (Instance != null && Instance.IsOpen)
			{
				Instance.Close();
			}
		}

		internal static void CancelReopenAfterStorage()
		{
			reopenAfterStorageEntity = 0;
			keepOpenWithStorageEntity = 0;
		}

		private static void EnsureHubOpenWithStorage()
		{
			if (keepOpenWithStorageEntity <= 0)
			{
				return;
			}
			if (Instance != null && Instance.IsOpen)
			{
				return;
			}
			UIGame uiGame = ((UIRoot.instance != null) ? UIRoot.instance.uiGame : null);
			UIStorageWindow storageWindow = ((uiGame != null) ? uiGame.storageWindow : null);
			if (storageWindow == null || !storageWindow.active)
			{
				if (storageWindow == null)
				{
					keepOpenWithStorageEntity = 0;
				}
				return;
			}
			int num = keepOpenWithStorageEntity;
			try
			{
				OpenFor(num);
				Plugin.Log.LogDebug($"[ui] 原版仓库窗开着 → 保持枢纽窗口开启：entity={num}");
			}
			catch (Exception ex)
			{
				Plugin.Log.LogWarning("[ui] 补开枢纽窗口失败：" + ex.Message);
			}
		}

		internal static void OnVanillaStorageClosed()
		{
			keepOpenWithStorageEntity = 0;
			int num = reopenAfterStorageEntity;
			reopenAfterStorageEntity = 0;
			if (num <= 0)
			{
				return;
			}
			try
			{
				OpenFor(num);
				Plugin.Log.LogDebug($"[ui] 原版仓库窗关闭 → 重新打开枢纽窗口：entity={num}");
			}
			catch (Exception ex)
			{
				Plugin.Log.LogWarning("[ui] 重开枢纽窗口失败：" + ex.Message);
			}
		}

		public void OpenVanillaStorage(bool rememberReopen = false)
		{
			try
			{
				if (factory == null || entityId <= 0 || factory.entityPool == null || entityId >= factory.entityPool.Length)
				{
					return;
				}
				int storageId = factory.entityPool[entityId].storageId;
				if (storageId <= 0 || UIRoot.instance == null || UIRoot.instance.uiGame == null)
				{
					return;
				}
				HubComponent hubComponent = HubRegistry.FindByEntity(factory, entityId);
				if (hubComponent != null)
				{
					hubComponent.RefreshAutomationLimit();
				}
				UIGame uiGame = UIRoot.instance.uiGame;
				if (uiGame.storageWindow == null)
				{
					return;
				}
				uiGame.storageWindow.storageId = storageId;
				reopenAfterStorageEntity = 0;
				keepOpenWithStorageEntity = (rememberReopen ? entityId : 0);
				uiGame.ShutAllFunctionWindow();
				uiGame.OpenPlayerInventory();
				uiGame.OpenStorageWindow();
				Plugin.Log.LogDebug($"[ui] 打开原版仓库窗口：hub={entityId} storageId={storageId}");
			}
			catch (Exception ex)
			{
				Plugin.Log.LogWarning("打开原版仓库窗口失败：" + ex.Message);
			}
		}

		public static void Tick()
		{
			EnsureHubOpenWithStorage();
		}

		public void LogSlotIds(HubComponent h)
		{
			try
			{
				if (h != null)
				{
					StringBuilder stringBuilder = new StringBuilder(160);
					stringBuilder.Append("槽位 assemblerPool id：");
					for (int i = 0; i < SlotCount; i++)
					{
						stringBuilder.AppendFormat("[{0}]={1} ", i, h.GetSlotPoolId(i));
					}
					stringBuilder.Append("接口位=").Append(h.InterfacePoolId);
					Plugin.Log.LogDebug(stringBuilder.ToString());
				}
			}
			catch (Exception ex)
			{
				Plugin.Log.LogWarning("打印槽位 id 失败：" + ex.Message);
			}
		}

		private void OpenForEntity(int newEntityId)
		{
			reopenAfterStorageEntity = 0;
			if (GameMain.localPlanet == null || GameMain.localPlanet.factory == null || (IsOpen && entityId == newEntityId && hub != null))
			{
				return;
			}
			factory = GameMain.localPlanet.factory;
			entityId = newEntityId;
			hub = HubRegistry.FindByEntity(factory, entityId);
			if (hub == null)
			{
				Plugin.Log.LogError($"打开枢纽窗口失败：实体 {newEntityId} 拿不到 HubComponent。");
				Close();
				return;
			}
			transform.SetAsLastSibling();
			Patches.HookFastTransfer(attach: true);
			if (GameMain.mainPlayer != null)
			{
				GameMain.mainPlayer.SetHandItems(0, 0);
			}
			if (UIRecipePicker.isOpened)
			{
				UIRecipePicker.Close();
			}
			_pickingSlot = -1;
			_selectedSlot = PickInitialSlot();
			Array.Clear(rateStamp, 0, rateStamp.Length);
			Array.Clear(ratePerMin, 0, ratePerMin.Length);
			Array.Clear(rateLastRecipe, 0, rateLastRecipe.Length);
			_nextUiRefresh = 0f;

			if (!active)
			{
				Open();
			}
			else
			{
				UpdateUI();
			}
		}

		private int PickInitialSlot()
		{
			if (hub == null)
			{
				return 0;
			}
			int firstNonEmpty = -1;
			for (int i = 0; i < SlotCount; i++)
			{
				HubSlotUiSnapshot snap = hub.GetSlotUiSnapshot(i);
				if (snap.Status == HubSlotStatus.OutputFull || snap.Status == HubSlotStatus.MissingInput)
				{
					return i;
				}
				if (firstNonEmpty < 0 && snap.RecipeId > 0)
				{
					firstNonEmpty = i;
				}
			}
			return firstNonEmpty >= 0 ? firstNonEmpty : 0;
		}

		public override void _OnCreate()
		{
			base._OnCreate();
			RectTransform root = GetComponent<RectTransform>();
			root.sizeDelta = new Vector2(WindowWidth, WindowHeight);

			float contentW = WindowWidth - RootSideInset * 2f;
			RectTransform topBar = UiPageLayout.CreateContentCard(root, "hub-top-bar", RootSideInset, RootTopInset, contentW, 46f, strong: false);
			RectTransform topInner = HubUiHelpers.CreateTopLeftRect(topBar, "hub-top-inner", 10f, 4f, contentW - 20f, 38f);
			BuildTopBar(topInner);

			float hostTop = RootTopInset + 46f + 8f;
			RectTransform viewHost = HubUiHelpers.CreateTopLeftRect(root, "hub-view-host", RootSideInset, hostTop, contentW, 607f);
			_slotsView = new HubSlotsView(
				viewHost,
				onSelectSlot: OnSelectSlot,
				onPickRecipe: OnPickRecipe,
				onClearSlot: OnClearSlot,
				onClearAll: OnClearAll,
				onBatchMode: OnBatchSetForceAcc,
				onSetSlotMode: OnSetSlotForceAcc,
				onOpenTemplatesSave: () =>
				{
					SwitchTab(HubTab.Templates);
					_templateView?.OpenSaveMode(hub);
				},
				onOpenTemplates: () => SwitchTab(HubTab.Templates));
			_inventoryView = new HubInventoryView(viewHost);
			_templateView = new HubTemplateView(this, viewHost, onApplied: UpdateUI);
			ApplyTabVisibility();

			float footerTop = hostTop + 607f + 8f;
			RectTransform footer = UiPageLayout.CreateContentCard(root, "hub-footer", RootSideInset, footerTop, contentW, 30f, strong: false);
			RectTransform footerInner = HubUiHelpers.CreateTopLeftRect(footer, "hub-footer-inner", 10f, 0f, contentW - 20f, 30f);
			float fw = footerInner.sizeDelta.x;
			float fh = footerInner.sizeDelta.y;
			_footerHintText = UiPageLayout.AddCenteredText(footerInner, HubText.T("molecularHubFooterSlots"), 12, UiTextTone.Muted,
				TextAnchor.MiddleLeft, 0f, 0f, Mathf.Max(200f, fw - 200f), fh, "hub-footer-hint", wrap: false);
			UiPageLayout.AddCenteredText(footerInner, HubText.T("molecularHubFooterRate"), 12, UiTextTone.Muted,
				TextAnchor.MiddleRight, Mathf.Max(0f, fw - 190f), 0f, 190f, fh, "hub-footer-rate", wrap: false);
		}

		private void BuildTopBar(RectTransform cell)
		{
			float w = cell.sizeDelta.x;
			float cy = cell.sizeDelta.y / 2f;

						// 左侧三级 Tab
						float tx = 0f;
						_tabButtons[0] = HubUiHelpers.CreateFlatButton(cell, "hub-tab-slots", HubText.T("molecularHubTabSlots"),
							tx, cy, 108f, 30f, () => SwitchTab(HubTab.Slots), fontSize: 13);
						tx += 114f;
						_tabButtons[1] = HubUiHelpers.CreateFlatButton(cell, "hub-tab-inv", HubText.T("molecularHubTabInventory"),
							tx, cy, 108f, 30f, () => SwitchTab(HubTab.Inventory), fontSize: 13);
						tx += 114f;
						_tabButtons[2] = HubUiHelpers.CreateFlatButton(cell, "hub-tab-tpl", HubText.T("molecularHubTabTemplates"),
							tx, cy, 96f, 30f, () => SwitchTab(HubTab.Templates), fontSize: 13);

						// 异常状态快捷胶囊
						float px = tx + 108f;
						_pillMissing = HubUiHelpers.CreateFlatButton(cell, "hub-pill-missing", "", px, cy, 74f, 24f,
							() => JumpToStatusSlot(_firstMissingSlot), fontSize: 11);
						_pillMissing.WithTip(HubText.T("molecularHubPillTip"), 0.35f);
						HubUiHelpers.SetButtonActiveStyle(_pillMissing, true, new Color(0.46f, 0.32f, 0.10f, 0.90f), HubUiPalette.PillBg);
						_pillMissing.gameObject.SetActive(false);

						_pillFull = HubUiHelpers.CreateFlatButton(cell, "hub-pill-full", "", px + 80f, cy, 74f, 24f,
							() => JumpToStatusSlot(_firstFullSlot), fontSize: 11);
						_pillFull.WithTip(HubText.T("molecularHubPillTip"), 0.35f);
						HubUiHelpers.SetButtonActiveStyle(_pillFull, true, new Color(0.48f, 0.16f, 0.14f, 0.92f), HubUiPalette.PillBg);
						_pillFull.gameObject.SetActive(false);

						_pillNoPower = HubUiHelpers.CreateFlatButton(cell, "hub-pill-nopower", "", px + 160f, cy, 80f, 24f,
							() => JumpToStatusSlot(_firstNoPowerSlot), fontSize: 11);
						_pillNoPower.WithTip(HubText.T("molecularHubPillTip"), 0.35f);
						HubUiHelpers.SetButtonActiveStyle(_pillNoPower, true, new Color(0.22f, 0.28f, 0.36f, 0.92f), HubUiPalette.PillBg);
						_pillNoPower.gameObject.SetActive(false);

						// 右侧遥测与主仓库按钮
						float storageBtnX = w - 96f;
						UiFlatButton storageBtn = HubUiHelpers.CreateFlatButton(cell, "hub-storage-button", HubText.T("molecularHubBtnStorage"),
							storageBtnX, cy, 96f, 30f, () => Instance?.OpenVanillaStorage(true), fontSize: 13);
						storageBtn.WithTip(HubText.T("molecularHubStorageTip"), 0.4f);

						float badgeX = storageBtnX - 8f - 102f;
						_storageBadgeBtn = HubUiHelpers.CreateFlatButton(cell, "hub-storage-badge", "", badgeX, cy, 102f, 26f,
							() => SwitchTab(HubTab.Inventory), fontSize: 12);
						_storageDot = HubUiHelpers.CreateSolidImage(cell, "hub-storage-dot", badgeX + 6f, cy - 3.5f, 7f, 7f, HubUiPalette.Positive);

						float powerW = 200f;
						float powerX = badgeX - 10f - powerW;
						_powerText = UiPageLayout.AddCenteredText(cell, HubText.T("molecularHubPowerUnknown"), 13, HubUiPalette.Gold,
							TextAnchor.MiddleRight, powerX, 0f, powerW, cell.sizeDelta.y, "hub-power", wrap: false);

			ApplyTabButtonStyles();
		}

		private void SwitchTab(HubTab tab)
		{
			if (_activeTab == tab)
			{
				return;
			}
			_activeTab = tab;
			if (tab != HubTab.Templates)
			{
				_templateView?.DefocusInputs();
			}
			ApplyTabVisibility();
			ApplyTabButtonStyles();
			UpdateUI();
		}

		private void ApplyTabVisibility()
		{
			_slotsView?.SetVisible(_activeTab == HubTab.Slots);
			_inventoryView?.SetVisible(_activeTab == HubTab.Inventory);
			_templateView?.SetVisible(_activeTab == HubTab.Templates);
			if (_footerHintText != null)
			{
				string key = _activeTab == HubTab.Slots
					? "molecularHubFooterSlots"
					: (_activeTab == HubTab.Inventory ? "molecularHubFooterInventory" : "molecularHubFooterTemplates");
				HubUiHelpers.SetText(_footerHintText, HubText.T(key));
			}
		}

		private void ApplyTabButtonStyles()
		{
			for (int i = 0; i < _tabButtons.Length; i++)
			{
				HubUiHelpers.SetButtonActiveStyle(_tabButtons[i], (int)_activeTab == i, HubUiPalette.PillSelectedBg, HubUiPalette.PillBg);
			}
		}

		private void JumpToStatusSlot(int slotIndex)
		{
			if (slotIndex < 0 || slotIndex >= SlotCount)
			{
				return;
			}
			_selectedSlot = slotIndex;
			SwitchTab(HubTab.Slots);
			UpdateUI();
		}

		public override void _OnOpen()
		{
			base._OnOpen();
			SetTitle(HubText.T("molecularHubName"));
			UpdateUI();
		}

		protected override void _OnUpdate()
		{
			float now = Time.realtimeSinceStartup;
			if (now >= _nextUiRefresh)
			{
				_nextUiRefresh = now + 0.1f;
				UpdateUI();
			}
			if (IsOpen && Input.GetKeyDown(KeyCode.Escape))
			{
				// 输入框聚焦时优先失焦，不误关整个枢纽窗口
				if (_templateView != null && _templateView.HasFocusedInput())
				{
					_templateView.DefocusInputs();
					return;
				}
				Close();
			}
		}

		protected override void _OnClose()
		{
			int closingEntityId = entityId;
			Patches.HookFastTransfer(attach: false);
			_templateView?.DefocusInputs();
			keepOpenWithStorageEntity = 0;
			reopenAfterStorageEntity = 0;
			try
			{
				UIStorageWindow storageWindow = ((UIRoot.instance != null && UIRoot.instance.uiGame != null) ? UIRoot.instance.uiGame.storageWindow : null);
				if (storageWindow != null && storageWindow.active)
				{
					UIRoot.instance.uiGame.ShutStorageWindow();
					Plugin.Log.LogDebug("[ui] 枢纽窗口关闭 → 连带关闭原版仓库窗口");
				}
			}
			catch (Exception ex2)
			{
				Plugin.Log.LogWarning("[ui] 关闭原版仓库窗失败：" + ex2.Message);
			}
			hub = null;
			factory = null;
			entityId = 0;
			_pickingSlot = -1;
			try
			{
				PlayerAction_Inspect actionInspect = ((GameMain.mainPlayer != null && GameMain.mainPlayer.controller != null) ? GameMain.mainPlayer.controller.actionInspect : null);
				if (closingEntityId > 0 && actionInspect != null && actionInspect.inspectId == closingEntityId && actionInspect.inspectType == EObjectType.None)
				{
					actionInspect.InspectNothing();
				}
			}
			catch (Exception ex)
			{
				Plugin.Log.LogDebug("[hubwindow] 清除查看焦点失败：" + ex.Message);
			}
			base._OnClose();
		}

		protected override void _OnFree()
		{
			if (ReferenceEquals(Instance, this))
			{
				Instance = null;
			}
			base._OnFree();
		}

		public override void _OnDestroy()
		{
			if (ReferenceEquals(Instance, this))
			{
				Instance = null;
			}
			base._OnDestroy();
		}

		// ==================== 交互回调 ====================

		private void OnSelectSlot(int index)
		{
			if (index < 0 || index >= SlotCount)
			{
				return;
			}
			_selectedSlot = index;
			UpdateUI();
		}

		private void OnPickRecipe(int index)
		{
			if (hub == null || index < 0 || index >= SlotCount)
			{
				return;
			}
			_selectedSlot = index;
			_pickingSlot = index;
			if (UIRecipePicker.isOpened)
			{
				UIRecipePicker.Close();
				return;
			}
			Vector2 pos = new Vector2(200f, 0f);
			UIRecipePicker.Popup(pos, OnRecipePicked, ERecipeType.None);
		}

		private void OnRecipePicked(RecipeProto recipe)
		{
			int slotIdx = _pickingSlot;
			_pickingSlot = -1;
			if (hub == null || slotIdx < 0 || slotIdx >= SlotCount)
			{
				return;
			}
			if (recipe == null)
			{
				hub.SetSlotRecipe(slotIdx, 0);
				UpdateUI();
				return;
			}
			if (!HubConst.IsRecipeTypeAllowed(recipe.Type))
			{
				UIRealtimeTip.Popup(HubText.T("molecularHubSlotRecipeRejected"));
				return;
			}
			if (!hub.TrySetSlotRecipe(slotIdx, recipe.ID, out string reason))
			{
				UIRealtimeTip.Popup(HubText.TF("molecularHubSlotRecipeApplyFail", reason));
				Plugin.Log.LogWarning($"[alloc] 配方 {recipe.ID} 被拒绝：{reason}");
				return;
			}
			_selectedSlot = slotIdx;
			UpdateUI();
		}

		private void OnClearSlot(int slotIndex)
		{
			if (hub == null || slotIndex < 0 || slotIndex >= SlotCount)
			{
				return;
			}
			if (hub.GetSlotRecipe(slotIndex) != 0)
			{
				hub.SetSlotRecipe(slotIndex, 0);
				UpdateUI();
			}
		}

		private void OnClearAll()
		{
			if (hub == null)
			{
				return;
			}
			int count = hub.OccupiedSlotCount;
			if (count <= 0)
			{
				return;
			}
			HubDialogs.ShowConfirm(
				HubText.T("molecularHubBtnClearAll"),
				HubText.TF("molecularHubClearAllConfirm", count),
				onConfirm: () =>
				{
					if (hub == null)
					{
						return;
					}
					for (int i = 0; i < SlotCount; i++)
					{
						if (hub.GetSlotRecipe(i) != 0)
						{
							hub.SetSlotRecipe(i, 0);
						}
					}
					UIRealtimeTip.Popup(HubText.T("molecularHubClearDone"));
					UpdateUI();
				},
				onCancel: null,
				confirmText: HubText.T("molecularHubConfirm"),
				cancelText: HubText.T("molecularHubCancel"));
		}

		private void OnSetSlotForceAcc(int slotIndex, bool forceAcc)
		{
			if (hub == null)
			{
				return;
			}
			if (!hub.TrySetSlotForceAccMode(slotIndex, forceAcc, out string reason))
			{
				UIRealtimeTip.Popup(reason);
				return;
			}
			UIRealtimeTip.Popup(HubText.T("molecularHubModeNextBatch"));
			UpdateUI();
		}

		private void OnBatchSetForceAcc(bool forceAcc)
		{
			if (hub == null)
			{
				return;
			}
			int changed = hub.SetAllSlotsForceAccMode(forceAcc);
			if (changed > 0)
			{
				string modeLabel = HubText.T(forceAcc ? "molecularHubModeSpeed" : "molecularHubModeExtra");
				UIRealtimeTip.Popup(HubText.TF("molecularHubModeBatchUpdated", changed, modeLabel));
			}
			else
			{
				UIRealtimeTip.Popup(HubText.T("molecularHubModeBatchNoChange"));
			}
			UpdateUI();
		}

		// ==================== 10Hz 刷新 ====================

		private void DebugDumpSlots()
		{
			if (!DebugEnabled)
			{
				return;
			}
			float now = Time.realtimeSinceStartup;
			if (now < _dbgNext)
			{
				return;
			}
			_dbgNext = now + 2f;
			if (_dbgSb == null)
			{
				_dbgSb = new StringBuilder(256);
			}
			_dbgSb.Length = 0;
			_dbgSb.Append("槽位状态：");
			for (int i = 0; i < SlotCount; i++)
			{
				HubSlotUiSnapshot snap = _snapshots[i];
				_dbgSb.AppendFormat("[{0}]r={1} st={2} acc={3}  ", i, snap.RecipeId, snap.Status, snap.ForceAccMode);
			}
			_dbgSb.Append("选中=").Append(_selectedSlot).Append(" | drive=").Append(Patches.DriveTicks);
			Plugin.Log.LogDebug(_dbgSb.ToString());
		}

		private void UpdateUI()
		{
			if (hub == null || factory == null)
			{
				if (IsOpen)
				{
					Close();
				}
				return;
			}
			if (GameMain.localPlanet == null || GameMain.localPlanet.factory != factory)
			{
				Close();
				return;
			}
			if (factory.entityPool == null || entityId <= 0 || entityId >= factory.entityPool.Length)
			{
				Close();
				return;
			}

			// 采样 8 槽快照与速率 + 统计异常胶囊
			float now = Time.realtimeSinceStartup;
			int missingCount = 0;
			int fullCount = 0;
			int noPowerCount = 0;
			_firstMissingSlot = -1;
			_firstFullSlot = -1;
			_firstNoPowerSlot = -1;

			for (int i = 0; i < SlotCount; i++)
			{
				HubSlotUiSnapshot snap = hub.GetSlotUiSnapshot(i);
				_snapshots[i] = snap;

				if (snap.RecipeId != rateLastRecipe[i])
				{
					rateLastRecipe[i] = snap.RecipeId;
					rateStamp[i] = now;
					rateCycle[i] = snap.CycleCount;
					ratePerMin[i] = 0f;
				}
				else if (rateStamp[i] <= 0f)
				{
					rateStamp[i] = now;
					rateCycle[i] = snap.CycleCount;
				}
				else if (now - rateStamp[i] >= 2f)
				{
					ratePerMin[i] = (float)(snap.CycleCount - rateCycle[i]) * 60f / (now - rateStamp[i]);
					rateStamp[i] = now;
					rateCycle[i] = snap.CycleCount;
				}

				if (snap.Status == HubSlotStatus.MissingInput)
				{
					missingCount++;
					if (_firstMissingSlot < 0) _firstMissingSlot = i;
				}
				else if (snap.Status == HubSlotStatus.OutputFull)
				{
					fullCount++;
					if (_firstFullSlot < 0) _firstFullSlot = i;
				}
				else if (snap.Status == HubSlotStatus.NoPower)
				{
					noPowerCount++;
					if (_firstNoPowerSlot < 0) _firstNoPowerSlot = i;
				}
			}

			DebugDumpSlots();

			// 更新异常快捷胶囊
			UpdatePill(_pillMissing, missingCount, "molecularHubPillMissing");
			UpdatePill(_pillFull, fullCount, "molecularHubPillFull");
			UpdatePill(_pillNoPower, noPowerCount, "molecularHubPillNoPower");

			// 实时功率（沿用 21.6 MW 模型）
			int powerConId = factory.entityPool[entityId].powerConId;
			PowerSystem powerSystem = factory.powerSystem;
			if (powerConId > 0 && powerSystem != null && powerSystem.consumerPool != null && powerConId < powerSystem.consumerPool.Length && powerSystem.netPool != null)
			{
				PowerConsumerComponent pc = powerSystem.consumerPool[powerConId];
				PowerNetwork net = (pc.networkId >= 0 && pc.networkId < powerSystem.netPool.Length) ? powerSystem.netPool[pc.networkId] : null;
				double ratio = (net != null && pc.networkId > 0) ? net.consumerRatio : 0.0;
				double maxWatt = (double)pc.requiredEnergy * 60.0;
				HubUiHelpers.SetText(_powerText, $"{HubUiHelpers.FormatWatt(maxWatt * ratio)} / {HubUiHelpers.FormatWatt(21600000.0)} ({ratio * 100.0:0}%)");
			}
			else
			{
				HubUiHelpers.SetText(_powerText, HubText.T("molecularHubPowerUnknown"));
			}

			// 仓 X/60 格徽章
			hub.GetAllocationSummary(out bool allocOk, out _, out int size, out int inG, out int prG, out int rsG, out _);
			int used = inG + prG + rsG;
			_storageBadgeBtn?.SetLabelText("  " + HubText.TF("molecularHubStorageBadge", used, size));
			HubUiHelpers.SetColor(_storageDot, allocOk ? HubUiPalette.Positive : HubUiPalette.Error);

			// 仅刷新当前可见视图
			if (_activeTab == HubTab.Slots)
			{
				_slotsView?.Refresh(hub, _selectedSlot, _snapshots, ratePerMin);
			}
			else if (_activeTab == HubTab.Inventory)
			{
				_inventoryView?.Refresh(hub);
			}
			else
			{
				_templateView?.Refresh(hub);
			}
		}

		private static void UpdatePill(UiFlatButton pill, int count, string key)
		{
			if (pill == null)
			{
				return;
			}
			bool show = count > 0;
			if (pill.gameObject.activeSelf != show)
			{
				pill.gameObject.SetActive(show);
			}
			if (show)
			{
				pill.SetLabelText(HubText.TF(key, count));
			}
		}
	}
}
