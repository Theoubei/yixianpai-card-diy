#if YX_GAME
using System;
using System.Globalization;
using System.Reflection;
using System.Text;
using System.Threading;
using CardDiy.Core;
using Proto;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Yx.ModSdk;
using Yx.ModSdk.Unity;

namespace CardDiy.Game
{
    /// <summary>
    /// 通用高保真卡牌视图组件（单卡预览、1/2/3 级三连、离屏 PNG 与动效 GIF 采集）：
    ///   - 实例化游戏原生 "CardItem" 预制体（普通/梦境/两卡融合）；
    ///   - 原生 MixedCardFaceRoot 支持任意自定义斜切角度(-90°..90°)与位置(-50%..50%)，同时自动反旋抵消遮罩倾角，确保双槽立绘始终与最终卡面保持垂直；
    ///   - 完整支持梦境卡（DreamCardUI + 隐藏门派底纹 + 立绘镜像）、5 档流光、Spine 动态皮肤与超凡/至臻特殊卡面。
    /// </summary>
    public sealed class DiyCardView
    {
        public const float FallbackBaseWidth = 220f;
        public const float FallbackBaseHeight = 326f;
        const float FusionMaskWidth = 320f;
        const float FusionMaskHeight = 640f;

        readonly ModContext _ctx;
        readonly float _targetWidth;
        readonly float _targetHeight;

        GameObject _outerRoot;
        RectTransform _outerRect;
        GameObject _nativeInstance;
        bool _usingNative;

        GameObject _cardFaceObj;
        Image _sectBg;
        Image _levelFrame;
        Image _faceFlashImage;
        Image _artImage;
        RectTransform _artViewportRect;
        RectTransform _artImageRect;
        Vector2 _artBasePos = Vector2.zero;
        Vector3 _artBaseScale = Vector3.one;
        TextMeshProUGUI _nameLabel;
        TextMeshProUGUI _descLabel;
        GameObject _animaObj;
        TextMeshProUGUI _animaLabel;
        GameObject _hpObj;
        TextMeshProUGUI _hpLabel;
        GameObject _artHintObj;

        // 原生两卡融合节点（MixedCardFaceRoot -> LeftCardFaceRoot/LeftCardFace, RightCardFaceRoot/RightCardFace, Line）
        GameObject _mixedCardFaceRoot;
        RectTransform _mixedCardFaceRect;
        RectTransform _leftRootRect;
        RectTransform _rightRootRect;
        RectTransform _mixedLineRect;
        Image _leftCardFace;
        Image _rightCardFace;
        RectTransform _leftFaceRect;
        RectTransform _rightFaceRect;
        Vector3 _leftFaceBaseScale = Vector3.one;
        Vector3 _rightFaceBaseScale = Vector3.one;
        string _activeLeftSpineKey = "";
        string _activeRightSpineKey = "";
        bool _fusionActive;

        // 原生高等级动效皮肤节点（Spine 动态立绘 & 超凡/至臻 CardSkinFaceLayout）
        Transform _backAnimRoot;
        Transform _frontAnimRoot;
        Vector2 _backAnimBasePos = Vector2.zero;
        Vector3 _backAnimBaseScale = Vector3.one;
        Vector2 _frontAnimBasePos = Vector2.zero;
        Vector3 _frontAnimBaseScale = Vector3.one;
        string _activeSpineKey = "";

        Transform _specialFaceRoot;
        CardSkinFaceLayout _specialFaceLayout;
        string _activeSpecialFaceKey = "";

        // 异步贴图加载追踪（避免切换/对调瞬间误截旧帧）
        bool _expectMainArtSprite;
        bool _expectLeftArtSprite;
        bool _expectRightArtSprite;
        string _lastFrameKey = "";
        string _lastMainArtKey = "";
        string _lastLeftArtKey = "";
        string _lastRightArtKey = "";

        Image _fallbackRealmBackdrop;
        readonly Image[] _fallbackDots = new Image[6];

        CancellationTokenSource _cts;

        public DiyCardView(ModContext ctx, float targetWidth, float targetHeight)
        {
            _ctx = ctx;
            _targetWidth = targetWidth;
            _targetHeight = targetHeight;
        }

        public bool IsUsingNativePrefab { get { return _usingNative; } }
        public bool HasDynamicSkinActive
        {
            get
            {
                return _specialFaceLayout != null
                    || _activeSpineKey.Length > 0
                    || _activeLeftSpineKey.Length > 0
                    || _activeRightSpineKey.Length > 0;
            }
        }

        public void Build(Transform parent, string name, Vector2 topLeftPos)
        {
            _outerRoot = DiyTheme.CreateTopLeftChild(parent, name, topLeftPos.x, topLeftPos.y, _targetWidth, _targetHeight);
            _outerRect = _outerRoot.GetComponent<RectTransform>();
            if (!TryBuildNativeCard(_outerRoot.transform))
                BuildFallbackCard(_outerRoot.transform);
        }

