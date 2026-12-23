using System;
using CubeShift.LevelDesign;

internal static partial class FinishTests
{
    internal static void ContactRun()
    {
        // Independent analytical disk-vs-panel oracle. Includes gaps/raised cells, tiny and large
        // cubes, printed-ink vertical separation, clipping at the outer radius and camera hold.
        Require(!FloorContactPatch.Clip(0,.5f,0,0,1,0,0,0,.96f,.96f,out _),"invalid size");
        Require(!FloorContactPatch.Clip(0,.5f,0,1,1,0,1,0,.96f,.96f,out _),"shadow painted on upper level");
        Require(!FloorContactPatch.Clip(0,3,0,1,1,0,0,0,.96f,.96f,out _),"far airborne shadow");
        var rnd=new Random(93281);int checkedRects=0,visible=0,max=0;
        for(int step=0;step<7000;step++)
        {
            float spacing=.4f+(float)rnd.NextDouble()*2.1f,cube=.24f+(float)rnd.NextDouble()*1.5f;
            float x=(float)(rnd.NextDouble()*6-3)*spacing,z=(float)(rnd.NextDouble()*6-3)*spacing;
            float h=(float)rnd.NextDouble()*1.4f*cube,y=h+cube/2;
            int nearestX=(int)MathF.Round(x/spacing),nearestZ=(int)MathF.Round(z/spacing),pieces=0;
            int pattern=step%3;
            for(int j=-3;j<=3;j++)for(int i=-3;i<=3;i++)
            {
                int tx=nearestX+i,tz=nearestZ+j;float cx=tx*spacing,cz=tz*spacing;
                if(pattern!=0 && ((tx*17+tz*23+100000)&3)==1)continue; // a real omitted floor
                float top=pattern==2&&((tx+tz+1000)%3==0)?spacing:0;
                float width=.96f*spacing,depth=.96f*spacing;bool ok=FloorContactPatch.Clip(x,y,z,cube,spacing,cx,top,cz,width,depth,out var p);
                checkedRects++;if(!ok)continue;visible++;pieces++;
                Require(Math.Abs(i)<=1&&Math.Abs(j)<=1,"9-receiver pool misses curled custom size");
                Require(p.Opacity>0&&p.Opacity<=.39f&&p.Right>p.Left&&p.Far>p.Near,"negative opacity/area");
                Require(p.Left>=cx-.455f*width-.00001f&&p.Right<=cx+.455f*width+.00001f &&
                    p.Near>=cz-.455f*depth-.00001f&&p.Far<=cz+.455f*depth+.00001f,"paint over bevel/void");
                Require(p.Height>top&&p.Height<top+.004f,"contact occludes printed floor pips");
                // At least some interior ink and no at/above-face clipping at the far edge.
                float qx=Math.Clamp(p.Cx,p.Left,p.Right),qz=Math.Clamp(p.Cz,p.Near,p.Far);
                double d2=((qx-p.Cx)*(qx-p.Cx)+(qz-p.Cz)*(qz-p.Cz))*p.ReciprocalRadius*p.ReciprocalRadius;
                Require(d2<=1.00001&&y-top>=cube*.46f,"impossible receiver");
            }
            max=Math.Max(max,pieces);
        }
        Require(visible>5000&&max<=9,"coverage pool");
        Require(FloorContactPatch.Clip(0,.5f,0,1,1,0,0,0,.96f,.96f,out var flat)&&
                FloorContactPatch.Clip(0,1,0,1,1,0,0,0,.96f,.96f,out var up)&&flat.Opacity>up.Opacity,
                "lift should weaken contact at rest");
        for(int n=0;n<1000;n++)FloorContactPatch.Clip(n%2,.7f,0,1,1,0,0,0,.96f,.96f,out _);
        var before=GC.GetAllocatedBytesForCurrentThread();int success=0;
        for(int n=0;n<50000;n++)if(FloorContactPatch.Clip(n%2,.7f,0,1,1,0,0,0,.96f,.96f,out _))success++;
        long allocated=GC.GetAllocatedBytesForCurrentThread()-before;
        Require(allocated==0&&success>0,"steady math allocates");
        Console.WriteLine($"PASS: contact geometry {checkedRects:N0} receiver samples across 7000 paths, {visible:N0} visible clips, max {max}/9; contact never paints across receiver bevel or above the cube. 50,000 steady clip calls: {allocated} managed bytes. Not a GPU frame test.");
    }
}
