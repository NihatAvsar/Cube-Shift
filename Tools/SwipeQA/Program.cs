using System;
using CubeShift.Core;
using Choice=CubeShift.Core.ProjectedSwipePolicy.Choice;

internal static class Program
{
    private static int assertions;
    private static void Check(bool ok,string reason)
    {
        if(!ok)throw new InvalidOperationException(reason);
        assertions++;
    }
    private static double UnitX(double t)=>Math.Cos(t);
    private static double UnitY(double t)=>Math.Sin(t);
    private static double Angle(double a,double b)=>Math.Acos(Math.Clamp(Math.Cos(a-b),-1.0,1.0));

    private static int CheckPeekOwnership()
    {
        var latch=new SurveyPeekLatch();
        usingChoiceCheck();
        void usingChoiceCheck()
        {
            var N=SurveyPeekLatch.Action.None;var O=SurveyPeekLatch.Action.Open;
            var R=SurveyPeekLatch.Action.Release;var I=SurveyPeekLatch.Action.Interrupted;
            Check(latch.Read(1,true,true,2,false,false)==N,"held/reloaded Tab opened without neutral");
            Check(latch.Read(1,false,false,2,false,false)==N,"neutral is not an action");
            Check(latch.Read(1,false,false,2,true,true)==O && latch.Owner==SurveyPeekLatch.Origin.Controller,"fresh RB did not own peek");
            Check(latch.Read(1,true,true,2,true,false)==N && latch.Owner==SurveyPeekLatch.Origin.Controller,"foreign Tab stole RB ownership");
            Check(latch.Read(1,true,false,2,false,false)==R,"RB release didn't close only its own peek");
            Check(latch.Read(1,true,true,2,false,false)==N,"foreign held key reopened after owner release");
            latch.Read(1,false,false,2,false,false);
            Check(latch.Read(1,true,true,2,true,true)==O && latch.Owner==SurveyPeekLatch.Origin.Keyboard,"simultaneous edge priority not deterministic");
            Check(latch.Read(1,true,false,7,true,true)==N && latch.Owner==SurveyPeekLatch.Origin.Keyboard,"nonowner hot swap interrupted keyboard");
            Check(latch.Read(3,true,true,7,true,false)==I && latch.Owner==SurveyPeekLatch.Origin.None,"owner hot swap failed to interrupt");
            Check(latch.Read(3,true,true,7,true,true)==N,"hot-swap held sample reactivated");
            latch.Read(3,false,false,7,false,false);
            Check(latch.Read(3,false,false,7,true,true)==O,"neutralized hot-swap did not permit a fresh edge");
            latch.Reset();
            Check(latch.Read(3,false,false,7,true,true)==N,"focus/scene reset kept stale ownership or activation");
            latch.Read(3,false,false,7,false,false);
            Check(latch.Read(3,false,false,7,true,true)==O,"fresh edge after focus neutral lost");
            Check(latch.Read(3,false,false,0,true,true)==I,"owner disappearing wasn't handled");
        }
        var random=new Random(334455);int cases=20_000;
        for(int n=0;n<cases;n++)
        {
            latch.Reset();
            bool keys=random.Next(2)==0;int key=random.Next(1,1000),pad=random.Next(1001,3000);
            latch.Read(key,false,false,pad,false,false);
            Check(latch.Read(key,keys,keys,pad,!keys,!keys)==SurveyPeekLatch.Action.Open,"fresh neutral owner");
            for(int h=0;h<3;h++)
                Check(latch.Read(key,true,h==0,pad,true,h==0)==SurveyPeekLatch.Action.None,"held/foreign edge cannot open or transfer a second peek");
            int mode=random.Next(3);
            if(mode==0)
                Check(latch.Read(key,!keys,false,pad,keys,false)==SurveyPeekLatch.Action.Release,"owner release in simultaneous hold");
            else if(mode==1)
                Check(latch.Read(keys?key+3001:key,true,false,keys?pad:pad+3001,true,false)==SurveyPeekLatch.Action.Interrupted,"owner hot swap");
            else latch.Reset();
            Check(latch.Owner==SurveyPeekLatch.Origin.None,"terminated owner leaked");
            Check(latch.Read(key,true,true,pad,true,true)==SurveyPeekLatch.Action.None,"stale buttons reopened after exit/interruption");
        }
        return cases;
    }

