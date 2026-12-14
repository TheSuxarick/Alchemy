using System;
using UnityEngine;
using UnityEngine.EventSystems;

namespace Alchemy.UI
{
    /// <summary>Forwards hover and click on a reward card to <see cref="WaveRewardView"/>.</summary>
    public sealed class RewardCardPointer : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, IPointerClickHandler
    {
        public Action<bool> HoverChanged;
        public Action Clicked;

        public void OnPointerEnter(PointerEventData eventData) => HoverChanged?.Invoke(true);
        public void OnPointerExit(PointerEventData eventData) => HoverChanged?.Invoke(false);
        public void OnPointerClick(PointerEventData eventData) => Clicked?.Invoke();
    }
}