        public void Render(DiyCard card, int starLevel, CustomArtLoader artLoader, out string artWarning)
        {
            artWarning = null;
            if (_outerRoot == null || card == null) return;

            CancelPendingLoads();
            _cts = new CancellationTokenSource();
            _expectMainArtSprite = false;
            _expectLeftArtSprite = false;
            _expectRightArtSprite = false;

            int star = starLevel < 1 ? 1 : (starLevel > 3 ? 3 : starLevel);
            string displayName = card.GetDisplayName();
            if (string.IsNullOrEmpty(displayName)) displayName = "未命名";
            string formattedDesc = DiyRichText.FormatPreviewForStar(card, star);
            int animaCost = card.GetAnimaCostForStar(star);
            int hpCost = card.GetHpCostForStar(star);

            // 1. 尝试加载主槽 / 融合左图 A 本地自定义 PNG
            Sprite customSprite = null;
            bool hasCustom = false;
            if (!string.IsNullOrEmpty(card.ArtImagePath) && artLoader != null)
            {
                string err;
                if (artLoader.TryLoadSprite(card.ArtImagePath, out customSprite, out err))
                    hasCustom = true;
                else
                    artWarning = err;
            }

            // 2. 普通单卡且未做变换/自定义图时，检查超凡(5xxx)/至臻(6xxx) 特殊卡面布局
            bool hasCustomTransform = card.ArtFlipX || card.ArtFlipY
                || Mathf.Abs(card.ArtRotation) > 0.01f
                || Mathf.Abs(card.ArtScale - 1.0f) > 0.005f
                || Mathf.Abs(card.ArtOffsetX) > 0.5f
                || Mathf.Abs(card.ArtOffsetY) > 0.5f;

            if (!hasCustom && !card.IsDream && !card.FusionEnabled && !hasCustomTransform && _usingNative && card.ArtCardId > 0 && card.ArtSkinId > 0)
            {
                if (TryRenderSpecialFaceLayout(card, ResolveBaseCardId(card.ArtCardId), star, displayName, formattedDesc, animaCost, hpCost))
                    return;
            }

            ClearSpecialFaceLayout();

            // 3. 卡名、描述、分星级灵气与耗血
            if (_nameLabel != null)
                _nameLabel.text = _usingNative ? displayName : ToVerticalText(displayName);
            if (_descLabel != null)
            {
                _descLabel.richText = true;
                _descLabel.text = formattedDesc;
            }
            SetCostBadge(_animaObj, _animaLabel, animaCost);
            SetCostBadge(_hpObj, _hpLabel, hpCost);

            // 4. 兜底模式的境界底色与圆点
            if (!_usingNative)
            {
                if (_fallbackRealmBackdrop != null) _fallbackRealmBackdrop.color = GetRealmTint(card.Realm);
                int dots = (int)card.Realm;
                for (int i = 0; i < _fallbackDots.Length; i++)
                {
                    if (_fallbackDots[i] != null) _fallbackDots[i].gameObject.SetActive(i < dots);
                }
            }

            // 5. 原生门派/副职卡底（梦境卡隐藏）+ 境界/梦境卡框 + 5 档官方流光材质
            string frameKey = NativeCardArtBridge.GetFrameSpritePath(card, star);
            if (!string.Equals(_lastFrameKey, frameKey, StringComparison.Ordinal) && _levelFrame != null)
            {
                _levelFrame.sprite = null;
                _lastFrameKey = frameKey;
            }
            NativeCardArtBridge.LoadFrameAndBottomSprites(_ctx, card, star, _sectBg, _levelFrame, _cts.Token);
            ApplySkinQualityMaterials(card, star, _levelFrame, _faceFlashImage);

            // 6. 两卡融合模式（原生 MixedCardFaceRoot，支持自定义斜切角度与位置）
            if (card.FusionEnabled && _usingNative && _mixedCardFaceRoot != null && _leftCardFace != null && _rightCardFace != null)
            {
                ClearSpineAnimations();
                _fusionActive = true;
                if (_artViewportRect != null) _artViewportRect.gameObject.SetActive(false);
                _mixedCardFaceRoot.SetActive(true);

                RenderFusionHalf(_leftCardFace, card.ArtCardId, card.ArtSkinId, customSprite, hasCustom, ref _activeLeftSpineKey, ref _lastLeftArtKey, out _expectLeftArtSprite);

                Sprite customSpriteB = null;
                bool hasCustomB = false;
                if (!string.IsNullOrEmpty(card.ArtBImagePath) && artLoader != null)
                {
                    string errB;
                    if (artLoader.TryLoadSprite(card.ArtBImagePath, out customSpriteB, out errB))
                        hasCustomB = true;
                    else if (string.IsNullOrEmpty(artWarning))
                        artWarning = "右图 B：" + errB;
                }
                RenderFusionHalf(_rightCardFace, card.ArtBCardId, card.ArtBSkinId, customSpriteB, hasCustomB, ref _activeRightSpineKey, ref _lastRightArtKey, out _expectRightArtSprite);

                if (_artHintObj != null) _artHintObj.SetActive(false);
                ApplyArtTransformOnly(card);
                return;
            }

            // 7. 单卡立绘层：自定义 PNG > 原版 Spine 动态立绘 > 原版静态立绘
            ClearFusionArt();
            if (_artViewportRect != null) _artViewportRect.gameObject.SetActive(true);

            if (hasCustom)
            {
                ClearSpineAnimations();
                _lastMainArtKey = "";
                _artImage.sprite = customSprite;
                _artImage.color = Color.white;
            }
            else if (_usingNative && card.ArtCardId > 0 && card.ArtSkinId > 0
                && TryRenderSpineSkinArt(ResolveBaseCardId(card.ArtCardId), card.ArtSkinId))
            {
                _lastMainArtKey = "";
                _artImage.sprite = null;
                _artImage.color = new Color(1f, 1f, 1f, 0f);
            }
            else
            {
                ClearSpineAnimations();
                if (card.ArtCardId > 0)
                {
                    string artKey = BuildOfficialArtKey(card.ArtCardId, card.ArtSkinId);
                    if (!string.Equals(_lastMainArtKey, artKey, StringComparison.Ordinal))
                    {
                        _artImage.sprite = null;
                        _lastMainArtKey = artKey;
                    }
                    _expectMainArtSprite = true;
                    NativeCardArtBridge.LoadOfficialCardArt(_ctx, card.ArtCardId, card.ArtSkinId, _artImage, _cts.Token);
                }
                else
                {
                    _lastMainArtKey = "";
                    _artImage.sprite = null;
                    _artImage.color = new Color(0.10f, 0.12f, 0.15f, 0.65f);
                }
            }

            if (_artHintObj != null) _artHintObj.SetActive(!hasCustom && card.ArtCardId <= 0);
            ApplyArtTransformOnly(card);
        }

        public bool AreSpritesLoaded(DiyCard card)
        {
            if (_specialFaceLayout != null)
            {
                if (_specialFaceLayout.levelBackground != null
                    && _specialFaceLayout.levelBackground.enabled
                    && _specialFaceLayout.levelBackground.sprite == null)
                    return false;
                return true;
            }
            if (_levelFrame == null || _levelFrame.sprite == null) return false;
            if (_fusionActive)
            {
                if (_expectLeftArtSprite && (_leftCardFace == null || _leftCardFace.sprite == null)) return false;
                if (_expectRightArtSprite && (_rightCardFace == null || _rightCardFace.sprite == null)) return false;
                return true;
            }
            if (_activeSpineKey.Length > 0) return true;
            if (_expectMainArtSprite && (_artImage == null || _artImage.sprite == null)) return false;
            return true;
        }

