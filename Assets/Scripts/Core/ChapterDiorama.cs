using System;
using System.Collections.Generic;
using NVec=System.Numerics.Vector3;

namespace CubeShift.Core
{
    /// <summary>Five small original, opaque stage sets. Each is a two-ink relief outside
    /// the play grid on the far side of the isometric view. No physics, particles, ticking,
    /// random seeds or walkable impostors; chunks merge into the two existing trim batches.</summary>
    internal static class ChapterDiorama
    {
        internal readonly struct Face
        {
            internal readonly NVec A,B,C,N;
            internal Face(NVec a,NVec b,NVec c,NVec n){A=a;B=b;C=c;N=n;}
        }
        internal sealed class Geometry
        {
            internal readonly List<Face> Structure=new(500),Accent=new(350);
        }
        private readonly struct Dot
        {
            internal readonly float X,Y;
            internal Dot(float x,float y){X=x;Y=y;}
        }
        private sealed class Relief
        {
            private readonly Geometry into;
            private readonly NVec anchor;
            private readonly float scale;
            private static readonly NVec Across=new(.70710678f,0,.70710678f), Toward=new(.70710678f,0,-.70710678f);
            internal Relief(Geometry output,float x,float z,float s){into=output;anchor=new(x,-2.25f*s,z);scale=s;}
            private NVec P(Dot v,float z)=>anchor+(Across*v.X+NVec.UnitY*v.Y+Toward*z)*scale;
            private static void Tri(List<Face> list,NVec a,NVec b,NVec c,NVec outward)
            {
                NVec n=NVec.Cross(b-a,c-a);float len=n.Length();
                if(len<.0000001f)return;
                if(NVec.Dot(n,outward)<0f){(b,c)=(c,b);n=-n;}
                list.Add(new Face(a,b,c,n/len));
            }
            private void Extrude(Dot[] shape,float front,float depth,bool ink)
            {
                var intoList=ink?into.Accent:into.Structure;
                float cx=0,cy=0;foreach(var p in shape){cx+=p.X;cy+=p.Y;}
                var mid=new Dot(cx/shape.Length,cy/shape.Length);
                var a0=P(mid,front);var b0=P(mid,front-depth);
                for(int i=0;i<shape.Length;i++)
                {
                    var l=shape[i];var r=shape[(i+1)%shape.Length];
                    var lf=P(l,front);var rf=P(r,front);var lb=P(l,front-depth);var rb=P(r,front-depth);
                    Tri(intoList,a0,lf,rf,Toward);Tri(intoList,b0,rb,lb,-Toward);
                    var axis=(lf+rf)*.5f-a0;
                    Tri(intoList,rf,lf,lb,axis);Tri(intoList,rf,lb,rb,axis);
                }
            }
            internal void Beam(float x,float y,float xx,float yy,float thickness,float front=.05f,float depth=.14f,bool ink=false)
            {
                float dx=xx-x,dy=yy-y;
                float ratio=thickness*.5f/(float)Math.Sqrt(dx*dx+dy*dy);
                float rx=-dy*ratio,ry=dx*ratio;
                Extrude(new[]{new Dot(x+rx,y+ry),new Dot(xx+rx,yy+ry),new Dot(xx-rx,yy-ry),new Dot(x-rx,y-ry)},front,depth,ink);
            }
            internal void Lens(float x,float y,float width,float height,int sides,float front,bool ink,float phase=0,bool teeth=false)
            {
                var p=new Dot[sides];for(int i=0;i<sides;i++)
                {
                    double t=phase+Math.PI*2*i/sides;
                    float r=teeth && i%4>=2?.82f:1f;
                    p[i]=new Dot(x+r*width*(float)Math.Cos(t),y+r*height*(float)Math.Sin(t));
                }
                Extrude(p,front,.12f,ink);
            }
            internal void OpenArc(float x,float y,float radius,int sides,int from,int through,float thickness,float front,bool ink)
            {
                for(int i=from;i<through;i++)
                {
                    double t=i*2*Math.PI/sides,s=(i+1)*2*Math.PI/sides;
                    Beam(x+radius*(float)Math.Cos(t),y+radius*(float)Math.Sin(t),
                        x+radius*(float)Math.Cos(s),y+radius*(float)Math.Sin(s),thickness,front,.08f,ink);
                }
            }
        }

