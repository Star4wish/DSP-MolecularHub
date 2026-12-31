using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;
using Image = UnityEngine.UI.Image;

namespace DSPMolecularHub;

[HarmonyPatch]
internal static class Patches
{
	private static readonly List<int> QuickFillCache = new List<int>(32);

	private static int fallbackErrLogged;

	private static bool fastTransferHooked;

	private static int driveTicks;

	private static int needsTicks;

	// P4 崩溃修复：点击接管不在原版事件回调里改 UI，只登记实体，下一帧统一处理
	private static int pendingTakeoverEntity;

	public static double LastDriveMs;

	public static int DriveTicks => driveTicks;

	private static Sprite blankSprite;

	private static int signForceSamples;

	[HarmonyPatch(typeof(UIGame), "_OnUpdate")]
	[HarmonyPostfix]
	public static void UIGame_OnUpdate()
	{
		try
		{
			HubWindow.Tick();
			ProcessPendingTakeover();
			// H-C1：驱动已移到 GameLogic.FactoryStorageGameTick（主线程逻辑帧汇合点），
			// 不再在 UI 帧驱动，也不受本地星球/窗口开关影响。
#if DEBUG
			if (HubLog.DebugOn)
			{
				DiagProbe.Tick();
			}
#endif
		}
		catch (Exception ex)
		{
			Plugin.Log.LogError("刷新枢纽窗口失败：" + ex);
		}
	}

		private static void DriveHubs()
	{
		if (GameMain.isPaused || GameMain.data == null)
		{
			return;
		}
		// 菜单演示/主菜单不进入逻辑帧生产（§0 红线：演示存档状态不得被驱动/污染）。
		if (DSPGame.IsMenuDemo)
		{
			return;
		}
		if (!HotTune.TickEnabled)
		{
			// 总开关只冻结生产驱动；调试快照/自检仍按逻辑帧推进（Release 下两者都不编译）。
#if DEBUG
			HubDebug.Drive();
			HubSelfTest.Tick();
#endif
			return;
		}
		driveTicks++;
		needsTicks++;
		if (needsTicks % 60 == 0)
		{
			InserterNeeds.RefreshAll();
		}
		List<HubComponent> all = HubRegistry.All;
		System.Diagnostics.Stopwatch stopwatch = System.Diagnostics.Stopwatch.StartNew();
		if (driveTicks <= 3 || (HotTune.Debug && driveTicks % 600 == 1))
		{
			Plugin.Log.LogDebug($"[DRIVE] 主驱动（FactoryStorageGameTick）# {driveTicks}，登记枢纽 {((all == null) ? 0 : all.Count)} 台");
		}
		try
		{
			if (all == null || all.Count == 0)
			{
				return;
			}
			// H-C1：遍历全星系所有登记枢纽（不止本地星球），按各自 Factory 驱动；
			// 已经死亡/工厂已卸载的条目静默剔除，避免远星/存档切换后残留空转。
			for (int i = all.Count - 1; i >= 0; i--)
			{
				HubComponent hubComponent = all[i];
				if (hubComponent == null)
				{
					continue;
				}
				PlanetFactory factory = hubComponent.Factory;
				if (hubComponent.entityId <= 0 || factory == null || factory.factorySystem == null)
				{
					continue;
				}
				if (!hubComponent.IsAlive())
				{
					HubRegistry.DropQuiet(hubComponent);
					continue;
				}
				try
				{
					hubComponent.ApplyHubEnergyDeclaration();
					// 0.2.1：把 DSPQualitySystem 的建筑品质折算成槽位速度（QS 自身按 entityId 查品质，
					// 我们的槽位是 entityId=0 的游离组件，QS 必然跳过，所以在这里自己应用）。
					hubComponent.ApplyQualitySpeedBonus();
					hubComponent.TransferToSlots();
				}
				catch (Exception ex)
				{
					fallbackErrLogged++;
					if (fallbackErrLogged <= 3)
					{
						Plugin.Log.LogError($"枢纽 tick 驱动失败（实体 {hubComponent.entityId}）：{ex.Message}\n{ex.StackTrace}");
					}
				}
			}
		}
		catch (Exception ex2)
		{
			fallbackErrLogged++;
			if (fallbackErrLogged <= 3)
			{
				Plugin.Log.LogError("枢纽主驱动外层异常：" + ex2?.ToString() + "\n" + ex2.StackTrace);
			}
		}
		finally
		{
			LastDriveMs = stopwatch.Elapsed.TotalMilliseconds;
#if DEBUG
			HubDebug.Drive();
			HubSelfTest.Tick();
#endif
		}
	}

