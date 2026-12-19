#if YX_GAME
using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Yx.ModSdk;
using Yx.ModSdk.Unity;

namespace CardDiy.Game
{
    public enum DiyButtonStyle
    {
        Primary,     // 鎏金主按钮（导出/新建/导入）
        Secondary,   // 墨玉次按钮（切换/常规操作）
        TabActive,   // 激活标签页（金边亮玉）
        TabInactive, // 未激活标签页（暗石）
        Danger,      // 绯红危险按钮（删除）
        Close        // 右上角关闭按钮
    }

    /// <summary>
    /// 仿官方修仙墨玉鎏金皮肤与控件工厂。
    /// 自动尝试从游戏根 Canvas 采集原生窗框/标题横幅/按钮贴图与字体，采集不到时使用典雅墨玉鎏金保底配色。
    /// 同时强制规范所有按钮文本的左右留白与省略模式，彻底避免文字重叠溢出。
    /// </summary>
    public sealed class DiyTheme
    {
        public static readonly Color WindowBg = new Color(0.055f, 0.070f, 0.088f, 0.97f);
        public static readonly Color HeaderBg = new Color(0.105f, 0.125f, 0.155f, 0.99f);
        public static readonly Color SectionBg = new Color(0.075f, 0.095f, 0.118f, 0.94f);
        public static readonly Color InputBg = new Color(0.032f, 0.042f, 0.058f, 1.0f);
        public static readonly Color AntiqueGold = new Color(0.89f, 0.76f, 0.45f, 1.0f);
        public static readonly Color DividerBronze = new Color(0.56f, 0.47f, 0.30f, 0.52f);
        public static readonly Color TextParchment = new Color(0.95f, 0.93f, 0.87f, 1.0f);
        public static readonly Color TextMuted = new Color(0.70f, 0.75f, 0.80f, 1.0f);
        public static readonly Color StatusOk = new Color(0.68f, 0.88f, 0.78f, 1.0f);
        public static readonly Color StatusWarn = new Color(0.95f, 0.74f, 0.42f, 1.0f);

        readonly UiKit _ui;
        bool _harvested;
        Sprite _windowSprite;
        Sprite _bannerSprite;
        Sprite _primaryBtnSprite;
        Sprite _secondaryBtnSprite;
        Sprite _closeBtnSprite;
        TMP_FontAsset _font;
        Material _fontMaterial;

        public DiyTheme(UiKit ui)
        {
            _ui = ui;
        }

        public TMP_FontAsset Font
        {
            get
            {
                Harvest();
                if (_font != null) return _font;
                return Ui.FindFont();
            }
        }

        public void Harvest()
        {
            if (_harvested) return;
            _harvested = true;
            try
            {
                Canvas root = Ui.FindRootCanvas();
                if (root == null) return;
                Transform[] all = root.GetComponentsInChildren<Transform>(true);
                for (int i = 0; i < all.Length; i++)
                {
                    Transform t = all[i];
                    if (t == null) continue;
                    string n = t.name;
                    Image img = t.GetComponent<Image>();
                    if (img != null && img.sprite != null)
                    {
                        if (_windowSprite == null && n == "Window" && t.parent != null && t.parent.name == "ScoreboardPanel")
                            _windowSprite = img.sprite;
                        if (_bannerSprite == null && (n == "TitleBG" || n == "TtitleBG"))
                            _bannerSprite = img.sprite;
                        if (_primaryBtnSprite == null && (n == "ConfirmBtn" || n == "ReadyCountdownButton"))
                            _primaryBtnSprite = img.sprite;
                        if (_secondaryBtnSprite == null && (n == "RefreshButton" || n == "CardScrollOperationButton"))
                            _secondaryBtnSprite = img.sprite;
                        if (_closeBtnSprite == null && n == "CloseButton")
                            _closeBtnSprite = img.sprite;
                    }
                    if (_font == null && (n == "RoundLabel" || n == "TitleLabel"))
                    {
                        TextMeshProUGUI tmp = t.GetComponent<TextMeshProUGUI>();
                        if (tmp != null && tmp.font != null)
                        {
                            _font = tmp.font;
                            _fontMaterial = tmp.fontSharedMaterial;
                        }
                    }
                }
            }
            catch (Exception)
            {
                // 保底配色即可
            }
        }

