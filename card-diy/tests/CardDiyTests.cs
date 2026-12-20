using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using CardDiy;
using CardDiy.Core;
using Xunit;
using Yx.ModSdk;
using Yx.ModSdk.Testing;
using Yx.Shared;

public class CardDiyTests
{
    const string ModId = "com.cuanbei.carddiy";

    [Fact]
    public void CardName_AllowsLongStorage_AndDisplayClampsToSixCharacters()
    {
        var card = new DiyCard { Name = "万法归灵剑-异画改" };
        Assert.Null(card.Validate()); // 32 字以内均合法，解决中文拼音输入法截断问题
        Assert.Equal("万法归灵剑-", card.GetDisplayName()); // 卡面展示截取前 6 字

        card.Name = new string('剑', 40);
        Assert.NotNull(card.Validate());
        card.Normalize();
        Assert.Equal(32, card.Name.Length);
        Assert.Equal(6, card.GetDisplayName().Length);
        Assert.Null(card.Validate());

        Assert.Equal("万法归灵剑改", DiyCard.MakeDerivedName("万法归灵剑", "改"));
    }

    [Fact]
    public void PerStarCosts_SupportIndependentTiersAndInheritLv1Fallback()
    {
        var card = new DiyCard { AnimaCost = 2, HpCost = 0 };
        // 未单独设置 2/3 级时自动沿用 1 级
        Assert.Equal(2, card.GetAnimaCostForStar(1));
        Assert.Equal(2, card.GetAnimaCostForStar(2));
        Assert.Equal(2, card.GetAnimaCostForStar(3));
        Assert.Equal(0, card.GetHpCostForStar(3));

        // 模拟「升级减蓝耗、加血耗」
        card.SetAnimaCostForStar(2, 1);
        card.SetAnimaCostForStar(3, 0);
        card.SetHpCostForStar(2, 3);
        card.SetHpCostForStar(3, 6);
        Assert.Equal(2, card.GetAnimaCostForStar(1));
        Assert.Equal(1, card.GetAnimaCostForStar(2));
        Assert.Equal(0, card.GetAnimaCostForStar(3));
        Assert.Equal(0, card.GetHpCostForStar(1));
        Assert.Equal(3, card.GetHpCostForStar(2));
        Assert.Equal(6, card.GetHpCostForStar(3));

        card.SyncCostsFromStar(2);
        Assert.Equal(1, card.GetAnimaCostForStar(1));
        Assert.Equal(1, card.GetAnimaCostForStar(3));
        Assert.Equal(3, card.GetHpCostForStar(1));
        Assert.Equal(3, card.GetHpCostForStar(3));
    }

    [Fact]
    public void NativeRarity_MapsStarOneToThree_ToZeroToTwo()
    {
        var c = new DiyCard();
        c.StarLevel = 1; Assert.Equal(0, c.GetNativeRarity());
        c.StarLevel = 2; Assert.Equal(1, c.GetNativeRarity());
        c.StarLevel = 3; Assert.Equal(2, c.GetNativeRarity());
    }

