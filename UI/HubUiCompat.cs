using System;
using DSPCore;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Events;
using UnityEngine.UI;

namespace DSPMolecularHub
{
	/// <summary>
	/// DSPCore 0.3.0 将旧版 UiPageLayout / UiTextStyle / UiRectTransformUtils 等辅助实现改为内部，
	/// 这里保留 Hub 视图原本依赖的布局语义（左上角坐标系 + 左中点锚点），仅基于公开 API 与 Unity UI 实现。
	/// </summary>
	internal enum UiTextTone
	{
		Body = 0,
		Title = 1,
		Muted = 2,
		Accent = 3,
		Positive = 4,
		Warning = 5,
		Gold = 6
	}

	internal static class UiTextStyle
	{
		internal static Color ResolveColor(UiTextTone tone)
		{
			switch (tone)
			{
				case UiTextTone.Title:
					return new Color(0.9921569f, 0.5882353f, 0.3686275f, 0.9490196f);
				case UiTextTone.Muted:
					return new Color(1f, 1f, 1f, 0.55f);
				case UiTextTone.Accent:
					return new Color(0.3803922f, 0.8470588f, 1f, 0.9215686f);
				case UiTextTone.Positive:
					return new Color(0.3764706f, 0.7529412f, 0f, 0.9215686f);
				case UiTextTone.Warning:
					return new Color(1f, 0.3647059f, 0.2980392f, 0.9215686f);
				case UiTextTone.Gold:
					return new Color(0.8784314f, 0.6901961f, 0f, 0.9215686f);
				default:
					return new Color(0.8784314f, 0.8784314f, 0.8784314f, 0.9215686f);
			}
		}
	}

	internal enum CardVisualState
	{
		Normal = 0,
		Hover = 1,
		Selected = 2,
		Strong = 3
	}

	internal sealed class HubCardVisual : MonoBehaviour
	{
		internal CardVisualState State;

		private Image _image;
		private Outline _outline;

		internal void Bind(Image image, Outline outline, CardVisualState state)
		{
			_image = image;
			_outline = outline;
			State = state;
			Apply();
		}

		internal void SetState(CardVisualState state)
		{
			State = state;
			Apply();
		}

		private void Apply()
		{
			if (_image == null)
			{
				_image = GetComponent<Image>();
			}
			if (_outline == null)
			{
				_outline = GetComponent<Outline>();
			}
			if (_image == null)
			{
				return;
			}
			Color fill = new Color(0.06f, 0.09f, 0.13f, 0.34f);
			Color border = new Color(0.68f, 0.84f, 0.96f, 0.16f);
			switch (State)
			{
				case CardVisualState.Hover:
					border = new Color(0.75f, 0.9f, 1f, 0.38f);
					break;
				case CardVisualState.Selected:
					fill = new Color(0.08f, 0.14f, 0.2f, 0.5f);
					border = new Color(0.42f, 0.82f, 1f, 0.72f);
					break;
				case CardVisualState.Strong:
					border = new Color(0.45f, 0.8f, 1f, 0.34f);
					break;
			}
			_image.color = fill;
			if (_outline != null)
			{
				_outline.effectColor = border;
				_outline.effectDistance = new Vector2(1f, -1f);
				_outline.useGraphicAlpha = true;
			}
		}
	}

	internal static class UiPageLayout
	{
		internal static readonly Color CardHeaderSeparatorColor = new Color(1f, 1f, 1f, 0.15f);
		internal static readonly Color RowDividerColor = new Color(1f, 1f, 1f, 0.07f);

		internal static readonly Color CardFillColor = new Color(0.06f, 0.09f, 0.13f, 0.34f);
		internal static readonly Color CardBorderColor = new Color(0.68f, 0.84f, 0.96f, 0.16f);
		internal static readonly Color CardBorderColorStrong = new Color(0.45f, 0.8f, 1f, 0.34f);

		internal static RectTransform CreateContentCard(RectTransform parent, string objectName, float left, float top, float width, float height, bool strong = false)
		{
			RectTransform card = HubUiHelpers.CreateTopLeftRect(parent, objectName, left, top, width, height);
			Image bg = card.gameObject.AddComponent<Image>();
			bg.color = CardFillColor;
			bg.raycastTarget = false;
			Outline outline = card.gameObject.AddComponent<Outline>();
			outline.effectColor = strong ? CardBorderColorStrong : CardBorderColor;
			outline.effectDistance = new Vector2(1f, -1f);
			outline.useGraphicAlpha = true;
			HubCardVisual visual = card.gameObject.AddComponent<HubCardVisual>();
			visual.Bind(bg, outline, strong ? CardVisualState.Strong : CardVisualState.Normal);
			return card;
		}

