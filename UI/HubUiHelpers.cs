using System;
using System.Text;
using DSPCore;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace DSPMolecularHub
{
	internal static class HubUiPalette
	{
		internal static readonly Color Title = UiTextStyle.ResolveColor(UiTextTone.Title);
		internal static readonly Color Body = UiTextStyle.ResolveColor(UiTextTone.Body);
		internal static readonly Color Muted = UiTextStyle.ResolveColor(UiTextTone.Muted);
		internal static readonly Color Accent = UiTextStyle.ResolveColor(UiTextTone.Accent);
		internal static readonly Color Positive = UiTextStyle.ResolveColor(UiTextTone.Positive);
		internal static readonly Color Warning = UiTextStyle.ResolveColor(UiTextTone.Warning);
		internal static readonly Color Gold = UiTextStyle.ResolveColor(UiTextTone.Gold);

		internal static readonly Color Error = new Color(0.95f, 0.36f, 0.32f, 1f);
		internal static readonly Color NoPower = new Color(0.49f, 0.62f, 0.76f, 1f);
		internal static readonly Color Empty = new Color(0.36f, 0.40f, 0.45f, 0.75f);

		// 分段条配色
		internal static readonly Color SegInput = new Color(0.24f, 0.62f, 0.90f, 1f);
		internal static readonly Color SegProduct = new Color(0.22f, 0.76f, 0.56f, 1f);
		internal static readonly Color SegReserved = new Color(0.90f, 0.68f, 0.24f, 1f);
		internal static readonly Color SegFree = new Color(0.16f, 0.20f, 0.26f, 0.92f);

		// 轻量底色
		internal static readonly Color SurfaceDark = new Color(0.06f, 0.09f, 0.13f, 0.55f);
		internal static readonly Color PillBg = new Color(0.09f, 0.13f, 0.18f, 0.85f);
		internal static readonly Color PillSelectedBg = new Color(0.13f, 0.30f, 0.40f, 0.92f);
		internal static readonly Color ModeExtraTint = new Color(0.14f, 0.42f, 0.36f, 0.95f);
		internal static readonly Color ModeSpeedTint = new Color(0.44f, 0.34f, 0.12f, 0.95f);
	}

	internal sealed class HubCardPointerHandler : MonoBehaviour, IPointerClickHandler
	{
		internal int SlotIndex;
		internal Action<int> OnSelect;
		internal Action<int> OnDoubleClick;

		private float _lastLeftClickTime = -10f;

		public void OnPointerClick(PointerEventData eventData)
		{
			if (eventData == null)
			{
				return;
			}
			if (eventData.button == PointerEventData.InputButton.Right)
			{
				OnSelect?.Invoke(SlotIndex);
				return;
			}
			if (eventData.button == PointerEventData.InputButton.Left)
			{
				OnSelect?.Invoke(SlotIndex);
				float now = Time.realtimeSinceStartup;
				if (eventData.clickCount >= 2 || (now - _lastLeftClickTime <= 0.32f))
				{
					_lastLeftClickTime = -10f;
					OnDoubleClick?.Invoke(SlotIndex);
				}
				else
				{
					_lastLeftClickTime = now;
				}
			}
		}
	}

	internal static class HubUiHelpers
	{
		internal static void SetText(Text text, string value)
		{
			if (text != null && !string.Equals(text.text, value, StringComparison.Ordinal))
			{
				text.text = value;
			}
		}

		internal static void SetColor(Graphic g, Color color)
		{
			if (g != null && g.color != color)
			{
				g.color = color;
			}
		}

		internal static UiFlatButton CreateFlatButton(RectTransform parent, string objectName, string label, float x, float y,
			float width, float height, UnityAction onClick, int fontSize = 13)
		{
			UiFlatButton button = Ui.FlatButton(parent, x, y, label, () => onClick?.Invoke(), fontSize, objectName);
			button.gameObject.name = objectName;
			button.WithSize(width, height);
			UiRectTransformUtils.NormalizeRectWithMidLeft(button, x, y, parent);
			return button;
		}

		internal static RectTransform CreateTopLeftRect(RectTransform parent, string objectName, float left, float top, float width, float height)
		{
			GameObject go = new GameObject(objectName, typeof(RectTransform));
			RectTransform rt = (RectTransform)go.transform;
			rt.SetParent(parent, false);
			rt.anchorMin = new Vector2(0f, 1f);
			rt.anchorMax = new Vector2(0f, 1f);
			rt.pivot = new Vector2(0f, 1f);
			rt.anchoredPosition = new Vector2(left, -top);
			rt.sizeDelta = new Vector2(width, height);
			return rt;
		}

		internal static RectTransform CreateStretchRowRect(RectTransform parent, string objectName, float top, float height)
		{
			GameObject go = new GameObject(objectName, typeof(RectTransform));
			RectTransform rt = (RectTransform)go.transform;
			rt.SetParent(parent, false);
			rt.anchorMin = new Vector2(0f, 1f);
			rt.anchorMax = new Vector2(1f, 1f);
			rt.pivot = new Vector2(0f, 1f);
			rt.offsetMin = new Vector2(0f, -(top + height));
			rt.offsetMax = new Vector2(0f, -top);
			return rt;
		}

		internal static void PositionStretchRow(RectTransform rt, float top, float height)
		{
			if (rt == null)
			{
				return;
			}
			rt.offsetMin = new Vector2(0f, -(top + height));
			rt.offsetMax = new Vector2(0f, -top);
		}

		internal static Image CreateSolidImage(RectTransform parent, string objectName, float left, float top, float width, float height, Color color, bool raycast = false)
		{
			RectTransform rt = CreateTopLeftRect(parent, objectName, left, top, width, height);
			Image img = rt.gameObject.AddComponent<Image>();
			img.color = color;
			img.raycastTarget = raycast;
			return img;
		}

		internal static void SetButtonInteractable(UiFlatButton button, bool interactable)
		{
			if (button == null || button.UiButton == null)
			{
				return;
			}
			if (button.UiButton.button != null)
			{
				button.UiButton.button.interactable = interactable;
			}
			if (button.LabelText != null)
			{
				button.LabelText.color = interactable ? HubUiPalette.Title : HubUiPalette.Muted;
			}
		}

		internal static void SetButtonActiveStyle(UiFlatButton button, bool active, Color activeBg, Color normalBg)
		{
			if (button == null)
			{
				return;
			}
			Image bg = button.GetComponent<Image>();
			if (bg != null)
			{
				SetColor(bg, active ? activeBg : normalBg);
			}
			if (button.LabelText != null)
			{
				SetColor(button.LabelText, active ? Color.white : HubUiPalette.Body);
			}
		}

		internal static void SetScrollContentHeight(RectTransform contentRt, float viewportHeight, float contentHeight)
		{
			if (contentRt == null)
			{
				return;
			}
			float h = Mathf.Max(viewportHeight, contentHeight);
			if (Mathf.Abs(contentRt.sizeDelta.y - h) > 0.5f)
			{
				contentRt.sizeDelta = new Vector2(contentRt.sizeDelta.x, h);
			}
		}

		internal static string Truncate(string s, int max)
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

		internal static string FormatWatt(double watt)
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

		internal static Color StatusColor(HubSlotStatus status)
		{
			switch (status)
			{
				case HubSlotStatus.Running:
					return HubUiPalette.Positive;
				case HubSlotStatus.MissingInput:
					return HubUiPalette.Warning;
				case HubSlotStatus.OutputFull:
					return HubUiPalette.Error;
				case HubSlotStatus.NoPower:
					return HubUiPalette.NoPower;
				default:
					return HubUiPalette.Empty;
			}
		}

		internal static string StatusLabel(HubSlotStatus status)
		{
			switch (status)
			{
				case HubSlotStatus.Running:
					return HubText.T("molecularHubStatusRunning");
				case HubSlotStatus.MissingInput:
					return HubText.T("molecularHubStatusMissing");
				case HubSlotStatus.OutputFull:
					return HubText.T("molecularHubStatusFull");
				case HubSlotStatus.NoPower:
					return HubText.T("molecularHubStatusNoPower");
				default:
					return HubText.T("molecularHubStatusEmpty");
			}
		}

		internal static string FormatPoints(int level)
		{
			if (level < 0)
			{
				return HubText.T("molecularHubSlotNoneDash");
			}
			if (level == 0)
			{
				return HubText.T("molecularHubSlotPointsZero");
			}
			return HubText.TF("molecularHubSlotPointsFormat", level);
		}

		internal static string FormatSlotMask(int mask)
		{
			if (mask == 0)
			{
				return HubText.T("molecularHubSlotNoneDash");
			}
			StringBuilder sb = new StringBuilder(32);
			for (int i = 0; i < HubConst.SlotCount; i++)
			{
				if ((mask & (1 << i)) == 0)
				{
					continue;
				}
				if (sb.Length > 0)
				{
					sb.Append(" · ");
				}
				sb.Append(HubText.TF("molecularHubInvSlotChip", i + 1));
			}
			return sb.ToString();
		}

		internal static void SafeSetIcon(UiImageButton button, Proto proto)
		{
			if (button == null)
			{
				return;
			}
			button.Proto = proto;
			if (button.SpriteImage != null)
			{
				button.SpriteImage.enabled = proto != null;
			}
		}

		internal static void StyleInputField(InputField input, float width, float height, string placeholderText, bool multiline = false)
		{
			if (input == null)
			{
				return;
			}
			RectTransform rt = (RectTransform)input.transform;
			rt.sizeDelta = new Vector2(width, height);
			input.lineType = multiline ? InputField.LineType.MultiLineNewline : InputField.LineType.SingleLine;
			if (input.textComponent != null)
			{
				input.textComponent.alignment = multiline ? TextAnchor.UpperLeft : TextAnchor.MiddleLeft;
				input.textComponent.horizontalOverflow = multiline ? HorizontalWrapMode.Wrap : HorizontalWrapMode.Overflow;
				input.textComponent.verticalOverflow = VerticalWrapMode.Truncate;
			}
			if (input.placeholder is Text ph)
			{
				ph.text = placeholderText ?? "";
				ph.alignment = multiline ? TextAnchor.UpperLeft : TextAnchor.MiddleLeft;
				ph.color = HubUiPalette.Muted;
			}
		}
	}
}
