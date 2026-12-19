import base64
import os
import sys

here = os.path.dirname(os.path.abspath(__file__))
html_path = os.path.join(here, "studio", "index.html")
out_path = os.path.join(here, "src", "Game", "StudioHtmlAsset.cs")

with open(html_path, "rb") as f:
    raw = f.read()

b64 = base64.b64encode(raw).decode("ascii")
chunk_size = 120
chunks = [b64[i:i + chunk_size] for i in range(0, len(b64), chunk_size)]

lines = [
    "#if YX_GAME",
    "using System;",
    "using System.Text;",
    "",
    "namespace CardDiy.Game",
    "{",
    "    /// <summary>",
    "    /// 自动生成的内嵌独立工作台前端资源（源：studio/index.html）。",
    "    /// 懒解码并缓存为 UTF-8 字节数组，严格遵循 ILRuntime 静态构造函数约束。",
    "    /// </summary>",
    "    public static class StudioHtmlAsset",
    "    {",
    "        static byte[] _cachedBytes;",
    "",
    "        public static byte[] GetUtf8Bytes()",
    "        {",
    "            if (_cachedBytes != null) return _cachedBytes;",
    "            var sb = new StringBuilder(" + str(len(b64) + 16) + ");",
]

for ch in chunks:
    lines.append('            sb.Append("' + ch + '");')

lines.extend([
    "            _cachedBytes = Convert.FromBase64String(sb.ToString());",
    "            return _cachedBytes;",
    "        }",
    "    }",
    "}",
    "#endif",
    "",
])

with open(out_path, "w", encoding="utf-8", newline="\n") as f:
    f.write("\n".join(lines))

print(f"Embedded {html_path} ({len(raw)} bytes) -> {out_path} ({len(chunks)} chunks)")
