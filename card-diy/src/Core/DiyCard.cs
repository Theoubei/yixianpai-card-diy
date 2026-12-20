using System.Globalization;

namespace CardDiy.Core
{
    /// <summary>
    /// 单张 DIY 卡牌数据模型（纯 Core，不依赖 Unity）。
    /// 支持两卡融合（自定义斜切角度/位置、双立绘槽与对调）、梦境卡边框与立绘镜像/自由旋转。
    /// </summary>
    public sealed class DiyCard
    {
        public const int CurrentSchemaVersion = 5;
        public const int MaxNameLength = 32;
        public const int DisplayNameMaxLength = 6;
        public const float MinArtScale = 0.25f;
        public const float MaxArtScale = 4.0f;
        public const float MaxArtOffset = 400f;
        public const float MinArtRotation = -180f;
        public const float MaxArtRotation = 180f;
        public const float DefaultFusionSplitAngle = 20f;
        public const float MinFusionSplitAngle = -90f;
        public const float MaxFusionSplitAngle = 90f;
        public const float MaxFusionSplitOffset = 50f;

        public int SchemaVersion = CurrentSchemaVersion;
        public string Id = "diy_001";
        public string Name = "未命名";
        public DiyCardKind CardKind = DiyCardKind.Normal; // 普通 / 梦境
        public DiyRealm Realm = DiyRealm.LianQi;
        public int StarLevel = 1; // 1..3（游戏 CardConfig.rarity = 0..2）
        public DiySect Sect = DiySect.YunLingJianZong;
        public DiyCareer Career = DiyCareer.None;
        public DiyCardType CardType = DiyCardType.Normal;
        public DiySubcategory Subcategory = DiySubcategory.None;
        public int AnimaCost = 0;
        public int AnimaCostLv2 = -1; // < 0 沿用 1 级
        public int AnimaCostLv3 = -1;
        public int HpCost = 0;
        public int HpCostLv2 = -1;
        public int HpCostLv3 = -1;
        public bool ActionAgain = false;
        public bool AutoColorNumbers = true;
        public DiySkinQuality SkinQuality = DiySkinQuality.Normal;
        public int SkinFlashTheme = 1;

        // 主立绘 / 融合左图 A
        public int ArtCardId = 0;
        public int ArtSkinId = 0;
        public string ArtImagePath = "";
        public float ArtScale = 1.0f;
        public float ArtOffsetX = 0f;
        public float ArtOffsetY = 0f;
        public bool ArtFlipX = false;
        public bool ArtFlipY = false;
        public float ArtRotation = 0f;

        // 两卡融合（原生 MixedCardFaceRoot）与右图 B
        public bool FusionEnabled = false;
        public float FusionSplitAngle = DefaultFusionSplitAngle; // -90..90（默认 20° 对齐原版）
        public float FusionSplitOffset = 0f;                     // -50..50（% 沿法线平移，0 居中）
        public int ArtBCardId = 0;
        public int ArtBSkinId = 0;
        public string ArtBImagePath = "";
        public float ArtBScale = 1.0f;
        public float ArtBOffsetX = 0f;
        public float ArtBOffsetY = 0f;
        public bool ArtBFlipX = false;
        public bool ArtBFlipY = false;
        public float ArtBRotation = 0f;

        public string DescLv1 = "6攻";
        public string DescLv2 = "9攻";
        public string DescLv3 = "12攻";
        public string Author = "";
        public string Notes = "";

        public bool IsDream { get { return CardKind == DiyCardKind.Dream || Subcategory == DiySubcategory.Dream; } }

        public DiyCard Clone(string newId)
        {
            var c = new DiyCard();
            c.SchemaVersion = CurrentSchemaVersion;
            c.Id = string.IsNullOrEmpty(newId) ? Id : newId;
            c.Name = Name; c.CardKind = CardKind; c.Realm = Realm; c.StarLevel = StarLevel;
            c.Sect = Sect; c.Career = Career; c.CardType = CardType; c.Subcategory = Subcategory;
            c.AnimaCost = AnimaCost; c.AnimaCostLv2 = AnimaCostLv2; c.AnimaCostLv3 = AnimaCostLv3;
            c.HpCost = HpCost; c.HpCostLv2 = HpCostLv2; c.HpCostLv3 = HpCostLv3;
            c.ActionAgain = ActionAgain; c.AutoColorNumbers = AutoColorNumbers;
            c.SkinQuality = SkinQuality; c.SkinFlashTheme = SkinFlashTheme;
            c.ArtCardId = ArtCardId; c.ArtSkinId = ArtSkinId; c.ArtImagePath = ArtImagePath;
            c.ArtScale = ArtScale; c.ArtOffsetX = ArtOffsetX; c.ArtOffsetY = ArtOffsetY;
            c.ArtFlipX = ArtFlipX; c.ArtFlipY = ArtFlipY; c.ArtRotation = ArtRotation;
            c.FusionEnabled = FusionEnabled; c.FusionSplitAngle = FusionSplitAngle; c.FusionSplitOffset = FusionSplitOffset;
            c.ArtBCardId = ArtBCardId; c.ArtBSkinId = ArtBSkinId; c.ArtBImagePath = ArtBImagePath;
            c.ArtBScale = ArtBScale; c.ArtBOffsetX = ArtBOffsetX; c.ArtBOffsetY = ArtBOffsetY;
            c.ArtBFlipX = ArtBFlipX; c.ArtBFlipY = ArtBFlipY; c.ArtBRotation = ArtBRotation;
            c.DescLv1 = DescLv1; c.DescLv2 = DescLv2; c.DescLv3 = DescLv3;
            c.Author = Author; c.Notes = Notes;
            return c;
        }

