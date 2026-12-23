using System.Collections.Generic;
using CubeShift.Core;
using CubeShift.LevelDesign;

namespace CubeShift.UI
{
    /// <summary>Player-facing how-to, composed from actual board types, including boards without any special tiles.</summary>
    internal static class FieldKey
    {
        internal readonly struct Note
        {
            public readonly string Title,Body;
            public Note(string t,string b) { Title=t;Body=b; }
        }
        internal static List<Note> Read(LevelData data)
        {
            var notes=new List<Note>();
            void Add(string title,string trTitle,string text,string tr) => notes.Add(new Note(AtlasText.T(title,trTitle),AtlasText.T(text,tr)));
            Add("Movement","Hareket","Keyboard: WASD or arrows. Gamepad: D-pad or left stick. Touch: swipe or tap the on-screen arrows.",
                "Klavye: WASD veya yön tuşları. Oyun kolu: yön düğmeleri veya sol çubuk. Dokunmatik: kaydır veya yön oklarına dokun.");
            Add("Undo and pause","Geri al ve duraklat","Undo: Z, Backspace or LB/L1. Pause: P, Esc or Start. H: route notes. Hidden sign? Hold Tab or RB/R1 for top view.",
                "Geri al: Z, Backspace veya LB/L1. Duraklat: P, Esc veya Start. H: rota notları. Gizli işaret? Üstten görünüm için Tab veya RB/R1'i basılı tut.");
            int par=data!=null?data.ParMoves:0;
            if(par>0)
            {
                int a=CampaignRules.GradeAMoveLimit(par);
                Add("Move grades","Hamle dereceleri","S: at most "+par+" moves. A: at most "+a+". Any other finish earns B. Time is only a personal record.",
                    "S için en çok "+par+", A için en çok "+a+" hamle kullan. Diğer tamamlamalar B alır. Süre yalnızca kişisel rekordur.");
            }
            else Add("Move grades","Hamle dereceleri","Only moves decide your grade. There is no time limit.","Dereceyi yalnızca hamle sayısı belirler. Süre sınırı yoktur.");

            var kinds=new HashSet<LevelTileType>();
            if(data!=null && data.Tiles!=null) foreach(var e in data.Tiles) if(e!=null)kinds.Add(e.TileType);
            if(kinds.Contains(LevelTileType.Goal))Add("Goal: double diamond","Çıkış: çift baklava","A padlock means the route still needs a signal. The goal checklist shows exactly which actions remain.",
                "Asma kilit, eksik bir koşul olduğunu gösterir. Yapman gerekenleri Çıkış koşulları sayfasında görebilirsin.");
            if(kinds.Contains(LevelTileType.YellowButton) || kinds.Contains(LevelTileType.YellowDoor))
                Add("Gate switch","Kapı düğmesi","Match any dots on the switch with the face underneath the cube. An activated switch opens its linked gate.",
                    "Düğmede nokta varsa küpün alt yüzündeki sayı onunla eşleşmeli. Etkinleşen düğme, bağlı olduğu kapıyı açar.");
            if(kinds.Contains(LevelTileType.GreenJumpUp))Add("Spring","Yay","Enter the spring in your intended direction. It launches across two cells and skips the effect on the middle one.",
                "Yaya gitmek istediğin yönden gir. Yay iki karo ileri taşır; aradaki karonun etkisi çalışmaz.");
            if(kinds.Contains(LevelTileType.IceDownStart) || kinds.Contains(LevelTileType.IceMiddle))
                Add("Ice lane","Buz yolu","Ice carries your incoming direction onward. You cannot turn in the middle of a slide.",
                    "Buz, küpü girdiğin yönde kaydırır. Kayma sürerken yön değiştiremezsin.");
            if(kinds.Contains(LevelTileType.RedBreakable))Add("Cracked floor","Çatlak karo","It holds while you stand on it. After you leave, it is missing for the following move, then returns.",
                "Üzerinde durdukça kırılmaz. Ayrıldıktan sonraki ilk hamlede yerinde olmaz; ardından geri gelir.");
            if(kinds.Contains(LevelTileType.OneTime))Add("One-use tile","Tek kullanımlık karo","Step off once and this floor is gone. Undo can restore the tile and the cube together.",
                "Üzerinden ayrıldığında karo kaybolur. Geri alırsan karo ile küp önceki durumlarına döner.");
            if(kinds.Contains(LevelTileType.PressurePlate))Add("Pressure plate","Basınç plakası","A matching lower face changes the linked bridge. Some plates toggle each time; others can be used just once.",
                "Uygun alt yüzle basınca bağlı köprü durum değiştirir. Bazı plakalar tekrar çalışır, bazıları tek kullanımlıktır.");
            if(kinds.Contains(LevelTileType.ToggleBridge))Add("Bridge deck","Köprü","Cross when the deck is extended. A retracted bridge blocks movement.",
                "Köprü açıldığında üzerinden geç. Toplanmış köprüye girilemez.");
            if(kinds.Contains(LevelTileType.Turntable))Add("Clockwise turntable","Döner tabla","Landing rotates the four side faces clockwise. The top and bottom stay put. It adds no move of its own.",
                "Üzerine indiğinde dört yan yüz saat yönünde döner. Üst ve alt yüz değişmez; fazladan hamle sayılmaz.");
            return notes;
        }
    }
}
