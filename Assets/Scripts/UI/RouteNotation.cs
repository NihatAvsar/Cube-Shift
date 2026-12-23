using CubeShift.LevelDesign;
using CubeShift.Player;

namespace CubeShift.UI
{
    /// <summary>Plain-language equivalents of the actual board marks, also readable without colour.</summary>
    internal static class RouteNotation
    {
        public static readonly LevelObjective[] Tasks = {
            LevelObjective.RedBreakable, LevelObjective.YellowButton, LevelObjective.GreenJump, LevelObjective.IceSlide,
            LevelObjective.PressurePlate, LevelObjective.ToggleBridge, LevelObjective.OneTime, LevelObjective.Turntable
        };
        public static string Action(LevelObjective flag) => flag switch
        {
            LevelObjective.RedBreakable => AtlasText.T("Crack a breakable tile","Bir karoyu çatlat"),
            LevelObjective.YellowButton => AtlasText.T("Activate a gate switch","Kapı düğmesine bas"),
            LevelObjective.GreenJump => AtlasText.T("Take a jump pad","Yayı kullan"),
            LevelObjective.IceSlide => AtlasText.T("Ride an ice lane","Buz yolunda kay"),
            LevelObjective.PressurePlate => AtlasText.T("Activate a pressure plate","Basınç plakasına bas"),
            LevelObjective.ToggleBridge => AtlasText.T("Land on an active bridge","Açık bir köprüye in"),
            LevelObjective.OneTime => AtlasText.T("Leave a one-use tile","Tek kullanımlık karodan ayrıl"),
            LevelObjective.Turntable => AtlasText.T("Ride a clockwise turntable","Döner tablayı kullan"),
            _ => AtlasText.T("Reach the goal","Çıkışa ulaş")
        };
        public static int Count(LevelObjective mask)
        {
            int n=0;
            foreach(var flag in Tasks) if((flag&mask)!=0) n++;
            return n;
        }
        public static string Remaining(LevelObjective missing)
        {
            foreach(var flag in Tasks) if((flag&missing)!=0) return Action(flag);
            return AtlasText.T("Reach the goal","Çıkışa ulaş");
        }
        public static string Face(CubeFace f) => f switch
        {
            CubeFace.White => AtlasText.T("White 1","Beyaz 1"), CubeFace.Blue => AtlasText.T("Blue 2","Mavi 2"), CubeFace.Red => AtlasText.T("Red 3","Kırmızı 3"), CubeFace.Yellow => AtlasText.T("Yellow 4","Sarı 4"),
            CubeFace.Green => AtlasText.T("Green 5","Yeşil 5"), CubeFace.Purple => AtlasText.T("Purple 6","Mor 6"), _ => f.ToString()
        };
    }
}