	/// <summary>H-C1：主线程逻辑帧汇合点。GameLogic.FactoryStorageGameTick 在非并行主线程上
	/// 遍历所有工厂，正好作为全星系枢纽驱动入口；暂停/菜单演示时 GameLogic 不推进。</summary>
	[HarmonyPatch(typeof(GameLogic), "FactoryStorageGameTick")]
	[HarmonyPostfix]
	public static void GameLogic_FactoryStorageGameTick_Postfix()
	{
		try
		{
			DriveHubs();
		}
		catch (Exception ex)
		{
			fallbackErrLogged++;
			if (fallbackErrLogged <= 3)
			{
				Plugin.Log.LogError("枢纽逻辑帧驱动异常：" + ex);
			}
		}
	}

	/// <summary>H-H3：玩家拆除枢纽时由原版 TakeBackItemsInEntity 触发退款；此时才把仓库与 8 槽缓存
	/// （连同点数）一次性退给玩家，然后跳过原版仓储退款，避免双重发放与游离槽丢失。
	/// 黑雾摧毁/卸载等非玩家路径不再退背包（OnRemoved 只回收槽池）。</summary>
	[HarmonyPatch(typeof(PlanetFactory), "TakeBackItemsInEntity")]
	[HarmonyPrefix]
	public static bool PlanetFactory_TakeBackItemsInEntity_Prefix(PlanetFactory __instance, Player player, int entityId)
	{
		try
		{
			if (__instance == null || player == null || entityId <= 0 || __instance.entityPool == null || entityId >= __instance.entityPool.Length)
			{
				return true;
			}
			HubComponent hub = HubRegistry.FindByEntity(__instance, entityId);
			if (hub == null)
			{
				return true;
			}
			hub.RefundAllToPlayerForRemoval(player);
			return false;
		}
		catch (Exception ex)
		{
			Plugin.Log.LogWarning("[P1] 拆除枢纽退款失败：" + ex.Message);
			// 退款失败时交回原版路径（至少原版仓储格子还能退，槽位由 OnRemoved 回收）。
			return true;
		}
	}

	[HarmonyPatch(typeof(UIGame), "ShutAllFunctionWindow")]
	[HarmonyPostfix]
	public static void UIGame_ShutAllFunctionWindow()
	{
		if (HubWindow.ShouldKeepOpenWithStorage)
		{
			// 用户要求：仓库界面开着时枢纽窗口一直保留，不跟着原版关功能窗一起关。
			return;
		}
		HubWindow.CloseCurrent();
	}

	[HarmonyPatch(typeof(UIGame), "ShutInventoryConflictsWindows")]
	[HarmonyPostfix]
	public static void UIGame_ShutInventoryConflictsWindows()
	{
		if (HubWindow.ShouldKeepOpenWithStorage)
		{
			return;
		}
		HubWindow.CloseCurrent();
	}

	[HarmonyPatch(typeof(UIRoot), "CloseGameUI")]
	[HarmonyPostfix]
	public static void UIRoot_CloseGameUI()
	{
		HubWindow.CloseCurrent();
		HubRegistry.ClearAll();
	}

	/// <summary>「仓库」按钮打开原版仓库窗期间由枢纽窗常驻；原版仓库窗关闭时清理常驻标记。</summary>
	[HarmonyPatch(typeof(UIStorageWindow), "_OnClose")]
	[HarmonyPostfix]
	public static void UIStorageWindow_OnClose_Postfix()
	{
		try
		{
			HubWindow.OnVanillaStorageClosed();
		}
		catch (Exception ex)
		{
			Plugin.Log.LogWarning("[ui] 仓库窗关闭回调失败：" + ex.Message);
		}
	}

	[HarmonyPatch(typeof(PlayerAction_Inspect), "SetInspectee")]
	[HarmonyPostfix]
	public static void Inspect_SetInspectee(EObjectType objType, int objId)
	{
		//IL_0000: Unknown result type (might be due to invalid IL or missing references)
		try
		{
			if ((int)objType != 0 || objId <= 0)
			{
				return;
			}
			PlanetFactory val = ((GameMain.mainPlayer != null) ? GameMain.mainPlayer.factory : null);
			if (val != null && objId < val.entityPool.Length)
			{
				if (HubRegistry.IsHubEntity(val, objId))
				{
					TryTakeoverHubWindow(EObjectType.None, objId);
				}
				else
				{
					HubWindow.CloseCurrent();
				}
			}
		}
		catch (Exception ex)
		{
			Plugin.Log.LogError("打开枢纽窗口失败：" + ex);
		}
	}

