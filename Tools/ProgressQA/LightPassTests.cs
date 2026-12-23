using System;
using System.Collections.Generic;
using CubeShift.Core;

internal static class LightPassTests
{
    private static double Linear(byte c) { double v=c/255.0;return v<=.04045?v/12.92:Math.Pow((v+.055)/1.055,2.4); }
    private static double L(byte r, byte g, byte b)=>.2126*Linear(r)+.7152*Linear(g)+.0722*Linear(b);
    private static double Ratio(double bright,double dark)=>(bright+.05)/(dark+.05);
    private static (byte,byte,byte) Key(AtlasLightPass l)=>(l.Red,l.Green,l.Blue);
    internal static void Run()
    {
        var inks=new (byte r,byte g,byte b)[]{(109,231,210),(246,192,117),(185,171,255),(133,202,250),(255,165,163)};
        var distinct=new HashSet<(byte,byte,byte)>();double minPaper=30,minAccent=30;
        void Check(bool t){if(!t)throw new InvalidOperationException("five-stage atmosphere contract");}
        for(int n=1;n<=50;n++)
        {
            var a=AtlasLightPass.For(n);var ink=inks[(n-1)/10];var y=L(a.Red,a.Green,a.Blue);
            var pr=Ratio(L(240,246,244),y);var ar=Ratio(L(ink.r,ink.g,ink.b),y);
            minPaper=Math.Min(minPaper,pr);minAccent=Math.Min(minAccent,ar);
            Check(a.Late==((n-1)%10>=5) && y<.06 && pr>=11 && ar>=6);
            Check(distinct.Add(Key(a))==((n-1)%5==0));
            if(a.Late){var before=AtlasLightPass.For(n-5);Check(y>L(before.Red,before.Green,before.Blue));}
        }
        Check(distinct.Count==10 && Key(AtlasLightPass.For(int.MinValue))==Key(AtlasLightPass.For(1))
            && Key(AtlasLightPass.For(int.MaxValue))==Key(AtlasLightPass.For(50)));
        Console.WriteLine($"PASS: ten static five-stage room looks in five worlds, 50 profiles; paper/background minimum ratio {minPaper:F2}:1, realm accent/background minimum {minAccent:F2}:1 (sRGB input values, not device rendering).");
    }
}