    [Fact]
    public void OfficialRichText_MatchesGameColors_AndSupportsHybridMode()
    {
        // 官方 6 个彩色词条（含耗尽 #B21D81）+ 其余词条仅加粗 + 自动染攻/灵/剑数值（防不再自动染色）
        var autoCard = new DiyCard
        {
            StarLevel = 1,
            AutoColorNumbers = true,
            ActionAgain = false,
            DescLv1 = "5攻，6防，防+8，获得2点灵气与3层剑意\n[消耗][持续][耗尽][击伤][再次行动][成长][卦象]"
        };

        string formatted = DiyRichText.FormatPreview(autoCard);
        Assert.Contains("<color=#9D1022>5</color>攻", formatted);
        Assert.Contains("，6防，防+8，", formatted);
        Assert.DoesNotContain("#9A6212", formatted);
        Assert.Contains("<color=#2C81BF>2</color>点灵气", formatted);
        Assert.Contains("<color=#CF3521>3</color>层剑意", formatted);
        Assert.Contains("<b><color=#B21D81>消耗</color></b>", formatted);
        Assert.Contains("<b><color=#B21D81>持续</color></b>", formatted);
        Assert.Contains("<b><color=#B21D81>耗尽</color></b>", formatted);
        Assert.Contains("<b><color=#9D1022>击伤</color></b>", formatted);
        Assert.Contains("<b><color=#378E89>再次行动</color></b>", formatted);
        Assert.Contains("<b><color=#527E1D>成长</color></b>", formatted);
        Assert.Contains("<b>卦象</b>", formatted);

        // 取消 48 字符硬限：任意长度单行加粗正常生效
        string boldLong = DiyRichText.FormatText("[每次攻击额外触发一次剑意加成并且如果本回合消耗过灵气则额外再触发一次剑意与星力效果]", false);
        Assert.Equal("<b>每次攻击额外触发一次剑意加成并且如果本回合消耗过灵气则额外再触发一次剑意与星力效果</b>", boldLong);

        // 关闭自动染数值后，普通文本中的「多5攻」与「耗尽灵气」保持黑字，仅显式 {攻:5} 着色
        var explicitCard = new DiyCard
        {
            StarLevel = 1,
            AutoColorNumbers = false,
            DescLv1 = "{攻:5}攻\n耗尽灵气，每耗1点多5攻"
        };
        string explicitOut = DiyRichText.FormatPreview(explicitCard);
        Assert.Equal("<color=#9D1022>5</color>攻\n耗尽灵气，每耗1点多5攻", explicitOut);

        // 显式 {防:6} 仍然兼容，手动指定防御金棕色时生效
        Assert.Equal("<color=#9A6212>6</color>防", DiyRichText.FormatText("{防:6}防", true));
    }

    [Fact]
    public void RichText_CustomColors_MultiHit_AndSafeTmpTags()
    {
        // 自定义颜色加粗词条 [#HEX:词条] 与覆盖官方词条默认色
        Assert.Equal(
            "<b><color=#CF3521>剑意</color></b>与<b><color=#6A3AB2>星陨</color></b>与<b><color=#1E7B24>击伤</color></b>",
            DiyRichText.FormatText("[#CF3521:剑意]与[#6a3ab2:星陨]与[#1E7B24：击伤]", true));

        // 防止误吞普通冒号词条（非 #HEX 前缀不剥离前缀）
        Assert.Equal("<b>击伤：使对手失去2点生命</b>", DiyRichText.FormatText("[击伤：使对手失去2点生命]", true));
        Assert.Equal("<b>连击：每回合限1次</b>", DiyRichText.FormatText("[连击：每回合限1次]", true));

        // 自定义花括号 {#HEX:任意文本}、短色码 #RGB 与扩展预设色名（不限 20 字符）
        Assert.Equal(
            "<color=#FF00AA>任意自定义长文本说明不会再被20字符硬上限截断</color>",
            DiyRichText.FormatText("{#f0a:任意自定义长文本说明不会再被20字符硬上限截断}", true));
        Assert.Equal(
            "<color=#B21D81>耗尽</color>与<color=#1E7B24><b>青莲</b>剑诀</color>",
            DiyRichText.FormatText("{紫:耗尽}与{#1E7B24:[青莲]剑诀}", true));
        Assert.Equal(
            "<b><color=#9D1022>5</color>攻</b>",
            DiyRichText.FormatText("[{攻:5}攻]", false));
        Assert.Equal(
            "<color=#2B221B>5</color>攻",
            DiyRichText.FormatText("{黑:5}攻", true));

        // 多段攻击仅染攻击值不染段数，随机区间双染，不误染「攻2次」计数
        Assert.Equal("<color=#9D1022>5</color>×2攻", DiyRichText.FormatText("5×2攻", true));
        Assert.Equal("<color=#9D1022>4</color>~<color=#9D1022>8</color>攻", DiyRichText.FormatText("4~8攻", true));
        Assert.Equal("连续攻2次，攻+<color=#9D1022>3</color>", DiyRichText.FormatText("连续攻2次，攻+3", true));

        // 原生安全 TMP 标签支持（含游戏翻译表 <#B21D81>[耗尽]</color>）、显式色块内不被自动染色覆盖、未闭合自动补齐、非法标签安全转义
        Assert.Equal("<color=#B21D81><b>耗尽</b></color>", DiyRichText.FormatText("<#B21D81>[耗尽]</color>", true));
        Assert.Equal("<color=#6A3AB2>5攻自定义色</color>", DiyRichText.FormatText("<color=#6A3AB2>5攻自定义色", true));
        Assert.Equal("生命＜50%时＜size=999＞无效＜/size＞", DiyRichText.FormatText("生命<50%时<size=999>无效</size>", true));

        // 跨行未闭合方括号/花括号不会吞并下一行
        Assert.Equal("未闭合[词条\n下一行<b><color=#B21D81>耗尽</color></b>", DiyRichText.FormatText("未闭合[词条\n下一行[耗尽]", true));

        // 导入原版「耗尽」描述规整为 [耗尽]
        Assert.Equal("造成5攻\n[耗尽]", DiyRichText.NormalizeImportedOfficialDesc("造成5攻\n<#B21D81>耗尽</color>"));
    }

