#if YX_GAME
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Threading;
using CardDiy.Core;
using Proto;
using UnityEngine;
using UnityEngine.UI;
using Yx.ModSdk;

namespace CardDiy.Game
{
    /// <summary>
    /// 桥接游戏原生资源与官方卡牌配置（逃生舱层）。
    /// </summary>
    public static class NativeCardArtBridge
    {
        public static CardConfig BuildPreviewCardConfig(DiyCard card, int starLevel)
        {
            var conf = new CardConfig();
            if (card == null) return conf;
            int clampedStar = starLevel < 1 ? 1 : (starLevel > 3 ? 3 : starLevel);
            conf.id = card.ArtCardId > 0 ? card.ArtCardId : 1000001;
            conf.name = card.GetDisplayName();
            conf.desc = card.GetDescriptionForStar(clampedStar);
            conf.level = (Level)(int)card.Realm;
            conf.rarity = clampedStar - 1;
            conf.sect = (Sect)(int)card.Sect;
            conf.career = (Career)(int)card.Career;
            conf.cardType = (CardType)(int)card.CardType;
            conf.subcategory = card.IsDream ? Subcategory.DreamCard : (Subcategory)(int)card.Subcategory;
            conf.anima = card.GetAnimaCostForStar(clampedStar);
            conf.hpCost = card.GetHpCostForStar(clampedStar);
            conf.actionAgain = card.ActionAgain;
            return conf;
        }

        public static string GetFrameSpritePath(DiyCard card, int starLevel)
        {
            if (card == null) return "CardUI_LianQi_0";
            if (card.IsDream) return "DreamCardUI_" + DiyEnumNames.RealmKey(card.Realm);
            int nativeRarity = (starLevel < 1 ? 1 : (starLevel > 3 ? 3 : starLevel)) - 1;
            return "CardUI_" + DiyEnumNames.RealmKey(card.Realm) + "_" + nativeRarity.ToString(CultureInfo.InvariantCulture);
        }

        public static void LoadFrameAndBottomSprites(ModContext ctx, DiyCard card, int starLevel, Image sectBg, Image levelFrame, CancellationToken token)
        {
            if (card == null) return;
            CardConfig conf = BuildPreviewCardConfig(card, starLevel);

            if (sectBg != null)
            {
                try
                {
                    // 原版梦境卡无门派/副职底纹
                    string bottomPath = card.IsDream ? "" : AssetNameUtil.GetCardBottomSpritePath(conf);
                    if (!string.IsNullOrEmpty(bottomPath))
                    {
                        sectBg.gameObject.SetActive(true);
                        sectBg.color = Color.white;
                        AsyncLoadExtensions.LoadSprite(sectBg, bottomPath, null, false, token);
                    }
                    else
                    {
                        sectBg.sprite = null;
                        sectBg.gameObject.SetActive(false);
                    }
                }
                catch (Exception ex)
                {
                    if (ctx != null) ctx.Log.Warn("加载门派/副职卡底失败：" + ex.Message);
                }
            }

            if (levelFrame != null)
            {
                try
                {
                    string framePath = GetFrameSpritePath(card, starLevel);
                    if (!string.IsNullOrEmpty(framePath))
                    {
                        levelFrame.color = Color.white;
                        AsyncLoadExtensions.LoadSprite(levelFrame, framePath, null, false, token);
                    }
                }
                catch (Exception ex)
                {
                    if (ctx != null) ctx.Log.Warn("加载境界卡框失败：" + ex.Message);
                }
            }
        }

        public static void LoadOfficialCardArt(ModContext ctx, int artCardId, int artSkinId, Image artIcon, CancellationToken token)
        {
            if (artIcon == null) return;
            if (artCardId <= 0) { artIcon.sprite = null; return; }
            try
            {
                int baseId = CardFactory.GetBaseCardId(artCardId);
                if (baseId <= 0) baseId = artCardId;
                string iconName = AssetNameUtil.GetCardSpriteName(baseId, artSkinId, null);
                if (!string.IsNullOrEmpty(iconName))
                {
                    artIcon.color = Color.white;
                    AsyncLoadExtensions.LoadSprite(artIcon, iconName, null, false, token);
                }
                else
                {
                    artIcon.sprite = null;
                }
            }
            catch (Exception ex)
            {
                if (ctx != null) ctx.Log.Warn("加载原版卡画失败：" + ex.Message);
            }
        }