		internal static void SetCardState(RectTransform card, CardVisualState state)
		{
			if (card == null)
			{
				return;
			}
			HubCardVisual visual = card.GetComponent<HubCardVisual>();
			if (visual == null)
			{
				Image bg = card.GetComponent<Image>();
				Outline outline = card.GetComponent<Outline>();
				if (outline == null)
				{
					outline = card.gameObject.AddComponent<Outline>();
				}
				visual = card.gameObject.AddComponent<HubCardVisual>();
				visual.Bind(bg, outline, state);
				return;
			}
			visual.SetState(state);
		}

		internal static Text AddCenteredText(RectTransform parent, string label, int fontSize, Color color, TextAnchor anchor,
			float left, float top, float width, float height, string objectName = "text", bool wrap = false)
		{
			Text text = Ui.Text(parent, left, top + height * 0.5f, label ?? "", fontSize, objectName);
			if (fontSize > 0)
			{
				text.fontSize = fontSize;
			}
			text.supportRichText = true;
			text.color = color;
			text.alignment = anchor;
			if (wrap)
			{
				text.horizontalOverflow = HorizontalWrapMode.Wrap;
				text.verticalOverflow = VerticalWrapMode.Overflow;
			}
			RectTransform rect = text.rectTransform;
			rect.anchorMin = new Vector2(0f, 1f);
			rect.anchorMax = new Vector2(0f, 1f);
			rect.pivot = new Vector2(0f, 1f);
			rect.anchoredPosition = new Vector2(left, -top);
			rect.sizeDelta = new Vector2(width, height);
			return text;
		}

		internal static Text AddCenteredText(RectTransform parent, string label, int fontSize, UiTextTone tone, TextAnchor anchor,
			float left, float top, float width, float height, string objectName = "text", bool wrap = false)
		{
			Text text = AddCenteredText(parent, label, fontSize, UiTextStyle.ResolveColor(tone), anchor, left, top, width, height, objectName, wrap);
			text.raycastTarget = false;
			return text;
		}

		internal static RectTransform AddHorizontalDivider(RectTransform parent, float left, float top, float width, Color color, float thickness = 1f, string objectName = "h-divider")
		{
			RectTransform rect = HubUiHelpers.CreateTopLeftRect(parent, objectName, left, top, Mathf.Max(1f, width), Mathf.Max(1f, thickness));
			Image image = rect.gameObject.AddComponent<Image>();
			image.color = color;
			image.raycastTarget = false;
			return rect;
		}

		internal static RectTransform CreateScrollableArea(RectTransform parent, string objectName, float left, float top, float width, float height, float contentHeight, Color backgroundColor)
		{
			RectTransform viewport = HubUiHelpers.CreateTopLeftRect(parent, objectName, left, top, width, height);
			Image bg = viewport.gameObject.AddComponent<Image>();
			bg.color = backgroundColor;
			bg.raycastTarget = backgroundColor.a > 0f;
			viewport.gameObject.AddComponent<RectMask2D>();

			ScrollRect scroll = viewport.gameObject.AddComponent<ScrollRect>();
			scroll.horizontal = false;
			scroll.vertical = true;
			scroll.movementType = ScrollRect.MovementType.Clamped;
			scroll.inertia = true;
			scroll.decelerationRate = 0.135f;
			scroll.scrollSensitivity = 25f;
			scroll.viewport = viewport;

			RectTransform content = new GameObject(objectName + "-content", typeof(RectTransform)).GetComponent<RectTransform>();
			content.SetParent(viewport, false);
			content.anchorMin = new Vector2(0f, 1f);
			content.anchorMax = new Vector2(1f, 1f);
			content.pivot = new Vector2(0.5f, 1f);
			content.anchoredPosition = Vector2.zero;
			content.sizeDelta = new Vector2(0f, Mathf.Max(height, contentHeight));
			scroll.content = content;
			return content;
		}
	}

