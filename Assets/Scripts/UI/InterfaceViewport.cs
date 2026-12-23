using System;
using UnityEngine;
using UnityEngine.UI;

namespace CubeShift.UI
{
    /// <summary>Size the logical drawing surface to the usable screen, not the device's cutout or home bar.</summary>
    [DisallowMultipleComponent]
    public sealed class InterfaceViewport : MonoBehaviour
    {
        public event Action LayoutChanged;
        public bool Compact { get; private set; }
        private CanvasScaler scaler;
        private RectTransform safe;
        private Rect lastArea;
        private int lastWidth, lastHeight;
        private bool initialized;
#if UNITY_EDITOR
        private bool? previewCategory;
        // QA hook: lays out the *same* native controls for either category without changing a user's GameView.
        public void PreviewCategoryForQA(bool? compact)
        {
            previewCategory=compact;lastWidth=-1; Apply();
        }
#endif
        public static float ScaleForSafeArea(float width,float height,out bool compact)
        {
            compact=width/Mathf.Max(1f,height)<1.26f;
            return ScaleForCategory(width,height,compact);
        }
        private static float ScaleForCategory(float width,float height,bool small)
        {
            Vector2 design=small?new Vector2(360,580):new Vector2(860,500);
            return Mathf.Max(.05f,Mathf.Min(width/design.x,height/design.y));
        }


        public static InterfaceViewport Create(Transform parent, string name, int order, out Canvas canvas)
        {
            var root = new GameObject(name, typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            root.transform.SetParent(parent, false);
            canvas = root.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = order;

            var area = new GameObject("Safe area", typeof(RectTransform));
            area.transform.SetParent(root.transform, false);
            var view = area.AddComponent<InterfaceViewport>();
            view.scaler = root.GetComponent<CanvasScaler>();
            view.scaler.uiScaleMode = CanvasScaler.ScaleMode.ConstantPixelSize;
            view.safe = area.GetComponent<RectTransform>();
            view.Apply();
            return view;
        }

        private void Update() => Apply();

        private void Apply()
        {
            if (scaler == null || safe == null || Screen.width < 1 || Screen.height < 1) return;
            Rect area = Screen.safeArea;
            if (area.width < 1f || area.height < 1f) area = new Rect(0, 0, Screen.width, Screen.height);
            if (initialized && area == lastArea && lastWidth == Screen.width && lastHeight == Screen.height) return;
            float scale = ScaleForSafeArea(area.width,area.height,out bool compact);
#if UNITY_EDITOR
            if(previewCategory.HasValue) { compact=previewCategory.Value;scale=ScaleForCategory(area.width,area.height,compact); }
#endif
            bool reflow = initialized && compact != Compact;
            Compact = compact;
            // Choosing the smaller scale guarantees that even a 4:3 or very short landscape display
            // contains the complete layout. The surrounding canvas can extend beyond this footprint.
            scaler.scaleFactor = scale;
            safe.anchorMin = new Vector2(area.xMin / Screen.width, area.yMin / Screen.height);
            safe.anchorMax = new Vector2(area.xMax / Screen.width, area.yMax / Screen.height);
            safe.offsetMin = safe.offsetMax = Vector2.zero;
            lastArea = area;
            lastWidth = Screen.width;
            lastHeight = Screen.height;
            initialized = true;
            if (reflow) LayoutChanged?.Invoke();
        }
    }
}
