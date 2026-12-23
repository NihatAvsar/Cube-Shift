namespace CubeShift.Cameras
{
    /// <summary>Keep a small board still in its entirety; follow larger boards close enough
    /// for a physical tile and pips to remain useful. This does not affect player inputs.</summary>
    internal readonly struct PlayFrameChoice
    {
        internal readonly bool FixedRoom;
        internal readonly double Size,X,Y,BiasX,BiasY,ReducedRadius,HalfX,HalfY,RestX,RestY,TravelX,TravelY;
        private PlayFrameChoice(bool fixedRoom,double size,double x,double y,double bx,double by,double radius,double hx,double hy,double tile)
        {
          RestX=System.Math.Max(.12*tile,System.Math.Min(2.6*tile,hx-1.60*tile));
          RestY=System.Math.Max(.12*tile,System.Math.Min(2.6*tile,hy-2.17*tile));
          TravelX=System.Math.Max(RestX,hx-1.02*tile);
          TravelY=System.Math.Max(RestY,hy-1.12*tile);
          HalfX=hx;HalfY=hy; FixedRoom=fixedRoom; Size=size;X=x;Y=y;BiasX=bx;BiasY=by;ReducedRadius=radius; }
        internal static bool TryChoose(double minX,double maxX,double minY,double maxY,double aspect,double left,double right,
            double bottom,double top,double tile,double pixelsHigh,double cap,out PlayFrameChoice choice)
        {
            choice=default;
            if(!(tile>0)||!(pixelsHigh>=1)||!(cap>0)||double.IsInfinity(tile)||double.IsInfinity(pixelsHigh)||double.IsInfinity(cap)||
               !BoardSurveyFit.TrySolve(minX,maxX,minY,maxY,aspect,left,right,bottom,top,out var fit))return false;
            double near=System.Math.Min(cap,3.0*tile);
            double ceiling=System.Math.Min(cap,System.Math.Max(near,System.Math.Min(5.35*tile,pixelsHigh*tile/(2*27))));
            // No movement-follow in an introductory room if all cells fit beneath the HUD.
            bool whole=fit.Size<=ceiling;
            double followed=System.Math.Max(ceiling,System.Math.Max(2.37*tile/(top-bottom),1.92*tile/(aspect*(right-left))));
            // A short cutout landscape with the pad open needs slightly more height; retain
            // at least 25 pixels per tile-unit on practical 320px+ viewports.
            double readLimit=System.Math.Min(cap,System.Math.Max(near,pixelsHigh*tile/(2*25)));
            double size=whole?System.Math.Max(near,fit.Size):System.Math.Min(followed,readLimit);
            double bx=-size*aspect*(left+right-1),by=-size*(bottom+top-1);
            double hx=size*aspect*(right-left),hy=size*(top-bottom);
            double room=System.Math.Min(hx-1.6*tile,hy-2.17*tile);
            double radius=System.Math.Max(.15*tile,System.Math.Min(2.6*tile,room*.85));
            choice=new PlayFrameChoice(whole,size,.5*(minX+maxX)+bx,.5*(minY+maxY)+by,bx,by,radius,hx,hy,tile);
            return true;
        }
    }
}