        internal static Geometry Build(int chapter,float minX,float maxX,float minZ,float maxZ,float tileSize)
        {
            var g=new Geometry();
            if(tileSize<=0 || float.IsNaN(tileSize)||float.IsInfinity(tileSize) || maxX<minX || maxZ<minZ)return g;
            // Back-left and back-right relative to the fixed play camera. The model tests
            // every triangle against every board's expanded bounds to prevent overlap.
            var a=new Relief(g,minX-2.9f*tileSize,minZ+(maxZ-minZ)*.69f,tileSize);
            var b=new Relief(g,minX+(maxX-minX)*.73f,maxZ+3.0f*tileSize,tileSize*.8f);
            switch(Math.Max(0,Math.Min(chapter,4)))
            {
                case 0: // Relay yard: combs of porcelain insulators on a low crossbar.
                    foreach(var rail in new[]{a,b})
                    {
                        rail.Beam(-1.05f,.35f,1.05f,.35f,.19f);
                        for(int n=-1;n<=1;n++)
                        {
                            float x=n*.70f,h=n==0?2.42f:1.95f;
                            rail.Beam(x,.25f,x,h,.14f);
                            for(int j=0;j<3;j++)rail.Beam(x-.20f,h-.19f*j,x+.20f,h-.19f*j,.105f,.10f,.13f,j!=1);
                            rail.Lens(x,h+.1f,.095f,.13f,6,.1f,true);
                        }
                    }
                    break;
                case 1: // Switchworks: meshing, motionless flywheels with inset hubs.
                    foreach(var kit in new[]{a,b})
                    {
                        kit.Beam(-.85f,.22f,.84f,.22f,.20f);
                        kit.Beam(-.66f,.22f,-.45f,1.6f,.18f);kit.Beam(.7f,.22f,.60f,1.04f,.18f);
                        kit.Lens(-.42f,1.57f,.79f,.79f,32,.13f,false,0,true);
                        kit.Lens(.63f,1.1f,.49f,.49f,24,.15f,false,.15f,true);
                        kit.OpenArc(-.42f,1.57f,.53f,12,1,10,.065f,.22f,true);
                        kit.Lens(-.42f,1.57f,.14f,.14f,8,.24f,true);kit.Lens(.63f,1.1f,.16f,.16f,8,.24f,true);
                    }
                    break;
                case 2: // Prism exchange: faceted suspended diamonds between slim pylons.
                    foreach(var rack in new[]{a,b})
                    {
                        rack.Beam(-.88f,.2f,-.88f,2.0f,.10f);rack.Beam(.88f,.2f,.88f,2.0f,.10f);
                        rack.Beam(-.88f,2.0f,0,2.57f,.11f);rack.Beam(0,2.57f,.88f,2.0f,.11f);
                        rack.Lens(0,1.44f,.57f,.92f,4,.14f,false);
                        rack.Beam(0,.52f,.20f,1.44f,.051f,.21f,.07f,true);
                        rack.Beam(.20f,1.44f,0,2.36f,.051f,.21f,.07f,true);
                        rack.Beam(-.57f,1.44f,.57f,1.44f,.04f,.21f,.07f,true);
                    }
                    break;
                case 3: // Glassway: an arcade of open, chamfered lancet frames (no panes/overdraw).
                    foreach(var hall in new[]{a,b})
                    {
                        for(int n=-1;n<=1;n++)
                        {
                            float x=n*.68f,h=n==0?2.55f:2.07f;
                            hall.Beam(x-.28f,.1f,x-.28f,h-.48f,.075f);
                            hall.Beam(x-.28f,h-.48f,x,h,.075f,.11f,.09f,true);
                            hall.Beam(x,h,x+.28f,h-.48f,.075f,.11f,.09f,true);
                            hall.Beam(x+.28f,h-.48f,x+.28f,.1f,.075f);
                            hall.Beam(x-.27f,.62f,x+.27f,.62f,.07f);
                        }
                    }
                    break;
                default: // Last Light: an observatory beacon within a broken radial halo.
                    foreach(var tower in new[]{a,b})
                    {
                        tower.Beam(-.68f,.16f,0,1.74f,.16f);tower.Beam(.68f,.16f,0,1.74f,.16f);
                        tower.Beam(-.42f,.76f,.42f,.76f,.095f);
                        tower.OpenArc(0,1.93f,.74f,16,2,14,.105f,.10f,false);
                        tower.OpenArc(0,1.93f,.91f,16,1,5,.07f,.16f,true);
                        tower.OpenArc(0,1.93f,.91f,16,9,13,.07f,.16f,true);
                        tower.Lens(0,1.95f,.16f,.30f,6,.19f,true);
                    }
                    break;
            }
            return g;
        }
    }
}
