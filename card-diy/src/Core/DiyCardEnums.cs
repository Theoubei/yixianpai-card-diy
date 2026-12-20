using System;

namespace CardDiy.Core
{
    public enum DiySect { None = 0, YunLingJianZong = 1, QiXingGe = 2, WuXingDaoMeng = 3, DuanXuanZong = 4 }
    public enum DiyCareer { None = 0, LianDanShi = 1, FuZhouShi = 2, QinShi = 3, HuaShi = 4, ZhenFaShi = 5, LingZhiShi = 6, MingLiShi = 7 }
    public enum DiyRealm { LianQi = 1, ZhuJi = 2, JinDan = 3, YuanYing = 4, HuaShen = 5, FanXu = 6 }
    public enum DiyCardType { Normal = 0, Consume = 1, Refine = 2, Sustain = 3, Change = 4 }
    public enum DiySubcategory { None = 0, JiYuan = 1, Artifact = 2, Pet = 3, MiShu = 4, Growth = 5, Dream = 14 }
    public enum DiyCardKind { Normal = 0, Dream = 1 }
    public enum DiySkinQuality { Normal = 0, NengPin = 1, YiPin = 2, XianPin = 3, YiHua = 4 }

    /// <summary>
    /// ILRuntime 安全枚举表（不调用 enum.ToString() 或三参 Enum.Parse）。
    /// </summary>
    public static class DiyEnumNames
    {
        public static string SectDisplay(DiySect s)
        {
            switch (s)
            {
                case DiySect.YunLingJianZong: return "云灵剑宗";
                case DiySect.QiXingGe: return "七星阁";
                case DiySect.WuXingDaoMeng: return "五行道盟";
                case DiySect.DuanXuanZong: return "锻玄宗";
                default: return "无门派";
            }
        }

        public static string SectKey(DiySect s)
        {
            switch (s)
            {
                case DiySect.YunLingJianZong: return "YunLingJianZong";
                case DiySect.QiXingGe: return "QiXingGe";
                case DiySect.WuXingDaoMeng: return "WuXingDaoMeng";
                case DiySect.DuanXuanZong: return "DuanXuanZong";
                default: return "None";
            }
        }

        public static DiySect ParseSect(string text, int fb)
        {
            if (!string.IsNullOrEmpty(text))
            {
                if (Eq(text, "YunLingJianZong") || Eq(text, "云灵剑宗")) return DiySect.YunLingJianZong;
                if (Eq(text, "QiXingGe") || Eq(text, "七星阁")) return DiySect.QiXingGe;
                if (Eq(text, "WuXingDaoMeng") || Eq(text, "五行道盟")) return DiySect.WuXingDaoMeng;
                if (Eq(text, "DuanXuanZong") || Eq(text, "锻玄宗")) return DiySect.DuanXuanZong;
                if (Eq(text, "None") || Eq(text, "InvalidSect") || Eq(text, "无门派")) return DiySect.None;
            }
            return SectFromInt(fb);
        }

        public static DiySect SectFromInt(int v)
        {
            return (v >= 1 && v <= 4) ? (DiySect)v : DiySect.None;
        }

        public static string CareerDisplay(DiyCareer c)
        {
            switch (c)
            {
                case DiyCareer.LianDanShi: return "炼丹师";
                case DiyCareer.FuZhouShi: return "符咒师";
                case DiyCareer.QinShi: return "琴师";
                case DiyCareer.HuaShi: return "画师";
                case DiyCareer.ZhenFaShi: return "阵法师";
                case DiyCareer.LingZhiShi: return "灵植师";
                case DiyCareer.MingLiShi: return "命理师";
                default: return "无副职";
            }
        }

        public static string CareerKey(DiyCareer c)
        {
            switch (c)
            {
                case DiyCareer.LianDanShi: return "LianDanShi";
                case DiyCareer.FuZhouShi: return "FuZhouShi";
                case DiyCareer.QinShi: return "QinShi";
                case DiyCareer.HuaShi: return "HuaShi";
                case DiyCareer.ZhenFaShi: return "ZhenFaShi";
                case DiyCareer.LingZhiShi: return "LingZhiShi";
                case DiyCareer.MingLiShi: return "MingLiShi";
                default: return "None";
            }
        }

