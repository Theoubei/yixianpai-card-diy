#if YX_GAME
using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Yx.ModSdk.Unity;

namespace CardDiy.Game
{
    public enum DiyButtonStyle { Primary, Secondary }

    /// <summary>游戏内入口浮标样式与精简 RectTransform 构造辅助。</summary>
    public sealed class DiyTheme
    {
        readonly UiKit _ui;
        bool _harvested;
        Sprite _primaryBtnSprite;
        Sprite _secondaryBtnSprite;
        TMP_FontAsset _font;
        Material _fontMaterial;

        public DiyTheme(UiKit ui) { _ui = ui; }

        void Harvest()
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
                        if (_primaryBtnSprite == null && (n == "ConfirmBtn" || n == "ReadyCountdownButton")) _primaryBtnSprite = img.sprite;
                        if (_secondaryBtnSprite == null && (n == "RefreshButton" || n == "CardScrollOperationButton")) _secondaryBtnSprite = img.sprite;
                    }
                    if (_font == null && (n == "RoundLabel" || n == "TitleLabel"))
                    {
                        TextMeshProUGUI tmp = t.GetComponent<TextMeshProUGUI>();
                        if (tmp != null && tmp.font != null) { _font = tmp.font; _fontMaterial = tmp.fontSharedMaterial; }
                    }
                }
            }
            catch (Exception) { }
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
                TMP_FontAsset f = _font != null ? _font : Ui.FindFont();
                if (f != null) label.font = f;
                if (_fontMaterial != null && f == _font) label.fontSharedMaterial = _fontMaterial;
                label.fontSize = fontSize;
                label.fontStyle = FontStyles.Bold;
                label.color = style == DiyButtonStyle.Primary ? new Color(1f, 0.96f, 0.86f, 1f) : new Color(0.95f, 0.93f, 0.87f, 1f);
                label.alignment = TextAlignmentOptions.Center;
                label.enableWordWrapping = false;
                label.overflowMode = TextOverflowModes.Ellipsis;
                label.raycastTarget = false;
                RectTransform rt = label.rectTransform;
                rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one;
                rt.offsetMin = new Vector2(6f, 2f); rt.offsetMax = new Vector2(-6f, -2f);
                label.margin = Vector4.zero;
                label.text = text ?? "";
            }

            if (img != null && uBtn != null)
            {
                ColorBlock cb = uBtn.colors;
                cb.colorMultiplier = 1f;
                cb.fadeDuration = 0.08f;
                Sprite sp = style == DiyButtonStyle.Primary ? _primaryBtnSprite : _secondaryBtnSprite;
                if (sp != null)
                {
                    img.sprite = sp; img.type = Image.Type.Sliced; img.color = Color.white;
                    cb.normalColor = Color.white;
                    cb.highlightedColor = new Color(1.08f, 1.08f, 1.08f, 1f);
                    cb.pressedColor = new Color(0.86f, 0.86f, 0.86f, 1f);
                }
                else
                {
                    img.sprite = null;
                    img.color = style == DiyButtonStyle.Primary ? new Color(0.66f, 0.47f, 0.19f, 1f) : new Color(0.15f, 0.21f, 0.27f, 1f);
                    cb.normalColor = img.color;
                    cb.highlightedColor = style == DiyButtonStyle.Primary ? new Color(0.78f, 0.56f, 0.24f, 1f) : new Color(0.21f, 0.29f, 0.37f, 1f);
                    cb.pressedColor = style == DiyButtonStyle.Primary ? new Color(0.50f, 0.34f, 0.13f, 1f) : new Color(0.11f, 0.16f, 0.21f, 1f);
                }
                uBtn.colors = cb;
            }
            return btn;
        }

        public static GameObject CreateTopLeftChild(Transform parent, string name, float x, float y, float w, float h)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer));
            go.transform.SetParent(parent, false);
            RectTransform rt = go.GetComponent<RectTransform>();
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0f, 1f);
            rt.anchoredPosition = new Vector2(x, y);
            rt.sizeDelta = new Vector2(w, h);
            return go;
        }

        public static GameObject CreateStretchChild(Transform parent, string name, float left, float bottom, float right, float top)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer));
            go.transform.SetParent(parent, false);
            RectTransform rt = go.GetComponent<RectTransform>();
            rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one;
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.offsetMin = new Vector2(left, bottom);
            rt.offsetMax = new Vector2(right, top);
            return go;
        }
    }
}
#endif
