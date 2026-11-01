using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace DSPMolecularHub
{
	public class WindowDrag : MonoBehaviour, IPointerDownHandler, IEventSystemHandler, IDragHandler
	{
		public RectTransform target;

		public Canvas canvas;

		private bool dragging;

		public void OnPointerDown(PointerEventData eventData)
		{
			dragging = false;
			if (eventData != null)
			{
				GameObject gameObject = eventData.pointerCurrentRaycast.gameObject;
				if (!(gameObject != null) || !(gameObject.GetComponentInParent<Button>() != null))
				{
					dragging = true;
				}
			}
		}

		public void OnDrag(PointerEventData eventData)
		{
			if (dragging && !(target == null) && !(canvas == null) && eventData != null)
			{
				float num = ((canvas.scaleFactor > 0.0001f) ? canvas.scaleFactor : 1f);
				target.anchoredPosition += eventData.delta / num;
				HubWindow.SavedPanelPos = target.anchoredPosition;
			}
		}
	}
}
