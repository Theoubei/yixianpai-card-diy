using System;
using System.Globalization;
using System.IO;

namespace CardDiy.Core
{
    public sealed class PngDecodedImage
    {
        public int Width;
        public int Height;
        /// <summary>自顶向下 RGBA32 像素字节数组（长度 Width * Height * 4）。</summary>
        public byte[] Rgba;
    }

    /// <summary>
    /// 零外部依赖、100% ILRuntime 安全的纯 C# PNG 解码器（net40）。
    /// 支持灰度/RGB/索引色(PLTE+tRNS)/灰度+透明/RGBA，1/2/4/8/16 位深，非交错与 Adam7 交错，以及大图自动降采样。
    /// </summary>
    public static class PngDecoder
    {
        const int MaxSourceDimension = 4096;

        static readonly byte[] Signature = new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 };
        static readonly int[] Adam7StartX = new int[] { 0, 4, 0, 2, 0, 1, 0 };
        static readonly int[] Adam7StartY = new int[] { 0, 0, 4, 0, 2, 0, 1 };
        static readonly int[] Adam7StepX = new int[] { 8, 8, 4, 4, 2, 2, 1 };
        static readonly int[] Adam7StepY = new int[] { 8, 8, 8, 4, 4, 2, 2 };

        public static bool Decode(byte[] data, int maxOutputDimension, out PngDecodedImage image, out string error)
        {
            image = null;
            error = null;
            if (data == null || data.Length < 33)
            {
                error = "文件过小，不是有效的 PNG 图片";
                return false;
            }
            for (int i = 0; i < 8; i++)
            {
                if (data[i] != Signature[i])
                {
                    error = "不是 PNG 文件（当前仅内置 PNG 解码，请将 JPG/WebP 转为 PNG）";
                    return false;
                }
            }

            int width = 0;
            int height = 0;
            int bitDepth = 0;
            int colorType = 0;
            int interlace = 0;
            bool hasIhdr = false;
            byte[] palette = null;
            byte[] trns = null;

            using (var idatStream = new MemoryStream())
            {
                int pos = 8;
                while (pos + 12 <= data.Length)
                {
                    int chunkLen = ReadInt32BE(data, pos);
                    if (chunkLen < 0 || pos + 12 + chunkLen > data.Length)
                    {
                        error = "PNG 块长度损坏";
                        return false;
                    }
                    int typePos = pos + 4;
                    int dataPos = pos + 8;

                    if (MatchChunk(data, typePos, 'I', 'H', 'D', 'R'))
                    {
                        if (chunkLen < 13) { error = "IHDR 块无效"; return false; }
                        width = ReadInt32BE(data, dataPos);
                        height = ReadInt32BE(data, dataPos + 4);
                        bitDepth = data[dataPos + 8];
                        colorType = data[dataPos + 9];
                        int compression = data[dataPos + 10];
                        int filterMethod = data[dataPos + 11];
                        interlace = data[dataPos + 12];
                        if (width <= 0 || height <= 0 || width > MaxSourceDimension || height > MaxSourceDimension)
                        {
                            error = "PNG 尺寸超出支持范围（最大 4096x4096）";
                            return false;
                        }
                        if (compression != 0 || filterMethod != 0 || (interlace != 0 && interlace != 1))
                        {
                            error = "不支持的 PNG 压缩或交错方式";
                            return false;
                        }
                        hasIhdr = true;
                    }
                    else if (MatchChunk(data, typePos, 'P', 'L', 'T', 'E'))
                    {
                        palette = new byte[chunkLen];
                        Buffer.BlockCopy(data, dataPos, palette, 0, chunkLen);
                    }
                    else if (MatchChunk(data, typePos, 't', 'R', 'N', 'S'))
                    {
                        trns = new byte[chunkLen];
                        Buffer.BlockCopy(data, dataPos, trns, 0, chunkLen);
                    }
                    else if (MatchChunk(data, typePos, 'I', 'D', 'A', 'T'))
                    {
                        idatStream.Write(data, dataPos, chunkLen);
                    }
                    else if (MatchChunk(data, typePos, 'I', 'E', 'N', 'D'))
                    {
                        break;
                    }

                    pos += 12 + chunkLen;
                }

                if (!hasIhdr) { error = "缺少 PNG IHDR 块"; return false; }
                byte[] zlibData = idatStream.ToArray();
                if (zlibData.Length < 6) { error = "PNG 缺少图像数据"; return false; }

                byte[] raw;
                if (!DecompressZlib(zlibData, out raw, out error)) return false;

                int samplesPerPixel = GetSamplesPerPixel(colorType);
                if (samplesPerPixel == 0)
                {
                    error = "不支持的 PNG 色彩类型：" + colorType.ToString(CultureInfo.InvariantCulture);
                    return false;
                }
                if (bitDepth != 1 && bitDepth != 2 && bitDepth != 4 && bitDepth != 8 && bitDepth != 16)
                {
                    error = "不支持的 PNG 位深：" + bitDepth.ToString(CultureInfo.InvariantCulture);
                    return false;
                }

                byte[] rgba = new byte[width * height * 4];
                if (interlace == 0)
                {
                    if (!DecodePass(raw, 0, width, height, 0, 0, 1, 1, width, bitDepth, colorType, samplesPerPixel, palette, trns, rgba, out error))
                        return false;
                }
                else
                {
                    int offset = 0;
                    for (int pass = 0; pass < 7; pass++)
                    {
                        int pw = (width - Adam7StartX[pass] + Adam7StepX[pass] - 1) / Adam7StepX[pass];
                        int ph = (height - Adam7StartY[pass] + Adam7StepY[pass] - 1) / Adam7StepY[pass];
                        if (pw <= 0 || ph <= 0) continue;
                        int rowBytes = (pw * samplesPerPixel * bitDepth + 7) / 8;
                        if (!DecodePass(raw, offset, pw, ph, Adam7StartX[pass], Adam7StartY[pass], Adam7StepX[pass], Adam7StepY[pass], width, bitDepth, colorType, samplesPerPixel, palette, trns, rgba, out error))
                            return false;
                        offset += ph * (1 + rowBytes);
                    }
                }

                if (maxOutputDimension > 0 && (width > maxOutputDimension || height > maxOutputDimension))
                {
                    int newW;
                    int newH;
                    if (width >= height)
                    {
                        newW = maxOutputDimension;
                        newH = (int)(((long)height * maxOutputDimension) / width);
                    }
                    else
                    {
                        newH = maxOutputDimension;
                        newW = (int)(((long)width * maxOutputDimension) / height);
                    }
                    if (newW < 1) newW = 1;
                    if (newH < 1) newH = 1;
                    rgba = DownsampleBilinear(rgba, width, height, newW, newH);
                    width = newW;
                    height = newH;
                }

                image = new PngDecodedImage();
                image.Width = width;
                image.Height = height;
                image.Rgba = rgba;
                return true;
            }
        }