	public static void HookFastTransfer(bool attach)
	{
		try
		{
			if (GameMain.mainPlayer == null || (Object)(object)GameMain.mainPlayer.controller == (Object)null)
			{
				return;
			}
			PlayerAction_Inspect actionInspect = GameMain.mainPlayer.controller.actionInspect;
			if (actionInspect == null)
			{
				return;
			}
			actionInspect.onFastFillIn -= OnFastFillIn;
			actionInspect.onFastTakeOut -= OnFastTakeOut;
			if (attach)
			{
				actionInspect.onFastFillIn += OnFastFillIn;
				actionInspect.onFastTakeOut += OnFastTakeOut;
				if (!fastTransferHooked)
				{
					fastTransferHooked = true;
					Plugin.Log.LogDebug("已挂上枢纽手动投料/取料事件。");
				}
			}
			else
			{
				fastTransferHooked = false;
			}
		}
		catch (Exception ex)
		{
			Plugin.Log.LogWarning("挂载手动投料事件失败：" + ex.Message);
		}
	}

	private static void OnFastFillIn()
	{
		//IL_0043: Unknown result type (might be due to invalid IL or missing references)
		try
		{
			HubComponent hubComponent = HoveredHub();
			if (hubComponent != null && GameMain.mainPlayer != null)
			{
				bool filled = false;
				if (GameMain.mainPlayer.inhandItemId > 0)
				{
					// H-C6：QuickFillCache 以前从未填充 → 快速投料恒 0。这里按背包现况重建物品种类表再投。
					FillQuickFillCache(GameMain.mainPlayer);
					filled = hubComponent.QuickFill(GameMain.mainPlayer, QuickFillCache) > 0;
				}
				else
				{
					filled = hubComponent.QuickTakeOut(GameMain.mainPlayer) > 0;
				}
				if (filled)
				{
					VFAudio.Create("transfer-item", (Transform)null, Vector3.zero, true, 3, -1, -1L);
					UIItemup.ForceResetAllGets();
				}
			}
		}
		catch (Exception ex)
		{
			Plugin.Log.LogError("枢纽投料失败：" + ex);
		}
	}

	/// <summary>H-C6：把玩家背包里现有的物品种类（去重）填进 QuickFillCache。</summary>
	private static void FillQuickFillCache(Player player)
	{
		QuickFillCache.Clear();
		if (player == null || player.package == null || player.package.grids == null)
		{
			return;
		}
		int size = Mathf.Min(player.package.size, player.package.grids.Length);
		for (int i = 0; i < size; i++)
		{
			int itemId = player.package.grids[i].itemId;
			if (itemId > 0 && player.package.grids[i].count > 0 && !QuickFillCache.Contains(itemId))
			{
				QuickFillCache.Add(itemId);
			}
		}
	}

	private static void OnFastTakeOut()
	{
		//IL_001d: Unknown result type (might be due to invalid IL or missing references)
		try
		{
			HubComponent hubComponent = HoveredHub();
			if (hubComponent != null && hubComponent.QuickTakeOut(GameMain.mainPlayer) > 0)
			{
				VFAudio.Create("transfer-item", (Transform)null, Vector3.zero, true, 3, -1, -1L);
				UIItemup.ForceResetAllGets();
			}
		}
		catch (Exception ex)
		{
			Plugin.Log.LogError("枢纽取料失败：" + ex);
		}
	}

	private static HubComponent HoveredHub()
	{
		if (GameMain.mainPlayer == null || GameMain.localPlanet == null)
		{
			return null;
		}
		PlanetFactory factory = GameMain.localPlanet.factory;
		if (factory == null)
		{
			return null;
		}
		PlayerAction_Inspect val = (((Object)(object)GameMain.mainPlayer.controller != (Object)null) ? GameMain.mainPlayer.controller.actionInspect : null);
		if (val == null)
		{
			return null;
		}
		int num = ((val.hoveringEntityId > 0) ? val.hoveringEntityId : val.inspectId);
		if (num <= 0 || num >= factory.entityPool.Length)
		{
			return null;
		}
		return HubRegistry.FindByEntity(factory, num);
	}

