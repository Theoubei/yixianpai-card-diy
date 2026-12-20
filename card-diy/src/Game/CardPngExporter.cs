#if YX_GAME
using System.Globalization;
using CardDiy.Core;

namespace CardDiy.Game
{
    /// <summary>导出卡面 PNG 的规范命名器。</summary>
    public static class CardPngExporter
    {
        public static string BuildSinglePngName(DiyCard card)
        {
            if (card == null) return "diy_card";
            string name = string.IsNullOrEmpty(card.Name) ? card.Id : card.Name;
            string modeTag = card.IsDream ? "_梦境" : "";
            string fuseTag = card.FusionEnabled ? "_融合" : "";
            string qual = DiyEnumNames.SkinQualityShortTag(card.SkinQuality);
            string qualSeg = qual.Length > 0 ? ("_" + qual) : "";
            return name + "_" + DiyEnumNames.RealmDisplay(card.Realm) + modeTag + fuseTag + qualSeg + "_" + card.StarLevel.ToString(CultureInfo.InvariantCulture) + "级";
        }

        public static string BuildTrioPngName(DiyCard card)
        {
            if (card == null) return "diy_card_trio";
            string name = string.IsNullOrEmpty(card.Name) ? card.Id : card.Name;
            string modeTag = card.IsDream ? "_梦境" : "";
            string fuseTag = card.FusionEnabled ? "_融合" : "";
            string qual = DiyEnumNames.SkinQualityShortTag(card.SkinQuality);
            string qualSeg = qual.Length > 0 ? ("_" + qual) : "";
            return name + "_" + DiyEnumNames.RealmDisplay(card.Realm) + modeTag + fuseTag + qualSeg + "_1-3级图鉴";
        }
    }
}
#endif