        static bool DecompressZlib(byte[] zlibData, out byte[] raw, out string error)
        {
            raw = null;
            error = null;
            int headerLen = 2;
            if ((zlibData[0] & 0x0F) != 8)
            {
                error = "不支持的 Zlib 压缩方法";
                return false;
            }
            if ((zlibData[1] & 0x20) != 0) headerLen += 4; // FDICT
            int payloadLen = zlibData.Length - headerLen - 4;
            if (payloadLen <= 0)
            {
                error = "Zlib 数据截断";
                return false;
            }

            return ManagedInflate.DecompressRaw(zlibData, headerLen, payloadLen, out raw, out error);
        }

        static bool DecodePass(
            byte[] raw,
            int offset,
            int passW,
            int passH,
            int startX,
            int startY,
            int stepX,
            int stepY,
            int fullW,
            int bitDepth,
            int colorType,
            int samplesPerPixel,
            byte[] palette,
            byte[] trns,
            byte[] rgba,
            out string error)
        {
            error = null;
            int bpp = (samplesPerPixel * bitDepth + 7) / 8;
            int rowBytes = (passW * samplesPerPixel * bitDepth + 7) / 8;
            if (offset + passH * (1 + rowBytes) > raw.Length)
            {
                error = "PNG 像素流不完整";
                return false;
            }

            byte[] prevRow = new byte[rowBytes];
            byte[] curRow = new byte[rowBytes];

            int pos = offset;
            for (int y = 0; y < passH; y++)
            {
                byte filter = raw[pos++];
                if (!UnfilterRow(filter, raw, pos, curRow, prevRow, rowBytes, bpp, out error))
                    return false;
                pos += rowBytes;

                int dstY = startY + y * stepY;
                WriteRowPixels(curRow, passW, dstY, startX, stepX, fullW, bitDepth, colorType, palette, trns, rgba);

                byte[] tmp = prevRow;
                prevRow = curRow;
                curRow = tmp;
            }
            return true;
        }

