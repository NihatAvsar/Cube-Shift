using System;

namespace CubeShift.Cameras
{
    /// <summary>Orthographic framing in camera-plane units. Pure arithmetic: cutouts and
    /// asymmetric UI rails shift the optical centre instead of clipping one end of the board.</summary>
    public readonly struct BoardSurveyFit
    {
        public readonly double X,Y,Size;
        private BoardSurveyFit(double x,double y,double size){X=x;Y=y;Size=size;}
        public static bool TrySolve(double minX,double maxX,double minY,double maxY,
            double aspect,double left,double right,double bottom,double top,out BoardSurveyFit result)
        {
            result=default;
            if(!Finite(minX)||!Finite(maxX)||!Finite(minY)||!Finite(maxY)||!Finite(aspect)||
               !Finite(left)||!Finite(right)||!Finite(bottom)||!Finite(top)||
               minX>maxX||minY>maxY||aspect<=0||left<0||right>1||bottom<0||top>1||
               right-left<.01||top-bottom<.01) return false;
            double size=1.035*Math.Max(.75,Math.Max((maxX-minX)/(2*aspect*(right-left)),
                                                   (maxY-minY)/(2*(top-bottom))));
            double cx=minX+.5*(maxX-minX)-size*aspect*(left+right-1);
            double cy=minY+.5*(maxY-minY)-size*(bottom+top-1);
            if(!Finite(size)||!Finite(cx)||!Finite(cy))return false;
            result=new BoardSurveyFit(cx,cy,size);return true;
        }
        private static bool Finite(double value)=>!double.IsNaN(value)&&!double.IsInfinity(value);
    }
}