	[HarmonyPatch(typeof(UIGame), "OnPlayerInspecteeChange")]
	[HarmonyPostfix]
	public static void UIGame_OnPlayerInspecteeChange_Postfix(EObjectType objType, int objId)
	{
		TryTakeoverHubWindow(objType, objId);
	}

	/// <summary>P4：点枢纽只开自绘窗口 —— 关掉原版仓库窗口/制造台窗口，再打开 HubWindow。</summary>
	internal static bool TryTakeoverHubWindow(EObjectType objType, int objId)
	{
		try
		{
			if ((int)objType != 0 || objId <= 0)
			{
				return false;
			}
			PlanetFactory planetFactory = ((GameMain.mainPlayer != null) ? GameMain.mainPlayer.factory : ((GameMain.localPlanet != null) ? GameMain.localPlanet.factory : null));
			if (planetFactory == null || planetFactory.entityPool == null || objId >= planetFactory.entityPool.Length || planetFactory.entityPool[objId].id <= 0)
			{
				return false;
			}
			if (!HubRegistry.IsHubEntity(planetFactory, objId))
			{
				return false;
			}
			// 崩溃修复：不在原版事件回调里关窗/开窗（历史上在此重入直接 0xc0000005 崩溃），
			// 只登记意图，由下一帧 UIGame._OnUpdate 的 ProcessPendingTakeover() 统一处理。
			pendingTakeoverEntity = objId;
			return true;
		}
		catch (Exception ex)
		{
			Plugin.Log.LogError("接管枢纽窗口失败：" + ex);
			return false;
		}
	}

	/// <summary>P4：下一帧统一执行接管 —— 先关原版仓库窗，再开自绘窗口，避免在原版事件回调里改 UI 造成原生崩溃。</summary>
	private static void ProcessPendingTakeover()
	{
		int num = pendingTakeoverEntity;
		if (num <= 0)
		{
			return;
		}
		pendingTakeoverEntity = 0;
		try
		{
			if (GameMain.localPlanet == null || GameMain.localPlanet.factory == null)
			{
				return;
			}
			PlanetFactory factory = GameMain.localPlanet.factory;
			if (!HubRegistry.IsHubEntity(factory, num))
			{
				return;
			}
			if (!((Object)(object)UIRoot.instance == (Object)null) && !((Object)(object)UIRoot.instance.uiGame == (Object)null))
			{
				try
				{
					HubWindow.CancelReopenAfterStorage();
					UIRoot.instance.uiGame.ShutStorageWindow();
				}
				catch (Exception ex)
				{
					Plugin.Log.LogDebug("[takeover] 关闭原版仓库窗口失败：" + ex.Message);
				}
			}
			HubWindow.OpenFor(num);
			Plugin.Log.LogDebug($"[takeover] 已接管枢纽窗口：entity={num}");
		}
		catch (Exception ex2)
		{
			Plugin.Log.LogError("接管枢纽窗口失败：" + ex2);
		}
	}
	private static void CloseVanillaAssemblerWindow()
	{
		try
		{
			if (!((Object)(object)UIRoot.instance == (Object)null) && !((Object)(object)UIRoot.instance.uiGame == (Object)null))
			{
				UIAssemblerWindow assemblerWindow = UIRoot.instance.uiGame.assemblerWindow;
				if (!((Object)(object)assemblerWindow == (Object)null) && ((Component)assemblerWindow).gameObject.activeSelf && !((Object)(object)HubWindow.Instance == (Object)null) && HubWindow.Instance.IsOpen)
				{
					((Component)assemblerWindow).gameObject.SetActive(false);
				}
			}
		}
		catch (Exception ex)
		{
			Plugin.Log.LogWarning("关闭原版制造台窗口失败：" + ex.Message);
		}
	}