        public void ApplyWindowChrome(GameObject root)
        {
            if (root == null) return;
            Harvest();
            Image bg = root.GetComponent<Image>();
            if (bg != null)
            {
                if (_windowSprite != null)
                {
                    bg.sprite = _windowSprite;
                    bg.type = Image.Type.Sliced;
                    bg.color = Color.white;
                }
                else
                {
                    bg.color = WindowBg;
                }
            }

            // 暗玉内衬 + 鎏金细框，确保在任意游戏画面上都有高对比度
            GameObject border = CreateStretchChild(root.transform, "GoldBorder", 0f, 0f, 0f, 0f);
            Image bImg = border.AddComponent<Image>();
            bImg.color = new Color(0.76f, 0.62f, 0.34f, 0.42f);
            bImg.raycastTarget = false;
            border.transform.SetAsFirstSibling();

            GameObject inner = CreateStretchChild(root.transform, "InnerSurface", 2f, 2f, -2f, -2f);
            Image iImg = inner.AddComponent<Image>();
            iImg.color = WindowBg;
            iImg.raycastTarget = false;
            inner.transform.SetSiblingIndex(1);
        }

        public GameObject CreateSection(Transform parent, string name, float x, float y, float w, float h)
        {
            GameObject row = _ui.Row(parent, name, new Vector2(x, y), new Vector2(w, h), SectionBg);
            // 顶部细铜金装饰线
            GameObject topLine = CreateTopLeftChild(row.transform, "TopLine", 0f, 0f, w, 1.5f);
            Image lineImg = topLine.AddComponent<Image>();
            lineImg.color = DividerBronze;
            lineImg.raycastTarget = false;
            return row;
        }

        public void AddHorizontalDivider(Transform parent, string name, float x, float y, float w)
        {
            GameObject go = CreateTopLeftChild(parent, name, x, y, w, 1.2f);
            Image img = go.AddComponent<Image>();
            img.color = DividerBronze;
            img.raycastTarget = false;
        }

        public TextMeshProUGUI CreateLabel(Transform parent, string name, string text, float x, float y, float w, float h, float fontSize, Color color, bool bold, TextAlignmentOptions align)
        {
            TextMeshProUGUI lbl = _ui.Label(parent, name, text ?? "", new Vector2(x, y), new Vector2(w, h), fontSize);
            ApplyTextStyle(lbl, fontSize, color, bold, align, false);
            return lbl;
        }

        public void ApplyTextStyle(TextMeshProUGUI lbl, float fontSize, Color color, bool bold, TextAlignmentOptions align, bool wrap)
        {
            if (lbl == null) return;
            Harvest();
            TMP_FontAsset f = Font;
            if (f != null) lbl.font = f;
            if (_fontMaterial != null && f == _font) lbl.fontSharedMaterial = _fontMaterial;
            lbl.fontSize = fontSize;
            lbl.fontStyle = bold ? FontStyles.Bold : FontStyles.Normal;
            lbl.color = color;
            lbl.alignment = align;
            lbl.enableWordWrapping = wrap;
            lbl.overflowMode = wrap ? TextOverflowModes.Overflow : TextOverflowModes.Ellipsis;
            lbl.raycastTarget = false;
        }

        public UiButton CreateButton(Transform parent, string name, string text, float x, float y, float w, float h, DiyButtonStyle style, Action onClick, float fontSize)
        {
            Harvest();
            UiButton btn = _ui.TextButton(parent, name, text ?? "", new Vector2(x, y), new Vector2(w, h), onClick);
            if (btn == null || btn.GameObject == null) return btn;

            Image img = btn.GameObject.GetComponent<Image>();
            Button uBtn = btn.GameObject.GetComponent<Button>();
            TextMeshProUGUI label = btn.GameObject.GetComponentInChildren<TextMeshProUGUI>();

            if (label != null)
            {
                ApplyTextStyle(label, fontSize, TextParchment, true, TextAlignmentOptions.Center, false);
                RectTransform rt = label.rectTransform;
                rt.anchorMin = Vector2.zero;
                rt.anchorMax = Vector2.one;
                rt.offsetMin = new Vector2(6f, 2f);
                rt.offsetMax = new Vector2(-6f, -2f);
                label.margin = Vector4.zero;
                label.text = text ?? "";
            }

            ApplyButtonStyle(img, uBtn, label, style);
            return btn;
        }

