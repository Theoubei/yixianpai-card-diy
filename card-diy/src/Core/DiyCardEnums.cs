using System;

namespace CardDiy.Core
{
    /// <summary>门派（数值与游戏 Proto.Sect 对齐）。</summary>
    public enum DiySect
    {
        None = 0,
        YunLingJianZong = 1,
        QiXingGe = 2,
        WuXingDaoMeng = 3,
        DuanXuanZong = 4
    }

    /// <summary>副职（数值与游戏 Proto.Career 对齐）。</summary>
    public enum DiyCareer
    {
        None = 0,
        LianDanShi = 1,
        FuZhouShi = 2,
        QinShi = 3,
        HuaShi = 4,
        ZhenFaShi = 5,
        LingZhiShi = 6,
        MingLiShi = 7
    }

    /// <summary>境界（数值与游戏 Proto.Level 对齐）。</summary>
    public enum DiyRealm
    {
        LianQi = 1,
        ZhuJi = 2,
        JinDan = 3,
        YuanYing = 4,
        HuaShen = 5,
        FanXu = 6
    }

    /// <summary>牌型（数值与游戏 Proto.CardType 对齐）。</summary>
    public enum DiyCardType
    {
        Normal = 0,
        Consume = 1,
        Refine = 2,
        Sustain = 3,
        Change = 4
    }

    /// <summary>子类别（常用项与游戏 Proto.Subcategory 对齐）。</summary>
    public enum DiySubcategory
    {
        None = 0,
        JiYuan = 1,
        Artifact = 2,
        Pet = 3,
        MiShu = 4,
        Growth = 5,
        Dream = 14
    }

    /// <summary>皮肤品质流光（对应游戏原生 CardFrameFlash_1/2_{星级} 与 CardFaceFlash_1/_1_4）。</summary>
    public enum DiySkinQuality
    {
        Normal = 0,
        NengPin = 1,
        YiPin = 2,
        XianPin = 3,
        YiHua = 4
    }

    /// <summary>
    /// 枚举显示名、JSON 键名与安全解析表。
    /// 严格遵守 ILRuntime 规则（YX006/YX007）：不调用 enum.ToString()，不使用三参数 Enum.Parse。
    /// </summary>
    public static class DiyEnumNames
    {
        public static readonly DiySect[] AllSects = new DiySect[]
        {
            DiySect.None,
            DiySect.YunLingJianZong,
            DiySect.QiXingGe,
            DiySect.WuXingDaoMeng,
            DiySect.DuanXuanZong
        };

        public static readonly DiyCareer[] AllCareers = new DiyCareer[]
        {
            DiyCareer.None,
            DiyCareer.LianDanShi,
            DiyCareer.FuZhouShi,
            DiyCareer.QinShi,
            DiyCareer.HuaShi,
            DiyCareer.ZhenFaShi,
            DiyCareer.LingZhiShi,
            DiyCareer.MingLiShi
        };

        public static readonly DiyRealm[] AllRealms = new DiyRealm[]
        {
            DiyRealm.LianQi,
            DiyRealm.ZhuJi,
            DiyRealm.JinDan,
            DiyRealm.YuanYing,
            DiyRealm.HuaShen,
            DiyRealm.FanXu
        };

        public static readonly DiyCardType[] AllCardTypes = new DiyCardType[]
        {
            DiyCardType.Normal,
            DiyCardType.Consume,
            DiyCardType.Refine,
            DiyCardType.Sustain,
            DiyCardType.Change
        };

        public static readonly DiySubcategory[] AllSubcategories = new DiySubcategory[]
        {
            DiySubcategory.None,
            DiySubcategory.JiYuan,
            DiySubcategory.Artifact,
            DiySubcategory.Pet,
            DiySubcategory.MiShu,
            DiySubcategory.Growth,
            DiySubcategory.Dream
        };

        public static string SectDisplay(DiySect sect)
        {
            switch (sect)
            {
                case DiySect.YunLingJianZong: return "云灵剑宗";
                case DiySect.QiXingGe: return "七星阁";
                case DiySect.WuXingDaoMeng: return "五行道盟";
                case DiySect.DuanXuanZong: return "锻玄宗";
                default: return "无门派";
            }
        }

        public static string SectKey(DiySect sect)
        {
            switch (sect)
            {
                case DiySect.YunLingJianZong: return "YunLingJianZong";
                case DiySect.QiXingGe: return "QiXingGe";
                case DiySect.WuXingDaoMeng: return "WuXingDaoMeng";
                case DiySect.DuanXuanZong: return "DuanXuanZong";
                default: return "None";
            }
        }

