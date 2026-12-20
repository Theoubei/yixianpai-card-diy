using System.Text;

namespace CardDiy.Core
{
    /// <summary>
    /// 弈仙牌卡牌描述富文本解析器（v0.4.3，官方色值严格核对自游戏 ConfigExtension 与 I2.Loc 翻译表）：
    ///   1. 方括号 [词条]（加粗，无长度上限，不跨行）：
    ///      - 官方 6 词条自动着色并加粗：
    ///          [消耗] / [持续] / [耗尽] #B21D81、[击伤] #9D1022、[再次行动] #378E89、[成长] #527E1D
    ///          （注：游戏原版翻译表中「耗尽」为 &lt;#B21D81&gt;[耗尽]&lt;/color&gt;，与消耗/持续同色）
    ///      - 自定义颜色加粗词条：[#RRGGBB:词条] / [#RGB:词条] / [#RRGGBBAA:词条]（支持中英文冒号，可覆盖官方默认色）
    ///      - 其余任意 [自定义机制] 自动加粗（&lt;b&gt;...&lt;/b&gt;），内部支持嵌套 {色:字}
    ///   2. 花括号 {色:内容}（不加粗着色，无长度上限，不跨行）：
    ///      - 自定义十六进制色：{#RRGGBB:任意文本} / {#RGB:文本} / {#RRGGBBAA:文本}
    ///      - 预设色名：{攻/防/灵/灵气/剑/剑意/消耗/持续/耗尽/击伤/再次行动/成长/词缀/红/金/蓝/朱/紫/青/绿/翠/灰/黑:任意文本}
    ///      - 内部支持嵌套 [加粗文字]
    ///   3. 原生 TMP 安全子集标签直写（自动补全未闭合标签，其余非法 &lt;/&gt; 自动转义为全角 ＜/＞）：
    ///      - &lt;color=#HEX&gt; / &lt;#HEX&gt; / &lt;/color&gt;、&lt;b&gt;&lt;/b&gt;、&lt;i&gt;&lt;/i&gt;、&lt;u&gt;&lt;/u&gt;
    ///   4. 自动数值着色（AutoColorNumbers = true 且不在显式色块内时）：
    ///      - 攻 #9D1022（支持 5攻、5×2攻 仅染攻不染段数、4~8攻 区间双染、攻+3）、灵气 #2C81BF、剑意 #CF3521
    ///      - v0.4.3 起防御数值（6防 / 防+6）不再自动显色，如需着色请使用 {防:6} 或 {#色码:6}
    /// </summary>
    public static class DiyRichText
    {
        public const string ColorAttack = "#9D1022";
        public const string ColorDef = "#9A6212";
        public const string ColorAnima = "#2C81BF";
        public const string ColorJianYi = "#CF3521";

        public const string ColorConsumeSustain = "#B21D81";
        public const string ColorExhaust = "#B21D81";
        public const string ColorJiShang = "#9D1022";
        public const string ColorActionAgain = "#378E89";
        public const string ColorGrowth = "#527E1D";
        public const string ColorAffix = "#1E7B24";
        public const string ColorGray = "#8A8A8A";
        public const string ColorInk = "#2B221B";

        const int MaxNestDepth = 2;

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
            return FormatSegment(raw, autoColorNumbers, 0, false);
        }

