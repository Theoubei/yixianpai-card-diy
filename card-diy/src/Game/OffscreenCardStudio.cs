#if YX_GAME
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;
using CardDiy.Core;
using UnityEngine;
using UnityEngine.UI;
using Yx.ModSdk;
using Yx.ModSdk.Unity;

namespace CardDiy.Game
{
    public sealed class StudioCaptureResult
    {
        public bool Ok;
        public string Error;
        public string Warning;
        public string SavedPath;
        public byte[] PngBytes;
        public bool UsingNativePrefab;
    }

    public sealed class AnimCaptureStatus
    {
        public string State; // "idle" | "capturing" | "done" | "error"
        public int Captured;
        public int Total;
        public int Fps;
        public string Error;
    }

    /// <summary>
    /// 游戏端离屏静默原生渲染与逐帧采集引擎。
    /// 所有渲染节点挂在一个 CanvasGroup.alpha = 0（不挡点击、对玩家完全不可见）的居中容器下；
    /// 截图瞬间由 UICaptureUtil.CaptureTransparentPng 重挂到隔离透明画布渲染，因此游戏画面零闪烁、
    /// 输出全不透明透明底 PNG，且能品/逸品流光 Shader 正常按帧演进。
    /// </summary>
    public sealed class OffscreenCardStudio
    {
        const float SingleCardW = 280f;
        const float SingleCardH = 416f;
        const float SinglePad = 32f;

        const float TrioCardW = 200f;
        const float TrioCardH = 296f;
        const float TrioGap = 20f;
        const float TrioPad = 28f;

        readonly ModContext _ctx;
        readonly string _exportFolderName;
        readonly CustomArtLoader _artLoader;

        GameObject _hiddenRoot;
        RectTransform _singleCaptureRect;
        DiyCardView _singleView;
        RectTransform _trioCaptureRect;
        readonly DiyCardView[] _trioViews = new DiyCardView[3];
        RectTransform _artExtractRect;
        Image _artExtractImage;
        CancellationTokenSource _artExtractCts;

        // 正在执行的单次渲染/提取任务（帧状态机，无 async/await）
        bool _hasPendingRender;
        bool _pendingRenderTrio;
        bool _pendingRenderSave;
        float _pendingRenderScale;
        DiyCard _pendingRenderCard;
        string _pendingRenderWarn;
        float _pendingRenderElapsed;
        Action<StudioCaptureResult> _pendingRenderCallback;

        bool _hasPendingArtExtract;
        int _pendingArtCardId;
        int _pendingArtSkinId;
        bool _pendingArtSave;
        string _pendingArtCardName;
        float _pendingArtElapsed;
        Action<StudioCaptureResult> _pendingArtCallback;

        // 动效逐帧采集会话（供独立工作台编码 GIF89a）
        string _animState = "idle";
        string _animError = "";
        bool _animTrio;
        int _animTotalFrames;
        int _animFps = 15;
        float _animCaptureScale = 1.0f;
        float _animWarmupElapsed;
        bool _animWarmedUp;
        float _animNextCaptureTimer;
        DiyCard _animCard;
        readonly List<byte[]> _animFrames = new List<byte[]>();

        public OffscreenCardStudio(ModContext ctx, string exportFolderName)
        {
            _ctx = ctx;
            _exportFolderName = exportFolderName;
            _artLoader = new CustomArtLoader(exportFolderName);
        }

        public bool IsBusy
        {
            get { return _hasPendingRender || _hasPendingArtExtract || _animState == "capturing"; }
        }

