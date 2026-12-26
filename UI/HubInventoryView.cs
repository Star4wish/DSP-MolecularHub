using System;
using System.Collections.Generic;
using DSPCore;
using UnityEngine;
using UnityEngine.UI;

namespace DSPMolecularHub
{
	/// <summary>
	/// 视图 B：库存与分配（顶部 92px 60 格分段可视化卡 + 下方双栏可滚动原料/产物清单）。
	/// 所有动态列表采用只增不减对象池；内部链式标签仅作只读展示。
	/// </summary>
	internal sealed class HubInventoryView
	{
		private enum InputFilterMode
		{
			All = 0,
			Missing = 1,
			External = 2,
			Internal = 3
		}

		private const float ViewWidth = 1042f;
		private const float ViewHeight = 607f;
		private const float TopCardH = 92f;
		private const float GapY = 10f;
		private const float GapX = 12f;
		private const float RowH = 44f;

		private sealed class InputListRow
		{
			public RectTransform Root;
			public UiImageButton Icon;
			public int ShownItemId = -1;
			public Text Name;
			public Text Tag;
			public Text Flow;
			public Text Stock;
		}

		private sealed class ProductListRow
		{
			public RectTransform Root;
			public UiImageButton Icon;
			public int ShownItemId = -1;
			public Text Name;
			public Text ChainTag;
			public Text Source;
			public Text Stock;
			public Text Backed;
		}

		private readonly RectTransform _root;
		private InputFilterMode _filter = InputFilterMode.All;

		// 顶部 60 格分段条
		private Text _allocStatusText;
		private RectTransform _barTrack;
		private float _barTrackW;
		private Image _segInput;
		private Image _segProduct;
		private Image _segReserved;
		private Image _segFree;
		private Text _legendInput;
		private Text _legendProduct;
		private Text _legendReserved;
		private Text _legendFree;
		private Text _legendTotal;

		// 筛选与列表
		private readonly UiFlatButton[] _filterButtons = new UiFlatButton[4];
		private RectTransform _inputsContent;
		private float _inputsViewportH;
		private Text _inputsEmptyHint;
		private Text _productsSummary;
		private RectTransform _productsContent;
		private float _productsViewportH;
		private Text _productsEmptyHint;

		private readonly List<InputListRow> _inputPool = new List<InputListRow>(24);
		private readonly List<ProductListRow> _productPool = new List<ProductListRow>(16);
		private readonly List<HubInventoryInputRow> _inputData = new List<HubInventoryInputRow>(32);
		private readonly List<HubInventoryProductRow> _productData = new List<HubInventoryProductRow>(16);

		private HubComponent _lastHub;

		internal HubInventoryView(RectTransform parent)
		{
			_root = HubUiHelpers.CreateTopLeftRect(parent, "hub-view-inventory", 0f, 0f, ViewWidth, ViewHeight);
			BuildTopAllocCard(_root);
			BuildBottomColumns(_root);
		}

		internal void SetVisible(bool visible)
		{
			if (_root != null && _root.gameObject.activeSelf != visible)
			{
				_root.gameObject.SetActive(visible);
			}
		}

