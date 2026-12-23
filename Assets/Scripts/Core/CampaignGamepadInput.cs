using CubeShift.Player;
using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace CubeShift.Core
{
    /// <summary>Physical pad support for the same transactional controller used by
    /// keys, swipes and the on-screen pad. Menus retain normal Unity UI navigation.</summary>
    [DefaultExecutionOrder(100)]
    public sealed class CampaignGamepadInput : MonoBehaviour
    {
        [SerializeField] private PlayerCubeController player;
#if ENABLE_INPUT_SYSTEM
        private Gamepad lastPad;
        private int rewind, interruption;
        private readonly GamepadGridPolicy policy=new();
        private bool focused=true, suspended, requireShoulderRelease=true, edgeArmed;
        private void RequireRelease(){if(player)player.CancelBufferedInputFrom(this);policy.RequireNeutral();requireShoulderRelease=true;edgeArmed=false;}
        private void OnEnable(){RequireRelease();rewind=player?player.RewindSerial:0;interruption=player?player.InputInterruptionSerial:0;}
        private void OnDisable(){RequireRelease();lastPad=null;}
        private void OnApplicationFocus(bool active){focused=active;RequireRelease();}
        private void OnApplicationPause(bool paused){suspended=paused;RequireRelease();}

        private void Update()
        {
            var pad=Gamepad.current;
            // Focus and OS suspend are separate: neither callback can resume the other.
            // Some platforms still dispatch background frames and current device samples.
            if (!focused || suspended || !player || pad==null || !pad.enabled)
            {lastPad=null;RequireRelease();return;}
            if (lastPad!=pad){lastPad=pad;RequireRelease();}
            if (player.IsFalling||Time.timeScale<=0f||rewind!=player.RewindSerial||interruption!=player.InputInterruptionSerial||
                (player.Manager!=null && player.Manager.IsTransitioning))
            {
                rewind=player.RewindSerial;interruption=player.InputInterruptionSerial;RequireRelease();return;
            }
            if(requireShoulderRelease)
            {
                if(!pad.leftShoulder.isPressed)requireShoulderRelease=false;
            }
            else if (pad.leftShoulder.wasPressedThisFrame && (player.CanUndo || player.IsResolvingTurn))
            {
                player.UndoLastMove();rewind=player.RewindSerial;RequireRelease();return;
            }
            Vector2 digital=pad.dpad.ReadValue();
            bool useDigital=digital.sqrMagnitude>.1f;
            Vector2 intent=useDigital?digital:pad.leftStick.ReadValue();
            float now=Time.unscaledTime;
            float amplitude=Mathf.Max(Mathf.Abs(intent.x),Mathf.Abs(intent.y));
            if(amplitude<=GamepadGridPolicy.Release)edgeArmed=true;
            bool edge=edgeArmed&&amplitude>=GamepadGridPolicy.Engage;
            if(edge)edgeArmed=false;
            bool ready=player.CanReceiveInput;
            if(policy.TryDirection(intent.x,intent.y,useDigital,now,ready||edge&&player.IsResolvingTurn,out int x,out int y))
            {
                var direction=new Vector2Int(x,y);
                if(ready)policy.Consumed(player.TryMove(direction),now);
                else if(edge && player.TryQueueFreshMove(direction,this))policy.Consumed(true,now);
            }
        }
#endif
    }
}