        static bool UnfilterRow(byte filter, byte[] src, int srcOffset, byte[] cur, byte[] prev, int rowBytes, int bpp, out string error)
        {
            error = null;
            if (filter == 0)
            {
                Buffer.BlockCopy(src, srcOffset, cur, 0, rowBytes);
                return true;
            }
            if (filter == 1)
            {
                for (int i = 0; i < rowBytes; i++)
                {
                    int left = i >= bpp ? cur[i - bpp] : 0;
                    cur[i] = (byte)((src[srcOffset + i] + left) & 0xFF);
                }
                return true;
            }
            if (filter == 2)
            {
                for (int i = 0; i < rowBytes; i++)
                {
                    cur[i] = (byte)((src[srcOffset + i] + prev[i]) & 0xFF);
                }
                return true;
            }
            if (filter == 3)
            {
                for (int i = 0; i < rowBytes; i++)
                {
                    int left = i >= bpp ? cur[i - bpp] : 0;
                    int up = prev[i];
                    cur[i] = (byte)((src[srcOffset + i] + ((left + up) >> 1)) & 0xFF);
                }
                return true;
            }
            if (filter == 4)
            {
                for (int i = 0; i < rowBytes; i++)
                {
                    int a = i >= bpp ? cur[i - bpp] : 0;
                    int b = prev[i];
                    int c = i >= bpp ? prev[i - bpp] : 0;
                    cur[i] = (byte)((src[srcOffset + i] + Paeth(a, b, c)) & 0xFF);
                }
                return true;
            }

            error = "未知 PNG 滤镜类型：" + ((int)filter).ToString(CultureInfo.InvariantCulture);
            return false;
        }

        static int Paeth(int a, int b, int c)
        {
            int p = a + b - c;
            int pa = p - a; if (pa < 0) pa = -pa;
            int pb = p - b; if (pb < 0) pb = -pb;
            int pc = p - c; if (pc < 0) pc = -pc;
            if (pa <= pb && pa <= pc) return a;
            if (pb <= pc) return b;
            return c;
        }

        static void WriteRowPixels(
            byte[] row,
            int passW,
            int dstY,
            int startX,
            int stepX,
            int fullW,
            int bitDepth,
            int colorType,
            byte[] palette,
            byte[] trns,
            byte[] rgba)
        {
            int rowBase = dstY * fullW;
            if (colorType == 6 && bitDepth == 8)
            {
                for (int x = 0; x < passW; x++)
                {
                    int si = x * 4;
                    int di = (rowBase + startX + x * stepX) * 4;
                    rgba[di] = row[si];
                    rgba[di + 1] = row[si + 1];
                    rgba[di + 2] = row[si + 2];
                    rgba[di + 3] = row[si + 3];
                }
                return;
            }
            if (colorType == 2 && bitDepth == 8)
            {
                bool hasKey = trns != null && trns.Length >= 6;
                int kr = hasKey ? trns[1] : -1;
                int kg = hasKey ? trns[3] : -1;
                int kb = hasKey ? trns[5] : -1;
                for (int x = 0; x < passW; x++)
                {
                    int si = x * 3;
                    byte r = row[si];
                    byte g = row[si + 1];
                    byte b = row[si + 2];
                    byte a = (hasKey && r == kr && g == kg && b == kb) ? (byte)0 : (byte)255;
                    int di = (rowBase + startX + x * stepX) * 4;
                    rgba[di] = r;
                    rgba[di + 1] = g;
                    rgba[di + 2] = b;
                    rgba[di + 3] = a;
                }
                return;
            }
            if (colorType == 3)
            {
                int palCount = palette == null ? 0 : palette.Length / 3;
                for (int x = 0; x < passW; x++)
                {
                    int idx = ReadSubByteSample(row, x, bitDepth);
                    byte r = 0, g = 0, b = 0, a = 255;
                    if (idx < palCount)
                    {
                        r = palette[idx * 3];
                        g = palette[idx * 3 + 1];
                        b = palette[idx * 3 + 2];
                    }
                    if (trns != null && idx < trns.Length) a = trns[idx];
                    int di = (rowBase + startX + x * stepX) * 4;
                    rgba[di] = r;
                    rgba[di + 1] = g;
                    rgba[di + 2] = b;
                    rgba[di + 3] = a;
                }
                return;
            }
            if (colorType == 0)
            {
                int maxVal = (1 << bitDepth) - 1;
                int key = (trns != null && trns.Length >= 2) ? ((trns[0] << 8) | trns[1]) : -1;
                for (int x = 0; x < passW; x++)
                {
                    int rawVal = bitDepth == 16 ? ((row[x * 2] << 8) | row[x * 2 + 1]) : ReadSubByteSample(row, x, bitDepth);
                    byte gray = bitDepth == 16 ? row[x * 2] : (byte)((rawVal * 255) / maxVal);
                    byte a = (key >= 0 && rawVal == key) ? (byte)0 : (byte)255;
                    int di = (rowBase + startX + x * stepX) * 4;
                    rgba[di] = gray;
                    rgba[di + 1] = gray;
                    rgba[di + 2] = gray;
                    rgba[di + 3] = a;
                }
                return;
            }
            if (colorType == 4)
            {
                int step = bitDepth == 16 ? 4 : 2;
                int alphaOffset = bitDepth == 16 ? 2 : 1;
                for (int x = 0; x < passW; x++)
                {
                    int si = x * step;
                    byte gray = row[si];
                    byte a = row[si + alphaOffset];
                    int di = (rowBase + startX + x * stepX) * 4;
                    rgba[di] = gray;
                    rgba[di + 1] = gray;
                    rgba[di + 2] = gray;
                    rgba[di + 3] = a;
                }
                return;
            }
            if (colorType == 6 && bitDepth == 16)
            {
                for (int x = 0; x < passW; x++)
                {
                    int si = x * 8;
                    int di = (rowBase + startX + x * stepX) * 4;
                    rgba[di] = row[si];
                    rgba[di + 1] = row[si + 2];
                    rgba[di + 2] = row[si + 4];
                    rgba[di + 3] = row[si + 6];
                }
                return;
            }
            if (colorType == 2 && bitDepth == 16)
            {
                for (int x = 0; x < passW; x++)
                {
                    int si = x * 6;
                    int di = (rowBase + startX + x * stepX) * 4;
                    rgba[di] = row[si];
                    rgba[di + 1] = row[si + 2];
                    rgba[di + 2] = row[si + 4];
                    rgba[di + 3] = 255;
                }
            }
        }