        public static DiySect ParseSect(string text, int numericFallback)
        {
            if (!string.IsNullOrEmpty(text))
            {
                if (Eq(text, "YunLingJianZong") || Eq(text, "云灵剑宗")) return DiySect.YunLingJianZong;
                if (Eq(text, "QiXingGe") || Eq(text, "七星阁")) return DiySect.QiXingGe;
                if (Eq(text, "WuXingDaoMeng") || Eq(text, "五行道盟")) return DiySect.WuXingDaoMeng;
                if (Eq(text, "DuanXuanZong") || Eq(text, "锻玄宗")) return DiySect.DuanXuanZong;
                if (Eq(text, "None") || Eq(text, "InvalidSect") || Eq(text, "无门派")) return DiySect.None;
            }
            return SectFromInt(numericFallback);
        }

        public static DiySect SectFromInt(int v)
        {
            switch (v)
            {
                case 1: return DiySect.YunLingJianZong;
                case 2: return DiySect.QiXingGe;
                case 3: return DiySect.WuXingDaoMeng;
                case 4: return DiySect.DuanXuanZong;
                default: return DiySect.None;
            }
        }

        public static string CareerDisplay(DiyCareer career)
        {
            switch (career)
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

        public static string CareerKey(DiyCareer career)
        {
            switch (career)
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

        public static DiyCareer ParseCareer(string text, int numericFallback)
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
            return CareerFromInt(numericFallback);
        }

        public static DiyCareer CareerFromInt(int v)
        {
            switch (v)
            {
                case 1: return DiyCareer.LianDanShi;
                case 2: return DiyCareer.FuZhouShi;
                case 3: return DiyCareer.QinShi;
                case 4: return DiyCareer.HuaShi;
                case 5: return DiyCareer.ZhenFaShi;
                case 6: return DiyCareer.LingZhiShi;
                case 7: return DiyCareer.MingLiShi;
                default: return DiyCareer.None;
            }
        }

        public static string RealmDisplay(DiyRealm realm)
        {
            switch (realm)
            {
                case DiyRealm.LianQi: return "炼气";
                case DiyRealm.ZhuJi: return "筑基";
                case DiyRealm.JinDan: return "金丹";
                case DiyRealm.YuanYing: return "元婴";
                case DiyRealm.HuaShen: return "化神";
                case DiyRealm.FanXu: return "返虚";
                default: return "炼气";
            }
        }

        public static string RealmKey(DiyRealm realm)
        {
            switch (realm)
            {
                case DiyRealm.LianQi: return "LianQi";
                case DiyRealm.ZhuJi: return "ZhuJi";
                case DiyRealm.JinDan: return "JinDan";
                case DiyRealm.YuanYing: return "YuanYing";
                case DiyRealm.HuaShen: return "HuaShen";
                case DiyRealm.FanXu: return "FanXu";
                default: return "LianQi";
            }
        }

        public static DiyRealm ParseRealm(string text, int numericFallback)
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
            return RealmFromInt(numericFallback);
        }

        public static DiyRealm RealmFromInt(int v)
        {
            switch (v)
            {
                case 2: return DiyRealm.ZhuJi;
                case 3: return DiyRealm.JinDan;
                case 4: return DiyRealm.YuanYing;
                case 5: return DiyRealm.HuaShen;
                case 6: return DiyRealm.FanXu;
                default: return DiyRealm.LianQi;
            }
        }

