using System.Globalization;

namespace CardDiy.Core
{
    /// <summary>
    /// 单张 DIY 卡牌的数据模型（纯 Core，不依赖 Unity 或游戏 DLL）。
    /// v0.4：支持分星级独立灵气/血耗、5 档品质（含异画/仙品）、宽松卡名存储（仅卡面展示截取前 6 字）。
    /// </summary>
    public sealed class DiyCard
    {
        public const int CurrentSchemaVersion = 4;
        public const int MaxNameLength = 32;
        public const int DisplayNameMaxLength = 6;
        public const float MinArtScale = 0.25f;
        public const float MaxArtScale = 4.0f;
        public const float MaxArtOffset = 400f;

        public int SchemaVersion = CurrentSchemaVersion;
        public string Id = "diy_001";
        public string Name = "未命名";
        public DiyRealm Realm = DiyRealm.LianQi;
        public int StarLevel = 1; // 1..3（对应游戏 CardConfig.rarity = 0..2）
        public DiySect Sect = DiySect.YunLingJianZong;
        public DiyCareer Career = DiyCareer.None;
        public DiyCardType CardType = DiyCardType.Normal;
        public DiySubcategory Subcategory = DiySubcategory.None;
        public int AnimaCost = 0;      // 1 级灵气消耗（兼容旧字段）
        public int AnimaCostLv2 = -1;  // 2 级灵气消耗（< 0 表示沿用 1 级）
        public int AnimaCostLv3 = -1;  // 3 级灵气消耗（< 0 表示沿用 1 级）
        public int HpCost = 0;         // 1 级生命消耗（兼容旧字段）
        public int HpCostLv2 = -1;     // 2 级生命消耗（< 0 表示沿用 1 级）
        public int HpCostLv3 = -1;     // 3 级生命消耗（< 0 表示沿用 1 级）
        public bool ActionAgain = false;
        public bool AutoColorNumbers = true;
        public DiySkinQuality SkinQuality = DiySkinQuality.Normal;
        public int SkinFlashTheme = 1; // 保留兼容旧 JSON 字段，v0.4 起按卡牌 1/2/3 星自动匹配官方边框流光遮罩

        // 立绘：优先使用 ArtImagePath（本地 PNG），为空或缺失时回退 ArtCardId（原版立绘）
        public int ArtCardId = 0;
        public int ArtSkinId = 0;
        public string ArtImagePath = "";
        public float ArtScale = 1.0f;
        public float ArtOffsetX = 0f;
        public float ArtOffsetY = 0f;

        public string DescLv1 = "6攻";
        public string DescLv2 = "9攻";
        public string DescLv3 = "12攻";
        public string Author = "";
        public string Notes = "";

        public DiyCard Clone(string newId)
        {
            var copy = new DiyCard();
            copy.SchemaVersion = CurrentSchemaVersion;
            copy.Id = string.IsNullOrEmpty(newId) ? Id : newId;
            copy.Name = Name;
            copy.Realm = Realm;
            copy.StarLevel = StarLevel;
            copy.Sect = Sect;
            copy.Career = Career;
            copy.CardType = CardType;
            copy.Subcategory = Subcategory;
            copy.AnimaCost = AnimaCost;
            copy.AnimaCostLv2 = AnimaCostLv2;
            copy.AnimaCostLv3 = AnimaCostLv3;
            copy.HpCost = HpCost;
            copy.HpCostLv2 = HpCostLv2;
            copy.HpCostLv3 = HpCostLv3;
            copy.ActionAgain = ActionAgain;
            copy.AutoColorNumbers = AutoColorNumbers;
            copy.SkinQuality = SkinQuality;
            copy.SkinFlashTheme = SkinFlashTheme;
            copy.ArtCardId = ArtCardId;
            copy.ArtSkinId = ArtSkinId;
            copy.ArtImagePath = ArtImagePath;
            copy.ArtScale = ArtScale;
            copy.ArtOffsetX = ArtOffsetX;
            copy.ArtOffsetY = ArtOffsetY;
            copy.DescLv1 = DescLv1;
            copy.DescLv2 = DescLv2;
            copy.DescLv3 = DescLv3;
            copy.Author = Author;
            copy.Notes = Notes;
            return copy;
        }

