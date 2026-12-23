using System;

namespace CubeShift.LevelDesign
{
    /// <summary>Intersect a soft contact print with one real, horizontal receiver. No engine state.</summary>
    internal readonly struct FloorContactPatch
    {
        internal readonly float Left,Right,Near,Far,Height,Cx,Cz,ReciprocalRadius,Opacity;
        private FloorContactPatch(float l,float r,float n,float f,float y,float x,float z,float radius,float opacity)
        {Left=l;Right=r;Near=n;Far=f;Height=y;Cx=x;Cz=z;ReciprocalRadius=1f/radius;Opacity=opacity;}

        internal static bool Clip(float x,float y,float z,float cubeSize,float spacing,
            float tileX,float top,float tileZ,float width,float depth,out FloorContactPatch patch)
        {
            patch=default;
            if(!(cubeSize>0f&&spacing>0f&&width>0f&&depth>0f))return false;
            float h=y-top-cubeSize*.5f;
            // A floor above the cube is never a receiver. Let a high airborne cube fade away.
            if(h < -.035f*cubeSize || h>=1.3f*cubeSize)return false;
            h=Math.Max(0f,h);float heightFactor=h/(1.3f*cubeSize);
            float r=Math.Min(.94f*spacing,cubeSize*(.76f+.20f*heightFactor));
            float drift=Math.Min(cubeSize,spacing);
            float cx=x+.045f*drift,cz=z-.025f*drift; // small consistent oblique penumbra
            float l=Math.Max(tileX-.455f*width,cx-r),right=Math.Min(tileX+.455f*width,cx+r);
            float n=Math.Max(tileZ-.455f*depth,cz-r),f=Math.Min(tileZ+.455f*depth,cz+r);
            if(!(right>l&&f>n))return false;
            // Circle-vs-rect prevents activating a diagonal receiver touched only by its bounding box.
            float dx=Math.Max(l-cx,Math.Max(0f,cx-right)),dz=Math.Max(n-cz,Math.Max(0f,cz-f));
            if(dx*dx+dz*dz>=r*r)return false;
            float alpha=.39f*(1f-heightFactor)*(1f-heightFactor);
            if(alpha<.006f)return false;
            patch=new(l,right,n,f,top+.0013f,cx,cz,r,alpha);return true;
        }
    }
}
