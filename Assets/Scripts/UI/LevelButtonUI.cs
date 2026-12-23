using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace CubeShift.UI
{
    /// <summary>One atlas card, with explicit state labels even without colour perception.</summary>
    public sealed class LevelButtonUI : MonoBehaviour
    {
        [SerializeField] private TMP_Text numberText;
        [SerializeField] private TMP_Text statusText;
        [SerializeField] private TMP_Text starsText;
        [SerializeField] private Image background;
        [SerializeField] private Button button;
        [SerializeField] private UIButtonAnimator animator;
        private int levelNumber;
        private bool locked, cleared,legacy;
        private string baseStatus, grade;
        private Color normal, mark, accent;
        public int LevelNumber=>levelNumber;
        public bool Locked=>locked;
        public void Bind(Button targetButton, Image targetBackground, TMP_Text number, TMP_Text status, TMP_Text stars, UIButtonAnimator targetAnimator)
        {
            button=targetButton; background=targetBackground; numberText=number; statusText=status; starsText=stars; animator=targetAnimator;
        }
        public void Configure(int number,bool isLocked,bool completed,int stars,bool lastPlayed,float bestTime=0f,int bestMoves=0)
        {
            levelNumber=number; locked=isLocked; cleared=completed; legacy=completed && stars<=0;grade=CampaignTheme.Rank(stars);
            accent=CampaignTheme.AccentForChapter(CampaignTheme.ChapterOf(number));
            normal=locked?new Color32(31,44,54,255):CampaignTheme.Panel;
            mark=Color.Lerp(normal,accent,.32f);
            baseStatus=locked?AtlasText.T("LOCKED","KİLİTLİ"):legacy?(statusText!=null && statusText.rectTransform.sizeDelta.x>=80 ? AtlasText.T("LEGACY CLEAR","ESKİ KAYIT") : AtlasText.T("LEGACY","ESKİ KAYIT")):completed?AtlasText.T("RANK ","DERECE ")+grade:lastPlayed?AtlasText.T("CURRENT","GÜNCEL"):AtlasText.T("OPEN","AÇIK");
            if(numberText!=null) { numberText.text=number.ToString("00");numberText.color=locked?CampaignTheme.Secondary:CampaignTheme.Paper; }
            if(statusText!=null) { statusText.text=baseStatus;statusText.color=locked?CampaignTheme.Secondary:accent; }
            if(starsText!=null) starsText.text=legacy?AtlasText.T("Legacy clear","Eski rota"):completed?AtlasText.T("Rank ","Derece ")+grade:"";
            if(button!=null) button.interactable=!locked;
            if(background!=null) background.color=normal;
            if(animator!=null) animator.SetColors(normal,Color.Lerp(normal,accent,.19f),mark);
        }
        public void SetSelected(bool selected)
        {
            if(locked) return;
            if(statusText!=null) { statusText.text=selected && !legacy?(cleared?AtlasText.T("PLAY / ","OYNA / ")+grade:AtlasText.T("READY","HAZIR")):baseStatus; statusText.color=selected?CampaignTheme.Paper:accent; }
            if(animator!=null) animator.SetSelectedVisual(selected);
            else if(background!=null) background.color=selected?mark:normal;
        }
    }
}
