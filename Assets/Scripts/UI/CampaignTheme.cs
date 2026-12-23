using UnityEngine;
using CubeShift.Core;

namespace CubeShift.UI
{
    /// <summary>One visual vocabulary for the atlas, play HUD and results. Chapter indices are zero-based.</summary>
    public static class CampaignTheme
    {
        public const int StagesPerChapter = 10;
        private static readonly string[] Names = { "The Relay Yard", "Switchworks", "Prism Exchange", "The Glassway", "Last Light" };
        private static readonly string[] NamesTr = { "Röle Sahası", "Anahtar Atölyesi", "Prizma Kavşağı", "Cam Geçit", "Son Işık" };
        private static readonly string[] NotesTr = {
            "Sahada ilerle. Her çeyrek dönüş, yere değen yüzü değiştirir.",
            "Geçmeden önce anahtarlarla yürüyüş yolları arasındaki bağlantıları incele.",
            "Hamleden önce hangi yüzün alta geleceğini kontrol et. Başka yönden yaklaşmak rotayı değiştirebilir.",
            "Rotayı önce zihninde dene. Bir kavşağa hangi yönden girdiğin de çıkışın kadar önemlidir.",
            "Son devreye bütünüyle bak. İlerlerken her dönüşü planla."
        };
        private static readonly string[] Indices = { "I", "II", "III", "IV", "V" };
        private static readonly string[] Notes = {
            "Find a line through the yard. Every quarter-turn changes the face touching the floor.",
            "Read the links between switches and walkways before committing to the crossing.",
            "Read the face before the move. A different approach can change the whole route.",
            "Walk the route in your head first. The way into a junction matters as much as the way out.",
            "Take the long view. Trace the final circuits one careful turn at a time."
        };
        private static readonly Color32[] Inks = {
            new(109, 231, 210, 255), new(246, 192, 117, 255), new(185, 171, 255, 255),
            new(133, 202, 250, 255), new(255, 165, 163, 255)
        };
        public static readonly Color Paper = new Color32(240, 246, 244, 255);
        public static readonly Color Secondary = new Color32(186, 205, 209, 255);
        public static readonly Color Ink = new Color32(12, 25, 33, 255);
        public static readonly Color Night = new Color32(10, 20, 31, 255);
        public static readonly Color Panel = new Color32(24, 40, 52, 255);
        public static readonly Color Inset = new Color32(17, 31, 42, 255);
        public static readonly Color Stroke = new Color32(59, 83, 92, 255);
        public static int ChapterCount => Names.Length;
        public static int ChapterOf(int stage) => Mathf.Clamp((Mathf.Max(1, stage) - 1) / StagesPerChapter, 0, Names.Length - 1);
        public static string ChapterName(int zeroBased) => (CampaignLocale.IsTurkish?NamesTr:Names)[Mathf.Clamp(zeroBased, 0, Names.Length - 1)];
        public static string Roman(int zeroBased) => Indices[Mathf.Clamp(zeroBased, 0, Names.Length - 1)];
        public static string Description(int zeroBased) => (CampaignLocale.IsTurkish?NotesTr:Notes)[Mathf.Clamp(zeroBased, 0, Names.Length - 1)];
        public static Color AccentForChapter(int zeroBased) => Inks[Mathf.Clamp(zeroBased, 0, Inks.Length - 1)];
        public static string Rank(int stars) => stars <= 0 ? AtlasText.T("Unranked","Derecesiz") : stars >= 3 ? "S" : stars == 2 ? "A" : "B";

        public static int SceneLevel(string sceneName)
        {
            if (string.IsNullOrEmpty(sceneName) || !sceneName.StartsWith("Level_", System.StringComparison.Ordinal))
                return 0;
            return int.TryParse(sceneName.Substring(6), out int id) && id > 0 ? id : 0;
        }
    }
}