        static string _cachedOfficialCatalogJson;

        /// <summary>导出完整官方卡牌列表为 JSON（含梦境/融合标注与皮肤动效元数据）。</summary>
        public static string GetOfficialCatalogJson(ModContext ctx)
        {
            if (!string.IsNullOrEmpty(_cachedOfficialCatalogJson))
                return _cachedOfficialCatalogJson;

            try
            {
                List<CardConfig> all = ConfigManager.GetCardConfigs((SeasonMechanismType)0, true);
                if (all == null || all.Count == 0) return "{\"cards\":[]}";

                var combineByOutput = BuildCombineLookup();
                var byBaseId = new Dictionary<string, CardConfig>();
                var orderedKeys = new List<string>();
                for (int i = 0; i < all.Count; i++)
                {
                    CardConfig c = all[i];
                    if (c == null || c.id <= 0 || string.IsNullOrEmpty(c.name)) continue;
                    // 跳过 ArenaCardDiy 临时注入的自定义牌 ID 段（77000000..77999999），避免污染官方参考卡表
                    if (c.id >= 77000000 && c.id < 78000000) continue;
                    int baseId = ResolveBaseId(c.id);
                    string key = baseId.ToString(CultureInfo.InvariantCulture);
                    CardConfig existing;
                    if (!byBaseId.TryGetValue(key, out existing))
                    {
                        byBaseId[key] = c;
                        orderedKeys.Add(key);
                    }
                    else if (existing.rarity != 0 && c.rarity == 0)
                    {
                        byBaseId[key] = c;
                    }
                }

                var sb = new StringBuilder(orderedKeys.Count * 180 + 2048);
                sb.Append("{\"cards\":[");
                int emittedCount = 0;
                for (int i = 0; i < orderedKeys.Count; i++)
                {
                    if (emittedCount > 0) sb.Append(",");
                    emittedCount++;
                    string key = orderedKeys[i];
                    CardConfig c = byBaseId[key];
                    int baseId = ResolveBaseId(c.id);

                    string d1 = SafePlainDesc(c), d2 = "", d3 = "";
                    int anima1 = c.anima < 0 ? -c.anima : c.anima, anima2 = -1, anima3 = -1;
                    int hp1 = c.hpCost < 0 ? -c.hpCost : c.hpCost, hp2 = -1, hp3 = -1;
                    try
                    {
                        List<CardConfig> tiers = ConfigManager.GetCardConfigsAllRarity(c.id);
                        if (tiers != null)
                        {
                            for (int t = 0; t < tiers.Count; t++)
                            {
                                CardConfig tc = tiers[t];
                                if (tc == null) continue;
                                int ta = tc.anima < 0 ? -tc.anima : tc.anima;
                                int th = tc.hpCost < 0 ? -tc.hpCost : tc.hpCost;
                                if (tc.rarity == 0) { d1 = SafePlainDesc(tc); anima1 = ta; hp1 = th; }
                                else if (tc.rarity == 1) { d2 = SafePlainDesc(tc); anima2 = ta; hp2 = th; }
                                else if (tc.rarity == 2) { d3 = SafePlainDesc(tc); anima3 = ta; hp3 = th; }
                            }
                        }
                    }
                    catch (Exception) { }

                    DiyRealm realm = DiyEnumNames.RealmFromInt((int)c.level);
                    DiySect sect = DiyEnumNames.SectFromInt((int)c.sect);
                    DiyCareer career = DiyEnumNames.CareerFromInt((int)c.career);
                    DiyCardType ctype = DiyEnumNames.CardTypeFromInt((int)c.cardType);
                    DiySubcategory sub = DiyEnumNames.SubcategoryFromInt((int)c.subcategory);
                    bool isDream = sub == DiySubcategory.Dream;

                    int fusionLeftId = 0, fusionRightId = 0;
                    CardCombineConfig comb;
                    if (combineByOutput.TryGetValue(key, out comb) && comb != null)
                    {
                        fusionLeftId = comb.inputCard1;
                        fusionRightId = comb.inputCard2;
                    }
                    else
                    {
                        TryGetOverrideFusionPair(c, out fusionLeftId, out fusionRightId);
                    }

                    sb.Append("{\"id\":"); sb.Append(baseId.ToString(CultureInfo.InvariantCulture));
                    sb.Append(",\"name\":"); sb.Append(DiyCardJson.EscapeString(c.name));
                    sb.Append(",\"isDream\":"); sb.Append(isDream ? "true" : "false");
                    sb.Append(",\"fusionLeftId\":"); sb.Append(fusionLeftId.ToString(CultureInfo.InvariantCulture));
                    sb.Append(",\"fusionRightId\":"); sb.Append(fusionRightId.ToString(CultureInfo.InvariantCulture));
                    sb.Append(",\"realm\":"); sb.Append(DiyCardJson.EscapeString(DiyEnumNames.RealmKey(realm)));
                    sb.Append(",\"realmName\":"); sb.Append(DiyCardJson.EscapeString(DiyEnumNames.RealmDisplay(realm)));
                    sb.Append(",\"sect\":"); sb.Append(DiyCardJson.EscapeString(DiyEnumNames.SectKey(sect)));
                    sb.Append(",\"sectName\":"); sb.Append(DiyCardJson.EscapeString(DiyEnumNames.SectDisplay(sect)));
                    sb.Append(",\"career\":"); sb.Append(DiyCardJson.EscapeString(DiyEnumNames.CareerKey(career)));
                    sb.Append(",\"careerName\":"); sb.Append(DiyCardJson.EscapeString(DiyEnumNames.CareerDisplay(career)));
                    sb.Append(",\"cardType\":"); sb.Append(DiyCardJson.EscapeString(DiyEnumNames.CardTypeKey(ctype)));
                    sb.Append(",\"subcategory\":"); sb.Append(DiyCardJson.EscapeString(DiyEnumNames.SubcategoryKey(sub)));
                    sb.Append(",\"animaCost\":"); sb.Append(anima1.ToString(CultureInfo.InvariantCulture));
                    sb.Append(",\"animaCostLv2\":"); sb.Append(anima2.ToString(CultureInfo.InvariantCulture));
                    sb.Append(",\"animaCostLv3\":"); sb.Append(anima3.ToString(CultureInfo.InvariantCulture));
                    sb.Append(",\"hpCost\":"); sb.Append(hp1.ToString(CultureInfo.InvariantCulture));
                    sb.Append(",\"hpCostLv2\":"); sb.Append(hp2.ToString(CultureInfo.InvariantCulture));
                    sb.Append(",\"hpCostLv3\":"); sb.Append(hp3.ToString(CultureInfo.InvariantCulture));
                    sb.Append(",\"actionAgain\":"); sb.Append(c.actionAgain ? "true" : "false");
                    sb.Append(",\"descLv1\":"); sb.Append(DiyCardJson.EscapeString(d1));
                    sb.Append(",\"descLv2\":"); sb.Append(DiyCardJson.EscapeString(d2));
                    sb.Append(",\"descLv3\":"); sb.Append(DiyCardJson.EscapeString(d3));

                    List<int> skins = null;
                    try { skins = ConfigManager.GetCardSkinIds(baseId); } catch (Exception) { }
                    sb.Append(",\"skins\":[");
                    if (skins != null)
                    {
                        for (int s = 0; s < skins.Count; s++)
                        {
                            if (s > 0) sb.Append(",");
                            AppendSkinMetaJson(sb, baseId, skins[s]);
                        }
                    }
                    sb.Append("]}");
                }
                sb.Append("]}");

                if (emittedCount > 0) _cachedOfficialCatalogJson = sb.ToString();
                return sb.ToString();
            }
            catch (Exception ex)
            {
                if (ctx != null) ctx.Log.Warn("导出官方卡表失败：" + ex.Message);
                return "{\"cards\":[]}";
            }
        }

