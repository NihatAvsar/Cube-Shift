using CubeShift.Player;
using UnityEngine;
using UnityEngine.EventSystems;

namespace CubeShift.UI
{
    public sealed class DirectionHoldButton : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IPointerExitHandler
    {
        [SerializeField,Min(.06f)] private float repeatDelay=.16f;
        private PlayerCubeController player;
        private Vector2Int direction;
        private bool held;
        private int owner,rewindSerial;
        private float next;
        public void Configure(PlayerCubeController targetPlayer,Vector2Int moveDirection) { player=targetPlayer;direction=moveDirection; }
        private void OnDisable()=>held=false;
        private void OnApplicationFocus(bool focused){if(!focused)held=false;}
        private void OnApplicationPause(bool suspended){if(suspended)held=false;}
        private void Update()
        {
            if(!held) return;
            if(!InterfaceInputGuard.Ready || Time.timeScale<=0f || GameplayPauseMenu.IsPaused || (player!=null && player.RewindSerial!=rewindSerial)) { held=false;return; }
            if(Time.unscaledTime>=next) Attempt(false);
        }
        private void Attempt(bool first)
        {
            if(player==null) player=FindAnyObjectByType<PlayerCubeController>();
            if(player==null || !InterfaceInputGuard.Ready || Time.timeScale<=0f || GameplayPauseMenu.IsPaused)return;
            if(player.CanReceiveInput)
            {
                player.TryMove(direction);
                next=Time.unscaledTime+(first ? Mathf.Max(.29f,repeatDelay) : Mathf.Max(.12f,repeatDelay));
            }
            else if(first && player.IsResolvingTurn)player.TryQueueFreshMove(direction);
        }
        public void OnPointerDown(PointerEventData e)
        {
            if(held || !InterfaceInputGuard.Ready || e.button!=PointerEventData.InputButton.Left) return;
            if(player==null) player=FindAnyObjectByType<PlayerCubeController>();
            rewindSerial=player!=null?player.RewindSerial:0;
            owner=e.pointerId; held=true; next=Time.unscaledTime+.29f; Attempt(true);
        }
        public void OnPointerUp(PointerEventData e) { if (owner==e.pointerId) held=false; }
        public void OnPointerExit(PointerEventData e) { if (owner==e.pointerId) held=false; }
    }
}
