import os
import re
import zlib

here = os.path.dirname(os.path.abspath(__file__))
html_path = os.path.join(here, "studio", "index.html")
out_path = os.path.join(here, "src", "Game", "StudioHtmlAsset.cs")


def minify_css(css):
    css = re.sub(r"/\*[\s\S]*?\*/", "", css)
    css = re.sub(r"\s+", " ", css).strip()
    css = re.sub(r"\s*([{}:;,>])\s*", r"\1", css)
    css = css.replace(";}", "}")
    return css


def minify_js(js):
    """ASI-safe, string/template/regex-aware JS minifier (no external deps)."""
    out = []
    n = len(js)
    i = 0
    prev_sig = ""
    prev_word = ""
    regex_prev_words = {
        "return", "case", "throw", "in", "of", "typeof", "void",
        "delete", "do", "else", "new", "yield", "await",
    }
    regex_prev_chars = set("([{:;,=!?&|+-*%^~<>\n")

    def append_ws(ch):
        if not out:
            return
        last = out[-1]
        if ch == "\n":
            while out and out[-1] in (" ", "\t"):
                out.pop()
            if out and out[-1] != "\n":
                out.append("\n")
        else:
            if last not in (" ", "\t", "\n"):
                out.append(" ")

    def trim_space_before():
        while out and out[-1] in (" ", "\t"):
            out.pop()

    while i < n:
        ch = js[i]

        # Single / double quoted string
        if ch in ("'", '"'):
            q = ch
            j = i + 1
            while j < n:
                if js[j] == "\\":
                    j += 2
                    continue
                if js[j] == q:
                    j += 1
                    break
                j += 1
            out.append(js[i:j])
            prev_sig = q
            prev_word = ""
            i = j
            continue

        # Template literal (preserve verbatim including ${...})
        if ch == "`":
            j = i + 1
            depth = 0
            while j < n:
                c2 = js[j]
                if c2 == "\\":
                    j += 2
                    continue
                if c2 == "$" and j + 1 < n and js[j + 1] == "{":
                    depth += 1
                    j += 2
                    continue
                if depth > 0:
                    if c2 == "{":
                        depth += 1
                    elif c2 == "}":
                        depth -= 1
                    j += 1
                    continue
                if c2 == "`":
                    j += 1
                    break
                j += 1
            out.append(js[i:j])
            prev_sig = "`"
            prev_word = ""
            i = j
            continue

        # Line comment //
        if ch == "/" and i + 1 < n and js[i + 1] == "/":
            j = i + 2
            while j < n and js[j] != "\n":
                j += 1
            if j < n:
                append_ws("\n")
                i = j + 1
            else:
                i = j
            continue

        # Block comment /* ... */
        if ch == "/" and i + 1 < n and js[i + 1] == "*":
            end = js.find("*/", i + 2)
            if end < 0:
                break
            has_nl = "\n" in js[i + 2:end]
            append_ws("\n" if has_nl else " ")
            i = end + 2
            continue

        # Regex literal
        if ch == "/" and (
            prev_sig == ""
            or prev_sig in regex_prev_chars
            or prev_word in regex_prev_words
        ):
            j = i + 1
            in_cls = False
            while j < n:
                c2 = js[j]
                if c2 == "\\":
                    j += 2
                    continue
                if c2 == "[":
                    in_cls = True
                elif c2 == "]":
                    in_cls = False
                elif c2 == "/" and not in_cls:
                    j += 1
                    while j < n and js[j].isalpha():
                        j += 1
                    break
                j += 1
            out.append(js[i:j])
            prev_sig = "/"
            prev_word = ""
            i = j
            continue

        # Whitespace
        if ch in (" ", "\t", "\r", "\n"):
            has_nl = ch == "\n"
            j = i + 1
            while j < n and js[j] in (" ", "\t", "\r", "\n"):
                if js[j] == "\n":
                    has_nl = True
                j += 1
            append_ws("\n" if has_nl else " ")
            i = j
            continue

        # Identifier / keyword
        if ch.isalpha() or ch in ("_", "$"):
            j = i + 1
            while j < n and (js[j].isalnum() or js[j] in ("_", "$")):
                j += 1
            word = js[i:j]
            out.append(word)
            prev_sig = word[-1]
            prev_word = word
            i = j
            continue

        # Safe space trimming around unambiguous punctuation & binary operators
        # (intentionally excludes + - / to avoid a + +b or regex hazards)
        if ch in ("{", "}", "(", ")", "[", "]", ";", ",", "=", "?", ":", "<", ">", "*", "&", "|", "!"):
            # Do not collapse whitespace before unary ! after identifier (e.g. return !x)
            if ch == "!" and prev_word:
                out.append(ch)
                j = i + 1
                while j < n and js[j] in (" ", "\t"):
                    j += 1
                prev_sig = ch
                prev_word = ""
                i = j
                continue
            trim_space_before()
            # Consume multi-char operator token (===, !==, <=, >=, &&, ||, =>, ==, !=, +=, etc.)
            j = i + 1
            while j < n and js[j] in ("=", ">", "&", "|"):
                j += 1
            tok = js[i:j]
            out.append(tok)
            while j < n and js[j] in (" ", "\t"):
                j += 1
            prev_sig = tok[-1]
            prev_word = ""
            i = j
            continue

        out.append(ch)
        prev_sig = ch
        prev_word = ""
        i += 1

    # Remove blank lines and trailing whitespace
    lines = [ln.strip() for ln in "".join(out).split("\n")]
    return "\n".join(ln for ln in lines if ln)