	[HarmonyPatch(typeof(UIBuildMenu), "_OnCreate")]
	[HarmonyPostfix]
	public static void UIBuildMenu_OnCreate_Postfix(UIBuildMenu __instance)
	{
		//IL_00da: Unknown result type (might be due to invalid IL or missing references)
		//IL_00e0: Expected Obj, but got Unknown
		try
		{
			if ((Object)(object)__instance == (Object)null)
			{
				return;
			}
			Sprite blank = BlankSprite();
			int num = FillImages(__instance.childBgs, blank, ((Component)__instance).transform, "blank-bg");
			int num2 = FillImages(__instance.childIcons, blank, ((Component)__instance).transform, "blank-icon");
			int num3 = 0;
			if (__instance.childNumTexts != null)
			{
				for (int i = 0; i < __instance.childNumTexts.Length; i++)
				{
					if ((Object)(object)__instance.childNumTexts[i] == (Object)null)
					{
						num3++;
					}
				}
			}
			int num4 = 0;
			if (__instance.childButtons != null)
			{
				for (int j = 0; j < __instance.childButtons.Length; j++)
				{
					UIButton val = __instance.childButtons[j];
					if ((Object)(object)val == (Object)null)
					{
						continue;
					}
					if (val.transitions == null)
					{
						val.transitions = new UIButton.Transition[0];
						num4++;
						continue;
					}
					for (int k = 0; k < val.transitions.Length; k++)
					{
						if (val.transitions[k] == null)
						{
							val.transitions[k] = new UIButton.Transition();
							num4++;
						}
					}
				}
			}
			if (num + num2 + num3 + num4 > 0)
			{
				Plugin.Log.LogDebug($"已修补建造菜单数组空元素：childBgs {num}、childIcons {num2}、childNumTexts {num3}、transitions {num4}");
			}
		}
		catch (Exception ex)
		{
			Plugin.Log.LogWarning("修补建造菜单数组失败（不影响其它功能）：" + ex.Message);
		}
	}

	private static int FillImages(Image[] arr, Sprite blank, Transform parent, string name)
	{
		//IL_0021: Unknown result type (might be due to invalid IL or missing references)
		//IL_0026: Unknown result type (might be due to invalid IL or missing references)
		//IL_0055: Unknown result type (might be due to invalid IL or missing references)
		if (arr == null)
		{
			return 0;
		}
		int num = 0;
		for (int i = 0; i < arr.Length; i++)
		{
			if (!((Object)(object)arr[i] != (Object)null))
			{
				GameObject val = new GameObject("molecularhub-" + name);
				val.transform.SetParent(parent, false);
				Image val2 = val.AddComponent<Image>();
				val2.sprite = blank;
				((Graphic)val2).color = new Color(1f, 1f, 1f, 0f);
				((Graphic)val2).raycastTarget = false;
				arr[i] = val2;
				num++;
			}
		}
		return num;
	}

	private static Sprite BlankSprite()
	{
		//IL_0017: Unknown result type (might be due to invalid IL or missing references)
		//IL_001c: Unknown result type (might be due to invalid IL or missing references)
		//IL_0033: Unknown result type (might be due to invalid IL or missing references)
		//IL_003d: Unknown result type (might be due to invalid IL or missing references)
		//IL_0043: Unknown result type (might be due to invalid IL or missing references)
		//IL_005f: Unknown result type (might be due to invalid IL or missing references)
		//IL_006e: Unknown result type (might be due to invalid IL or missing references)
		//IL_0078: Expected Obj, but got Unknown
		if ((Object)(object)blankSprite != (Object)null)
		{
			return blankSprite;
		}
		Texture2D val = new Texture2D(1, 1, (TextureFormat)4, false);
		val.SetPixel(0, 0, new Color(0f, 0f, 0f, 0f));
		val.Apply();
		((Object)val).hideFlags = (HideFlags)61;
		blankSprite = Sprite.Create(val, new Rect(0f, 0f, 1f, 1f), new Vector2(0.5f, 0.5f));
		((Object)blankSprite).hideFlags = (HideFlags)61;
		return blankSprite;
	}

	[HarmonyPatch(typeof(UIButton), "LateUpdate")]
	[HarmonyPrefix]
	public static void UIButton_LateUpdate_Prefix(UIButton __instance)
	{
		//IL_003c: Unknown result type (might be due to invalid IL or missing references)
		//IL_0042: Expected Obj, but got Unknown
		try
		{
			if ((Object)(object)__instance == (Object)null)
			{
				return;
			}
			if (__instance.transitions == null)
			{
				__instance.transitions = new UIButton.Transition[0];
				return;
			}
			for (int i = 0; i < __instance.transitions.Length; i++)
			{
				if (__instance.transitions[i] == null)
				{
					__instance.transitions[i] = new UIButton.Transition();
				}
			}
		}
		catch
		{
		}
	}

	public static void ForceHubSignStable()
	{
		ForceHubSignStableCore(renderPhase: false);
	}

	public static void ForceHubSignStableRender()
	{
		ForceHubSignStableCore(renderPhase: true);
	}