        bool TryRenderSpecialFaceLayout(DiyCard card, int baseId, int star, string displayName, string formattedDesc, int animaCost, int hpCost)
        {
            try
            {
                int skinId = card.ArtSkinId;
                if (!CardSkinModule.IsAdvancedSkin(skinId)) return false;

                string bgLayer, fgLayer;
                string faceAddr = CardSkinFaceLayout.GetFaceAddress(baseId, skinId, out bgLayer, out fgLayer);
                if (string.IsNullOrEmpty(faceAddr) || !ProjectUtils.CheckResourceExist(faceAddr))
                    return false;

                ClearSpineAnimations();

                string key = faceAddr + "|" + (bgLayer ?? "") + "|" + (fgLayer ?? "");
                if (_specialFaceLayout == null || !string.Equals(_activeSpecialFaceKey, key, StringComparison.Ordinal))
                {
                    ClearSpecialFaceLayout();
                    if (!BuildSpecialFaceInstance(faceAddr, bgLayer, fgLayer)) return false;
                    _activeSpecialFaceKey = key;
                }

                if (_cardFaceObj != null) _cardFaceObj.SetActive(false);
                if (_specialFaceRoot != null) _specialFaceRoot.gameObject.SetActive(true);

                // NameLabel 与 NameLabel_EN 共用标题栏父节点，必须保持父节点激活、仅隐藏 NameLabel_EN
                if (_specialFaceLayout.englishNameLabel != null)
                {
                    Transform enParent = _specialFaceLayout.englishNameLabel.transform.parent;
                    if (enParent != null) enParent.gameObject.SetActive(true);
                    _specialFaceLayout.englishNameLabel.gameObject.SetActive(false);
                    _specialFaceLayout.englishNameLabel.text = displayName;
                }
                if (_specialFaceLayout.nameLabel != null)
                {
                    Transform nameParent = _specialFaceLayout.nameLabel.transform.parent;
                    if (nameParent != null) nameParent.gameObject.SetActive(true);
                    _specialFaceLayout.nameLabel.gameObject.SetActive(true);
                    _specialFaceLayout.nameLabel.enabled = true;
                    _specialFaceLayout.nameLabel.text = displayName;
                }
                if (_specialFaceLayout.descriptionLabel != null)
                {
                    _specialFaceLayout.descriptionLabel.richText = true;
                    _specialFaceLayout.descriptionLabel.text = formattedDesc;
                }

                SetCostBadgeObj(_specialFaceLayout.anima, animaCost);
                SetCostBadgeObj(_specialFaceLayout.hpCost, hpCost);

                CardConfig conf = NativeCardArtBridge.BuildPreviewCardConfig(card, star);
                bool isFullArt = CardSkinModule.GetCardSkinRarity(skinId) == 6;
                string specialFrameAddr = CardSkinFaceLayout.GetFrameAddress(conf, isFullArt);

                if (_specialFaceLayout.levelBackground != null)
                {
                    string frameAddr = specialFrameAddr;
                    if (string.IsNullOrEmpty(frameAddr) && !isFullArt)
                        frameAddr = NativeCardArtBridge.GetFrameSpritePath(card, star);

                    if (!string.IsNullOrEmpty(frameAddr) && ProjectUtils.CheckResourceExist(frameAddr))
                    {
                        _specialFaceLayout.levelBackground.enabled = true;
                        _specialFaceLayout.levelBackground.color = Color.white;
                        AsyncLoadExtensions.LoadSprite(_specialFaceLayout.levelBackground, frameAddr, null, false, _cts.Token);
                    }
                    else if (_specialFaceLayout.defaultLevelBackground != null)
                    {
                        _specialFaceLayout.levelBackground.sprite = _specialFaceLayout.defaultLevelBackground;
                        _specialFaceLayout.levelBackground.enabled = true;
                    }
                    else
                    {
                        _specialFaceLayout.levelBackground.enabled = false;
                    }
                }

                if (_specialFaceLayout.sectBackground != null)
                {
                    string bottomAddr = (!isFullArt && string.IsNullOrEmpty(specialFrameAddr))
                        ? AssetNameUtil.GetCardBottomSpritePath(conf) : null;
                    if (!string.IsNullOrEmpty(bottomAddr))
                    {
                        _specialFaceLayout.sectBackground.gameObject.SetActive(true);
                        _specialFaceLayout.sectBackground.color = Color.white;
                        AsyncLoadExtensions.LoadSprite(_specialFaceLayout.sectBackground, bottomAddr, null, false, _cts.Token);
                    }
                    else
                    {
                        _specialFaceLayout.sectBackground.gameObject.SetActive(false);
                    }
                }

                ApplySkinQualityMaterials(card, star, _specialFaceLayout.levelBackground, _specialFaceLayout.faceFlash);
                return true;
            }
            catch (Exception ex)
            {
                if (_ctx != null) _ctx.Log.Warn("加载超凡/至臻特殊卡面失败，已回退常规立绘：" + ex.Message);
                ClearSpecialFaceLayout();
                return false;
            }
        }

        bool BuildSpecialFaceInstance(string faceAddr, string bgLayer, string fgLayer)
        {
            if (_cardFaceObj == null) return false;
            Transform cardFaceTf = _cardFaceObj.transform;
            RectTransform srcRt = _cardFaceObj.GetComponent<RectTransform>();

            var rootGo = new GameObject("DiySpecialCardFace", typeof(RectTransform));
            _specialFaceRoot = rootGo.transform;
            _specialFaceRoot.SetParent(cardFaceTf.parent, false);
            _specialFaceRoot.SetSiblingIndex(cardFaceTf.GetSiblingIndex());

            RectTransform dstRt = rootGo.GetComponent<RectTransform>();
            if (srcRt != null && dstRt != null)
            {
                dstRt.anchorMin = srcRt.anchorMin;
                dstRt.anchorMax = srcRt.anchorMax;
                dstRt.pivot = srcRt.pivot;
                dstRt.sizeDelta = srcRt.sizeDelta;
                dstRt.anchoredPosition3D = srcRt.anchoredPosition3D;
                dstRt.localRotation = srcRt.localRotation;
                dstRt.localScale = srcRt.localScale;
            }

            GameObject inst = ProjectUtils.InstantiateAddressablePrefab(faceAddr, _specialFaceRoot);
            if (inst == null) { ClearSpecialFaceLayout(); return false; }

            DisableRaycasts(inst);
            ILRComponentBridge bridge = inst.GetComponent<ILRComponentBridge>();
            _specialFaceLayout = bridge != null ? bridge.GetILRObjectInitialized<CardSkinFaceLayout>() : null;
            if (_specialFaceLayout == null) { ClearSpecialFaceLayout(); return false; }

            if (!string.IsNullOrEmpty(bgLayer) || !string.IsNullOrEmpty(fgLayer))
                _specialFaceLayout.LoadSpriteLayers(bgLayer, fgLayer, _cts.Token);

            TryPlaySpineIdleRecursive(inst);
            return true;
        }

        static void ReleaseAddressableSafe(Transform parent, GameObject exclude)
        {
            if (parent == null) return;
            try
            {
                ProjectUtils.ReleaseAddressableInstances(parent, exclude, true);
            }
            catch (Exception)
            {
                try
                {
                    for (int i = parent.childCount - 1; i >= 0; i--)
                    {
                        Transform childTf = parent.GetChild(i);
                        if (childTf == null) continue;
                        GameObject child = childTf.gameObject;
                        if (exclude != null && child == exclude) continue;
                        child.SetActive(false);
                        childTf.SetParent(null, false);
                        UnityEngine.Object.Destroy(child);
                    }
                }
                catch (Exception) { }
            }
        }

