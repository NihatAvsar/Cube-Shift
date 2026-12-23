using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Text;
using CubeShift.Core;

internal static class SceneryTests
{
    // Production mesh source, projected independently. This sheet is not a GPU image.
    static readonly string[] Names={"Röle Sahası","Anahtar Atölyesi","Prizma Kavşağı","Cam Geçit","Son Işık"};
    static readonly string[] Inks={"#6de7d2","#f6c075","#b9abff","#85cafa","#ffa5a3"};
    static readonly string[] Nyt={"#112328","#251f19","#1f1a2a","#13222d","#271a22"};
    static readonly string[] Tags={"01 — 10","11 — 20","21 — 30","31 — 40","41 — 50"};
    static readonly Vector3 Eye=Vector3.Normalize(new Vector3(6,7,-6));
    static readonly Vector3 Right=Vector3.Normalize(Vector3.Cross(Vector3.UnitY,-Eye));
    static readonly Vector3 Up=Vector3.Cross(-Eye,Right);
    static string F(float n)=>n.ToString("0.##",CultureInfo.InvariantCulture);
    static string V(Vector3 v)=>F(v.X)+","+F(v.Y);
    static void Gate(bool ok,string msg){if(!ok) throw new Exception("Stage set: "+msg);}
    internal static void Run(string[] args)
    {
        var frames=new List<(int chapter,ChapterDiorama.Geometry geo)>();var shapes=new HashSet<int>();
        int faces=0;
        // Includes compressed and expanded asset-grid units to catch model index/winding,
        // not just source-specific normal axes. It cannot measure a device draw call.
        for(int chapter=0;chapter<5;chapter++)
        for(int width=2;width<=10;width++)
        for(int height=2;height<=9;height++)
        foreach(float size in new[]{.75f,1f,1.85f})
        {
            float xMin=-3*size,xMax=xMin+(width-1)*size,zMin=-2*size,zMax=zMin+(height-1)*size;
            var g=ChapterDiorama.Build(chapter,xMin,xMax,zMin,zMax,size);
            int count=g.Structure.Count+g.Accent.Count;
            Gate(count>60 && count<=1500 && g.Accent.Count>0,"bounded batches, structure and accent");
            foreach(var mesh in new[]{g.Structure,g.Accent}) foreach(var f in mesh)
            {
                var n=Vector3.Cross(f.B-f.A,f.C-f.A);
                Gate(float.IsFinite(n.LengthSquared())&&n.LengthSquared()>1e-12f && Math.Abs(f.N.Length()-1f)<1e-4f && Vector3.Dot(n,f.N)>0,"non-degenerate triangles / outward winding");
                // Entire triangle, not only its vertices: all three must be on the same far side.
                float largestX=Math.Max(f.A.X,Math.Max(f.B.X,f.C.X)),smallestZ=Math.Min(f.A.Z,Math.Min(f.B.Z,f.C.Z));
                Gate(largestX<xMin-.75f*size||smallestZ>zMax+.75f*size,"not a play surface / no encroachment");
                float highest=Math.Max(f.A.Y,Math.Max(f.B.Y,f.C.Y));
                Gate(highest<1.08f*size,"skyline doesn't spire over the visible grid");
            }
            faces+=count;
            if(width==4&&height==4&&size==1){shapes.Add(count);frames.Add((chapter,ChapterDiorama.Build(chapter,0,6,0,6,1)));}
        }
        Gate(shapes.Count==5,"five structurally different chapter silhouettes");
        Gate(ChapterDiorama.Build(0,2,1,0,4,1).Structure.Count==0,"reversed extent ignored");
        Gate(ChapterDiorama.Build(99,0,2,0,2,float.NaN).Accent.Count==0,"invalid scaling ignored");
        int dest=Array.IndexOf(args,"--scenery-sheet");
        var sheet=Sheet(frames);
        if(dest>=0)
        {
            if(dest+1>=args.Length)throw new ArgumentException("Expected SVG output path.");
            File.WriteAllText(args[dest+1],sheet,new UTF8Encoding(false));
        }
        else
        {
            var checkedIn=Path.Combine(Directory.GetCurrentDirectory(),"Docs","atlas-worlds.svg");
            if(File.Exists(checkedIn))Gate(File.ReadAllText(checkedIn).Replace("\r\n","\n")==sheet.Replace("\r\n","\n"),"checked-in sheet matches original meshes");
        }
        Console.WriteLine($"PASS: 1,080 scenery builds, {faces} mesh triangles examined; 5 distinct nonwalkable chapter reliefs, two draw batches including board trim.");
    }