        public void SetButtonStyle(UiButton btn, DiyButtonStyle style)
        {
            if (btn == null || !btn.IsAlive || btn.GameObject == null) return;
            Image img = btn.GameObject.GetComponent<Image>();
            Button uBtn = btn.GameObject.GetComponent<Button>();
            TextMeshProUGUI label = btn.GameObject.GetComponentInChildren<TextMeshProUGUI>();
            ApplyButtonStyle(img, uBtn, label, style);
        }

        public UiInput CreateTextInput(Transform parent, string name, float x, float y, float w, float h, int maxLength, Action<string> onEndEdit, float fontSize, bool multiLine)
        {
            UiInput input = _ui.TextInput(parent, name, new Vector2(x, y), new Vector2(w, h), maxLength, onEndEdit);
            StyleInputChild(parent, name, fontSize, multiLine);
            return input;
        }

        public UiInput CreateNumberInput(Transform parent, string name, float x, float y, float w, float h, int maxDigits, Action<string> onEndEdit, float fontSize)
        {
            UiInput input = _ui.NumberInput(parent, name, new Vector2(x, y), new Vector2(w, h), maxDigits, onEndEdit);
            StyleInputChild(parent, name, fontSize, false);
            return input;
        }

        void StyleInputChild(Transform parent, string childName, float fontSize, bool multiLine)
        {
            if (parent == null) return;
            Transform t = parent.Find(childName);
            if (t == null) return;

            Image bg = t.GetComponent<Image>();
            if (bg != null) bg.color = InputBg;

            TMP_InputField field = t.GetComponent<TMP_InputField>();
            if (field == null) return;
            field.lineType = multiLine ? TMP_InputField.LineType.MultiLineNewline : TMP_InputField.LineType.SingleLine;
            if (field.textComponent != null)
            {
                TMP_FontAsset f = Font;
                if (f != null) field.textComponent.font = f;
                field.textComponent.fontSize = fontSize;
                field.textComponent.color = TextParchment;
                field.textComponent.enableWordWrapping = multiLine;
                field.textComponent.alignment = multiLine ? TextAlignmentOptions.TopLeft : TextAlignmentOptions.MidlineLeft;
            }
        }

