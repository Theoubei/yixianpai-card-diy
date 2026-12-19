#if YX_GAME
using System;
using UnityEngine;
using Yx.ModSdk;
using Yx.ModSdk.Unity;

namespace CardDiy.Game
{
    /// <summary>
    /// 游戏内极简重开入口浮标（右上角，不遮挡对局操作，可一键隐藏或按 F9 直接打开独立工作台）。
    /// </summary>
    public sealed class InGameLauncherPill
    {
        readonly ModContext _ctx;
        readonly UiKit _ui;
        readonly DiyTheme _theme;
        readonly Action _onOpenStudio;

        GameObject _root;
        bool _dismissed;

        public InGameLauncherPill(ModContext ctx, Action onOpenStudio)
        {
            _ctx = ctx;
            _ui = new UiKit(ctx);
            _theme = new DiyTheme(_ui);
            _onOpenStudio = onOpenStudio;
        }

        public void ShowIfReady()
        {
            if (_dismissed) return;
            if (_root != null)
            {
                _root.SetActive(true);
                return;
            }

            var topRight = new Vector2(1f, 1f);
            _root = _ui.Panel("YxCardDiyPill", topRight, topRight, new Vector2(-14f, -14f), new Vector2(168f, 32f), new Color(0.055f, 0.070f, 0.088f, 0.90f), true);
            if (_root == null) return;

            string key = _ctx.Input.GetBinding("toggleEditor");
            if (string.IsNullOrEmpty(key)) key = "F9";
            _theme.CreateButton(_root.transform, "OpenBtn", "DIY工作台(" + key + ")", 2f, -2f, 134f, 28f, DiyButtonStyle.Primary, OnOpenClick, 12f);
            _theme.CreateButton(_root.transform, "HideBtn", "×", 138f, -2f, 28f, 28f, DiyButtonStyle.Secondary, OnDismissClick, 14f);
        }

        void OnOpenClick()
        {
            if (_onOpenStudio != null) _onOpenStudio();
        }

        void OnDismissClick()
        {
            _dismissed = true;
            if (_root != null) _root.SetActive(false);
        }

        public void Destroy()
        {
            _ui.DestroyAll();
            _root = null;
        }
    }
}
#endif