    public static int Main()
    {
        const double threshold=12;
        Check(ProjectedSwipePolicy.Pick(100,1,0,0,0,10,threshold)==Choice.InvalidProjection,"No projected X");
        Check(ProjectedSwipePolicy.Pick(100,1,12,0,16,.5,threshold)==Choice.InvalidProjection,"Degenerate almost side-on camera");
        Check(ProjectedSwipePolicy.Pick(100,1,double.NaN,0,0,10,threshold)==Choice.InvalidProjection,"NaN screen axis");
        Check(ProjectedSwipePolicy.Pick(double.PositiveInfinity,0,10,0,0,10,threshold)==Choice.NoDirection,"nonfinite finger sample");
        Check(ProjectedSwipePolicy.Pick(6,7,10,0,0,10,threshold)==Choice.NoDirection,"short gesture");
        Check(ProjectedSwipePolicy.Pick(100,100,10,0,0,10,threshold)==Choice.NoDirection,"diagonal ambiguity");
        Check(ProjectedSwipePolicy.Pick(100,99,30,0,0,20,threshold)==Choice.NoDirection,"sub-degree diagonal jitter");
        Check(ProjectedSwipePolicy.Pick(100,0,1,0,0,1000,threshold)==Choice.PositiveX,"same direction despite unequal projected lengths");
        Check(ProjectedSwipePolicy.Pick(0,-100,1000,0,0,1,threshold)==Choice.NegativeZ,"signed short projected axis");
        Check(ProjectedSwipePolicy.Deadzone(1080,254,55)==40,"known four millimetres");
        Check(ProjectedSwipePolicy.Deadzone(390,0,37)==37 && ProjectedSwipePolicy.Deadzone(390,5000,37)==37,"implausible/unknown DPI fallback");
        Check(ProjectedSwipePolicy.Deadzone(320,500,55)<=320*.12+.000001,"short viewport cap");

        // Independent oracle compares angular distances to the four signed axes. Camera rotation,
        // asymmetric projected lengths, reflection, viewport size, and finger distance all vary.
        var random=new Random(20261223);
        int cases=100_000,ambiguous=0,shortSwipes=0;
        for(int i=0;i<cases;i++)
        {
            double ax=random.NextDouble()*Math.PI*2;
            double sep=(.16+random.NextDouble()*(Math.PI-.32))*(random.Next(2)==0?1:-1);
            double az=ax+sep;
            double lengthX=.51+random.NextDouble()*3000,lengthZ=.51+random.NextDouble()*3000;
            double viewport=150+random.NextDouble()*5000,dpi=60+random.NextDouble()*900;
            double deadzone=ProjectedSwipePolicy.Deadzone(viewport,dpi,55);
            double dxAngle=random.NextDouble()*Math.PI*2, len=random.NextDouble()*500;
            double[] options={ax,ax+Math.PI,az,az+Math.PI};
            double[] distances={Angle(dxAngle,options[0]),Angle(dxAngle,options[1]),Angle(dxAngle,options[2]),Angle(dxAngle,options[3])};
            int winner=0,runner=-1;
            for(int j=1;j<4;j++)if(distances[j]<distances[winner])winner=j;
            for(int j=0;j<4;j++)if(j!=winner&&(runner<0||distances[j]<distances[runner]))runner=j;
            Choice[] results={Choice.PositiveX,Choice.NegativeX,Choice.PositiveZ,Choice.NegativeZ};
            bool tied=distances[runner]-distances[winner]<Math.PI/60;
            Choice expected=len<deadzone||tied?Choice.NoDirection:results[winner];
            if(len<deadzone)shortSwipes++;else if(tied)ambiguous++;
            Choice got=ProjectedSwipePolicy.Pick(UnitX(dxAngle)*len,UnitY(dxAngle)*len,
                UnitX(ax)*lengthX,UnitY(ax)*lengthX,UnitX(az)*lengthZ,UnitY(az)*lengthZ,deadzone);
            Check(got==expected,"signed nearest projected axis mismatch at sample "+i);

            // Exact cardinal intentions never change across perspective scale, scene orientation or reflection.
            Check(ProjectedSwipePolicy.Pick(UnitX(ax)*500,UnitY(ax)*500,
                UnitX(ax)*lengthX,UnitY(ax)*lengthX,UnitX(az)*lengthZ,UnitY(az)*lengthZ,12)==Choice.PositiveX,"exact +X projection "+i);
        }
        int peeks=CheckPeekOwnership();
        Console.WriteLine($"PASS {assertions} assertions, {cases:N0} deterministic arbitrary projections; {ambiguous:N0} diagonal dead bands, {shortSwipes:N0} short swipes rejected; {peeks:N0} deterministic fresh-edge survey ownership cycles.");
        return 0;
    }
}