	internal static class UiRectTransformUtils
	{
		internal static void NormalizeRectWithMidLeft(Transform target, float left, float top, Transform parent)
		{
			RectTransform rect = target as RectTransform;
			if (rect == null || parent == null)
			{
				return;
			}
			if (rect.parent != parent)
			{
				rect.SetParent(parent, false);
			}
			rect.anchorMin = new Vector2(0f, 1f);
			rect.anchorMax = new Vector2(0f, 1f);
			rect.pivot = new Vector2(0f, 0.5f);
			rect.anchoredPosition = new Vector2(left, -top);
		}

		internal static void NormalizeRectWithMidLeft(UiFlatButton button, float left, float top, RectTransform parent)
		{
			if (button != null)
			{
				NormalizeRectWithMidLeft(button.transform, left, top, parent);
			}
		}

		internal static void NormalizeRectWithMidLeft(UiCheckBox checkBox, float left, float top, RectTransform parent)
		{
			if (checkBox != null)
			{
				NormalizeRectWithMidLeft(checkBox.transform, left, top, parent);
			}
		}
	}

	internal static class HubUiFactory
	{
		internal static UiImageButton ImageButton(float x, float y, RectTransform parent, Proto proto, float width, float height)
		{
			return Ui.ImageButton(parent, x, y, proto, width, height);
		}

		internal static UiProgressBar ProgressBar(RectTransform parent, string objectName, float x, float y, float width, float height, Color fillColor, Color? trackColor)
		{
			UiProgressBar bar = Ui.ProgressBar(parent, x, y, width, height, fillColor, trackColor, objectName);
			bar.gameObject.name = objectName;
			return bar;
		}

		internal static UiCheckBox CheckBox(float x, float y, RectTransform parent, bool check, string label, int fontSize)
		{
			return Ui.CheckBox(parent, x, y, check, label, fontSize);
		}
	}

	internal static class HubDialogs
	{
		internal static void ShowConfirm(string title, string message, Action onConfirm, Action onCancel, string confirmText, string cancelText)
		{
			UiDialogs.Confirm(title, message, onConfirm, onCancel);
		}

		internal static void ShowMessage(string title, string message, string confirmText, Action onConfirm)
		{
			UiDialogs.Message(title, message, onConfirm);
		}
	}

	internal sealed class HubImageClickForwarder : MonoBehaviour, IPointerClickHandler
	{
		internal Action LeftClick;
		internal Action RightClick;

		public void OnPointerClick(PointerEventData eventData)
		{
			if (eventData == null)
			{
				return;
			}
			if (eventData.button == PointerEventData.InputButton.Left)
			{
				LeftClick?.Invoke();
			}
			else if (eventData.button == PointerEventData.InputButton.Right)
			{
				RightClick?.Invoke();
			}
		}
	}

	internal static class HubUiControlCompatExtensions
	{
		internal static UiImageButton WithClickEvent(this UiImageButton button, Action onLeftClick, Action onRightClick)
		{
			if (button == null)
			{
				return null;
			}
			HubImageClickForwarder forwarder = button.gameObject.GetComponent<HubImageClickForwarder>();
			if (forwarder == null)
			{
				forwarder = button.gameObject.AddComponent<HubImageClickForwarder>();
			}
			forwarder.LeftClick = onLeftClick;
			forwarder.RightClick = onRightClick;
			return button;
		}

		internal static UiCheckBox WithCheck(this UiCheckBox checkBox, bool value)
		{
			if (checkBox != null)
			{
				checkBox.Checked = value;
			}
			return checkBox;
		}

		internal static void SetProgress(this UiProgressBar bar, float value)
		{
			if (bar != null)
			{
				bar.Progress = value;
			}
		}

		internal static void SetLabelText(this UiFlatButton button, string text)
		{
			if (button != null)
			{
				button.WithLabelText(text);
			}
		}

		internal static InputField AddInputField(this UiWindow window, float x, float y, RectTransform parent, string text, int fontSize,
			string objectName, Action<string> onValueChanged, Action<string> onEndEdit)
		{
			UiInputField input = Ui.InputField(parent, x, y - 15f, 200f, text ?? "", "");
			InputField field = input.Field;
			field.gameObject.name = objectName;
			if (field.textComponent != null)
			{
				field.textComponent.fontSize = Mathf.Max(1, fontSize);
			}
			if (onValueChanged != null)
			{
				field.onValueChanged.AddListener(new UnityAction<string>(onValueChanged));
			}
			if (onEndEdit != null)
			{
				field.onEndEdit.AddListener(new UnityAction<string>(onEndEdit));
			}
			return field;
		}
	}
}
