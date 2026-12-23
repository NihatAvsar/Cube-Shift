using System;
using System.Collections.Generic;
using System.Globalization;
using CubeShift.Core;

internal static class PersonalRouteTests
{
    private static int checks;
    static void Need(bool value,string message){checks++;if(!value)throw new InvalidOperationException("Personal route: "+message);}
    internal static void Run()
    {
        const ulong layout=0xbcdf101109857721UL;
        var t=new PersonalRouteTape();t.Reset(4,-5);
        Need(t.Count==0&&!t.TryEncode(layout,out _),"no invented empty route");
        t.Append(1,0,4,-5,5,-5,3);t.Append(0,1,5,-5,5,-1,4);t.Append(-1,0,5,-1,4,-1,0);
        Need(t.TryEncode(layout,out var text),"genuine three-command chain");
        Need(PersonalRouteRecord.TryDecode(text,layout,3,4,-5,out var r),"roundtrip");
        Need(r.Count==3 && r.GetX(0)==4 && r.GetZ(0)==-5&&r.GetBottom(0)==0&&r.GetDirection(0)=='-'&&r.GetDistance(0)==0,"spawn");
        Need(r.GetDirection(1)=='R'&&r.GetDistance(1)==1&&r.GetX(1)==5&&r.GetZ(1)==-5&&r.GetBottom(1)==3,"first settled boundary");
        Need(r.GetDirection(2)=='U'&&r.GetDistance(2)==4&&r.GetX(2)==5&&r.GetZ(2)==-1&&r.GetBottom(2)==4,"single four-cell forced command");
        Need(r.GetDirection(3)=='L'&&r.GetX(3)==4&&r.GetZ(3)==-1&&r.GetBottom(3)==0,"last boundary");
        foreach(string input in new[]{null,"",text[..^1],text+" ",text.Replace("R1:","R2:"),text[..3]+new string('f',16)+text[19..],
                 text[..20]+"12345678"+text[28..],text[..29]+new string('?',8),new string('x',100000)})
            Need(!PersonalRouteRecord.TryDecode(input,layout,3,4,-5,out var fail)&&fail==null,"reject broken/truncated/oversized header/data");
        Need(!PersonalRouteRecord.TryDecode(text,layout+1,3,4,-5,out _),"stale layout");
        Need(!PersonalRouteRecord.TryDecode(text,layout,4,4,-5,out _),"stale faster/slower score");
        foreach(int index in new[]{0,2,10,20,28,29,32,35})
        {char[] temp=text.ToCharArray();temp[index]=temp[index]=='A'?'X':'A';Need(!PersonalRouteRecord.TryDecode(new string(temp),layout,3,4,-5,out _),"single-character damage");}
        t.Truncate(2);t.Append(0,-1,5,-1,5,-3,1);
        Need(t.TryEncode(layout,out var replacement)&&PersonalRouteRecord.TryDecode(replacement,layout,3,4,-5,out var r2)&&r2.GetDirection(3)=='D'&&r2.GetBottom(3)==1,"undo drops old branch");
        Need(r.GetDirection(3)=='L'&&r.GetX(3)==4,"immutable reader unaffected by new play");
        t.Append(1,0,5,-3,6,-2,0);
        Need(!t.TryEncode(layout,out _),"unsupported bent chain withheld");
        t.Truncate(3);Need(t.TryEncode(layout,out _),"unsupported turn undone");
        t.Append(1,0,100,100,101,100,0);Need(!t.TryEncode(layout,out _),"teleport gap never becomes an invented segment");
        t.Truncate(0);t.Append(1,0,4,-5,5,-5,6);Need(!t.TryEncode(layout,out _),"invalid face unsupported");
        t.Reset(0,0);
        for(int i=0;i<512;i++)t.Append(1,0,i,0,i+1,0,i%6);
        Need(t.TryEncode(layout,out var longest)&&longest.Length<=1400,"strict byte cap");
        t.Append(1,0,512,0,513,0,1);t.Append(1,0,513,0,514,0,2);
        Need(t.Count==514&&!t.TryEncode(layout,out _),"no false shortened replay over capacity");
        t.Truncate(513);Need(!t.TryEncode(layout,out _),"still over budget");
        t.Truncate(512);Need(t.TryEncode(layout,out var regained)&&longest==regained,"undo down to cap restores untouched recording");
        t.Truncate(511);t.Append(-1,0,511,0,510,0,2);
        Need(t.TryEncode(layout,out var fork)&&fork!=longest&&PersonalRouteRecord.TryDecode(fork,layout,512,0,0,out var r3)&&r3.GetX(512)==510,"fork at capacity");
        t.Reset(0,0);t.Append(0,1,0,0,0,64,3);Need(t.TryEncode(layout,out var longStep)&&PersonalRouteRecord.TryDecode(longStep,layout,1,0,0,out var r4)&&r4.GetDistance(1)==64,"64-cell encoded span");
        t.Reset(0,0);t.Append(0,1,0,0,0,65,3);Need(!t.TryEncode(layout,out _),"unsupported 65-cell span omitted");
        t.Reset(0,0);t.Append(1,0,0,0,1,0,0);t.TryEncode(layout,out var overflow);
        Need(!PersonalRouteRecord.TryDecode(overflow,layout,1,int.MaxValue,0,out _),"reject integer wrap");
        byte[] impossible={0,255};uint sum=PersonalRouteRecord.Check(layout,impossible,2);
        string wellFormed="R1:"+layout.ToString("x16",CultureInfo.InvariantCulture)+":"+sum.ToString("x8",CultureInfo.InvariantCulture)+":"+Convert.ToBase64String(impossible);
        Need(!PersonalRouteRecord.TryDecode(wellFormed,layout,1,0,0,out _),"reject structurally invalid face even with intact checksum");

        // Pseudorandom live fork sequences with a separate endpoint list as oracle. Includes
        // forced steps, rewrites, large positive/negative spawn and new stage initialization.
        var random=new Random(24050);int events=0,comparisons=0;
        for(int game=0;game<256;game++)
        {
            int sx=random.Next(-256,256),sz=random.Next(-256,256);
            t.Reset(sx,sz);var path=new List<(int x,int z,char d,int len,int f)>{(sx,sz,'-',0,0)};
            for(int k=0;k<400;k++)
            {
                if(path.Count>1&&random.Next(5)==0){int keep=Math.Max(0,path.Count-1-random.Next(1,6));t.Truncate(keep);path.RemoveRange(keep+1,path.Count-(keep+1));}
                else {
                    int d=random.Next(4),len=random.Next(1,9),f=random.Next(6);int dx=d==1?1:d==3?-1:0,dz=d==0?1:d==2?-1:0;
                    var (x,z,_,_,_)=path[^1];t.Append(dx,dz,x,z,x+len*dx,z+len*dz,f);path.Add((x+len*dx,z+len*dz,"URDL"[d],len,f));
                }
                events++;
                if(k%41!=0||path.Count<=1)continue;
                if(!t.TryEncode(layout,out var payload)||!PersonalRouteRecord.TryDecode(payload,layout,path.Count-1,sx,sz,out var trace))throw new Exception("roundtrip stress failed");
                for(int i=0;i<path.Count;i++){var (x,z,d,n,f)=path[i];if(x!=trace.GetX(i)||z!=trace.GetZ(i)||d!=trace.GetDirection(i)||n!=trace.GetDistance(i)||f!=trace.GetBottom(i))throw new Exception("stress route mismatch");comparisons++;}
            }
        }
        // Storage is intentionally bounded; ordinary per-turn writes/undo must be allocation-free.
        t.Reset(0,0);long before=GC.GetAllocatedBytesForCurrentThread();
        for(int i=0;i<20000;i++){t.Append(1,0,0,0,1,0,3);t.Truncate(0);}
        Need(GC.GetAllocatedBytesForCurrentThread()-before==0,"no managed allocation in turn / undo path");
        Console.WriteLine($"PASS: {checks} personal-route boundaries/corruption rules; {events} live tape input/undo events, {comparisons} independent saved endpoint comparisons.");
    }
}