        public bool EnsureBuilt()
        {
            if (_hiddenRoot != null) return true;
            Canvas rootCanvas = Ui.FindRootCanvas();
            if (rootCanvas == null) return false;

            try
            {
                _hiddenRoot = new GameObject("YxCardDiyOffscreenStudio", typeof(RectTransform), typeof(CanvasGroup));
                _hiddenRoot.transform.SetParent(rootCanvas.transform, false);
                _hiddenRoot.transform.SetAsFirstSibling();

                RectTransform rt = _hiddenRoot.GetComponent<RectTransform>();
                rt.anchorMin = new Vector2(0.5f, 0.5f);
                rt.anchorMax = new Vector2(0.5f, 0.5f);
                rt.pivot = new Vector2(0.5f, 0.5f);
                rt.anchoredPosition = Vector2.zero;
                rt.sizeDelta = new Vector2(900f, 520f);

                // 对游戏画面完全透明且不拦截输入；CaptureTransparentPng 临时重挂到隔离画布时自动满不透明渲染
                CanvasGroup cg = _hiddenRoot.GetComponent<CanvasGroup>();
                cg.alpha = 0f;
                cg.blocksRaycasts = false;
                cg.interactable = false;

                // 1. 单卡渲染容器
                float sw = SingleCardW + SinglePad * 2f;
                float sh = SingleCardH + SinglePad * 2f;
                GameObject sGo = CreateCenteredChild(_hiddenRoot.transform, "SingleCaptureBox", sw, sh);
                _singleCaptureRect = sGo.GetComponent<RectTransform>();
                _singleView = new DiyCardView(_ctx, SingleCardW, SingleCardH);
                _singleView.Build(sGo.transform, "SingleCard", new Vector2(SinglePad, -SinglePad));

                // 2. 1/2/3 级三连渲染容器
                float tw = TrioCardW * 3f + TrioGap * 2f + TrioPad * 2f;
                float th = TrioCardH + TrioPad * 2f;
                GameObject tGo = CreateCenteredChild(_hiddenRoot.transform, "TrioCaptureBox", tw, th);
                _trioCaptureRect = tGo.GetComponent<RectTransform>();
                for (int i = 0; i < 3; i++)
                {
                    float x = TrioPad + i * (TrioCardW + TrioGap);
                    _trioViews[i] = new DiyCardView(_ctx, TrioCardW, TrioCardH);
                    _trioViews[i].Build(tGo.transform, "TrioCard_" + (i + 1).ToString(CultureInfo.InvariantCulture), new Vector2(x, -TrioPad));
                }

                // 3. 纯净原版立绘提取节点
                GameObject artGo = CreateCenteredChild(_hiddenRoot.transform, "ArtExtractBox", 256f, 256f);
                _artExtractRect = artGo.GetComponent<RectTransform>();
                _artExtractImage = artGo.AddComponent<Image>();
                _artExtractImage.color = Color.white;
                _artExtractImage.preserveAspect = true;
                _artExtractImage.raycastTarget = false;

                return true;
            }
            catch (Exception ex)
            {
                if (_ctx != null) _ctx.Log.Warn("离屏渲染工作台初始化失败：" + ex.Message);
                Dispose();
                return false;
            }
        }

        public void RequestRenderCard(DiyCard card, bool trio, bool saveToDisk, float scale, Action<StudioCaptureResult> onComplete)
        {
            if (card == null)
            {
                onComplete(FailResult("卡牌数据为空"));
                return;
            }
            if (!EnsureBuilt())
            {
                onComplete(FailResult("游戏界面 Canvas 尚未就绪，请进入大厅后再试"));
                return;
            }
            if (_hasPendingRender)
            {
                // 取消旧的排队预览请求（优先响应最新编辑）
                Action<StudioCaptureResult> oldCb = _pendingRenderCallback;
                _hasPendingRender = false;
                _pendingRenderCallback = null;
                if (oldCb != null) oldCb(FailResult("已被更新的预览请求取代"));
            }

            card.Normalize();
            _pendingRenderCard = card;
            _pendingRenderTrio = trio;
            _pendingRenderSave = saveToDisk;
            _pendingRenderScale = scale > 0.1f ? scale : 1.5f;
            _pendingRenderElapsed = 0f;
            _pendingRenderWarn = null;
            _pendingRenderCallback = onComplete;

            if (trio)
            {
                for (int i = 0; i < 3; i++)
                {
                    string w;
                    _trioViews[i].Render(card, i + 1, _artLoader, out w);
                    if (_pendingRenderWarn == null && !string.IsNullOrEmpty(w)) _pendingRenderWarn = w;
                }
            }
            else
            {
                string w;
                _singleView.Render(card, card.StarLevel, _artLoader, out w);
                _pendingRenderWarn = w;
            }

            _hasPendingRender = true;
        }