        public static DiyCareer ParseCareer(string text, int fb)
        {
            if (!string.IsNullOrEmpty(text))
            {
                if (Eq(text, "LianDanShi") || Eq(text, "炼丹师")) return DiyCareer.LianDanShi;
                if (Eq(text, "FuZhouShi") || Eq(text, "符咒师")) return DiyCareer.FuZhouShi;
                if (Eq(text, "QinShi") || Eq(text, "琴师")) return DiyCareer.QinShi;
                if (Eq(text, "HuaShi") || Eq(text, "画师")) return DiyCareer.HuaShi;
                if (Eq(text, "ZhenFaShi") || Eq(text, "阵法师")) return DiyCareer.ZhenFaShi;
                if (Eq(text, "LingZhiShi") || Eq(text, "灵植师")) return DiyCareer.LingZhiShi;
                if (Eq(text, "MingLiShi") || Eq(text, "命理师")) return DiyCareer.MingLiShi;
                if (Eq(text, "None") || Eq(text, "InvalidCareer") || Eq(text, "无副职")) return DiyCareer.None;
            }
            return CareerFromInt(fb);
        }

        public static DiyCareer CareerFromInt(int v)
        {
            return (v >= 1 && v <= 7) ? (DiyCareer)v : DiyCareer.None;
        }

        public static string RealmDisplay(DiyRealm r)
        {
            switch (r)
            {
                case DiyRealm.ZhuJi: return "筑基";
                case DiyRealm.JinDan: return "金丹";
                case DiyRealm.YuanYing: return "元婴";
                case DiyRealm.HuaShen: return "化神";
                case DiyRealm.FanXu: return "返虚";
                default: return "炼气";
            }
        }

        public static string RealmKey(DiyRealm r)
        {
            switch (r)
            {
                case DiyRealm.ZhuJi: return "ZhuJi";
                case DiyRealm.JinDan: return "JinDan";
                case DiyRealm.YuanYing: return "YuanYing";
                case DiyRealm.HuaShen: return "HuaShen";
                case DiyRealm.FanXu: return "FanXu";
                default: return "LianQi";
            }
        }

        public static DiyRealm ParseRealm(string text, int fb)
        {
            if (!string.IsNullOrEmpty(text))
            {
                if (Eq(text, "LianQi") || Eq(text, "炼气")) return DiyRealm.LianQi;
                if (Eq(text, "ZhuJi") || Eq(text, "筑基")) return DiyRealm.ZhuJi;
                if (Eq(text, "JinDan") || Eq(text, "金丹")) return DiyRealm.JinDan;
                if (Eq(text, "YuanYing") || Eq(text, "元婴")) return DiyRealm.YuanYing;
                if (Eq(text, "HuaShen") || Eq(text, "化神")) return DiyRealm.HuaShen;
                if (Eq(text, "FanXu") || Eq(text, "返虚")) return DiyRealm.FanXu;
            }
            return RealmFromInt(fb);
        }

        public static DiyRealm RealmFromInt(int v)
        {
            return (v >= 1 && v <= 6) ? (DiyRealm)v : DiyRealm.LianQi;
        }

        public static string CardTypeKey(DiyCardType t)
        {
            switch (t)
            {
                case DiyCardType.Consume: return "Consume";
                case DiyCardType.Refine: return "Refine";
                case DiyCardType.Sustain: return "Sustain";
                case DiyCardType.Change: return "Change";
                default: return "Normal";
            }
        }

        public static DiyCardType ParseCardType(string text, int fb)
        {
            if (!string.IsNullOrEmpty(text))
            {
                if (Eq(text, "Consume") || Eq(text, "消耗")) return DiyCardType.Consume;
                if (Eq(text, "Refine") || Eq(text, "炼化")) return DiyCardType.Refine;
                if (Eq(text, "Sustain") || Eq(text, "持续")) return DiyCardType.Sustain;
                if (Eq(text, "Change") || Eq(text, "变化")) return DiyCardType.Change;
                if (Eq(text, "Normal") || Eq(text, "普通")) return DiyCardType.Normal;
            }
            return CardTypeFromInt(fb);
        }