        void ClearSpecialFaceLayout()
        {
            if (_specialFaceRoot != null)
            {
                ReleaseAddressableSafe(_specialFaceRoot, null);
                try { UnityEngine.Object.Destroy(_specialFaceRoot.gameObject); } catch (Exception) { }
                _specialFaceRoot = null;
            }
            _specialFaceLayout = null;
            _activeSpecialFaceKey = "";
            if (_cardFaceObj != null) _cardFaceObj.SetActive(true);
        }

        bool TryRenderSpineSkinArt(int baseId, int skinId)
        {
            try
            {
                string backPath = AssetNameUtil.GetCardSkinFacePath(baseId, skinId, false);
                string frontPath = AssetNameUtil.GetCardSkinFacePath(baseId, skinId, true);
                bool hasBack = _backAnimRoot != null && !string.IsNullOrEmpty(backPath) && ProjectUtils.CheckResourceExist(backPath);
                bool hasFront = _frontAnimRoot != null && !string.IsNullOrEmpty(frontPath) && ProjectUtils.CheckResourceExist(frontPath);
                if (!hasBack && !hasFront) return false;

                string key = (hasBack ? backPath : "") + "|" + (hasFront ? frontPath : "");
                if (!string.Equals(_activeSpineKey, key, StringComparison.Ordinal))
                {
                    ClearSpineAnimations();
                    if (hasBack) SpawnSpineUnder(backPath, _backAnimRoot);
                    if (hasFront) SpawnSpineUnder(frontPath, _frontAnimRoot);
                    _activeSpineKey = key;
                }

                if (_backAnimRoot != null) { _backAnimRoot.gameObject.SetActive(hasBack); _backAnimRoot.localEulerAngles = Vector3.zero; }
                if (_frontAnimRoot != null) { _frontAnimRoot.gameObject.SetActive(hasFront); _frontAnimRoot.localEulerAngles = Vector3.zero; }
                return true;
            }
            catch (Exception ex)
            {
                if (_ctx != null) _ctx.Log.Warn("加载 Spine 动态皮肤失败，已回退静态立绘：" + ex.Message);
                ClearSpineAnimations();
                return false;
            }
        }

        static void SpawnSpineUnder(string path, Transform parent)
        {
            GameObject go = ProjectUtils.InstantiateAddressablePrefab(path, parent);
            if (go != null)
            {
                DisableRaycasts(go);
                TryPlaySpineIdleRecursive(go);
            }
        }

        void ClearSpineAnimations()
        {
            if (_backAnimRoot != null)
            {
                ReleaseAddressableSafe(_backAnimRoot, null);
                _backAnimRoot.gameObject.SetActive(false);
            }
            if (_frontAnimRoot != null)
            {
                ReleaseAddressableSafe(_frontAnimRoot, null);
                _frontAnimRoot.gameObject.SetActive(false);
            }
            _activeSpineKey = "";
        }

        static void TryPlaySpineIdleRecursive(GameObject root)
        {
            if (root == null) return;
            try
            {
                Component[] comps = root.GetComponentsInChildren<Component>(true);
                if (comps == null) return;
                for (int i = 0; i < comps.Length; i++)
                {
                    Component comp = comps[i];
                    if (comp == null) continue;
                    Type t = comp.GetType();
                    if (t == null || t.Name != "SkeletonGraphic") continue;
                    PropertyInfo animProp = t.GetProperty("AnimationState");
                    if (animProp == null) continue;
                    object animState = animProp.GetValue(comp, null);
                    if (animState == null) continue;
                    MethodInfo setAnim = animState.GetType().GetMethod("SetAnimation", new Type[] { typeof(int), typeof(string), typeof(bool) });
                    if (setAnim != null) setAnim.Invoke(animState, new object[] { 0, "Idle", true });
                }
            }
            catch (Exception) { }
        }

        void ApplySkinQualityMaterials(DiyCard card, int star, Image frameImg, Image faceFlashImg)
        {
            if (card == null) return;
            try
            {
                int clampedStar = star < 1 ? 1 : (star > 3 ? 3 : star);
                string starStr = clampedStar.ToString(CultureInfo.InvariantCulture);

                if (card.SkinQuality == DiySkinQuality.Normal)
                {
                    if (frameImg != null) frameImg.material = null;
                    if (faceFlashImg != null) { faceFlashImg.material = null; faceFlashImg.gameObject.SetActive(false); }
                    return;
                }

                string framePath = (card.SkinQuality == DiySkinQuality.YiHua ? "CardFrameFlash_2_" : "CardFrameFlash_1_") + starStr;
                if (frameImg != null) frameImg.material = EffectFactory.TryLoadMaterial(framePath);

                if (card.SkinQuality == DiySkinQuality.NengPin)
                {
                    if (faceFlashImg != null) { faceFlashImg.material = null; faceFlashImg.gameObject.SetActive(false); }
                    return;
                }

                if (faceFlashImg != null)
                {
                    string facePath = card.SkinQuality == DiySkinQuality.XianPin ? "CardFaceFlash_1_4" : "CardFaceFlash_1";
                    Material faceMat = EffectFactory.TryLoadMaterial(facePath);
                    if (faceMat == null && facePath != "CardFaceFlash_1")
                        faceMat = EffectFactory.TryLoadMaterial("CardFaceFlash_1");
                    faceFlashImg.material = faceMat;
                    faceFlashImg.gameObject.SetActive(faceMat != null);
                }
            }
            catch (Exception ex)
            {
                if (_ctx != null) _ctx.Log.Warn("挂载皮肤流光材质失败：" + ex.Message);
            }
        }

        /// <summary>轻量更新立绘缩放、偏移、镜像、旋转与融合斜切几何，不重载贴图。</summary>
        public void ApplyArtTransformOnly(DiyCard card)
        {
            if (card == null) return;

            if (_fusionActive)
            {
                ApplyFusionLayout(card);
                return;
            }

            if (_artImageRect != null)
            {
                ApplyRectTransformArt(_artImageRect, _artBasePos, _artBaseScale,
                    card.ArtScale, card.ArtOffsetX, card.ArtOffsetY, card.ArtFlipX, card.ArtFlipY, card.ArtRotation);
            }

            if (_activeSpineKey.Length > 0)
            {
                ApplySpineTransform(_backAnimRoot, _backAnimBasePos, _backAnimBaseScale,
                    card.ArtScale, card.ArtOffsetX, card.ArtOffsetY, card.ArtFlipX, card.ArtFlipY, card.ArtRotation);
                ApplySpineTransform(_frontAnimRoot, _frontAnimBasePos, _frontAnimBaseScale,
                    card.ArtScale, card.ArtOffsetX, card.ArtOffsetY, card.ArtFlipX, card.ArtFlipY, card.ArtRotation);
            }
        }

