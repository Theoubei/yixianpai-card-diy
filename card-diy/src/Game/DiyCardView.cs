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
    /// 通用高保真卡牌视图组件（用于单卡预览、1/2/3 级三连图鉴、离屏 PNG 与流光/动效 GIF 导出）：
    ///   - 优先实例化游戏原生 "CardItem" Addressables 预制体，禁用其战斗交互组件，
    ///     并在其 Icon 图层插入 RectMask2D 裁剪视口，以支持自定义 PNG 自由缩放和平移；
    ///   - 正确映射 5 档官方品质流光（按卡牌实际 1/2/3 星自动匹配边框遮罩，修复逸品发白并新增仙品与异画）；
    ///   - 支持高等级原版动效皮肤：Spine 前后层动态立绘（BackAnimRoot/FrontAnimRoot）与超凡(5xxx)/至臻(6xxx) 破框/全画幅布局（CardSkinFaceLayout）；
    ///   - 支持各星级独立灵气消耗与生命消耗显示，卡面竖排名称自动截取前 6 字。
    /// </summary>
    public sealed class DiyCardView
    {
        public const float FallbackBaseWidth = 220f;
        public const float FallbackBaseHeight = 326f;

        readonly ModContext _ctx;
        readonly float _targetWidth;
        readonly float _targetHeight;

        GameObject _outerRoot;
        RectTransform _outerRect;
        GameObject _nativeInstance;
        bool _usingNative;

        // 公共视觉层引用（原生普通卡面或兜底模式）
        GameObject _cardFaceObj;
        Image _sectBg;
        Image _levelFrame;
        Image _faceFlashImage;
        Image _artImage;
        RectTransform _artViewportRect;
        RectTransform _artImageRect;
        TextMeshProUGUI _nameLabel;
        TextMeshProUGUI _descLabel;
        GameObject _animaObj;
        TextMeshProUGUI _animaLabel;
        GameObject _hpObj;
        TextMeshProUGUI _hpLabel;
        GameObject _artHintObj;

        // 原生高等级动效皮肤节点（Spine 动态立绘 & 超凡/至臻 CardSkinFaceLayout）
        Transform _backAnimRoot;
        Transform _frontAnimRoot;
        string _activeSpineKey = "";

        Transform _specialFaceRoot;
        CardSkinFaceLayout _specialFaceLayout;
        string _activeSpecialFaceKey = "";

        // 兜底模式专属：境界圆点与边框色
        Image _fallbackRealmBackdrop;
        readonly Image[] _fallbackDots = new Image[6];

        CancellationTokenSource _cts;

        public DiyCardView(ModContext ctx, float targetWidth, float targetHeight)
        {
            _ctx = ctx;
            _targetWidth = targetWidth;
            _targetHeight = targetHeight;
        }

        public GameObject RootObject { get { return _outerRoot; } }
        public RectTransform RootRect { get { return _outerRect; } }
        public RectTransform ArtViewportRect { get { return _artViewportRect; } }
        public bool IsUsingNativePrefab { get { return _usingNative; } }
        public bool HasDynamicSkinActive { get { return _specialFaceLayout != null || _activeSpineKey.Length > 0; } }

        public void Build(Transform parent, string name, Vector2 topLeftPos)
        {
            _outerRoot = DiyTheme.CreateTopLeftChild(parent, name, topLeftPos.x, topLeftPos.y, _targetWidth, _targetHeight);
            _outerRect = _outerRoot.GetComponent<RectTransform>();

            if (!TryBuildNativeCard(_outerRoot.transform))
            {
                BuildFallbackCard(_outerRoot.transform);
            }
        }

        public void Render(DiyCard card, int starLevel, CustomArtLoader artLoader, out string artWarning)
        {
            artWarning = null;
            if (_outerRoot == null || card == null) return;

            CancelPendingLoads();
            _cts = new CancellationTokenSource();

            int star = starLevel < 1 ? 1 : (starLevel > 3 ? 3 : starLevel);
            string displayName = card.GetDisplayName();
            if (string.IsNullOrEmpty(displayName)) displayName = "未命名";
            string formattedDesc = DiyRichText.FormatPreviewForStar(card, star);
            int animaCost = card.GetAnimaCostForStar(star);
            int hpCost = card.GetHpCostForStar(star);

            // 1. 优先尝试加载本地自定义 PNG 立绘
            Sprite customSprite = null;
            bool hasCustom = false;
            if (!string.IsNullOrEmpty(card.ArtImagePath) && artLoader != null)
            {
                string err;
                if (artLoader.TryLoadSprite(card.ArtImagePath, out customSprite, out err))
                {
                    hasCustom = true;
                }
                else
                {
                    artWarning = err;
                }
            }

            // 2. 若未用本地自定义图且指定了高等级原版皮肤，检查是否为超凡(5xxx)/至臻(6xxx)特殊卡面布局
            int resolvedBaseId = 0;
            if (!hasCustom && _usingNative && card.ArtCardId > 0)
            {
                resolvedBaseId = ResolveBaseCardId(card.ArtCardId);
                if (card.ArtSkinId > 0 && TryRenderSpecialFaceLayout(card, resolvedBaseId, star, displayName, formattedDesc, animaCost, hpCost))
                {
                    return;
                }
            }

            // 不是特殊卡面布局：确保清除旧的特殊卡面，恢复默认 CardFace
            ClearSpecialFaceLayout();

            // 3. 普通/Spine 卡面的名称、描述、分星级灵气与耗血
            if (_nameLabel != null)
            {
                _nameLabel.text = _usingNative ? displayName : ToVerticalText(displayName);
            }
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
                if (_fallbackRealmBackdrop != null)
                    _fallbackRealmBackdrop.color = GetRealmTint(card.Realm);
                int dots = (int)card.Realm;
                for (int i = 0; i < _fallbackDots.Length; i++)
                {
                    if (_fallbackDots[i] != null)
                        _fallbackDots[i].gameObject.SetActive(i < dots);
                }
            }

            // 5. 加载原生门派卡底 + 0/1/2 境界卡框 + 5 档官方流光材质（按实际 star 匹配边框遮罩）
            NativeCardArtBridge.LoadFrameAndBottomSprites(_ctx, card, star, _sectBg, _levelFrame, _cts.Token);
            ApplySkinQualityMaterials(card, star, _levelFrame, _faceFlashImage);

            // 6. 立绘层：自定义 PNG > 原版 Spine 动态立绘 > 原版静态立绘
            if (hasCustom)
            {
                ClearSpineAnimations();
                _artImage.sprite = customSprite;
                _artImage.color = Color.white;
            }
            else if (_usingNative && resolvedBaseId > 0 && card.ArtSkinId > 0 && TryRenderSpineSkinArt(resolvedBaseId, card.ArtSkinId))
            {
                _artImage.sprite = null;
                _artImage.color = new Color(1f, 1f, 1f, 0f);
            }
            else
            {
                ClearSpineAnimations();
                if (card.ArtCardId > 0)
                {
                    NativeCardArtBridge.LoadOfficialCardArt(_ctx, card.ArtCardId, card.ArtSkinId, _artImage, _cts.Token);
                }
                else
                {
                    _artImage.sprite = null;
                    _artImage.color = new Color(0.10f, 0.12f, 0.15f, 0.65f);
                }
            }

            if (_artHintObj != null)
                _artHintObj.SetActive(!hasCustom && card.ArtCardId <= 0);

            ApplyArtTransformOnly(card);
        }

        public bool AreSpritesLoaded(DiyCard card)
        {
            if (_specialFaceLayout != null)
            {
                if (_specialFaceLayout.levelBackground != null
                    && _specialFaceLayout.levelBackground.enabled
                    && _specialFaceLayout.levelBackground.sprite == null)
                {
                    return false;
                }
                return true;
            }

            if (_levelFrame == null || _levelFrame.sprite == null) return false;
            if (_activeSpineKey.Length > 0) return true;
            if (card != null && string.IsNullOrEmpty(card.ArtImagePath) && card.ArtCardId > 0)
            {
                if (_artImage == null || _artImage.sprite == null) return false;
            }
            return true;
        }

        bool TryRenderSpecialFaceLayout(
            DiyCard card,
            int baseId,
            int star,
            string displayName,
            string formattedDesc,
            int animaCost,
            int hpCost)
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
                    if (!BuildSpecialFaceInstance(faceAddr, bgLayer, fgLayer))
                        return false;
                    _activeSpecialFaceKey = key;
                }

                if (_cardFaceObj != null) _cardFaceObj.SetActive(false);
                if (_specialFaceRoot != null) _specialFaceRoot.gameObject.SetActive(true);

                // 写入 DIY 卡名、描述、各星级灵气与血耗
                // 对齐原版 CardItem.ApplyCardFace：超凡/至臻特殊卡面中 NameLabel 与 NameLabel_EN 共用标题栏父节点，
                // 必须保持其父节点为激活态、仅关闭 NameLabel_EN 自身，否则会连带隐藏卡名。
                if (_specialFaceLayout.englishNameLabel != null)
                {
                    Transform enParent = _specialFaceLayout.englishNameLabel.transform.parent;
                    if (enParent != null)
                        enParent.gameObject.SetActive(true);
                    _specialFaceLayout.englishNameLabel.gameObject.SetActive(false);
                    _specialFaceLayout.englishNameLabel.text = displayName;
                }
                if (_specialFaceLayout.nameLabel != null)
                {
                    Transform nameParent = _specialFaceLayout.nameLabel.transform.parent;
                    if (nameParent != null)
                        nameParent.gameObject.SetActive(true);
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

                // 加载破框/全画幅边框与门派底图（对齐原版 CardItem.LoadLevelBG / LoadSectBG）
                CardConfig conf = NativeCardArtBridge.BuildPreviewCardConfig(card, star);
                int skinRarity = CardSkinModule.GetCardSkinRarity(skinId);
                bool isFullArt = skinRarity == 6;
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
                        ? AssetNameUtil.GetCardBottomSpritePath(conf)
                        : null;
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

                // 挂载用户指定的 5 档流光品质材质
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
            if (inst == null)
            {
                ClearSpecialFaceLayout();
                return false;
            }

            DisableRaycasts(inst);
            ILRComponentBridge bridge = inst.GetComponent<ILRComponentBridge>();
            _specialFaceLayout = bridge != null ? bridge.GetILRObjectInitialized<CardSkinFaceLayout>() : null;
            if (_specialFaceLayout == null)
            {
                ClearSpecialFaceLayout();
                return false;
            }

            if (!string.IsNullOrEmpty(bgLayer) || !string.IsNullOrEmpty(fgLayer))
            {
                _specialFaceLayout.LoadSpriteLayers(bgLayer, fgLayer, _cts.Token);
            }

            TryPlaySpineIdleRecursive(inst);
            return true;
        }

        void ClearSpecialFaceLayout()
        {
            if (_specialFaceRoot != null)
            {
                try { ProjectUtils.ReleaseAddressableInstances(_specialFaceRoot, null); } catch (Exception) { }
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
                    if (hasBack)
                    {
                        GameObject bgGo = ProjectUtils.InstantiateAddressablePrefab(backPath, _backAnimRoot);
                        if (bgGo != null)
                        {
                            DisableRaycasts(bgGo);
                            TryPlaySpineIdleRecursive(bgGo);
                        }
                    }
                    if (hasFront)
                    {
                        GameObject fgGo = ProjectUtils.InstantiateAddressablePrefab(frontPath, _frontAnimRoot);
                        if (fgGo != null)
                        {
                            DisableRaycasts(fgGo);
                            TryPlaySpineIdleRecursive(fgGo);
                        }
                    }
                    _activeSpineKey = key;
                }

                if (_backAnimRoot != null)
                {
                    _backAnimRoot.gameObject.SetActive(hasBack);
                    _backAnimRoot.localEulerAngles = Vector3.zero;
                }
                if (_frontAnimRoot != null)
                {
                    _frontAnimRoot.gameObject.SetActive(hasFront);
                    _frontAnimRoot.localEulerAngles = Vector3.zero;
                }
                return true;
            }
            catch (Exception ex)
            {
                if (_ctx != null) _ctx.Log.Warn("加载 Spine 动态皮肤失败，已回退静态立绘：" + ex.Message);
                ClearSpineAnimations();
                return false;
            }
        }

        void ClearSpineAnimations()
        {
            if (_backAnimRoot != null)
            {
                try { ProjectUtils.ReleaseAddressableInstances(_backAnimRoot, null); } catch (Exception) { }
                _backAnimRoot.gameObject.SetActive(false);
            }
            if (_frontAnimRoot != null)
            {
                try { ProjectUtils.ReleaseAddressableInstances(_frontAnimRoot, null); } catch (Exception) { }
                _frontAnimRoot.gameObject.SetActive(false);
            }
            _activeSpineKey = "";
        }

        /// <summary>
        /// 尝试对预制体内的 Spine SkeletonGraphic 触发 "Idle" 循环播放（无需强引用 spine-unity.dll）。
        /// 即使反射不可用，大部分官方预制体自身也已默认勾选 Idle 自动循环。
        /// </summary>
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
                    Type stateType = animState.GetType();
                    MethodInfo setAnim = stateType.GetMethod("SetAnimation", new Type[] { typeof(int), typeof(string), typeof(bool) });
                    if (setAnim != null)
                    {
                        setAnim.Invoke(animState, new object[] { 0, "Idle", true });
                    }
                }
            }
            catch (Exception) { }
        }

        /// <summary>
        /// 按官方真实材质语义挂载 5 档流光：
        ///   - 普通：无流光
        ///   - 能品：CardFrameFlash_1_{star}（原色边框流光）
        ///   - 逸品：CardFrameFlash_1_{star} + CardFaceFlash_1（原色边框+全卡流光）
        ///   - 仙品：CardFrameFlash_1_{star} + CardFaceFlash_1_4（原色边框+强效全卡流光）
        ///   - 异画：CardFrameFlash_2_{star} + CardFaceFlash_1（水墨银白边框+全卡流光）
        /// </summary>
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
                    if (faceFlashImg != null)
                    {
                        faceFlashImg.material = null;
                        faceFlashImg.gameObject.SetActive(false);
                    }
                    return;
                }

                string framePath = card.SkinQuality == DiySkinQuality.YiHua
                    ? ("CardFrameFlash_2_" + starStr)
                    : ("CardFrameFlash_1_" + starStr);

                if (frameImg != null)
                {
                    Material fm = EffectFactory.TryLoadMaterial(framePath);
                    frameImg.material = fm;
                }

                if (card.SkinQuality == DiySkinQuality.NengPin)
                {
                    if (faceFlashImg != null)
                    {
                        faceFlashImg.material = null;
                        faceFlashImg.gameObject.SetActive(false);
                    }
                    return;
                }

                if (faceFlashImg != null)
                {
                    string facePath = card.SkinQuality == DiySkinQuality.XianPin
                        ? "CardFaceFlash_1_4"
                        : "CardFaceFlash_1";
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

        /// <summary>拖动平移或滚轮缩放时的高频轻量更新，不重新加载贴图。</summary>
        public void ApplyArtTransformOnly(DiyCard card)
        {
            if (card == null || _artImageRect == null) return;
            float scale = card.ArtScale;
            if (scale < DiyCard.MinArtScale) scale = DiyCard.MinArtScale;
            if (scale > DiyCard.MaxArtScale) scale = DiyCard.MaxArtScale;

            _artImageRect.localScale = new Vector3(scale, scale, 1f);
            _artImageRect.anchoredPosition = new Vector2(card.ArtOffsetX, card.ArtOffsetY);
        }

        public void Dispose()
        {
            CancelPendingLoads();
            ClearSpecialFaceLayout();
            ClearSpineAnimations();
            if (_nativeInstance != null)
            {
                try { ProjectUtils.ReleaseAddressableInstances(_outerRoot.transform, null); } catch (Exception) { }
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

                // 彻底屏蔽原版卡牌的点击/悬停/拖拽战斗交互，避免在非对局场景触碰 BattleManager
                CanvasGroup cg = go.GetComponent<CanvasGroup>();
                if (cg == null) cg = go.AddComponent<CanvasGroup>();
                cg.blocksRaycasts = false;
                cg.interactable = false;
                DisableRaycasts(go);

                // 按实际预制体尺寸等比缩放到目标槽位
                RectTransform rt = go.GetComponent<RectTransform>();
                if (rt != null)
                {
                    rt.anchorMin = new Vector2(0.5f, 0.5f);
                    rt.anchorMax = new Vector2(0.5f, 0.5f);
                    rt.pivot = new Vector2(0.5f, 0.5f);
                    rt.anchoredPosition = Vector2.zero;
                    float nativeW = rt.rect.width > 10f ? rt.rect.width : FallbackBaseWidth;
                    float nativeH = rt.rect.height > 10f ? rt.rect.height : FallbackBaseHeight;
                    float sx = _targetWidth / nativeW;
                    float sy = _targetHeight / nativeH;
                    float s = sx < sy ? sx : sy;
                    rt.localScale = new Vector3(s, s, 1f);
                }

                // 隐藏非预览用子节点
                SetChildActive(go.transform, "CardBack", false);
                SetChildActive(go.transform, "DelayShowAnim", false);
                SetChildActive(go.transform, "AllTypeFlag", false);
                SetChildActive(go.transform, "UpgradableFX", false);
                SetChildActive(go.transform, "KeywordsDescPos", false);
                SetChildActive(go.transform, "FaceFlashImage", false);
                SetChildActive(go.transform, "MixedCardFaceRoot", false);
                SetChildActive(go.transform, "HoleCardFlag", false);
                SetChildActive(go.transform, "CardFace", true);

                Transform cardFaceTf = FindDeep(go.transform, "CardFace");
                _cardFaceObj = cardFaceTf != null ? cardFaceTf.gameObject : null;
                _backAnimRoot = FindDeep(go.transform, "BackAnimRoot");
                _frontAnimRoot = FindDeep(go.transform, "FrontAnimRoot");
                if (_backAnimRoot != null) _backAnimRoot.gameObject.SetActive(false);
                if (_frontAnimRoot != null) _frontAnimRoot.gameObject.SetActive(false);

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
                if (animaT != null)
                {
                    _animaObj = animaT.gameObject;
                    _animaLabel = animaT.GetComponentInChildren<TextMeshProUGUI>(true);
                }
                Transform hpT = FindDeep(go.transform, "HpCost");
                if (hpT != null)
                {
                    _hpObj = hpT.gameObject;
                    _hpLabel = hpT.GetComponentInChildren<TextMeshProUGUI>(true);
                }

                // 在原生 Icon 图层位置插入 RectMask2D 裁剪视口，以支持自定义立绘的自由缩放平移
                Image nativeIcon = FindDeepImage(go.transform, "Icon");
                if (nativeIcon == null || _nameLabel == null || _descLabel == null)
                {
                    ProjectUtils.ReleaseAddressableInstances(parent, null);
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

        void WrapIconWithCropMask(Image nativeIcon)
        {
            RectTransform iconRt = nativeIcon.rectTransform;
            Transform iconParent = iconRt.parent;
            int sibling = iconRt.GetSiblingIndex();

            var maskGo = new GameObject("DiyArtCropMask", typeof(RectTransform), typeof(RectMask2D));
            maskGo.transform.SetParent(iconParent, false);
            maskGo.transform.SetSiblingIndex(sibling);

            RectTransform maskRt = maskGo.GetComponent<RectTransform>();
            maskRt.anchorMin = iconRt.anchorMin;
            maskRt.anchorMax = iconRt.anchorMax;
            maskRt.pivot = iconRt.pivot;
            maskRt.anchoredPosition = iconRt.anchoredPosition;
            maskRt.sizeDelta = iconRt.sizeDelta;
            maskRt.localScale = iconRt.localScale;
            maskRt.localRotation = iconRt.localRotation;

            // 把原生 Icon 放进裁剪框内并充满，作为自由缩放平移的图层
            iconRt.SetParent(maskRt, false);
            iconRt.anchorMin = Vector2.zero;
            iconRt.anchorMax = Vector2.one;
            iconRt.pivot = new Vector2(0.5f, 0.5f);
            iconRt.offsetMin = Vector2.zero;
            iconRt.offsetMax = Vector2.zero;
            iconRt.anchoredPosition = Vector2.zero;
            iconRt.localScale = Vector3.one;
            nativeIcon.preserveAspect = true;
            nativeIcon.raycastTarget = false;

            _artViewportRect = maskRt;
            _artImage = nativeIcon;
            _artImageRect = iconRt;
        }

        /// <summary>
        /// 仿实机卡面的自绘兜底布局：
        ///   上半右侧卡画（带 RectMask2D） + 上半左侧竖排卡名 + 下半暖色羊皮纸描述区 + 原生 0/1/2 边框 + 底部境界圆点。
        /// </summary>
        void BuildFallbackCard(Transform parent)
        {
            _usingNative = false;
            float w = _targetWidth;
            float h = _targetHeight;

            GameObject bgGo = DiyTheme.CreateStretchChild(parent, "FallbackBackdrop", 3f, 3f, -3f, -3f);
            _fallbackRealmBackdrop = bgGo.AddComponent<Image>();
            _fallbackRealmBackdrop.color = new Color(0.75f, 0.62f, 0.30f, 1f);
            _fallbackRealmBackdrop.raycastTarget = false;

            GameObject sectGo = DiyTheme.CreateStretchChild(parent, "SectBG", 6f, 6f, -6f, -6f);
            _sectBg = sectGo.AddComponent<Image>();
            _sectBg.color = Color.white;
            _sectBg.raycastTarget = false;

            float artLeft = w * 0.19f;
            float artTop = h * 0.035f;
            float artW = w * 0.76f;
            float artH = h * 0.50f;
            GameObject maskGo = DiyTheme.CreateTopLeftChild(parent, "DiyArtCropMask", artLeft, -artTop, artW, artH);
            maskGo.AddComponent<RectMask2D>();
            _artViewportRect = maskGo.GetComponent<RectTransform>();

            GameObject artGo = DiyTheme.CreateStretchChild(maskGo.transform, "Icon", 0f, 0f, 0f, 0f);
            _artImage = artGo.AddComponent<Image>();
            _artImage.preserveAspect = true;
            _artImage.color = Color.white;
            _artImage.raycastTarget = false;
            _artImageRect = artGo.GetComponent<RectTransform>();

            _artHintObj = DiyTheme.CreateStretchChild(maskGo.transform, "ArtHint", 4f, 4f, -4f, -4f);
            TextMeshProUGUI hintTmp = _artHintObj.AddComponent<TextMeshProUGUI>();
            TMP_FontAsset font = Ui.FindFont();
            if (font != null) hintTmp.font = font;
            hintTmp.text = "未选立绘";
            hintTmp.fontSize = w * 0.06f;
            hintTmp.alignment = TextAlignmentOptions.Center;
            hintTmp.color = new Color(0.25f, 0.22f, 0.18f, 0.7f);
            hintTmp.raycastTarget = false;

            float descTop = h * 0.545f;
            float descH = h * 0.405f;
            GameObject parchmentGo = DiyTheme.CreateTopLeftChild(parent, "ParchmentDescBG", w * 0.055f, -descTop, w * 0.89f, descH);
            Image parchImg = parchmentGo.AddComponent<Image>();
            parchImg.color = new Color(0.93f, 0.89f, 0.80f, 0.98f);
            parchImg.raycastTarget = false;

            GameObject descGo = DiyTheme.CreateStretchChild(parchmentGo.transform, "DescLabel", 10f, 8f, -10f, -8f);
            _descLabel = descGo.AddComponent<TextMeshProUGUI>();
            if (font != null) _descLabel.font = font;
            _descLabel.fontSize = w * 0.082f;
            _descLabel.color = new Color(0.18f, 0.14f, 0.11f, 1f);
            _descLabel.alignment = TextAlignmentOptions.Center;
            _descLabel.enableWordWrapping = true;
            _descLabel.richText = true;
            _descLabel.raycastTarget = false;

            GameObject frameGo = DiyTheme.CreateStretchChild(parent, "LevelBG", 0f, 0f, 0f, 0f);
            _levelFrame = frameGo.AddComponent<Image>();
            _levelFrame.color = Color.white;
            _levelFrame.raycastTarget = false;

            GameObject nameStrip = DiyTheme.CreateTopLeftChild(parent, "NameStrip", w * 0.045f, -h * 0.04f, w * 0.145f, h * 0.49f);
            Image stripBg = nameStrip.AddComponent<Image>();
            stripBg.color = new Color(0.08f, 0.07f, 0.06f, 0.62f);
            stripBg.raycastTarget = false;

            GameObject nameGo = DiyTheme.CreateStretchChild(nameStrip.transform, "NameLabel", 1f, 2f, -1f, -2f);
            _nameLabel = nameGo.AddComponent<TextMeshProUGUI>();
            if (font != null) _nameLabel.font = font;
            _nameLabel.fontSize = w * 0.088f;
            _nameLabel.fontStyle = FontStyles.Bold;
            _nameLabel.color = new Color(0.98f, 0.97f, 0.94f, 1f);
            _nameLabel.alignment = TextAlignmentOptions.Top;
            _nameLabel.lineSpacing = -12f;
            _nameLabel.raycastTarget = false;

            float badgeSize = w * 0.145f;
            _animaObj = DiyTheme.CreateTopLeftChild(parent, "Anima", w - badgeSize - 6f, -6f, badgeSize, badgeSize);
            Image aImg = _animaObj.AddComponent<Image>();
            aImg.color = new Color(0.17f, 0.50f, 0.75f, 0.96f);
            aImg.raycastTarget = false;
            GameObject aLblGo = DiyTheme.CreateStretchChild(_animaObj.transform, "AnimaLabel", 0f, 0f, 0f, 0f);
            _animaLabel = aLblGo.AddComponent<TextMeshProUGUI>();
            if (font != null) _animaLabel.font = font;
            _animaLabel.fontSize = badgeSize * 0.62f;
            _animaLabel.fontStyle = FontStyles.Bold;
            _animaLabel.color = Color.white;
            _animaLabel.alignment = TextAlignmentOptions.Center;
            _animaLabel.raycastTarget = false;

            _hpObj = DiyTheme.CreateTopLeftChild(parent, "HpCost", w - badgeSize - 6f, -(badgeSize + 10f), badgeSize, badgeSize);
            Image hImg = _hpObj.AddComponent<Image>();
            hImg.color = new Color(0.65f, 0.15f, 0.19f, 0.96f);
            hImg.raycastTarget = false;
            GameObject hLblGo = DiyTheme.CreateStretchChild(_hpObj.transform, "HpCostLabel", 0f, 0f, 0f, 0f);
            _hpLabel = hLblGo.AddComponent<TextMeshProUGUI>();
            if (font != null) _hpLabel.font = font;
            _hpLabel.fontSize = badgeSize * 0.62f;
            _hpLabel.fontStyle = FontStyles.Bold;
            _hpLabel.color = Color.white;
            _hpLabel.alignment = TextAlignmentOptions.Center;
            _hpLabel.raycastTarget = false;

            float dotSize = 6f;
            float dotGap = 5f;
            float totalW = 6 * dotSize + 5 * dotGap;
            float startX = (w - totalW) * 0.5f;
            for (int i = 0; i < 6; i++)
            {
                GameObject dotGo = DiyTheme.CreateTopLeftChild(parent, "RealmDot_" + i.ToString(CultureInfo.InvariantCulture), startX + i * (dotSize + dotGap), -(h - 12f), dotSize, dotSize);
                Image dImg = dotGo.AddComponent<Image>();
                dImg.color = new Color(0.95f, 0.85f, 0.30f, 1f);
                dImg.raycastTarget = false;
                _fallbackDots[i] = dImg;
            }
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
            int baseId = cardId;
            try
            {
                int r = CardFactory.GetBaseCardId(cardId);
                if (r > 0) baseId = r;
            }
            catch (Exception) { }
            return baseId;
        }

        static void SetCostBadge(GameObject root, TextMeshProUGUI label, int value)
        {
            if (root == null) return;
            bool show = value > 0;
            root.SetActive(show);
            if (show && label != null)
                label.text = value.ToString(CultureInfo.InvariantCulture);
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
            {
                if (graphics[i] != null) graphics[i].raycastTarget = false;
            }
        }

        static string ToVerticalText(string text)
        {
            if (string.IsNullOrEmpty(text)) return "";
            var sb = new StringBuilder(text.Length * 2);
            for (int i = 0; i < text.Length; i++)
            {
                if (i > 0) sb.Append('\n');
                sb.Append(text[i]);
            }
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
                default: return new Color(0.55f, 0.60f, 0.64f, 1f);
            }
        }

        static void SetChildActive(Transform root, string childName, bool active)
        {
            Transform t = FindDeep(root, childName);
            if (t != null) t.gameObject.SetActive(active);
        }

        static Transform FindDeep(Transform root, string name)
        {
            if (root == null) return null;
            Transform[] all = root.GetComponentsInChildren<Transform>(true);
            for (int i = 0; i < all.Length; i++)
            {
                if (all[i] != null && all[i].name == name) return all[i];
            }
            return null;
        }

        static Image FindDeepImage(Transform root, string name)
        {
            Transform t = FindDeep(root, name);
            return t == null ? null : t.GetComponent<Image>();
        }

        static TextMeshProUGUI FindDeepTmp(Transform root, string name)
        {
            Transform t = FindDeep(root, name);
            return t == null ? null : t.GetComponent<TextMeshProUGUI>();
        }
    }
}
#endif