        public static DiyCardType CardTypeFromInt(int v)
        {
            return (v >= 1 && v <= 4) ? (DiyCardType)v : DiyCardType.Normal;
        }

        public static string SubcategoryKey(DiySubcategory s)
        {
            switch (s)
            {
                case DiySubcategory.JiYuan: return "JiYuan";
                case DiySubcategory.Artifact: return "Artifact";
                case DiySubcategory.Pet: return "Pet";
                case DiySubcategory.MiShu: return "MiShu";
                case DiySubcategory.Growth: return "Growth";
                case DiySubcategory.Dream: return "Dream";
                default: return "None";
            }
        }

        public static DiySubcategory ParseSubcategory(string text, int fb)
        {
            if (!string.IsNullOrEmpty(text))
            {
                if (Eq(text, "JiYuan") || Eq(text, "机缘")) return DiySubcategory.JiYuan;
                if (Eq(text, "Artifact") || Eq(text, "法宝")) return DiySubcategory.Artifact;
                if (Eq(text, "Pet") || Eq(text, "灵宠")) return DiySubcategory.Pet;
                if (Eq(text, "MiShu") || Eq(text, "秘术")) return DiySubcategory.MiShu;
                if (Eq(text, "Growth") || Eq(text, "成长")) return DiySubcategory.Growth;
                if (Eq(text, "Dream") || Eq(text, "DreamCard") || Eq(text, "梦境")) return DiySubcategory.Dream;
                if (Eq(text, "None") || Eq(text, "InvalidSubcategory") || Eq(text, "常规")) return DiySubcategory.None;
            }
            return SubcategoryFromInt(fb);
        }

        public static DiySubcategory SubcategoryFromInt(int v)
        {
            if (v == 14) return DiySubcategory.Dream;
            return (v >= 1 && v <= 5) ? (DiySubcategory)v : DiySubcategory.None;
        }

        public static string SkinQualityShortTag(DiySkinQuality q)
        {
            switch (q)
            {
                case DiySkinQuality.NengPin: return "能品";
                case DiySkinQuality.YiPin: return "逸品";
                case DiySkinQuality.XianPin: return "仙品";
                case DiySkinQuality.YiHua: return "异画";
                default: return "";
            }
        }

        public static string SkinQualityKey(DiySkinQuality q)
        {
            switch (q)
            {
                case DiySkinQuality.NengPin: return "NengPin";
                case DiySkinQuality.YiPin: return "YiPin";
                case DiySkinQuality.XianPin: return "XianPin";
                case DiySkinQuality.YiHua: return "YiHua";
                default: return "Normal";
            }
        }

        public static DiySkinQuality ParseSkinQuality(string text, int fb)
        {
            if (!string.IsNullOrEmpty(text))
            {
                if (Eq(text, "NengPin") || Eq(text, "能品")) return DiySkinQuality.NengPin;
                if (Eq(text, "YiPin") || Eq(text, "逸品")) return DiySkinQuality.YiPin;
                if (Eq(text, "XianPin") || Eq(text, "仙品")) return DiySkinQuality.XianPin;
                if (Eq(text, "YiHua") || Eq(text, "异画") || Eq(text, "DanQingPu") || Eq(text, "丹青谱")) return DiySkinQuality.YiHua;
                if (Eq(text, "Normal") || Eq(text, "普通")) return DiySkinQuality.Normal;
            }
            return (fb >= 1 && fb <= 4) ? (DiySkinQuality)fb : DiySkinQuality.Normal;
        }

        public static string CardKindKey(DiyCardKind k)
        {
            return k == DiyCardKind.Dream ? "Dream" : "Normal";
        }

        public static DiyCardKind ParseCardKind(string text, int fb)
        {
            if (!string.IsNullOrEmpty(text))
            {
                if (Eq(text, "Dream") || Eq(text, "DreamCard") || Eq(text, "梦境") || Eq(text, "梦卡")) return DiyCardKind.Dream;
                return DiyCardKind.Normal;
            }
            return fb == 1 ? DiyCardKind.Dream : DiyCardKind.Normal;
        }

        static bool Eq(string a, string b)
        {
            return string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
        }
    }
}
