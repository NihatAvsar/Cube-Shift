using System.Collections.Generic;
using V = System.Numerics.Vector3;

namespace CubeShift.LevelDesign
{
    /// <summary>A flat-topped ceramic tile, chamfered on twelve edges and eight corners.
    /// Colliders never use this shape: valid stepping and the full footprint remain unchanged.</summary>
    internal static class FloorSilhouette
    {
        internal readonly struct Triangle
        {
            internal readonly V A,B,C;
            internal Triangle(V a,V b,V c){A=a;B=b;C=c;}
        }
        // Real campaign tile is 0.96 × 0.20 × 0.96: this translates to cuts ~4.2 cm across,
        // 3 cm high. Central top stays large enough for the face pips and floor signs.
        private static readonly V Cut=new(.044f,.15f,.044f);
        internal static List<Triangle> Build()
        {
            var result=new List<Triangle>(44);
            // At a sign corner, one axis reaches the full half-size; the other two are inset.
            V P(int sx,int sy,int sz,int axis)
                => new(sx*(.5f-(axis==0?0:Cut.X)),sy*(.5f-(axis==1?0:Cut.Y)),sz*(.5f-(axis==2?0:Cut.Z)));
            V AxisP(int axis,int sign,int a,int b) => axis==0?P(sign,a,b,axis):axis==1?P(a,sign,b,axis):P(a,b,sign,axis);
            void Tri(V a,V b,V c)
            {
                // Center is at origin and shape is convex, so outward winding is unambiguous.
                result.Add(V.Dot(V.Cross(b-a,c-a),a+b+c)>0f?new(a,b,c):new(a,c,b));
            }
            void Quad(V a,V b,V c,V d){Tri(a,b,c);Tri(a,c,d);}
            for(int axis=0;axis<3;axis++)for(int side=-1;side<=1;side+=2)
                Quad(AxisP(axis,side,-1,-1),AxisP(axis,side,1,-1),AxisP(axis,side,1,1),AxisP(axis,side,-1,1));
            // Four parallel chamfers in each axis. No cell extends beyond +/- 0.5.
            for(int a=-1;a<=1;a+=2)for(int b=-1;b<=1;b+=2)
            {
                Quad(P(a,b,-1,0),P(a,b,1,0),P(a,b,1,1),P(a,b,-1,1));
                Quad(P(a,-1,b,0),P(a,1,b,0),P(a,1,b,2),P(a,-1,b,2));
                Quad(P(-1,a,b,1),P(1,a,b,1),P(1,a,b,2),P(-1,a,b,2));
            }
            for(int x=-1;x<=1;x+=2)for(int y=-1;y<=1;y+=2)for(int z=-1;z<=1;z+=2)
                Tri(P(x,y,z,0),P(x,y,z,1),P(x,y,z,2));
            return result;
        }
    }
}
