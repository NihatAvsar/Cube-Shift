using System;
using CubeShift.Core;

internal static class GamepadPolicyTests
{
    private static int checks;
    private static void Check(bool ok, string label) { checks++; if (!ok) throw new InvalidOperationException("Gamepad: "+label); }
    private static bool Sample(GamepadGridPolicy p,float x,float y,bool digital,float t,bool ready,int ex,int ey)
    {
        bool r=p.TryDirection(x,y,digital,t,ready,out int dx,out int dy);
        return r==(ex!=0||ey!=0) && dx==ex && dy==ey;
    }
    internal static int Run()
    {
        var p=new GamepadGridPolicy();
        Check(Sample(p,1,0,true,0,true,0,0),"held on scene start ignored");
        Check(Sample(p,.31f,0,false,.1f,true,0,0),"must release to inner deadzone");
        Check(Sample(p,0,0,false,.2f,true,0,0),"neutral gate released");
        Check(Sample(p,.55f,.51f,false,.3f,true,0,0),"deadzone cannot start a new roll");
        Check(Sample(p,.58f,.51f,false,.4f,true,1,0),"horizontal roll"); p.Consumed(true,.4f);
        Check(Sample(p,.60f,.70f,false,.70f,true,0,0),"diagonal wobble and hold delay");
        Check(Sample(p,.60f,.70f,false,.76f,true,1,0),"cross-axis hysteresis");
        p.Consumed(true,.76f);
        Check(Sample(p,.51f,.93f,false,.77f,true,0,1),"deliberate perpendicular turn is immediate");
        p.Consumed(true,.77f);
        Check(Sample(p,0,-1,true,.8f,true,0,-1),"reverse is deliberate and immediate");
        p.Consumed(false,.8f);
        Check(Sample(p,0,-1,true,1.1f,true,0,0),"rejected direction throttled");
        Check(Sample(p,0,-1,true,1.13f,true,0,-1),"rejected direction may retry");p.Consumed(true,1.13f);
        Check(Sample(p,0,-1,true,1.32f,false,0,0),"no move during animation");
        Check(Sample(p,0,-1,true,1.34f,true,0,-1),"held move resumes when ready");
        p.RequireNeutral();
        Check(Sample(p,0,-1,true,1.36f,true,0,0),"held after rewind/focus/hotplug ignored");
        Check(Sample(p,0,0,true,1.37f,true,0,0),"release after interruption");
        Check(Sample(p,-1,-1,true,1.38f,true,0,-1),"neutral diagonal tie is deterministic");
        Check(Sample(p,-1,0,true,1.39f,true,-1,0),"physical west");
        Check(Sample(p,-1,1,true,1.40f,true,-1,0),"existing cardinal wins a digital tie");
        Check(Sample(p,-.7f,1,true,1.41f,true,0,1),"stronger digital axis wins");
        foreach(var v in new[]{float.NaN,float.PositiveInfinity,float.NegativeInfinity})
        {
            Check(Sample(p,v,0,false,2,true,0,0),"invalid horizontal");
            Check(Sample(p,1,0,false,3,true,0,0),"invalid input rearms guard");
            Check(Sample(p,0,0,false,4,true,0,0),"neutral after invalid input");
            Check(Sample(p,.9f,v,false,5,true,0,0),"invalid vertical");
            Check(Sample(p,0,0,false,6,true,0,0),"neutral after invalid vertical");
            Check(Sample(p,1,0,true,v,true,0,0),"invalid clock");
        }
        // Deterministic input traces sampled at frame intervals from 4 ms to 180 ms.
        // The magnitude/direction checks are invariants, not a reimplementation of hysteresis.
        uint rng=145912093u;
        uint Next(){ rng=unchecked(rng*1664525u+1013904223u);return rng; }
        float time=10f; bool guard=false;
        int consumed=0,neutralBlocks=0;
        for(int i=0;i<100000;i++)
        {
            uint bits=Next();
            float x=((int)(Next()%201u)-100)*.01f, y=((int)(Next()%201u)-100)*.01f;
            bool digital=(bits&2)!=0,ready=(bits&7)!=0;
            if(i%77==0){p.RequireNeutral();guard=true;}
            time+=.004f+.001f*(Next()%177u);
            if(Math.Max(Math.Abs(x),Math.Abs(y))<=.30f)guard=false;
            bool send=p.TryDirection(x,y,digital,time,ready,out int dx,out int dy);
            if(guard)neutralBlocks++;
            if(send)
            {
                if(!ready||guard||Math.Abs(dx)+Math.Abs(dy)!=1||dx!=0 && dx!=Math.Sign(x)||dy!=0&&dy!=Math.Sign(y))
                    throw new InvalidOperationException("Invalid cardinal or edge guard at sample "+i);
                p.Consumed((bits&32)!=0,time); consumed++;
            }
            else if(dx!=0||dy!=0)throw new InvalidOperationException("Leaked intent during blocked sample "+i);
        }
        Check(consumed>15000 && neutralBlocks>1000,"stress covers actual moves and guarded samples");
        // Frame hot path is pure arithmetic; a repeated, warmed-up sequence should allocate nothing.
        p.RequireNeutral(); p.TryDirection(0,0,true,0,true,out _,out _);
        long memory=GC.GetAllocatedBytesForCurrentThread();
        for(int i=0;i<10000;i++)
            if(p.TryDirection(1f,0f,true,i,true,out _,out _))p.Consumed(true,i);
        Check(GC.GetAllocatedBytesForCurrentThread()-memory==0,"zero managed allocations in steady hold");
        Console.WriteLine($"PASS: {checks} controller checks and 100,000 stick/D-pad samples ({consumed} intents, {neutralBlocks} guarded) against the production input policy.");
        return checks;
    }
}
