// Source-linked samples drive the real serialized rig adapter, policy and player on one test clock.
// No direct TryMove/Undo calls or mutations of controller/world state after building each scene.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using CubeShift.Core;
using CubeShift.Player;
using CubeShift.Tiles;
using UnityEngine;
using UnityEngine.InputSystem;

internal static partial class Program
{
    private static void VerifyPadRig(string root)
    {
        string yaml=File.ReadAllText(Path.Combine(root,"Assets/Prefabs/CampaignRig.prefab")).Replace("\r","");
        var blocks=Regex.Matches(yaml,@"(?ms)^--- !u!(\d+) &(-?\d+)\n(.*?)(?=^--- !u!|\z)").Cast<Match>()
            .ToDictionary(m=>m.Groups[2].Value,m=>(type:m.Groups[1].Value,body:m.Groups[3].Value));
        string G(string p)=>GuidFromMeta(File.ReadAllText(Path.Combine(root,p)));
        string padGuid=G("Assets/Scripts/Core/CampaignGamepadInput.cs.meta"),cubeGuid=G("Assets/Scripts/Player/PlayerCubeController.cs.meta");
        string Id(string block,string key)
        {
            var m=Regex.Match(block,@"(?m)^  "+key+@": \{fileID: (-?\d+)\}$");
            Check(m.Success,"missing fileID: "+key);return m.Groups[1].Value;
        }
        string Script(string guid)=>"{fileID: 11500000, guid: "+guid+", type: 3}";
        var pad=blocks.Single(x=>x.Value.type=="114"&&x.Value.body.Contains(Script(padGuid)));
        Eq(Scalar(pad.Value.body,"m_Enabled"),"1","gamepad component not enabled");
        string player=Id(pad.Value.body,"player"),owner=Id(pad.Value.body,"m_GameObject");
        Check(blocks.TryGetValue(player,out var cube)&&cube.type=="114"&&cube.body.Contains(Script(cubeGuid)),"gamepad is not bound to the actual rig's player component");
        Eq(Scalar(cube.body,"m_Enabled"),"1","bound cube component disabled");
        Check(blocks[owner].type=="1"&&blocks[owner].body.Contains("- component: {fileID: "+pad.Key+"}"),"orphaned pad component");
        Eq(Scalar(blocks[owner].body,"m_IsActive"),"1","gamepad rig inactive");
    }
    private static void GamepadAdapter(string[] args)
    {
        VerifyPadRig(FindRoot(args));
        Board b=null;CampaignGamepadInput h=null;
        void Scene()
        {
            b=new Board(frame:1f/60);b.Add<NormalTile>(0,0);b.Add<NormalTile>(1,0);b.Add<NormalTile>(2,0);b.Add<GoalTile>(3,0);
            b.Add<NormalTile>(0,1);b.Ready();h=new GameObject("CampaignRig").AddComponent<CampaignGamepadInput>();
            Set(h,"player",b.Player);TestHost.Lifecycle(h,"OnEnable");
        }
        Scene();var pad=new Gamepad();
        void Frame()
        {
            if(h.isActiveAndEnabled)TestHost.Lifecycle(h,"Update");
            TestHost.Tick();if(Gamepad.current!=null)Gamepad.current.leftShoulder.wasPressedThisFrame=false;
        }
        void Frames(int n){for(int i=0;i<n;i++)Frame();}
        void Feed(int x,int y,float sx=0,float sy=0,bool undo=false)
        {
            pad.dpad.Value=new Vector2(x,y);pad.leftStick.Value=new Vector2(sx,sy);
            pad.leftShoulder.wasPressedThisFrame=pad.leftShoulder.isPressed=undo;Frame();
        }
        void Still(int x,int y,int moves,string label)
        {
            Check(!b.Player.IsResolvingTurn&&b.Player.CurrentCell==new Vector2Int(x,y)&&b.Manager.MoveCount==moves,label);
        }
        void ReleaseAndSettle()
        {
            Feed(0,0);int ticks=0;while(b.Player.IsResolvingTurn&&ticks++<300)Frame();
            Check(ticks<300,"pad input did not settle");
        }
        void BoolLife(string name,bool value)=>typeof(CampaignGamepadInput).GetMethod(name,BindingFlags.Instance|BindingFlags.NonPublic)
            .Invoke(h,new object[]{value});
        Frames(35);Still(0,0,0,"missing pad generated an action");
        Gamepad.current=pad;Feed(1,0);Frames(48);Still(0,0,0,"held pad rolled on connection");
        Feed(0,0);Feed(0,0,.4f,.25f);Frames(28);Still(0,0,0,"stick deadzone generated a move");
        Feed(1,0,0,-.99f);Check(b.Player.IsResolvingTurn,"real D-pad sample did not start a roll");ReleaseAndSettle();
        Still(1,0,1,"D-pad did not override opposing stick");Eq(b.Faces.CurrentBottomFace,CubeFace.Yellow,"gamepad pose after roll");
        int serial=b.Player.RewindSerial;Feed(1,0,0,0,true);Still(0,0,0,"left shoulder did not undo");Eq(b.Player.RewindSerial,serial+1,"pad rewind event");
        Frames(50);Still(0,0,0,"held D-pad leaked through shoulder undo");
        Feed(0,0);Time.timeScale=0;Feed(0,0,0,1);Frames(30);Time.timeScale=1;Frames(40);Still(0,0,0,"stick leaked across pause");
        Feed(0,0);Feed(0,0,.17f,.9f);Check(b.Player.IsResolvingTurn,"analog stick did not start a roll");ReleaseAndSettle();Still(0,1,1,"stick axis not cardinalized");
        Feed(0,0,0,0,true);Feed(0,0);Still(0,0,0,"shoulder after analog roll");
        Feed(-1,0);bool sawFall=false;serial=b.Player.RewindSerial;
        for(int i=0;i<240;i++){Frame();sawFall|=b.Player.IsFalling;}
        Check(sawFall,"pad void input never entered fall");Still(0,0,0,"held D-pad did not settle safely after falling");
        Eq(b.Player.RewindSerial,serial+1,"held D-pad repeated the same fall after rewind");
        Feed(0,0);
        BoolLife("OnApplicationFocus",false);Feed(0,0);Feed(1,0);Frames(20);Still(0,0,0,"pad moved in the background");
        BoolLife("OnApplicationFocus",true);Frames(32);Still(0,0,0,"pad held on refocus moved the cube");Feed(0,0);
        BoolLife("OnApplicationPause",true);Feed(0,0);Feed(1,0);Frames(20);Still(0,0,0,"suspended app consumed pad");
        BoolLife("OnApplicationPause",false);Frames(32);Still(0,0,0,"held pad leaked after OS resume");
        BoolLife("OnApplicationPause",true);BoolLife("OnApplicationFocus",false);Feed(0,0);
        BoolLife("OnApplicationFocus",true);Feed(1,0);Frames(20);Still(0,0,0,"focus-alone resumed suspended pad");
        BoolLife("OnApplicationPause",false);Frames(30);Still(0,0,0,"overlapping focus and suspension leaked a direction");
        Gamepad.current=null;Frames(15);pad=new Gamepad();Gamepad.current=pad;Feed(1,0);Frames(60);Still(0,0,0,"replacement pad inherited previous latch");
        Feed(0,0);pad.enabled=false;Feed(1,0);Frames(40);Still(0,0,0,"disabled input device generated movement");
        pad.enabled=true;Frames(40);Still(0,0,0,"re-enabled hardware lost neutral guard");
        Feed(0,0);h.enabled=false;TestHost.Lifecycle(h,"OnDisable");Feed(1,0);Frames(30);Still(0,0,0,"disabled adapter sampled controls");
        h.enabled=true;TestHost.Lifecycle(h,"OnEnable");Frames(30);Still(0,0,0,"held direction leaked across component enable");
        // Replace the rig just as a gameplay scene reload does, but keep the device physically held.
        TestHost.Lifecycle(h,"OnDisable");Scene();Gamepad.current=pad;Frames(60);Still(0,0,0,"held pad leaked through scene rebuild");
        Feed(0,0);Feed(1,0);ReleaseAndSettle();Still(1,0,1,"before interrupted shoulder test");
        BoolLife("OnApplicationFocus",false);Feed(0,0,0,0,true);Still(1,0,1,"background shoulder undid the board");
        BoolLife("OnApplicationFocus",true);Feed(0,0,0,0,true);Still(1,0,1,"stale shoulder edge claimed an Undo on refocus");
        Feed(0,0);Feed(0,0,0,0,true);Still(0,0,0,"fresh post-focus shoulder failed");
        Feed(0,0);for(int i=1;i<=3;i++){Feed(1,0);Check(b.Player.IsResolvingTurn,"pad advance rejected before exit");ReleaseAndSettle();Still(i,0,i,"actual pad route");}
        Check(b.Manager.IsLevelComplete,"pad route failed to complete");Feed(-1,0,0,0,true);Frames(60);
        Still(3,0,3,"result accepted shoulder or direction");Eq(TestHost.ResultCount,1,"pad result duplicated");
    }
}