        /// <summary>
        /// 按自定义斜切角度(-90°..90°)与位置(-50%..50%)定位左右半平面 Mask 与斜切线，
        /// 并将子立绘反旋 (+splitAngle) 抵消父遮罩旋转，保证左右立绘始终与最终卡面保持垂直。
        /// </summary>
        void ApplyFusionLayout(DiyCard card)
        {
            float w = (_mixedCardFaceRect != null && _mixedCardFaceRect.rect.width > 10f) ? _mixedCardFaceRect.rect.width : 125f;
            float h = (_mixedCardFaceRect != null && _mixedCardFaceRect.rect.height > 10f) ? _mixedCardFaceRect.rect.height : 150f;

            float angle = DiyCard.ClampFusionSplitAngle(card.FusionSplitAngle);
            float offsetPct = DiyCard.ClampFusionSplitOffset(card.FusionSplitOffset);
            float rad = angle * 0.0174532925f;
            float cosA = Mathf.Cos(rad);
            float sinA = Mathf.Sin(rad);

            // Unity Y 向上、正 Z 逆时针：顺时针偏转 angle° 的切线对应 Z = -angle，法线 u(A→B) = (cosA, -sinA)
            float ux = cosA;
            float uy = -sinA;
            float halfSpan = 0.5f * (w * Mathf.Abs(ux) + h * Mathf.Abs(uy));
            float d = (offsetPct / 50f) * halfSpan;

            Vector2 leftRootPos = new Vector2(ux * (d - FusionMaskWidth * 0.5f), uy * (d - FusionMaskWidth * 0.5f));
            Vector2 rightRootPos = new Vector2(ux * (d + FusionMaskWidth * 0.5f), uy * (d + FusionMaskWidth * 0.5f));

            if (_leftRootRect != null)
            {
                _leftRootRect.sizeDelta = new Vector2(FusionMaskWidth, FusionMaskHeight);
                _leftRootRect.anchoredPosition = leftRootPos;
                _leftRootRect.localEulerAngles = new Vector3(0f, 0f, -angle);
            }
            if (_rightRootRect != null)
            {
                _rightRootRect.sizeDelta = new Vector2(FusionMaskWidth, FusionMaskHeight);
                _rightRootRect.anchoredPosition = rightRootPos;
                _rightRootRect.localEulerAngles = new Vector3(0f, 0f, -angle);
            }

            ApplyFusionHalfArt(_leftFaceRect, leftRootPos, angle, cosA, sinA, _leftFaceBaseScale,
                card.ArtScale, card.ArtOffsetX, card.ArtOffsetY, card.ArtFlipX, card.ArtFlipY, card.ArtRotation);
            ApplyFusionHalfArt(_rightFaceRect, rightRootPos, angle, cosA, sinA, _rightFaceBaseScale,
                card.ArtBScale, card.ArtBOffsetX, card.ArtBOffsetY, card.ArtBFlipX, card.ArtBFlipY, card.ArtBRotation);

            if (_mixedLineRect != null)
            {
                bool showLine = Mathf.Abs(offsetPct) < 49.5f;
                _mixedLineRect.gameObject.SetActive(showLine);
                if (showLine)
                {
                    // 原生 Line 贴图内置 +20° 顺时针斜切，附加旋转 -(angle - 20°) 即可精准贴合任意角度
                    _mixedLineRect.anchoredPosition = new Vector2(ux * d, uy * d);
                    _mixedLineRect.localEulerAngles = new Vector3(0f, 0f, -(angle - DiyCard.DefaultFusionSplitAngle));
                }
            }
        }

        static void ApplyFusionHalfArt(
            RectTransform rt,
            Vector2 rootPos,
            float splitAngle,
            float cosA,
            float sinA,
            Vector3 baseScale,
            float scale,
            float offX,
            float offY,
            bool flipX,
            bool flipY,
            float rotationDeg)
        {
            if (rt == null) return;
            float s = ClampScale(scale);
            float userRot = DiyCard.NormalizeRotation(rotationDeg);
            // 将卡面正向坐标 (offX, offY) 变换到父遮罩（旋转 -splitAngle）的局部空间：乘以 Rot(+splitAngle)
            float dx = offX - rootPos.x;
            float dy = offY - rootPos.y;
            rt.anchoredPosition = new Vector2(dx * cosA - dy * sinA, dx * sinA + dy * cosA);
            rt.localEulerAngles = new Vector3(0f, 0f, splitAngle - userRot);
            rt.localScale = new Vector3(
                baseScale.x * s * (flipX ? -1f : 1f),
                baseScale.y * s * (flipY ? -1f : 1f),
                baseScale.z);
        }

        static void ApplyRectTransformArt(RectTransform rt, Vector2 basePos, Vector3 baseScale, float scale, float offX, float offY, bool flipX, bool flipY, float rotationDeg)
        {
            if (rt == null) return;
            float s = ClampScale(scale);
            float rot = DiyCard.NormalizeRotation(rotationDeg);
            rt.anchoredPosition = new Vector2(basePos.x + offX, basePos.y + offY);
            rt.localScale = new Vector3(baseScale.x * s * (flipX ? -1f : 1f), baseScale.y * s * (flipY ? -1f : 1f), baseScale.z);
            rt.localEulerAngles = new Vector3(0f, 0f, -rot);
        }

        static void ApplySpineTransform(Transform tf, Vector2 basePos, Vector3 baseScale, float scale, float offX, float offY, bool flipX, bool flipY, float rotationDeg)
        {
            if (tf == null || !tf.gameObject.activeSelf) return;
            float s = ClampScale(scale);
            float rot = DiyCard.NormalizeRotation(rotationDeg);
            RectTransform rt = tf as RectTransform;
            if (rt != null) rt.anchoredPosition = new Vector2(basePos.x + offX, basePos.y + offY);

            if (flipX && !flipY && Mathf.Abs(rot) < 0.01f)
            {
                tf.localScale = new Vector3(baseScale.x * s, baseScale.y * s, baseScale.z);
                tf.localEulerAngles = new Vector3(0f, 180f, 0f);
            }
            else
            {
                tf.localScale = new Vector3(baseScale.x * s * (flipX ? -1f : 1f), baseScale.y * s * (flipY ? -1f : 1f), baseScale.z);
                tf.localEulerAngles = new Vector3(0f, 0f, -rot);
            }
        }

        static float ClampScale(float s)
        {
            return s < DiyCard.MinArtScale ? DiyCard.MinArtScale : (s > DiyCard.MaxArtScale ? DiyCard.MaxArtScale : s);
        }