		private void BuildTopAllocCard(RectTransform parent)
		{
			RectTransform card = UiPageLayout.CreateContentCard(parent, "inv-alloc-card", 0f, 0f, ViewWidth, TopCardH, strong: true);
			const float padX = 16f;
			UiPageLayout.AddCenteredText(card, HubText.T("molecularHubInvAllocTitle"), 15, UiTextTone.Title, TextAnchor.MiddleLeft,
				padX, 8f, 320f, 22f, "inv-alloc-title", wrap: false);
			_allocStatusText = UiPageLayout.AddCenteredText(card, "", 13, HubUiPalette.Positive, TextAnchor.MiddleRight,
				padX + 320f, 8f, ViewWidth - padX * 2f - 320f, 22f, "inv-alloc-status", wrap: false);

			_barTrackW = ViewWidth - padX * 2f;
			_barTrack = HubUiHelpers.CreateTopLeftRect(card, "inv-bar-track", padX, 36f, _barTrackW, 20f);
			Image trackBg = _barTrack.gameObject.AddComponent<Image>();
			trackBg.color = HubUiPalette.SurfaceDark;
			trackBg.raycastTarget = false;

			_segInput = HubUiHelpers.CreateSolidImage(_barTrack, "seg-input", 0f, 0f, 0f, 20f, HubUiPalette.SegInput);
			_segProduct = HubUiHelpers.CreateSolidImage(_barTrack, "seg-product", 0f, 0f, 0f, 20f, HubUiPalette.SegProduct);
			_segReserved = HubUiHelpers.CreateSolidImage(_barTrack, "seg-reserved", 0f, 0f, 0f, 20f, HubUiPalette.SegReserved);
			_segFree = HubUiHelpers.CreateSolidImage(_barTrack, "seg-free", 0f, 0f, 0f, 20f, HubUiPalette.SegFree);

			const float legY = 64f;
			HubUiHelpers.CreateSolidImage(card, "leg-dot-in", padX, legY + 6f, 8f, 8f, HubUiPalette.SegInput);
			_legendInput = UiPageLayout.AddCenteredText(card, "", 12, HubUiPalette.Body, TextAnchor.MiddleLeft, padX + 12f, legY, 150f, 20f, "leg-in", wrap: false);

			HubUiHelpers.CreateSolidImage(card, "leg-dot-pr", padX + 170f, legY + 6f, 8f, 8f, HubUiPalette.SegProduct);
			_legendProduct = UiPageLayout.AddCenteredText(card, "", 12, HubUiPalette.Body, TextAnchor.MiddleLeft, padX + 182f, legY, 150f, 20f, "leg-pr", wrap: false);

			HubUiHelpers.CreateSolidImage(card, "leg-dot-rs", padX + 340f, legY + 6f, 8f, 8f, HubUiPalette.SegReserved);
			_legendReserved = UiPageLayout.AddCenteredText(card, "", 12, HubUiPalette.Body, TextAnchor.MiddleLeft, padX + 352f, legY, 150f, 20f, "leg-rs", wrap: false);

			HubUiHelpers.CreateSolidImage(card, "leg-dot-fr", padX + 510f, legY + 6f, 8f, 8f, HubUiPalette.SegFree);
			_legendFree = UiPageLayout.AddCenteredText(card, "", 12, HubUiPalette.Body, TextAnchor.MiddleLeft, padX + 522f, legY, 150f, 20f, "leg-fr", wrap: false);

			_legendTotal = UiPageLayout.AddCenteredText(card, "", 12, HubUiPalette.Gold, TextAnchor.MiddleRight,
				ViewWidth - padX - 180f, legY, 180f, 20f, "leg-total", wrap: false);
		}

		private void BuildBottomColumns(RectTransform parent)
		{
			float top = TopCardH + GapY;
			float colH = ViewHeight - top;
			float colW = (ViewWidth - GapX) / 2f; // 515px

			// 左栏：需求原料清单
			RectTransform leftCard = UiPageLayout.CreateContentCard(parent, "inv-inputs-card", 0f, top, colW, colH, strong: false);
			const float padX = 14f;
			UiPageLayout.AddCenteredText(leftCard, HubText.T("molecularHubInvInputsHeader"), 14, UiTextTone.Title, TextAnchor.MiddleLeft,
				padX, 10f, 160f, 24f, "inv-in-title", wrap: false);

			string[] filterKeys = { "molecularHubInvFilterAll", "molecularHubInvFilterMissing", "molecularHubInvFilterExternal", "molecularHubInvFilterInternal" };
			float[] filterWs = { 52f, 52f, 70f, 70f };
			float fx = colW - padX;
			for (int i = 3; i >= 0; i--)
			{
				fx -= filterWs[i];
				int captured = i;
				_filterButtons[i] = HubUiHelpers.CreateFlatButton(leftCard, $"inv-filter-{i}", HubText.T(filterKeys[i]),
					fx, 22f, filterWs[i], 22f, () =>
					{
						_filter = (InputFilterMode)captured;
						UpdateFilterButtonStyles();
						if (_lastHub != null)
						{
							RefreshInputsList();
						}
					}, fontSize: 11);
				fx -= 5f;
			}
			UpdateFilterButtonStyles();

			UiPageLayout.AddHorizontalDivider(leftCard, padX, 39f, colW - padX * 2f, UiPageLayout.CardHeaderSeparatorColor, 1f, "inv-in-div");
			_inputsViewportH = colH - 56f;
			_inputsContent = UiPageLayout.CreateScrollableArea(leftCard, "inv-in-scroll", padX, 46f, colW - padX * 2f, _inputsViewportH, _inputsViewportH, HubUiPalette.SurfaceDark);
			_inputsEmptyHint = UiPageLayout.AddCenteredText(leftCard, HubText.T("molecularHubInvEmptyInputs"), 13, HubUiPalette.Muted, TextAnchor.MiddleCenter,
				padX, 46f + _inputsViewportH / 2f - 14f, colW - padX * 2f, 28f, "inv-in-empty", wrap: false);

			// 右栏：产物与内部流转
			RectTransform rightCard = UiPageLayout.CreateContentCard(parent, "inv-products-card", colW + GapX, top, colW, colH, strong: false);
			UiPageLayout.AddCenteredText(rightCard, HubText.T("molecularHubInvProductsHeader"), 14, UiTextTone.Title, TextAnchor.MiddleLeft,
				padX, 10f, 180f, 24f, "inv-pr-title", wrap: false);
			_productsSummary = UiPageLayout.AddCenteredText(rightCard, "", 12, HubUiPalette.Muted, TextAnchor.MiddleRight,
				padX + 180f, 10f, colW - padX * 2f - 180f, 24f, "inv-pr-summary", wrap: false);
			UiPageLayout.AddHorizontalDivider(rightCard, padX, 39f, colW - padX * 2f, UiPageLayout.CardHeaderSeparatorColor, 1f, "inv-pr-div");

			_productsViewportH = colH - 56f;
			_productsContent = UiPageLayout.CreateScrollableArea(rightCard, "inv-pr-scroll", padX, 46f, colW - padX * 2f, _productsViewportH, _productsViewportH, HubUiPalette.SurfaceDark);
			_productsEmptyHint = UiPageLayout.AddCenteredText(rightCard, HubText.T("molecularHubInvEmptyProducts"), 13, HubUiPalette.Muted, TextAnchor.MiddleCenter,
				padX, 46f + _productsViewportH / 2f - 14f, colW - padX * 2f, 28f, "inv-pr-empty", wrap: false);
		}