    [Fact]
    public void SingleCard_JsonV2RoundTrip_PreservesCropAndArtFields()
    {
        var card = new DiyCard
        {
            Id = "diy_custom_42",
            Name = "万法归灵剑",
            Realm = DiyRealm.HuaShen,
            StarLevel = 3,
            Sect = DiySect.YunLingJianZong,
            Career = DiyCareer.None,
            CardType = DiyCardType.Consume,
            Subcategory = DiySubcategory.MiShu,
            AnimaCost = 2,
            AnimaCostLv2 = 1,
            AnimaCostLv3 = 0,
            HpCost = 1,
            HpCostLv2 = 3,
            HpCostLv3 = 5,
            ActionAgain = true,
            AutoColorNumbers = false,
            SkinQuality = DiySkinQuality.YiHua,
            SkinFlashTheme = 2,
            ArtCardId = 1000088,
            ArtSkinId = 2,
            ArtImagePath = "sword_custom.png",
            ArtScale = 1.45f,
            ArtOffsetX = -18.5f,
            ArtOffsetY = 24f,
            DescLv1 = "{攻:5}攻\n耗尽灵气，每耗1点多5攻",
            DescLv2 = "{攻:5}攻\n耗尽灵气，每耗1点多6攻",
            DescLv3 = "{攻:5}攻\n耗尽灵气，每耗1点多7攻",
            Author = "测试道友",
            Notes = "化神爆发"
        };

        string json = DiyCardJson.SerializeCard(card, true);
        DiyJsonImportResult res = DiyCardJson.Deserialize(json);

        Assert.True(res.Ok, res.Error);
        Assert.Single(res.Cards);
        DiyCard back = res.Cards[0];
        Assert.Equal(5, back.SchemaVersion);
        Assert.Equal("万法归灵剑", back.Name);
        Assert.False(back.AutoColorNumbers);
        Assert.Equal(DiySkinQuality.YiHua, back.SkinQuality);
        Assert.Equal(2, back.GetAnimaCostForStar(1));
        Assert.Equal(1, back.GetAnimaCostForStar(2));
        Assert.Equal(0, back.GetAnimaCostForStar(3));
        Assert.Equal(1, back.GetHpCostForStar(1));
        Assert.Equal(3, back.GetHpCostForStar(2));
        Assert.Equal(5, back.GetHpCostForStar(3));
        Assert.Equal("sword_custom.png", back.ArtImagePath);
        Assert.Equal(1.45f, back.ArtScale, 2);
        Assert.Equal(-18.5f, back.ArtOffsetX, 1);
        Assert.Equal(24f, back.ArtOffsetY, 1);
        Assert.Equal(card.DescLv3, back.DescLv3);
    }

    [Fact]
    public void JsonV1_BackwardCompatibility_DefaultsV2FieldsSafely()
    {
        string v1Json = @"{
          ""schemaVersion"": 1,
          ""cards"": [
            { ""name"": ""超长卡名会被安全截断"", ""realm"": ""元婴"", ""career"": ""炼丹师"", ""starLevel"": 2, ""animaCost"": 1, ""desc"": ""9攻，施加2层内伤"" }
          ]
        }";

