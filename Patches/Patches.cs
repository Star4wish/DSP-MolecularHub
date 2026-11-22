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

	private static float lastFallbackDrive;

	private static int fallbackErrLogged;

	private static bool fastTransferHooked;

	private static int driveTicks;

	private static int needsTicks;

	// P4 崩溃修复：点击接管不在原版事件回调里改 UI，只登记实体，下一帧统一处理
	private static int pendingTakeoverEntity;

	public static double LastDriveMs;

	public static int DriveTicks => driveTicks;

	private static Sprite blankSprite;

	private static UIButton lastButton;

	private static int repairedTransitions;

	private static int signForceSamples;

	[HarmonyPatch(typeof(UIGame), "_OnCreate")]
	[HarmonyPostfix]
	public static void UIGame_OnCreate()
	{
		try
		{
			HubWindow.EnsureCreated();
		}
		catch (Exception ex)
		{
			Plugin.Log.LogError("创建枢纽窗口失败：" + ex);
		}
	}

	[HarmonyPatch(typeof(UIGame), "_OnUpdate")]
	[HarmonyPostfix]
	public static void UIGame_OnUpdate()
	{
		try
		{
			if ((Object)(object)HubWindow.Instance == (Object)null)
			{
				HubWindow.EnsureCreated();
			}
			HubWindow.Tick();
			ProcessPendingTakeover();
			if (HotTune.TickEnabled)
			{
				DriveHubs();
			}
			if (HubLog.DebugOn)
			{
				DiagProbe.Tick();
			}
		}
		catch (Exception ex)
		{
			Plugin.Log.LogError("刷新枢纽窗口失败：" + ex);
		}
	}

		private static void DriveHubs()
	{
		float realtimeSinceStartup = Time.realtimeSinceStartup;
		if (realtimeSinceStartup - lastFallbackDrive < 0.001f)
		{
			return;
		}
		lastFallbackDrive = realtimeSinceStartup;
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
			Plugin.Log.LogDebug($"[DRIVE] 主驱动（UIGame.Update）# {driveTicks}，登记枢纽 {((all == null) ? 0 : all.Count)} 台");
		}
		try
		{
			if (GameMain.localPlanet == null)
			{
				return;
			}
			PlanetFactory factory = GameMain.localPlanet.factory;
			if (factory == null || factory.factorySystem == null)
			{
				return;
			}
			if (all == null || all.Count == 0)
			{
				return;
			}
			for (int i = 0; i < all.Count; i++)
			{
				HubComponent hubComponent = all[i];
				if (hubComponent == null || hubComponent.entityId <= 0)
				{
					continue;
				}
				try
				{
					if (hubComponent.Factory == factory)
					{
						hubComponent.ApplyHubEnergyDeclaration();
						// 0.2.1：把 DSPQualitySystem 的建筑品质折算成槽位速度（QS 自身按 entityId 查品质，
						// 我们的槽位是 entityId=0 的游离组件，QS 必然跳过，所以在这里自己应用）。
						hubComponent.ApplyQualitySpeedBonus();
						hubComponent.TransferToSlots();
					}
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
			HubDebug.Drive();
			HubSelfTest.Tick();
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

	[HarmonyPatch(typeof(UIAssemblerWindow), "_OnClose")]
	[HarmonyPostfix]
	public static void UIAssemblerWindow_OnClose_Postfix()
	{
		try
		{
			HubWindow.EndSlotMirror();
		}
		catch (Exception ex3)
		{
			Plugin.Log.LogWarning("[mirror] 关窗还原失败：" + ex3.Message);
		}
		try
		{
			HubWindow.RestoreVanillaWindowPos();
		}
		catch (Exception ex)
		{
			Plugin.Log.LogWarning("还原原版制造台窗口位置失败：" + ex.Message);
		}
	}

	/// <summary>「仓库」按钮会 shut 掉自绘窗，原版仓库窗关掉后把枢纽窗开回来（见 HubWindow.OnVanillaStorageClosed）。</summary>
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
			if (hubComponent != null && GameMain.mainPlayer != null && ((GameMain.mainPlayer.inhandItemId > 0) ? hubComponent.QuickFill(GameMain.mainPlayer, QuickFillCache) : hubComponent.QuickTakeOut(GameMain.mainPlayer)) > 0)
			{
				VFAudio.Create("transfer-item", (Transform)null, Vector3.zero, true, 3, -1, -1L);
				UIItemup.ForceResetAllGets();
			}
		}
		catch (Exception ex)
		{
			Plugin.Log.LogError("枢纽投料失败：" + ex);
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
					// 先收尾「只读镜像」：镜像期间槽位组件临时绑着枢纽实体，
					// 若此时把自绘窗开起来同时留着原版制造台窗，原版窗口重入会拿 entityId=0 的组件取标题而 NRE。
					try
					{
						HubWindow.EndSlotMirror();
						HubWindow.CloseMirrorVanillaWindowIfAny();
					}
					catch (Exception exMirror)
					{
						Plugin.Log.LogDebug("[takeover] 收尾镜像窗口失败：" + exMirror.Message);
					}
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
		lastButton = __instance;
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
					repairedTransitions++;
				}
			}
		}
		catch
		{
		}
	}

	[HarmonyPatch(typeof(UIButton), "LateUpdate")]
	[HarmonyFinalizer]
	public static Exception UIButton_LateUpdate_Finalizer(Exception __exception)
	{
		if (__exception == null)
		{
			return null;
		}
		try
		{
			UIButton val = lastButton;
			string text = "(未知按钮)";
			if ((Object)(object)val != (Object)null)
			{
				text = ((Object)((Component)val).gameObject).name;
				Transform parent = ((Component)val).transform.parent;
				int num = 0;
				while ((Object)(object)parent != (Object)null && num++ < 8)
				{
					text = ((Object)parent).name + "/" + text;
					parent = parent.parent;
				}
			}
			Plugin.Log.LogError($"UIButton.LateUpdate 抛异常，按钮路径：{text}；已修补的 transitions 累计 {repairedTransitions} 个；错误={__exception.GetType().Name}");
		}
		catch
		{
		}
		return null;
	}

	[HarmonyPatch(typeof(PlanetFactory), "AddEntityDataWithComponents")]
	[HarmonyPostfix]
	public static void PlanetFactory_AddEntityDataWithComponents(PlanetFactory __instance, int __result)
	{
		try
		{
			if (__instance != null && __result > 0 && HubRegistry.IsHubBuilding(__instance, __result))
			{
				HubRegistry.CleanupStaleForNewEntity(__instance, __result);
				if (HubRegistry.EnsureHub(__instance, __result) != null)
				{
					HubCopyPaste.Consume(__instance, __result);
				}
			}
		}
		catch (Exception ex)
		{
			Plugin.Log.LogError("枢纽落地处理失败：" + ex);
		}
	}

	[HarmonyPatch(typeof(PlanetFactory), "RemoveEntityWithComponents")]
	[HarmonyPrefix]
	public static void PlanetFactory_RemoveEntityWithComponents(PlanetFactory __instance, int __0)
	{
		try
		{
			HubRegistry.RemoveEntity(__instance, __0);
		}
		catch (Exception ex)
		{
			Plugin.Log.LogError("枢纽移除处理失败：" + ex);
		}
	}

	[HarmonyPatch(typeof(PlanetFactory), "Import")]
	[HarmonyPostfix]
	public static void PlanetFactory_Import(PlanetFactory __instance)
	{
		ReinitHubs(__instance);
	}

	private static void ReinitHubs(PlanetFactory factory)
	{
		try
		{
			if (factory == null || factory.factorySystem == null)
			{
				return;
			}
			HubRegistry.CleanupDanglingComponents(factory);
			int num = 0;
			for (int i = 1; i < factory.entityCursor; i++)
			{
				if (factory.entityPool[i].id > 0 && HubRegistry.EnsureHub(factory, i) != null)
				{
					num++;
				}
			}
			if (num > 0)
			{
				Plugin.Log.LogDebug($"场景中有 {num} 台分子装配枢纽。");
			}
			HubCopyPaste.ClearPending(factory);
			HubRegistry.ApplySaved(factory);
			HubRegistry.CleanupOrphanAssemblers(factory);
			InserterNeeds.RebindAll(factory);
		}
		catch (Exception ex)
		{
			Plugin.Log.LogError("枢纽初始化失败：" + ex);
		}
	}

	[HarmonyPatch(typeof(GameSave), "SaveCurrentGame")]
	[HarmonyPostfix]
	public static void GameSave_SaveCurrentGame(string saveName)
	{
		try
		{
			if (GameMain.localPlanet != null && GameMain.localPlanet.factory != null)
			{
				string saveFilePath = HubSaveStore.SaveFilePath(saveName);
				HubRegistry.Save(GameMain.localPlanet.factory, saveFilePath);
			}
		}
		catch (Exception ex)
		{
			Plugin.Log.LogError("枢纽配置保存失败：" + ex);
		}
	}

	[HarmonyPatch(typeof(GameSave), "LoadCurrentGame")]
	[HarmonyPrefix]
	public static void GameSave_LoadCurrentGame_Prefix(string saveName)
	{
		try
		{
			HubSaveStore.BeginLoad(saveName);
		}
		catch (Exception ex)
		{
			Plugin.Log.LogWarning("读取存档附加数据失败：" + ex.Message);
		}
	}

	[HarmonyPatch(typeof(GameSave), "LoadCurrentGame")]
	[HarmonyPostfix]
	public static void GameSave_LoadCurrentGame_Postfix()
	{
		try
		{
			HubSaveStore.EndLoad();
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
}