        void RenderFusionHalf(
            Image faceImg,
            int cardId,
            int skinId,
            Sprite preloadedCustom,
            bool hasCustom,
            ref string activeSpineKey,
            ref string lastArtKey,
            out bool expectAsyncSprite)
        {
            expectAsyncSprite = false;
            if (faceImg == null) return;

            if (hasCustom && preloadedCustom != null)
            {
                ReleaseFusionHalfSpine(faceImg, ref activeSpineKey);
                lastArtKey = "";
                faceImg.enabled = true;
                faceImg.sprite = preloadedCustom;
                faceImg.color = Color.white;
                return;
            }

            if (cardId > 0 && skinId > 0)
            {
                try
                {
                    string backPath = AssetNameUtil.GetCardSkinFacePath(ResolveBaseCardId(cardId), skinId, false);
                    if (!string.IsNullOrEmpty(backPath) && ProjectUtils.CheckResourceExist(backPath))
                    {
                        if (!string.Equals(activeSpineKey, backPath, StringComparison.Ordinal))
                        {
                            ReleaseFusionHalfSpine(faceImg, ref activeSpineKey);
                            SpawnSpineUnder(backPath, faceImg.transform);
                            activeSpineKey = backPath;
                        }
                        lastArtKey = "";
                        faceImg.enabled = false;
                        return;
                    }
                }
                catch (Exception ex)
                {
                    if (_ctx != null) _ctx.Log.Warn("加载融合槽 Spine 皮肤失败，回退静态立绘：" + ex.Message);
                }
            }

            ReleaseFusionHalfSpine(faceImg, ref activeSpineKey);
            faceImg.enabled = true;

            if (cardId > 0)
            {
                string key = BuildOfficialArtKey(cardId, skinId);
                if (!string.Equals(lastArtKey, key, StringComparison.Ordinal))
                {
                    faceImg.sprite = null;
                    lastArtKey = key;
                }
                expectAsyncSprite = true;
                faceImg.color = Color.white;
                NativeCardArtBridge.LoadOfficialCardArt(_ctx, cardId, skinId, faceImg, _cts.Token);
            }
            else
            {
                lastArtKey = "";
                faceImg.sprite = null;
                faceImg.color = new Color(0.10f, 0.12f, 0.15f, 0.72f);
            }
        }

        static string BuildOfficialArtKey(int cardId, int skinId)
        {
            return cardId.ToString(CultureInfo.InvariantCulture) + ":" + skinId.ToString(CultureInfo.InvariantCulture);
        }

        static void ReleaseFusionHalfSpine(Image faceImg, ref string activeSpineKey)
        {
            if (faceImg != null && activeSpineKey.Length > 0)
            {
                ReleaseAddressableSafe(faceImg.transform, null);
            }
            activeSpineKey = "";
        }

        void ClearFusionArt()
        {
            ReleaseFusionHalfSpine(_leftCardFace, ref _activeLeftSpineKey);
            ReleaseFusionHalfSpine(_rightCardFace, ref _activeRightSpineKey);
            if (_leftCardFace != null) _leftCardFace.enabled = true;
            if (_rightCardFace != null) _rightCardFace.enabled = true;
            if (_mixedCardFaceRoot != null) _mixedCardFaceRoot.SetActive(false);
            _fusionActive = false;
        }

        public void Dispose()
        {
            CancelPendingLoads();
            ClearSpecialFaceLayout();
            ClearSpineAnimations();
            ClearFusionArt();
            if (_nativeInstance != null)
            {
                if (_outerRoot != null)
                {
                    ReleaseAddressableSafe(_outerRoot.transform, null);
                }
                _nativeInstance = null;
            }
            if (_outerRoot != null)
            {
                UnityEngine.Object.Destroy(_outerRoot);
                _outerRoot = null;
            }
        }

        bool TryBuildNativeCard(Transform parent)
        {
            try
            {
                GameObject go = ProjectUtils.InstantiateAddressablePrefab("CardItem", parent);
                if (go == null) return false;
                _nativeInstance = go;

                CanvasGroup cg = go.GetComponent<CanvasGroup>();
                if (cg == null) cg = go.AddComponent<CanvasGroup>();
                cg.blocksRaycasts = false;
                cg.interactable = false;
                DisableRaycasts(go);

                RectTransform rt = go.GetComponent<RectTransform>();
                if (rt != null)
                {
                    rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
                    rt.anchoredPosition = Vector2.zero;
                    float nativeW = rt.rect.width > 10f ? rt.rect.width : FallbackBaseWidth;
                    float nativeH = rt.rect.height > 10f ? rt.rect.height : FallbackBaseHeight;
                    float sx = _targetWidth / nativeW;
                    float sy = _targetHeight / nativeH;
                    float s = sx < sy ? sx : sy;
                    rt.localScale = new Vector3(s, s, 1f);
                }

                SetChildActive(go.transform, "CardBack", false);
                SetChildActive(go.transform, "DelayShowAnim", false);
                SetChildActive(go.transform, "AllTypeFlag", false);
                SetChildActive(go.transform, "UpgradableFX", false);
                SetChildActive(go.transform, "KeywordsDescPos", false);
                SetChildActive(go.transform, "FaceFlashImage", false);
                SetChildActive(go.transform, "MixedCardFaceRoot", false);
                SetChildActive(go.transform, "HoleCardFlag", false);
                SetChildActive(go.transform, "MentorMarkFlagContainer", false);
                SetChildActive(go.transform, "TA27FlagContainer", false);
                SetChildActive(go.transform, "CardFace", true);

                Transform cardFaceTf = FindDeep(go.transform, "CardFace");
                _cardFaceObj = cardFaceTf != null ? cardFaceTf.gameObject : null;
                _backAnimRoot = FindDeep(go.transform, "BackAnimRoot");
                _frontAnimRoot = FindDeep(go.transform, "FrontAnimRoot");
                InitAnimRoot(_backAnimRoot, out _backAnimBasePos, out _backAnimBaseScale);
                InitAnimRoot(_frontAnimRoot, out _frontAnimBasePos, out _frontAnimBaseScale);

                Transform mixedTf = FindDeep(go.transform, "MixedCardFaceRoot");
                if (mixedTf != null)
                {
                    _mixedCardFaceRoot = mixedTf.gameObject;
                    _mixedCardFaceRect = mixedTf as RectTransform;
                    _mixedLineRect = mixedTf.Find("Line") as RectTransform;
                    BindFusionSlot(mixedTf.Find("LeftCardFaceRoot"), "LeftCardFace", out _leftRootRect, out _leftCardFace, out _leftFaceRect, out _leftFaceBaseScale);
                    BindFusionSlot(mixedTf.Find("RightCardFaceRoot"), "RightCardFace", out _rightRootRect, out _rightCardFace, out _rightFaceRect, out _rightFaceBaseScale);
                    _mixedCardFaceRoot.SetActive(false);
                }

                Transform nameEn = FindDeep(go.transform, "NameLabel_EN");
                if (nameEn != null && nameEn.parent != null && nameEn.parent != go.transform)
                    nameEn.parent.gameObject.SetActive(false);
                else if (nameEn != null)
                    nameEn.gameObject.SetActive(false);

                _sectBg = FindDeepImage(go.transform, "SectBG");
                _levelFrame = FindDeepImage(go.transform, "LevelBG");
                _faceFlashImage = FindDeepImage(go.transform, "FaceFlashImage");
                _nameLabel = FindDeepTmp(go.transform, "NameLabel");
                _descLabel = FindDeepTmp(go.transform, "DescLabel");

                Transform animaT = FindDeep(go.transform, "Anima");
                if (animaT != null) { _animaObj = animaT.gameObject; _animaLabel = animaT.GetComponentInChildren<TextMeshProUGUI>(true); }
                Transform hpT = FindDeep(go.transform, "HpCost");
                if (hpT != null) { _hpObj = hpT.gameObject; _hpLabel = hpT.GetComponentInChildren<TextMeshProUGUI>(true); }

                Image nativeIcon = FindDeepImage(go.transform, "Icon");
                if (nativeIcon == null || _nameLabel == null || _descLabel == null)
                {
                    ReleaseAddressableSafe(parent, null);
                    _nativeInstance = null;
                    return false;
                }

                WrapIconWithCropMask(nativeIcon);
                _usingNative = true;
                return true;
            }
            catch (Exception ex)
            {
                if (_ctx != null) _ctx.Log.Warn("原生 CardItem 预制体加载失败，已自动降级为仿原生自绘卡面：" + ex.Message);
                if (_nativeInstance != null)
                {
                    try { UnityEngine.Object.Destroy(_nativeInstance); } catch (Exception) { }
                    _nativeInstance = null;
                }
                return false;
            }
        }

