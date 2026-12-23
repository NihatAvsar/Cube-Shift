using CubeShift.LevelDesign;
using CubeShift.UI;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace CubeShift.Core
{
    /// <summary>Lightweight scorecard instantiated only on a successful finish.</summary>
    public sealed class CampaignResultView : MonoBehaviour
    {
        private RectTransform safe, card, accent;
        private TMP_Text eyebrow, title, mark, stats, best, subhead, nextLabel;
        private Button primary, retry, atlas, retrySave;
        private TMP_Text retrySaveLabel;
        private LevelManager manager;
        private Vector2 lastScreenSize;
        private Rect lastSafe;
        private int focusFrame;
        private bool sessionWarning, protectedOlder;
        private string normalRecord;
        private float visibleHeight=CardHeight;
        private const float CardWidth = 690f, CardHeight = 480f, WarningCardHeight = 536f;
        private static readonly Color Ink = new(.065f, .089f, .127f);
        private static readonly Color Quiet = new(.72f, .79f, .86f);
        private static readonly Color Paper = new(.93f, .96f, .97f);
        private static readonly Color StorageAmber = new(1f,.80f,.58f);

        public static CampaignResultView Create(LevelManager owner)
        {
            var go = new GameObject("Campaign result", typeof(RectTransform), typeof(Canvas),
                typeof(CanvasScaler), typeof(GraphicRaycaster));
            var canvas = go.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 2000;
            var scaler = go.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1080, 800);
            scaler.matchWidthOrHeight = .5f;
            var result = go.AddComponent<CampaignResultView>();
            result.manager = owner;
            result.Build();
            return result;
        }

        private void Build()
        {
            Image shade = RectImage("Shade", transform, new Color(.014f, .022f, .036f, .91f));
            shade.raycastTarget = true;
            Full(shade.rectTransform);
            safe = new GameObject("Safe area", typeof(RectTransform)).GetComponent<RectTransform>();
            safe.SetParent(transform, false);
            Full(safe);
            card = RectImage("Scorecard", safe, Ink).rectTransform;
            Place(card, 0, 0, CardWidth, CardHeight);
            accent = RectImage("Chapter strip", card, Color.white).rectTransform;
            Place(accent, 0, CardHeight / 2 - 3, CardWidth, 6);
            eyebrow = Label("Chapter", 0, 183, CardWidth - 44, 34, 20, Quiet);
            title = Label("Stage name", 0, 133, CardWidth - 38, 65, 42, Paper);
            mark = Label("Grade", 0, 54, CardWidth - 40, 82, 68, Paper);
            subhead = Label("Grade explanation", 0, -3, CardWidth - 44, 42, 24, Paper);
            stats = Label("Run details", 0, -48, CardWidth - 44, 48, 25, Quiet);
            best = Label("Personal records", 0, -92, CardWidth - 36, 38, 21, Quiet);
            primary = ButtonAt("Continue", 0, -151, 400, 54, manager.LoadNextLevel, out nextLabel);
            retry = ButtonAt("Retry", -104, -211, 192, 43, manager.RestartLevel, out _);
            atlas = ButtonAt("Level atlas", 104, -211, 192, 43, manager.LoadMainMenu, out _);
            retrySave=ButtonAt("Retry saving",230,-105,190,56,RetrySavingNow,out retrySaveLabel);
            retrySave.GetComponent<Image>().color=StorageAmber;
            retrySaveLabel.color=Ink;
            retrySave.gameObject.SetActive(false);
            ConfigureNavigation(false);
        }

        public void Show(LevelData stageData, int stage, int moves, float seconds, int grade, bool newBestMoves)
        {
            gameObject.SetActive(true);
            int chapter = Mathf.Clamp((stage - 1) / CampaignRules.ChapterSize, 0, 4);
            bool finale = stage == CampaignRules.LevelCount;
            Color tint = CampaignTheme.AccentForChapter(chapter);
            accent.GetComponent<Image>().color = tint;
            mark.color = tint;
            eyebrow.text = stage > 0
                ? CampaignLocale.T($"CHAPTER {chapter + 1:00}  /  {CampaignTheme.ChapterName(chapter)}  /  {stage:00} OF {CampaignRules.LevelCount}",
                    $"KISIM {chapter + 1:00}  /  {CampaignTheme.ChapterName(chapter)}  /  {stage:00} / {CampaignRules.LevelCount}")
                : CampaignLocale.T("PRACTICE CHAMBER", "ALIŞTIRMA ODASI");
            title.text = finale ? CampaignLocale.T("Campaign complete","Atlas tamamlandı") : stageData != null ? stageData.DisplayName : CampaignLocale.T("Stage complete","Bölüm tamamlandı");
            mark.text = grade == 3 ? "S" : grade == 2 ? "A" : "B";
            int par = stageData != null ? stageData.ParMoves : 0;
            subhead.text = grade == 3 ? CampaignLocale.T("Solved at par","En az hamleyle çözüldü") : grade == 2 ? CampaignLocale.T("Close to par","Hedefe yakın") : CampaignLocale.T("Puzzle solved","Bulmaca çözüldü");
            string t = seconds.ToString("0.0",CampaignLocale.Culture);
            stats.text = par > 0
                ? CampaignLocale.T($"{moves} moves   /   par {par}      ·      {t} s", $"{moves} hamle   /   hedef {par}      ·      {t} sn")
                : CampaignLocale.T($"{moves} moves      ·      {t} s",$"{moves} hamle      ·      {t} sn");
            int bestMoves = ProgressManager.GetBestMoves(stage);
            string bestTime = ProgressManager.GetBestTime(stage).ToString("0.0",CampaignLocale.Culture);
            string prefix = newBestMoves ? CampaignLocale.T("New move best","Yeni hamle rekoru") : CampaignLocale.T("Personal bests","Kişisel rekorlar");
            normalRecord = stage > 0 ? CampaignLocale.T($"{prefix}    {bestMoves} moves    ·    {bestTime} s",$"{prefix}    {bestMoves} hamle    ·    {bestTime} sn")
                : CampaignLocale.T("Practice runs do not change campaign progress.","Alıştırmalar Atlas ilerlemeni etkilemez.");
            RefreshStorageWarning();
            nextLabel.text = finale || stage <= 0 ? CampaignLocale.T("Back to level atlas","Bölüm atlasına dön") : CampaignLocale.T($"Continue to {stage + 1:00}",$"{stage + 1:00}. bölüme geç");
            primary.GetComponent<Image>().color = tint;
            nextLabel.color = new Color(.025f, .047f, .066f);
            LayoutNow();
            focusFrame = Time.frameCount + 1;
        }

        public void Hide() => gameObject.SetActive(false);

        private void RefreshStorageWarning()
        {
            sessionWarning=ProgressManager.IsSessionOnly;protectedOlder=ProgressManager.PreservedOlderSave;
            bool retryFocused=EventSystem.current!=null && EventSystem.current.currentSelectedGameObject==retrySave.gameObject;
            visibleHeight=sessionWarning?WarningCardHeight:CardHeight;
            best.text=sessionWarning?AtlasText.SessionStorageWarning:normalRecord;
            best.color=sessionWarning?StorageAmber:Quiet;
            best.fontStyle=sessionWarning?FontStyles.Bold:FontStyles.Normal;
            best.fontSize=best.fontSizeMax=sessionWarning?26:21;
            best.fontSizeMin=sessionWarning?20:21*.70f;
            retrySaveLabel.text=AtlasText.RetrySaving;
            retrySave.gameObject.SetActive(sessionWarning);
            ConfigureNavigation(sessionWarning);
            if(!sessionWarning && retryFocused && EventSystem.current!=null)EventSystem.current.SetSelectedGameObject(primary.gameObject);
            Place(card,0,0,CardWidth,visibleHeight);
            Place(accent,0,visibleHeight*.5f-3,CardWidth,6);
            Place(best.rectTransform,sessionWarning?-103:0,sessionWarning?-105:-92,sessionWarning?442:CardWidth-36,sessionWarning?60:38);
            Place(primary.GetComponent<RectTransform>(),0,sessionWarning?-174:-151,400,54);
            Place(retry.GetComponent<RectTransform>(),-104,sessionWarning?-235:-211,192,sessionWarning?54:43);
            Place(atlas.GetComponent<RectTransform>(),104,sessionWarning?-235:-211,192,sessionWarning?54:43);
        }

        private void RetrySavingNow()
        {
            // This is a deliberate player action, not a recurring save retry. The backend
            // preserves an unseen conflicting durable save before applying any pending keys.
            if(!ProgressManager.IsSessionOnly)return;
            ProgressManager.TrySaveSession();
            RefreshStorageWarning();LayoutNow();
        }

        private void ConfigureNavigation(bool storageRetry)
        {
            // Exactly the usual three stops in normal operation. During a storage failure,
            // Up from Continue reaches the single extra deliberate retry action.
            Navigate(primary,storageRetry?retrySave:atlas,retry,retry,atlas);
            Navigate(retry,primary,primary,atlas,atlas);
            Navigate(atlas,primary,primary,retry,retry);
            Navigate(retrySave,primary,primary,primary,primary);
        }

        private void LateUpdate()
        {
            // A future explicit storage recovery may clear the warning while the result remains open.
            // Reflow the existing card without touching rank, callbacks, selection or the current attempt.
            if(sessionWarning!=ProgressManager.IsSessionOnly || protectedOlder!=ProgressManager.PreservedOlderSave){RefreshStorageWarning();LayoutNow();}
            if (lastScreenSize.x != Screen.width || lastScreenSize.y != Screen.height || lastSafe != Screen.safeArea) LayoutNow();
            if (focusFrame != 0 && Time.frameCount >= focusFrame)
            {
                focusFrame = 0;
                if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(primary.gameObject);
            }
        }

        private void LayoutNow()
        {
            if (Screen.width <= 0 || Screen.height <= 0) return;
            var area = Screen.safeArea;
            lastSafe = area;
            lastScreenSize = new Vector2(Screen.width, Screen.height);
            if (area.width < 1 || area.height < 1) area = new Rect(0, 0, Screen.width, Screen.height);
            safe.anchorMin = new Vector2(area.xMin / Screen.width, area.yMin / Screen.height);
            safe.anchorMax = new Vector2(area.xMax / Screen.width, area.yMax / Screen.height);
            safe.offsetMin = safe.offsetMax = Vector2.zero;
            Canvas.ForceUpdateCanvases();
            float fit = Mathf.Min(1f, (safe.rect.width - 24) / CardWidth, (safe.rect.height - 24) / visibleHeight);
            card.localScale = Vector3.one * Mathf.Max(.01f, fit);
        }

        private static Image RectImage(string name, Transform parent, Color color)
        {
            var image = new GameObject(name, typeof(RectTransform), typeof(Image)).GetComponent<Image>();
            image.transform.SetParent(parent, false);
            image.color = color;
            image.raycastTarget = false;
            return image;
        }

        private TMP_Text Label(string name, float x, float y, float w, float h, float size, Color color)
        {
            var label = new GameObject(name, typeof(RectTransform), typeof(TextMeshProUGUI)).GetComponent<TextMeshProUGUI>();
            label.transform.SetParent(card, false);
            Place(label.rectTransform, x, y, w, h);
            label.color = color;
            label.fontSize = label.fontSizeMax = size;
            label.fontSizeMin = size * .70f;
            label.enableAutoSizing = true;
            label.alignment = TextAlignmentOptions.Center;
            label.raycastTarget = false;
            label.richText = false;
            return label;
        }

        private Button ButtonAt(string name, float x, float y, float w, float h, UnityAction callback, out TMP_Text label)
        {
            Image background = RectImage(name, card, new Color(.17f, .23f, .31f));
            background.raycastTarget = true;
            Place(background.rectTransform, x, y, w, h);
            var btn = background.gameObject.AddComponent<GuardedButton>();
            btn.targetGraphic = background;
            var colors = btn.colors;
            colors.selectedColor = new Color(.74f, .91f, 1f);
            colors.pressedColor = new Color(.64f, .82f, .92f);
            btn.colors = colors;
            btn.onClick.AddListener(callback);
            label = Label(name + " label", 0, 0, w - 10, h - 4, 24, Paper);
            label.transform.SetParent(background.transform, false);
            label.text = name == "Retry" ? CampaignLocale.T("Retry","Tekrar oyna") : name == "Level atlas" ? CampaignLocale.T("Level atlas","Bölüm atlası") : name;
            return btn;
        }

        private static void Navigate(Button button, Button up, Button down, Button left, Button right)
        {
            button.navigation = new Navigation { mode = Navigation.Mode.Explicit,
                selectOnUp = up, selectOnDown = down, selectOnLeft = left, selectOnRight = right };
        }

        private static void Full(RectTransform rt)
        {
            rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one;
            rt.offsetMin = rt.offsetMax = Vector2.zero;
        }

        private static void Place(RectTransform rt, float x, float y, float w, float h)
        {
            rt.anchorMin = rt.anchorMax = new Vector2(.5f, .5f);
            rt.anchoredPosition = new Vector2(x, y);
            rt.sizeDelta = new Vector2(w, h);
        }
    }
}
