using System;
using System.Globalization;

namespace CubeShift.Core
{
    /// <summary>Private trace of a real run. Only settled player inputs are appended;
    /// one byte records direction+physical span and another the observed bottom face.
    /// A future mechanic that turns a forced chain never creates a misleading diagram.</summary>
    public sealed class PersonalRouteTape
    {
        public const int MaxTurns=512;
        internal const string Prefix="CubeShift.Atlas.v1.PersonalRoute.";
        private readonly byte[] bytes=new byte[MaxTurns*2];
        private readonly int[] endX=new int[MaxTurns],endZ=new int[MaxTurns];
        private int startX,startZ,firstBad=-1;
        public int Count { get; private set; }
        public void Reset(int x,int z){startX=x;startZ=z;Count=0;firstBad=-1;}
        public void Append(int dx,int dz,int x0,int z0,int x1,int z1,int bottom)
        {
            int index=Count;
            if(Count<int.MaxValue)Count++;
            if(index>=MaxTurns)return;
            endX[index]=x1;endZ[index]=z1;
            int expectedX=index==0?startX:endX[index-1],expectedZ=index==0?startZ:endZ[index-1];
            int code=dx==0&&dz==1?0:dx==1&&dz==0?1:dx==0&&dz==-1?2:dx==-1&&dz==0?3:-1;
            long distance=((long)x1-x0)*dx+((long)z1-z0)*dz;
            if(code<0||bottom<0||bottom>5||x0!=expectedX||z0!=expectedZ||distance<1||distance>64 ||
               (long)x0+distance*dx!=x1 || (long)z0+distance*dz!=z1)
            { if(firstBad<0)firstBad=index;return; }
            bytes[2*index]=(byte)((code<<6)|((int)distance-1));
            bytes[2*index+1]=(byte)bottom;
        }
        public void Truncate(int moves)
        {
            if(moves<0||moves>Count)return;
            Count=moves;
            if(firstBad>=moves)firstBad=-1;
        }
        public bool TryEncode(ulong layout,out string encoded)
        {
            encoded=null;
            if(Count<=0||Count>MaxTurns||firstBad>=0)return false;
            uint sum=PersonalRouteRecord.Check(layout,bytes,Count*2);
            encoded=string.Concat("R1:",layout.ToString("x16",CultureInfo.InvariantCulture),":",
                sum.ToString("x8",CultureInfo.InvariantCulture),":",Convert.ToBase64String(bytes,0,Count*2));
            return true;
        }
    }

    /// <summary>Read-only boundary 0..Count; index zero is the white-bottomed spawn.
    /// This is a diagram of the player's personal trace, not a saved game's mutable world.</summary>
    public sealed class PersonalRouteRecord
    {
        private readonly byte[] packed;
        private readonly int[] xs,zs;
        public int Count=>packed.Length/2;
        private const string Directions="URDL";
        private PersonalRouteRecord(byte[] steps,int[] x,int[] z){packed=steps;xs=x;zs=z;}
        public int GetX(int boundary)=>xs[boundary];
        public int GetZ(int boundary)=>zs[boundary];
        public int GetBottom(int boundary)=>boundary==0?0:packed[2*(boundary-1)+1];
        public int GetDistance(int boundary)=>boundary==0?0:1+(packed[2*(boundary-1)]&63);
        public char GetDirection(int boundary)=>boundary==0?'-':Directions[packed[2*(boundary-1)]>>6];
        internal static uint Check(ulong layout,byte[] bytes,int len)
        {
            // Non-security checksum for accidental truncation / damage; nothing secret here.
            unchecked {
                uint value=2166136261u;
                for(int j=0;j<8;j++){value=(value^(byte)layout)*16777619u;layout>>=8;}
                for(int i=0;i<len;i++)value=(value^bytes[i])*16777619u;
                return value;
            }
        }
        public static bool TryDecode(string text,ulong expectedLayout,int expectedMoves,int startX,int startZ,out PersonalRouteRecord route)
        {
            route=null;
            if(expectedMoves<1||expectedMoves>PersonalRouteTape.MaxTurns||text==null||
               text.Length!=29+4*((2*expectedMoves+2)/3)||!text.StartsWith("R1:",StringComparison.Ordinal)||
               text[19]!=':'||text[28]!=':')return false;
            if(!ulong.TryParse(text.Substring(3,16),NumberStyles.HexNumber,CultureInfo.InvariantCulture,out var layout)||
               layout!=expectedLayout||!uint.TryParse(text.Substring(20,8),NumberStyles.HexNumber,CultureInfo.InvariantCulture,out var sum))return false;
            var payload=text.Substring(29);
            byte[] steps;try{steps=Convert.FromBase64String(payload);}catch(FormatException){return false;}
            if(steps.Length!=expectedMoves*2||Check(layout,steps,steps.Length)!=sum||
               !string.Equals(Convert.ToBase64String(steps),payload,StringComparison.Ordinal))return false;
            var xs=new int[expectedMoves+1];var zs=new int[expectedMoves+1];xs[0]=startX;zs[0]=startZ;
            for(int i=0;i<expectedMoves;i++)
            {
                var c=steps[i*2];if(steps[i*2+1]>5)return false;
                int dir=c>>6, distance=(c&63)+1;
                long x=(long)xs[i]+(dir==1?distance:dir==3?-distance:0),z=(long)zs[i]+(dir==0?distance:dir==2?-distance:0);
                if(x<int.MinValue||x>int.MaxValue||z<int.MinValue||z>int.MaxValue)return false;
                xs[i+1]=(int)x;zs[i+1]=(int)z;
            }
            route=new PersonalRouteRecord(steps,xs,zs);return true;
        }
    }
}
