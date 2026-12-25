using System;
using Core.Kingdoms;
using Core.Popups;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace NineKingsCombatLog
{
    /// <summary>
    /// Replacement plot popup: draws the stats combat actually uses (TruePopup.Build) on its own overlay canvas,
    /// in the game's font, at the game popup's position, and fades the game popup out while it is shown.
    /// While the game shows "next level" previews (dragging a card onto a plot), the game popup is left alone.
    /// </summary>
    internal sealed class StatCard : MonoBehaviour
    {
        static StatCard _instance;
        static TerrainPopup _popup;
        static TerrainPopup.CreationArgs _args;
        static KingdomArea _area;
        static bool _dirty;

        const float Width = 600f;
        static readonly Color Bg = new Color(0.075f, 0.07f, 0.09f, 0.97f);
        static readonly Color LabelCol = new Color(0.86f, 0.86f, 0.88f);
        static readonly Color CapCol = new Color(0.62f, 0.62f, 0.66f);
        static readonly Color WarnCol = new Color(1f, 0.42f, 0.42f);
        static readonly Color SectionCol = new Color(0.95f, 0.72f, 0.3f);

        Canvas _canvas;
        RectTransform _canvasRect, _card, _rows, _ench;
        Image _header, _icon, _border;
        TextMeshProUGUI _title, _type, _desc, _level, _footer, _enchLabel;
        GameObject _enchSection;
        TMP_FontAsset _font;
        bool _hidingGame;

        public static void OnRebuild(TerrainPopup popup, TerrainPopup.CreationArgs args)
        {
            _popup = popup;
            _args = args;
            _area = TruePopup.LastArea;
            _dirty = true;
        }

        public static void Create(GameObject host)
        {
            if (_instance == null) _instance = host.AddComponent<StatCard>();
        }

        void Build()
        {
            var go = new GameObject("NineKingsStatCard");
            DontDestroyOnLoad(go);
            _canvas = go.AddComponent<Canvas>();
            _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            _canvas.sortingOrder = 32000;
            var scaler = go.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = 1f;
            _canvasRect = (RectTransform)go.transform;

            // Card: border (theme colour) around a dark body.
            _border = NewImage("Card", _canvasRect, Color.white);
            _card = _border.rectTransform;
            _card.pivot = new Vector2(0, 1);
            _card.anchorMin = _card.anchorMax = new Vector2(0, 0);
            _card.sizeDelta = new Vector2(Width, 100);
            var outer = _card.gameObject.AddComponent<VerticalLayoutGroup>();
            outer.padding = new RectOffset(3, 3, 3, 3);
            outer.childControlWidth = outer.childControlHeight = true;
            outer.childForceExpandHeight = false;
            var fit = _card.gameObject.AddComponent<ContentSizeFitter>();
            fit.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            var body = NewImage("Body", _card, Bg).rectTransform;
            var v = body.gameObject.AddComponent<VerticalLayoutGroup>();
            v.childControlWidth = v.childControlHeight = true;
            v.childForceExpandHeight = false;
            v.spacing = 0;

            // Header: icon, name, type / count.
            _header = NewImage("Header", body, Color.gray);
            var h = _header.gameObject.AddComponent<HorizontalLayoutGroup>();
            h.padding = new RectOffset(14, 16, 10, 10);
            h.spacing = 10;
            h.childAlignment = TextAnchor.MiddleLeft;
            h.childControlWidth = h.childControlHeight = true;
            h.childForceExpandWidth = false;
            _icon = NewImage("Icon", _header.rectTransform, Color.white);
            _icon.preserveAspect = true;
            var iconLe = _icon.gameObject.AddComponent<LayoutElement>();
            iconLe.preferredWidth = iconLe.preferredHeight = 72;
            _title = NewText("Title", _header.rectTransform, 42, Color.white, TextAlignmentOptions.MidlineLeft);
            _title.fontStyle = FontStyles.Bold;
            _title.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1;
            _type = NewText("Type", _header.rectTransform, 26, new Color(1, 1, 1, 0.85f), TextAlignmentOptions.MidlineRight);

            // Description.
            var descBox = NewBox("Desc", body, new RectOffset(14, 14, 10, 8));
            _desc = NewText("DescText", descBox, 28, LabelCol, TextAlignmentOptions.TopLeft);
            _desc.textWrappingMode = TextWrappingModes.Normal;

            Divider(body);

            // Stat rows.
            _rows = NewBox("Rows", body, new RectOffset(14, 14, 8, 8));
            _rows.GetComponent<VerticalLayoutGroup>().spacing = 6;

            // Enchantments.
            _enchSection = NewBox("Ench", body, new RectOffset(14, 14, 2, 8)).gameObject;
            _enchLabel = NewText("EnchLabel", _enchSection.transform, 24, SectionCol, TextAlignmentOptions.MidlineLeft);
            _enchLabel.text = "Enchantments";
            var enchList = new GameObject("EnchList", typeof(RectTransform));
            enchList.transform.SetParent(_enchSection.transform, false);
            var ev = enchList.AddComponent<VerticalLayoutGroup>();
            ev.spacing = 4;
            ev.childControlWidth = ev.childControlHeight = true;
            ev.childForceExpandHeight = false;
            var enchRow = enchList;
            _ench = (RectTransform)enchRow.transform;

            Divider(body);

            // Level and frame-rate footer.
            var foot = NewBox("Foot", body, new RectOffset(14, 14, 6, 8));
            _level = NewText("Level", foot, 34, Color.white, TextAlignmentOptions.Center);
            _footer = NewText("Footer", foot, 21, CapCol, TextAlignmentOptions.Center);

            go.SetActive(false);
        }

        Image NewImage(string name, Transform parent, Color c)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var img = go.AddComponent<Image>();
            img.color = c;
            img.raycastTarget = false;
            return img;
        }

        RectTransform NewBox(string name, Transform parent, RectOffset pad)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var v = go.AddComponent<VerticalLayoutGroup>();
            v.padding = pad;
            v.childControlWidth = v.childControlHeight = true;
            v.childForceExpandHeight = false;
            return (RectTransform)go.transform;
        }

        TextMeshProUGUI NewText(string name, Transform parent, float size, Color c, TextAlignmentOptions align)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var t = go.AddComponent<TextMeshProUGUI>();
            if (_font != null) t.font = _font;
            t.fontSize = size;
            t.color = c;
            t.alignment = align;
            t.textWrappingMode = TextWrappingModes.NoWrap;
            t.richText = true;
            t.raycastTarget = false;
            return t;
        }

        void Divider(Transform parent)
        {
            var img = NewImage("Divider", parent, new Color(1, 1, 1, 0.12f));
            var le = img.gameObject.AddComponent<LayoutElement>();
            le.preferredHeight = 2;
        }

        void Fill(TruePopup.Model m)
        {
            _border.color = m.Theme;
            _header.color = new Color(m.Theme.r * 0.75f, m.Theme.g * 0.75f, m.Theme.b * 0.75f, 1f);
            _icon.sprite = m.Icon;
            _icon.gameObject.SetActive(m.Icon != null);
            _title.text = m.Title ?? "";
            _type.text = (m.Count >= 0 ? m.Count + " units\n" : "") + "<size=80%>" + m.TypeLabel + "</size>";
            _desc.text = m.Description ?? "";
            _desc.gameObject.SetActive(!string.IsNullOrEmpty(m.Description));

            for (int i = _rows.childCount - 1; i >= 0; i--) Destroy(_rows.GetChild(i).gameObject);
            string hi = ColorUtility.ToHtmlStringRGB(m.Highlight);
            foreach (var r in m.Rows)
            {
                var row = new GameObject("Row", typeof(RectTransform));
                row.transform.SetParent(_rows, false);
                var hl = row.AddComponent<HorizontalLayoutGroup>();
                hl.childControlWidth = hl.childControlHeight = true;
                hl.childForceExpandWidth = false;
                hl.spacing = 8;
                var label = NewText("L", row.transform, 29, LabelCol, TextAlignmentOptions.MidlineLeft);
                label.text = r.Label;
                label.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1;
                var val = NewText("V", row.transform, 29, Color.white, TextAlignmentOptions.MidlineRight);
                string vcol = r.Value == "BROKEN" ? ColorUtility.ToHtmlStringRGB(WarnCol) : hi;
                val.text = "<color=#" + vcol + ">" + r.Value + (r.Warn && r.Value != "BROKEN" ? " (MAX)" : "") + "</color>";
            }

            for (int i = _ench.childCount - 1; i >= 0; i--) Destroy(_ench.GetChild(i).gameObject);
            foreach (var e in m.Enchantments)
            {
                var row = new GameObject("E", typeof(RectTransform));
                row.transform.SetParent(_ench, false);
                var hl = row.AddComponent<HorizontalLayoutGroup>();
                hl.spacing = 10;
                hl.childAlignment = TextAnchor.MiddleLeft;
                hl.childControlWidth = hl.childControlHeight = true;
                hl.childForceExpandWidth = false;
                var ic = NewImage("I", row.transform, Color.white);
                ic.sprite = e.Icon;
                ic.preserveAspect = true;
                var ile = ic.gameObject.AddComponent<LayoutElement>();
                ile.preferredWidth = ile.preferredHeight = 40;
                ic.gameObject.SetActive(e.Icon != null);
                var name = NewText("N", row.transform, 27, LabelCol, TextAlignmentOptions.MidlineLeft);
                name.text = e.Name ?? "?";
                name.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1;
                var st = NewText("S", row.transform, 27, Color.white, TextAlignmentOptions.MidlineRight);
                st.text = "<color=#" + hi + ">x" + e.Stacks + "</color>";
            }
            _enchSection.SetActive(m.Enchantments.Count > 0);

            _level.text = m.Level ?? "";
            _footer.text = m.Footer ?? "";
        }

        static bool GamePreviewActive(TerrainPopup p)
        {
            var tr = Traverse.Create(p);
            foreach (var f in new[] { "m_NextHealthText", "m_NextAttackText", "m_NextAttackSpeedText", "m_NextMoveSpeedText", "m_NextCriticalChanceText", "m_NextProjectilesText", "m_NextEffectStacksText" })
            {
                try
                {
                    var c = tr.Field(f).GetValue<Component>();
                    if (c != null && c.gameObject.activeSelf) return true;
                }
                catch { }
            }
            return false;
        }

        void SetGameAlpha(TerrainPopup p, float a)
        {
            try
            {
                var cg = Traverse.Create(p).Field("m_CanvasGroup").GetValue<CanvasGroup>();
                if (cg != null) cg.alpha = a;
            }
            catch { }
        }

        void LateUpdate()
        {
            try
            {
                var p = TerrainPopup.Instance;
                bool want = Plugin.RealPopupStats.Value && p != null && p == _popup && p.isActiveAndEnabled && !GamePreviewActive(p);
                if (!want)
                {
                    if (_canvas != null && _canvas.gameObject.activeSelf) _canvas.gameObject.SetActive(false);
                    if (_hidingGame && p != null) SetGameAlpha(p, 1f);
                    _hidingGame = false;
                    return;
                }

                if (_canvas == null)
                {
                    try { _font = Traverse.Create(p).Field("m_CardName").GetValue<TMP_Text>()?.font; } catch { }
                    Build();
                }
                if (_dirty)
                {
                    _dirty = false;
                    var model = TruePopup.Build(p, _args, _area);
                    if (model == null) { _canvas.gameObject.SetActive(false); return; }
                    Fill(model);
                }
                if (!_canvas.gameObject.activeSelf) _canvas.gameObject.SetActive(true);

                // Place the card's top-left at the game popup's top-left corner, kept on screen.
                var rt = p.transform as RectTransform;
                Vector2 screen;
                if (rt != null)
                {
                    var corners = new Vector3[4];
                    rt.GetWorldCorners(corners);
                    var pc = p.GetComponentInParent<Canvas>();
                    bool overlay = pc != null && pc.rootCanvas.renderMode == RenderMode.ScreenSpaceOverlay;
                    Camera cam = overlay ? null : (pc != null && pc.rootCanvas.worldCamera != null ? pc.rootCanvas.worldCamera : Camera.main);
                    screen = RectTransformUtility.WorldToScreenPoint(cam, corners[1]);
                }
                else screen = Camera.main != null ? (Vector2)Camera.main.WorldToScreenPoint(p.transform.position) : Vector2.zero;

                RectTransformUtility.ScreenPointToLocalPointInRectangle(_canvasRect, screen, null, out var local);
                var size = _canvasRect.rect.size;
                Vector2 pos = local + size * 0.5f; // canvas pivot is centre; card anchor is bottom-left
                float h = _card.rect.height;
                pos.x = Mathf.Clamp(pos.x, 4, Mathf.Max(4, size.x - Width - 4));
                pos.y = Mathf.Clamp(pos.y, h + 4, Mathf.Max(h + 4, size.y - 4));
                _card.anchoredPosition = pos;

                SetGameAlpha(p, 0f);
                _hidingGame = true;
            }
            catch (Exception e) { Plugin.Once("statCardUpdate", e); }
        }
    }
}