		private void UpdateFilterButtonStyles()
		{
			for (int i = 0; i < _filterButtons.Length; i++)
			{
				HubUiHelpers.SetButtonActiveStyle(_filterButtons[i], (int)_filter == i, HubUiPalette.PillSelectedBg, HubUiPalette.PillBg);
			}
		}

		internal void Refresh(HubComponent hub)
		{
			_lastHub = hub;
			if (hub == null)
			{
				return;
			}
			hub.GetAllocationSummary(out bool ok, out string reason, out int size, out int inputGrids, out int productGrids, out int reservedGrids, out int freeGrids);
			if (ok)
			{
				HubUiHelpers.SetText(_allocStatusText, HubText.T("molecularHubInvAllocOk"));
				HubUiHelpers.SetColor(_allocStatusText, HubUiPalette.Positive);
			}
			else
			{
				HubUiHelpers.SetText(_allocStatusText, HubText.TF("molecularHubInvAllocFail", reason));
				HubUiHelpers.SetColor(_allocStatusText, HubUiPalette.Error);
			}

			int safeSize = Mathf.Max(1, size);
			float wIn = _barTrackW * (inputGrids / (float)safeSize);
			float wPr = _barTrackW * (productGrids / (float)safeSize);
			float wRs = _barTrackW * (reservedGrids / (float)safeSize);
			float wFr = Mathf.Max(0f, _barTrackW - wIn - wPr - wRs);

			PositionSegment(_segInput, 0f, wIn);
			PositionSegment(_segProduct, wIn, wPr);
			PositionSegment(_segReserved, wIn + wPr, wRs);
			PositionSegment(_segFree, wIn + wPr + wRs, wFr);

			HubUiHelpers.SetText(_legendInput, HubText.TF("molecularHubInvLegendInput", inputGrids));
			HubUiHelpers.SetText(_legendProduct, HubText.TF("molecularHubInvLegendProduct", productGrids));
			HubUiHelpers.SetText(_legendReserved, HubText.TF("molecularHubInvLegendReserved", reservedGrids));
			HubUiHelpers.SetText(_legendFree, HubText.TF("molecularHubInvLegendFree", freeGrids));
			HubUiHelpers.SetText(_legendTotal, HubText.TF("molecularHubInvLegendTotal", inputGrids + productGrids + reservedGrids, size));

			hub.CollectInventoryOverview(_inputData, _productData);
			RefreshInputsList();
			RefreshProductsList();
		}

		private static void PositionSegment(Image img, float left, float width)
		{
			if (img == null)
			{
				return;
			}
			RectTransform rt = img.rectTransform;
			rt.anchoredPosition = new Vector2(left, 0f);
			rt.sizeDelta = new Vector2(Mathf.Max(0f, width), rt.sizeDelta.y);
		}

