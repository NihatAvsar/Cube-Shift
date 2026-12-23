// A top-down guide from the actual runtime glyph triangles and project materials. Not a game screenshot.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security;
using System.Text;
using System.Text.RegularExpressions;
using CubeShift.LevelDesign;
using CubeShift.Player;
using CubeShift.Tiles;
using UnityEngine;

internal static partial class Program
{
    private static string Hex(Color c)
    {
        int B(float x)=>(int)MathF.Round(Math.Clamp(x,0,1)*255);
        return $"#{B(c.r):x2}{B(c.g):x2}{B(c.b):x2}";
    }
    private static Color ReadSwatch(string path)
    {
        string yaml=File.ReadAllText(path);
        var m=Regex.Match(yaml,@"_BaseColor: \{r: ([\d.eE+\-]+), g: ([\d.eE+\-]+), b: ([\d.eE+\-]+),");
        if(!m.Success)throw new FormatException("No URP BaseColor in "+path);
        float F(int k)=>float.Parse(m.Groups[k].Value,CultureInfo.InvariantCulture);
        return new Color(F(1),F(2),F(3));
    }
    private static string GlyphPath(Mesh mesh,Func<Vector3,(float x,float y)> project)
    {
        string V(float x)=>x.ToString("0.##",CultureInfo.InvariantCulture);
        var d=new StringBuilder();for(int i=0;i<mesh.triangles.Length;i+=3)
        {
            for(int j=0;j<3;j++){var p=project(mesh.vertices[mesh.triangles[i+j]]);d.Append(j==0?'M':'L').Append(V(p.x)).Append(' ').Append(V(p.y));}
            d.Append("Z");
        }
        return d.ToString();
    }
    private static int SignSheet(string[] args)
    {
        string root=FindRoot(args),output=Path.GetFullPath(Opt(args,"--sign-sheet"));
        string tilesDir=Path.Combine(root,"Assets/Materials/Tiles"),facesDir=Path.Combine(root,"Assets/Materials/Player");
        TestHost.Reset();var b=new Board();var symbols=new BoardSymbols();var s=new StringBuilder(64000);int baseId=Shader.PropertyToID("_BaseColor");
        var matByTile=new Dictionary<TileBase,Color>();var font=CultureInfo.InvariantCulture;
        string F(float x)=>x.ToString("0.##",font);
        void Rect(float x,float y,float w,float h,string fill,int r=0,string stroke=null)=>s.Append($"<rect x='{F(x)}' y='{F(y)}' width='{F(w)}' height='{F(h)}' rx='{r}' fill='{fill}'"+(stroke==null?"":$" stroke='{stroke}'")+"/>\n");
        void Txt(float x,float y,int size,string fill,string value,bool bold=false,string anchor="start")=>
            s.Append($"<text x='{F(x)}' y='{F(y)}' font-size='{size}' fill='{fill}' text-anchor='{anchor}'"+(bold?" font-weight='700'":"")+">"+SecurityElement.Escape(value)+"</text>\n");
        void DrawPath(Mesh m,Color c,Func<Vector3,(float x,float y)> project)=>s.Append("<path fill='"+Hex(c)+"' d='"+GlyphPath(m,project)+"'/>\n");
        Color CurrentInk(Renderer r){var p=new MaterialPropertyBlock();r.GetPropertyBlock(p);return p.GetColor(baseId);}
        T Tile<T>(int x,LevelTileType kind,string material, RequiredCubeFace face=RequiredCubeFace.Any)where T:TileBase,new()
        {
            var c=face==RequiredCubeFace.Any?ReadSwatch(Path.Combine(tilesDir,material+".mat")):BoardSymbols.FaceTint(face);
            T t=b.Add<T>(x,0,0,obj=>obj.GetComponent<Renderer>().sharedMaterial.SetColor(baseId,c));
            if(t is ToggleBridgeTile v)v.Configure("example",true);
            matByTile[t]=c;symbols.MarkTile(t.gameObject,new LevelTileEntry(t.GridPosition,kind,requiredFace:face));return t;
        }
        var goal=Tile<GoalTile>(0,LevelTileType.Goal,"GoalTile");var key=Tile<ButtonTile>(1,LevelTileType.YellowButton,"ButtonTile",RequiredCubeFace.Yellow);
        var plate=Tile<PressurePlateTile>(2,LevelTileType.PressurePlate,"PressurePlateTile",RequiredCubeFace.Blue);
        var bridge=Tile<ToggleBridgeTile>(3,LevelTileType.ToggleBridge,"ToggleBridgeTile");var ice=Tile<IceTile>(4,LevelTileType.IceMiddle,"IceTile");
        var jump=Tile<JumpTile>(5,LevelTileType.GreenJumpUp,"JumpTile");var red=Tile<BreakableTile>(6,LevelTileType.RedBreakable,"BreakableTile");
        var one=Tile<OneTimeTile>(7,LevelTileType.OneTime,"OneTimeTile");var spin=Tile<TurntableTile>(8,LevelTileType.Turntable,"TurntableTile");b.Ready();
        var actor=b.Player.transform;
        var faces=new[]{(CubeFace.White,Vector3.down,"Beyaz"),(CubeFace.Blue,Vector3.up,"Mavi"),(CubeFace.Red,Vector3.left,"Kırmızı"),
            (CubeFace.Yellow,Vector3.right,"Sarı"),(CubeFace.Green,Vector3.forward,"Yeşil"),(CubeFace.Purple,Vector3.back,"Mor")};
        foreach(var (face,normal,_) in faces)
        {var p=new GameObject(face.ToString(),typeof(MeshRenderer));p.transform.SetParent(actor,false);p.transform.localPosition=normal*.506f;
         p.GetComponent<Renderer>().sharedMaterial=new Material();p.GetComponent<Renderer>().sharedMaterial.SetColor(baseId,ReadSwatch(Path.Combine(facesDir,"Face_"+face+".mat")));}
        symbols.MarkCube(actor,b.Faces,b.Player.CubeSize);
        void Cell(TileBase t,float cx,float cy,float width,string only=null)
        {
            Rect(cx-width*.5f,cy-width*.5f,width,width,"#13232d",8,"#526675");
            float deck=t is ToggleBridgeTile v?v.SymbolParent.localScale.x:1f;
            var edge=width*.91f*deck;Rect(cx-edge*.5f,cy-edge*.5f,edge,edge,Hex(matByTile[t]),5);
            foreach(var r in t.GetComponentsInChildren<MeshRenderer>(true).Where(r=>r.gameObject.name.EndsWith(" mark",StringComparison.Ordinal)))
            {
                if(only!=null&&r.gameObject.name!=only)continue;
                var m=r.gameObject.GetComponent<MeshFilter>().sharedMesh;
                DrawPath(m,CurrentInk(r),p=>{
                    var scaled=Vector3.From(r.transform.lossyScale.N3*p.N3);
                    var world=r.transform.position+r.transform.rotation*scaled-t.transform.position;
                    return (cx+world.x/t.transform.lossyScale.x*width*.91f,cy-world.z/t.transform.lossyScale.z*width*.91f);
                });
            }
        }
        s.Append("<svg xmlns='http://www.w3.org/2000/svg' width='1120' height='932' viewBox='0 0 1120 932' role='img' aria-labelledby='title desc'>\n");
        s.Append("<title id='title'>Cube Shift: karo işaretleri</title><desc id='desc'>Oyunda kullanılan üçgen modellerinden çıkarılan dokuz mekanik ve altı yüzün Türkçe üstten görünüş rehberi. Oyun ekran görüntüsü değildir.</desc>\n");
        s.Append("<g font-family='DejaVu Sans, Segoe UI, Arial, sans-serif'>\n");
        Rect(0,0,1120,932,"#0d1b24");Rect(40,34,4,82,"#8fdac9",2);
        Txt(60,49,13,"#8fdac9","CUBE SHIFT  /  SAHA REHBERİ",true);
        Txt(58,101,46,"#f4f0df","Karo işaretleri",true);
        Txt(60,130,17,"#bdcbd0","Şekli tanı, yüzü eşleştir. Renk bilmeden de rotayı okuyabilirsin.");
        void Card(int k,string title,string line1,string line2,Action<float,float> icon)
        {
            float x=40+(k%3)*348,y=160+(k/3)*161;Rect(x,y,333,147,"#172a35",14,"#304754");
            Txt(x+18,y+28,12,"#90acb5",(k+1).ToString("00"),true);
            Txt(x+51,y+31,21,"#f4f0df",title,true);
            s.Append($"<path d='M{x+17} {y+45}H{x+315}' stroke='#314752'/>\n");
            icon(x+51,y+91);Txt(x+101,y+84,14,"#d6e1df",line1);Txt(x+101,y+106,14,"#b3c5c9",line2);
        }
        Card(0,"Çıkış","Kilit: hedef henüz eksik.","Baklava: üstüne in.",(x,y)=>{Cell(goal,x-17,y,33,"Locked mark");Cell(goal,x+20,y,33,"Goal mark");});
        Card(1,"Renk düğmesi","Dört nokta: sarı yüz altta.","Bağlı kapı açılır.",(x,y)=>Cell(key,x,y,61));
        Card(2,"Basınç plakası","Bu plaka: mavi yüz altta.","Köprünün durumunu değiştirir.",(x,y)=>Cell(plate,x,y,61));
        Card(3,"Köprü","Küçük tabliye kapalıdır.","Köşeler yerini gösterir.",(x,y)=>{bridge.DeactivateBridge();Cell(bridge,x-17,y,33);bridge.ActivateBridge();Cell(bridge,x+20,y,33);});
        Card(4,"Buz","Geldiğin yönü sürdürür.","Zincir tek hamledir.",(x,y)=>Cell(ice,x,y,61));
        Card(5,"Sıçrama","İki kare daha ilerlersin.","Ara karo tetiklenmez.",(x,y)=>Cell(jump,x,y,61));
        Card(6,"Kırılgan karo","Çıkınca geçici boşluktur.","Bir ek hamle sonra döner.",(x,y)=>Cell(red,x,y,61));
        Card(7,"Tek kullanımlık","Ayrılınca çöker.","Geri alarak kurtarabilirsin.",(x,y)=>Cell(one,x,y,61));
        Card(8,"Döner tabla","Üst ve alt yüz sabit kalır.","Ön yüz sağa döner.",(x,y)=>Cell(spin,x,y,61));
        Rect(40,660,1029,218,"#112631",15,"#35505c");Txt(61,698,25,"#f4f0df","Yüz anahtarı",true);
        Txt(61,723,14,"#b3c5c9","Yüz gerektiren bir düğmede veya plakada aynı noktaları ara.");
        var pipRoot=actor.Children.Single(t=>t.gameObject.name.StartsWith("Face pips",StringComparison.Ordinal));
        foreach(var (face,_,tr) in faces)
        {
            int n=(int)face+1;float x=62+(n-1)*166,cx=x+31,cy=784;
            var panel=ReadSwatch(Path.Combine(facesDir,"Face_"+face+".mat"));Rect(x,752,62,62,Hex(panel),8);
            var sign=pipRoot.Children.Single(t=>t.gameObject.name=="Pip"+n+" mark").gameObject;
            DrawPath(sign.GetComponent<MeshFilter>().sharedMesh,CurrentInk(sign.GetComponent<Renderer>()),v=>(cx+v.x*88,cy-v.z*88));
            Txt(x,841,17,"#e5ece7",n+" · "+tr,true);
        }
        Txt(40,908,13,"#819ba7","Oyunun gerçek üçgen işaretleri ve malzeme renkleri  /  Üstten görünüş  /  Sahne ışığı ve animasyon gösterilmez.");
        s.Append("</g></svg>\n");
        Directory.CreateDirectory(Path.GetDirectoryName(output));File.WriteAllText(output,s.ToString(),new UTF8Encoding(false));symbols.Dispose();
        Console.WriteLine("Wrote source-derived vector legend: "+Path.GetFileName(output));return 0;
    }
}
