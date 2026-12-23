using CubeShift.Audio;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace CubeShift.UI
{
    [RequireComponent(typeof(Selectable))]
    public sealed class UIAudioFeedback : MonoBehaviour, IPointerClickHandler, ISubmitHandler
    {
        [SerializeField] private bool backSound;
        public void SetBackSound(bool value) => backSound = value;
        public void OnPointerClick(PointerEventData e)
        {
            if(e.button==PointerEventData.InputButton.Left && GetComponent<GuardedButton>()==null && InterfaceInputGuard.Ready)PlayAccepted();
        }
        public void OnSubmit(BaseEventData e)
        {
            if(GetComponent<GuardedButton>()==null && InterfaceInputGuard.Ready)PlayAccepted();
        }
        internal void PlayAccepted()
        {
            if (!isActiveAndEnabled || !TryGetComponent(out Selectable item) || !item.IsInteractable()) return;
            if (backSound) CubeShiftAudio.Instance.PlayUIBack(); else CubeShiftAudio.Instance.PlayUIClick();
        }
    }
}