        public void RequestExtractOfficialArt(int cardId, int skinId, string cardName, bool saveToDisk, Action<StudioCaptureResult> onComplete)
        {
            if (cardId <= 0)
            {
                onComplete(FailResult("无效的原版卡牌 ID"));
                return;
            }
            if (!EnsureBuilt())
            {
                onComplete(FailResult("游戏界面 Canvas 尚未就绪"));
                return;
            }

            CancelArtExtractCts();
            _artExtractCts = new CancellationTokenSource();
            _artExtractImage.sprite = null;
            _artExtractRect.sizeDelta = new Vector2(256f, 256f);

            int baseId = cardId;
            try
            {
                int r = CardFactory.GetBaseCardId(cardId);
                if (r > 0) baseId = r;
            }
            catch (Exception) { }

            try
            {
                string spriteName = AssetNameUtil.GetCardSpriteName(baseId, skinId, null);
                if (string.IsNullOrEmpty(spriteName))
                {
                    onComplete(FailResult("未找到该卡牌的立绘资源名"));
                    return;
                }
                AsyncLoadExtensions.LoadSprite(_artExtractImage, spriteName, null, true, _artExtractCts.Token);
            }
            catch (Exception ex)
            {
                onComplete(FailResult("加载原版立绘失败：" + ex.Message));
                return;
            }

            _pendingArtCardId = baseId;
            _pendingArtSkinId = skinId;
            _pendingArtCardName = string.IsNullOrEmpty(cardName) ? ("card_" + baseId.ToString(CultureInfo.InvariantCulture)) : cardName;
            _pendingArtSave = saveToDisk;
            _pendingArtElapsed = 0f;
            _pendingArtCallback = onComplete;
            _hasPendingArtExtract = true;
        }

        public bool StartAnimationCapture(DiyCard card, bool trio, int frameCount, int fps, float captureScale, out string error)
        {
            error = null;
            if (card == null) { error = "卡牌数据为空"; return false; }
            if (!EnsureBuilt()) { error = "游戏界面尚未就绪"; return false; }

            if (frameCount < 6) frameCount = 6;
            if (frameCount > 45) frameCount = 45;
            if (fps < 6) fps = 6;
            if (fps > 24) fps = 24;
            if (captureScale < 0.4f) captureScale = trio ? 0.90f : 1.05f;
            if (captureScale > 1.8f) captureScale = 1.8f;

            card.Normalize();
            _animFrames.Clear();
            _animCard = card;
            _animTrio = trio;
            _animTotalFrames = frameCount;
            _animFps = fps;
            _animCaptureScale = captureScale;
            _animWarmupElapsed = 0f;
            _animWarmedUp = false;
            _animNextCaptureTimer = 0f;
            _animError = "";
            _animState = "capturing";

            if (trio)
            {
                for (int i = 0; i < 3; i++)
                {
                    string ignore;
                    _trioViews[i].Render(card, i + 1, _artLoader, out ignore);
                }
            }
            else
            {
                string ignore;
                _singleView.Render(card, card.StarLevel, _artLoader, out ignore);
            }
            return true;
        }

        public AnimCaptureStatus GetAnimStatus()
        {
            var s = new AnimCaptureStatus();
            s.State = _animState;
            s.Captured = _animFrames.Count;
            s.Total = _animTotalFrames;
            s.Fps = _animFps;
            s.Error = _animError;
            return s;
        }

        public byte[] GetAnimFrame(int index)
        {
            if (index < 0 || index >= _animFrames.Count) return null;
            return _animFrames[index];
        }

        public void Tick()
        {
            float dt = Time.unscaledDeltaTime;
            if (dt <= 0f || dt > 0.2f) dt = 0.016f;

            if (_hasPendingRender) TickPendingRender(dt);
            if (_hasPendingArtExtract) TickPendingArtExtract(dt);
            if (_animState == "capturing") TickAnimationCapture(dt);
        }

        void TickPendingRender(float dt)
        {
            _pendingRenderElapsed += dt;
            bool ready = false;
            if (_pendingRenderTrio)
            {
                ready = _trioViews[0].AreSpritesLoaded(_pendingRenderCard)
                     && _trioViews[1].AreSpritesLoaded(_pendingRenderCard)
                     && _trioViews[2].AreSpritesLoaded(_pendingRenderCard);
            }
            else
            {
                ready = _singleView.AreSpritesLoaded(_pendingRenderCard);
            }

            // 至少等 2 帧让 TMP 网格、Spine 与材质刷新完毕，最长等 0.55 秒兜底
            bool dynamicSkin = _pendingRenderTrio
                ? (_trioViews[0] != null && _trioViews[0].HasDynamicSkinActive)
                : (_singleView != null && _singleView.HasDynamicSkinActive);
            float minWait = dynamicSkin ? 0.14f : 0.05f;
            if ((ready && _pendingRenderElapsed >= minWait) || _pendingRenderElapsed >= 0.55f)
            {
                _hasPendingRender = false;
                Action<StudioCaptureResult> cb = _pendingRenderCallback;
                _pendingRenderCallback = null;

                RectTransform target = _pendingRenderTrio ? _trioCaptureRect : _singleCaptureRect;
                byte[] pngBytes;
                string err;
                if (!CaptureRectToBytes(target, _pendingRenderScale, out pngBytes, out err))
                {
                    if (cb != null) cb(FailResult(err));
                    return;
                }

                string savedPath = null;
                if (_pendingRenderSave)
                {
                    string fileName = _pendingRenderTrio
                        ? CardPngExporter.BuildTrioPngName(_pendingRenderCard)
                        : CardPngExporter.BuildSinglePngName(_pendingRenderCard);
                    string saveErr;
                    if (!DiyFileStorage.SavePngBytes(_exportFolderName, fileName, pngBytes, out savedPath, out saveErr))
                    {
                        if (cb != null) cb(FailResult(saveErr));
                        return;
                    }
                }

                var res = new StudioCaptureResult();
                res.Ok = true;
                res.PngBytes = pngBytes;
                res.SavedPath = savedPath;
                res.Warning = _pendingRenderWarn;
                res.UsingNativePrefab = _singleView != null && _singleView.IsUsingNativePrefab;
                if (cb != null) cb(res);
            }
        }