        static int ReadSubByteSample(byte[] row, int x, int bitDepth)
        {
            if (bitDepth == 8) return row[x];
            int perByte = 8 / bitDepth;
            int byteIdx = x / perByte;
            int bitOffset = 8 - bitDepth - (x % perByte) * bitDepth;
            int mask = (1 << bitDepth) - 1;
            return (row[byteIdx] >> bitOffset) & mask;
        }

        static byte[] DownsampleBilinear(byte[] src, int srcW, int srcH, int dstW, int dstH)
        {
            byte[] dst = new byte[dstW * dstH * 4];
            float scaleX = (float)srcW / (float)dstW;
            float scaleY = (float)srcH / (float)dstH;
            for (int y = 0; y < dstH; y++)
            {
                float sy = (y + 0.5f) * scaleY - 0.5f;
                int y0 = (int)Math.Floor(sy);
                if (y0 < 0) y0 = 0;
                int y1 = y0 + 1;
                if (y1 >= srcH) y1 = srcH - 1;
                float fy = sy - y0;
                if (fy < 0f) fy = 0f;

                for (int x = 0; x < dstW; x++)
                {
                    float sx = (x + 0.5f) * scaleX - 0.5f;
                    int x0 = (int)Math.Floor(sx);
                    if (x0 < 0) x0 = 0;
                    int x1 = x0 + 1;
                    if (x1 >= srcW) x1 = srcW - 1;
                    float fx = sx - x0;
                    if (fx < 0f) fx = 0f;

                    int i00 = (y0 * srcW + x0) * 4;
                    int i10 = (y0 * srcW + x1) * 4;
                    int i01 = (y1 * srcW + x0) * 4;
                    int i11 = (y1 * srcW + x1) * 4;
                    int di = (y * dstW + x) * 4;

                    float w00 = (1f - fx) * (1f - fy);
                    float w10 = fx * (1f - fy);
                    float w01 = (1f - fx) * fy;
                    float w11 = fx * fy;

                    for (int c = 0; c < 4; c++)
                    {
                        float v = src[i00 + c] * w00 + src[i10 + c] * w10 + src[i01 + c] * w01 + src[i11 + c] * w11;
                        int iv = (int)(v + 0.5f);
                        if (iv < 0) iv = 0;
                        if (iv > 255) iv = 255;
                        dst[di + c] = (byte)iv;
                    }
                }
            }
            return dst;
        }

        static int GetSamplesPerPixel(int colorType)
        {
            switch (colorType)
            {
                case 0: return 1;
                case 2: return 3;
                case 3: return 1;
                case 4: return 2;
                case 6: return 4;
                default: return 0;
            }
        }

        static int ReadInt32BE(byte[] data, int pos)
        {
            return (data[pos] << 24) | (data[pos + 1] << 16) | (data[pos + 2] << 8) | data[pos + 3];
        }

        static bool MatchChunk(byte[] data, int pos, char a, char b, char c, char d)
        {
            return data[pos] == (byte)a && data[pos + 1] == (byte)b && data[pos + 2] == (byte)c && data[pos + 3] == (byte)d;
        }
    }
}
