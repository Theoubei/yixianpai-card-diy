using System;
using System.IO;

namespace CardDiy.Core
{
    /// <summary>
    /// 100% 纯托管 C# RFC 1951 (DEFLATE) 解压器。
    /// 完全不依赖 System.IO.Compression.DeflateStream 与本地 zlib/MonoPosixHelper，
    /// 彻底解决 Unity IL2CPP 环境下 DeflateStream 缺失本地库导致自定义 PNG 无法解码的问题。
    /// </summary>
    public static class ManagedInflate
    {
        static readonly int[] LengthBase = new int[]
        {
            3, 4, 5, 6, 7, 8, 9, 10, 11, 13, 15, 17, 19, 23, 27, 31,
            35, 43, 51, 59, 67, 83, 99, 115, 131, 163, 195, 227, 258
        };

        static readonly int[] LengthExtra = new int[]
        {
            0, 0, 0, 0, 0, 0, 0, 0, 1, 1, 1, 1, 2, 2, 2, 2,
            3, 3, 3, 3, 4, 4, 4, 4, 5, 5, 5, 5, 0
        };

        static readonly int[] DistBase = new int[]
        {
            1, 2, 3, 4, 5, 7, 9, 13, 17, 25, 33, 49, 65, 97, 129, 193,
            257, 385, 513, 769, 1025, 1537, 2049, 3073, 4097, 6145, 8193, 12289, 16385, 24577
        };

        static readonly int[] DistExtra = new int[]
        {
            0, 0, 0, 0, 1, 1, 2, 2, 3, 3, 4, 4, 5, 5, 6, 6,
            7, 7, 8, 8, 9, 9, 10, 10, 11, 11, 12, 12, 13, 13
        };

        static readonly int[] CodeLenOrder = new int[]
        {
            16, 17, 18, 0, 8, 7, 9, 6, 10, 5, 11, 4, 12, 3, 13, 2, 14, 1, 15
        };

        sealed class BitReader
        {
            readonly byte[] _data;
            readonly int _end;
            int _bytePos;
            uint _bitBuf;
            int _bitCount;

            public BitReader(byte[] data, int offset, int length)
            {
                _data = data;
                _bytePos = offset;
                _end = offset + length;
            }

            public int ReadBits(int count)
            {
                while (_bitCount < count)
                {
                    if (_bytePos >= _end) throw new InvalidOperationException("压缩流意外结束");
                    _bitBuf |= ((uint)_data[_bytePos++]) << _bitCount;
                    _bitCount += 8;
                }
                int val = (int)(_bitBuf & ((1u << count) - 1u));
                _bitBuf >>= count;
                _bitCount -= count;
                return val;
            }

            public void AlignToByte()
            {
                _bitBuf = 0;
                _bitCount = 0;
            }

            public int ReadUInt16LE()
            {
                AlignToByte();
                if (_bytePos + 2 > _end) throw new InvalidOperationException("存储块头截断");
                int v = _data[_bytePos] | (_data[_bytePos + 1] << 8);
                _bytePos += 2;
                return v;
            }

            public void ReadBytes(byte[] dst, int dstOffset, int count)
            {
                AlignToByte();
                if (_bytePos + count > _end) throw new InvalidOperationException("存储块数据截断");
                Buffer.BlockCopy(_data, _bytePos, dst, dstOffset, count);
                _bytePos += count;
            }
        }

        sealed class HuffmanTree
        {
            const int MaxBits = 15;
            readonly int[] _counts = new int[MaxBits + 1];
            readonly int[] _symbols;

            public HuffmanTree(int[] codeLengths, int count)
            {
                for (int i = 0; i < count; i++)
                {
                    int len = codeLengths[i];
                    if (len < 0 || len > MaxBits) throw new InvalidOperationException("非法 Huffman 码长");
                    _counts[len]++;
                }
                _counts[0] = 0;

                int[] offsets = new int[MaxBits + 1];
                int total = 0;
                for (int bits = 1; bits <= MaxBits; bits++)
                {
                    offsets[bits] = total;
                    total += _counts[bits];
                }

                _symbols = new int[total > 0 ? total : 1];
                for (int sym = 0; sym < count; sym++)
                {
                    int len = codeLengths[sym];
                    if (len != 0)
                    {
                        _symbols[offsets[len]++] = sym;
                    }
                }
            }

            public int Decode(BitReader reader)
            {
                int code = 0;
                int first = 0;
                int index = 0;
                for (int len = 1; len <= MaxBits; len++)
                {
                    code |= reader.ReadBits(1);
                    int count = _counts[len];
                    if (code - count < first)
                        return _symbols[index + (code - first)];
                    index += count;
                    first += count;
                    first <<= 1;
                    code <<= 1;
                }
                throw new InvalidOperationException("无法解码的 Huffman 符号");
            }
        }

        static HuffmanTree _fixedLitLen;
        static HuffmanTree _fixedDist;

        static void EnsureFixedTrees()
        {
            if (_fixedLitLen != null) return;
            int[] lit = new int[288];
            for (int i = 0; i <= 143; i++) lit[i] = 8;
            for (int i = 144; i <= 255; i++) lit[i] = 9;
            for (int i = 256; i <= 279; i++) lit[i] = 7;
            for (int i = 280; i <= 287; i++) lit[i] = 8;
            _fixedLitLen = new HuffmanTree(lit, 288);

            int[] dist = new int[32];
            for (int i = 0; i < 32; i++) dist[i] = 5;
            _fixedDist = new HuffmanTree(dist, 32);
        }

