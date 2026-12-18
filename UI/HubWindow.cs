using System;
using System.Text;
using DSPCore;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace DSPMolecularHub
{
	/// <summary>
	/// 分子装配枢纽窗口（DSPCore 通用 UI 版）。
	/// 窗口壳、标题栏、关闭按钮、定位、控件创建全部交给 DSPCore UiWindow / UiPageLayout / GridDsl；
	/// 本类只保留枢纽业务数据刷新、配方选择/清空、右键只读镜像与原生仓库联动。
	/// </summary>
	internal sealed class HubWindow : UiWindow
	{
		private const int SlotCount = 8;

		private const float CardHeight = 126f;

		private const float RootTopInset = 54f;

		private const float RootSideInset = 20f;

		private const float RootBottomInset = 14f;

		public static HubWindow Instance;

		public static bool DebugEnabled;

		private PlanetFactory factory;

		private HubComponent hub;

		private int entityId;

		private int selectedSlot = -1;

		private readonly UiImageButton[] _slotIcons = new UiImageButton[SlotCount];

		private readonly Text[] _slotTitles = new Text[SlotCount];

		private readonly Text[] _slotSubtitles = new Text[SlotCount];

		private readonly UiProgressBar[] _slotBars = new UiProgressBar[SlotCount];

		private readonly UiFlatButton[] _slotClearButtons = new UiFlatButton[SlotCount];

		private readonly RectTransform[] _slotCards = new RectTransform[SlotCount];

		private readonly int[] _slotShownRecipe = new int[SlotCount];

		private readonly int[] _slotCardState = new int[SlotCount];

		private readonly UiImageButton[] _matIcons = new UiImageButton[SlotCount];

		private readonly Text[] _matCounts = new Text[SlotCount];

		private readonly Text[] _matTags = new Text[SlotCount];

		private readonly RectTransform[] _matCards = new RectTransform[SlotCount];

		private readonly int[] _matShownItem = new int[SlotCount];

		private readonly int[] _matCardState = new int[SlotCount];

		private readonly UiImageButton[] _prodIcons = new UiImageButton[SlotCount];

		private readonly Text[] _prodCounts = new Text[SlotCount];

		private readonly RectTransform[] _prodCards = new RectTransform[SlotCount];

		private readonly int[] _prodShownItem = new int[SlotCount];

		private readonly int[] _prodCardState = new int[SlotCount];

		private readonly int[] _prodItems = new int[SlotCount];

		private readonly int[] _prodCountVals = new int[SlotCount];

		private readonly int[] _matItems = new int[SlotCount];

		private readonly int[] _uiTempUnadvertised = new int[16];

		private readonly float[] _clearBtnLast = new float[SlotCount];

		private Text _powerText;

		private Text _inputHintText;

		private StringBuilder _hintBuilder;

		private static bool vanillaWinPosSaved;

		private static Vector2 vanillaWinOriginalPos;

		private const float VanillaWinYOffset = 140f;

		// P4 只读镜像：右键打开原版制造台窗口时，临时把"脱离实体"的槽位组件伪装成挂在枢纽实体上
		// （assemblerPool[slot].entityId = 枢纽实体、entityPool[枢纽].assemblerId = 槽位），
		// 让原版窗口能读到合法实体与名称；关窗时 EndSlotMirror() 把两个字段和配方一起还原。
		private static int mirrorSlotIndex = -1;

		private static int reopenAfterStorageEntity;

		/// <summary>原版仓库窗开着时枢纽窗一直保持开启，不跟着关。</summary>
		private static int keepOpenWithStorageEntity;

		private static int mirrorPoolId = -1;

		private static int mirrorHubEntity = -1;

		private static int mirrorSavedRecipeId;

		private static ERecipeType mirrorSavedRecipeType;

		private static readonly float[] rateStamp = new float[SlotCount];

		private static readonly int[] rateCycle = new int[SlotCount];

		private static readonly float[] ratePerMin = new float[SlotCount];

		private static readonly int[] rateLastRecipe = new int[SlotCount];

		private static readonly Color ToneTitle = UiTextStyle.ResolveColor(UiTextTone.Title);

		private static readonly Color ToneBody = UiTextStyle.ResolveColor(UiTextTone.Body);

		private static readonly Color ToneMuted = UiTextStyle.ResolveColor(UiTextTone.Muted);

		private static readonly Color ToneAccent = UiTextStyle.ResolveColor(UiTextTone.Accent);

		private static readonly Color TonePositive = UiTextStyle.ResolveColor(UiTextTone.Positive);

		private static readonly Color ToneWarning = UiTextStyle.ResolveColor(UiTextTone.Warning);

		private static readonly Color ToneGold = UiTextStyle.ResolveColor(UiTextTone.Gold);

		private StringBuilder _dbgSb;

		private float _dbgNext;

		internal static bool IsSlotMirrorActive => mirrorSlotIndex >= 0;

		public bool IsOpen => active && gameObject.activeSelf;

		internal static bool ShouldKeepOpenWithStorage => keepOpenWithStorageEntity > 0;

		/// <summary>原版仓库窗开着期间保持枢纽窗常驻；其它功能窗口仍按原版 ShutAllFunctionWindow 一起关闭。</summary>
		public override bool IsWindowFunctional()
		{
			return keepOpenWithStorageEntity <= 0;
		}

		/// <summary>懒创建：只在游戏内真正需要窗口时调用（不能在插件 Awake / 模板尚未就绪时调用）。</summary>
		public static void EnsureCreated()
		{
			if (Instance != null && !Instance.destroyed)
			{
				return;
			}
			if (UIRoot.instance == null)
			{
				Plugin.Log.LogWarning("创建枢纽窗口：UIRoot.instance 还是 null，稍后重试。");
				return;
			}
			if (UIRoot.instance.uiGame == null)
			{
				Plugin.Log.LogWarning("创建枢纽窗口：UI 系统还没就绪，稍后重试。");
				return;
			}
			Instance = UiWindowManager.CreateWindow<HubWindow>("molecularhub-window", "分子装配枢纽");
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

		/// <summary>原版仓库窗关闭后，把之前打开着的枢纽窗恢复（保持操作连续性）。</summary>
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

		/// <summary>静态入口：把只读镜像借用的原版制造台窗口静默收起。</summary>
		internal static void CloseMirrorVanillaWindowIfAny()
		{
			if (Instance != null)
			{
				Instance.CloseMirrorVanillaWindow();
			}
		}

		/// <summary>打开原版 60 格仓库窗口（复用 UIStorageWindow；复刻原版打开顺序，避免 UI 状态不一致）。</summary>
		/// <param name="rememberReopen">true=用户点「仓库」按钮，仓库窗开着期间枢纽窗常驻；自检等内部调用传 false。</param>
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
				// 开仓库前按当前配方重设「自动化输入限制」，避免用户手动拖过滑块/读档后 UI 显示与分配表不一致。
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

		internal static void RestoreVanillaWindowPos()
		{
			if (!vanillaWinPosSaved)
			{
				return;
			}
			try
			{
				UIGame uIGame = ((UIRoot.instance != null) ? UIRoot.instance.uiGame : null);
				UIAssemblerWindow uIAssemblerWindow = ((uIGame != null) ? uIGame.assemblerWindow : null);
				if (uIAssemblerWindow != null && uIAssemblerWindow.windowTrans != null)
				{
					uIAssemblerWindow.windowTrans.anchoredPosition = vanillaWinOriginalPos;
				}
				vanillaWinPosSaved = false;
			}
			catch
			{
			}
		}

		private static HubComponent GetHub(PlanetFactory pf, int eid)
		{
			return HubRegistry.FindByEntity(pf, eid);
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
			hub = GetHub(factory, entityId);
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
			selectedSlot = -1;
			if (!active)
			{
				Open();
			}
			else
			{
				UpdateUI();
			}
			if (!active)
			{
				Plugin.Log.LogWarning("枢纽窗口尚未完成 DSPCore 初始化（UiWindowManager.Initialized 为 false），Open 被忽略；请确认 UI 已就绪后再打开。");
				return;
			}
			Plugin.Log.LogDebug($"已打开分子装配枢纽窗口（实体 {newEntityId}，槽位 {SlotCount} 个，DSPCore UiWindow 尺寸 {GetComponent<RectTransform>().sizeDelta.x:0}×{GetComponent<RectTransform>().sizeDelta.y:0}）");
		}

		public override void _OnCreate()
		{
			base._OnCreate();
			for (int i = 0; i < SlotCount; i++)
			{
				_slotShownRecipe[i] = -1;
				_slotCardState[i] = -1;
				_matShownItem[i] = -1;
				_matCardState[i] = -1;
				_prodShownItem[i] = -1;
				_prodCardState[i] = -1;
			}
			_hintBuilder = new StringBuilder(256);

			RectTransform root = GetComponent<RectTransform>();
			root.sizeDelta = new Vector2(WindowWidth, WindowHeight);

			LayoutGrid layout = GridDsl.Grid(
				rows: new[] { GridDsl.Px(40f), GridDsl.Fr(1f), GridDsl.Px(CardHeight), GridDsl.Px(CardHeight), GridDsl.Px(34f) },
				cols: new[] { GridDsl.Fr(1f) },
				rowGap: 10f,
				margin: GridDsl.Inset(RootSideInset, RootTopInset, RootSideInset, RootBottomInset),
				objectName: "molecularhub-root-layout",
				children: new[]
				{
					BuildTopBar(),
					BuildSlotsCard(),
					BuildMaterialsCard(),
					BuildProductsCard(),
					GridDsl.FooterCard(row: 4, col: 0, objectName: "hub-footer", children: new[]
					{
						GridDsl.TextNode("左键选择配方 · 右键查看原版制造台 · 「仓库」打开原版 60 格仓库 · 取放物品在仓库界面完成",
							UiTextTone.Muted, 13, TextAnchor.MiddleLeft, false, UiTextMaterialMode.Default, null,
							row: 0, col: 0, objectName: "hub-footer-text")
					})
				});
			GridDsl.BuildLayout(this, root, layout);
		}

		public override void _OnOpen()
		{
			base._OnOpen();
			UpdateUI();
		}

		public override void _OnUpdate()
		{
			UpdateUI();
			if (IsOpen && Input.GetKeyDown(KeyCode.Escape))
			{
				Close();
			}
		}

		public override void _OnClose()
		{
			int closingEntityId = entityId;
			Patches.HookFastTransfer(attach: false);
			EndSlotMirror();
			CloseMirrorVanillaWindow();
			// 点枢纽窗口 X 时，连带把原版仓库窗一起关掉。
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
			selectedSlot = -1;
			try
			{
				PlayerAction_Inspect playerAction_Inspect = ((GameMain.mainPlayer != null && GameMain.mainPlayer.controller != null) ? GameMain.mainPlayer.controller.actionInspect : null);
				if (closingEntityId > 0 && playerAction_Inspect != null && playerAction_Inspect.inspectId == closingEntityId && playerAction_Inspect.inspectType == EObjectType.None)
				{
					playerAction_Inspect.InspectNothing();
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

		// ==================== DSPCore 声明式布局工厂 ====================

		private LayoutGrid BuildTopBar()
		{
			return GridDsl.ContentCard(
				row: 0, col: 0, objectName: "hub-status-bar",
				padding: GridDsl.Inset(16f, 5f, 12f, 5f),
				cols: new[] { GridDsl.Fr(1f), GridDsl.Px(250f), GridDsl.Px(96f), GridDsl.Px(96f) },
				columnGap: 8f,
				children: new[]
				{
					GridDsl.Node(row: 0, col: 0, objectName: "hub-summary-cell", build: (wnd, cell) =>
					{
						UiPageLayout.AddCenteredText(cell, "8 个独立配方槽 · 共享 60 格仓库 · 每槽 1×", 13, UiTextTone.Body,
							TextAnchor.MiddleLeft, 0f, 0f, cell.sizeDelta.x, cell.sizeDelta.y, "hub-summary", wrap: false);
					}),
					GridDsl.Node(row: 0, col: 1, objectName: "hub-power-cell", build: (wnd, cell) =>
					{
						_powerText = UiPageLayout.AddCenteredText(cell, "功率 --", 15, UiTextTone.Gold,
							TextAnchor.MiddleRight, 0f, 0f, cell.sizeDelta.x, cell.sizeDelta.y, "hub-power", wrap: false);
					}),
					GridDsl.Node(row: 0, col: 2, objectName: "hub-storage-button-cell", build: (wnd, cell) =>
					{
						float h = cell.sizeDelta.y;
						UiFlatButton button = CreateFlatButton(cell, "hub-storage-button", "仓库", 0f, h / 2f, cell.sizeDelta.x, 28f,
							() => Instance?.OpenVanillaStorage(true));
						button.WithTip("打开原版 60 格仓库界面", 0.5f);
					}),
					GridDsl.Node(row: 0, col: 3, objectName: "hub-clear-button-cell", build: (wnd, cell) =>
					{
						float h = cell.sizeDelta.y;
						UiFlatButton button = CreateFlatButton(cell, "hub-clear-button", "清空", 0f, h / 2f, cell.sizeDelta.x, 28f,
							() => Instance?.ClearRecipes());
						button.WithTip("清空选中槽位的配方；未选中时清空全部 8 个槽位", 0.5f);
					})
				});
		}

		private LayoutGrid BuildSlotsCard()
		{
			var children = new System.Collections.Generic.List<LayoutNode>
			{
				GridDsl.Node(row: 0, col: 0, colSpan: 4, objectName: "slot-card-header", build: (wnd, cell) =>
				{
					UiPageLayout.AddCenteredText(cell, "配方槽", 15, UiTextTone.Title, TextAnchor.MiddleLeft,
						0f, 0f, 160f, 28f, "slot-card-title", wrap: false);
					UiPageLayout.AddCenteredText(cell, "左键选择配方 · 右键查看原版制造台", 12, UiTextTone.Muted,
						TextAnchor.MiddleRight, 160f, 0f, Mathf.Max(80f, cell.sizeDelta.x - 160f), 28f, "slot-card-hint", wrap: false);
					UiPageLayout.AddHorizontalDivider(cell, 0f, 27f, cell.sizeDelta.x, UiPageLayout.CardHeaderSeparatorColor, 1f, "slot-card-header-line");
				})
			};
			for (int i = 0; i < SlotCount; i++)
			{
				int slotIndex = i;
				int row = 1 + i / 4;
				int col = i % 4;
				children.Add(GridDsl.Node(row: row, col: col, objectName: $"slot-{i + 1}-cell", build: (wnd, cell) => BuildSlotCell(cell, slotIndex)));
			}
			return GridDsl.ContentCard(
				row: 1, col: 0, objectName: "slot-card",
				padding: GridDsl.Inset(16f, 12f, 16f, 12f),
				rows: new[] { GridDsl.Px(28f), GridDsl.Fr(1f), GridDsl.Fr(1f) },
				cols: new[] { GridDsl.Fr(1f), GridDsl.Fr(1f), GridDsl.Fr(1f), GridDsl.Fr(1f) },
				rowGap: 8f, columnGap: 10f,
				children: children);
		}

		private LayoutGrid BuildMaterialsCard()
		{
			return GridDsl.ContentCard(
				row: 2, col: 0, objectName: "material-card",
				padding: GridDsl.Inset(16f, 8f, 16f, 8f),
				rows: new[] { GridDsl.Px(28f), GridDsl.Px(74f) },
				cols: new[] { GridDsl.Fr(1f) },
				rowGap: 6f,
				children: new[]
				{
					GridDsl.Node(row: 0, col: 0, objectName: "material-card-header", build: (wnd, cell) =>
					{
						UiPageLayout.AddCenteredText(cell, "原料", 15, UiTextTone.Title, TextAnchor.MiddleLeft,
							0f, 0f, 160f, 28f, "material-title", wrap: false);
						_inputHintText = UiPageLayout.AddCenteredText(cell, "", 13, UiTextTone.Muted, TextAnchor.MiddleRight,
							160f, 0f, Mathf.Max(100f, cell.sizeDelta.x - 160f), 28f, "material-hint", wrap: false);
						UiPageLayout.AddHorizontalDivider(cell, 0f, 27f, cell.sizeDelta.x, UiPageLayout.CardHeaderSeparatorColor, 1f, "material-header-line");
					}),
					GridDsl.Node(row: 1, col: 0, objectName: "material-tiles", build: (wnd, cell) => BuildMaterialTiles(cell))
				});
		}

		private LayoutGrid BuildProductsCard()
		{
			return GridDsl.ContentCard(
				row: 3, col: 0, objectName: "product-card",
				padding: GridDsl.Inset(16f, 8f, 16f, 8f),
				rows: new[] { GridDsl.Px(28f), GridDsl.Px(74f) },
				cols: new[] { GridDsl.Fr(1f) },
				rowGap: 6f,
				children: new[]
				{
					GridDsl.Node(row: 0, col: 0, objectName: "product-card-header", build: (wnd, cell) =>
					{
						UiPageLayout.AddCenteredText(cell, "产物", 15, UiTextTone.Title, TextAnchor.MiddleLeft,
							0f, 0f, 160f, 28f, "product-title", wrap: false);
						UiPageLayout.AddCenteredText(cell, "产物优先回仓 · 满仓时积压槽内", 12, UiTextTone.Muted,
							TextAnchor.MiddleRight, 160f, 0f, Mathf.Max(100f, cell.sizeDelta.x - 160f), 28f, "product-hint", wrap: false);
						UiPageLayout.AddHorizontalDivider(cell, 0f, 27f, cell.sizeDelta.x, UiPageLayout.CardHeaderSeparatorColor, 1f, "product-header-line");
					}),
					GridDsl.Node(row: 1, col: 0, objectName: "product-tiles", build: (wnd, cell) => BuildProductTiles(cell))
				});
		}

		private void BuildSlotCell(RectTransform cell, int index)
		{
			float w = cell.sizeDelta.x;
			float h = cell.sizeDelta.y;

			RectTransform card = UiPageLayout.CreateContentCard(cell, $"slot-{index + 1}-panel", 0f, 0f, w, h, strong: false);
			_slotCards[index] = card;

			UiImageButton icon = UiImageButton.CreateImageButton(16f, h / 2f, cell, null, 78f, 78f);
			icon.gameObject.name = $"slot-{index + 1}-icon-button";
			// UiImageButton 在 sprite 为空时仍会绘制一张白色纯色图，空槽位必须先隐藏图标层。
			icon.spriteImage.enabled = false;
			int captured = index;
			icon.WithClickEvent(() => OnSlotClick(captured), () => OnSlotRightClick(captured));
			_slotIcons[index] = icon;

			float textLeft = 106f;
			float textWidth = Mathf.Max(40f, w - textLeft - 14f);
			_slotTitles[index] = UiPageLayout.AddCenteredText(cell, "", 15, UiTextTone.Title, TextAnchor.MiddleLeft,
				textLeft, 22f, textWidth, 24f, $"slot-{index + 1}-title", wrap: false);
			_slotSubtitles[index] = UiPageLayout.AddCenteredText(cell, "", 13, UiTextTone.Muted, TextAnchor.MiddleLeft,
				textLeft, 49f, textWidth, 20f, $"slot-{index + 1}-detail", wrap: false);

			_slotBars[index] = UiProgressBar.CreateProgressBar(cell, $"slot-{index + 1}-progress",
				textLeft, h - 46f, textWidth, 8f, ToneGold, null);

			UiFlatButton clearButton = CreateFlatButton(cell, $"slot-{index + 1}-clear-button", "×",
				w - 14f - 26f, h - 20f, 26f, 26f, () => OnSlotClear(captured));
			clearButton.WithTip("清空该槽位配方", 0.5f);
			clearButton.gameObject.SetActive(false);
			_slotClearButtons[index] = clearButton;
		}

		private void BuildMaterialTiles(RectTransform parent)
		{
			float w = parent.sizeDelta.x;
			float h = parent.sizeDelta.y;
			const float gap = 6f;
			float tileW = (w - gap * (SlotCount - 1)) / SlotCount;
			for (int i = 0; i < SlotCount; i++)
			{
				RectTransform tile = UiPageLayout.CreateContentCard(parent, $"material-slot-{i + 1}", i * (tileW + gap), 0f, tileW, h, strong: false);
				_matCards[i] = tile;

				UiImageButton icon = UiImageButton.CreateImageButton(8f, h / 2f, tile, null, 48f, 48f);
				icon.gameObject.name = $"material-slot-{i + 1}-icon";
				icon.gameObject.SetActive(false);
				_matIcons[i] = icon;

				float textX = 62f;
				float textW = Mathf.Max(24f, tileW - textX - 4f);
				_matCounts[i] = UiPageLayout.AddCenteredText(tile, "", 14, UiTextTone.Body, TextAnchor.MiddleLeft,
					textX, 10f, textW, 24f, $"material-slot-{i + 1}-count", wrap: false);
				_matTags[i] = UiPageLayout.AddCenteredText(tile, "", 12, UiTextTone.Gold, TextAnchor.MiddleLeft,
					textX, 38f, textW, 20f, $"material-slot-{i + 1}-tag", wrap: false);
			}
		}

		private void BuildProductTiles(RectTransform parent)
		{
			float w = parent.sizeDelta.x;
			float h = parent.sizeDelta.y;
			const float gap = 6f;
			float tileW = (w - gap * (SlotCount - 1)) / SlotCount;
			for (int i = 0; i < SlotCount; i++)
			{
				RectTransform tile = UiPageLayout.CreateContentCard(parent, $"product-slot-{i + 1}", i * (tileW + gap), 0f, tileW, h, strong: false);
				_prodCards[i] = tile;

				UiImageButton icon = UiImageButton.CreateImageButton(8f, h / 2f, tile, null, 48f, 48f);
				icon.gameObject.name = $"product-slot-{i + 1}-icon";
				icon.gameObject.SetActive(false);
				_prodIcons[i] = icon;

				float textX = 62f;
				float textW = Mathf.Max(24f, tileW - textX - 4f);
				_prodCounts[i] = UiPageLayout.AddCenteredText(tile, "", 15, UiTextTone.Body, TextAnchor.MiddleLeft,
					textX, (h - 24f) / 2f, textW, 24f, $"product-slot-{i + 1}-count", wrap: false);
			}
		}

		private static UiFlatButton CreateFlatButton(RectTransform parent, string objectName, string label, float x, float y,
			float width, float height, UnityAction onClick, int fontSize = 15)
		{
			UiFlatButton button = UiFlatButton.CreateFlatButton(x, y, parent, label, fontSize, _ => onClick?.Invoke());
			button.gameObject.name = objectName;
			button.WithSize(width, height);
			UiRectTransformUtils.NormalizeRectWithMidLeft(button, x, y, parent);
			return button;
		}

		// ==================== 业务交互 ====================

		private void ClearRecipes()
		{
			if (hub == null)
			{
				return;
			}
			if (selectedSlot >= 0)
			{
				hub.SetSlotRecipe(selectedSlot, 0);
				Plugin.Log.LogDebug("已清空槽位 " + selectedSlot + " 的配方。");
				selectedSlot = -1;
			}
			else
			{
				for (int i = 0; i < SlotCount; i++)
				{
					hub.SetSlotRecipe(i, 0);
				}
				Plugin.Log.LogDebug("已清空全部 8 个槽位的配方。");
			}
			UIRealtimeTip.Popup("配方已清空".Translate());
			UpdateUI();
		}

		private void OnSlotClick(int index)
		{
			if (hub != null)
			{
				selectedSlot = index;
				if (UIRecipePicker.isOpened)
				{
					UIRecipePicker.Close();
					return;
				}
				Vector2 pos = new Vector2(200f, 0f);
				Plugin.Log.LogDebug($"打开配方选择器：槽位 {index}，anchoredPosition ({pos.x:0},{pos.y:0})，屏幕 {Screen.width}x{Screen.height}");
				UIRecipePicker.Popup(pos, OnRecipePicked, ERecipeType.None);
				Plugin.Log.LogDebug("配方选择器已调用 Popup，isOpened=" + UIRecipePicker.isOpened);
			}
		}

		private void OnRecipePicked(RecipeProto recipe)
		{
			int num = selectedSlot;
			selectedSlot = -1;
			Plugin.Log.LogDebug($"配方回调：槽位={num}，配方={((recipe != null) ? (recipe.ID + "(" + recipe.Type.ToString() + ")") : "null")}");
			if (hub == null || num < 0)
			{
				Plugin.Log.LogDebug($"配方回调被忽略：hub={((hub == null) ? "null" : "ok")} slot={num}");
				return;
			}
			if (recipe == null)
			{
				hub.SetSlotRecipe(num, 0);
				return;
			}
			if (!HubConst.IsRecipeTypeAllowed(recipe.Type))
			{
				UIRealtimeTip.Popup("分子装配枢纽不接受该类型配方".Translate());
				return;
			}
			string reason;
			if (!hub.TrySetSlotRecipe(num, recipe.ID, out reason))
			{
				UIRealtimeTip.Popup(("无法套用配方：" + reason).Translate());
				Plugin.Log.LogWarning($"[alloc] 配方 {recipe.ID} 被拒绝：{reason}");
				return;
			}
			Plugin.Log.LogDebug($"设置后回读：槽位 {num} 的配方 = {hub.GetSlotRecipe(num)}");
		}

		private void OnSlotClear(int slotIndex)
		{
			try
			{
				if (hub == null)
				{
					return;
				}
				float realtimeSinceStartup = Time.realtimeSinceStartup;
				if (realtimeSinceStartup - _clearBtnLast[slotIndex] < 0.35f)
				{
					return;
				}
				_clearBtnLast[slotIndex] = realtimeSinceStartup;
				if (hub.GetSlotRecipe(slotIndex) != 0)
				{
					hub.SetSlotRecipe(slotIndex, 0);
					if (selectedSlot == slotIndex)
					{
						selectedSlot = -1;
					}
					Plugin.Log.LogDebug("UI X：已清空槽位 " + slotIndex + " 的配方（needs/requires 将立即重映射，槽内缓存已退还玩家）。");
					UpdateUI();
				}
			}
			catch (Exception ex)
			{
				Plugin.Log.LogWarning("清空槽位异常：" + ex.Message);
			}
		}

		private void OnSlotRightClick(int slotIndex)
		{
			try
			{
				if (hub == null || factory == null || entityId <= 0)
				{
					return;
				}
				FactorySystem factorySystem = factory.factorySystem;
				int slotPoolId = hub.GetSlotPoolId(slotIndex);
				if (factorySystem == null || slotPoolId <= 0 || slotPoolId >= factorySystem.assemblerPool.Length || factorySystem.assemblerPool[slotPoolId].id != slotPoolId)
				{
					UIRealtimeTip.Popup("该槽位组件尚未就绪");
					return;
				}
				UIGame uIGame = ((UIRoot.instance != null) ? UIRoot.instance.uiGame : null);
				UIAssemblerWindow assemblerWindow = ((uIGame != null) ? uIGame.assemblerWindow : null);
				if (assemblerWindow == null)
				{
					ShowDetailFallback(slotIndex);
					return;
				}
				EndSlotMirror();
				mirrorSlotIndex = slotIndex;
				mirrorPoolId = slotPoolId;
				mirrorHubEntity = entityId;
				mirrorSavedRecipeId = factorySystem.assemblerPool[slotPoolId].recipeId;
				mirrorSavedRecipeType = factorySystem.assemblerPool[slotPoolId].recipeType;
				// AssemblerComponent 是 struct！必须直接对数组元素赋值，先取局部变量再改只改到副本。
				factorySystem.assemblerPool[slotPoolId].entityId = entityId;
				factory.entityPool[entityId].assemblerId = slotPoolId;
				assemblerWindow.assemblerId = slotPoolId;
				if (!assemblerWindow.active)
				{
					uIGame.OpenAssemblerWindow();
				}
				if (assemblerWindow.windowTrans != null)
				{
					if (!vanillaWinPosSaved)
					{
						vanillaWinOriginalPos = assemblerWindow.windowTrans.anchoredPosition;
						vanillaWinPosSaved = true;
					}
					assemblerWindow.windowTrans.anchoredPosition = vanillaWinOriginalPos + new Vector2(0f, VanillaWinYOffset);
				}
				Plugin.Log.LogDebug($"[mirror] 右键槽位 {slotIndex} → 原版制造台窗口（assemblerPool id={slotPoolId}，临时 entityId={entityId}，recipe={mirrorSavedRecipeId}，active={assemblerWindow.active}）");
			}
			catch (Exception ex)
			{
				Plugin.Log.LogWarning("[mirror] 打开原版制造台窗口失败：" + ex.Message);
				EndSlotMirror();
				ShowDetailFallback(slotIndex);
			}
		}

		/// <summary>右键无法打开原版制造台窗口时，用 DSPCore 通用信息弹窗显示只读详情。</summary>
		private void ShowDetailFallback(int slotIndex)
		{
			UIRealtimeTip.Popup("该配方槽暂无法打开原版窗口：右键看详情，左键改配方");
			UiDialogWindow.ShowMessage($"槽位 {slotIndex + 1} 详情", BuildDetailText(slotIndex), "关闭");
			Plugin.Log.LogDebug($"[mirror] 槽位 {slotIndex} 退回 DSPCore 详情弹窗");
		}

		private string BuildDetailText(int slotIndex)
		{
			if (hub == null || !hub.TryGetSlot(slotIndex, out var slot) || slot.recipeId == 0)
			{
				return "该槽位没有配方";
			}
			RecipeProto recipeProto = LDB.recipes.Select(slot.recipeId);
			string name = ((recipeProto != null) ? recipeProto.name : slot.recipeId.ToString());
			int timeSpend = ((slot.recipeExecuteData == null) ? 1 : slot.recipeExecuteData.timeSpend);
			float progress = ((timeSpend > 0) ? (Mathf.Clamp01((float)slot.time / (float)timeSpend) * 100f) : 0f);
			StringBuilder sb = new StringBuilder(512);
			sb.AppendFormat("槽位 {0}：{1}\n运行：{2}    进度：{3:0.0}%\n本槽产量：{4:0.0} 个/min\n", slotIndex + 1, name, slot.replicating ? "生产中" : "空闲", progress, ratePerMin[slotIndex]);
			if (slot.recipeExecuteData != null && slot.served != null && slot.recipeExecuteData.requires != null)
			{
				sb.Append("输入：\n");
				int count = Mathf.Min(slot.recipeExecuteData.requires.Length, slot.served.Length);
				for (int i = 0; i < count; i++)
				{
					int need = 1;
					if (slot.recipeExecuteData.requireCounts != null && i < slot.recipeExecuteData.requireCounts.Length)
					{
						need = slot.recipeExecuteData.requireCounts[i];
					}
					int itemId = slot.recipeExecuteData.requires[i];
					ItemProto itemProto = LDB.items.Select(itemId);
					sb.AppendFormat("  {0}  {1}/{2}\n", (itemProto != null) ? itemProto.name : itemId.ToString(), slot.served[i], need);
				}
			}
			if (slot.recipeExecuteData != null && slot.produced != null && slot.recipeExecuteData.products != null)
			{
				sb.Append("产物：\n");
				int count = Mathf.Min(slot.recipeExecuteData.products.Length, slot.produced.Length);
				for (int i = 0; i < count; i++)
				{
					int itemId = slot.recipeExecuteData.products[i];
					int perBatch = 1;
					if (slot.recipeExecuteData.productCounts != null && i < slot.recipeExecuteData.productCounts.Length)
					{
						perBatch = slot.recipeExecuteData.productCounts[i];
					}
					ItemProto itemProto = LDB.items.Select(itemId);
					sb.AppendFormat("  {0}\n    ×{1}/批（槽内 {2}）\n", (itemProto != null) ? itemProto.name : itemId.ToString(), perBatch, slot.produced[i]);
				}
			}
			return sb.ToString();
		}

		/// <summary>把被镜像的原版制造台窗口静默收起。</summary>
		internal void CloseMirrorVanillaWindow()
		{
			try
			{
				UIGame uIGame = ((UIRoot.instance != null) ? UIRoot.instance.uiGame : null);
				UIAssemblerWindow assemblerWindow = ((uIGame != null) ? uIGame.assemblerWindow : null);
				if (assemblerWindow == null || !assemblerWindow.active)
				{
					return;
				}
				assemblerWindow.assemblerId = 0;
				assemblerWindow.gameObject.SetActive(value: false);
				Plugin.Log.LogDebug("[mirror] 枢纽窗关闭 → 一并关掉只读镜像的原版制造台窗口");
			}
			catch (Exception ex)
			{
				Plugin.Log.LogWarning("[mirror] 关闭镜像窗口失败：" + ex.Message);
			}
		}

		/// <summary>P4 只读镜像收尾：还原槽位组件的 entityId/配方，解除枢纽实体的 assemblerId 绑定。</summary>
		internal static void EndSlotMirror()
		{
			int num = mirrorPoolId;
			int num2 = mirrorHubEntity;
			int num3 = mirrorSlotIndex;
			int num4 = mirrorSavedRecipeId;
			ERecipeType eRecipeType = mirrorSavedRecipeType;
			mirrorSlotIndex = -1;
			mirrorPoolId = -1;
			mirrorHubEntity = -1;
			if (num3 < 0)
			{
				return;
			}
			try
			{
				PlanetFactory planetFactory = ((GameMain.localPlanet != null) ? GameMain.localPlanet.factory : null);
				if (planetFactory == null || planetFactory.factorySystem == null)
				{
					return;
				}
				FactorySystem factorySystem = planetFactory.factorySystem;
				int num7 = num4;
				HubComponent hubComponent = ((num2 > 0) ? HubRegistry.FindByEntity(planetFactory, num2) : null);
				if (hubComponent != null)
				{
					// 枢纽槽位是权威状态：还原时以枢纽当前配方为准（镜像期间喂料器可能已经刷新过组件配方）。
					num7 = hubComponent.GetSlotRecipe(num3);
				}
				if (num > 0 && num < factorySystem.assemblerPool.Length && factorySystem.assemblerPool[num].id == num)
				{
					factorySystem.assemblerPool[num].entityId = 0;
					bool changed = factorySystem.assemblerPool[num].recipeId != num7;
					if (changed)
					{
						// 只读镜像期间配方被改过时，先把旧配方的已备料/积压产物连点数退回仓库。
						if (hubComponent != null)
						{
							hubComponent.RefundSlotBufferByPool(num);
						}
						else if (factorySystem.assemblerPool[num].served != null)
						{
							Array.Clear(factorySystem.assemblerPool[num].served, 0, factorySystem.assemblerPool[num].served.Length);
							if (factorySystem.assemblerPool[num].incServed != null)
							{
								Array.Clear(factorySystem.assemblerPool[num].incServed, 0, factorySystem.assemblerPool[num].incServed.Length);
							}
						}
					}
					factorySystem.assemblerPool[num].recipeId = num7;
					factorySystem.assemblerPool[num].recipeType = eRecipeType;
				}
				if (num2 > 0 && planetFactory.entityPool != null && num2 < planetFactory.entityPool.Length && planetFactory.entityPool[num2].assemblerId == num)
				{
					planetFactory.entityPool[num2].assemblerId = 0;
				}
				Plugin.Log.LogDebug($"[mirror] 已还原槽位 {num3}（assemblerPool id={num}，entityId→0，recipe={num7}）");
			}
			catch (Exception ex)
			{
				Plugin.Log.LogWarning("[mirror] 还原只读镜像失败：" + ex.Message);
			}
		}

		// ==================== 每帧刷新（只改 DSPCore 控件属性） ====================

		private void DebugDumpSlots()
		{
			if (!DebugEnabled)
			{
				return;
			}
			float realtimeSinceStartup = Time.realtimeSinceStartup;
			if (realtimeSinceStartup < _dbgNext)
			{
				return;
			}
			_dbgNext = realtimeSinceStartup + 2f;
			if (_dbgSb == null)
			{
				_dbgSb = new StringBuilder(256);
			}
			_dbgSb.Length = 0;
			_dbgSb.Append("槽位状态：");
			for (int i = 0; i < SlotCount; i++)
			{
				int recipeId = ((hub != null) ? hub.GetSlotRecipe(i) : 0);
				float progress = ((_slotBars[i] != null) ? _slotBars[i].Progress : -1f);
				bool hasIcon = _slotIcons[i] != null && _slotIcons[i].ProtoID != 0;
				_dbgSb.AppendFormat("[{0}]配方={1} 进度={2:0.00} 有图={3}  ", i, recipeId, progress, hasIcon);
			}
			_dbgSb.Append("选中=").Append(selectedSlot);
			_dbgSb.Append(" | drive=").Append(Patches.DriveTicks);
			Plugin.Log.LogDebug(_dbgSb.ToString());
		}

		private static void SetText(Text text, string value)
		{
			if (text != null && !string.Equals(text.text, value, StringComparison.Ordinal))
			{
				text.text = value;
			}
		}

		private static void SetTone(Text text, Color color)
		{
			if (text != null && text.color != color)
			{
				text.color = color;
			}
		}

		private void ApplySlotCardState(int index, int state)
		{
			if (_slotCards[index] == null || _slotCardState[index] == state)
			{
				return;
			}
			_slotCardState[index] = state;
			CardVisualState visual = ((state == 2) ? CardVisualState.Selected : ((state == 1) ? CardVisualState.Strong : CardVisualState.Normal));
			UiPageLayout.SetCardState(_slotCards[index], visual);
		}

		private void ApplyTileCardState(RectTransform[] cards, int[] states, int index, bool highlighted)
		{
			if (cards[index] == null)
			{
				return;
			}
			int state = (highlighted ? 1 : 0);
			if (states[index] == state)
			{
				return;
			}
			states[index] = state;
			UiPageLayout.SetCardState(cards[index], highlighted ? CardVisualState.Strong : CardVisualState.Normal);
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
			if (_powerText == null || _slotBars[SlotCount - 1] == null || _prodIcons[SlotCount - 1] == null)
			{
				return;
			}
			DebugDumpSlots();
			if (vanillaWinPosSaved)
			{
				UIGame uIGame = ((UIRoot.instance != null) ? UIRoot.instance.uiGame : null);
				UIAssemblerWindow uIAssemblerWindow = ((uIGame != null) ? uIGame.assemblerWindow : null);
				if (uIAssemblerWindow == null || !uIAssemblerWindow.active || uIAssemblerWindow.assemblerId == 0)
				{
					RestoreVanillaWindowPos();
				}
			}

			// 功率
			if (factory.entityPool == null || entityId <= 0 || entityId >= factory.entityPool.Length)
			{
				Close();
				return;
			}
			int powerConId = factory.entityPool[entityId].powerConId;
			PowerSystem powerSystem = factory.powerSystem;
			if (powerConId > 0 && powerSystem != null && powerConsumerPoolValid(powerSystem, powerConId))
			{
				PowerConsumerComponent powerConsumerComponent = powerSystem.consumerPool[powerConId];
				PowerNetwork powerNetwork = ((powerConsumerComponent.networkId >= 0 && powerConsumerComponent.networkId < powerSystem.netPool.Length) ? powerSystem.netPool[powerConsumerComponent.networkId] : null);
				double ratio = ((powerNetwork != null && powerConsumerComponent.networkId > 0) ? powerNetwork.consumerRatio : 0.0);
				double maxWatt = (double)powerConsumerComponent.requiredEnergy * 60.0;
				SetText(_powerText, $"{FormatWatt(maxWatt * ratio)} / {FormatWatt(21600000.0)}  ({ratio * 100.0:0}%)");
			}
			else
			{
				SetText(_powerText, "--");
			}

			// 8 个配方槽：图标按钮 / 标题 / 状态+速率 / UiProgressBar / 清空按钮
			float now = Time.realtimeSinceStartup;
			for (int i = 0; i < SlotCount; i++)
			{
				bool hasSlot = hub.TryGetSlot(i, out var slot);
				int recipeId = (hasSlot ? slot.recipeId : 0);
				int cycles = (hasSlot ? slot.cycleCount : 0);
				if (recipeId != rateLastRecipe[i])
				{
					rateLastRecipe[i] = recipeId;
					rateStamp[i] = now;
					rateCycle[i] = cycles;
					ratePerMin[i] = 0f;
				}
				else if (rateStamp[i] <= 0f)
				{
					rateStamp[i] = now;
					rateCycle[i] = cycles;
				}
				else if (now - rateStamp[i] >= 2f)
				{
					ratePerMin[i] = (float)(cycles - rateCycle[i]) * 60f / (now - rateStamp[i]);
					rateStamp[i] = now;
					rateCycle[i] = cycles;
				}

				if (recipeId == 0)
				{
					if (_slotShownRecipe[i] != 0)
					{
						_slotShownRecipe[i] = 0;
						_slotIcons[i].Proto = null;
						_slotIcons[i].spriteImage.enabled = false;
						_slotIcons[i].WithTip($"槽位 {i + 1} · 左键选配方，右键看原版制造台");
					}
					_slotBars[i].SetProgress(0f);
					SetText(_slotTitles[i], $"槽{i + 1}（空）");
					SetTone(_slotTitles[i], ToneMuted);
					SetText(_slotSubtitles[i], "点击选择配方");
					SetTone(_slotSubtitles[i], ToneMuted);
					if (_slotClearButtons[i].gameObject.activeSelf)
					{
						_slotClearButtons[i].gameObject.SetActive(false);
					}
					ApplySlotCardState(i, (i == selectedSlot) ? 2 : 0);
				}
				else
				{
					RecipeProto recipeProto = LDB.recipes.Select(recipeId);
					if (_slotShownRecipe[i] != recipeId)
					{
						_slotShownRecipe[i] = recipeId;
						if (recipeProto != null)
						{
							_slotIcons[i].Proto = recipeProto;
							_slotIcons[i].spriteImage.enabled = true;
						}
						else
						{
							_slotIcons[i].Proto = null;
							_slotIcons[i].spriteImage.enabled = false;
							_slotIcons[i].WithTip($"槽位 {i + 1} · 配方 {recipeId}");
						}
					}
					int timeSpend = ((slot.recipeExecuteData == null) ? 1 : slot.recipeExecuteData.timeSpend);
					_slotBars[i].SetProgress((timeSpend > 0) ? Mathf.Clamp01((float)slot.time / (float)timeSpend) : 0f);
					string recipeName = ((recipeProto != null) ? recipeProto.name : recipeId.ToString());
					SetText(_slotTitles[i], $"槽{i + 1} {Truncate(recipeName, 6)}");
					SetTone(_slotTitles[i], ToneTitle);
					bool replicating = slot.replicating;
					SetText(_slotSubtitles[i], $"{(replicating ? "生产中" : "待机")} · {ratePerMin[i]:0.0}/min");
					SetTone(_slotSubtitles[i], replicating ? ToneAccent : ToneGold);
					if (!_slotClearButtons[i].gameObject.activeSelf)
					{
						_slotClearButtons[i].gameObject.SetActive(true);
					}
					ApplySlotCardState(i, (i == selectedSlot) ? 2 : 1);
				}
				bool selected = (i == selectedSlot);
				if (_slotIcons[i].Selected != selected)
				{
					_slotIcons[i].Selected = selected;
				}
			}

			// 原料
			int filled = 0;
			try
			{
				filled = hub.FillRequiredInputs(_matItems, SlotCount);
			}
			catch
			{
				filled = 0;
			}
			int allInputTypeCount = hub.AllInputTypeCount;
			for (int j = 0; j < SlotCount; j++)
			{
				int itemId = ((j < filled) ? _matItems[j] : 0);
				if (itemId <= 0)
				{
					if (_matShownItem[j] != 0)
					{
						_matShownItem[j] = 0;
						_matIcons[j].Proto = null;
						if (_matIcons[j].gameObject.activeSelf)
						{
							_matIcons[j].gameObject.SetActive(false);
						}
					}
					SetText(_matCounts[j], "");
					SetText(_matTags[j], "");
					ApplyTileCardState(_matCards, _matCardState, j, false);
					continue;
				}
				ItemProto itemProto = LDB.items.Select(itemId);
				if (_matShownItem[j] != itemId)
				{
					_matShownItem[j] = itemId;
					if (itemProto != null)
					{
						_matIcons[j].Proto = itemProto;
						if (!_matIcons[j].gameObject.activeSelf)
						{
							_matIcons[j].gameObject.SetActive(true);
						}
					}
					else
					{
						_matIcons[j].Proto = null;
						if (_matIcons[j].gameObject.activeSelf)
						{
							_matIcons[j].gameObject.SetActive(false);
						}
					}
				}
				SetText(_matCounts[j], "×" + hub.GetHubStock(itemId));
				SetTone(_matCounts[j], ToneBody);
				bool advertised = hub.IsAdvertisedItem(itemId);
				SetText(_matTags[j], advertised ? "外" : "内");
				SetTone(_matTags[j], advertised ? ToneAccent : ToneGold);
				ApplyTileCardState(_matCards, _matCardState, j, advertised);
			}
			int missingHidden = Mathf.Max(0, allInputTypeCount - filled);
			if (_inputHintText != null)
			{
				int unadvertised = 0;
				try
				{
					unadvertised = hub.GetUnadvertisedExternalInputs(_uiTempUnadvertised, _uiTempUnadvertised.Length);
				}
				catch
				{
					unadvertised = 0;
				}
				if (unadvertised > 0)
				{
					_hintBuilder.Length = 0;
					_hintBuilder.Append("仓库缺料：");
					for (int k = 0; k < unadvertised; k++)
					{
						if (k > 0)
						{
							_hintBuilder.Append(',');
						}
						int id = _uiTempUnadvertised[k];
						ItemProto missingItem = LDB.items.Select(id);
						_hintBuilder.Append((missingItem != null) ? missingItem.name : id.ToString());
					}
					if (missingHidden > 0)
					{
						_hintBuilder.AppendFormat("（另有 {0} 种未显示）", missingHidden);
					}
					SetText(_inputHintText, _hintBuilder.ToString());
					SetTone(_inputHintText, ToneWarning);
				}
				else if (allInputTypeCount > 0)
				{
					SetText(_inputHintText, "原料已齐");
					SetTone(_inputHintText, TonePositive);
				}
				else
				{
					SetText(_inputHintText, "");
					SetTone(_inputHintText, ToneMuted);
				}
			}

			// 产物
			int productCount = 0;
			try
			{
				productCount = hub.CollectProducts(_prodItems, _prodCountVals, SlotCount);
			}
			catch
			{
				productCount = 0;
			}
			for (int l = 0; l < SlotCount; l++)
			{
				int itemId = ((l < productCount) ? _prodItems[l] : 0);
				if (itemId <= 0)
				{
					if (_prodShownItem[l] != 0)
					{
						_prodShownItem[l] = 0;
						_prodIcons[l].Proto = null;
						if (_prodIcons[l].gameObject.activeSelf)
						{
							_prodIcons[l].gameObject.SetActive(false);
						}
					}
					SetText(_prodCounts[l], "");
					ApplyTileCardState(_prodCards, _prodCardState, l, false);
					continue;
				}
				ItemProto itemProto = LDB.items.Select(itemId);
				if (_prodShownItem[l] != itemId)
				{
					_prodShownItem[l] = itemId;
					if (itemProto != null)
					{
						_prodIcons[l].Proto = itemProto;
						if (!_prodIcons[l].gameObject.activeSelf)
						{
							_prodIcons[l].gameObject.SetActive(true);
						}
					}
					else
					{
						_prodIcons[l].Proto = null;
						if (_prodIcons[l].gameObject.activeSelf)
						{
							_prodIcons[l].gameObject.SetActive(false);
						}
					}
				}
				SetText(_prodCounts[l], "×" + _prodCountVals[l]);
				SetTone(_prodCounts[l], ToneBody);
				ApplyTileCardState(_prodCards, _prodCardState, l, true);
			}
		}

		private static bool powerConsumerPoolValid(PowerSystem powerSystem, int powerConId)
		{
			return powerSystem.consumerPool != null && powerConId < powerSystem.consumerPool.Length && powerSystem.netPool != null;
		}

		private static string Truncate(string s, int max)
		{
			if (string.IsNullOrEmpty(s))
			{
				return "";
			}
			if (s.Length > max)
			{
				return s.Substring(0, max) + "…";
			}
			return s;
		}

		private static string FormatWatt(double watt)
		{
			if (watt >= 1000000.0)
			{
				return (watt / 1000000.0).ToString("0.00") + " MW";
			}
			if (watt >= 1000.0)
			{
				return (watt / 1000.0).ToString("0.0") + " kW";
			}
			return watt.ToString("0") + " W";
		}
	}
}
