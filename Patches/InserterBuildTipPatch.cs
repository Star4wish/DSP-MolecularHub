using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;

namespace DSPMolecularHub
{
	internal static class InserterBuildTipPatch
	{
		private static bool installed;

		private static int lastTipEntity;

		private static AccessTools.FieldRef<UIInserterBuildTip, List<int>> filterItemsRef;

		private static AccessTools.FieldRef<UIInserterBuildTip, List<Image>> iconImagesRef;

		public static void Install()
		{
			if (installed)
			{
				return;
			}
			installed = true;
			try
			{
				MethodInfo methodInfo = AccessTools.Method(typeof(UIInserterBuildTip), "SetOutputEntity");
				if (methodInfo == null)
				{
					Plugin.Log.LogWarning("[insertertip] UIInserterBuildTip.SetOutputEntity 不存在，快速筛选 UI 不启用");
					return;
				}
				MethodInfo methodInfo2 = AccessTools.Method(typeof(InserterBuildTipPatch), "Postfix_SetOutputEntity");
				if (methodInfo2 == null)
				{
					Plugin.Log.LogWarning("[insertertip] postfix 方法缺失，快速筛选 UI 不启用");
					return;
				}
				filterItemsRef = AccessTools.FieldRefAccess<UIInserterBuildTip, List<int>>("filterItems");
				iconImagesRef = AccessTools.FieldRefAccess<UIInserterBuildTip, List<Image>>("iconImages");
				if (filterItemsRef == null || iconImagesRef == null)
				{
					Plugin.Log.LogWarning("[insertertip] 反射字段失败，快速筛选 UI 不启用");
					return;
				}
				new Harmony("org.xcm.dsp.molecularhub.insertertip").Patch(methodInfo, null, new HarmonyMethod(methodInfo2));
				Plugin.Log.LogDebug("[insertertip] 已安装分拣器快速筛选 UI 补丁");
			}
			catch (Exception ex)
			{
				Plugin.Log.LogWarning("[insertertip] 安装失败（快速筛选 UI 关闭）：" + ex.Message);
			}
		}

		private static void Postfix_SetOutputEntity(UIInserterBuildTip __instance, int entityId)
		{
			try
			{
				if (__instance == null || entityId <= 0)
				{
					return;
				}
				PlanetFactory planetFactory = ((GameMain.mainPlayer != null) ? GameMain.mainPlayer.factory : null);
				if (planetFactory == null || planetFactory.factorySystem == null || planetFactory.entityPool == null || entityId >= planetFactory.entityPool.Length)
				{
					return;
				}
				HubComponent hubComponent = HubRegistry.FindByEntity(planetFactory, entityId);
				if (hubComponent == null)
				{
					return;
				}
				List<int> list = filterItemsRef(__instance);
				if (list == null)
				{
					return;
				}
				int interfacePoolId = hubComponent.InterfacePoolId;
				FactorySystem factorySystem = planetFactory.factorySystem;
				if (interfacePoolId <= 0 || interfacePoolId >= factorySystem.assemblerPool.Length || factorySystem.assemblerPool[interfacePoolId].id != interfacePoolId)
				{
					return;
				}
				RecipeExecuteData recipeExecuteData = factorySystem.assemblerPool[interfacePoolId].recipeExecuteData;
				if (recipeExecuteData == null || recipeExecuteData.products == null)
				{
					return;
				}
				List<int> list2 = new List<int>(recipeExecuteData.products.Length + 1);
				list2.Add(0);
				for (int i = 0; i < recipeExecuteData.products.Length; i++)
				{
					int num = recipeExecuteData.products[i];
					if (num > 0 && !list2.Contains(num))
					{
						list2.Add(num);
					}
				}
				if (lastTipEntity != entityId || !SameList(list, list2))
				{
					lastTipEntity = entityId;
					list.Clear();
					list.AddRange(list2);
					if (list.Count < 3)
					{
						__instance.filterGroup.SetActive(value: false);
					}
					else
					{
						RenderIcons(__instance, list);
					}
				}
			}
			catch (Exception ex)
			{
				Plugin.Log.LogDebug("[insertertip] 刷新筛选 UI 失败：" + ex.Message);
			}
		}

		private static bool SameList(List<int> a, List<int> b)
		{
			if (a.Count != b.Count)
			{
				return false;
			}
			for (int i = 0; i < a.Count; i++)
			{
				if (a[i] != b[i])
				{
					return false;
				}
			}
			return true;
		}

		private static void RenderIcons(UIInserterBuildTip inst, List<int> filters)
		{
			List<Image> list = iconImagesRef(inst);
			if (list == null)
			{
				list = new List<Image>();
				iconImagesRef(inst) = list;
			}
			int num = 0;
			if (inst.selectedIndex >= 0 && inst.selectedIndex < filters.Count)
			{
				num = inst.selectedIndex;
			}
			int num2 = inst.selectedFilter;
			if (num2 == 0)
			{
				num2 = inst.tryFindFilter;
			}
			if (num2 != 0)
			{
				int num3 = filters.IndexOf(num2);
				if (num3 >= 0)
				{
					num = num3;
				}
			}
			for (int i = 0; i < filters.Count; i++)
			{
				ItemProto itemProto = LDB.items.Select(filters[i]);
				Sprite sprite = itemProto?.iconSprite;
				Image image;
				if (i < list.Count)
				{
					image = list[i];
				}
				else
				{
					image = UnityEngine.Object.Instantiate(inst.iconImageProto, inst.iconImageProto.transform.parent);
					list.Add(image);
				}
				image.gameObject.SetActive(value: true);
				image.enabled = itemProto != null;
				image.sprite = sprite;
				image.rectTransform.anchoredPosition = new Vector2(i % 3 * 50 + 13, i / 3 * -50 - 37);
			}
			for (int j = filters.Count; j < list.Count; j++)
			{
				list[j].gameObject.SetActive(value: false);
			}
			inst.filterGroup.SetActive(filters.Count > 1);
			int num4 = ((filters.Count > 3) ? 3 : filters.Count);
			int num5 = (filters.Count - 1) / 3 + 1;
			inst.filterTrans.sizeDelta = new Vector2(50 * num4 + 16, 50 * num5 + 74);
			inst.selectedIndex = num;
			inst.selectedFilter = filters[num];
		}
	}
}