        static void InitAnimRoot(Transform tf, out Vector2 basePos, out Vector3 baseScale)
        {
            basePos = Vector2.zero;
            baseScale = Vector3.one;
            if (tf == null) return;
            RectTransform rt = tf as RectTransform;
            if (rt != null) basePos = rt.anchoredPosition;
            baseScale = tf.localScale;
            tf.gameObject.SetActive(false);
        }

        static void BindFusionSlot(Transform rootTf, string faceName, out RectTransform rootRect, out Image faceImg, out RectTransform faceRect, out Vector3 faceBaseScale)
        {
            rootRect = null; faceImg = null; faceRect = null; faceBaseScale = Vector3.one;
            if (rootTf == null) return;
            rootRect = rootTf as RectTransform;
            if (rootRect != null)
            {
                rootRect.anchorMin = rootRect.anchorMax = rootRect.pivot = new Vector2(0.5f, 0.5f);
                rootRect.localScale = Vector3.one;
            }
            // 使用纯色矩形 stencil 遮罩，确保任意斜切角度与偏移下接缝严密无透明留白
            Image maskImg = rootTf.GetComponent<Image>();
            if (maskImg != null) { maskImg.sprite = null; maskImg.color = Color.white; maskImg.raycastTarget = false; }
            Mask mask = rootTf.GetComponent<Mask>();
            if (mask != null) mask.showMaskGraphic = false;

            Transform faceTf = rootTf.Find(faceName);
            if (faceTf == null) return;
            faceImg = faceTf.GetComponent<Image>();
            if (faceImg == null) return;
            faceImg.preserveAspect = true;
            faceImg.raycastTarget = false;
            faceRect = faceImg.rectTransform;
            faceRect.anchorMin = faceRect.anchorMax = faceRect.pivot = new Vector2(0.5f, 0.5f);
            faceBaseScale = faceRect.localScale;
        }

        void WrapIconWithCropMask(Image nativeIcon)
        {
            RectTransform iconRt = nativeIcon.rectTransform;
            var maskGo = new GameObject("DiyArtCropMask", typeof(RectTransform), typeof(RectMask2D));
            maskGo.transform.SetParent(iconRt.parent, false);
            maskGo.transform.SetSiblingIndex(iconRt.GetSiblingIndex());

            RectTransform maskRt = maskGo.GetComponent<RectTransform>();
            maskRt.anchorMin = iconRt.anchorMin; maskRt.anchorMax = iconRt.anchorMax; maskRt.pivot = iconRt.pivot;
            maskRt.anchoredPosition = iconRt.anchoredPosition; maskRt.sizeDelta = iconRt.sizeDelta;
            maskRt.localScale = iconRt.localScale; maskRt.localRotation = iconRt.localRotation;

            iconRt.SetParent(maskRt, false);
            iconRt.anchorMin = Vector2.zero; iconRt.anchorMax = Vector2.one; iconRt.pivot = new Vector2(0.5f, 0.5f);
            iconRt.offsetMin = Vector2.zero; iconRt.offsetMax = Vector2.zero;
            iconRt.anchoredPosition = Vector2.zero; iconRt.localScale = Vector3.one;
            nativeIcon.preserveAspect = true;
            nativeIcon.raycastTarget = false;

            _artViewportRect = maskRt;
            _artImage = nativeIcon;
            _artImageRect = iconRt;
            _artBasePos = Vector2.zero;
            _artBaseScale = Vector3.one;
        }

