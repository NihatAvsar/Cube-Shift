using CubeShift.Core;
using CubeShift.Player;

namespace CubeShift.LevelDesign
{
    /// <summary>Names and pip counts, not hue alone, describe every rejected face.</summary>
    internal static class CircuitCueText
    {
        public static string Rejection(RequiredCubeFace needed, CubeFace actual)
        {
            return CampaignLocale.T("Need: ", "Gerekli: ") + Face(needed) +
                CampaignLocale.T("   |   Got: ", "   |   Gelen: ") +
                Face((RequiredCubeFace)((int)actual + 1));
        }

        private static string Face(RequiredCubeFace face)
        {
            // High-luminance ink on a dark card; the number is the existing
            // physical face's pip identifier. No decorative Unicode glyph required.
            string text = face switch
            {
                RequiredCubeFace.White => CampaignLocale.T("White 1", "Beyaz 1"),
                RequiredCubeFace.Blue => CampaignLocale.T("Blue 2", "Mavi 2"),
                RequiredCubeFace.Red => CampaignLocale.T("Red 3", "Kırmızı 3"),
                RequiredCubeFace.Yellow => CampaignLocale.T("Yellow 4", "Sarı 4"),
                RequiredCubeFace.Green => CampaignLocale.T("Green 5", "Yeşil 5"),
                RequiredCubeFace.Purple => CampaignLocale.T("Purple 6", "Mor 6"),
                _ => CampaignLocale.T("Any", "Her yüz")
            };
            string hex = face switch
            {
                RequiredCubeFace.Blue => "#9CCEFD",
                RequiredCubeFace.Red => "#FFA4A0",
                RequiredCubeFace.Yellow => "#FFE18D",
                RequiredCubeFace.Green => "#A4F6B9",
                RequiredCubeFace.Purple => "#CDB8FF",
                _ => "#F1F7FA"
            };
            return "<color=" + hex + ">" + text + "</color>";
        }

        public static string Receivers(bool isPlate, int opened, int closed)
        {
            if (opened + closed == 0)
                return CampaignLocale.T("Signal accepted", "Sinyal kabul edildi");
            return isPlate
                ? CampaignLocale.T($"Bridges up: {opened}   |   down: {closed}",
                    $"Köprüler açık: {opened}   |   kapalı: {closed}")
                : CampaignLocale.T($"Gates open: {opened}   |   closed: {closed}",
                    $"Kapılar açık: {opened}   |   kapalı: {closed}");
        }
    }
}
