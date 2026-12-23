using CubeShift.Core;

namespace CubeShift.UI
{
    /// <summary>Visible copy only. Hierarchy names, scene names and button IDs remain stable in every language.</summary>
    internal static class AtlasText
    {
        internal static string T(string english,string turkish) => CampaignLocale.T(english,turkish);
        internal static string SessionStorageWarning=>ProgressManager.PreservedOlderSave?
            T("Older device save protected.\nThis run stays in this session.","Eski kayıt korundu.\nBu tur yalnızca bu oturumda."):
            T("Device storage unavailable.\nProgress is kept for this session only.","Cihaz depolamasına erişilemiyor.\nİlerleme yalnızca bu oturumda korunur.");
        internal static string SessionStorageStamp=>ProgressManager.PreservedOlderSave?
            T("Older save protected  /  session only","Eski kayıt korundu  /  yalnızca oturum"):
            T("Storage unavailable  /  session only","Depolama kullanılamıyor  /  yalnızca oturum");
        internal static string RetrySaving=>T("Retry saving","Kaydı tekrar dene");
        internal static string Percent(float v)
        {
            int n=UnityEngine.Mathf.RoundToInt(v*100f);
            return CampaignLocale.IsTurkish?"%"+n:n+"%";
        }
        internal static string Seconds(float v)=>v.ToString("0.0",CampaignLocale.Culture)+T(" s"," sn");
        // Common, exact display strings shared by more than one page. Dynamic sentences are produced
        // whole by their presenter; no substring replacement or translation of authored stage names.
        internal static string Fixed(string en)
        {
            if(!CampaignLocale.IsTurkish || string.IsNullOrEmpty(en))return en;
            return en switch {
                "FIELD ATLAS    /    PUZZLE SERIES"=>"SAHA ATLASI    /    BULMACA DİZİSİ",
                "CUBE SHIFT  /  FIELD ATLAS"=>"CUBE SHIFT  /  SAHA ATLASI",
                "ORIENTATION STUDIES    /    01"=>"YÖN ÇALIŞMALARI    /    01",
                "Turn the cube. Change the face.\nFind the way home."=>"Küpü yuvarla, alt yüzü değiştir.\nÇıkışa giden yolu bul.",
                "Begin route"=>"Rotaya başla", "Revisit atlas"=>"Atlası yeniden aç",
                "Stage atlas"=>"Bölüm atlası", "Settings"=>"Ayarlar", "Quit"=>"Çıkış",
                "Select a stage to inspect its route."=>"Rotasını incelemek için bir bölüm seç.",
                "Back to cover"=>"Ana menüye dön", "ROUTE PLATE   /   TOP VIEW"=>"ROTA PLANI   /   ÜSTTEN GÖRÜNÜM",
                "Locked"=>"Kilitli","Start stage"=>"Bölüme başla","FIELD SETTINGS"=>"SAHA AYARLARI",
                "Reset progress"=>"İlerlemeyi sıfırla","Back"=>"Geri","SAVE FILE   /   CONFIRMATION"=>"KAYIT   /   ONAY",
                "Erase progress?"=>"İlerleme silinsin mi?",
                "Unlocked stages, ranks and personal records on this device will be erased. Your audio and display settings stay as they are."=>"Bu cihazdaki bölüm ilerlemesi ve eski rotalar dahil tüm rekorlar silinecek. Ses ve görüntü ayarları korunacak.",
                "Keep progress"=>"Kaydı koru","Erase save"=>"Kaydı sil",
                "Music"=>"Müzik","Effects"=>"Ses efektleri","Pause"=>"Duraklat","Paused"=>"Duraklatıldı",
                "Resume"=>"Devam et","Route notes"=>"Rota notları","Restart stage"=>"Baştan başla","Back to pause"=>"Duraklama menüsü",
                "Restart this stage?"=>"Bölüm yeniden başlasın mı?",
                "This attempt will start again from its first tile. Unlocked stages and saved records stay intact."=>"Bu deneme ilk karodan başlayacak. Açtığın bölümler ve kayıtlı rekorların korunacak.",
                "Keep playing"=>"Oynamaya dön","Goal checklist"=>"Çıkış koşulları","Back to route notes"=>"Rota notlarına dön",
                "Hollow square: start  /  Diamond: goal\nFilled square: current tile"=>"Boş kare: başlangıç  /  Baklava: çıkış\nDolu kare: bulunduğun karo",
                "ROUTE NOTES"=>"ROTA NOTLARI","BOTTOM FACE AFTER ONE ROLL"=>"BİR HAMLE SONRA ALT YÜZ",
                "Return to play"=>"Oyuna dön","Field guide"=>"Rota rehberi","Notes"=>"Notlar","Notes  [H]"=>"Notlar  [H]",
                "Undo"=>"Geri al","Undo  [Z]"=>"Geri al  [Z]","HOW TO ROLL"=>"NASIL OYNANIR?",
                "Audio: Muted"=>"Ses: Sessiz","Audio: On"=>"Ses: Açık",
                "Reduced effects: On"=>"Azaltılmış efektler: Açık","Reduced effects: Off"=>"Azaltılmış efektler: Kapalı",
                "Language: English"=>"Dil: İngilizce","DONE"=>"HAZIR","OPEN"=>"GEREKLİ",
                _=>en
            };
        }
    }
}