        public void ResetArtTransform()
        {
            ArtScale = 1.0f;
            ArtOffsetX = 0f;
            ArtOffsetY = 0f;
        }

        public void Normalize()
        {
            if (SchemaVersion <= 0) SchemaVersion = CurrentSchemaVersion;
            if (string.IsNullOrEmpty(Id)) Id = "diy_card";
            Name = ClampName(Name);
            if (StarLevel < 1) StarLevel = 1;
            if (StarLevel > 3) StarLevel = 3;
            if (AnimaCost < 0) AnimaCost = 0;
            if (AnimaCost > 99) AnimaCost = 99;
            if (AnimaCostLv2 < -1) AnimaCostLv2 = -1;
            if (AnimaCostLv2 > 99) AnimaCostLv2 = 99;
            if (AnimaCostLv3 < -1) AnimaCostLv3 = -1;
            if (AnimaCostLv3 > 99) AnimaCostLv3 = 99;
            if (HpCost < 0) HpCost = 0;
            if (HpCost > 99) HpCost = 99;
            if (HpCostLv2 < -1) HpCostLv2 = -1;
            if (HpCostLv2 > 99) HpCostLv2 = 99;
            if (HpCostLv3 < -1) HpCostLv3 = -1;
            if (HpCostLv3 > 99) HpCostLv3 = 99;
            if (ArtCardId < 0) ArtCardId = 0;
            if (ArtSkinId < 0) ArtSkinId = 0;
            if (SkinFlashTheme < 1) SkinFlashTheme = 1;
            if (SkinFlashTheme > 3) SkinFlashTheme = 3;
            if (ArtImagePath == null) ArtImagePath = "";

            if (float.IsNaN(ArtScale) || float.IsInfinity(ArtScale) || ArtScale <= 0f) ArtScale = 1.0f;
            if (ArtScale < MinArtScale) ArtScale = MinArtScale;
            if (ArtScale > MaxArtScale) ArtScale = MaxArtScale;

            if (float.IsNaN(ArtOffsetX) || float.IsInfinity(ArtOffsetX)) ArtOffsetX = 0f;
            if (ArtOffsetX < -MaxArtOffset) ArtOffsetX = -MaxArtOffset;
            if (ArtOffsetX > MaxArtOffset) ArtOffsetX = MaxArtOffset;

            if (float.IsNaN(ArtOffsetY) || float.IsInfinity(ArtOffsetY)) ArtOffsetY = 0f;
            if (ArtOffsetY < -MaxArtOffset) ArtOffsetY = -MaxArtOffset;
            if (ArtOffsetY > MaxArtOffset) ArtOffsetY = MaxArtOffset;

            if (DescLv1 == null) DescLv1 = "";
            if (DescLv2 == null) DescLv2 = "";
            if (DescLv3 == null) DescLv3 = "";
            if (Author == null) Author = "";
            if (Notes == null) Notes = "";
        }

        public static string ClampName(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return "";
            if (raw.Length <= MaxNameLength) return raw;
            return raw.Substring(0, MaxNameLength);
        }

        /// <summary>卡面竖排显示名：仅截取前 6 个字符，不影响卡库与导出文件名保留完整名称。</summary>
        public string GetDisplayName()
        {
            return ClampDisplayName(Name);
        }

        public static string ClampDisplayName(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return "";
            if (raw.Length <= DisplayNameMaxLength) return raw;
            return raw.Substring(0, DisplayNameMaxLength);
        }

        public static string MakeDerivedName(string baseName, string suffix)
        {
            string b = string.IsNullOrEmpty(baseName) ? "仙牌" : baseName.Trim();
            string s = suffix ?? "";
            if (b.Length + s.Length <= MaxNameLength) return b + s;
            int keep = MaxNameLength - s.Length;
            if (keep <= 0) return ClampName(s);
            return b.Substring(0, keep) + s;
        }

