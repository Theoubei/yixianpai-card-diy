using System;
using System.Globalization;
using CardDiy.Core;
using Yx.ModSdk;
using Yx.Shared;

namespace CardDiy
{
    /// <summary>
    /// 卡牌 DIY 编辑器 Mod 入口（v0.3.0）：
    ///   - 纯 Core 层：卡牌模型（含 6 字卡名硬限、能品/逸品品质）、官方词条数值配色、纯托管 PNG 解码、JSON v3。
    ///   - 游戏绑定层（#if YX_GAME）：静默离屏原生 CardItem 渲染器 + 非阻塞本机 HTTP 桥接 + Edge 独立桌面窗工作台。
    /// </summary>
    public sealed class CardDiyMod : YxMod
    {
        public const string LibraryDataKey = "libraryJson";

        readonly DiyCardLibrary _library = new DiyCardLibrary();
        ConfigEntry<string> _defaultAuthor;
        ConfigEntry<string> _exportFolderName;
        ConfigEntry<int> _studioPort;
        ConfigEntry<bool> _showLauncherPill;
        ConfigEntry<bool> _autoSave;
        ConfigEntry<bool> _showToast;
        int _toggleCount;
#if YX_GAME
        Game.OffscreenCardStudio _studio;
        Game.LocalHttpBridge _bridge;
        Game.InGameLauncherPill _pill;
        ISubscription _pumpSub;
        float _lastTickErrorTime = -100f;
#endif

        public DiyCardLibrary Library { get { return _library; } }
        public int ToggleCount { get { return _toggleCount; } }
        public string DefaultAuthor { get { return _defaultAuthor != null ? _defaultAuthor.Value : ""; } }
        public string ExportFolderName { get { return _exportFolderName != null ? _exportFolderName.Value : "CardDiy"; } }

        public override void OnLoad(ModContext ctx)
        {
            _defaultAuthor = ctx.Config.Bind("general", "defaultAuthor", "道友", "新建 DIY 卡牌时的默认作者署名");
            _exportFolderName = ctx.Config.Bind("general", "exportFolder", "CardDiy", "本地数据根目录名（含 JSON、Images/ 立绘与 Exports/ 成品）");
            _studioPort = ctx.Config.Bind("general", "studioPort", 28491, "本机独立工作台优先端口（仅监听 127.0.0.1，占用时自动顺延）");
            _showLauncherPill = ctx.Config.Bind("general", "showLauncherPill", true, "在游戏右上角显示极简「DIY工作台」重开小按钮");
            _autoSave = ctx.Config.Bind("general", "autoSave", true, "编辑变动时自动同步保存到 MOD 管理器数据");
            _showToast = ctx.Config.Bind("general", "showToast", true, "状态变化时在屏幕上方显示提示");

            string savedJson = ctx.Data.Get<string>(LibraryDataKey, "");
            if (!_library.LoadFromStorageJson(savedJson))
            {
                _library.EnsureDefaultCards();
            }

            if (!ctx.Input.RegisterHotkey("toggleEditor", "F9", ToggleEditor))
            {
                ctx.Log.Warn("热键 F9 被占用，请在 MOD 管理器中为「toggleEditor」重新指定热键");
            }

#if YX_GAME
            StartStudioBridge(ctx);
#endif

            ctx.Log.Info("卡牌 DIY 工作台 v0.5.0 已加载，当前卡库 " + _library.Count.ToString(CultureInfo.InvariantCulture) + " 张牌（按 F9 打开独立桌面窗）");
        }

        public override void OnGameReady()
        {
#if YX_GAME
            Game.DiyFileStorage.EnsureWorkspaceDirectories(ExportFolderName);
            if (_showLauncherPill != null && _showLauncherPill.Value)
            {
                if (_pill == null) _pill = new Game.InGameLauncherPill(Context, ToggleEditor);
                _pill.ShowIfReady();
            }
            if (_showToast != null && _showToast.Value)
            {
                string key = Context.Input.GetBinding("toggleEditor");
                if (string.IsNullOrEmpty(key)) key = "F9";
                Yx.ModSdk.Unity.Ui.Toast("卡牌 DIY 工作台已就绪（按 " + key + " 打开独立编辑窗）");
            }
#endif
        }