        void BuildFallbackCard(Transform parent)
        {
            _usingNative = false;
            float w = _targetWidth, h = _targetHeight;
            TMP_FontAsset font = Ui.FindFont();

            _fallbackRealmBackdrop = AddImg(DiyTheme.CreateStretchChild(parent, "FallbackBackdrop", 3f, 3f, -3f, -3f), new Color(0.75f, 0.62f, 0.30f, 1f));
            _sectBg = AddImg(DiyTheme.CreateStretchChild(parent, "SectBG", 6f, 6f, -6f, -6f), Color.white);

            GameObject maskGo = DiyTheme.CreateTopLeftChild(parent, "DiyArtCropMask", w * 0.19f, -h * 0.035f, w * 0.76f, h * 0.50f);
            maskGo.AddComponent<RectMask2D>();
            _artViewportRect = maskGo.GetComponent<RectTransform>();

            GameObject artGo = DiyTheme.CreateStretchChild(maskGo.transform, "Icon", 0f, 0f, 0f, 0f);
            _artImage = AddImg(artGo, Color.white);
            _artImage.preserveAspect = true;
            _artImageRect = artGo.GetComponent<RectTransform>();

            _artHintObj = DiyTheme.CreateStretchChild(maskGo.transform, "ArtHint", 4f, 4f, -4f, -4f);
            AddTmp(_artHintObj, font, "未选立绘", w * 0.06f, new Color(0.25f, 0.22f, 0.18f, 0.7f), TextAlignmentOptions.Center, false, false);

            GameObject parchGo = DiyTheme.CreateTopLeftChild(parent, "ParchmentDescBG", w * 0.055f, -h * 0.545f, w * 0.89f, h * 0.405f);
            AddImg(parchGo, new Color(0.93f, 0.89f, 0.80f, 0.98f));
            _descLabel = AddTmp(DiyTheme.CreateStretchChild(parchGo.transform, "DescLabel", 10f, 8f, -10f, -8f), font, "", w * 0.082f, new Color(0.18f, 0.14f, 0.11f, 1f), TextAlignmentOptions.Center, false, true);

            _levelFrame = AddImg(DiyTheme.CreateStretchChild(parent, "LevelBG", 0f, 0f, 0f, 0f), Color.white);

            GameObject nameStrip = DiyTheme.CreateTopLeftChild(parent, "NameStrip", w * 0.045f, -h * 0.04f, w * 0.145f, h * 0.49f);
            AddImg(nameStrip, new Color(0.08f, 0.07f, 0.06f, 0.62f));
            _nameLabel = AddTmp(DiyTheme.CreateStretchChild(nameStrip.transform, "NameLabel", 1f, 2f, -1f, -2f), font, "", w * 0.088f, new Color(0.98f, 0.97f, 0.94f, 1f), TextAlignmentOptions.Top, true, false);
            _nameLabel.lineSpacing = -12f;

            float bs = w * 0.145f;
            _animaObj = DiyTheme.CreateTopLeftChild(parent, "Anima", w - bs - 6f, -6f, bs, bs);
            AddImg(_animaObj, new Color(0.17f, 0.50f, 0.75f, 0.96f));
            _animaLabel = AddTmp(DiyTheme.CreateStretchChild(_animaObj.transform, "AnimaLabel", 0f, 0f, 0f, 0f), font, "", bs * 0.62f, Color.white, TextAlignmentOptions.Center, true, false);

            _hpObj = DiyTheme.CreateTopLeftChild(parent, "HpCost", w - bs - 6f, -(bs + 10f), bs, bs);
            AddImg(_hpObj, new Color(0.65f, 0.15f, 0.19f, 0.96f));
            _hpLabel = AddTmp(DiyTheme.CreateStretchChild(_hpObj.transform, "HpCostLabel", 0f, 0f, 0f, 0f), font, "", bs * 0.62f, Color.white, TextAlignmentOptions.Center, true, false);

            float startX = (w - 61f) * 0.5f;
            for (int i = 0; i < 6; i++)
                _fallbackDots[i] = AddImg(DiyTheme.CreateTopLeftChild(parent, "RealmDot_" + i.ToString(CultureInfo.InvariantCulture), startX + i * 11f, -(h - 12f), 6f, 6f), new Color(0.95f, 0.85f, 0.30f, 1f));
        }

        static Image AddImg(GameObject go, Color color)
        {
            Image img = go.AddComponent<Image>();
            img.color = color;
            img.raycastTarget = false;
            return img;
        }

        static TextMeshProUGUI AddTmp(GameObject go, TMP_FontAsset font, string text, float size, Color color, TextAlignmentOptions align, bool bold, bool wrap)
        {
            TextMeshProUGUI t = go.AddComponent<TextMeshProUGUI>();
            if (font != null) t.font = font;
            t.text = text;
            t.fontSize = size;
            t.color = color;
            t.alignment = align;
            if (bold) t.fontStyle = FontStyles.Bold;
            t.enableWordWrapping = wrap;
            t.richText = true;
            t.raycastTarget = false;
            return t;
        }

        void CancelPendingLoads()
        {
            if (_cts != null)
            {
                try { _cts.Cancel(); } catch (Exception) { }
                try { _cts.Dispose(); } catch (Exception) { }
                _cts = null;
            }
        }

        static int ResolveBaseCardId(int cardId)
        {
            try { int r = CardFactory.GetBaseCardId(cardId); if (r > 0) return r; }
            catch (Exception) { }
            return cardId;
        }

        static void SetCostBadge(GameObject root, TextMeshProUGUI label, int value)
        {
            if (root == null) return;
            bool show = value > 0;
            root.SetActive(show);
            if (show && label != null) label.text = value.ToString(CultureInfo.InvariantCulture);
        }

        static void SetCostBadgeObj(GameObject root, int value)
        {
            if (root == null) return;
            bool show = value > 0;
            root.SetActive(show);
            if (show)
            {
                TextMeshProUGUI lbl = root.GetComponentInChildren<TextMeshProUGUI>(true);
                if (lbl != null) lbl.text = value.ToString(CultureInfo.InvariantCulture);
            }
        }

        static void DisableRaycasts(GameObject root)
        {
            if (root == null) return;
            Graphic[] graphics = root.GetComponentsInChildren<Graphic>(true);
            for (int i = 0; i < graphics.Length; i++)
                if (graphics[i] != null) graphics[i].raycastTarget = false;
        }

        static string ToVerticalText(string text)
        {
            if (string.IsNullOrEmpty(text)) return "";
            var sb = new StringBuilder(text.Length * 2);
            for (int i = 0; i < text.Length; i++) { if (i > 0) sb.Append('\n'); sb.Append(text[i]); }
            return sb.ToString();
        }

        static Color GetRealmTint(DiyRealm realm)
        {
            switch (realm)
            {
                case DiyRealm.ZhuJi: return new Color(0.32f, 0.62f, 0.44f, 1f);
                case DiyRealm.JinDan: return new Color(0.28f, 0.50f, 0.78f, 1f);
                case DiyRealm.YuanYing: return new Color(0.56f, 0.36f, 0.78f, 1f);
                case DiyRealm.HuaShen: return new Color(0.86f, 0.70f, 0.28f, 1f);
                case DiyRealm.FanXu: return new Color(0.84f, 0.36f, 0.26f, 1f);
                default: return new Color(0.55f, 0.58f, 0.52f, 1f);
            }
        }

        static Transform FindDeep(Transform root, string name)
        {
            if (root == null) return null;
            if (root.name == name) return root;
            for (int i = 0; i < root.childCount; i++)
            {
                Transform hit = FindDeep(root.GetChild(i), name);
                if (hit != null) return hit;
            }
            return null;
        }

        static Image FindDeepImage(Transform root, string name)
        {
            Transform t = FindDeep(root, name);
            return t != null ? t.GetComponent<Image>() : null;
        }

        static TextMeshProUGUI FindDeepTmp(Transform root, string name)
        {
            Transform t = FindDeep(root, name);
            return t != null ? t.GetComponent<TextMeshProUGUI>() : null;
        }

        static void SetChildActive(Transform root, string name, bool active)
        {
            Transform t = FindDeep(root, name);
            if (t != null) t.gameObject.SetActive(active);
        }
    }
}
#endif
