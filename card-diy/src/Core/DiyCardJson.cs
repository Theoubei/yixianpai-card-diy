using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace CardDiy.Core
{
    public sealed class DiyJsonImportResult
    {
        public bool Ok;
        public string Error;
        public readonly List<DiyCard> Cards = new List<DiyCard>();

        public static DiyJsonImportResult Fail(string error)
        {
            var r = new DiyJsonImportResult();
            r.Ok = false;
            r.Error = error;
            return r;
        }
    }

    /// <summary>
    /// 零外部依赖、100% 符合 ILRuntime 约束的 JSON 编解码器。
    /// 支持 schemaVersion 1 与 2（向后兼容 v0.1 JSON），支持单卡与多卡卡包。
    /// </summary>
    public static class DiyCardJson
    {
        public static string SerializeCard(DiyCard card, bool pretty)
        {
            if (card == null) return "{}";
            card.Normalize();
            var sb = new StringBuilder(512);
            WriteCard(sb, card, pretty, 0);
            return sb.ToString();
        }

        public static string SerializePack(IList<DiyCard> cards, bool pretty)
        {
            var sb = new StringBuilder(640);
            sb.Append("{");
            if (pretty) sb.Append("\n  ");
            sb.Append("\"schemaVersion\":");
            if (pretty) sb.Append(" ");
            sb.Append(DiyCard.CurrentSchemaVersion.ToString(CultureInfo.InvariantCulture));
            sb.Append(",");
            if (pretty) sb.Append("\n  ");
            sb.Append("\"cards\":");
            if (pretty) sb.Append(" ");
            sb.Append("[");
            if (cards != null && cards.Count > 0)
            {
                for (int i = 0; i < cards.Count; i++)
                {
                    if (i > 0) sb.Append(",");
                    if (pretty) sb.Append("\n    ");
                    WriteCard(sb, cards[i], pretty, pretty ? 4 : 0);
                }
                if (pretty) sb.Append("\n  ");
            }
            sb.Append("]");
            if (pretty) sb.Append("\n");
            sb.Append("}");
            return sb.ToString();
        }

        public static bool TryParseJsonObject(string json, out Dictionary<string, object> obj, out string error)
        {
            obj = null;
            error = null;
            if (string.IsNullOrEmpty(json) || json.Trim().Length == 0)
            {
                error = "JSON 内容为空";
                return false;
            }
            var parser = new MiniJsonParser(json);
            object root;
            if (!parser.Parse(out root, out error)) return false;
            obj = root as Dictionary<string, object>;
            if (obj == null)
            {
                error = "JSON 根节点必须是对象";
                return false;
            }
            return true;
        }

        public static string EscapeString(string s)
        {
            var sb = new StringBuilder(s != null ? s.Length + 8 : 2);
            WriteJsonString(sb, s);
            return sb.ToString();
        }

        public static DiyCard ReadCardFromObject(Dictionary<string, object> obj)
        {
            return ReadCard(obj);
        }

        public static DiyJsonImportResult Deserialize(string json)
        {
            if (string.IsNullOrEmpty(json) || json.Trim().Length == 0)
                return DiyJsonImportResult.Fail("JSON 内容为空");

            var parser = new MiniJsonParser(json);
            object root;
            string parseErr;
            if (!parser.Parse(out root, out parseErr))
                return DiyJsonImportResult.Fail("JSON 语法错误：" + parseErr);

            var result = new DiyJsonImportResult();

            var rootObj = root as Dictionary<string, object>;
            if (rootObj != null)
            {
                object cardsVal;
                if (rootObj.TryGetValue("cards", out cardsVal))
                {
                    var arr = cardsVal as List<object>;
                    if (arr == null)
                        return DiyJsonImportResult.Fail("字段 cards 必须是数组");
                    for (int i = 0; i < arr.Count; i++)
                    {
                        var itemObj = arr[i] as Dictionary<string, object>;
                        if (itemObj == null)
                            return DiyJsonImportResult.Fail("cards 第 " + (i + 1).ToString(CultureInfo.InvariantCulture) + " 项不是对象");
                        result.Cards.Add(ReadCard(itemObj));
                    }
                    if (result.Cards.Count == 0)
                        return DiyJsonImportResult.Fail("cards 数组为空");
                    result.Ok = true;
                    return result;
                }

                result.Cards.Add(ReadCard(rootObj));
                result.Ok = true;
                return result;
            }

            var rootArr = root as List<object>;
            if (rootArr != null)
            {
                for (int i = 0; i < rootArr.Count; i++)
                {
                    var itemObj = rootArr[i] as Dictionary<string, object>;
                    if (itemObj == null)
                        return DiyJsonImportResult.Fail("数组第 " + (i + 1).ToString(CultureInfo.InvariantCulture) + " 项不是对象");
                    result.Cards.Add(ReadCard(itemObj));
                }
                if (result.Cards.Count == 0)
                    return DiyJsonImportResult.Fail("卡牌数组为空");
                result.Ok = true;
                return result;
            }

            return DiyJsonImportResult.Fail("JSON 根节点必须是对象或数组");
        }

        static void WriteCard(StringBuilder sb, DiyCard c, bool pretty, int indent)
        {
            c.Normalize();
            sb.Append("{");
            int inner = indent + 2;
            bool first = true;
            WriteIntField(sb, "schemaVersion", DiyCard.CurrentSchemaVersion, pretty, inner, ref first);
            WriteStringField(sb, "id", c.Id, pretty, inner, ref first);
            WriteStringField(sb, "name", c.Name, pretty, inner, ref first);
            WriteStringField(sb, "cardKind", DiyEnumNames.CardKindKey(c.CardKind), pretty, inner, ref first);
            WriteStringField(sb, "realm", DiyEnumNames.RealmKey(c.Realm), pretty, inner, ref first);
            WriteIntField(sb, "starLevel", c.StarLevel, pretty, inner, ref first);
            WriteStringField(sb, "sect", DiyEnumNames.SectKey(c.Sect), pretty, inner, ref first);
            WriteStringField(sb, "career", DiyEnumNames.CareerKey(c.Career), pretty, inner, ref first);
            WriteStringField(sb, "cardType", DiyEnumNames.CardTypeKey(c.CardType), pretty, inner, ref first);
            WriteStringField(sb, "subcategory", DiyEnumNames.SubcategoryKey(c.Subcategory), pretty, inner, ref first);
            WriteIntField(sb, "animaCost", c.AnimaCost, pretty, inner, ref first);
            WriteIntField(sb, "animaCostLv2", c.AnimaCostLv2, pretty, inner, ref first);
            WriteIntField(sb, "animaCostLv3", c.AnimaCostLv3, pretty, inner, ref first);
            WriteIntField(sb, "hpCost", c.HpCost, pretty, inner, ref first);
            WriteIntField(sb, "hpCostLv2", c.HpCostLv2, pretty, inner, ref first);
            WriteIntField(sb, "hpCostLv3", c.HpCostLv3, pretty, inner, ref first);
            WriteBoolField(sb, "actionAgain", c.ActionAgain, pretty, inner, ref first);
            WriteBoolField(sb, "autoColorNumbers", c.AutoColorNumbers, pretty, inner, ref first);
            WriteStringField(sb, "skinQuality", DiyEnumNames.SkinQualityKey(c.SkinQuality), pretty, inner, ref first);
            WriteIntField(sb, "skinFlashTheme", c.SkinFlashTheme, pretty, inner, ref first);
            WriteIntField(sb, "artCardId", c.ArtCardId, pretty, inner, ref first);
            WriteIntField(sb, "artSkinId", c.ArtSkinId, pretty, inner, ref first);
            WriteStringField(sb, "artImagePath", c.ArtImagePath, pretty, inner, ref first);
            WriteFloatField(sb, "artScale", c.ArtScale, pretty, inner, ref first);
            WriteFloatField(sb, "artOffsetX", c.ArtOffsetX, pretty, inner, ref first);
            WriteFloatField(sb, "artOffsetY", c.ArtOffsetY, pretty, inner, ref first);
            WriteBoolField(sb, "artFlipX", c.ArtFlipX, pretty, inner, ref first);
            WriteBoolField(sb, "artFlipY", c.ArtFlipY, pretty, inner, ref first);
            WriteFloatField(sb, "artRotation", c.ArtRotation, pretty, inner, ref first);
            WriteBoolField(sb, "fusionEnabled", c.FusionEnabled, pretty, inner, ref first);
            WriteFloatField(sb, "fusionSplitAngle", c.FusionSplitAngle, pretty, inner, ref first);
            WriteFloatField(sb, "fusionSplitOffset", c.FusionSplitOffset, pretty, inner, ref first);
            WriteIntField(sb, "artBCardId", c.ArtBCardId, pretty, inner, ref first);
            WriteIntField(sb, "artBSkinId", c.ArtBSkinId, pretty, inner, ref first);
            WriteStringField(sb, "artBImagePath", c.ArtBImagePath, pretty, inner, ref first);
            WriteFloatField(sb, "artBScale", c.ArtBScale, pretty, inner, ref first);
            WriteFloatField(sb, "artBOffsetX", c.ArtBOffsetX, pretty, inner, ref first);
            WriteFloatField(sb, "artBOffsetY", c.ArtBOffsetY, pretty, inner, ref first);
            WriteBoolField(sb, "artBFlipX", c.ArtBFlipX, pretty, inner, ref first);
            WriteBoolField(sb, "artBFlipY", c.ArtBFlipY, pretty, inner, ref first);
            WriteFloatField(sb, "artBRotation", c.ArtBRotation, pretty, inner, ref first);
            WriteStringField(sb, "descLv1", c.DescLv1, pretty, inner, ref first);
            WriteStringField(sb, "descLv2", c.DescLv2, pretty, inner, ref first);
            WriteStringField(sb, "descLv3", c.DescLv3, pretty, inner, ref first);
            WriteStringField(sb, "author", c.Author, pretty, inner, ref first);
            WriteStringField(sb, "notes", c.Notes, pretty, inner, ref first);
            if (pretty)
            {
                sb.Append("\n");
                AppendSpaces(sb, indent);
            }
            sb.Append("}");
        }

        static void WriteFieldPrefix(StringBuilder sb, string key, bool pretty, int indent, ref bool first)
        {
            if (!first) sb.Append(",");
            first = false;
            if (pretty)
            {
                sb.Append("\n");
                AppendSpaces(sb, indent);
            }
            WriteJsonString(sb, key);
            sb.Append(pretty ? ": " : ":");
        }

        static void WriteStringField(StringBuilder sb, string key, string value, bool pretty, int indent, ref bool first)
        {
            WriteFieldPrefix(sb, key, pretty, indent, ref first);
            WriteJsonString(sb, value ?? "");
        }

        static void WriteIntField(StringBuilder sb, string key, int value, bool pretty, int indent, ref bool first)
        {
            WriteFieldPrefix(sb, key, pretty, indent, ref first);
            sb.Append(value.ToString(CultureInfo.InvariantCulture));
        }

        static void WriteFloatField(StringBuilder sb, string key, float value, bool pretty, int indent, ref bool first)
        {
            WriteFieldPrefix(sb, key, pretty, indent, ref first);
            if (float.IsNaN(value) || float.IsInfinity(value)) value = 0f;
            sb.Append(value.ToString("0.###", CultureInfo.InvariantCulture));
        }

        static void WriteBoolField(StringBuilder sb, string key, bool value, bool pretty, int indent, ref bool first)
        {
            WriteFieldPrefix(sb, key, pretty, indent, ref first);
            sb.Append(value ? "true" : "false");
        }

        static void AppendSpaces(StringBuilder sb, int count)
        {
            for (int i = 0; i < count; i++) sb.Append(' ');
        }

        static void WriteJsonString(StringBuilder sb, string s)
        {
            sb.Append('"');
            if (s != null)
            {
                for (int i = 0; i < s.Length; i++)
                {
                    char c = s[i];
                    if (c == '"') sb.Append("\\\"");
                    else if (c == '\\') sb.Append("\\\\");
                    else if (c == '\n') sb.Append("\\n");
                    else if (c == '\r') sb.Append("\\r");
                    else if (c == '\t') sb.Append("\\t");
                    else if (c < 32) sb.Append(' ');
                    else sb.Append(c);
                }
            }
            sb.Append('"');
        }

        static DiyCard ReadCard(Dictionary<string, object> obj)
        {
            var c = new DiyCard();
            c.SchemaVersion = GetInt(obj, "schemaVersion", DiyCard.CurrentSchemaVersion);
            c.Id = GetString(obj, "id", "diy_imported");
            c.Name = GetString(obj, "name", "导入牌");
            c.Realm = DiyEnumNames.ParseRealm(GetString(obj, "realm", ""), GetInt(obj, "realm", 1));
            c.StarLevel = GetInt(obj, "starLevel", 1);
            c.Sect = DiyEnumNames.ParseSect(GetString(obj, "sect", ""), GetInt(obj, "sect", 0));
            c.Career = DiyEnumNames.ParseCareer(GetString(obj, "career", ""), GetInt(obj, "career", 0));
            c.CardType = DiyEnumNames.ParseCardType(GetString(obj, "cardType", ""), GetInt(obj, "cardType", 0));
            c.Subcategory = DiyEnumNames.ParseSubcategory(GetString(obj, "subcategory", ""), GetInt(obj, "subcategory", 0));
            bool hasCardKind = obj.ContainsKey("cardKind");
            if (hasCardKind)
            {
                c.CardKind = DiyEnumNames.ParseCardKind(GetString(obj, "cardKind", ""), GetInt(obj, "cardKind", 0));
            }
            else
            {
                c.CardKind = c.Subcategory == DiySubcategory.Dream ? DiyCardKind.Dream : DiyCardKind.Normal;
            }
            c.AnimaCost = GetInt(obj, "animaCost", 0);
            c.AnimaCostLv2 = GetInt(obj, "animaCostLv2", -1);
            c.AnimaCostLv3 = GetInt(obj, "animaCostLv3", -1);
            c.HpCost = GetInt(obj, "hpCost", 0);
            c.HpCostLv2 = GetInt(obj, "hpCostLv2", -1);
            c.HpCostLv3 = GetInt(obj, "hpCostLv3", -1);
            c.ActionAgain = GetBool(obj, "actionAgain", false);
            c.AutoColorNumbers = GetBool(obj, "autoColorNumbers", true);
            c.SkinQuality = DiyEnumNames.ParseSkinQuality(GetString(obj, "skinQuality", ""), GetInt(obj, "skinQuality", 0));
            c.SkinFlashTheme = GetInt(obj, "skinFlashTheme", 1);
            c.ArtCardId = GetInt(obj, "artCardId", 0);
            c.ArtSkinId = GetInt(obj, "artSkinId", 0);
            c.ArtImagePath = GetString(obj, "artImagePath", "");
            c.ArtScale = GetFloat(obj, "artScale", 1.0f);
            c.ArtOffsetX = GetFloat(obj, "artOffsetX", 0f);
            c.ArtOffsetY = GetFloat(obj, "artOffsetY", 0f);
            bool hasArtFlipX = obj.ContainsKey("artFlipX");
            // 兼容 v1~v4 旧版梦境卡 JSON：未显式指定 artFlipX 时自动启用官方梦卡水平镜像
            c.ArtFlipX = hasArtFlipX ? GetBool(obj, "artFlipX", false) : (c.CardKind == DiyCardKind.Dream);
            c.ArtFlipY = GetBool(obj, "artFlipY", false);
            c.ArtRotation = GetFloat(obj, "artRotation", 0f);

            c.FusionEnabled = GetBool(obj, "fusionEnabled", false);
            c.FusionSplitAngle = GetFloat(obj, "fusionSplitAngle", DiyCard.DefaultFusionSplitAngle);
            c.FusionSplitOffset = GetFloat(obj, "fusionSplitOffset", 0f);
            c.ArtBCardId = GetInt(obj, "artBCardId", 0);
            c.ArtBSkinId = GetInt(obj, "artBSkinId", 0);
            c.ArtBImagePath = GetString(obj, "artBImagePath", "");
            c.ArtBScale = GetFloat(obj, "artBScale", 1.0f);
            c.ArtBOffsetX = GetFloat(obj, "artBOffsetX", 0f);
            c.ArtBOffsetY = GetFloat(obj, "artBOffsetY", 0f);
            c.ArtBFlipX = GetBool(obj, "artBFlipX", false);
            c.ArtBFlipY = GetBool(obj, "artBFlipY", false);
            c.ArtBRotation = GetFloat(obj, "artBRotation", 0f);

            string fallbackDesc = GetString(obj, "desc", "");
            c.DescLv1 = GetString(obj, "descLv1", fallbackDesc);
            c.DescLv2 = GetString(obj, "descLv2", "");
            c.DescLv3 = GetString(obj, "descLv3", "");
            c.Author = GetString(obj, "author", "");
            c.Notes = GetString(obj, "notes", "");
            c.Normalize();
            return c;
        }

        static string GetString(Dictionary<string, object> obj, string key, string fallback)
        {
            object v;
            if (!obj.TryGetValue(key, out v) || v == null) return fallback;
            var s = v as string;
            return s != null ? s : fallback;
        }

        static int GetInt(Dictionary<string, object> obj, string key, int fallback)
        {
            object v;
            if (!obj.TryGetValue(key, out v) || v == null) return fallback;
            if (v is double) return (int)(double)v;
            if (v is int) return (int)v;
            if (v is long) return (int)(long)v;
            var s = v as string;
            if (s != null)
            {
                int parsed;
                if (int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out parsed))
                    return parsed;
            }
            return fallback;
        }

        static float GetFloat(Dictionary<string, object> obj, string key, float fallback)
        {
            object v;
            if (!obj.TryGetValue(key, out v) || v == null) return fallback;
            if (v is double) return (float)(double)v;
            if (v is float) return (float)v;
            if (v is int) return (float)(int)v;
            if (v is long) return (float)(long)v;
            var s = v as string;
            if (s != null)
            {
                float parsed;
                if (float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out parsed))
                    return parsed;
            }
            return fallback;
        }

        static bool GetBool(Dictionary<string, object> obj, string key, bool fallback)
        {
            object v;
            if (!obj.TryGetValue(key, out v) || v == null) return fallback;
            if (v is bool) return (bool)v;
            return fallback;
        }

        sealed class MiniJsonParser
        {
            readonly string _s;
            int _pos;

            public MiniJsonParser(string s)
            {
                _s = s;
                _pos = 0;
            }

            public bool Parse(out object value, out string error)
            {
                value = null;
                error = null;
                SkipWs();
                if (!ParseValue(out value, out error)) return false;
                SkipWs();
                if (_pos < _s.Length)
                {
                    error = "多余的尾部字符，位置 " + _pos.ToString(CultureInfo.InvariantCulture);
                    return false;
                }
                return true;
            }

            bool ParseValue(out object value, out string error)
            {
                value = null;
                error = null;
                SkipWs();
                if (_pos >= _s.Length) { error = "意外结束"; return false; }
                char c = _s[_pos];
                if (c == '{') return ParseObject(out value, out error);
                if (c == '[') return ParseArray(out value, out error);
                if (c == '"')
                {
                    string str;
                    if (!ParseString(out str, out error)) return false;
                    value = str;
                    return true;
                }
                if (c == 't' && MatchWord("true")) { value = true; return true; }
                if (c == 'f' && MatchWord("false")) { value = false; return true; }
                if (c == 'n' && MatchWord("null")) { value = null; return true; }
                if (c == '-' || (c >= '0' && c <= '9')) return ParseNumber(out value, out error);

                error = "非法字符，位置 " + _pos.ToString(CultureInfo.InvariantCulture);
                return false;
            }

            bool ParseObject(out object value, out string error)
            {
                value = null;
                error = null;
                var dict = new Dictionary<string, object>();
                _pos++;
                SkipWs();
                if (_pos < _s.Length && _s[_pos] == '}')
                {
                    _pos++;
                    value = dict;
                    return true;
                }
                while (true)
                {
                    SkipWs();
                    if (_pos >= _s.Length || _s[_pos] != '"')
                    {
                        error = "对象键必须是字符串，位置 " + _pos.ToString(CultureInfo.InvariantCulture);
                        return false;
                    }
                    string key;
                    if (!ParseString(out key, out error)) return false;
                    SkipWs();
                    if (_pos >= _s.Length || _s[_pos] != ':')
                    {
                        error = "缺少冒号，位置 " + _pos.ToString(CultureInfo.InvariantCulture);
                        return false;
                    }
                    _pos++;
                    object item;
                    if (!ParseValue(out item, out error)) return false;
                    dict[key] = item;
                    SkipWs();
                    if (_pos >= _s.Length) { error = "对象未闭合"; return false; }
                    if (_s[_pos] == ',') { _pos++; continue; }
                    if (_s[_pos] == '}') { _pos++; value = dict; return true; }
                    error = "期望逗号或右花括号，位置 " + _pos.ToString(CultureInfo.InvariantCulture);
                    return false;
                }
            }

            bool ParseArray(out object value, out string error)
            {
                value = null;
                error = null;
                var list = new List<object>();
                _pos++;
                SkipWs();
                if (_pos < _s.Length && _s[_pos] == ']')
                {
                    _pos++;
                    value = list;
                    return true;
                }
                while (true)
                {
                    object item;
                    if (!ParseValue(out item, out error)) return false;
                    list.Add(item);
                    SkipWs();
                    if (_pos >= _s.Length) { error = "数组未闭合"; return false; }
                    if (_s[_pos] == ',') { _pos++; continue; }
                    if (_s[_pos] == ']') { _pos++; value = list; return true; }
                    error = "期望逗号或右方括号，位置 " + _pos.ToString(CultureInfo.InvariantCulture);
                    return false;
                }
            }

            bool ParseString(out string str, out string error)
            {
                str = null;
                error = null;
                _pos++;
                var sb = new StringBuilder();
                while (_pos < _s.Length)
                {
                    char c = _s[_pos++];
                    if (c == '"') { str = sb.ToString(); return true; }
                    if (c == '\\')
                    {
                        if (_pos >= _s.Length) { error = "转义序列未结束"; return false; }
                        char esc = _s[_pos++];
                        if (esc == '"') sb.Append('"');
                        else if (esc == '\\') sb.Append('\\');
                        else if (esc == '/') sb.Append('/');
                        else if (esc == 'n') sb.Append('\n');
                        else if (esc == 'r') sb.Append('\r');
                        else if (esc == 't') sb.Append('\t');
                        else if (esc == 'b') sb.Append((char)8);
                        else if (esc == 'f') sb.Append((char)12);
                        else if (esc == 'u')
                        {
                            if (_pos + 4 > _s.Length) { error = "Unicode 转义不完整"; return false; }
                            string hex = _s.Substring(_pos, 4);
                            _pos += 4;
                            int code;
                            if (!int.TryParse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out code))
                            {
                                error = "非法 Unicode 转义：" + hex;
                                return false;
                            }
                            sb.Append((char)code);
                        }
                        else
                        {
                            error = "未知转义字符";
                            return false;
                        }
                    }
                    else
                    {
                        sb.Append(c);
                    }
                }
                error = "字符串未闭合";
                return false;
            }

            bool ParseNumber(out object value, out string error)
            {
                value = null;
                error = null;
                int start = _pos;
                if (_s[_pos] == '-') _pos++;
                while (_pos < _s.Length && _s[_pos] >= '0' && _s[_pos] <= '9') _pos++;
                if (_pos < _s.Length && _s[_pos] == '.')
                {
                    _pos++;
                    while (_pos < _s.Length && _s[_pos] >= '0' && _s[_pos] <= '9') _pos++;
                }
                if (_pos < _s.Length && (_s[_pos] == 'e' || _s[_pos] == 'E'))
                {
                    _pos++;
                    if (_pos < _s.Length && (_s[_pos] == '+' || _s[_pos] == '-')) _pos++;
                    while (_pos < _s.Length && _s[_pos] >= '0' && _s[_pos] <= '9') _pos++;
                }
                string token = _s.Substring(start, _pos - start);
                double num;
                if (!double.TryParse(token, NumberStyles.Float, CultureInfo.InvariantCulture, out num))
                {
                    error = "非法数字：" + token;
                    return false;
                }
                value = num;
                return true;
            }

            bool MatchWord(string word)
            {
                if (_pos + word.Length > _s.Length) return false;
                for (int i = 0; i < word.Length; i++)
                {
                    if (_s[_pos + i] != word[i]) return false;
                }
                _pos += word.Length;
                return true;
            }

            void SkipWs()
            {
                while (_pos < _s.Length)
                {
                    char c = _s[_pos];
                    if (c == ' ' || c == '\t' || c == '\r' || c == '\n') _pos++;
                    else break;
                }
            }
        }
    }
}