        public static string CardTypeDisplay(DiyCardType t)
        {
            switch (t)
            {
                case DiyCardType.Consume: return "消耗";
                case DiyCardType.Refine: return "炼化";
                case DiyCardType.Sustain: return "持续";
                case DiyCardType.Change: return "变化";
                default: return "普通";
            }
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

        public static DiyCardType ParseCardType(string text, int numericFallback)
        {
            if (!string.IsNullOrEmpty(text))
            {
                if (Eq(text, "Consume") || Eq(text, "消耗")) return DiyCardType.Consume;
                if (Eq(text, "Refine") || Eq(text, "炼化")) return DiyCardType.Refine;
                if (Eq(text, "Sustain") || Eq(text, "持续")) return DiyCardType.Sustain;
                if (Eq(text, "Change") || Eq(text, "变化")) return DiyCardType.Change;
                if (Eq(text, "Normal") || Eq(text, "普通")) return DiyCardType.Normal;
            }
            return CardTypeFromInt(numericFallback);
        }

        public static DiyCardType CardTypeFromInt(int v)
        {
            switch (v)
            {
                case 1: return DiyCardType.Consume;
                case 2: return DiyCardType.Refine;
                case 3: return DiyCardType.Sustain;
                case 4: return DiyCardType.Change;
                default: return DiyCardType.Normal;
            }
        }

        public static string SubcategoryDisplay(DiySubcategory s)
        {
            switch (s)
            {
                case DiySubcategory.JiYuan: return "机缘";
                case DiySubcategory.Artifact: return "法宝";
                case DiySubcategory.Pet: return "灵宠";
                case DiySubcategory.MiShu: return "秘术";
                case DiySubcategory.Growth: return "成长";
                case DiySubcategory.Dream: return "梦境";
                default: return "常规";
            }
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

        public static DiySubcategory ParseSubcategory(string text, int numericFallback)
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
            return SubcategoryFromInt(numericFallback);
        }

        public static DiySubcategory SubcategoryFromInt(int v)
        {
            switch (v)
            {
                case 1: return DiySubcategory.JiYuan;
                case 2: return DiySubcategory.Artifact;
                case 3: return DiySubcategory.Pet;
                case 4: return DiySubcategory.MiShu;
                case 5: return DiySubcategory.Growth;
                case 14: return DiySubcategory.Dream;
                default: return DiySubcategory.None;
            }
        }

        public static DiySect CycleSect(DiySect current, int delta)
        {
            int idx = 0;
            for (int i = 0; i < AllSects.Length; i++)
            {
                if (AllSects[i] == current) { idx = i; break; }
            }
            int next = (idx + delta) % AllSects.Length;
            if (next < 0) next += AllSects.Length;
            return AllSects[next];
        }

        public static DiyCareer CycleCareer(DiyCareer current, int delta)
        {
            int idx = 0;
            for (int i = 0; i < AllCareers.Length; i++)
            {
                if (AllCareers[i] == current) { idx = i; break; }
            }
            int next = (idx + delta) % AllCareers.Length;
            if (next < 0) next += AllCareers.Length;
            return AllCareers[next];
        }

        public static DiyRealm CycleRealm(DiyRealm current, int delta)
        {
            int idx = 0;
            for (int i = 0; i < AllRealms.Length; i++)
            {
                if (AllRealms[i] == current) { idx = i; break; }
            }
            int next = (idx + delta) % AllRealms.Length;
            if (next < 0) next += AllRealms.Length;
            return AllRealms[next];
        }

        public static DiyCardType CycleCardType(DiyCardType current, int delta)
        {
            int idx = 0;
            for (int i = 0; i < AllCardTypes.Length; i++)
            {
                if (AllCardTypes[i] == current) { idx = i; break; }
            }
            int next = (idx + delta) % AllCardTypes.Length;
            if (next < 0) next += AllCardTypes.Length;
            return AllCardTypes[next];
        }

        public static DiySubcategory CycleSubcategory(DiySubcategory current, int delta)
        {
            int idx = 0;
            for (int i = 0; i < AllSubcategories.Length; i++)
            {
                if (AllSubcategories[i] == current) { idx = i; break; }
            }
            int next = (idx + delta) % AllSubcategories.Length;
            if (next < 0) next += AllSubcategories.Length;
            return AllSubcategories[next];
        }

        public static string SkinQualityDisplay(DiySkinQuality q)
        {
            switch (q)
            {
                case DiySkinQuality.NengPin: return "能品(原色边框流光)";
                case DiySkinQuality.YiPin: return "逸品(原色边框+全卡流光)";
                case DiySkinQuality.XianPin: return "仙品(原色边框+强效流光)";
                case DiySkinQuality.YiHua: return "异画(水墨银边+全卡流光)";
                default: return "普通";
            }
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

        public static DiySkinQuality ParseSkinQuality(string text, int numericFallback)
        {
            if (!string.IsNullOrEmpty(text))
            {
                if (Eq(text, "NengPin") || Eq(text, "能品")) return DiySkinQuality.NengPin;
                if (Eq(text, "YiPin") || Eq(text, "逸品")) return DiySkinQuality.YiPin;
                if (Eq(text, "XianPin") || Eq(text, "仙品")) return DiySkinQuality.XianPin;
                if (Eq(text, "YiHua") || Eq(text, "异画") || Eq(text, "DanQingPu") || Eq(text, "丹青谱")) return DiySkinQuality.YiHua;
                if (Eq(text, "Normal") || Eq(text, "普通")) return DiySkinQuality.Normal;
            }
            return SkinQualityFromInt(numericFallback);
        }

        public static DiySkinQuality SkinQualityFromInt(int v)
        {
            switch (v)
            {
                case 1: return DiySkinQuality.NengPin;
                case 2: return DiySkinQuality.YiPin;
                case 3: return DiySkinQuality.XianPin;
                case 4: return DiySkinQuality.YiHua;
                default: return DiySkinQuality.Normal;
            }
        }

        static bool Eq(string a, string b)
        {
            return string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
        }
    }
}
