using System.Text;

namespace CardDiy.Core
{
    /// <summary>
    /// 弈仙牌官方卡牌描述富文本解析器（色值严格提取自游戏 ConfigExtension）：
    ///   - 数值色（仅染数字，汉字保持羊皮纸墨黑色）：
    ///       攻 #9D1022、防 #9A6212、灵气 #2C81BF、剑意 #CF3521
    ///   - 特殊词条色（方括号 [词条]）：
    ///       [持续]/[消耗] #B21D81、[击伤] #9D1022、[再次行动] #378E89、[成长] #527E1D
    ///       其余 [词条] 仅加粗（&lt;b&gt;词条&lt;/b&gt;）
    ///   - 混合模式：
    ///       1. 显式数值标记随时生效：{攻:5} / {防:6} / {灵:1} / {灵气:1} / {剑:2} / {剑意:2}
    ///       2. 当 AutoColorNumbers 为 true 时，自动识别常见「数字+攻/防」「数字+(点/层)?灵气/剑意」
    ///          及「攻/防/灵气/剑意 + 数字」中的数字并按官方色着色。
    /// </summary>
    public static class DiyRichText
    {
        public const string ColorAttack = "#9D1022";
        public const string ColorDef = "#9A6212";
        public const string ColorAnima = "#2C81BF";
        public const string ColorJianYi = "#CF3521";

        public const string ColorConsumeSustain = "#B21D81";
        public const string ColorJiShang = "#9D1022";
        public const string ColorActionAgain = "#378E89";
        public const string ColorGrowth = "#527E1D";

        public static string FormatPreview(DiyCard card)
        {
            if (card == null) return "";
            return FormatPreviewForStar(card, card.StarLevel);
        }

        public static string FormatPreviewForStar(DiyCard card, int star)
        {
            if (card == null) return "";
            string raw = card.GetDescriptionForStar(star);
            string body = FormatText(raw, card.AutoColorNumbers);
            if (card.ActionAgain && raw.IndexOf("再次行动") < 0)
            {
                string tag = "<b><color=" + ColorActionAgain + ">再次行动</color></b>";
                if (body.Length == 0) return tag;
                return body + "\n" + tag;
            }
            return body;
        }

        public static string FormatText(string raw, bool autoColorNumbers)
        {
            if (string.IsNullOrEmpty(raw)) return "";
            string safe = EscapeBrackets(raw);
            var sb = new StringBuilder(safe.Length + 48);
            int i = 0;
            int len = safe.Length;

            while (i < len)
            {
                char c = safe[i];

                // 1. 方括号官方词条或加粗短语 [xxx]
                if (c == '[')
                {
                    int close = safe.IndexOf(']', i + 1);
                    if (close > i + 1 && close - i <= 48)
                    {
                        string term = safe.Substring(i + 1, close - i - 1);
                        AppendBracketKeyword(sb, term);
                        i = close + 1;
                        continue;
                    }
                }

                // 2. 显式数值标记 {攻:5} / {防:6} / {灵:1} / {剑:2}
                if (c == '{')
                {
                    int close = safe.IndexOf('}', i + 1);
                    if (close > i + 2 && close - i <= 20)
                    {
                        string inner = safe.Substring(i + 1, close - i - 1);
                        string formatted;
                        if (TryFormatExplicitToken(inner, out formatted))
                        {
                            sb.Append(formatted);
                            i = close + 1;
                            continue;
                        }
                    }
                }

                // 3. 自动染数值（当开启时）
                if (autoColorNumbers)
                {
                    int consumed;
                    if (TryAppendAutoColoredNumber(safe, i, sb, out consumed))
                    {
                        i += consumed;
                        continue;
                    }
                }

                sb.Append(c);
                i++;
            }

            return sb.ToString();
        }

        public static string EscapeBrackets(string text)
        {
            if (string.IsNullOrEmpty(text)) return "";
            if (text.IndexOf('<') < 0 && text.IndexOf('>') < 0) return text;
            var sb = new StringBuilder(text.Length + 8);
            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                if (c == '<') sb.Append("＜");
                else if (c == '>') sb.Append("＞");
                else sb.Append(c);
            }
            return sb.ToString();
        }

        static void AppendBracketKeyword(StringBuilder sb, string term)
        {
            string color = GetKeywordColor(term);
            if (color != null)
            {
                sb.Append("<b><color=");
                sb.Append(color);
                sb.Append(">");
                sb.Append(term);
                sb.Append("</color></b>");
            }
            else
            {
                sb.Append("<b>");
                sb.Append(term);
                sb.Append("</b>");
            }
        }

        static string GetKeywordColor(string term)
        {
            if (term == "持续" || term == "消耗") return ColorConsumeSustain;
            if (term == "击伤") return ColorJiShang;
            if (term == "再次行动") return ColorActionAgain;
            if (term == "成长") return ColorGrowth;
            return null;
        }