        DiyJsonImportResult res = DiyCardJson.Deserialize(v1Json);
        Assert.True(res.Ok, res.Error);
        Assert.Single(res.Cards);
        DiyCard c = res.Cards[0];
        Assert.Equal("超长卡名会被安全截断", c.Name);
        Assert.Equal(6, c.GetDisplayName().Length);
        Assert.Equal(1, c.GetAnimaCostForStar(1));
        Assert.Equal(1, c.GetAnimaCostForStar(2));
        Assert.Equal(1, c.GetAnimaCostForStar(3));
        Assert.Equal(DiyRealm.YuanYing, c.Realm);
        Assert.Equal(DiyCareer.LianDanShi, c.Career);
        Assert.True(c.AutoColorNumbers);
        Assert.Equal(DiySkinQuality.Normal, c.SkinQuality);
        Assert.Equal(1, c.SkinFlashTheme);
        Assert.Equal("", c.ArtImagePath);
        Assert.Equal(1.0f, c.ArtScale, 2);
        Assert.Equal(0f, c.ArtOffsetX, 2);
        Assert.Equal(0f, c.ArtOffsetY, 2);
    }

    [Fact]
    public void MalformedJson_ReturnsErrorWithoutThrowing()
    {
        Assert.False(DiyCardJson.Deserialize("").Ok);
        Assert.False(DiyCardJson.Deserialize("{ \"name\": ").Ok);
        Assert.False(DiyCardJson.Deserialize("{ \"cards\": [] }").Ok);
        Assert.False(DiyCardJson.Deserialize("12345").Ok);
    }

    [Fact]
    public void PngDecoder_DecodesValidRgbaPng_AndDownsamplesLargeImages()
    {
        // 构造一张 4x2 的真实 RGBA PNG（含 Sub 滤镜与透明像素）
        byte[] pixels = new byte[4 * 2 * 4];
        // (0,0) 红不透明，(1,0) 绿半透明，(2,0) 蓝不透明，(3,0) 白全透
        SetPx(pixels, 4, 0, 0, 255, 0, 0, 255);
        SetPx(pixels, 4, 1, 0, 0, 255, 0, 128);
        SetPx(pixels, 4, 2, 0, 0, 0, 255, 255);
        SetPx(pixels, 4, 3, 0, 255, 255, 255, 0);
        // 第二行全青色
        for (int x = 0; x < 4; x++) SetPx(pixels, 4, x, 1, 20, 180, 210, 255);

        byte[] pngBytes = BuildMinimalRgbaPng(4, 2, pixels);

        PngDecodedImage img;
        string err;
        Assert.True(PngDecoder.Decode(pngBytes, 1024, out img, out err), err);
        Assert.Equal(4, img.Width);
        Assert.Equal(2, img.Height);
        Assert.Equal(255, img.Rgba[0]);
        Assert.Equal(0, img.Rgba[1]);
        Assert.Equal(255, img.Rgba[3]);
        Assert.Equal(128, img.Rgba[7]);
        Assert.Equal(0, img.Rgba[15]);

        // 测试降采样到 2x1
        PngDecodedImage small;
        Assert.True(PngDecoder.Decode(pngBytes, 2, out small, out err), err);
        Assert.Equal(2, small.Width);
        Assert.Equal(1, small.Height);

        // 非 PNG 字节返回清晰错误
        PngDecodedImage bad;
        Assert.False(PngDecoder.Decode(new byte[] { 1, 2, 3, 4 }, 1024, out bad, out err));
        Assert.False(string.IsNullOrEmpty(err));
    }

    [Fact]
    public void ManagedInflate_DecodesLargeDynamicHuffmanPng()
    {
        // 生成一张 64x64 丰富色彩渐变的真实 RGBA PNG，触发动态 Huffman DEFLATE 压缩块
        int w = 64, h = 64;
        byte[] pixels = new byte[w * h * 4];
        for (int y = 0; y < h; y++)
        {
            for (int x = 0; x < w; x++)
            {
                byte r = (byte)((x * 4 + y * 3) & 255);
                byte g = (byte)((y * 5 + x) & 255);
                byte b = (byte)(((x ^ y) * 7) & 255);
                byte a = (byte)(x == 0 ? 0 : 255);
                SetPx(pixels, w, x, y, r, g, b, a);
            }
        }
        byte[] pngBytes = BuildMinimalRgbaPng(w, h, pixels);

        PngDecodedImage decoded;
        string err;
        Assert.True(PngDecoder.Decode(pngBytes, 1024, out decoded, out err), err);
        Assert.Equal(w, decoded.Width);
        Assert.Equal(h, decoded.Height);
        // 校验逐像素完全无损还原
        for (int i = 0; i < pixels.Length; i++)
        {
            Assert.Equal(pixels[i], decoded.Rgba[i]);
        }
    }

    [Fact]
    public void ModLifecycle_LoadsPersistsAndRestoresViaTestHost()
    {
        string savedPayload;
        using (TestHost host = TestHost.Start(gameVersion: "1.0.0"))
        {
            CardDiyMod mod = host.Load<CardDiyMod>(ModId, "0.2.0");
            Assert.NotNull(mod);
            Assert.Equal(ModStates.Running, host.Find(ModId).State);
            Assert.Equal(2, mod.Library.Count);

            Assert.Equal(1, host.PressHotkey("F9"));
            Assert.Equal(1, mod.ToggleCount);

            DiyCard custom = mod.Library.CreateNew("测试作者");
            custom.Name = "太虚剑气";
            custom.Realm = DiyRealm.FanXu;
            custom.ArtImagePath = "taixu.png";
            custom.ArtScale = 1.3f;
            mod.SaveLibraryNow();

            var dataEvent = host.Events("dataChanged").Last();
            Assert.Equal(CardDiyMod.LibraryDataKey, dataEvent["key"]);
            savedPayload = (string)dataEvent["value"];
            Assert.Contains("太虚剑气", savedPayload);
            Assert.Contains("taixu.png", savedPayload);

            Assert.True(host.SoftDisable(ModId));
            Assert.Equal(0, host.PressHotkey("F9"));
            Assert.DoesNotContain(host.Logs(ModId), l => l.Lvl == "error");
        }

        using (TestHost host2 = TestHost.Start(gameVersion: "1.0.0"))
        {
            var initialData = new Dictionary<string, object>
            {
                [CardDiyMod.LibraryDataKey] = savedPayload
            };
            CardDiyMod reloaded = host2.Load<CardDiyMod>(ModId, "0.2.0", data: initialData);
            Assert.NotNull(reloaded);
            Assert.Equal(3, reloaded.Library.Count);
            Assert.Equal("太虚剑气", reloaded.Library.GetAt(2).Name);
            Assert.Equal("taixu.png", reloaded.Library.GetAt(2).ArtImagePath);
            Assert.Equal(1.3f, reloaded.Library.GetAt(2).ArtScale, 2);
        }
    }

    [Fact]
    public void ManagedPathGuard_AllowsOnlyPngInsideImagesDirectory()
    {
        string imagesDir = Path.Combine(Path.GetTempPath(), "CardDiyTest_Images");
        string fullPath, norm, err;

        Assert.True(ManagedPathGuard.TryResolveManagedPngPath(imagesDir, "sword_art.png", out fullPath, out norm, out err));
        Assert.Equal("sword_art.png", norm);
        Assert.StartsWith(Path.GetFullPath(imagesDir), fullPath, StringComparison.OrdinalIgnoreCase);

        // 拒绝绝对路径、上级跳转、子目录与非 .png 扩展名
        Assert.False(ManagedPathGuard.TryResolveManagedPngPath(imagesDir, @"C:\Windows\win.ini", out fullPath, out norm, out err));
        Assert.False(ManagedPathGuard.TryResolveManagedPngPath(imagesDir, "C:/Users/secret.png", out fullPath, out norm, out err));
        Assert.False(ManagedPathGuard.TryResolveManagedPngPath(imagesDir, @"\\server\share\a.png", out fullPath, out norm, out err));
        Assert.False(ManagedPathGuard.TryResolveManagedPngPath(imagesDir, "../secret.png", out fullPath, out norm, out err));
        Assert.False(ManagedPathGuard.TryResolveManagedPngPath(imagesDir, @"..\secret.png", out fullPath, out norm, out err));
        Assert.False(ManagedPathGuard.TryResolveManagedPngPath(imagesDir, "sub/a.png", out fullPath, out norm, out err));
        Assert.False(ManagedPathGuard.TryResolveManagedPngPath(imagesDir, "notes.txt", out fullPath, out norm, out err));
        Assert.False(ManagedPathGuard.TryResolveManagedPngPath(imagesDir, ".png", out fullPath, out norm, out err));
        Assert.False(ManagedPathGuard.TryResolveManagedPngPath(imagesDir, "C：＼a.png", out fullPath, out norm, out err));
    }

    [Fact]
    public void ManagedPathGuard_ValidatesHostOriginTokenAndGifHeader()
    {
        Assert.True(ManagedPathGuard.IsValidLoopbackHost("127.0.0.1:28491", 28491));
        Assert.False(ManagedPathGuard.IsValidLoopbackHost("evil.com:28491", 28491));
        Assert.False(ManagedPathGuard.IsValidLoopbackHost("localhost:28491", 28491));
        Assert.False(ManagedPathGuard.IsValidLoopbackHost("127.0.0.1:28492", 28491));
        Assert.False(ManagedPathGuard.IsValidLoopbackHost("", 28491));

        Assert.True(ManagedPathGuard.IsAllowedSameOrigin("", 28491));
        Assert.True(ManagedPathGuard.IsAllowedSameOrigin("http://127.0.0.1:28491", 28491));
        Assert.False(ManagedPathGuard.IsAllowedSameOrigin("https://evil.example", 28491));
        Assert.False(ManagedPathGuard.IsAllowedSameOrigin("http://127.0.0.1:28492", 28491));
        Assert.False(ManagedPathGuard.IsAllowedSameOrigin("null", 28491));

        string tok1 = ManagedPathGuard.GenerateSessionTokenHex();
        string tok2 = ManagedPathGuard.GenerateSessionTokenHex();
        Assert.True(tok1.Length >= 32);
        Assert.NotEqual(tok1, tok2);
        Assert.True(ManagedPathGuard.FixedTimeEquals(tok1, tok1));
        Assert.False(ManagedPathGuard.FixedTimeEquals(tok1, tok2));
        Assert.False(ManagedPathGuard.FixedTimeEquals(tok1, ""));

        Assert.True(ManagedPathGuard.IsValidGifHeader(new byte[] { (byte)'G', (byte)'I', (byte)'F', (byte)'8', (byte)'9', (byte)'a', 0 }));
        Assert.False(ManagedPathGuard.IsValidGifHeader(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }));
    }

    [Fact]
    public void Fusion_Swap_SplitGeometry_Mirror_AndRotation_RoundTripInJsonV5()
    {
        var card = new DiyCard
        {
            Id = "diy_fusion_1",
            Name = "云剑八卦融",
            CardKind = DiyCardKind.Normal,
            Realm = DiyRealm.YuanYing,
            FusionEnabled = true,
            FusionSplitAngle = -35f,
            FusionSplitOffset = 18.5f,
            ArtCardId = 1000001,
            ArtSkinId = 101,
            ArtImagePath = "left_a.png",
            ArtScale = 1.25f,
            ArtOffsetX = -15f,
            ArtOffsetY = 10f,
            ArtFlipX = true,
            ArtFlipY = false,
            ArtRotation = 45f,
            ArtBCardId = 1000011,
            ArtBSkinId = 202,
            ArtBImagePath = "right_b.png",
            ArtBScale = 1.6f,
            ArtBOffsetX = 22f,
            ArtBOffsetY = -12f,
            ArtBFlipX = false,
            ArtBFlipY = true,
            ArtBRotation = -90f
        };

        string json = DiyCardJson.SerializeCard(card, true);
        DiyJsonImportResult res = DiyCardJson.Deserialize(json);
        Assert.True(res.Ok, res.Error);
        DiyCard back = res.Cards[0];

        Assert.Equal(5, back.SchemaVersion);
        Assert.True(back.FusionEnabled);
        Assert.Equal(-35f, back.FusionSplitAngle, 1);
        Assert.Equal(18.5f, back.FusionSplitOffset, 1);
        Assert.Equal(1000001, back.ArtCardId);
        Assert.Equal(101, back.ArtSkinId);
        Assert.Equal("left_a.png", back.ArtImagePath);
        Assert.True(back.ArtFlipX);
        Assert.False(back.ArtFlipY);
        Assert.Equal(45f, back.ArtRotation, 1);

        Assert.Equal(1000011, back.ArtBCardId);
        Assert.Equal(202, back.ArtBSkinId);
        Assert.Equal("right_b.png", back.ArtBImagePath);
        Assert.Equal(1.6f, back.ArtBScale, 2);
        Assert.Equal(22f, back.ArtBOffsetX, 1);
        Assert.Equal(-12f, back.ArtBOffsetY, 1);
        Assert.False(back.ArtBFlipX);
        Assert.True(back.ArtBFlipY);
        Assert.Equal(-90f, back.ArtBRotation, 1);

        back.SwapFusionArts();
        Assert.Equal(-35f, back.FusionSplitAngle, 1);
        Assert.Equal(18.5f, back.FusionSplitOffset, 1);
        Assert.Equal(1000011, back.ArtCardId);
        Assert.Equal(202, back.ArtSkinId);
        Assert.Equal("right_b.png", back.ArtImagePath);
        Assert.Equal(1.6f, back.ArtScale, 2);
        Assert.False(back.ArtFlipX);
        Assert.True(back.ArtFlipY);
        Assert.Equal(-90f, back.ArtRotation, 1);

        Assert.Equal(1000001, back.ArtBCardId);
        Assert.Equal(101, back.ArtBSkinId);
        Assert.Equal("left_a.png", back.ArtBImagePath);
        Assert.Equal(1.25f, back.ArtBScale, 2);
        Assert.True(back.ArtBFlipX);
        Assert.False(back.ArtBFlipY);
        Assert.Equal(45f, back.ArtBRotation, 1);

        Assert.Equal(90f, DiyCard.ClampFusionSplitAngle(140f), 1);
        Assert.Equal(-90f, DiyCard.ClampFusionSplitAngle(-120f), 1);
        Assert.Equal(20f, DiyCard.ClampFusionSplitAngle(float.NaN), 1);
        Assert.Equal(50f, DiyCard.ClampFusionSplitOffset(80f), 1);
        Assert.Equal(-50f, DiyCard.ClampFusionSplitOffset(-80f), 1);
        Assert.Equal(-90f, DiyCard.NormalizeRotation(270f), 1);
        Assert.Equal(90f, DiyCard.NormalizeRotation(-270f), 1);
        Assert.Equal(0f, DiyCard.NormalizeRotation(float.NaN), 1);

        back.ResetFusionSplit();
        Assert.Equal(20f, back.FusionSplitAngle, 1);
        Assert.Equal(0f, back.FusionSplitOffset, 1);
    }

    [Fact]
    public void DreamMode_UpgradesLegacyJson_AndFallbacksRemovedSigilKindSafely()
    {
        string legacyDreamJson = @"{
          ""schemaVersion"": 4,
          ""name"": ""梦中云剑"",
          ""realm"": ""JinDan"",
          ""subcategory"": ""Dream"",
          ""artCardId"": 1000001,
          ""descLv1"": ""6攻""
        }";
        DiyJsonImportResult dreamRes = DiyCardJson.Deserialize(legacyDreamJson);
        Assert.True(dreamRes.Ok, dreamRes.Error);
        DiyCard dream = dreamRes.Cards[0];
        Assert.Equal(DiyCardKind.Dream, dream.CardKind);
        Assert.True(dream.IsDream);
        Assert.Equal(DiySubcategory.Dream, dream.Subcategory);
        Assert.True(dream.ArtFlipX);
        Assert.Equal(20f, dream.FusionSplitAngle, 1);
        Assert.Equal(0f, dream.FusionSplitOffset, 1);

        string unflippedDreamJson = @"{
          ""schemaVersion"": 5,
          ""name"": ""正向梦剑"",
          ""cardKind"": ""Dream"",
          ""artFlipX"": false,
          ""descLv1"": ""6攻""
        }";
        DiyJsonImportResult unflipped = DiyCardJson.Deserialize(unflippedDreamJson);
        Assert.True(unflipped.Ok, unflipped.Error);
        Assert.True(unflipped.Cards[0].IsDream);
        Assert.False(unflipped.Cards[0].ArtFlipX);

        // 旧版含已移除 Sigil 类型的 JSON 应平滑降级为 Normal 不报错
        string legacySigilJson = @"{
          ""schemaVersion"": 5,
          ""name"": ""旧刻印"",
          ""cardKind"": ""Sigil"",
          ""realm"": ""HuaShen"",
          ""descLv1"": ""6攻""
        }";
        DiyJsonImportResult sigilRes = DiyCardJson.Deserialize(legacySigilJson);
        Assert.True(sigilRes.Ok, sigilRes.Error);
        Assert.Equal(DiyCardKind.Normal, sigilRes.Cards[0].CardKind);
        Assert.False(sigilRes.Cards[0].IsDream);
    }

    [Fact]
    public void ManagedInflate_DecompressesRawDeflateUtf8Payload()
    {
        var sb = new System.Text.StringBuilder();
        for (int i = 0; i < 600; i++)
            sb.Append("<div class=\"card\">弈仙牌自定义融合斜切 #").Append(i).Append("</div>\n");
        byte[] orig = System.Text.Encoding.UTF8.GetBytes(sb.ToString());
        byte[] rawDeflate;
        using (var ms = new MemoryStream())
        {
            using (var ds = new DeflateStream(ms, CompressionLevel.Optimal, true))
                ds.Write(orig, 0, orig.Length);
            rawDeflate = ms.ToArray();
        }
        byte[] restored;
        string err;
        Assert.True(ManagedInflate.DecompressRaw(rawDeflate, 0, rawDeflate.Length, out restored, out err), err);
        Assert.Equal(orig, restored);
    }

    static void SetPx(byte[] buf, int w, int x, int y, byte r, byte g, byte b, byte a)
    {
        int i = (y * w + x) * 4;
        buf[i] = r; buf[i + 1] = g; buf[i + 2] = b; buf[i + 3] = a;
    }

    static byte[] BuildMinimalRgbaPng(int w, int h, byte[] rgba)
    {
        using (var ms = new MemoryStream())
        {
            ms.Write(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }, 0, 8);

            // IHDR
            var ihdr = new byte[13];
            WriteBE(ihdr, 0, w);
            WriteBE(ihdr, 4, h);
            ihdr[8] = 8; // bit depth
            ihdr[9] = 6; // RGBA
            WriteChunk(ms, "IHDR", ihdr);

            // Raw scanlines (row 0 filter=0 None, row 1 filter=1 Sub)
            byte[] raw = new byte[h * (1 + w * 4)];
            for (int y = 0; y < h; y++)
            {
                int ro = y * (1 + w * 4);
                byte filter = (byte)(y % 2);
                raw[ro] = filter;
                for (int x = 0; x < w * 4; x++)
                {
                    byte cur = rgba[y * w * 4 + x];
                    if (filter == 1 && x >= 4)
                        raw[ro + 1 + x] = (byte)((cur - rgba[y * w * 4 + x - 4]) & 0xFF);
                    else
                        raw[ro + 1 + x] = cur;
                }
            }

            // Zlib wrap around DeflateStream
            byte[] zlib;
            using (var zms = new MemoryStream())
            {
                zms.WriteByte(0x78);
                zms.WriteByte(0x01);
                using (var ds = new DeflateStream(zms, CompressionMode.Compress, true))
                    ds.Write(raw, 0, raw.Length);
                // Adler32 footer (4 bytes)
                zms.Write(new byte[4], 0, 4);
                zlib = zms.ToArray();
            }

            WriteChunk(ms, "IDAT", zlib);
            WriteChunk(ms, "IEND", new byte[0]);
            return ms.ToArray();
        }
    }

    static void WriteChunk(Stream s, string type, byte[] data)
    {
        byte[] len = new byte[4];
        WriteBE(len, 0, data.Length);
        s.Write(len, 0, 4);
        for (int i = 0; i < 4; i++) s.WriteByte((byte)type[i]);
        if (data.Length > 0) s.Write(data, 0, data.Length);
        s.Write(new byte[4], 0, 4); // CRC placeholder
    }

    static void WriteBE(byte[] buf, int offset, int value)
    {
        buf[offset] = (byte)((value >> 24) & 0xFF);
        buf[offset + 1] = (byte)((value >> 16) & 0xFF);
        buf[offset + 2] = (byte)((value >> 8) & 0xFF);
        buf[offset + 3] = (byte)(value & 0xFF);
    }
}