        void ApplyButtonStyle(Image img, Button uBtn, TextMeshProUGUI label, DiyButtonStyle style)
        {
            if (img == null || uBtn == null) return;
            ColorBlock cb = uBtn.colors;
            cb.colorMultiplier = 1f;
            cb.fadeDuration = 0.08f;

            if (style == DiyButtonStyle.Primary)
            {
                if (_primaryBtnSprite != null)
                {
                    img.sprite = _primaryBtnSprite;
                    img.type = Image.Type.Sliced;
                    img.color = Color.white;
                    cb.normalColor = Color.white;
                    cb.highlightedColor = new Color(1.08f, 1.08f, 1.08f, 1f);
                    cb.pressedColor = new Color(0.86f, 0.86f, 0.86f, 1f);
                }
                else
                {
                    img.sprite = null;
                    img.color = new Color(0.66f, 0.47f, 0.19f, 1f);
                    cb.normalColor = img.color;
                    cb.highlightedColor = new Color(0.78f, 0.56f, 0.24f, 1f);
                    cb.pressedColor = new Color(0.50f, 0.34f, 0.13f, 1f);
                }
                cb.disabledColor = new Color(0.32f, 0.28f, 0.22f, 0.55f);
                if (label != null) label.color = new Color(1f, 0.96f, 0.86f, 1f);
            }
            else if (style == DiyButtonStyle.TabActive)
            {
                img.sprite = null;
                img.color = new Color(0.24f, 0.31f, 0.28f, 1f);
                cb.normalColor = img.color;
                cb.highlightedColor = new Color(0.28f, 0.37f, 0.34f, 1f);
                cb.pressedColor = new Color(0.18f, 0.24f, 0.22f, 1f);
                cb.disabledColor = new Color(0.16f, 0.18f, 0.20f, 0.55f);
                if (label != null) label.color = AntiqueGold;
            }
            else if (style == DiyButtonStyle.TabInactive)
            {
                img.sprite = null;
                img.color = new Color(0.11f, 0.14f, 0.17f, 0.96f);
                cb.normalColor = img.color;
                cb.highlightedColor = new Color(0.16f, 0.20f, 0.24f, 1f);
                cb.pressedColor = new Color(0.09f, 0.11f, 0.14f, 1f);
                cb.disabledColor = new Color(0.10f, 0.12f, 0.14f, 0.5f);
                if (label != null) label.color = TextMuted;
            }
            else if (style == DiyButtonStyle.Danger)
            {
                img.sprite = null;
                img.color = new Color(0.52f, 0.17f, 0.16f, 0.96f);
                cb.normalColor = img.color;
                cb.highlightedColor = new Color(0.66f, 0.22f, 0.20f, 1f);
                cb.pressedColor = new Color(0.38f, 0.12f, 0.11f, 1f);
                cb.disabledColor = new Color(0.28f, 0.16f, 0.16f, 0.55f);
                if (label != null) label.color = new Color(1f, 0.90f, 0.90f, 1f);
            }
            else if (style == DiyButtonStyle.Close)
            {
                if (_closeBtnSprite != null)
                {
                    img.sprite = _closeBtnSprite;
                    img.type = Image.Type.Simple;
                    img.color = Color.white;
                    if (label != null) label.text = "";
                    cb.normalColor = Color.white;
                    cb.highlightedColor = new Color(1.15f, 1.15f, 1.15f, 1f);
                    cb.pressedColor = new Color(0.82f, 0.82f, 0.82f, 1f);
                }
                else
                {
                    img.sprite = null;
                    img.color = new Color(0.46f, 0.16f, 0.16f, 0.92f);
                    cb.normalColor = img.color;
                    cb.highlightedColor = new Color(0.62f, 0.22f, 0.20f, 1f);
                    cb.pressedColor = new Color(0.36f, 0.12f, 0.12f, 1f);
                    if (label != null) label.color = Color.white;
                }
                cb.disabledColor = new Color(0.4f, 0.4f, 0.4f, 0.5f);
            }
            else // Secondary
            {
                if (_secondaryBtnSprite != null)
                {
                    img.sprite = _secondaryBtnSprite;
                    img.type = Image.Type.Sliced;
                    img.color = Color.white;
                    cb.normalColor = Color.white;
                    cb.highlightedColor = new Color(1.08f, 1.08f, 1.08f, 1f);
                    cb.pressedColor = new Color(0.86f, 0.86f, 0.86f, 1f);
                }
                else
                {
                    img.sprite = null;
                    img.color = new Color(0.16f, 0.22f, 0.25f, 0.96f);
                    cb.normalColor = img.color;
                    cb.highlightedColor = new Color(0.22f, 0.30f, 0.34f, 1f);
                    cb.pressedColor = new Color(0.11f, 0.16f, 0.19f, 1f);
                }
                cb.disabledColor = new Color(0.14f, 0.17f, 0.19f, 0.55f);
                if (label != null) label.color = TextParchment;
            }

            uBtn.colors = cb;
        }

        public static GameObject CreateTopLeftChild(Transform parent, string name, float x, float y, float w, float h)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer));
            go.transform.SetParent(parent, false);
            RectTransform rt = go.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0f, 1f);
            rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 1f);
            rt.anchoredPosition = new Vector2(x, y);
            rt.sizeDelta = new Vector2(w, h);
            return go;
        }

        public static GameObject CreateStretchChild(Transform parent, string name, float left, float bottom, float right, float top)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer));
            go.transform.SetParent(parent, false);
            RectTransform rt = go.GetComponent<RectTransform>();
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = new Vector2(left, bottom);
            rt.offsetMax = new Vector2(right, top);
            return go;
        }
    }
}
#endif
