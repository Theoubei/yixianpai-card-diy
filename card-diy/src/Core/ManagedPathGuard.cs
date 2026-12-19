using System;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace CardDiy.Core
{
    /// <summary>
    /// 本地工作台 HTTP 桥接与托管图片路径的安全校验器（纯 Core，可在 TestHost 中独立单测）：
    ///   - 严格将图片读取限制在 Images/ 目录内的 .png 文件（拒绝绝对路径、..、子路径与非 .png 扩展名）；
    ///   - 严格校验 Host 为 127.0.0.1:<port>（防 DNS rebinding）；
    ///   - 严格校验跨源 Origin 头；
    ///   - 生成高熵随机会话令牌并以常量时间比对。
    /// </summary>
    public static class ManagedPathGuard
    {
        const string HexChars = "0123456789abcdef";

        public static bool TryResolveManagedPngPath(
            string imagesDir,
            string rawFileName,
            out string fullPath,
            out string normalizedName,
            out string error)
        {
            fullPath = null;
            normalizedName = null;
            error = null;

            if (string.IsNullOrEmpty(imagesDir))
            {
                error = "托管图片目录未初始化";
                return false;
            }

            if (string.IsNullOrEmpty(rawFileName))
            {
                error = "未指定图片文件名";
                return false;
            }

            string clean = StripQuotesAndTrim(rawFileName);
            if (clean.Length == 0)
            {
                error = "图片文件名不能为空";
                return false;
            }

            for (int i = 0; i < clean.Length; i++)
            {
                char c = clean[i];
                if (c < 32
                    || c == '/'
                    || c == '\\'
                    || c == ':'
                    || c == '*'
                    || c == '?'
                    || c == '<'
                    || c == '>'
                    || c == '|'
                    || c == (char)65340  // 全角 ＼
                    || c == (char)65295  // 全角 ／
                    || c == (char)65306) // 全角 ：
                {
                    error = "仅允许使用 Images/ 目录内的 .png 文件名，禁止包含路径或非法字符";
                    return false;
                }
            }

            if (clean.IndexOf("..", StringComparison.Ordinal) >= 0 || Path.IsPathRooted(clean))
            {
                error = "禁止使用绝对路径或上级目录跳转（..）";
                return false;
            }

            if (clean.Length <= 4 || !clean.EndsWith(".png", StringComparison.OrdinalIgnoreCase))
            {
                error = "仅允许读取 .png 格式的托管图片";
                return false;
            }

            try
            {
                string rootFull = Path.GetFullPath(imagesDir);
                string sep = Path.DirectorySeparatorChar == '/' ? "/" : "\\";
                if (!rootFull.EndsWith(sep, StringComparison.Ordinal))
                    rootFull = rootFull + sep;

                string candidateFull = Path.GetFullPath(Path.Combine(rootFull, clean));
                if (!candidateFull.StartsWith(rootFull, StringComparison.OrdinalIgnoreCase))
                {
                    error = "目标路径超出 Images/ 托管目录范围";
                    return false;
                }

                // 二次确认文件名位于 Images/ 根目录内而非嵌套子目录
                string relative = candidateFull.Substring(rootFull.Length);
                if (relative.IndexOf('/') >= 0 || relative.IndexOf('\\') >= 0 || relative.Length == 0)
                {
                    error = "仅允许访问 Images/ 根目录内的 .png 文件";
                    return false;
                }

                fullPath = candidateFull;
                normalizedName = clean;
                return true;
            }
            catch (Exception ex)
            {
                error = "非法图片路径：" + ex.Message;
                return false;
            }
        }

        public static bool IsValidLoopbackHost(string hostHeader, int port)
        {
            if (string.IsNullOrEmpty(hostHeader) || port <= 0) return false;
            string expected = "127.0.0.1:" + port.ToString(CultureInfo.InvariantCulture);
            return string.Equals(hostHeader.Trim(), expected, StringComparison.OrdinalIgnoreCase);
        }

        public static bool IsAllowedSameOrigin(string originHeader, int port)
        {
            if (string.IsNullOrEmpty(originHeader)) return true;
            if (port <= 0) return false;
            string expected = "http://127.0.0.1:" + port.ToString(CultureInfo.InvariantCulture);
            return string.Equals(originHeader.Trim(), expected, StringComparison.OrdinalIgnoreCase);
        }

        public static bool FixedTimeEquals(string expected, string actual)
        {
            if (string.IsNullOrEmpty(expected) || string.IsNullOrEmpty(actual)) return false;
            if (expected.Length != actual.Length) return false;
            int diff = 0;
            for (int i = 0; i < expected.Length; i++)
            {
                diff |= (expected[i] ^ actual[i]);
            }
            return diff == 0;
        }

        public static bool IsValidGifHeader(byte[] bytes)
        {
            if (bytes == null || bytes.Length < 6) return false;
            if (bytes[0] != (byte)'G' || bytes[1] != (byte)'I' || bytes[2] != (byte)'F' || bytes[3] != (byte)'8')
                return false;
            return (bytes[4] == (byte)'9' || bytes[4] == (byte)'7') && bytes[5] == (byte)'a';
        }

        public static string GenerateSessionTokenHex()
        {
            try
            {
                byte[] buf = new byte[24];
                RandomNumberGenerator rng = RandomNumberGenerator.Create();
                if (rng != null)
                {
                    rng.GetBytes(buf);
                }
                else
                {
                    return Guid.NewGuid().ToString("N") + Guid.NewGuid().ToString("N");
                }
                var sb = new StringBuilder(buf.Length * 2);
                for (int i = 0; i < buf.Length; i++)
                {
                    byte b = buf[i];
                    sb.Append(HexChars[(b >> 4) & 0x0F]);
                    sb.Append(HexChars[b & 0x0F]);
                }
                return sb.ToString();
            }
            catch (Exception)
            {
                return Guid.NewGuid().ToString("N") + Guid.NewGuid().ToString("N");
            }
        }

        static string StripQuotesAndTrim(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return "";
            var sb = new StringBuilder(raw.Length);
            for (int i = 0; i < raw.Length; i++)
            {
                char c = raw[i];
                if (c == '"' || c == (char)8220 || c == (char)8221) continue;
                sb.Append(c);
            }
            return sb.ToString().Trim();
        }
    }
}