        /// <summary>将 1..3 级转为游戏原生 rarity（0..2）。</summary>
        public int GetNativeRarity()
        {
            int r = StarLevel - 1;
            if (r < 0) return 0;
            if (r > 2) return 2;
            return r;
        }

        public int GetAnimaCostForStar(int star)
        {
            if (star == 2 && AnimaCostLv2 >= 0) return AnimaCostLv2;
            if (star == 3 && AnimaCostLv3 >= 0) return AnimaCostLv3;
            return AnimaCost;
        }

        public void SetAnimaCostForStar(int star, int value)
        {
            int v = value < 0 ? 0 : (value > 99 ? 99 : value);
            if (star == 2) AnimaCostLv2 = v;
            else if (star == 3) AnimaCostLv3 = v;
            else AnimaCost = v;
        }

        public int GetHpCostForStar(int star)
        {
            if (star == 2 && HpCostLv2 >= 0) return HpCostLv2;
            if (star == 3 && HpCostLv3 >= 0) return HpCostLv3;
            return HpCost;
        }

        public void SetHpCostForStar(int star, int value)
        {
            int v = value < 0 ? 0 : (value > 99 ? 99 : value);
            if (star == 2) HpCostLv2 = v;
            else if (star == 3) HpCostLv3 = v;
            else HpCost = v;
        }

        public void SyncCostsFromStar(int sourceStar)
        {
            int a = GetAnimaCostForStar(sourceStar);
            int h = GetHpCostForStar(sourceStar);
            AnimaCost = a;
            AnimaCostLv2 = a;
            AnimaCostLv3 = a;
            HpCost = h;
            HpCostLv2 = h;
            HpCostLv3 = h;
        }

        /// <summary>校验必填与范围，返回 null 表示通过，否则返回中文提示。</summary>
        public string Validate()
        {
            if (string.IsNullOrEmpty(Name) || Name.Trim().Length == 0)
                return "卡名不能为空";
            if (Name.Length > MaxNameLength)
                return "卡名长度不能超过 32 个字符";
            if (StarLevel < 1 || StarLevel > 3)
                return "星级必须在 1 到 3 之间";
            if (AnimaCost < 0 || AnimaCost > 99 || AnimaCostLv2 > 99 || AnimaCostLv3 > 99)
                return "灵气消耗必须在 0 到 99 之间";
            if (HpCost < 0 || HpCost > 99 || HpCostLv2 > 99 || HpCostLv3 > 99)
                return "生命消耗必须在 0 到 99 之间";
            return null;
        }

        public string GetDescriptionForStar(int star)
        {
            if (star == 3 && !string.IsNullOrEmpty(DescLv3)) return DescLv3;
            if (star == 2 && !string.IsNullOrEmpty(DescLv2)) return DescLv2;
            return DescLv1 ?? "";
        }

        public void SetDescriptionForStar(int star, string text)
        {
            string safe = text ?? "";
            if (star == 3) DescLv3 = safe;
            else if (star == 2) DescLv2 = safe;
            else DescLv1 = safe;
        }

        public string FormatMetaLine()
        {
            string realmText = DiyEnumNames.RealmDisplay(Realm);
            string starText = StarLevel.ToString(CultureInfo.InvariantCulture) + "级";
            string originText = FormatOrigin();
            string typeText = CardType == DiyCardType.Normal ? "" : (" · " + DiyEnumNames.CardTypeDisplay(CardType));
            string subText = Subcategory == DiySubcategory.None ? "" : (" · " + DiyEnumNames.SubcategoryDisplay(Subcategory));
            return realmText + " · " + starText + " · " + originText + typeText + subText;
        }

        public string FormatOrigin()
        {
            if (Career != DiyCareer.None) return DiyEnumNames.CareerDisplay(Career);
            if (Sect != DiySect.None) return DiyEnumNames.SectDisplay(Sect);
            return "通用";
        }
    }
}