        public static bool DecompressRaw(byte[] data, int offset, int length, out byte[] output, out string error)
        {
            output = null;
            error = null;
            try
            {
                EnsureFixedTrees();
                var reader = new BitReader(data, offset, length);
                byte[] outBuf = new byte[length * 4 > 4096 ? length * 4 : 4096];
                int outPos = 0;

                bool isFinal = false;
                while (!isFinal)
                {
                    isFinal = reader.ReadBits(1) == 1;
                    int btype = reader.ReadBits(2);
                    if (btype == 0)
                    {
                        int blockLen = reader.ReadUInt16LE();
                        int nlen = reader.ReadUInt16LE();
                        if (((blockLen ^ 0xFFFF) & 0xFFFF) != nlen)
                        {
                            error = "存储块校验不匹配";
                            return false;
                        }
                        EnsureCapacity(ref outBuf, outPos + blockLen);
                        reader.ReadBytes(outBuf, outPos, blockLen);
                        outPos += blockLen;
                    }
                    else if (btype == 1 || btype == 2)
                    {
                        HuffmanTree litTree;
                        HuffmanTree distTree;
                        if (btype == 1)
                        {
                            litTree = _fixedLitLen;
                            distTree = _fixedDist;
                        }
                        else
                        {
                            ReadDynamicTrees(reader, out litTree, out distTree);
                        }

                        while (true)
                        {
                            int sym = litTree.Decode(reader);
                            if (sym < 256)
                            {
                                EnsureCapacity(ref outBuf, outPos + 1);
                                outBuf[outPos++] = (byte)sym;
                            }
                            else if (sym == 256)
                            {
                                break;
                            }
                            else
                            {
                                int lenIdx = sym - 257;
                                if (lenIdx < 0 || lenIdx >= LengthBase.Length)
                                {
                                    error = "非法长度编码";
                                    return false;
                                }
                                int copyLen = LengthBase[lenIdx] + (LengthExtra[lenIdx] > 0 ? reader.ReadBits(LengthExtra[lenIdx]) : 0);
                                int distSym = distTree.Decode(reader);
                                if (distSym < 0 || distSym >= DistBase.Length)
                                {
                                    error = "非法距离编码";
                                    return false;
                                }
                                int dist = DistBase[distSym] + (DistExtra[distSym] > 0 ? reader.ReadBits(DistExtra[distSym]) : 0);
                                if (dist <= 0 || dist > outPos)
                                {
                                    error = "回溯距离越界";
                                    return false;
                                }
                                EnsureCapacity(ref outBuf, outPos + copyLen);
                                for (int k = 0; k < copyLen; k++)
                                {
                                    outBuf[outPos] = outBuf[outPos - dist];
                                    outPos++;
                                }
                            }
                        }
                    }
                    else
                    {
                        error = "非法的 DEFLATE 块类型 3";
                        return false;
                    }
                }

                output = new byte[outPos];
                Buffer.BlockCopy(outBuf, 0, output, 0, outPos);
                return true;
            }
            catch (Exception ex)
            {
                error = "Inflate 解压失败：" + ex.Message;
                return false;
            }
        }

        static void ReadDynamicTrees(BitReader reader, out HuffmanTree litTree, out HuffmanTree distTree)
        {
            int hlit = reader.ReadBits(5) + 257;
            int hdist = reader.ReadBits(5) + 1;
            int hclen = reader.ReadBits(4) + 4;

            int[] codeLenLens = new int[19];
            for (int i = 0; i < hclen; i++)
                codeLenLens[CodeLenOrder[i]] = reader.ReadBits(3);

            var codeLenTree = new HuffmanTree(codeLenLens, 19);
            int total = hlit + hdist;
            int[] allLens = new int[total];
            int idx = 0;
            while (idx < total)
            {
                int sym = codeLenTree.Decode(reader);
                if (sym < 16)
                {
                    allLens[idx++] = sym;
                }
                else if (sym == 16)
                {
                    if (idx == 0) throw new InvalidOperationException("动态树重复码前无符号");
                    int rep = reader.ReadBits(2) + 3;
                    int prev = allLens[idx - 1];
                    for (int r = 0; r < rep && idx < total; r++) allLens[idx++] = prev;
                }
                else if (sym == 17)
                {
                    int rep = reader.ReadBits(3) + 3;
                    for (int r = 0; r < rep && idx < total; r++) allLens[idx++] = 0;
                }
                else if (sym == 18)
                {
                    int rep = reader.ReadBits(7) + 11;
                    for (int r = 0; r < rep && idx < total; r++) allLens[idx++] = 0;
                }
                else
                {
                    throw new InvalidOperationException("非法动态树编码");
                }
            }

            int[] litLens = new int[hlit];
            for (int i = 0; i < hlit; i++) litLens[i] = allLens[i];
            int[] distLens = new int[hdist];
            for (int i = 0; i < hdist; i++) distLens[i] = allLens[hlit + i];

            litTree = new HuffmanTree(litLens, hlit);
            distTree = new HuffmanTree(distLens, hdist);
        }

        static void EnsureCapacity(ref byte[] buf, int needed)
        {
            if (needed <= buf.Length) return;
            int next = buf.Length * 2;
            while (next < needed) next *= 2;
            byte[] grown = new byte[next];
            Buffer.BlockCopy(buf, 0, grown, 0, buf.Length);
            buf = grown;
        }
    }
}