    static string Sheet(List<(int chapter,ChapterDiorama.Geometry geo)> frames)
    {
        var s=new StringBuilder();
        s.AppendLine("<svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"0 0 1160 345\" role=\"img\" aria-labelledby=\"title desc\">");
        s.AppendLine("<title id=\"title\">Cube Shift Atlas · beş çevre motifi</title><desc id=\"desc\">Gerçek oyun örgülerinin teknik izdüşümü: porselen izolatörler, çarklar, asılı prizma, kemerler ve işaret lambası. Oyun ekran görüntüsü değildir.</desc>");
        s.AppendLine("<rect width=\"1160\" height=\"345\" rx=\"18\" fill=\"#0e1920\"/><g font-family=\"system-ui, sans-serif\"><text x=\"26\" y=\"39\" fill=\"#e8efee\" font-size=\"24\" font-weight=\"650\">Atlas / çevre motifleri</text><text x=\"28\" y=\"62\" fill=\"#adc0c4\" font-size=\"12\">Oyun örgülerinden izometrik tasarım paftası · ekran görüntüsü değildir</text>");
        foreach(var item in frames)
        {
            int c=item.chapter,x=20+c*228;
            s.AppendLine($"<rect x='{x}' y='83' width='211' height='239' rx='9' fill='{Nyt[c]}' stroke='#354850'/><rect x='{x+12}' y='98' width='23' height='3' rx='1' fill='{Inks[c]}'/><text x='{x+42}' y='104' fill='#d4dfdf' font-size='11'>{Tags[c]}</text>");
            var faces=new List<(ChapterDiorama.Face f,bool ink)>();
            foreach(var f in item.geo.Structure) if(f.A.X<0 && Vector3.Dot(f.N,Eye)>.0001f)faces.Add((f,false));
            foreach(var f in item.geo.Accent) if(f.A.X<0 && Vector3.Dot(f.N,Eye)>.0001f)faces.Add((f,true));
            Vector3 Proj(Vector3 p)=>new(Vector3.Dot(p,Right),-Vector3.Dot(p,Up),0);
            var all=faces.SelectMany(v=>new[]{Proj(v.f.A),Proj(v.f.B),Proj(v.f.C)}).ToArray();
            float loX=all.Min(p=>p.X),hiX=all.Max(p=>p.X),loY=all.Min(p=>p.Y),hiY=all.Max(p=>p.Y);
            float k=Math.Min(160/(hiX-loX),137/(hiY-loY));
            Vector3 Coord(Vector3 p){var t=Proj(p);return new(x+105.5f+(t.X-(loX+hiX)*.5f)*k,194+(t.Y-(loY+hiY)*.5f)*k,0);}
            foreach(var entry in faces.OrderBy(v=>Vector3.Dot((v.f.A+v.f.B+v.f.C)/3,Eye)))
            {
                var f=entry.f;var shade=entry.ink?Inks[c]:(Vector3.Dot(f.N,Vector3.UnitY)>.4?"#67767b":"#50616a");
                s.AppendLine($"<path fill='{shade}' stroke='{shade}' stroke-width='.27' stroke-linejoin='round' d='M{V(Coord(f.A))} L{V(Coord(f.B))} {V(Coord(f.C))} Z'/>");
            }
            s.AppendLine($"<text x='{x+14}' y='301' fill='#e8efef' font-size='17' font-weight='600'>{Names[c]}</text>");
        }
        s.AppendLine("</g></svg>");return s.ToString();
    }
}
