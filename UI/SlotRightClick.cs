using System;
using UnityEngine;
using UnityEngine.EventSystems;

namespace DSPMolecularHub
{
	public class SlotRightClick : MonoBehaviour, IPointerClickHandler, IEventSystemHandler
	{
		public int slotIndex;

		public Action<int> onRightClick;

		public void OnPointerClick(PointerEventData eventData)
		{
			if (eventData != null && eventData.button == PointerEventData.InputButton.Right && onRightClick != null)
			{
				onRightClick(slotIndex);
			}
		}
	}
}