        public override void OnSceneChanged(GameScene scene)
        {
#if YX_GAME
            if (_showLauncherPill != null && _showLauncherPill.Value && _pill != null)
            {
                _pill.ShowIfReady();
            }
#endif
        }

        public override void OnDisable()
        {
            SaveLibraryIfEnabled();
#if YX_GAME
            if (_pumpSub != null)
            {
                _pumpSub.Cancel();
                _pumpSub = null;
            }
            if (_bridge != null)
            {
                _bridge.Stop();
                _bridge = null;
            }
            if (_studio != null)
            {
                _studio.Dispose();
                _studio = null;
            }
            if (_pill != null)
            {
                _pill.Destroy();
                _pill = null;
            }
#endif
        }

        public void ToggleEditor()
        {
            _toggleCount++;
#if YX_GAME
            try
            {
                if (_bridge == null || !_bridge.IsRunning)
                {
                    StartStudioBridge(Context);
                }
                if (_bridge == null || !_bridge.IsRunning)
                {
                    NotifyUser("本地工作台服务启动失败，请查看 MOD 管理器日志");
                    return;
                }
                string mode;
                if (Game.StudioLauncher.OpenExternalWindow(Context, _bridge.Port, _bridge.SessionToken, out mode))
                {
                    NotifyUser("已打开 DIY 独立工作台（" + mode + "）");
                }
                else
                {
                    NotifyUser("打开工作台失败：" + mode);
                }
            }
            catch (Exception ex)
            {
                if (Context != null) Context.Log.Warn("打开工作台异常：" + ex.Message);
                NotifyUser("打开工作台异常：" + ex.Message);
            }
#else
            Context.Log.Info("carddiy:toggle count=" + _toggleCount.ToString(CultureInfo.InvariantCulture));
#endif
        }

#if YX_GAME
        void StartStudioBridge(ModContext ctx)
        {
            Game.DiyFileStorage.EnsureWorkspaceDirectories(ExportFolderName);
            if (_studio == null) _studio = new Game.OffscreenCardStudio(ctx, ExportFolderName);
            if (_bridge == null) _bridge = new Game.LocalHttpBridge(ctx, this, _studio);
            if (!_bridge.IsRunning)
            {
                int port = _studioPort != null ? _studioPort.Value : 28491;
                _bridge.Start(port);
            }
            if (_pumpSub == null)
            {
                _pumpSub = ctx.MainThread.EveryFrame(OnBridgeTick);
            }
        }

        void OnBridgeTick()
        {
            try
            {
                if (_studio != null) _studio.Tick();
                if (_bridge != null) _bridge.Tick();
            }
            catch (Exception ex)
            {
                float now = UnityEngine.Time.unscaledTime;
                if (now - _lastTickErrorTime >= 5f)
                {
                    _lastTickErrorTime = now;
                    if (Context != null) Context.Log.Warn("工作台帧调度异常：" + ex.Message);
                }
            }
        }
#endif

        public void SaveLibraryIfEnabled()
        {
            if (_autoSave != null && !_autoSave.Value) return;
            SaveLibraryNow();
        }

        public void SaveLibraryNow()
        {
            if (Context == null) return;
            bool truncated;
            string compact = _library.BuildStorageJson(out truncated);
            if (truncated)
            {
                Context.Log.Warn("卡库序列化体积接近 256KB 上限，建议先导出到本地 JSON 文件备份");
            }
            Context.Data.Set(LibraryDataKey, compact);
        }

        public void NotifyUser(string message)
        {
            if (string.IsNullOrEmpty(message)) return;
            Context.Log.Info("carddiy: " + message);
#if YX_GAME
            if (_showToast != null && _showToast.Value)
            {
                Yx.ModSdk.Unity.Ui.Toast(message);
            }
#endif
        }
    }
}