		private void RefreshInputsList()
		{
			int visible = 0;
			for (int i = 0; i < _inputData.Count; i++)
			{
				HubInventoryInputRow data = _inputData[i];
				if (_filter == InputFilterMode.Missing && !data.IsMissing)
				{
					continue;
				}
				if (_filter == InputFilterMode.External && data.IsInternal)
				{
					continue;
				}
				if (_filter == InputFilterMode.Internal && !data.IsInternal)
				{
					continue;
				}

				InputListRow row = GetOrCreateInputRow(visible);
				row.Root.gameObject.SetActive(true);
				HubUiHelpers.PositionStretchRow(row.Root, visible * RowH, RowH);

				ItemProto proto = LDB.items.Select(data.ItemId);
				if (row.ShownItemId != data.ItemId)
				{
					row.ShownItemId = data.ItemId;
					HubUiHelpers.SafeSetIcon(row.Icon, proto);
				}

				HubUiHelpers.SetText(row.Name, HubUiHelpers.Truncate((proto != null) ? proto.name : data.ItemId.ToString(), 12));
				HubUiHelpers.SetColor(row.Name, data.IsMissing ? HubUiPalette.Warning : HubUiPalette.Title);

				string tag = data.IsInternal ? HubText.T("molecularHubInvFilterInternal") : HubText.T("molecularHubInvFilterExternal");
				if (data.IsMissing)
				{
					tag = tag + " · " + HubText.T("molecularHubInvTagMissing");
				}
				HubUiHelpers.SetText(row.Tag, tag);
				HubUiHelpers.SetColor(row.Tag, data.IsMissing ? HubUiPalette.Warning : (data.IsInternal ? HubUiPalette.Gold : HubUiPalette.Accent));

				string flow = HubText.TF("molecularHubInvSupplyTo", HubUiHelpers.FormatSlotMask(data.ConsumerMask));
				if (data.IsInternal)
				{
					flow = flow + " · " + HubText.TF("molecularHubInvProducedBy", HubUiHelpers.FormatSlotMask(data.ProducerMask));
				}
				HubUiHelpers.SetText(row.Flow, flow);
				HubUiHelpers.SetText(row.Stock, "×" + data.Stock);
				HubUiHelpers.SetColor(row.Stock, data.Stock <= 0 ? HubUiPalette.Warning : HubUiPalette.Title);
				visible++;
			}

			for (int i = visible; i < _inputPool.Count; i++)
			{
				if (_inputPool[i].Root.gameObject.activeSelf)
				{
					_inputPool[i].Root.gameObject.SetActive(false);
				}
			}
			_inputsEmptyHint.gameObject.SetActive(visible == 0);
			HubUiHelpers.SetScrollContentHeight(_inputsContent, _inputsViewportH, visible * RowH);
		}

		private void RefreshProductsList()
		{
			int backedItems = 0;
			int visible = 0;
			for (int i = 0; i < _productData.Count; i++)
			{
				HubInventoryProductRow data = _productData[i];
				if (data.BackedUpCount > 0)
				{
					backedItems++;
				}
				ProductListRow row = GetOrCreateProductRow(visible);
				row.Root.gameObject.SetActive(true);
				HubUiHelpers.PositionStretchRow(row.Root, visible * RowH, RowH);

				ItemProto proto = LDB.items.Select(data.ItemId);
				if (row.ShownItemId != data.ItemId)
				{
					row.ShownItemId = data.ItemId;
					HubUiHelpers.SafeSetIcon(row.Icon, proto);
				}

				HubUiHelpers.SetText(row.Name, HubUiHelpers.Truncate((proto != null) ? proto.name : data.ItemId.ToString(), 12));
				if (data.IsChainFeed)
				{
					HubUiHelpers.SetText(row.ChainTag, HubText.TF("molecularHubInvChainFeed", HubUiHelpers.FormatSlotMask(data.ConsumerMask)));
					HubUiHelpers.SetColor(row.ChainTag, HubUiPalette.Gold);
				}
				else
				{
					HubUiHelpers.SetText(row.ChainTag, HubText.T("molecularHubInvChainOutput"));
					HubUiHelpers.SetColor(row.ChainTag, HubUiPalette.Positive);
				}

				HubUiHelpers.SetText(row.Source, HubText.TF("molecularHubInvProducedBy", HubUiHelpers.FormatSlotMask(data.ProducerMask)));
				HubUiHelpers.SetText(row.Stock, "×" + data.Stock);
				if (data.BackedUpCount > 0)
				{
					HubUiHelpers.SetText(row.Backed, HubText.TF("molecularHubInvBackedUp", data.BackedUpCount));
					HubUiHelpers.SetColor(row.Backed, HubUiPalette.Error);
				}
				else
				{
					HubUiHelpers.SetText(row.Backed, "");
				}
				visible++;
			}

			for (int i = visible; i < _productPool.Count; i++)
			{
				if (_productPool[i].Root.gameObject.activeSelf)
				{
					_productPool[i].Root.gameObject.SetActive(false);
				}
			}
			HubUiHelpers.SetText(_productsSummary, HubText.TF("molecularHubInvProductsSummary", _productData.Count, backedItems));
			HubUiHelpers.SetColor(_productsSummary, backedItems > 0 ? HubUiPalette.Error : HubUiPalette.Muted);
			_productsEmptyHint.gameObject.SetActive(visible == 0);
			HubUiHelpers.SetScrollContentHeight(_productsContent, _productsViewportH, visible * RowH);
		}