        void TickPendingArtExtract(float dt)
        {
            _pendingArtElapsed += dt;
            bool ready = _artExtractImage != null && _artExtractImage.sprite != null;
            if ((ready && _pendingArtElapsed >= 0.04f) || _pendingArtElapsed >= 0.80f)
            {
                _hasPendingArtExtract = false;
                Action<StudioCaptureResult> cb = _pendingArtCallback;
                _pendingArtCallback = null;

                if (_artExtractImage == null || _artExtractImage.sprite == null)
                {
                    if (cb != null) cb(FailResult("未能加载该卡牌的原版立绘贴图"));
                    return;
                }

                // 按贴图原生比例清晰渲染
                _artExtractImage.SetNativeSize();
                byte[] pngBytes;
                string err;
                if (!CaptureRectToBytes(_artExtractRect, 1.0f, out pngBytes, out err))
                {
                    if (cb != null) cb(FailResult(err));
                    return;
                }

                string savedPath = null;
                if (_pendingArtSave)
                {
                    string skinTag = _pendingArtSkinId > 0 ? ("_skin" + _pendingArtSkinId.ToString(CultureInfo.InvariantCulture)) : "";
                    string fname = _pendingArtCardName + "_" + _pendingArtCardId.ToString(CultureInfo.InvariantCulture) + skinTag + "_立绘";
                    string saveErr;
                    if (!DiyFileStorage.SaveArtPngBytes(_exportFolderName, fname, pngBytes, out savedPath, out saveErr))
                    {
                        if (cb != null) cb(FailResult(saveErr));
                        return;
                    }
                }

                var res = new StudioCaptureResult();
                res.Ok = true;
                res.PngBytes = pngBytes;
                res.SavedPath = savedPath;
                if (cb != null) cb(res);
            }
        }

        void TickAnimationCapture(float dt)
        {
            if (!_animWarmedUp)
            {
                _animWarmupElapsed += dt;
                bool ready = _animTrio
                    ? (_trioViews[0].AreSpritesLoaded(_animCard) && _trioViews[1].AreSpritesLoaded(_animCard) && _trioViews[2].AreSpritesLoaded(_animCard))
                    : _singleView.AreSpritesLoaded(_animCard);
                if ((ready && _animWarmupElapsed >= 0.10f) || _animWarmupElapsed >= 0.50f)
                {
                    _animWarmedUp = true;
                    _animNextCaptureTimer = 0f;
                }
                return;
            }

            _animNextCaptureTimer -= dt;
            if (_animNextCaptureTimer > 0f) return;
            _animNextCaptureTimer = 1.0f / (float)_animFps;

            RectTransform target = _animTrio ? _trioCaptureRect : _singleCaptureRect;
            float captureScale = _animCaptureScale;
            byte[] pngBytes;
            string err;
            if (!CaptureRectToBytes(target, captureScale, out pngBytes, out err))
            {
                _animState = "error";
                _animError = err;
                return;
            }

            _animFrames.Add(pngBytes);
            if (_animFrames.Count >= _animTotalFrames)
            {
                _animState = "done";
            }
        }