        public void ResetArtTransform()
        {
            ArtScale = 1.0f; ArtOffsetX = 0f; ArtOffsetY = 0f;
            ArtFlipX = false; ArtFlipY = false; ArtRotation = 0f;
        }

        public void ResetArtBTransform()
        {
            ArtBScale = 1.0f; ArtBOffsetX = 0f; ArtBOffsetY = 0f;
            ArtBFlipX = false; ArtBFlipY = false; ArtBRotation = 0f;
        }

        public void ResetFusionSplit()
        {
            FusionSplitAngle = DefaultFusionSplitAngle;
            FusionSplitOffset = 0f;
        }

        /// <summary>一键对调两卡融合的左图 A 与右图 B（含自定义图、原版 ID/皮肤与全部变换参数）。</summary>
        public void SwapFusionArts()
        {
            int ti = ArtCardId; ArtCardId = ArtBCardId; ArtBCardId = ti;
            ti = ArtSkinId; ArtSkinId = ArtBSkinId; ArtBSkinId = ti;
            string ts = ArtImagePath; ArtImagePath = ArtBImagePath; ArtBImagePath = ts;
            float tf = ArtScale; ArtScale = ArtBScale; ArtBScale = tf;
            tf = ArtOffsetX; ArtOffsetX = ArtBOffsetX; ArtBOffsetX = tf;
            tf = ArtOffsetY; ArtOffsetY = ArtBOffsetY; ArtBOffsetY = tf;
            bool tb = ArtFlipX; ArtFlipX = ArtBFlipX; ArtBFlipX = tb;
            tb = ArtFlipY; ArtFlipY = ArtBFlipY; ArtBFlipY = tb;
            tf = ArtRotation; ArtRotation = ArtBRotation; ArtBRotation = tf;
        }

        public static float NormalizeRotation(float deg)
        {
            if (float.IsNaN(deg) || float.IsInfinity(deg)) return 0f;
            while (deg > 180f) deg -= 360f;
            while (deg < -180f) deg += 360f;
            return deg;
        }

        public static float ClampFusionSplitAngle(float deg)
        {
            if (float.IsNaN(deg) || float.IsInfinity(deg)) return DefaultFusionSplitAngle;
            if (deg < MinFusionSplitAngle) return MinFusionSplitAngle;
            if (deg > MaxFusionSplitAngle) return MaxFusionSplitAngle;
            return deg;
        }

        public static float ClampFusionSplitOffset(float pct)
        {
            if (float.IsNaN(pct) || float.IsInfinity(pct)) return 0f;
            if (pct < -MaxFusionSplitOffset) return -MaxFusionSplitOffset;
            if (pct > MaxFusionSplitOffset) return MaxFusionSplitOffset;
            return pct;
        }