		private InputListRow GetOrCreateInputRow(int index)
		{
			if (index < _inputPool.Count)
			{
				return _inputPool[index];
			}
			RectTransform rowRt = HubUiHelpers.CreateStretchRowRect(_inputsContent, $"inv-in-row-{index}", index * RowH, RowH);
			UiPageLayout.AddHorizontalDivider(rowRt, 6f, RowH - 1f, 468f, UiPageLayout.RowDividerColor, 1f, "sep");

			UiImageButton icon = HubUiFactory.ImageButton(8f, RowH / 2f, rowRt, null, 30f, 30f);
			icon.gameObject.name = "icon";
			icon.SpriteImage.enabled = false;

			Text name = UiPageLayout.AddCenteredText(rowRt, "", 13, HubUiPalette.Title, TextAnchor.MiddleLeft, 46f, 4f, 150f, 18f, "name", wrap: false);
			Text tag = UiPageLayout.AddCenteredText(rowRt, "", 11, HubUiPalette.Accent, TextAnchor.MiddleLeft, 198f, 4f, 186f, 18f, "tag", wrap: false);
			Text flow = UiPageLayout.AddCenteredText(rowRt, "", 11, HubUiPalette.Muted, TextAnchor.MiddleLeft, 46f, 23f, 340f, 17f, "flow", wrap: false);
			Text stock = UiPageLayout.AddCenteredText(rowRt, "", 14, HubUiPalette.Title, TextAnchor.MiddleRight, 390f, 0f, 78f, RowH, "stock", wrap: false);

			InputListRow view = new InputListRow
			{
				Root = rowRt,
				Icon = icon,
				Name = name,
				Tag = tag,
				Flow = flow,
				Stock = stock
			};
			_inputPool.Add(view);
			return view;
		}

		private ProductListRow GetOrCreateProductRow(int index)
		{
			if (index < _productPool.Count)
			{
				return _productPool[index];
			}
			RectTransform rowRt = HubUiHelpers.CreateStretchRowRect(_productsContent, $"inv-pr-row-{index}", index * RowH, RowH);
			UiPageLayout.AddHorizontalDivider(rowRt, 6f, RowH - 1f, 468f, UiPageLayout.RowDividerColor, 1f, "sep");

			UiImageButton icon = HubUiFactory.ImageButton(8f, RowH / 2f, rowRt, null, 30f, 30f);
			icon.gameObject.name = "icon";
			icon.SpriteImage.enabled = false;

			Text name = UiPageLayout.AddCenteredText(rowRt, "", 13, HubUiPalette.Title, TextAnchor.MiddleLeft, 46f, 4f, 150f, 18f, "name", wrap: false);
			Text chainTag = UiPageLayout.AddCenteredText(rowRt, "", 11, HubUiPalette.Positive, TextAnchor.MiddleLeft, 198f, 4f, 186f, 18f, "chain", wrap: false);
			Text source = UiPageLayout.AddCenteredText(rowRt, "", 11, HubUiPalette.Muted, TextAnchor.MiddleLeft, 46f, 23f, 250f, 17f, "src", wrap: false);
			Text stock = UiPageLayout.AddCenteredText(rowRt, "", 14, HubUiPalette.Title, TextAnchor.MiddleRight, 390f, 4f, 78f, 18f, "stock", wrap: false);
			Text backed = UiPageLayout.AddCenteredText(rowRt, "", 11, HubUiPalette.Error, TextAnchor.MiddleRight, 300f, 23f, 168f, 17f, "back", wrap: false);

			ProductListRow view = new ProductListRow
			{
				Root = rowRt,
				Icon = icon,
				Name = name,
				ChainTag = chainTag,
				Source = source,
				Stock = stock,
				Backed = backed
			};
			_productPool.Add(view);
			return view;
		}
	}
}
