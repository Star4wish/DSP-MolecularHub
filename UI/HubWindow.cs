using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Text;
using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;

namespace DSPMolecularHub
{
	internal sealed class HubWindow : MonoBehaviour
	{
		private const float CellW = 96f;

		private const float CellH = 96f;

		private const float CellGap = 8f;

		public static HubWindow Instance;

		public static bool DebugEnabled;

		private RectTransform root;

		private Text titleText;

		private Text powerText;

		private Text stateText;

		private Text busText;

		private readonly Image[] slotIcons = new Image[8];

		private readonly Image[] slotFrames = new Image[8];

		private readonly Image[] slotProgress = new Image[8];

		private readonly Text[] slotLabels = new Text[8];

		private readonly Image[] slotSelect = new Image[8];

		private PlanetFactory factory;

		private HubComponent hub;

		private int entityId;

		private int selectedSlot = -1;

		private Font font;

		private bool built;

		public static Vector2 SavedPanelPos = new Vector2(-40f, 0f);

		private static bool vanillaWinPosSaved;

		private static Vector2 vanillaWinOriginalPos;

		private const float VanillaWinYOffset = 140f;

		private readonly Image[] matIcons = new Image[8];

		private readonly Text[] matCounts = new Text[8];

		private readonly Image[] matFrames = new Image[8];

		private readonly Text[] matTags = new Text[8];

		private readonly Image[] prodIcons = new Image[8];

		private readonly Text[] prodCounts = new Text[8];

		private readonly Image[] prodFrames = new Image[8];

		private readonly int[] prodItems = new int[8];

		private readonly int[] prodCountVals = new int[8];

		private readonly int[] matItems = new int[8];

		private Text inputHintText;

		private readonly int[] uiTempUnadvertised = new int[16];

		private int vanillaSlot = -1;

		// P4 只读镜像：右键打开原版制造台窗口时，临时把"脱离实体"的槽位组件伪装成挂在枢纽实体上
		// （assemblerPool[slot].entityId = 枢纽实体、entityPool[枢纽].assemblerId = 槽位），
		// 让原版窗口能读到合法实体与名称；关窗时EndSlotMirror()把两个字段和配方一起还原。
		private static int mirrorSlotIndex = -1;

		// 「仓库」按钮打开原版仓库窗会 shut 掉自绘窗；记下实体，原版仓库窗关闭时自动把枢纽窗开回来。
		private static int reopenAfterStorageEntity;

		/// <summary>0.2.0 实机回归（用户要求）：原版仓库窗开着时枢纽窗一直保持开启，不跟着关。</summary>
		private static int keepOpenWithStorageEntity;

		private static int mirrorPoolId = -1;

		private static int mirrorHubEntity = -1;

		private static int mirrorSavedRecipeId;

		private static ERecipeType mirrorSavedRecipeType;

		internal static bool IsSlotMirrorActive
		{
			get
			{
				return mirrorSlotIndex >= 0;
			}
		}

		private float matFlashUntil;

		private readonly float[] clearBtnLast = new float[8];

		private RectTransform detailPanel;

		private Text detailText;

		private int detailSlot = -1;

		private static readonly float[] rateStamp = new float[8];

		private static readonly int[] rateCycle = new int[8];

		private static readonly float[] ratePerMin = new float[8];

		private static readonly int[] rateLastRecipe = new int[8];

		private readonly List<int> wantedCache = new List<int>(32);

		private StringBuilder dbgSb;

		private float dbgNext;

		public bool IsOpen
		{
			get
			{
				if (root != null)
				{
					return root.gameObject.activeSelf;
				}
				return false;
			}
		}

		public static void EnsureCreated()
		{
			if (!(Instance != null))
			{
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
				GameObject gameObject = new GameObject("molecularhub-window");
				gameObject.transform.SetParent(null, worldPositionStays: false);
				gameObject.transform.localScale = Vector3.one;
				gameObject.transform.localPosition = Vector3.zero;
				UnityEngine.Object.DontDestroyOnLoad(gameObject);
				Instance = gameObject.AddComponent<HubWindow>();
				Instance.Build();
				Plugin.Log.LogInfo("枢纽窗口已创建为场景根画布（不依赖游戏 UI 层级，可见性自己管）。");
			}
		}

		public static void OpenFor(int newEntityId)
		{
			EnsureCreated();
			if (Instance == null)
			{
				Plugin.Log.LogError("打开枢纽窗口失败：窗口对象创建失败（看上面几条 Warning 定位是哪一步）。");
			}
			else
			{
				Instance.Open(newEntityId);
			}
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

		/// <summary>仓库界面开着期间（用户要求：开仓库时枢纽 UI 要一直保持开启），原版关窗钩子不能把枢纽窗带走。</summary>
		internal static bool ShouldKeepOpenWithStorage => keepOpenWithStorageEntity > 0;

		/// <summary>原版仓库窗还开着时，若枢纽窗被原版 ShutAllFunctionWindow 连带关掉，就在下一帧补开回来。</summary>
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
				Plugin.Log.LogInfo($"[ui] 原版仓库窗开着 → 保持枢纽窗口开启：entity={num}");
			}
			catch (Exception ex)
			{
				Plugin.Log.LogWarning("[ui] 补开枢纽窗口失败：" + ex.Message);
			}
		}

		/// <summary>原版仓库窗关闭后，把点「仓库」按钮之前开着的枢纽窗自动开回来（保持操作连续性）。</summary>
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
				Plugin.Log.LogInfo($"[ui] 原版仓库窗关闭 → 重新打开枢纽窗口：entity={num}");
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

