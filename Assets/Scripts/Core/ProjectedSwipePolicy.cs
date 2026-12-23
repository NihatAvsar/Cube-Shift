using System;

namespace CubeShift.Core
{
    /// <summary>Pure pixel-space policy shared by the runtime adapter and deterministic portability tests.</summary>
    public static class ProjectedSwipePolicy
    {
        public enum Choice { InvalidProjection, NoDirection, PositiveX, NegativeX, PositiveZ, NegativeZ }

        public static double Deadzone(double viewportShortSide,double dpi,double classic)
        {
            if(!double.IsFinite(viewportShortSide)||!double.IsFinite(classic))return 18;
            if(viewportShortSide<=0 || !double.IsFinite(dpi) || dpi<50 || dpi>1000)return Math.Max(1,classic);
            // Four physical millimetres when the device reports a sensible DPI.
            // The viewport cap prevents a tiny split screen from requiring an impossible swipe.
            return Math.Max(12,Math.Min(4*dpi/25.4,Math.Max(12,viewportShortSide*.12)));
        }

        public static Choice Pick(double dx,double dy,double xScreenX,double xScreenY,double zScreenX,double zScreenY,double threshold)
        {
            if(!TryUnit(xScreenX,xScreenY,.5,out double ux,out double uy) ||
               !TryUnit(zScreenX,zScreenY,.5,out double vx,out double vy) ||
               Math.Abs(ux*vy-uy*vx)<.12) return Choice.InvalidProjection;
            if(!double.IsFinite(threshold) || threshold<=0 || !TryUnit(dx,dy,threshold,out double sx,out double sy))
                return Choice.NoDirection;
            double alongX=sx*ux+sy*uy, alongZ=sx*vx+sy*vy;
            double absX=Math.Abs(alongX),absZ=Math.Abs(alongZ);
            // A small stable dead band around a diagonal boundary avoids oscillating choices
            // for near-identical finger gestures. We commit exactly once, on release.
            // Compare angular distances rather than raw dot gap: near-oblique views still
            // distinguish a perfectly axis-aligned gesture even if both cosines are large.
            double angleX=Math.Acos(Math.Min(1,absX)),angleZ=Math.Acos(Math.Min(1,absZ));
            if(Math.Abs(angleX-angleZ)<Math.PI/60)return Choice.NoDirection;
            if(absX>absZ)return alongX>0?Choice.PositiveX:Choice.NegativeX;
            return alongZ>0?Choice.PositiveZ:Choice.NegativeZ;
        }

        private static bool TryUnit(double x,double y,double minLength,out double ux,out double uy)
        {
            ux=uy=0;
            if(!double.IsFinite(x)||!double.IsFinite(y))return false;
            double m=Math.Max(Math.Abs(x),Math.Abs(y));
            if(m<=0)return false;
            double a=x/m,b=y/m,length=Math.Sqrt(a*a+b*b);
            if(m<minLength/length)return false;
            ux=a/length;uy=b/length;return true;
        }
    }
}