        static void AppendSkinMetaJson(StringBuilder sb, int baseId, int skinId)
        {
            int rarity = 0, theme = 0;
            bool isSpecial = false, isSpineAnim = false;
            try
            {
                rarity = CardSkinModule.GetCardSkinRarity(skinId);
                theme = CardSkinModule.GetCardSkinTheme(skinId);
                if (CardSkinModule.IsAdvancedSkin(skinId))
                {
                    string bg, fg;
                    string addr = CardSkinFaceLayout.GetFaceAddress(baseId, skinId, out bg, out fg);
                    if (!string.IsNullOrEmpty(addr) && ProjectUtils.CheckResourceExist(addr)) isSpecial = true;
                }
                if (!isSpecial)
                {
                    string backPath = AssetNameUtil.GetCardSkinFacePath(baseId, skinId, false);
                    string frontPath = AssetNameUtil.GetCardSkinFacePath(baseId, skinId, true);
                    if ((!string.IsNullOrEmpty(backPath) && ProjectUtils.CheckResourceExist(backPath))
                        || (!string.IsNullOrEmpty(frontPath) && ProjectUtils.CheckResourceExist(frontPath)))
                        isSpineAnim = true;
                }
            }
            catch (Exception) { }

            var lbl = new StringBuilder(32);
            lbl.Append(GetSkinRarityDisplay(rarity));
            if (theme == 10) lbl.Append("·丹青谱");
            if (isSpecial) lbl.Append(rarity == 6 ? "·全画动效" : "·破框异画");
            else if (isSpineAnim) lbl.Append("·Spine动效");
            lbl.Append(" ("); lbl.Append(skinId.ToString(CultureInfo.InvariantCulture)); lbl.Append(")");

            sb.Append("{\"id\":"); sb.Append(skinId.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"animated\":"); sb.Append((isSpineAnim || isSpecial) ? "true" : "false");
            sb.Append(",\"label\":"); sb.Append(DiyCardJson.EscapeString(lbl.ToString()));
            sb.Append("}");
        }