        static bool TryFormatExplicitToken(string inner, out string result)
        {
            result = null;
            int sep = inner.IndexOf(':');
            if (sep < 0) sep = inner.IndexOf('：');
            if (sep <= 0 || sep >= inner.Length - 1) return false;

            string kind = inner.Substring(0, sep).Trim();
            string val = inner.Substring(sep + 1).Trim();
            if (val.Length == 0) return false;

            string color = null;
            if (kind == "攻" || kind == "攻击" || kind == "atk") color = ColorAttack;
            else if (kind == "防" || kind == "防御" || kind == "def") color = ColorDef;
            else if (kind == "灵" || kind == "灵气" || kind == "qi") color = ColorAnima;
            else if (kind == "剑" || kind == "剑意" || kind == "jy") color = ColorJianYi;
            if (color == null) return false;

            result = "<color=" + color + ">" + val + "</color>";
            return true;
        }

        static bool TryAppendAutoColoredNumber(string s, int pos, StringBuilder sb, out int consumed)
        {
            consumed = 0;
            int len = s.Length;

            // 形态 A：「数字 + 攻 / 防 / (点|层)?灵气 / (点|层)?剑意」（以及「数字×数字攻」）
            if (IsDigit(s[pos]))
            {
                int numEnd = pos;
                while (numEnd < len && IsDigit(s[numEnd])) numEnd++;
                string num = s.Substring(pos, numEnd - pos);

                // 忽略紧跟在小数点后的数字段，避免拆坏小数
                if (pos > 0 && s[pos - 1] == '.') return false;

                int after = numEnd;
                while (after < len && s[after] == ' ') after++;

                // 处理「5攻」或「5×2攻」
                if (after < len && s[after] == '攻')
                {
                    AppendColored(sb, ColorAttack, num);
                    consumed = numEnd - pos;
                    return true;
                }
                if (after < len && (s[after] == '×' || s[after] == 'x' || s[after] == 'X'))
                {
                    int m = after + 1;
                    int mStart = m;
                    while (m < len && IsDigit(s[m])) m++;
                    if (m > mStart && m < len && s[m] == '攻')
                    {
                        AppendColored(sb, ColorAttack, num);
                        consumed = numEnd - pos;
                        return true;
                    }
                }
                if (after < len && s[after] == '防')
                {
                    AppendColored(sb, ColorDef, num);
                    consumed = numEnd - pos;
                    return true;
                }

                // 跳过可选量词「点」「层」
                int wordPos = after;
                if (wordPos < len && (s[wordPos] == '点' || s[wordPos] == '层'))
                    wordPos++;

                if (MatchesAt(s, wordPos, "灵气"))
                {
                    AppendColored(sb, ColorAnima, num);
                    consumed = numEnd - pos;
                    return true;
                }
                if (MatchesAt(s, wordPos, "剑意"))
                {
                    AppendColored(sb, ColorJianYi, num);
                    consumed = numEnd - pos;
                    return true;
                }
                return false;
            }

            // 形态 B：「攻 5」「防 6」「灵气+1」「剑意+2」
            string prefixColor = null;
            int prefixLen = 0;
            if (MatchesAt(s, pos, "灵气")) { prefixColor = ColorAnima; prefixLen = 2; }
            else if (MatchesAt(s, pos, "剑意")) { prefixColor = ColorJianYi; prefixLen = 2; }
            else if (s[pos] == '攻') { prefixColor = ColorAttack; prefixLen = 1; }
            else if (s[pos] == '防') { prefixColor = ColorDef; prefixLen = 1; }

            if (prefixColor != null)
            {
                int p = pos + prefixLen;
                int gapStart = p;
                while (p < len && s[p] == ' ') p++;
                bool hasPlus = false;
                if (p < len && s[p] == '+')
                {
                    hasPlus = true;
                    p++;
                    while (p < len && s[p] == ' ') p++;
                }
                int numStart = p;
                while (p < len && IsDigit(s[p])) p++;
                if (p > numStart && (hasPlus || p - numStart > 0))
                {
                    // 避免把「攻防」误匹配（上面已经要求有数字）；只染数字本身
                    sb.Append(s.Substring(pos, numStart - pos));
                    AppendColored(sb, prefixColor, s.Substring(numStart, p - numStart));
                    consumed = p - pos;
                    return true;
                }
            }

            return false;
        }

        static void AppendColored(StringBuilder sb, string color, string text)
        {
            sb.Append("<color=");
            sb.Append(color);
            sb.Append(">");
            sb.Append(text);
            sb.Append("</color>");
        }

        static bool IsDigit(char c)
        {
            return c >= '0' && c <= '9';
        }

        static bool MatchesAt(string text, int offset, string word)
        {
            if (offset + word.Length > text.Length) return false;
            for (int j = 0; j < word.Length; j++)
            {
                if (text[offset + j] != word[j]) return false;
            }
            return true;
        }
    }
}