	private static void ForceHubSignStableCore(bool renderPhase)
	{
		try
		{
			List<HubComponent> all = HubRegistry.All;
			if (all == null)
			{
				return;
			}
			for (int i = 0; i < all.Count; i++)
			{
				HubComponent hubComponent = all[i];
				if (hubComponent == null)
				{
					continue;
				}
				if (!hubComponent.IsAlive())
				{
					HubRegistry.DropQuiet(hubComponent);
					continue;
				}
				PlanetFactory factory = hubComponent.Factory;
				if (factory == null || factory.entitySignPool == null)
				{
					continue;
				}
				int entityId = hubComponent.entityId;
				if (entityId <= 0 || entityId >= factory.entitySignPool.Length)
				{
					continue;
				}
				if (renderPhase && (HotTune.AnimFix || HotTune.PowerFix))
				{
					hubComponent.NormalizeVisuals();
				}
				uint signType = factory.entitySignPool[entityId].signType;
				if (signType != 0)
				{
					if (HubLog.DebugOn && signForceSamples < 20)
					{
						signForceSamples++;
						Plugin.Log.LogDebug($"[sign] 实体={entityId} 渲染前 signType={signType} frame={Time.frameCount} → 压制为 0");
					}
					factory.entitySignPool[entityId].signType = 0u;
				}
			}
		}
		catch (Exception ex)
		{
			if (signForceSamples < 20)
			{
				signForceSamples++;
				Plugin.Log.LogWarning("[sign] 渲染前压制失败：" + ex.Message);
			}
		}
	}

	[HarmonyPatch(typeof(EntitySignRenderer), "Draw")]
	[HarmonyPrefix]
	public static void EntitySignRenderer_Draw_Prefix()
	{
		ForceHubSignStableRender();
	}

	[HarmonyPatch(typeof(FactoryModel), "DrawInstancedBatches")]
	[HarmonyPrefix]
	public static void FactoryModel_DrawInstancedBatches_Prefix()
	{
		try
		{
			ForceHubSignStableRender();
		}
		catch (Exception ex)
		{
			Plugin.Log.LogWarning("[sign] buffer 前压制失败：" + ex.Message);
		}
	}

	/// <summary>
	/// 0.2.0 实机回归 ③：脱离实体的槽位被原版制造台窗重入时，原版 OnAssemblerIdChange 里
	/// LDB.items.Select(factory.entityPool[assembler.entityId].protoId).name 会空引用（IL_00C0）。
	/// 这里在绑定无效时直接关窗并跳过原方法，从根上避免崩溃。
	/// </summary>
	[HarmonyPatch(typeof(UIAssemblerWindow), "OnAssemblerIdChange")]
	[HarmonyPrefix]
	public static bool UIAssemblerWindow_OnAssemblerIdChange_Prefix(UIAssemblerWindow __instance)
	{
		try
		{
			if (__instance == null || __instance.assemblerId <= 0)
			{
				return true;
			}
			PlanetFactory planetFactory = ((GameMain.localPlanet != null) ? GameMain.localPlanet.factory : null);
			if (planetFactory == null || planetFactory.factorySystem == null)
			{
				return true;
			}
			AssemblerComponent[] assemblerPool = planetFactory.factorySystem.assemblerPool;
			int num = __instance.assemblerId;
			if (num >= assemblerPool.Length)
			{
				return true;
			}
			int entityId = assemblerPool[num].entityId;
			EntityData[] entityPool = planetFactory.entityPool;
			bool flag = assemblerPool[num].id == num && entityId > 0 && entityId < entityPool.Length && entityPool[entityId].protoId > 0;
			if (!flag)
			{
				Plugin.Log.LogDebug("[mirror] 拦截制造台窗重入：assemblerPool id=" + num + " entityId=" + entityId + "（无实体，跳过原版 OnAssemblerIdChange）");
				__instance.assemblerId = 0;
				if (__instance.gameObject != null)
				{
					__instance.gameObject.SetActive(value: false);
				}
				return false;
			}
		}
		catch (Exception ex2)
		{
			Plugin.Log.LogWarning("[ui] 制造台窗重入守护失败：" + ex2.Message);
		}
		return true;
	}

	[HarmonyPatch(typeof(TechProto), nameof(TechProto.Preload))]
	[HarmonyPostfix]
	[HarmonyPriority(Priority.Last)]
	public static void TechProto_Preload_Postfix(TechProto __instance)
	{
		try
		{
			Plugin.EnforceMechanicalDawnTech1993(__instance);
		}
		catch (Exception ex)
		{
			Plugin.Log.LogWarning("[mechdawn] 科技 1993 联动覆写失败：" + ex.Message);
		}
	}
}