		/// <summary>P4：打开原版 60 格仓库窗口（复用 UIStorageWindow；复刻原版打开顺序，避免 UI 状态不一致）。</summary>
		/// <param name="rememberReopen">true=用户点「仓库」按钮，关掉仓库窗后自动把枢纽窗开回来；自检等内部调用传 false，避免读档时自己弹窗。</param>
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
				// 0.2.0 实机回归（用户要求）：开仓库前按当前配方重设「自动化输入限制」，
				// 避免用户手动拖过滑块/读档后 UI 显示的允许格数与分配表不一致。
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
				Plugin.Log.LogInfo($"[ui] 打开原版仓库窗口：hub={entityId} storageId={storageId}");
			}
			catch (Exception ex)
			{
				Plugin.Log.LogWarning("打开原版仓库窗口失败：" + ex.Message);
			}
		}

		public static void Tick()


		{
			if (Instance != null && Instance.IsOpen)
			{
				Instance.UpdateUI();
			}
			EnsureHubOpenWithStorage();
		}

		private void Open(int newEntityId)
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
			if (!root.gameObject.activeSelf)
			{
				root.gameObject.SetActive(value: true);
			}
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
			UpdateUI();
			Plugin.Log.LogInfo(string.Format("已打开分子装配枢纽窗口（实体 {0}，槽位 {1} 个）| 父链 lossyScale {2:0.####} | canvas rect {3}x{4} | screen {5}x{6} | activeInHierarchy {7}", newEntityId, 8, transform.lossyScale.x, (root != null) ? ((int)root.rect.width) : (-1), (root != null) ? ((int)root.rect.height) : (-1), Screen.width, Screen.height, (root != null) ? root.gameObject.activeInHierarchy.ToString() : "null"));
		}

		public void Close()
		{
			int num = entityId;
			Patches.HookFastTransfer(attach: false);
			EndSlotMirror();
			CloseMirrorVanillaWindow();
			vanillaSlot = -1;
			// 用户要求（0.2.0 实机回归）：点枢纽右上角 X 时，连带把原版仓库窗一起关掉。
			keepOpenWithStorageEntity = 0;
			reopenAfterStorageEntity = 0;
			try
			{
				UIStorageWindow storageWindow = ((UIRoot.instance != null && UIRoot.instance.uiGame != null) ? UIRoot.instance.uiGame.storageWindow : null);
				if (storageWindow != null && storageWindow.active)
				{
					UIRoot.instance.uiGame.ShutStorageWindow();
					Plugin.Log.LogInfo("[ui] 枢纽窗口关闭 → 连带关闭原版仓库窗口");
				}
			}
			catch (Exception ex2)
			{
				Plugin.Log.LogWarning("[ui] 关闭原版仓库窗失败：" + ex2.Message);
			}
			if (root != null && root.gameObject.activeSelf)
			{
				root.gameObject.SetActive(value: false);
			}
			hub = null;
			factory = null;
			entityId = 0;
			selectedSlot = -1;
			try
			{
				PlayerAction_Inspect playerAction_Inspect = ((GameMain.mainPlayer != null && GameMain.mainPlayer.controller != null) ? GameMain.mainPlayer.controller.actionInspect : null);
				if (num > 0 && playerAction_Inspect != null && playerAction_Inspect.inspectId == num && playerAction_Inspect.inspectType == EObjectType.None)
				{
					playerAction_Inspect.InspectNothing();
				}
			}
			catch (Exception ex)
			{
				Plugin.Log.LogDebug("[hubwindow] 清除查看焦点失败：" + ex.Message);
			}
		}

		public static void RestoreVanillaWindowPos()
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

		private void Build()
		{
			if (built)
			{
				return;
			}
			built = true;
			font = FindGameFont();
			Canvas canvas = gameObject.GetComponent<Canvas>();
			if (canvas == null)
			{
				canvas = gameObject.AddComponent<Canvas>();
			}
			canvas.renderMode = RenderMode.ScreenSpaceOverlay;
			canvas.overrideSorting = true;
			canvas.sortingOrder = 30000;
			CanvasScaler canvasScaler = gameObject.GetComponent<CanvasScaler>();
			if (canvasScaler == null)
			{
				canvasScaler = gameObject.AddComponent<CanvasScaler>();
			}
			canvasScaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
			canvasScaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
			canvasScaler.matchWidthOrHeight = 0.5f;
			canvasScaler.referenceResolution = new Vector2(1920f, 1080f);
			if (gameObject.GetComponent<GraphicRaycaster>() == null)
			{
				gameObject.AddComponent<GraphicRaycaster>();
			}
			root = gameObject.GetComponent<RectTransform>();
			root.localScale = Vector3.one;
			BuildPanel();
			try
			{
				_ = Instance != null;
			}
			catch
			{
			}
		}

		public void LogSlotIds(HubComponent h)
		{
			try
			{
				if (h != null)
				{
					StringBuilder stringBuilder = new StringBuilder(160);
					stringBuilder.Append("槽位 assemblerPool id：");
					for (int i = 0; i < 8; i++)
					{
						stringBuilder.AppendFormat("[{0}]={1} ", i, h.GetSlotPoolId(i));
					}
					stringBuilder.Append("接口位=").Append(h.InterfacePoolId);
					Plugin.Log.LogInfo(stringBuilder.ToString());
				}
			}
			catch (Exception ex)
			{
				Plugin.Log.LogWarning("打印槽位 id 失败：" + ex.Message);
			}
		}

		private void BuildPanel()
		{
			GameObject gameObject = MakeNode("panel", root, Vector2.zero, new Vector2(0.5f, 0.5f));
			RectTransform component = gameObject.GetComponent<RectTransform>();
			component.pivot = new Vector2(0.5f, 0.5f);
			component.sizeDelta = new Vector2(620f, 660f);
			component.anchoredPosition = SavedPanelPos;
			gameObject.AddComponent<Image>().color = new Color(0.06f, 0.13f, 0.12f, 0.94f);
			GameObject gameObject2 = MakeNode("bar", component, Vector2.zero, new Vector2(0.5f, 1f));
			RectTransform component2 = gameObject2.GetComponent<RectTransform>();
			component2.pivot = new Vector2(0.5f, 1f);
			component2.sizeDelta = new Vector2(620f, 44f);
			component2.anchoredPosition = Vector2.zero;
			gameObject2.AddComponent<Image>().color = new Color(HubConst.TintTeal.r * 0.5f, HubConst.TintTeal.g * 0.5f, HubConst.TintTeal.b * 0.5f, 0.95f);
			titleText = MakeText("title", component2, "分子装配枢纽", 20, TextAnchor.MiddleLeft, new Vector2(142f, 0f), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f));
			titleText.rectTransform.sizeDelta = new Vector2(280f, 44f);
			powerText = MakeText("power", component2, "", 15, TextAnchor.MiddleRight, new Vector2(-122f, 0f), new Vector2(1f, 0.5f), new Vector2(1f, 0.5f));
			powerText.rectTransform.sizeDelta = new Vector2(240f, 44f);
			powerText.color = HubConst.TintGold;
			Color color = new Color(0.55f, 0.16f, 0.16f, 0.95f);
			GameObject gameObject3 = MakeNode("close", component2, new Vector2(-24f, 0f), new Vector2(1f, 0.5f));
			RectTransform component3 = gameObject3.GetComponent<RectTransform>();
			component3.pivot = new Vector2(0.5f, 0.5f);
			component3.sizeDelta = new Vector2(34f, 34f);
			Image image = gameObject3.AddComponent<Image>();
			image.color = color;
			GameObject gameObject4 = MakeNode("closeHover", gameObject3.transform, Vector2.zero, new Vector2(0.5f, 0.5f));
			RectTransform component4 = gameObject4.GetComponent<RectTransform>();
			component4.pivot = new Vector2(0.5f, 0.5f);
			component4.sizeDelta = new Vector2(34f, 34f);
			Image image2 = gameObject4.AddComponent<Image>();
			image2.color = new Color(1f, 1f, 1f, 0f);
			image2.raycastTarget = false;
			UIButton uIButton = gameObject3.AddComponent<UIButton>();
			uIButton.transitions = new UIButton.Transition[1];
			uIButton.transitions[0] = new UIButton.Transition
			{
				target = image2,
				normalColor = new Color(1f, 1f, 1f, 0f),
				mouseoverColor = new Color(1f, 0.35f, 0.35f, 0.55f),
				pressedColor = new Color(1f, 1f, 1f, 0.85f)
			};
			Button button = gameObject3.AddComponent<Button>();
			button.targetGraphic = image;
			uIButton.button = button;
			uIButton.tips = default;
			uIButton.onClick += (int _) =>
			{
				Close();
			};
			Text text = MakeText("closeLabel", gameObject3.transform, "X", 18, TextAnchor.MiddleCenter, Vector2.zero, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f));
			text.rectTransform.sizeDelta = new Vector2(34f, 34f);
			text.color = Color.white;
			GameObject gameObject5 = MakeNode("clear", component2, new Vector2(-72f, 0f), new Vector2(1f, 0.5f));
			RectTransform component5 = gameObject5.GetComponent<RectTransform>();
			component5.pivot = new Vector2(0.5f, 0.5f);
			component5.sizeDelta = new Vector2(64f, 26f);
			Image image3 = gameObject5.AddComponent<Image>();
			image3.color = new Color(0.22f, 0.2f, 0.12f, 0.95f);
			GameObject gameObject6 = MakeNode("clearHover", gameObject5.transform, Vector2.zero, new Vector2(0.5f, 0.5f));
			RectTransform component6 = gameObject6.GetComponent<RectTransform>();
			component6.pivot = new Vector2(0.5f, 0.5f);
			component6.sizeDelta = new Vector2(64f, 26f);
			Image image4 = gameObject6.AddComponent<Image>();
			image4.color = new Color(1f, 1f, 1f, 0f);
			image4.raycastTarget = false;
			UIButton uIButton2 = gameObject5.AddComponent<UIButton>();
			uIButton2.transitions = new UIButton.Transition[1];
			uIButton2.transitions[0] = new UIButton.Transition
			{
				target = image4,
				normalColor = new Color(1f, 1f, 1f, 0f),
				mouseoverColor = new Color(HubConst.TintGold.r, HubConst.TintGold.g, HubConst.TintGold.b, 0.35f),
				pressedColor = new Color(1f, 1f, 1f, 0.7f)
			};
			Button button2 = gameObject5.AddComponent<Button>();
			button2.targetGraphic = image3;
			uIButton2.button = button2;
			uIButton2.tips = default;
			uIButton2.onClick += (int _) =>
			{
				ClearRecipes();
			};
			Text text2 = MakeText("clearLabel", gameObject5.transform, "清空", 13, TextAnchor.MiddleCenter, Vector2.zero, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f));
			text2.rectTransform.sizeDelta = new Vector2(64f, 26f);
			text2.color = Color.white;
			GameObject storageBtn = MakeNode("storage", component2, new Vector2(-144f, 0f), new Vector2(1f, 0.5f));
			RectTransform storageRt = storageBtn.GetComponent<RectTransform>();
			storageRt.pivot = new Vector2(0.5f, 0.5f);
			storageRt.sizeDelta = new Vector2(64f, 26f);
			Image storageImg = storageBtn.AddComponent<Image>();
			storageImg.color = new Color(0.12f, 0.3f, 0.28f, 0.95f);
			GameObject storageHover = MakeNode("storageHover", storageBtn.transform, Vector2.zero, new Vector2(0.5f, 0.5f));
			RectTransform storageHoverRt = storageHover.GetComponent<RectTransform>();
			storageHoverRt.pivot = new Vector2(0.5f, 0.5f);
			storageHoverRt.sizeDelta = new Vector2(64f, 26f);
			Image storageHoverImg = storageHover.AddComponent<Image>();
			storageHoverImg.color = new Color(1f, 1f, 1f, 0f);
			storageHoverImg.raycastTarget = false;
			UIButton storageButton = storageBtn.AddComponent<UIButton>();
			storageButton.transitions = new UIButton.Transition[1];
			storageButton.transitions[0] = new UIButton.Transition
			{
				target = storageHoverImg,
				normalColor = new Color(1f, 1f, 1f, 0f),
				mouseoverColor = new Color(HubConst.TintTeal.r, HubConst.TintTeal.g, HubConst.TintTeal.b, 0.35f),
				pressedColor = new Color(1f, 1f, 1f, 0.7f)
			};
			Button storageButtonComp = storageBtn.AddComponent<Button>();
			storageButtonComp.targetGraphic = storageImg;
			storageButton.button = storageButtonComp;
			storageButton.tips = default;
			storageButton.onClick += (int _) =>
			{
				OpenVanillaStorage(true);
			};
			Text storageLabel = MakeText("storageLabel", storageBtn.transform, "仓库", 13, TextAnchor.MiddleCenter, Vector2.zero, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f));
			storageLabel.rectTransform.sizeDelta = new Vector2(64f, 26f);
			storageLabel.color = Color.white;
			WindowDrag windowDrag = gameObject2.AddComponent<WindowDrag>();
			windowDrag.target = component;
			windowDrag.canvas = base.gameObject.GetComponent<Canvas>();
			RectTransform component7 = MakeNode("grid", component, Vector2.zero, new Vector2(0.5f, 1f)).GetComponent<RectTransform>();
			component7.pivot = new Vector2(0.5f, 1f);
			component7.sizeDelta = new Vector2(408f, 200f);
			component7.anchoredPosition = new Vector2(0f, -52f);
			for (int num = 0; num < 8; num++)
			{
				int num2 = num % 4;
				int num3 = num / 4;
				GameObject gameObject7 = MakeNode("slot" + num, component7, Vector2.zero, new Vector2(0f, 1f));
				RectTransform component8 = gameObject7.GetComponent<RectTransform>();
				component8.pivot = new Vector2(0f, 1f);
				component8.sizeDelta = new Vector2(96f, 96f);
				component8.anchoredPosition = new Vector2((float)num2 * 104f, (float)(-num3) * 104f);
				Image image5 = gameObject7.AddComponent<Image>();
				image5.color = new Color(0.1f, 0.22f, 0.2f, 0.95f);
				slotFrames[num] = image5;
				GameObject gameObject8 = MakeNode("icon", component8, Vector2.zero, new Vector2(0.5f, 0.5f));
				RectTransform component9 = gameObject8.GetComponent<RectTransform>();
				component9.pivot = new Vector2(0.5f, 0.5f);
				component9.sizeDelta = new Vector2(64f, 64f);
				Image image6 = gameObject8.AddComponent<Image>();
				image6.preserveAspect = true;
				image6.raycastTarget = false;
				slotIcons[num] = image6;
				GameObject gameObject9 = MakeNode("progress", component8, Vector2.zero, new Vector2(0.5f, 0f));
				RectTransform component10 = gameObject9.GetComponent<RectTransform>();
				component10.pivot = new Vector2(0.5f, 0.5f);
				component10.sizeDelta = new Vector2(84f, 8f);
				component10.anchoredPosition = new Vector2(0f, 12f);
				Image image7 = gameObject9.AddComponent<Image>();
				image7.color = new Color(HubConst.TintGold.r, HubConst.TintGold.g, HubConst.TintGold.b, 0.9f);
				image7.type = Image.Type.Filled;
				image7.fillMethod = Image.FillMethod.Horizontal;
				image7.fillAmount = 0f;
				image7.raycastTarget = false;
				slotProgress[num] = image7;
				Text text3 = MakeText("label", component8, "", 12, TextAnchor.LowerCenter, new Vector2(0f, 24f), new Vector2(0.5f, 0f), new Vector2(0.5f, 0f));
				text3.rectTransform.sizeDelta = new Vector2(90f, 18f);
				slotLabels[num] = text3;
				GameObject gameObject10 = MakeNode("select", component8, Vector2.zero, new Vector2(0.5f, 0.5f));
				RectTransform component11 = gameObject10.GetComponent<RectTransform>();
				component11.pivot = new Vector2(0.5f, 0.5f);
				component11.sizeDelta = new Vector2(92f, 92f);
				Image image8 = gameObject10.AddComponent<Image>();
				image8.color = new Color(HubConst.TintGold.r, HubConst.TintGold.g, HubConst.TintGold.b, 0.2f);
				image8.raycastTarget = false;
				gameObject10.SetActive(value: false);
				slotSelect[num] = image8;
				int captured = num;
				UIButton uIButton3 = gameObject7.AddComponent<UIButton>();
				GameObject gameObject11 = MakeNode("hover", component8, Vector2.zero, new Vector2(0.5f, 0.5f));
				RectTransform component12 = gameObject11.GetComponent<RectTransform>();
				component12.pivot = new Vector2(0.5f, 0.5f);
				component12.sizeDelta = new Vector2(94f, 94f);
				Image image9 = gameObject11.AddComponent<Image>();
				image9.color = new Color(HubConst.TintGold.r, HubConst.TintGold.g, HubConst.TintGold.b, 0f);
				image9.raycastTarget = false;
				uIButton3.transitions = new UIButton.Transition[1];
				uIButton3.transitions[0] = new UIButton.Transition
				{
					target = image9,
					normalColor = new Color(HubConst.TintGold.r, HubConst.TintGold.g, HubConst.TintGold.b, 0f),
					mouseoverColor = new Color(HubConst.TintGold.r, HubConst.TintGold.g, HubConst.TintGold.b, 0.18f),
					pressedColor = new Color(HubConst.TintGold.r, HubConst.TintGold.g, HubConst.TintGold.b, 0.4f)
				};
				uIButton3.button = gameObject7.GetComponent<Button>();
				if (uIButton3.button == null)
				{
					uIButton3.button = gameObject7.AddComponent<Button>();
				}
				uIButton3.button.targetGraphic = image5;
				uIButton3.tips = default;
				uIButton3.onClick += (int _) =>
				{
					OnSlotClick(captured);
				};
				GameObject gameObject12 = MakeNode("clearX", component8, new Vector2(-3f, -3f), new Vector2(1f, 1f));
				RectTransform component13 = gameObject12.GetComponent<RectTransform>();
				component13.pivot = new Vector2(1f, 1f);
				component13.sizeDelta = new Vector2(22f, 22f);
				Image image10 = gameObject12.AddComponent<Image>();
				image10.color = new Color(0.04f, 0.04f, 0.05f, 0.92f);
				GameObject gameObject13 = MakeNode("xHover", gameObject12.transform, Vector2.zero, new Vector2(0.5f, 0.5f));
				RectTransform component14 = gameObject13.GetComponent<RectTransform>();
				component14.pivot = new Vector2(0.5f, 0.5f);
				component14.sizeDelta = new Vector2(22f, 22f);
				Image image11 = gameObject13.AddComponent<Image>();
				image11.color = new Color(1f, 1f, 1f, 0f);
				image11.raycastTarget = false;
				UIButton uIButton4 = gameObject12.AddComponent<UIButton>();
				uIButton4.transitions = new UIButton.Transition[1];
				uIButton4.transitions[0] = new UIButton.Transition
				{
					target = image11,
					normalColor = new Color(1f, 1f, 1f, 0f),
					mouseoverColor = new Color(1f, 0.3f, 0.3f, 0.55f),
					pressedColor = new Color(1f, 1f, 1f, 0.85f)
				};
				Button button3 = gameObject12.AddComponent<Button>();
				button3.targetGraphic = image10;
				uIButton4.button = button3;
				uIButton4.tips = default;
				int xCaptured = num;
				uIButton4.onClick += (int _) =>
				{
					OnSlotClear(xCaptured);
				};
				for (int num4 = 0; num4 < 2; num4++)
				{
					GameObject gameObject14 = MakeNode("xBar" + num4, gameObject12.transform, Vector2.zero, new Vector2(0.5f, 0.5f));
					RectTransform component15 = gameObject14.GetComponent<RectTransform>();
					component15.pivot = new Vector2(0.5f, 0.5f);
					component15.anchoredPosition = Vector2.zero;
					component15.sizeDelta = new Vector2(17f, 3f);
					component15.localRotation = Quaternion.Euler(0f, 0f, (num4 == 0) ? 45f : (-45f));
					Image image12 = gameObject14.AddComponent<Image>();
					image12.color = new Color(1f, 0.3f, 0.3f, 1f);
					image12.raycastTarget = false;
				}
				SlotRightClick slotRightClick = gameObject7.AddComponent<SlotRightClick>();
				slotRightClick.slotIndex = num;
				slotRightClick.onRightClick = OnSlotRightClick;
			}
			GameObject gameObject15 = MakeNode("matPanel", component, new Vector2(0f, -260f), new Vector2(0.5f, 1f));
			RectTransform component16 = gameObject15.GetComponent<RectTransform>();
			component16.pivot = new Vector2(0.5f, 1f);
			component16.sizeDelta = new Vector2(580f, 124f);
			gameObject15.AddComponent<Image>().color = new Color(0.04f, 0.09f, 0.09f, 0.9f);
			Text text4 = MakeText("matTitle", component16, "原料", 12, TextAnchor.UpperLeft, new Vector2(10f, -4f), new Vector2(0f, 1f), new Vector2(0f, 1f));
			text4.rectTransform.pivot = new Vector2(0f, 1f);
			text4.rectTransform.anchoredPosition = new Vector2(10f, -4f);
			text4.rectTransform.sizeDelta = new Vector2(360f, 16f);
			text4.color = new Color(0.75f, 0.85f, 0.83f);
			busText = MakeText("busHint", component16, "左键收入背包", 12, TextAnchor.UpperRight, new Vector2(-10f, -4f), new Vector2(1f, 1f), new Vector2(1f, 1f));
			busText.rectTransform.pivot = new Vector2(1f, 1f);
			busText.rectTransform.anchoredPosition = new Vector2(-10f, -4f);
			busText.rectTransform.sizeDelta = new Vector2(300f, 16f);
			busText.color = new Color(0.75f, 0.85f, 0.83f);
			Text text5 = MakeText("matRowLabel", component16, "原料槽位", 12, TextAnchor.MiddleCenter, new Vector2(4f, -24f), new Vector2(0f, 1f), new Vector2(0f, 1f));
			text5.rectTransform.pivot = new Vector2(0f, 1f);
			text5.rectTransform.anchoredPosition = new Vector2(4f, -24f);
			text5.rectTransform.sizeDelta = new Vector2(56f, 76f);
			text5.color = new Color(0.75f, 0.85f, 0.83f);
			text5.horizontalOverflow = HorizontalWrapMode.Wrap;
			for (int num5 = 0; num5 < 8; num5++)
			{
				GameObject gameObject16 = MakeNode("mat" + num5, component16, new Vector2(64f + (float)num5 * 64f, -24f), new Vector2(0f, 1f));
				RectTransform component17 = gameObject16.GetComponent<RectTransform>();
				component17.pivot = new Vector2(0f, 1f);
				component17.sizeDelta = new Vector2(58f, 76f);
				Image image13 = gameObject16.AddComponent<Image>();
				image13.color = new Color(0.12f, 0.24f, 0.22f, 0.95f);
				matFrames[num5] = image13;
				GameObject gameObject17 = MakeNode("icon", component17, new Vector2(0f, -4f), new Vector2(0.5f, 1f));
				RectTransform component18 = gameObject17.GetComponent<RectTransform>();
				component18.pivot = new Vector2(0.5f, 1f);
				component18.sizeDelta = new Vector2(42f, 42f);
				Image image14 = gameObject17.AddComponent<Image>();
				image14.preserveAspect = true;
				image14.raycastTarget = false;
				matIcons[num5] = image14;
				Text text6 = MakeText("cnt", component17, "", 12, TextAnchor.LowerCenter, new Vector2(0f, 2f), new Vector2(0.5f, 0f), new Vector2(0.5f, 0f));
				text6.rectTransform.sizeDelta = new Vector2(54f, 18f);
				text6.color = Color.white;
				matCounts[num5] = text6;
				Text text7 = MakeText("tag", component17, "", 10, TextAnchor.UpperRight, new Vector2(-2f, -1f), new Vector2(1f, 1f), new Vector2(1f, 1f));
				text7.rectTransform.pivot = new Vector2(1f, 1f);
				text7.rectTransform.anchoredPosition = new Vector2(-2f, -1f);
				text7.rectTransform.sizeDelta = new Vector2(18f, 14f);
				text7.color = new Color(0.6f, 0.9f, 0.75f);
				matTags[num5] = text7;
				Button button4 = gameObject16.AddComponent<Button>();
				button4.targetGraphic = image13;
				int capturedM = num5;
				button4.onClick.AddListener(() =>
				{
					OnMaterialClick(capturedM);
				});
			}
			inputHintText = MakeText("inputHint", component16, "", 12, TextAnchor.LowerLeft, new Vector2(10f, 3f), new Vector2(0f, 0f), new Vector2(0f, 0f));
			inputHintText.rectTransform.pivot = new Vector2(0f, 0f);
			inputHintText.rectTransform.anchoredPosition = new Vector2(10f, 3f);
			inputHintText.rectTransform.sizeDelta = new Vector2(560f, 16f);
			inputHintText.color = new Color(0.62f, 0.75f, 0.72f);
			inputHintText.horizontalOverflow = HorizontalWrapMode.Wrap;
			GameObject gameObject18 = MakeNode("prodPanel", component, new Vector2(0f, -392f), new Vector2(0.5f, 1f));
			RectTransform component19 = gameObject18.GetComponent<RectTransform>();
			component19.pivot = new Vector2(0.5f, 1f);
			component19.sizeDelta = new Vector2(580f, 124f);
			gameObject18.AddComponent<Image>().color = new Color(0.04f, 0.09f, 0.09f, 0.9f);
			Text text8 = MakeText("prodTitle", component19, "产物", 12, TextAnchor.UpperLeft, new Vector2(10f, -4f), new Vector2(0f, 1f), new Vector2(0f, 1f));
			text8.rectTransform.pivot = new Vector2(0f, 1f);
			text8.rectTransform.anchoredPosition = new Vector2(10f, -4f);
			text8.rectTransform.sizeDelta = new Vector2(400f, 16f);
			text8.color = new Color(0.75f, 0.85f, 0.83f);
			Text text9 = MakeText("prodHint", component19, "左键收入背包", 12, TextAnchor.UpperRight, new Vector2(-10f, -4f), new Vector2(1f, 1f), new Vector2(1f, 1f));
			text9.rectTransform.pivot = new Vector2(1f, 1f);
			text9.rectTransform.anchoredPosition = new Vector2(-10f, -4f);
			text9.rectTransform.sizeDelta = new Vector2(200f, 16f);
			text9.color = new Color(0.75f, 0.85f, 0.83f);
			Text text10 = MakeText("prodRowLabel", component19, "产物槽位", 12, TextAnchor.MiddleCenter, new Vector2(4f, -24f), new Vector2(0f, 1f), new Vector2(0f, 1f));
			text10.rectTransform.pivot = new Vector2(0f, 1f);
			text10.rectTransform.anchoredPosition = new Vector2(4f, -24f);
			text10.rectTransform.sizeDelta = new Vector2(56f, 76f);
			text10.color = new Color(0.75f, 0.85f, 0.83f);
			text10.horizontalOverflow = HorizontalWrapMode.Wrap;
			for (int num6 = 0; num6 < 8; num6++)
			{
				GameObject gameObject19 = MakeNode("prod" + num6, component19, new Vector2(64f + (float)num6 * 64f, -24f), new Vector2(0f, 1f));
				RectTransform component20 = gameObject19.GetComponent<RectTransform>();
				component20.pivot = new Vector2(0f, 1f);
				component20.sizeDelta = new Vector2(58f, 76f);
				Image image15 = gameObject19.AddComponent<Image>();
				image15.color = new Color(0.1f, 0.2f, 0.19f, 0.9f);
				prodFrames[num6] = image15;
				GameObject gameObject20 = MakeNode("icon", component20, new Vector2(0f, -4f), new Vector2(0.5f, 1f));
				RectTransform component21 = gameObject20.GetComponent<RectTransform>();
				component21.pivot = new Vector2(0.5f, 1f);
				component21.sizeDelta = new Vector2(42f, 42f);
				Image image16 = gameObject20.AddComponent<Image>();
				image16.preserveAspect = true;
				image16.raycastTarget = false;
				prodIcons[num6] = image16;
				Text text11 = MakeText("cnt", component20, "", 12, TextAnchor.LowerCenter, new Vector2(0f, 2f), new Vector2(0.5f, 0f), new Vector2(0.5f, 0f));
				text11.rectTransform.sizeDelta = new Vector2(54f, 18f);
				text11.color = Color.white;
				prodCounts[num6] = text11;
				Button button5 = gameObject19.AddComponent<Button>();
				button5.targetGraphic = image15;
				int capturedP = num6;
				button5.onClick.AddListener(() =>
				{
					OnProductClick(capturedP);
				});
			}
			stateText = MakeText("state", component, "", 16, TextAnchor.UpperLeft, new Vector2(12f, -524f), new Vector2(0f, 1f), new Vector2(0f, 1f));
			stateText.rectTransform.pivot = new Vector2(0f, 1f);
			stateText.rectTransform.anchoredPosition = new Vector2(12f, -524f);
			stateText.rectTransform.sizeDelta = new Vector2(component.sizeDelta.x - 24f, 100f);
			stateText.color = new Color(0.75f, 0.85f, 0.83f);
			stateText.horizontalOverflow = HorizontalWrapMode.Wrap;
			stateText.verticalOverflow = VerticalWrapMode.Overflow;
			GameObject gameObject21 = MakeNode("detail", root, new Vector2(330f, 0f), new Vector2(0.5f, 0.5f));
			detailPanel = gameObject21.GetComponent<RectTransform>();
			detailPanel.pivot = new Vector2(0.5f, 0.5f);
			detailPanel.sizeDelta = new Vector2(400f, 480f);
			Image image17 = gameObject21.AddComponent<Image>();
			image17.color = new Color(0.05f, 0.11f, 0.1f, 0.96f);
			Button button6 = gameObject21.AddComponent<Button>();
			button6.targetGraphic = image17;
			button6.onClick.AddListener(() =>
			{
				ToggleDetail(-1);
			});
			detailText = MakeText("detailText", gameObject21.transform, "", 14, TextAnchor.UpperLeft, new Vector2(12f, -10f), new Vector2(0f, 1f), new Vector2(1f, 1f));
			detailText.rectTransform.pivot = new Vector2(0.5f, 1f);
			detailText.rectTransform.anchoredPosition = new Vector2(0f, -10f);
			detailText.rectTransform.sizeDelta = new Vector2(-24f, 460f);
			detailText.horizontalOverflow = HorizontalWrapMode.Wrap;
			detailText.verticalOverflow = VerticalWrapMode.Overflow;
			detailText.color = new Color(0.85f, 0.93f, 0.9f);
			gameObject21.SetActive(value: false);
			root.gameObject.SetActive(value: false);
		}

		private GameObject MakeNode(string name, Transform parent, Vector2 pos, Vector2 anchor)
		{
			GameObject gameObject = new GameObject(name);
			gameObject.transform.SetParent(parent, worldPositionStays: false);
			RectTransform rectTransform = gameObject.AddComponent<RectTransform>();
			rectTransform.anchorMin = anchor;
			rectTransform.anchorMax = anchor;
			rectTransform.pivot = anchor;
			rectTransform.anchoredPosition = pos;
			rectTransform.localScale = Vector3.one;
			return gameObject;
		}

		private Text MakeText(string name, Transform parent, string value, int size, TextAnchor anchor, Vector2 pos, Vector2 anchorMin, Vector2 anchorMax)
		{
			GameObject gameObject = new GameObject(name);
			gameObject.transform.SetParent(parent, worldPositionStays: false);
			RectTransform rectTransform = gameObject.AddComponent<RectTransform>();
			rectTransform.anchorMin = anchorMin;
			rectTransform.anchorMax = anchorMax;
			rectTransform.pivot = new Vector2(0.5f, 0.5f);
			rectTransform.anchoredPosition = pos;
			Text text = gameObject.AddComponent<Text>();
			text.text = value;
			text.fontSize = size;
			text.alignment = anchor;
			text.color = Color.white;
			if (font != null)
			{
				text.font = font;
			}
			text.raycastTarget = false;
			return text;
		}

		private static Font FindGameFont()
		{
			try
			{
				Text[] array = Resources.FindObjectsOfTypeAll<Text>();
				for (int i = 0; i < array.Length; i++)
				{
					if (array[i] != null && array[i].font != null)
					{
						return array[i].font;
					}
				}
			}
			catch
			{
			}
			return null;
		}

		private void ClearRecipes()
		{
			if (hub == null)
			{
				return;
			}
			if (selectedSlot >= 0)
			{
				hub.SetSlotRecipe(selectedSlot, 0);
				Plugin.Log.LogInfo("已清空槽位 " + selectedSlot + " 的配方。");
				selectedSlot = -1;
			}
			else
			{
				for (int i = 0; i < 8; i++)
				{
					hub.SetSlotRecipe(i, 0);
				}
				Plugin.Log.LogInfo("已清空全部 8 个槽位的配方。");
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
				Plugin.Log.LogInfo($"打开配方选择器：槽位 {index}，anchoredPosition ({pos.x:0},{pos.y:0})，屏幕 {Screen.width}x{Screen.height}");
				UIRecipePicker.Popup(pos, OnRecipePicked, ERecipeType.None);
				Plugin.Log.LogInfo("配方选择器已调用 Popup，isOpened=" + UIRecipePicker.isOpened);
			}
		}

		private void OnRecipePicked(RecipeProto recipe)
		{
			int num = selectedSlot;
			selectedSlot = -1;
			Plugin.Log.LogInfo(string.Format("配方回调：槽位={0}，配方={1}", num, (recipe != null) ? (recipe.ID + "(" + recipe.Type.ToString() + ")") : "null"));
			if (hub == null || num < 0)
			{
				Plugin.Log.LogInfo(string.Format("配方回调被忽略：hub={0} slot={1}", (hub == null) ? "null" : "ok", num));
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
			Plugin.Log.LogInfo($"设置后回读：槽位 {num} 的配方 = {hub.GetSlotRecipe(num)}");
		}

		private void OnMaterialClick(int slotIndex)
		{
			try
			{
				if (hub == null)
				{
					return;
				}
				int num = ((slotIndex >= 0 && slotIndex < matItems.Length) ? matItems[slotIndex] : 0);
				if (num <= 0)
				{
					UIRealtimeTip.Popup("该原料格为空");
					return;
				}
				int hubStock = hub.GetHubStock(num);
				if (hubStock <= 0)
				{
					UIRealtimeTip.Popup("枢纽里没有该原料");
					return;
				}
				int num2 = hub.TakeStock(num, hubStock);
				int num3 = 0;
				try
				{
					Player mainPlayer = GameMain.mainPlayer;
					if (mainPlayer != null && mainPlayer.package != null)
					{
						int remainInc = 0;
						num3 = mainPlayer.package.AddItemStacked(num, num2, 0, out remainInc);
					}
				}
				catch (Exception ex)
				{
					Plugin.Log.LogWarning("收料写入背包失败：" + ex.Message);
				}
				int num4 = num2 - num3;
				if (num4 > 0)
				{
					hub.GiveBack(num, num4);
				}
				matFlashUntil = Time.realtimeSinceStartup + 0.35f;
				ItemProto itemProto = LDB.items.Select(num);
				string text = ((itemProto != null) ? itemProto.name : num.ToString());
				Plugin.Log.LogInfo($"收料：{text} ×{num2}（背包 +{num3}，退回总线 {num4}）");
				if (num3 > 0)
				{
					UIItemup.Up(num, num3);
				}
				if (num4 > 0)
				{
					UIRealtimeTip.Popup($"背包已满：{text} ×{num4} 留在枢纽总线");
				}
			}
			catch (Exception ex2)
			{
				Plugin.Log.LogWarning("收料异常：" + ex2.Message);
			}
		}

		private void OnProductClick(int slotIndex)
		{
			try
			{
				if (hub == null)
				{
					return;
				}
				int num = ((slotIndex >= 0 && slotIndex < prodItems.Length) ? prodItems[slotIndex] : 0);
				if (num <= 0)
				{
					UIRealtimeTip.Popup("该产物格为空");
					return;
				}
				int num2 = prodCountVals[slotIndex];
				if (num2 <= 0)
				{
					UIRealtimeTip.Popup("枢纽里没有该产物");
					return;
				}
				int num3 = hub.TakeProductStock(num, num2);
				if (num3 <= 0)
				{
					UIRealtimeTip.Popup("枢纽里没有该产物");
					return;
				}
				int num4 = 0;
				try
				{
					Player mainPlayer = GameMain.mainPlayer;
					if (mainPlayer != null && mainPlayer.package != null)
					{
						int remainInc = 0;
						num4 = mainPlayer.package.AddItemStacked(num, num3, 0, out remainInc);
					}
				}
				catch (Exception ex)
				{
					Plugin.Log.LogWarning("收产物写入背包失败：" + ex.Message);
				}
				int num5 = num3 - num4;
				if (num5 > 0)
				{
					hub.GiveBack(num, num5);
				}
				matFlashUntil = Time.realtimeSinceStartup + 0.35f;
				ItemProto itemProto = LDB.items.Select(num);
				string text = ((itemProto != null) ? itemProto.name : num.ToString());
				Plugin.Log.LogInfo($"收产物：{text} ×{num3}（背包 +{num4}，退回总线 {num5}）");
				if (num4 > 0)
				{
					UIItemup.Up(num, num4);
				}
				if (num5 > 0)
				{
					UIRealtimeTip.Popup($"背包已满：{text} ×{num5} 留在枢纽总线");
				}
			}
			catch (Exception ex2)
			{
				Plugin.Log.LogWarning("收产物异常：" + ex2.Message);
			}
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
				if (realtimeSinceStartup - clearBtnLast[slotIndex] < 0.35f)
				{
					return;
				}
				clearBtnLast[slotIndex] = realtimeSinceStartup;
				if (hub.GetSlotRecipe(slotIndex) != 0)
				{
					hub.SetSlotRecipe(slotIndex, 0);
					if (selectedSlot == slotIndex)
					{
						selectedSlot = -1;
					}
					if (detailSlot == slotIndex)
					{
						ToggleDetail(-1);
					}
					Plugin.Log.LogInfo("UI X：已清空槽位 " + slotIndex + " 的配方（needs/requires 将立即重映射，槽内缓存已退还玩家）。");
					UpdateUI();
				}
			}
			catch (Exception ex)
			{
				Plugin.Log.LogWarning("清空槽位异常：" + ex.Message);
			}
		}

		private void ToggleDetail(int slotIndex)
		{
			if (slotIndex < 0 || slotIndex >= 8)
			{
				detailSlot = -1;
				if (detailPanel != null)
				{
					detailPanel.gameObject.SetActive(value: false);
				}
			}
			else if (detailSlot == slotIndex)
			{
				detailSlot = -1;
				if (detailPanel != null)
				{
					detailPanel.gameObject.SetActive(value: false);
				}
			}
			else
			{
				detailSlot = slotIndex;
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
				// AssemblerComponent 是 struct！必须直接对数组元素赋值，先取局部变量再改只改到副本（这正是上一版 NRE 的原因）。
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
					assemblerWindow.windowTrans.anchoredPosition = vanillaWinOriginalPos + new Vector2(0f, 140f);
				}
				vanillaSlot = slotIndex;
				if (detailSlot >= 0)
				{
					ToggleDetail(-1);
				}
				Plugin.Log.LogInfo($"[mirror] 右键槽位 {slotIndex} → 原版制造台窗口（assemblerPool id={slotPoolId}，临时 entityId={entityId}，recipe={mirrorSavedRecipeId}，active={assemblerWindow.active}）");
			}
			catch (Exception ex)
			{
				Plugin.Log.LogWarning("[mirror] 打开原版制造台窗口失败：" + ex.Message);
				EndSlotMirror();
				ShowDetailFallback(slotIndex);
			}
		}

		private void ShowDetailFallback(int slotIndex)
		{
			bool firstOpen = detailSlot != slotIndex;
			ToggleDetail(slotIndex);
			if (firstOpen)
			{
				UIRealtimeTip.Popup("该配方槽暂无法打开原版窗口：右键看详情，左键改配方");
			}
			Plugin.Log.LogInfo($"[mirror] 槽位 {slotIndex} 退回自绘详情面板");
		}

		/// <summary>枢纽窗关闭时，把只读镜像借用的原版制造台窗口一并关掉（先解绑再隐藏，避免窗口后续 Tick 读到 entityId=0）。</summary>
		/// <summary>把被镜像的原版制造台窗口静默收起（点枢纽接管前要先收尾，否则会重入 OnAssemblerIdChange 撞 NRE）。</summary>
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
				Plugin.Log.LogInfo("[mirror] 枢纽窗关闭 → 一并关掉只读镜像的原版制造台窗口");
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
					// 枢纽槽位是权威状态：还原时以枢纽当前配方为准（镜像期间喂料器可能已经刷新过组件配方，
					// 直接把旧值写回去会让槽位停在"仓库有配方、组件没配方"的错位状态）。
					num7 = hubComponent.GetSlotRecipe(num3);
				}
				if (num > 0 && num < factorySystem.assemblerPool.Length && factorySystem.assemblerPool[num].id == num)
				{
					factorySystem.assemblerPool[num].entityId = 0;
					factorySystem.assemblerPool[num].recipeId = num7;
					factorySystem.assemblerPool[num].recipeType = eRecipeType;
					if (factorySystem.assemblerPool[num].served != null)
					{
						Array.Clear(factorySystem.assemblerPool[num].served, 0, factorySystem.assemblerPool[num].served.Length);
					}
				}
				if (num2 > 0 && planetFactory.entityPool != null && num2 < planetFactory.entityPool.Length && planetFactory.entityPool[num2].assemblerId == num)
				{
					planetFactory.entityPool[num2].assemblerId = 0;
				}
				Plugin.Log.LogInfo($"[mirror] 已还原槽位 {num3}（assemblerPool id={num}，entityId→0，recipe={num7}）");
			}
			catch (Exception ex)
			{
				Plugin.Log.LogWarning("[mirror] 还原只读镜像失败：" + ex.Message);
			}
		}

		private void DebugDumpSlots()
		{
			if (!DebugEnabled)
			{
				return;
			}
			float realtimeSinceStartup = Time.realtimeSinceStartup;
			if (!(realtimeSinceStartup < dbgNext))
			{
				dbgNext = realtimeSinceStartup + 2f;
				if (dbgSb == null)
				{
					dbgSb = new StringBuilder(256);
				}
				dbgSb.Length = 0;
				dbgSb.Append("槽位状态：");
				for (int i = 0; i < 8; i++)
				{
					int num = ((hub != null) ? hub.GetSlotRecipe(i) : 0);
					float num2 = ((slotFrames[i] != null) ? slotFrames[i].color.a : (-1f));
					float num3 = ((slotIcons[i] != null) ? slotIcons[i].color.a : (-1f));
					bool flag = slotIcons[i] != null && slotIcons[i].sprite != null;
					dbgSb.AppendFormat("[{0}]配方={1} 框a={2:0.00} 图a={3:0.00} 有图={4}  ", i, num, num2, num3, flag);
				}
				dbgSb.Append("选中=").Append(selectedSlot);
				dbgSb.Append(" | drive=").Append(Patches.DriveTicks);
				Plugin.Log.LogInfo(dbgSb.ToString());
			}
		}

		private void UpdateUI()
		{
			if (hub == null || factory == null)
			{
				Close();
				return;
			}
			if (GameMain.localPlanet == null || GameMain.localPlanet.factory != factory)
			{
				Close();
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
			int powerConId = factory.entityPool[entityId].powerConId;
			PowerSystem powerSystem = factory.powerSystem;
			if (powerConId > 0 && powerConId < powerSystem.consumerPool.Length)
			{
				PowerConsumerComponent powerConsumerComponent = powerSystem.consumerPool[powerConId];
				PowerNetwork powerNetwork = powerSystem.netPool[powerConsumerComponent.networkId];
				double num = ((powerNetwork != null && powerConsumerComponent.networkId > 0) ? powerNetwork.consumerRatio : 0.0);
				float num2 = (float)powerConsumerComponent.requiredEnergy * 60f;
				powerText.text = $"{FormatWatt((double)num2 * num)} / {FormatWatt(21600000.0)}  ({num * 100.0:0}%)";
			}
			else
			{
				powerText.text = "--";
			}
			int num3 = 0;
			for (int i = 0; i < 8; i++)
			{
				bool flag = hub.TryGetSlot(i, out var slot);
				int num4 = (flag ? slot.recipeId : 0);
				if (num4 != 0)
				{
					num3++;
				}
				if (num4 == 0)
				{
					slotIcons[i].sprite = null;
					slotIcons[i].color = new Color(1f, 1f, 1f, 0f);
					slotProgress[i].fillAmount = 0f;
					slotLabels[i].text = $"槽{i + 1}（空）";
					slotFrames[i].color = new Color(0.1f, 0.22f, 0.2f, 0.95f);
				}
				else
				{
					RecipeProto recipeProto = LDB.recipes.Select(num4);
					slotIcons[i].sprite = recipeProto?.iconSprite;
					slotIcons[i].color = Color.white;
					int num5 = ((slot.recipeExecuteData == null) ? 1 : slot.recipeExecuteData.timeSpend);
					slotProgress[i].fillAmount = ((num5 > 0) ? Mathf.Clamp01((float)slot.time / (float)num5) : 0f);
					string s = ((recipeProto != null) ? recipeProto.name : num4.ToString());
					slotLabels[i].text = $"槽{i + 1} {Truncate(s, 5)}";
					slotFrames[i].color = (slot.replicating ? new Color(HubConst.TintTeal.r * 0.55f, HubConst.TintTeal.g * 0.55f, HubConst.TintTeal.b * 0.55f, 0.95f) : new Color(0.2f, 0.16f, 0.08f, 0.95f));
				}
				int num6 = (flag ? slot.cycleCount : 0);
				float realtimeSinceStartup = Time.realtimeSinceStartup;
				if (num4 != rateLastRecipe[i])
				{
					rateLastRecipe[i] = num4;
					rateStamp[i] = realtimeSinceStartup;
					rateCycle[i] = num6;
					ratePerMin[i] = 0f;
				}
				else if (rateStamp[i] <= 0f)
				{
					rateStamp[i] = realtimeSinceStartup;
					rateCycle[i] = num6;
				}
				else if (realtimeSinceStartup - rateStamp[i] >= 2f)
				{
					ratePerMin[i] = (float)(num6 - rateCycle[i]) * 60f / (realtimeSinceStartup - rateStamp[i]);
					rateStamp[i] = realtimeSinceStartup;
					rateCycle[i] = num6;
				}
				if (num4 != 0 && slotLabels[i] != null)
				{
					slotLabels[i].text = slotLabels[i].text + $" {ratePerMin[i]:0.0}/min";
				}
				if (slotSelect[i] != null)
				{
					slotSelect[i].gameObject.SetActive(i == selectedSlot);
				}
			}
			int num7 = 0;
			try
			{
				num7 = hub.FillRequiredInputs(matItems, 8);
			}
			catch
			{
				num7 = 0;
			}
			int allInputTypeCount = hub.AllInputTypeCount;
			for (int j = 0; j < 8; j++)
			{
				if (matFrames[j] == null || matIcons[j] == null || matCounts[j] == null)
				{
					continue;
				}
				int num8 = ((j < num7) ? matItems[j] : 0);
				bool flag2 = Time.realtimeSinceStartup < matFlashUntil;
				if (num8 <= 0)
				{
					matIcons[j].sprite = null;
					matIcons[j].color = new Color(1f, 1f, 1f, 0f);
					matCounts[j].text = "";
					if (matTags[j] != null)
					{
						matTags[j].text = "";
					}
					matFrames[j].color = new Color(0.1f, 0.2f, 0.19f, 0.9f);
					continue;
				}
				ItemProto itemProto = LDB.items.Select(num8);
				matIcons[j].sprite = itemProto?.iconSprite;
				matIcons[j].color = Color.white;
				matCounts[j].text = "×" + hub.GetHubStock(num8);
				bool flag3 = hub.IsAdvertisedItem(num8);
				if (matTags[j] != null)
				{
					matTags[j].text = (flag3 ? "外" : "内");
					matTags[j].color = (flag3 ? new Color(0.45f, 0.95f, 0.75f) : new Color(0.95f, 0.78f, 0.38f));
				}
				if (flag2)
				{
					matFrames[j].color = new Color(0.32f, 0.55f, 0.3f, 0.95f);
				}
				else if (flag3)
				{
					matFrames[j].color = new Color(0.1f, 0.28f, 0.24f, 0.95f);
				}
				else
				{
					matFrames[j].color = new Color(0.26f, 0.2f, 0.1f, 0.95f);
				}
			}
			int num9 = Mathf.Max(0, allInputTypeCount - num7);
			if (inputHintText != null)
			{
				int num10 = 0;
				int num11 = 0;
				try
				{
					num10 = hub.ExternalInputTypeCount;
					num11 = hub.GetUnadvertisedExternalInputs(uiTempUnadvertised, uiTempUnadvertised.Length);
				}
				catch
				{
					num11 = 0;
				}
				if (num11 > 0)
				{
					StringBuilder stringBuilder = new StringBuilder(220);
					stringBuilder.Append("仓库缺料：");
					for (int k = 0; k < num11; k++)
					{
						if (k > 0)
						{
							stringBuilder.Append(',');
						}
						int id = uiTempUnadvertised[k];
						ItemProto itemProto2 = LDB.items.Select(id);
						stringBuilder.Append((itemProto2 != null) ? itemProto2.name : id.ToString());
					}
					if (num9 > 0)
					{
						stringBuilder.AppendFormat("（另有 {0} 种未显示）", num9);
					}
					inputHintText.text = stringBuilder.ToString();
					inputHintText.color = new Color(1f, 0.58f, 0.32f, 1f);
				}
				else if (allInputTypeCount > 0)
				{
					inputHintText.text = "原料已齐";
					inputHintText.color = new Color(0.62f, 0.75f, 0.72f, 1f);
				}
				else
				{
					inputHintText.text = "";
				}
			}
			int num12 = 0;
			try
			{
				num12 = hub.CollectProducts(prodItems, prodCountVals, 8);
			}
			catch
			{
				num12 = 0;
			}
			bool flag4 = Time.realtimeSinceStartup < matFlashUntil;
			for (int l = 0; l < 8; l++)
			{
				if (!(prodFrames[l] == null) && !(prodIcons[l] == null) && !(prodCounts[l] == null))
				{
					int num13 = ((l < num12) ? prodItems[l] : 0);
					if (num13 <= 0)
					{
						prodIcons[l].sprite = null;
						prodIcons[l].color = new Color(1f, 1f, 1f, 0f);
						prodCounts[l].text = "";
						prodFrames[l].color = new Color(0.1f, 0.2f, 0.19f, 0.9f);
					}
					else
					{
						ItemProto itemProto3 = LDB.items.Select(num13);
						prodIcons[l].sprite = itemProto3?.iconSprite;
						prodIcons[l].color = Color.white;
						prodCounts[l].text = "×" + prodCountVals[l];
						prodFrames[l].color = (flag4 ? new Color(0.32f, 0.55f, 0.3f, 0.95f) : new Color(0.14f, 0.28f, 0.22f, 0.95f));
					}
				}
			}
			if (detailPanel != null)
			{
				if (detailSlot < 0)
				{
					detailPanel.gameObject.SetActive(value: false);
				}
				else if (detailText != null)
				{
					if (hub.TryGetSlot(detailSlot, out var slot2) && slot2.recipeId != 0)
					{
						RecipeProto recipeProto2 = LDB.recipes.Select(slot2.recipeId);
						string text2 = ((recipeProto2 != null) ? recipeProto2.name : slot2.recipeId.ToString());
						int num14 = ((slot2.recipeExecuteData == null) ? 1 : slot2.recipeExecuteData.timeSpend);
						float num15 = ((num14 > 0) ? (Mathf.Clamp01((float)slot2.time / (float)num14) * 100f) : 0f);
						StringBuilder stringBuilder2 = new StringBuilder(512);
						stringBuilder2.AppendFormat("槽位 {0}：{1}\n运行：{2}    进度：{3:0.0}%\n本槽产量：{4:0.0} 个/min\n", detailSlot + 1, text2, slot2.replicating ? "生产中" : "空闲", num15, ratePerMin[detailSlot]);
						if (slot2.recipeExecuteData != null && slot2.served != null && slot2.recipeExecuteData.requires != null)
						{
							stringBuilder2.Append("输入：\n");
							int num16 = Mathf.Min(slot2.recipeExecuteData.requires.Length, slot2.served.Length);
							for (int m = 0; m < num16; m++)
							{
								int num17 = 1;
								if (slot2.recipeExecuteData.requireCounts != null && m < slot2.recipeExecuteData.requireCounts.Length)
								{
									num17 = slot2.recipeExecuteData.requireCounts[m];
								}
								int id2 = slot2.recipeExecuteData.requires[m];
								ItemProto itemProto4 = LDB.items.Select(id2);
								stringBuilder2.AppendFormat("  {0}  {1}/{2}\n", (itemProto4 != null) ? itemProto4.name : id2.ToString(), slot2.served[m], num17);
							}
						}
						if (slot2.recipeExecuteData != null && slot2.produced != null && slot2.recipeExecuteData.products != null)
						{
							stringBuilder2.Append("产物：\n");
							int num18 = Mathf.Min(slot2.recipeExecuteData.products.Length, slot2.produced.Length);
							for (int n = 0; n < num18; n++)
							{
								int id3 = slot2.recipeExecuteData.products[n];
								int num19 = 1;
								if (slot2.recipeExecuteData.productCounts != null && n < slot2.recipeExecuteData.productCounts.Length)
								{
									num19 = slot2.recipeExecuteData.productCounts[n];
								}
								ItemProto itemProto5 = LDB.items.Select(id3);
								stringBuilder2.AppendFormat("  {0}\n    ×{1}/批（槽内 {2}）\n", (itemProto5 != null) ? itemProto5.name : id3.ToString(), num19, slot2.produced[n]);
							}
						}
						detailText.text = stringBuilder2.ToString();
					}
					else
					{
						detailText.text = "该槽位没有配方";
					}
					detailPanel.gameObject.SetActive(value: true);
				}
			}
			string stateInfo = "左键单击槽位选择配方，右键单击槽位可显示原版制造台UI\n左键单击原料或产物槽位可将其收入背包，右上角「仓库」按钮打开原版 60 格仓库";
			stateText.text = stateInfo;
			if (Input.GetKeyDown(KeyCode.Escape))
			{
				Close();
			}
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