        /// <summary>
        /// 规整从游戏 ConfigExtension.ParsePlainDescription 导入的原版描述：
        /// 游戏翻译表中「耗尽」写作 &lt;#B21D81&gt;[耗尽]&lt;/color&gt;，去括号后残留 &lt;#B21D81&gt;耗尽&lt;/color&gt;，
        /// 统一规整为简洁的 [耗尽] 以便在工作台二次编辑。
        /// </summary>
        public static string NormalizeImportedOfficialDesc(string plain)
        {
            if (string.IsNullOrEmpty(plain)) return "";
            if (plain.IndexOf("耗尽") < 0) return plain;
            string s = plain;
            s = ReplaceIgnoreCaseAsciiTag(s, "<#B21D81>耗尽</color>", "[耗尽]");
            s = ReplaceIgnoreCaseAsciiTag(s, "<color=#B21D81>耗尽</color>", "[耗尽]");
            return s;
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

        public static bool TryNormalizeHexColor(string raw, out string normalized)
        {
            normalized = null;
            if (string.IsNullOrEmpty(raw)) return false;
            if (raw[0] != '#') return false;
            int hexLen = raw.Length - 1;
            if (hexLen != 3 && hexLen != 4 && hexLen != 6 && hexLen != 8) return false;

            for (int i = 1; i < raw.Length; i++)
            {
                if (!IsHexDigit(raw[i])) return false;
            }

            if (hexLen == 3 || hexLen == 4)
            {
                var sb = new StringBuilder(1 + hexLen * 2);
                sb.Append('#');
                for (int i = 1; i < raw.Length; i++)
                {
                    char u = ToAsciiUpper(raw[i]);
                    sb.Append(u);
                    sb.Append(u);
                }
                normalized = sb.ToString();
                return true;
            }

            var sb6 = new StringBuilder(raw.Length);
            sb6.Append('#');
            for (int i = 1; i < raw.Length; i++)
                sb6.Append(ToAsciiUpper(raw[i]));
            normalized = sb6.ToString();
            return true;
        }

        public static bool TryResolveColorToken(string token, out string hexColor)
        {
            hexColor = null;
            if (string.IsNullOrEmpty(token)) return false;

            if (token[0] == '#')
                return TryNormalizeHexColor(token, out hexColor);

            string lower = ToAsciiLower(token);

            if (lower == "攻" || lower == "攻击" || lower == "atk" || lower == "击伤" || lower == "红" || lower == "赤" || lower == "red")
            {
                hexColor = ColorAttack;
                return true;
            }
            if (lower == "防" || lower == "防御" || lower == "def" || lower == "金" || lower == "棕" || lower == "褐" || lower == "gold" || lower == "brown")
            {
                hexColor = ColorDef;
                return true;
            }
            if (lower == "灵" || lower == "灵气" || lower == "qi" || lower == "anima" || lower == "蓝" || lower == "blue")
            {
                hexColor = ColorAnima;
                return true;
            }
            if (lower == "剑" || lower == "剑意" || lower == "jy" || lower == "jianyi" || lower == "朱" || lower == "橙" || lower == "orange")
            {
                hexColor = ColorJianYi;
                return true;
            }
            if (lower == "消耗" || lower == "持续" || lower == "耗尽" || lower == "紫" || lower == "洋红" || lower == "purple" || lower == "magenta")
            {
                hexColor = ColorConsumeSustain;
                return true;
            }
            if (lower == "再次行动" || lower == "青" || lower == "teal" || lower == "cyan")
            {
                hexColor = ColorActionAgain;
                return true;
            }
            if (lower == "成长" || lower == "绿" || lower == "green")
            {
                hexColor = ColorGrowth;
                return true;
            }
            if (lower == "词缀" || lower == "翠" || lower == "翠绿" || lower == "affix")
            {
                hexColor = ColorAffix;
                return true;
            }
            if (lower == "灰" || lower == "暗灰" || lower == "gray" || lower == "grey")
            {
                hexColor = ColorGray;
                return true;
            }
            if (lower == "黑" || lower == "墨" || lower == "black" || lower == "ink")
            {
                hexColor = ColorInk;
                return true;
            }
            return false;
        }

        static string FormatSegment(string raw, bool autoColorNumbers, int depth, bool inExplicitColor)
        {
            var sb = new StringBuilder(raw.Length + 48);
            int i = 0;
            int len = raw.Length;

            int openColor = 0;
            int openBold = 0;
            int openItalic = 0;
            int openUnderline = 0;

            while (i < len)
            {
                char c = raw[i];

                // 1. 原生 TMP 安全子集标签：<color=#HEX> / <#HEX> / </color> / <b> / <i> / <u>
                if (c == '<')
                {
                    int consumed;
                    if (TryConsumeSafeTmpTag(raw, i, sb, ref openColor, ref openBold, ref openItalic, ref openUnderline, out consumed))
                    {
                        i += consumed;
                        continue;
                    }
                    sb.Append("＜");
                    i++;
                    continue;
                }
                if (c == '>')
                {
                    sb.Append("＞");
                    i++;
                    continue;
                }

                // 2. 方括号词条/机制（加粗）：[消耗] / [耗尽] / [#RRGGBB:自定义词条] / [任意加粗]
                if (c == '[')
                {
                    int close = FindSameLineClose(raw, i + 1, '[', ']');
                    if (close > i + 1)
                    {
                        string inner = raw.Substring(i + 1, close - i - 1);
                        AppendBracketSpan(sb, inner, depth, inExplicitColor || openColor > 0);
                        i = close + 1;
                        continue;
                    }
                }

                // 3. 花括号显式着色（不加粗）：{攻:5} / {防:6} / {#RRGGBB:任意文本} / {色名:任意文本}
                if (c == '{')
                {
                    int close = FindSameLineClose(raw, i + 1, '{', '}');
                    if (close > i + 2)
                    {
                        string inner = raw.Substring(i + 1, close - i - 1);
                        string formatted;
                        if (TryFormatCurlyToken(inner, depth, out formatted))
                        {
                            sb.Append(formatted);
                            i = close + 1;
                            continue;
                        }
                    }
                }

                // 4. 自动染数值（开启且未处于显式色块内时生效；防御数值不再自动显色）
                if (autoColorNumbers && !inExplicitColor && openColor == 0)
                {
                    int consumed;
                    if (TryAppendAutoColoredNumber(raw, i, sb, out consumed))
                    {
                        i += consumed;
                        continue;
                    }
                }

                sb.Append(c);
                i++;
            }

            // 兜底自动闭合未闭合的直写 TMP 标签，防止破坏卡片富文本渲染
            while (openUnderline > 0) { sb.Append("</u>"); openUnderline--; }
            while (openItalic > 0) { sb.Append("</i>"); openItalic--; }
            while (openBold > 0) { sb.Append("</b>"); openBold--; }
            while (openColor > 0) { sb.Append("</color>"); openColor--; }

            return sb.ToString();
        }

        static bool TryConsumeSafeTmpTag(
            string s,
            int pos,
            StringBuilder sb,
            ref int openColor,
            ref int openBold,
            ref int openItalic,
            ref int openUnderline,
            out int consumed)
        {
            consumed = 0;
            int close = FindSameLineClose(s, pos + 1, '<', '>');
            if (close <= pos + 1) return false;

            string tag = s.Substring(pos + 1, close - pos - 1);
            int span = close - pos + 1;

            if (tag == "b") { sb.Append("<b>"); openBold++; consumed = span; return true; }
            if (tag == "/b")
            {
                if (openBold <= 0) return false;
                sb.Append("</b>"); openBold--; consumed = span; return true;
            }
            if (tag == "i") { sb.Append("<i>"); openItalic++; consumed = span; return true; }
            if (tag == "/i")
            {
                if (openItalic <= 0) return false;
                sb.Append("</i>"); openItalic--; consumed = span; return true;
            }
            if (tag == "u") { sb.Append("<u>"); openUnderline++; consumed = span; return true; }
            if (tag == "/u")
            {
                if (openUnderline <= 0) return false;
                sb.Append("</u>"); openUnderline--; consumed = span; return true;
            }
            if (tag == "/color")
            {
                if (openColor <= 0) return false;
                sb.Append("</color>"); openColor--; consumed = span; return true;
            }

            // <#HEX> 简写（如官方翻译表 <#B21D81>[耗尽]</color>）
            if (tag.Length >= 4 && tag[0] == '#')
            {
                string hex;
                if (TryNormalizeHexColor(tag, out hex))
                {
                    sb.Append("<color=");
                    sb.Append(hex);
                    sb.Append(">");
                    openColor++;
                    consumed = span;
                    return true;
                }
                return false;
            }

            // <color=#HEX>
            if (tag.Length >= 10 && MatchesAt(tag, 0, "color="))
            {
                string rawColor = tag.Substring(6);
                string hex;
                if (TryNormalizeHexColor(rawColor, out hex))
                {
                    sb.Append("<color=");
                    sb.Append(hex);
                    sb.Append(">");
                    openColor++;
                    consumed = span;
                    return true;
                }
                return false;
            }

            return false;
        }

        static void AppendBracketSpan(StringBuilder sb, string inner, int depth, bool inExplicitColor)
        {
            // 1. 显式十六进制自定义色加粗词条：[#RRGGBB:词条]（仅识别 #HEX 前缀，避免误吞 [条件：效果] 中的冒号）
            if (inner.Length >= 5 && inner[0] == '#')
            {
                int sep = FindColorSeparator(inner);
                if (sep > 1 && sep < inner.Length - 1)
                {
                    string hexPart = inner.Substring(0, sep).Trim();
                    string content = inner.Substring(sep + 1).Trim();
                    string hexColor;
                    if (content.Length > 0 && TryNormalizeHexColor(hexPart, out hexColor))
                    {
                        string innerFormatted = depth < MaxNestDepth
                            ? FormatSegment(content, false, depth + 1, true)
                            : EscapeBrackets(content);
                        sb.Append("<b><color=");
                        sb.Append(hexColor);
                        sb.Append(">");
                        sb.Append(innerFormatted);
                        sb.Append("</color></b>");
                        return;
                    }
                }
            }

            // 2. 官方预设 6 词条（处于外层显式色块内时保留外层色，不强制覆盖）
            string officialColor = GetKeywordColor(inner);
            if (officialColor != null && !inExplicitColor)
            {
                sb.Append("<b><color=");
                sb.Append(officialColor);
                sb.Append(">");
                sb.Append(EscapeBrackets(inner));
                sb.Append("</color></b>");
                return;
            }

            // 3. 任意自定义机制/短语加粗（内部允许嵌套 {色:字} 等显式着色）
            string formatted = depth < MaxNestDepth
                ? FormatSegment(inner, false, depth + 1, inExplicitColor)
                : EscapeBrackets(inner);
            sb.Append("<b>");
            sb.Append(formatted);
            sb.Append("</b>");
        }

        static string GetKeywordColor(string term)
        {
            if (term == "持续" || term == "消耗" || term == "耗尽") return ColorConsumeSustain;
            if (term == "击伤") return ColorJiShang;
            if (term == "再次行动") return ColorActionAgain;
            if (term == "成长") return ColorGrowth;
            return null;
        }

        static bool TryFormatCurlyToken(string inner, int depth, out string result)
        {
            result = null;
            int sep = FindColorSeparator(inner);
            if (sep <= 0 || sep >= inner.Length - 1) return false;

            string key = inner.Substring(0, sep).Trim();
            string content = inner.Substring(sep + 1).Trim();
            if (content.Length == 0) return false;

            string color;
            if (!TryResolveColorToken(key, out color)) return false;

            string innerFormatted = depth < MaxNestDepth
                ? FormatSegment(content, false, depth + 1, true)
                : EscapeBrackets(content);
            result = "<color=" + color + ">" + innerFormatted + "</color>";
            return true;
        }

        static bool TryAppendAutoColoredNumber(string s, int pos, StringBuilder sb, out int consumed)
        {
            consumed = 0;
            int len = s.Length;

            // 形态 A：「数字 + 攻 / (点|层)?灵气 / (点|层)?剑意」，含「5×2攻」与「4~8攻」；防不再自动染色
            if (IsDigit(s[pos]))
            {
                // 忽略紧跟在小数点后的数字段，避免拆坏小数
                if (pos > 0 && s[pos - 1] == '.') return false;

                int numEnd = pos;
                while (numEnd < len && IsDigit(s[numEnd])) numEnd++;
                string num = s.Substring(pos, numEnd - pos);

                // 小数本身（如 1.5攻）跳过不拆染
                if (numEnd < len && s[numEnd] == '.' && numEnd + 1 < len && IsDigit(s[numEnd + 1]))
                    return false;

                int after = numEnd;
                while (after < len && s[after] == ' ') after++;

                // A1. 普通单段攻击：5攻
                if (after < len && s[after] == '攻')
                {
                    AppendColored(sb, ColorAttack, num);
                    consumed = numEnd - pos;
                    return true;
                }

                // A2. 多段攻击：5×2攻 / 5x2攻（对齐官方 {attack}×{attackCount}：仅染攻击力，段数保持黑字）
                if (after < len && (s[after] == '×' || s[after] == 'x' || s[after] == 'X'))
                {
                    int m = after + 1;
                    while (m < len && s[m] == ' ') m++;
                    int mStart = m;
                    while (m < len && IsDigit(s[m])) m++;
                    int mAfter = m;
                    while (mAfter < len && s[mAfter] == ' ') mAfter++;
                    if (m > mStart && mAfter < len && s[mAfter] == '攻')
                    {
                        AppendColored(sb, ColorAttack, num);
                        sb.Append(s.Substring(numEnd, mAfter + 1 - numEnd));
                        consumed = mAfter + 1 - pos;
                        return true;
                    }
                }

                // A3. 随机区间攻击：4~8攻 / 4～8攻 / 4-8攻（对齐官方 {attack}~{randomAttack}：上下限同染攻色）
                if (after < len && (s[after] == '~' || s[after] == '～' || s[after] == '-'))
                {
                    int m = after + 1;
                    while (m < len && s[m] == ' ') m++;
                    int mStart = m;
                    while (m < len && IsDigit(s[m])) m++;
                    int mAfter = m;
                    while (mAfter < len && s[mAfter] == ' ') mAfter++;
                    if (m > mStart && mAfter < len && s[mAfter] == '攻')
                    {
                        AppendColored(sb, ColorAttack, num);
                        sb.Append(s.Substring(numEnd, mStart - numEnd));
                        AppendColored(sb, ColorAttack, s.Substring(mStart, m - mStart));
                        sb.Append(s.Substring(m, mAfter + 1 - m));
                        consumed = mAfter + 1 - pos;
                        return true;
                    }
                }

                // A4. 灵气 / 剑意（跳过可选量词「点」「层」）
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

            // 形态 B：「攻+3」「加攻5」「灵气+1」「剑意+2」（防不再自动染色）
            string prefixColor = null;
            int prefixLen = 0;
            if (MatchesAt(s, pos, "灵气")) { prefixColor = ColorAnima; prefixLen = 2; }
            else if (MatchesAt(s, pos, "剑意")) { prefixColor = ColorJianYi; prefixLen = 2; }
            else if (s[pos] == '攻') { prefixColor = ColorAttack; prefixLen = 1; }

            if (prefixColor != null)
            {
                int p = pos + prefixLen;
                while (p < len && s[p] == ' ') p++;
                bool hasPlus = false;
                if (p < len && (s[p] == '+' || s[p] == '＋'))
                {
                    hasPlus = true;
                    p++;
                    while (p < len && s[p] == ' ') p++;
                }
                int numStart = p;
                while (p < len && IsDigit(s[p])) p++;
                if (p > numStart)
                {
                    // 避免小数拆染（如 攻1.5）
                    if (p < len && s[p] == '.' && p + 1 < len && IsDigit(s[p + 1]))
                        return false;
                    // 无显式加号时，排除「攻2次」「灵气1回合」这类计数/时效语境
                    if (!hasPlus && p < len && IsNonStatCounterChar(s[p]))
                        return false;

                    sb.Append(s.Substring(pos, numStart - pos));
                    AppendColored(sb, prefixColor, s.Substring(numStart, p - numStart));
                    consumed = p - pos;
                    return true;
                }
            }

            return false;
        }

        static bool IsNonStatCounterChar(char c)
        {
            return c == '次' || c == '回' || c == '轮' || c == '个' || c == '名' || c == '张' || c == '格';
        }

        static int FindSameLineClose(string s, int start, char openChar, char closeChar)
        {
            int len = s.Length;
            for (int j = start; j < len; j++)
            {
                char c = s[j];
                if (c == '\n' || c == '\r' || c == openChar) return -1;
                if (c == closeChar) return j;
            }
            return -1;
        }

        static int FindColorSeparator(string s)
        {
            int idxAscii = s.IndexOf(':');
            int idxFull = s.IndexOf('：');
            if (idxAscii < 0) return idxFull;
            if (idxFull < 0) return idxAscii;
            return idxAscii < idxFull ? idxAscii : idxFull;
        }

        static string ReplaceIgnoreCaseAsciiTag(string text, string pattern, string replacement)
        {
            if (string.IsNullOrEmpty(text) || string.IsNullOrEmpty(pattern)) return text;
            int idx = text.IndexOf(pattern, System.StringComparison.OrdinalIgnoreCase);
            if (idx < 0) return text;
            var sb = new StringBuilder(text.Length);
            int cur = 0;
            while (idx >= 0)
            {
                sb.Append(text, cur, idx - cur);
                sb.Append(replacement);
                cur = idx + pattern.Length;
                idx = text.IndexOf(pattern, cur, System.StringComparison.OrdinalIgnoreCase);
            }
            sb.Append(text, cur, text.Length - cur);
            return sb.ToString();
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

        static bool IsHexDigit(char c)
        {
            return (c >= '0' && c <= '9') || (c >= 'a' && c <= 'f') || (c >= 'A' && c <= 'F');
        }

        static char ToAsciiUpper(char c)
        {
            if (c >= 'a' && c <= 'z') return (char)(c - ('a' - 'A'));
            return c;
        }

        static string ToAsciiLower(string s)
        {
            bool hasUpper = false;
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                if (c >= 'A' && c <= 'Z') { hasUpper = true; break; }
            }
            if (!hasUpper) return s;
            var sb = new StringBuilder(s.Length);
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                if (c >= 'A' && c <= 'Z') sb.Append((char)(c + ('a' - 'A')));
                else sb.Append(c);
            }
            return sb.ToString();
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
