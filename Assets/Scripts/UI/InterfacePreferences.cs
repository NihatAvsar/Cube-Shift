using CubeShift.Audio;
using CubeShift.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace CubeShift.UI
{
    /// <summary>Shared controls for menu and pause, backed by the same saved preferences.</summary>
    internal static class InterfacePreferences
    {
        private const string PadKey = "CubeShift.Controls.PadMode";
        private const string GraphicsKey = "CubeShift.Interface.QualityName";
        // 0 = touch only, 1 = always, 2 = hidden.
        private static int padMode = -1;
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetPadCache()=>padMode=-1;
        public static int PadMode => padMode < 0 ? (padMode = Mathf.Clamp(CampaignPreferences.GetInt(PadKey,0),0,2)) : padMode;
        public static bool ShouldShowPad => PadMode == 1 || (PadMode == 0 && InterfaceKit.HasTouch());
        private static string PadText => AtlasText.T("Direction pad: ", "Yön tuşları: ")+(PadMode==0?AtlasText.T("Auto","Otomatik"):PadMode==1?AtlasText.T("Always","Açık"):AtlasText.T("Off","Kapalı"));

        internal static Selectable Draw(Transform p, float width, Color accent, bool compact)
        {
            // Title and mute/motion buttons belong to separate page groups, so navigation never leaks to gameplay.
            float top=compact?118:100;
            var sound = CubeShiftAudio.Instance;
            var a = SliderRow(p, "Music", top, width, ()=>sound.MusicVolume, accent, sound.SetMusicVolume);
            SliderRow(p, "Effects", top - 55, width, ()=>sound.SfxVolume, accent, sound.SetSfxVolume);
            float y=top-(compact?116:112);
            Button mute = null, motion = null, pad = null, quality = null;
            string MuteText() => sound.Muted ? "Audio: Muted" : "Audio: On";
            string MotionText() => PresentationSettings.ReducedEffects ? "Reduced effects: On" : "Reduced effects: Off";
            string QualityText()
            {
                string[] names = QualitySettings.names;
                int index=EffectiveQuality(names);
                string en=names.Length==0?"Default":names[index];
                string tr=en switch {"PC"=>"Masaüstü","Mobile"=>"Mobil","Default"=>"Varsayılan","Low"=>"Düşük","Medium"=>"Orta","High"=>"Yüksek",_=>"Seviye "+(index+1)};
                return AtlasText.T("Graphics: "+en,"Görüntü: "+tr);
            }

            // Never reinterpret a still-visible Graphics button as approval to retry a
            // disk write if another setting has just discovered the storage fault.
            bool storageAction=ProgressManager.IsSessionOnly;
            string QualityOrSaveText()=>storageAction?AtlasText.RetrySaving:QualityText();
            void ChooseQualityOrSave()
            {
                if(storageAction)ProgressManager.TrySaveSession();
                else CycleQuality();
                if(quality==null)return;
                storageAction=ProgressManager.IsSessionOnly;
                quality.name=storageAction?"Retry saving":"Graphics quality";
                InterfaceKit.SetLabel(quality,QualityOrSaveText());
            }

            if (compact)
            {
                mute = InterfaceKit.Button(p,"Mute",MuteText(),0,y,width,40,() => { sound.SetMuted(!sound.Muted); InterfaceKit.SetLabel(mute,MuteText()); },accent);
                motion = InterfaceKit.Button(p,"Reduced effects",MotionText(),0,y-45,width,40,() => { PresentationSettings.ReducedEffects = !PresentationSettings.ReducedEffects; InterfaceKit.SetLabel(motion,MotionText()); },accent);
                pad = InterfaceKit.Button(p,"Direction pad",PadText,0,y-90,width,40,() => { CyclePad(); InterfaceKit.SetLabel(pad,PadText); },accent);
                quality = InterfaceKit.Button(p,storageAction?"Retry saving":"Graphics quality",QualityOrSaveText(),0,y-135,width,40,ChooseQualityOrSave,accent);
            }
            else
            {
                float half = (width-10)*.5f, x = (half+10)*.5f;
                mute = InterfaceKit.Button(p,"Mute",MuteText(),-x,y,half,44,() => { sound.SetMuted(!sound.Muted); InterfaceKit.SetLabel(mute,MuteText()); },accent);
                motion = InterfaceKit.Button(p,"Reduced effects",MotionText(),x,y,half,44,() => { PresentationSettings.ReducedEffects = !PresentationSettings.ReducedEffects; InterfaceKit.SetLabel(motion,MotionText()); },accent);
                pad = InterfaceKit.Button(p,"Direction pad",PadText,-x,y-47,half,44,() => { CyclePad(); InterfaceKit.SetLabel(pad,PadText); },accent);
                quality = InterfaceKit.Button(p,storageAction?"Retry saving":"Graphics quality",QualityOrSaveText(),x,y-47,half,44,ChooseQualityOrSave,accent);
            }
            float pairWidth=(width-10)*.5f,pairX=(pairWidth+10)*.5f,lastY=compact?y-180:y-94;
            InterfaceKit.Button(p,"Language",CampaignLocale.IsTurkish?"Dil: Türkçe":"Language: English",-pairX,
                lastY,pairWidth,compact?40:39,()=>CampaignLocale.SetTurkish(!CampaignLocale.IsTurkish),accent);
            string SwipeText()=>GridSwipeMapping.FollowGrid?AtlasText.T("Swipe: Follow grid","Kaydırma: Izgaraya göre"):AtlasText.T("Swipe: Classic","Kaydırma: Klasik");
            Button swipe=null;
            swipe=InterfaceKit.Button(p,"Swipe mode",SwipeText(),pairX,lastY,pairWidth,compact?40:39,()=>
            {
                GridSwipeMapping.FollowGrid=!GridSwipeMapping.FollowGrid;InterfaceKit.SetLabel(swipe,SwipeText());
            },accent);
            return a;
        }
        private static void CyclePad()
        {
            padMode = (PadMode + 1) % 3;
            CampaignPreferences.SetInt(PadKey,padMode); CampaignPreferences.Save();
        }
        private static int EffectiveQuality(string[] names)
        {
            if(names.Length==0)return 0;
            int actual=Mathf.Clamp(QualitySettings.GetQualityLevel(),0,names.Length-1);
            if(!CampaignPreferences.InTemporarySession)return actual;
            int selected=System.Array.IndexOf(names,CampaignPreferences.GetString(GraphicsKey,string.Empty));
            return selected>=0?selected:actual;
        }
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void ApplySavedQuality()
        {
            if(CampaignPreferences.InTemporarySession)return;
            string name=CampaignPreferences.GetString(GraphicsKey,string.Empty);
            if(string.IsNullOrEmpty(name))return; // respect this platform's initial profile
            int chosen=System.Array.IndexOf(QualitySettings.names,name);
            if(chosen>=0 && chosen!=QualitySettings.GetQualityLevel())QualitySettings.SetQualityLevel(chosen,true);
        }
        private static void CycleQuality()
        {
            var names=QualitySettings.names;if(names.Length<2)return;
            int next=(EffectiveQuality(names)+1)%names.Length;
            if(!CampaignPreferences.InTemporarySession)QualitySettings.SetQualityLevel(next,true);
            CampaignPreferences.SetString(GraphicsKey,names[next]);CampaignPreferences.Save();
        }
        private static Slider SliderRow(Transform p, string label, float y, float w, System.Func<float> read, Color accent, System.Action<float> change)
        {
            InterfaceKit.Label(p,label+" label",label,0,y+11,w,21,15,CampaignTheme.Paper,true);
            TMP_Text meter = InterfaceKit.Label(p,label+" percentage","",0,y+11,w,21,15,CampaignTheme.Secondary,false,TextAlignmentOptions.Right);
            var n = InterfaceKit.Place(InterfaceKit.Node(p,label+" volume"),0,y-10,w,40);
            var hit = n.gameObject.AddComponent<Image>(); hit.color = Color.clear; hit.raycastTarget=true;
            var slider = n.gameObject.AddComponent<GuardedSlider>();
            InterfaceKit.Box(n,"Track",0,0,w-12,4,CampaignTheme.Stroke);
            var fillArea = InterfaceKit.Node(n,"Fill area"); InterfaceKit.Stretch(fillArea);
            fillArea.offsetMin = new Vector2(6,17); fillArea.offsetMax = new Vector2(-6,-17);
            var fill = InterfaceKit.Box(fillArea,"Fill",0,0,0,0,accent); InterfaceKit.Stretch(fill.rectTransform);
            var area = InterfaceKit.Node(n,"Handle area"); InterfaceKit.Stretch(area);
            area.offsetMin = new Vector2(6,0); area.offsetMax = new Vector2(-6,0);
            var handle = InterfaceKit.Box(area,"Handle",0,0,12,-16,CampaignTheme.Paper);
            slider.fillRect=fill.rectTransform; slider.handleRect=handle.rectTransform; slider.targetGraphic=handle;
            var colors = slider.colors;
            colors.normalColor=Color.white; colors.selectedColor=accent; colors.highlightedColor=accent; colors.pressedColor=accent;
            slider.colors=colors; slider.direction=Slider.Direction.LeftToRight;
            float value=read(); slider.minValue=0; slider.maxValue=1; slider.SetValueWithoutNotify(value);
            meter.text = AtlasText.Percent(value);
            slider.onValueChanged.AddListener(v => { change(v); float actual=read(); slider.SetValueWithoutNotify(actual); meter.text=AtlasText.Percent(actual); });
            return slider;
        }
    }
}
