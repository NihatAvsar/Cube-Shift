using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Numerics;
using System.Text.RegularExpressions;
using CubeShift.Cameras;

internal static class BoardSurveyTests
{
    private static void Need(bool ok,string msg){if(!ok)throw new InvalidOperationException("Board survey: "+msg);}
    internal static void Run()
    {
        // Independent corners/eye projection; the production solver receives only intervals.
        // The 6:7:-6 offset is read from the real shared rig, rather than assuming a 45° tilt.
        string root=Directory.GetCurrentDirectory();
        while(!File.Exists(Path.Combine(root,"ProjectSettings/ProjectVersion.txt")))
        {
            var parent=Directory.GetParent(root);if(parent==null)throw new FileNotFoundException("Run from the Cube Shift checkout.");
            root=parent.FullName;
        }
        var math=CultureInfo.InvariantCulture;
        var rig=File.ReadAllText(Path.Combine(root,"Assets/Prefabs/CampaignRig.prefab"));
        var m=Regex.Match(rig,@"(?m)^  offset: \{x: ([\d.\-]+), y: ([\d.\-]+), z: ([\d.\-]+)\}");
        Need(m.Success,"shared follow camera offset");
        float R(int i)=>float.Parse(m.Groups[i].Value,math);
        var forward=Vector3.Normalize(new Vector3(-R(1),-R(2),-R(3)));
        var isometricRight=Vector3.Normalize(Vector3.Cross(Vector3.UnitY,forward));
        var isometricUp=Vector3.Cross(forward,isometricRight);
        int frames=0,points=0,playFrames=0,heldRooms=0,neighbors=0;double minUnit=double.MaxValue,starter=0;
        // physical screen W/H, cut-in L/R/B/T. Wide, 4:3, portrait, notches, asymmetric.
        var devices=new(int w,int h,int l,int r,int b,int t)[]{
            (1920,1080,0,0,0,0),(1280,800,0,0,0,0),(1024,768,0,0,0,0),(568,320,0,0,0,0),
            (844,390,47,12,21,0),(390,844,0,0,34,47),(320,568,0,0,0,0),(360,800,0,0,18,28),
            (1480,720,78,16,16,0),(720,720,12,8,32,50),(2560,1080,12,90,0,0)};
        for(int stage=1;stage<=50;stage++)
        {
            var raw=File.ReadAllText(Path.Combine(root,$"Assets/Levels/Level_{stage:00}.asset"));
            var matches=Regex.Matches(raw,@"(?m)^  - coordinate: \{x: (-?\d+), y: (-?\d+)\}\r?\n    tileType: (\d+)\r?\n    linkId: [^\n]*\n    heightLevel: (-?\d+)");
            var tilesize=Regex.Match(raw,@"(?m)^  tileSize: ([\d.]+)");Need(tilesize.Success,"size");
            float s=float.Parse(tilesize.Groups[1].Value,math);
            foreach(var axes in new[]{(isometricRight,isometricUp),(Vector3.UnitX,Vector3.UnitZ)})
            {
            var (right,up)=axes;
            var coords=new List<(double x,double y)>();var playable=new Dictionary<(int x,int z),int>();
            double xmin=double.MaxValue,xmax=double.MinValue,ymin=double.MaxValue,ymax=double.MinValue;
            foreach(Match b in matches)
            {
                int I(int i)=>int.Parse(b.Groups[i].Value,math); if(I(3)==0)continue;
                int h=I(4);playable[(I(1),I(2))]=h;
                foreach(var sx in new[]{-1,1}) foreach(var sy in new[]{-1,1}) foreach(var sz in new[]{-1,1})
                {
                    var p=new Vector3((I(1)+sx*.53f)*s,sy<0?Math.Min(-.33f,h*s-.33f):h*s+1.15f,(I(2)+sz*.53f)*s);
                    var x=Vector3.Dot(p,right);var y=Vector3.Dot(p,up);
                    coords.Add((x,y));xmin=Math.Min(xmin,x);xmax=Math.Max(xmax,x);ymin=Math.Min(ymin,y);ymax=Math.Max(ymax,y);
                }
            }
            Need(coords.Count>0,"parsed level "+stage);
            foreach(var d in devices)
            {
                double a=(double)d.w/d.h, sw=d.w-d.l-d.r,sh=d.h-d.b-d.t;
                bool compact=sw/sh<1.26;
                double scale=Math.Min(sw/(compact?360:860),sh/(compact?580:500));
                double l=(d.l+8*scale)/d.w,r=1-(d.r+8*scale)/d.w,
                       b=(d.b+56*scale)/d.h,t=1-(d.t+60*scale)/d.h;
                Need(BoardSurveyFit.TrySolve(xmin,xmax,ymin,ymax,a,l,r,b,t,out var fit),"valid fit "+stage);
                foreach(var v in coords)
                {
                    double u=.5+(v.x-fit.X)/(2*fit.Size*a),h=.5+(v.y-fit.Y)/(2*fit.Size);
                    if(u<l||u>r||h<b||h>t)throw new Exception($"Occluded stage {stage} on {d.w}x{d.h}: {u},{h}");
                    points++;
                }
                frames++;
                if(axes.Item1!=isometricRight)continue;
                foreach(bool pad in new[]{false,true})
                {
                    double left=(d.l+12*scale)/d.w,rightLimit=1-(d.r+12*scale)/d.w,
                        bottom=(d.b+(pad?156:59)*scale)/d.h,top=1-(d.t+165*scale)/d.h;
                    Need(PlayFrameChoice.TryChoose(xmin,xmax,ymin,ymax,a,left,rightLimit,bottom,top,s,d.h,9.5,out var chosen),"play framing");
                    double unit=d.h*s/(2*chosen.Size);minUnit=Math.Min(minUnit,unit);
                    if(stage==1 && d.w==568 && pad)starter=unit;
                    Need(unit>=24.999,"tile-unit readable");
                    if(chosen.FixedRoom)
                    {
                        foreach(var v in coords)
                        {
                            double u=.5+(v.x-chosen.X)/(2*chosen.Size*a),hv=.5+(v.y-chosen.Y)/(2*chosen.Size);
                            if(u<left||u>rightLimit||hv<bottom||hv>top)throw new Exception("Small room clipped by controls "+stage);
                        }
                        heldRooms++;
                    }
                    else foreach(var entry in playable)
                    {
                        var (x0,z0)=entry.Key;int h0=entry.Value;
                        var cubeCentre=new Vector3(x0*s,h0*s+.5f,z0*s);
                        foreach(var jump in new[]{(0,0),(0,1),(1,0),(0,-1),(-1,0)})
                        {
                            var x=x0+jump.Item1;var z=z0+jump.Item2;
                            if(!playable.TryGetValue((x,z),out int ht)||Math.Abs(ht-h0)>1)continue;
                            foreach(float xx in new[]{-.52f,.52f})foreach(float zz in new[]{-.52f,.52f})
                            {
                                // Settled neighbour's TOP surface. Bottoms of deep support pillars need not fit a play camera.
                                var v=new Vector3((x+xx)*s,ht*s+.01f,(z+zz)*s)-cubeCentre;
                                if(Math.Abs(Vector3.Dot(v,right))+chosen.RestX>chosen.HalfX+1e-5 ||
                                   Math.Abs(Vector3.Dot(v,up))+chosen.RestY>chosen.HalfY+1e-5)
                                    throw new Exception($"Neighbour hidden on {stage} / {d.w}×{d.h} pad {pad} location {entry.Key} offset {jump}");
                                neighbors++;
                            }
                        }
                    }
                    playFrames++;
                }
            }
            }
        }
        Need(!BoardSurveyFit.TrySolve(-1,1,-1,1,0,0,1,0,1,out _),"zero aspect");
        Need(!BoardSurveyFit.TrySolve(-1,1,-1,1,1,0,0,0,1,out _),"zero width");
        Need(!BoardSurveyFit.TrySolve(double.NaN,1,-1,1,1,0,1,0,1,out _),"nonfinite");
        Need(!BoardSurveyFit.TrySolve(5,1,-1,1,1,0,1,0,1,out _),"inverted board");
        Need(BoardSurveyFit.TrySolve(1,1,1,1,1,0,1,0,1,out var single)&&single.Size>0,"degenerate width and height safe");
        Need(starter>30 && heldRooms>25 && playFrames==1100,"real small and large play coverage");
        Console.WriteLine($"PASS: {playFrames} ordinary play frames, {heldRooms} completely stationary boards, {neighbors} adjacent surface projections with reduced-motion drift; minimum {minUnit:F1}px per tile-unit, starter {starter:F1}px at 568×320 with pad (original 16.8px).");
        Console.WriteLine($"PASS: {frames} surveyed camera/handset frames and {points} projected authored geometry corners inside the cutout-aware overlay-safe rectangle (no graphics simulation).");
    }
}