        bool CaptureRectToBytes(RectTransform sourceRect, float desiredScale, out byte[] pngBytes, out string error)
        {
            pngBytes = null;
            error = null;
            if (sourceRect == null) { error = "截图目标为空"; return false; }

            Canvas rootCanvas = Ui.FindRootCanvas();
            if (rootCanvas == null) { error = "未找到根 Canvas"; return false; }

            Transform origParent = sourceRect.parent;
            int origSibling = sourceRect.GetSiblingIndex();
            Vector2 origAnchorMin = sourceRect.anchorMin;
            Vector2 origAnchorMax = sourceRect.anchorMax;
            Vector2 origPivot = sourceRect.pivot;
            Vector2 origAnchoredPos = sourceRect.anchoredPosition;
            Vector3 origScale = sourceRect.localScale;
            bool wasActive = sourceRect.gameObject.activeSelf;

            try
            {
                sourceRect.gameObject.SetActive(true);
                sourceRect.SetParent(rootCanvas.transform, false);
                sourceRect.SetAsLastSibling();
                sourceRect.anchorMin = new Vector2(0.5f, 0.5f);
                sourceRect.anchorMax = new Vector2(0.5f, 0.5f);
                sourceRect.pivot = new Vector2(0.5f, 0.5f);
                sourceRect.anchoredPosition = Vector2.zero;

                RectTransform canvasRt = rootCanvas.GetComponent<RectTransform>();
                float canvasW = canvasRt != null && canvasRt.rect.width > 100f ? canvasRt.rect.width : 1920f;
                float canvasH = canvasRt != null && canvasRt.rect.height > 100f ? canvasRt.rect.height : 1080f;
                float rectW = sourceRect.rect.width > 10f ? sourceRect.rect.width : 300f;
                float rectH = sourceRect.rect.height > 10f ? sourceRect.rect.height : 420f;

                float maxScaleX = (canvasW * 0.90f) / rectW;
                float maxScaleY = (canvasH * 0.90f) / rectH;
                float safeScale = desiredScale;
                if (safeScale > maxScaleX) safeScale = maxScaleX;
                if (safeScale > maxScaleY) safeScale = maxScaleY;
                if (safeScale < 0.25f) safeScale = 0.25f;

                sourceRect.localScale = new Vector3(safeScale, safeScale, 1f);
                Canvas.ForceUpdateCanvases();

                pngBytes = UICaptureUtil.CaptureTransparentPng(sourceRect);
                if (pngBytes == null || pngBytes.Length == 0)
                {
                    error = "透明截图返回空数据";
                    return false;
                }
                return true;
            }
            catch (Exception ex)
            {
                error = "渲染截图失败：" + ex.Message;
                if (_ctx != null) _ctx.Log.Warn(error);
                return false;
            }
            finally
            {
                if (sourceRect != null && origParent != null)
                {
                    sourceRect.SetParent(origParent, false);
                    sourceRect.SetSiblingIndex(origSibling);
                    sourceRect.anchorMin = origAnchorMin;
                    sourceRect.anchorMax = origAnchorMax;
                    sourceRect.pivot = origPivot;
                    sourceRect.anchoredPosition = origAnchoredPos;
                    sourceRect.localScale = origScale;
                    sourceRect.gameObject.SetActive(wasActive);
                    Canvas.ForceUpdateCanvases();
                }
            }
        }

        public void Dispose()
        {
            CancelArtExtractCts();
            _hasPendingRender = false;
            _hasPendingArtExtract = false;
            _animState = "idle";
            _animFrames.Clear();
            if (_singleView != null) { _singleView.Dispose(); _singleView = null; }
            for (int i = 0; i < 3; i++)
            {
                if (_trioViews[i] != null) { _trioViews[i].Dispose(); _trioViews[i] = null; }
            }
            _artLoader.DisposeAll();
            if (_hiddenRoot != null)
            {
                UnityEngine.Object.Destroy(_hiddenRoot);
                _hiddenRoot = null;
            }
        }

        void CancelArtExtractCts()
        {
            if (_artExtractCts != null)
            {
                try { _artExtractCts.Cancel(); } catch (Exception) { }
                try { _artExtractCts.Dispose(); } catch (Exception) { }
                _artExtractCts = null;
            }
        }

        static GameObject CreateCenteredChild(Transform parent, string name, float w, float h)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer));
            go.transform.SetParent(parent, false);
            RectTransform rt = go.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0.5f, 0.5f);
            rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = Vector2.zero;
            rt.sizeDelta = new Vector2(w, h);
            return go;
        }

        static StudioCaptureResult FailResult(string error)
        {
            var r = new StudioCaptureResult();
            r.Ok = false;
            r.Error = error;
            return r;
        }
    }
}
#endif