def minify_html(html):
    # Extract <style> and <script> blocks first
    styles = []
    scripts = []

    def repl_style(m):
        idx = len(styles)
        styles.append("<style>" + minify_css(m.group(1)) + "</style>")
        return f"\x00STYLE{idx}\x00"

    def repl_script(m):
        idx = len(scripts)
        scripts.append("<script>" + minify_js(m.group(1)) + "</script>")
        return f"\x00SCRIPT{idx}\x00"

    work = re.sub(r"<style>([\s\S]*?)</style>", repl_style, html, flags=re.IGNORECASE)
    work = re.sub(r"<script>([\s\S]*?)</script>", repl_script, work, flags=re.IGNORECASE)
    work = re.sub(r"<!--[\s\S]*?-->", "", work)
    # Collapse inter-line indentation between tags while keeping inline spaces inside text
    work = re.sub(r">[ \t]*\r?\n[ \t]*<", "><", work)
    work = re.sub(r"\r?\n[ \t]+", " ", work)
    work = re.sub(r"[ \t]{2,}", " ", work)
    work = work.strip()

    for idx, s in enumerate(styles):
        work = work.replace(f"\x00STYLE{idx}\x00", s)
    for idx, s in enumerate(scripts):
        work = work.replace(f"\x00SCRIPT{idx}\x00", s)
    return work


with open(html_path, "r", encoding="utf-8") as f:
    src_html = f.read()

min_html = minify_html(src_html)
min_bytes = min_html.encode("utf-8")

co = zlib.compressobj(level=9, method=zlib.DEFLATED, wbits=-15)
comp_bytes = co.compress(min_bytes) + co.flush()

# Sanity check decompression round-trip in Python immediately
decompressed = zlib.decompress(comp_bytes, -15)
assert decompressed == min_bytes, "Deflate round-trip mismatch!"

# Format compressed byte array compactly (32 bytes per line)
rows = []
per_line = 32
for off in range(0, len(comp_bytes), per_line):
    chunk = comp_bytes[off:off + per_line]
    rows.append("                " + ",".join(str(b) for b in chunk) + ",")

lines = [
    "#if YX_GAME",
    "using System;",
    "using CardDiy.Core;",
    "",
    "namespace CardDiy.Game",
    "{",
    "    /// <summary>",
    "    /// 自动生成的压缩内嵌独立工作台前端资源（源：studio/index.html，经安全压缩与 Raw DEFLATE-9 打包）。",
    "    /// 首次访问时经纯托管 ManagedInflate 解压并缓存，无静态构造函数、零 Base64/UTF-16 膨胀。",
    "    /// </summary>",
    "    public static class StudioHtmlAsset",
    "    {",
    "        static byte[] _cachedBytes;",
    "",
    "        public static byte[] GetUtf8Bytes()",
    "        {",
    "            if (_cachedBytes != null) return _cachedBytes;",
    "            byte[] compressed = new byte[]",
    "            {",
]
lines.extend(rows)
lines.extend([
    "            };",
    "            byte[] raw;",
    "            string err;",
    "            if (!ManagedInflate.DecompressRaw(compressed, 0, compressed.Length, out raw, out err) || raw == null)",
    "                throw new InvalidOperationException(\"解包内置工作台失败：\" + (err ?? \"unknown\"));",
    "            _cachedBytes = raw;",
    "            return _cachedBytes;",
    "        }",
    "    }",
    "}",
    "#endif",
    "",
])

with open(out_path, "w", encoding="utf-8", newline="\n") as f:
    f.write("\n".join(lines))

print(
    f"Embedded {html_path}: src={len(src_html.encode('utf-8'))}B -> min={len(min_bytes)}B -> deflate9={len(comp_bytes)}B -> {out_path}"
)
