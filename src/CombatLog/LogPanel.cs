using System;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace NineKingsCombatLog
{
    /// <summary>
    /// Styled logger panel on its own overlay canvas, in the game's font. Drag the title bar to move it
    /// (position saved in the config); click the button or press the panel key (F9) to collapse it to the title bar.
    /// Falls back to the IMGUI panel until a game font is available.
    /// </summary>
    internal sealed class LogPanel : MonoBehaviour
    {
        public static bool Ready;
        public static string Status = "";
        public static string Hints = "";

        static readonly Color Bg = new Color(0.075f, 0.07f, 0.09f, 0.92f);
        static readonly Color Bar = new Color(0.22f, 0.2f, 0.27f, 0.97f);
        static readonly Color Border = new Color(0.55f, 0.45f, 0.75f, 1f);

        Canvas _canvas;
        RectTransform _canvasRect, _card;
        GameObject _body;
        TextMeshProUGUI _title, _btnText, _text, _hints;
        TMP_FontAsset _font;
        float _nextFontTry;
        string _lastBody;

        sealed class Drag : MonoBehaviour, IDragHandler, IEndDragHandler
        {
            public LogPanel Owner;
            public void OnDrag(PointerEventData e)
            {
                var c = Owner._canvas;
                float scale = c != null ? c.scaleFactor : 1f;
                Owner._card.anchoredPosition += e.delta / Mathf.Max(scale, 0.01f);
                Owner.ClampOnScreen();
            }
            public void OnEndDrag(PointerEventData e)
            {
                var p = Owner._card.anchoredPosition;
                Plugin.PanelX.Value = p.x;
                Plugin.PanelY.Value = p.y;
            }
        }

        void Update()
        {
            try
            {
                if (_canvas == null)
                {
                    if (Time.realtimeSinceStartup < _nextFontTry) return;
                    _nextFontTry = Time.realtimeSinceStartup + 1f;
                    var any = FindAnyObjectByType<TMP_Text>();
                    if (any == null || any.font == null) return;
                    _font = any.font;
                    Build();
                    Ready = true;
                }

                bool show = Plugin.ShowOverlay.Value;
                if (_canvas.gameObject.activeSelf != show) _canvas.gameObject.SetActive(show);
                if (!show) return;

                bool open = Plugin.ShowPanel.Value;
                if (_body.activeSelf != open) _body.SetActive(open);
                _btnText.text = open ? "–" : "+";
                _title.text = "<b>Combat logger " + Plugin.Version + "</b>" + (string.IsNullOrEmpty(Status) ? "" : "  <color=#F2B84D><size=85%>" + Status + "</size></color>");
                if (open)
                {
                    string body = Panel.Body;
                    if (!ReferenceEquals(body, _lastBody)) { _text.text = body; _lastBody = body; }
                    _hints.text = Hints;
                }
            }
            catch (Exception e) { Plugin.Once("logPanel", e); }
        }

        void Build()
        {
            var go = new GameObject("NineKingsLogPanel");
            DontDestroyOnLoad(go);
            _canvas = go.AddComponent<Canvas>();
            _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            _canvas.sortingOrder = 31999;
            var scaler = go.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = 1f;
            go.AddComponent<GraphicRaycaster>();
            _canvasRect = (RectTransform)go.transform;

            var border = Img("Panel", _canvasRect, Border, false);
            _card = border.rectTransform;
            _card.anchorMin = _card.anchorMax = new Vector2(0, 1);
            _card.pivot = new Vector2(0, 1);
            _card.sizeDelta = new Vector2(560, 40);
            var outer = border.gameObject.AddComponent<VerticalLayoutGroup>();
            outer.padding = new RectOffset(2, 2, 2, 2);
            outer.childControlWidth = outer.childControlHeight = true;
            outer.childForceExpandHeight = false;
            var fit = border.gameObject.AddComponent<ContentSizeFitter>();
            fit.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            fit.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;

            // Title bar: drag handle + collapse button.
            var bar = Img("Bar", _card, Bar, true);
            bar.gameObject.AddComponent<Drag>().Owner = this;
            var h = bar.gameObject.AddComponent<HorizontalLayoutGroup>();
            h.padding = new RectOffset(12, 6, 5, 5);
            h.spacing = 10;
            h.childAlignment = TextAnchor.MiddleLeft;
            h.childControlWidth = h.childControlHeight = true;
            h.childForceExpandWidth = false;
            _title = Txt("Title", bar.transform, 32, Color.white, TextAlignmentOptions.MidlineLeft);
            _title.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1;
            var btn = Img("Toggle", bar.transform, new Color(1, 1, 1, 0.12f), true);
            var ble = btn.gameObject.AddComponent<LayoutElement>();
            ble.preferredWidth = 46; ble.preferredHeight = 42;
            var b = btn.gameObject.AddComponent<Button>();
            b.targetGraphic = btn;
            b.onClick.AddListener(() => Plugin.ShowPanel.Value = !Plugin.ShowPanel.Value);
            _btnText = Txt("Label", btn.transform, 36, Color.white, TextAlignmentOptions.Center);
            var br = _btnText.rectTransform;
            br.anchorMin = Vector2.zero; br.anchorMax = Vector2.one; br.offsetMin = br.offsetMax = Vector2.zero;

            // Body.
            var body = Img("Body", _card, Bg, false);
            _body = body.gameObject;
            var v = _body.AddComponent<VerticalLayoutGroup>();
            v.padding = new RectOffset(12, 12, 8, 8);
            v.spacing = 6;
            v.childControlWidth = v.childControlHeight = true;
            v.childForceExpandHeight = false;
            _text = Txt("Text", body.transform, 30, new Color(0.9f, 0.9f, 0.92f), TextAlignmentOptions.TopLeft);
            _text.lineSpacing = 12;
            _hints = Txt("Hints", body.transform, 21, new Color(0.62f, 0.62f, 0.66f), TextAlignmentOptions.TopLeft);

            float x = Plugin.PanelX.Value, y = Plugin.PanelY.Value;
            _card.anchoredPosition = new Vector2(x, y);
            Canvas.ForceUpdateCanvases();
            ClampOnScreen();
        }

        void ClampOnScreen()
        {
            var size = _canvasRect.rect.size;
            var p = _card.anchoredPosition;
            float w = Mathf.Max(_card.rect.width, 100f);
            p.x = Mathf.Clamp(p.x, 0, Mathf.Max(0, size.x - w));
            p.y = Mathf.Clamp(p.y, -(size.y - 40f), 0);
            _card.anchoredPosition = p;
        }

        Image Img(string name, Transform parent, Color c, bool raycast)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var img = go.AddComponent<Image>();
            img.color = c;
            img.raycastTarget = raycast;
            return img;
        }

        TextMeshProUGUI Txt(string name, Transform parent, float size, Color c, TextAlignmentOptions align)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var t = go.AddComponent<TextMeshProUGUI>();
            t.font = _font;
            t.fontSize = size;
            t.color = c;
            t.alignment = align;
            t.textWrappingMode = TextWrappingModes.NoWrap;
            t.richText = true;
            t.raycastTarget = false;
            return t;
        }
    }
}