        static string GetSkinRarityDisplay(int rarity)
        {
            switch (rarity)
            {
                case 1: return "能品";
                case 2: return "逸品";
                case 3: return "神品";
                case 4: return "仙品";
                case 5: return "超凡";
                case 6: return "至臻";
                default: return "皮肤";
            }
        }

        static int ResolveBaseId(int cardId)
        {
            try { int r = CardFactory.GetBaseCardId(cardId); if (r > 0) return r; } catch (Exception) { }
            return cardId;
        }

        static string SafePlainDesc(CardConfig conf)
        {
            if (conf == null) return "";
            try
            {
                string plain = ConfigExtension.ParsePlainDescription(conf);
                if (!string.IsNullOrEmpty(plain)) return DiyRichText.NormalizeImportedOfficialDesc(plain);
            }
            catch (Exception) { }
            return DiyRichText.NormalizeImportedOfficialDesc(conf.desc ?? "");
        }

        static Dictionary<string, CardCombineConfig> BuildCombineLookup()
        {
            var map = new Dictionary<string, CardCombineConfig>();
            try
            {
                List<CardCombineConfig> list = ConfigManager.cardCombineConfigs;
                if (list == null) return map;
                for (int i = 0; i < list.Count; i++)
                {
                    CardCombineConfig cc = list[i];
                    if (cc == null || cc.outputCard <= 0 || cc.inputCard1 <= 0 || cc.inputCard2 <= 0 || cc.inputCard2 == 182) continue;
                    string key = ResolveBaseId(cc.outputCard).ToString(CultureInfo.InvariantCulture);
                    if (!map.ContainsKey(key)) map[key] = cc;
                }
            }
            catch (Exception) { }
            return map;
        }

        static bool TryGetOverrideFusionPair(CardConfig conf, out int leftId, out int rightId)
        {
            leftId = 0; rightId = 0;
            if (conf == null) return false;
            try
            {
                List<int> ids = conf.overrideSpriteIds;
                if (ids != null && ids.Count >= 2 && ids[0] > 0 && ids[1] > 0)
                {
                    leftId = ids[0]; rightId = ids[1];
                    return true;
                }
            }
            catch (Exception) { }
            return false;
        }
    }
}
#endif