        public void Normalize()
        {
            if (SchemaVersion <= 0) SchemaVersion = CurrentSchemaVersion;
            if (string.IsNullOrEmpty(Id)) Id = "diy_card";
            Name = ClampName(Name);

            if (CardKind == DiyCardKind.Dream) Subcategory = DiySubcategory.Dream;
            else if (Subcategory == DiySubcategory.Dream) CardKind = DiyCardKind.Dream;

            StarLevel = ClampInt(StarLevel, 1, 3);
            AnimaCost = ClampInt(AnimaCost, 0, 99);
            AnimaCostLv2 = ClampInt(AnimaCostLv2, -1, 99);
            AnimaCostLv3 = ClampInt(AnimaCostLv3, -1, 99);
            HpCost = ClampInt(HpCost, 0, 99);
            HpCostLv2 = ClampInt(HpCostLv2, -1, 99);
            HpCostLv3 = ClampInt(HpCostLv3, -1, 99);
            if (ArtCardId < 0) ArtCardId = 0;
            if (ArtSkinId < 0) ArtSkinId = 0;
            if (ArtBCardId < 0) ArtBCardId = 0;
            if (ArtBSkinId < 0) ArtBSkinId = 0;
            SkinFlashTheme = ClampInt(SkinFlashTheme, 1, 3);
            if (ArtImagePath == null) ArtImagePath = "";
            if (ArtBImagePath == null) ArtBImagePath = "";

            ArtScale = ClampArtScale(ArtScale);
            ArtOffsetX = ClampArtOffset(ArtOffsetX);
            ArtOffsetY = ClampArtOffset(ArtOffsetY);
            ArtRotation = NormalizeRotation(ArtRotation);

            FusionSplitAngle = ClampFusionSplitAngle(FusionSplitAngle);
            FusionSplitOffset = ClampFusionSplitOffset(FusionSplitOffset);

            ArtBScale = ClampArtScale(ArtBScale);
            ArtBOffsetX = ClampArtOffset(ArtBOffsetX);
            ArtBOffsetY = ClampArtOffset(ArtBOffsetY);
            ArtBRotation = NormalizeRotation(ArtBRotation);

            if (DescLv1 == null) DescLv1 = "";
            if (DescLv2 == null) DescLv2 = "";
            if (DescLv3 == null) DescLv3 = "";
            if (Author == null) Author = "";
            if (Notes == null) Notes = "";
        }

        static int ClampInt(int v, int min, int max)
        {
            return v < min ? min : (v > max ? max : v);
        }

        static float ClampArtScale(float s)
        {
            if (float.IsNaN(s) || float.IsInfinity(s) || s <= 0f) return 1.0f;
            return s < MinArtScale ? MinArtScale : (s > MaxArtScale ? MaxArtScale : s);
        }

        static float ClampArtOffset(float o)
        {
            if (float.IsNaN(o) || float.IsInfinity(o)) return 0f;
            return o < -MaxArtOffset ? -MaxArtOffset : (o > MaxArtOffset ? MaxArtOffset : o);
        }

        public static string ClampName(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return "";
            return raw.Length <= MaxNameLength ? raw : raw.Substring(0, MaxNameLength);
        }

        public string GetDisplayName() { return ClampDisplayName(Name); }

        public static string ClampDisplayName(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return "";
            return raw.Length <= DisplayNameMaxLength ? raw : raw.Substring(0, DisplayNameMaxLength);
        }

        public static string MakeDerivedName(string baseName, string suffix)
        {
            string b = string.IsNullOrEmpty(baseName) ? "仙牌" : baseName.Trim();
            string s = suffix ?? "";
            if (b.Length + s.Length <= MaxNameLength) return b + s;
            int keep = MaxNameLength - s.Length;
            return keep <= 0 ? ClampName(s) : (b.Substring(0, keep) + s);
        }

        public int GetNativeRarity() { return ClampInt(StarLevel - 1, 0, 2); }

        public int GetAnimaCostForStar(int star)
        {
            if (star == 2 && AnimaCostLv2 >= 0) return AnimaCostLv2;
            if (star == 3 && AnimaCostLv3 >= 0) return AnimaCostLv3;
            return AnimaCost;
        }

        public void SetAnimaCostForStar(int star, int value)
        {
            int v = ClampInt(value, 0, 99);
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
            int v = ClampInt(value, 0, 99);
            if (star == 2) HpCostLv2 = v;
            else if (star == 3) HpCostLv3 = v;
            else HpCost = v;
        }

        public void SyncCostsFromStar(int sourceStar)
        {
            int a = GetAnimaCostForStar(sourceStar);
            int h = GetHpCostForStar(sourceStar);
            AnimaCost = AnimaCostLv2 = AnimaCostLv3 = a;
            HpCost = HpCostLv2 = HpCostLv3 = h;
        }

        public string Validate()
        {
            if (string.IsNullOrEmpty(Name) || Name.Trim().Length == 0) return "卡名不能为空";
            if (Name.Length > MaxNameLength) return "卡名长度不能超过 32 个字符";
            if (StarLevel < 1 || StarLevel > 3) return "星级必须在 1 到 3 之间";
            if (AnimaCost < 0 || AnimaCost > 99 || AnimaCostLv2 > 99 || AnimaCostLv3 > 99) return "灵气消耗必须在 0 到 99 之间";
            if (HpCost < 0 || HpCost > 99 || HpCostLv2 > 99 || HpCostLv3 > 99) return "生命消耗必须在 0 到 99 之间";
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
    }
}
