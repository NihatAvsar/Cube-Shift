using System;
using System.Collections.Generic;
using System.Linq;
using CubeShift.LevelDesign;
using V=System.Numerics.Vector3;

internal static partial class FinishTests
{
    private static void Require(bool value,string message){if(!value)throw new InvalidOperationException("Floor finish: "+message);}
    internal static void Run()
    {
        var geometry=FloorSilhouette.Build();
        Require(geometry.Count==44,"tessellation budget");
        int normalFamilies;double baseVolume=0;
        var vertices=new HashSet<V>();var edges=new Dictionary<(V,V),int>();var oriented=new Dictionary<(V,V),int>();
        var normals=new HashSet<(int,int,int)>();
        int Compare(V a,V b){int n=a.X.CompareTo(b.X);if(n!=0)return n;n=a.Y.CompareTo(b.Y);return n!=0?n:a.Z.CompareTo(b.Z);}
        void Edge(V a,V b){
            var key=Compare(a,b)<0?(a,b):(b,a);edges[key]=edges.GetValueOrDefault(key)+1;oriented[key]=oriented.GetValueOrDefault(key)+(Compare(a,b)<0?1:-1);}
        foreach(var t in geometry)
        {
            foreach(var p in new[]{t.A,t.B,t.C}){
                vertices.Add(p);Require(MathF.Abs(p.X)<=.5f&&MathF.Abs(p.Y)<=.5f&&MathF.Abs(p.Z)<=.5f,"outside original collider");}
            V n=V.Cross(t.B-t.A,t.C-t.A);Require(n.LengthSquared()>.00000001f&&V.Dot(n,t.A+t.B+t.C)>0,"inverted/degenerated triangle");
            // Every other point must be inside every face plane (single closed convex shell).
            foreach(var f in geometry)Require(V.Dot(n,f.A-t.A)<.000001f,"nonconvex face");
            n=V.Normalize(n);normals.Add(((int)MathF.Round(n.X*1000),(int)MathF.Round(n.Y*1000),(int)MathF.Round(n.Z*1000)));
            Edge(t.A,t.B);Edge(t.B,t.C);Edge(t.C,t.A);baseVolume+=V.Dot(t.A,V.Cross(t.B,t.C))/6.0;
        }
        normalFamilies=normals.Count;Require(normalFamilies==26&&vertices.Count==24,"surface has wrong bevel topology");
        Require(edges.All(e=>e.Value==2&&oriented[e.Key]==0),"edge seam/twist");
        Require(vertices.Min(p=>p.X)==-.5f&&vertices.Max(p=>p.X)==.5f&&vertices.Min(p=>p.Y)==-.5f&&vertices.Max(p=>p.Y)==.5f
            &&vertices.Min(p=>p.Z)==-.5f&&vertices.Max(p=>p.Z)==.5f,"footprint endpoints changed");
        Require(baseVolume>.96&&baseVolume<1,"finish should cut corners, not shrink the whole object");
        double area=0;foreach(var t in geometry)if(t.A.Y==.5f&&t.B.Y==.5f&&t.C.Y==.5f)area+=V.Cross(t.B-t.A,t.C-t.A).Length()/2;
        Require(area>.82,"symbol and stable landing plane too narrow");
        Console.WriteLine($"PASS: one cached 44-triangle floor, {normalFamilies} flat bevel/face normals, {vertices.Count} welded positions, {edges.Count} twice-closed edges; {baseVolume*100:F2}% box volume retained; central flat top {area*100:F1}% of panel. No GPU rendering claimed.");
    }
}
