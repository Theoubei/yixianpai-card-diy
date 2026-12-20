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
    /// 桥接游戏原生资源与卡牌配置（逃生舱层）。
    /// 修正星级索引映射：DiyCard.StarLevel (1..3) -> Proto.CardConfig.rarity (0..2)，确保原生卡框正确加载。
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
            conf.rarity = clampedStar - 1; // 游戏官方 rarity 为 0/1/2（对应 1/2/3 级）
            conf.sect = (Sect)(int)card.Sect;
            conf.career = (Career)(int)card.Career;
            conf.cardType = (CardType)(int)card.CardType;
            conf.subcategory = (Subcategory)(int)card.Subcategory;
            conf.anima = card.GetAnimaCostForStar(clampedStar);
            conf.hpCost = card.GetHpCostForStar(clampedStar);
            conf.actionAgain = card.ActionAgain;
            return conf;
        }

        public static string GetFrameSpritePath(DiyCard card, int starLevel)
        {
            if (card == null) return "CardUI_LianQi_0";
            if (card.Subcategory == DiySubcategory.Dream)
                return "DreamCardUI_" + DiyEnumNames.RealmKey(card.Realm);
            int nativeRarity = (starLevel < 1 ? 1 : (starLevel > 3 ? 3 : starLevel)) - 1;
            return "CardUI_" + DiyEnumNames.RealmKey(card.Realm) + "_" + nativeRarity.ToString(CultureInfo.InvariantCulture);
        }

        public static void LoadFrameAndBottomSprites(
            ModContext ctx,
            DiyCard card,
            int starLevel,
            Image sectBg,
            Image levelFrame,
            CancellationToken token)
        {
            if (card == null) return;
            CardConfig conf = BuildPreviewCardConfig(card, starLevel);

            if (sectBg != null)
            {
                try
                {
                    string bottomPath = AssetNameUtil.GetCardBottomSpritePath(conf);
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

        public static void LoadOfficialCardArt(
            ModContext ctx,
            int artCardId,
            int artSkinId,
            Image artIcon,
            CancellationToken token)
        {
            if (artIcon == null) return;
            if (artCardId <= 0)
            {
                artIcon.sprite = null;
                return;
            }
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

        public static bool TryFindOfficialCard(string query, out CardConfig found, out string error)
        {
            found = null;
            error = null;
            if (string.IsNullOrEmpty(query) || query.Trim().Length == 0)
            {
                error = "请输入原版卡名或卡牌 ID";
                return false;
            }

            string trimmed = query.Trim();
            int cardId;
            if (int.TryParse(trimmed, NumberStyles.Integer, CultureInfo.InvariantCulture, out cardId) && cardId > 0)
            {
                try
                {
                    CardConfig byId = CardFactory.FindCardConfig(cardId);
                    if (byId != null)
                    {
                        found = byId;
                        return true;
                    }
                }
                catch (Exception ex)
                {
                    error = "按 ID 查询原版卡失败：" + ex.Message;
                    return false;
                }
                error = "未找到 ID 为 " + trimmed + " 的原版卡";
                return false;
            }

            try
            {
                List<CardConfig> all = ConfigManager.GetCardConfigs((SeasonMechanismType)0, true);
                if (all == null || all.Count == 0)
                {
                    error = "当前场景尚未加载原版卡表";
                    return false;
                }

                CardConfig partialMatch = null;
                for (int i = 0; i < all.Count; i++)
                {
                    CardConfig c = all[i];
                    if (c == null || string.IsNullOrEmpty(c.name)) continue;
                    if (string.Equals(c.name, trimmed, StringComparison.OrdinalIgnoreCase))
                    {
                        if (c.rarity == 0 || found == null) found = c;
                        if (c.rarity == 0) return true;
                    }
                    else if (c.name.IndexOf(trimmed, StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        if (partialMatch == null || (partialMatch.rarity != 0 && c.rarity == 0))
                            partialMatch = c;
                    }
                }

                if (found != null) return true;
                if (partialMatch != null)
                {
                    found = partialMatch;
                    return true;
                }

                error = "未找到包含「" + trimmed + "」的原版卡";
                return false;
            }
            catch (Exception ex)
            {
                error = "检索原版卡表失败：" + ex.Message;
                return false;
            }
        }

        public static DiyCard CreateTemplateFromOfficial(CardConfig official, string defaultAuthor)
        {
            var card = new DiyCard();
            if (official == null) return card;

            int baseId = official.id;
            try
            {
                int resolved = CardFactory.GetBaseCardId(official.id);
                if (resolved > 0) baseId = resolved;
            }
            catch (Exception) { }

            card.Name = DiyCard.ClampName(string.IsNullOrEmpty(official.name) ? "原版牌" : official.name);
            card.Realm = DiyEnumNames.RealmFromInt((int)official.level);
            card.StarLevel = official.rarity >= 0 && official.rarity <= 2 ? (official.rarity + 1) : 1;
            card.Sect = DiyEnumNames.SectFromInt((int)official.sect);
            card.Career = DiyEnumNames.CareerFromInt((int)official.career);
            card.CardType = DiyEnumNames.CardTypeFromInt((int)official.cardType);
            card.Subcategory = DiyEnumNames.SubcategoryFromInt((int)official.subcategory);
            card.AnimaCost = official.anima < 0 ? -official.anima : official.anima;
            card.HpCost = official.hpCost < 0 ? -official.hpCost : official.hpCost;
            card.ActionAgain = official.actionAgain;
            card.ArtCardId = baseId;
            card.ArtSkinId = 0;
            card.ArtImagePath = "";
            card.ResetArtTransform();
            card.DescLv1 = SafePlainDesc(official);
            card.DescLv2 = "";
            card.DescLv3 = "";
            card.Author = defaultAuthor ?? "";

            // 官方 rarity 为 0/1/2，分别映射到 1/2/3 级描述与独立灵气/生命消耗
            try
            {
                List<CardConfig> tiers = ConfigManager.GetCardConfigsAllRarity(official.id);
                if (tiers != null)
                {
                    for (int i = 0; i < tiers.Count; i++)
                    {
                        CardConfig t = tiers[i];
                        if (t == null) continue;
                        string parsed = SafePlainDesc(t);
                        int ta = t.anima < 0 ? -t.anima : t.anima;
                        int th = t.hpCost < 0 ? -t.hpCost : t.hpCost;
                        if (t.rarity == 0)
                        {
                            card.DescLv1 = parsed;
                            card.AnimaCost = ta;
                            card.HpCost = th;
                        }
                        else if (t.rarity == 1)
                        {
                            card.DescLv2 = parsed;
                            card.AnimaCostLv2 = ta;
                            card.HpCostLv2 = th;
                        }
                        else if (t.rarity == 2)
                        {
                            card.DescLv3 = parsed;
                            card.AnimaCostLv3 = ta;
                            card.HpCostLv3 = th;
                        }
                    }
                }
            }
            catch (Exception) { }

            card.Normalize();
            return card;
        }

        static string _cachedOfficialCatalogJson;

        /// <summary>
        /// 导出游戏完整官方基础卡牌列表为 JSON，供独立工作台进行 0ms 实时模糊检索、模板导入与原版立绘/皮肤提取。
        /// </summary>
        public static string GetOfficialCatalogJson(ModContext ctx)
        {
            if (!string.IsNullOrEmpty(_cachedOfficialCatalogJson))
                return _cachedOfficialCatalogJson;

            try
            {
                List<CardConfig> all = ConfigManager.GetCardConfigs((SeasonMechanismType)0, true);
                if (all == null || all.Count == 0) return "{\"cards\":[]}";

                // 按基础卡 ID 去重（使用 string 键规避 ILRuntime YX014 警告）
                var byBaseId = new Dictionary<string, CardConfig>();
                var orderedKeys = new List<string>();
                for (int i = 0; i < all.Count; i++)
                {
                    CardConfig c = all[i];
                    if (c == null || c.id <= 0 || string.IsNullOrEmpty(c.name)) continue;
                    int baseId = c.id;
                    try
                    {
                        int r = CardFactory.GetBaseCardId(c.id);
                        if (r > 0) baseId = r;
                    }
                    catch (Exception) { }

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

                var sb = new StringBuilder(orderedKeys.Count * 160 + 64);
                sb.Append("{\"cards\":[");
                for (int i = 0; i < orderedKeys.Count; i++)
                {
                    if (i > 0) sb.Append(",");
                    string key = orderedKeys[i];
                    CardConfig c = byBaseId[key];
                    int baseId = c.id;
                    try
                    {
                        int r = CardFactory.GetBaseCardId(c.id);
                        if (r > 0) baseId = r;
                    }
                    catch (Exception) { }

                    string d1 = SafePlainDesc(c);
                    string d2 = "";
                    string d3 = "";
                    int anima1 = c.anima < 0 ? -c.anima : c.anima;
                    int anima2 = -1;
                    int anima3 = -1;
                    int hp1 = c.hpCost < 0 ? -c.hpCost : c.hpCost;
                    int hp2 = -1;
                    int hp3 = -1;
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

                    sb.Append("{\"id\":");
                    sb.Append(baseId.ToString(CultureInfo.InvariantCulture));
                    sb.Append(",\"name\":");
                    sb.Append(DiyCardJson.EscapeString(c.name));
                    sb.Append(",\"realm\":");
                    sb.Append(DiyCardJson.EscapeString(DiyEnumNames.RealmKey(realm)));
                    sb.Append(",\"realmName\":");
                    sb.Append(DiyCardJson.EscapeString(DiyEnumNames.RealmDisplay(realm)));
                    sb.Append(",\"sect\":");
                    sb.Append(DiyCardJson.EscapeString(DiyEnumNames.SectKey(sect)));
                    sb.Append(",\"sectName\":");
                    sb.Append(DiyCardJson.EscapeString(DiyEnumNames.SectDisplay(sect)));
                    sb.Append(",\"career\":");
                    sb.Append(DiyCardJson.EscapeString(DiyEnumNames.CareerKey(career)));
                    sb.Append(",\"careerName\":");
                    sb.Append(DiyCardJson.EscapeString(DiyEnumNames.CareerDisplay(career)));
                    sb.Append(",\"cardType\":");
                    sb.Append(DiyCardJson.EscapeString(DiyEnumNames.CardTypeKey(ctype)));
                    sb.Append(",\"subcategory\":");
                    sb.Append(DiyCardJson.EscapeString(DiyEnumNames.SubcategoryKey(sub)));
                    sb.Append(",\"animaCost\":");
                    sb.Append(anima1.ToString(CultureInfo.InvariantCulture));
                    sb.Append(",\"animaCostLv2\":");
                    sb.Append(anima2.ToString(CultureInfo.InvariantCulture));
                    sb.Append(",\"animaCostLv3\":");
                    sb.Append(anima3.ToString(CultureInfo.InvariantCulture));
                    sb.Append(",\"hpCost\":");
                    sb.Append(hp1.ToString(CultureInfo.InvariantCulture));
                    sb.Append(",\"hpCostLv2\":");
                    sb.Append(hp2.ToString(CultureInfo.InvariantCulture));
                    sb.Append(",\"hpCostLv3\":");
                    sb.Append(hp3.ToString(CultureInfo.InvariantCulture));
                    sb.Append(",\"actionAgain\":");
                    sb.Append(c.actionAgain ? "true" : "false");
                    sb.Append(",\"descLv1\":");
                    sb.Append(DiyCardJson.EscapeString(d1));
                    sb.Append(",\"descLv2\":");
                    sb.Append(DiyCardJson.EscapeString(d2));
                    sb.Append(",\"descLv3\":");
                    sb.Append(DiyCardJson.EscapeString(d3));

                    // 可选原版皮肤 ID 列表与详细品级/动效标注
                    List<int> skins = null;
                    try { skins = ConfigManager.GetCardSkinIds(baseId); }
                    catch (Exception) { }

                    sb.Append(",\"skinIds\":[");
                    if (skins != null)
                    {
                        for (int s = 0; s < skins.Count; s++)
                        {
                            if (s > 0) sb.Append(",");
                            sb.Append(skins[s].ToString(CultureInfo.InvariantCulture));
                        }
                    }
                    sb.Append("],\"skins\":[");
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

                if (orderedKeys.Count > 0)
                    _cachedOfficialCatalogJson = sb.ToString();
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
            int rarity = 0;
            int theme = 0;
            bool isSpecial = false;
            bool isSpineAnim = false;
            try
            {
                rarity = CardSkinModule.GetCardSkinRarity(skinId);
                theme = CardSkinModule.GetCardSkinTheme(skinId);
                if (CardSkinModule.IsAdvancedSkin(skinId))
                {
                    string bg, fg;
                    string addr = CardSkinFaceLayout.GetFaceAddress(baseId, skinId, out bg, out fg);
                    if (!string.IsNullOrEmpty(addr) && ProjectUtils.CheckResourceExist(addr))
                        isSpecial = true;
                }
                if (!isSpecial)
                {
                    string backPath = AssetNameUtil.GetCardSkinFacePath(baseId, skinId, false);
                    string frontPath = AssetNameUtil.GetCardSkinFacePath(baseId, skinId, true);
                    if ((!string.IsNullOrEmpty(backPath) && ProjectUtils.CheckResourceExist(backPath))
                        || (!string.IsNullOrEmpty(frontPath) && ProjectUtils.CheckResourceExist(frontPath)))
                    {
                        isSpineAnim = true;
                    }
                }
            }
            catch (Exception) { }

            string tierName = GetSkinRarityDisplay(rarity);
            var lbl = new StringBuilder(32);
            lbl.Append(tierName);
            if (theme == 10) lbl.Append("·丹青谱");
            if (isSpecial) lbl.Append(rarity == 6 ? "·全画动效" : "·破框异画");
            else if (isSpineAnim) lbl.Append("·Spine动效");
            lbl.Append(" (");
            lbl.Append(skinId.ToString(CultureInfo.InvariantCulture));
            lbl.Append(")");

            sb.Append("{\"id\":");
            sb.Append(skinId.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"rarity\":");
            sb.Append(rarity.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"theme\":");
            sb.Append(theme.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"animated\":");
            sb.Append((isSpineAnim || isSpecial) ? "true" : "false");
            sb.Append(",\"special\":");
            sb.Append(isSpecial ? "true" : "false");
            sb.Append(",\"label\":");
            sb.Append(DiyCardJson.EscapeString(lbl.ToString()));
            sb.Append("}");
        }

        public static string GetSkinRarityDisplay(int rarity)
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

        static string SafePlainDesc(CardConfig conf)
        {
            if (conf == null) return "";
            try
            {
                string plain = ConfigExtension.ParsePlainDescription(conf);
                if (!string.IsNullOrEmpty(plain))
                    return DiyRichText.NormalizeImportedOfficialDesc(plain);
            }
            catch (Exception) { }
            return DiyRichText.NormalizeImportedOfficialDesc(conf.desc ?? "");
        }
    }
}
#endif
