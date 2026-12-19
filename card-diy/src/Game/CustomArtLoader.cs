#if YX_GAME
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using CardDiy.Core;
using UnityEngine;

namespace CardDiy.Game
{
    /// <summary>
    /// 本地自定义 PNG 立绘加载器与纹理缓存（基于纯 C# PngDecoder + Texture2D.SetPixels32）。
    /// 不依赖可能被 IL2CPP 裁剪的 ImageConversion.LoadImage，自动将超大图降采样至 1024px 以内。
    /// </summary>
    public sealed class CustomArtLoader
    {
        const int MaxDecodedDimension = 1024;
        const int MaxCacheEntries = 16;

        sealed class CacheEntry
        {
            public string Key;
            public Texture2D Texture;
            public Sprite Sprite;
        }

        readonly string _exportFolderName;
        readonly List<CacheEntry> _cache = new List<CacheEntry>();

        public CustomArtLoader(string exportFolderName)
        {
            _exportFolderName = exportFolderName;
        }

        public bool TryLoadSprite(string pathOrFileName, out Sprite sprite, out string error)
        {
            sprite = null;
            error = null;
            if (string.IsNullOrEmpty(pathOrFileName))
            {
                error = "未指定图片路径";
                return false;
            }

            string fullPath;
            string normName;
            string resolveErr;
            if (!DiyFileStorage.TryResolveManagedImagePath(_exportFolderName, pathOrFileName, out fullPath, out normName, out resolveErr))
            {
                error = (resolveErr ?? "非法图片路径") + "（已回退原版立绘）";
                return false;
            }
            if (!File.Exists(fullPath))
            {
                error = "找不到图片：" + normName + "（已回退原版立绘）";
                return false;
            }

            long ticks = DiyFileStorage.GetFileLastWriteTicks(fullPath);
            string cacheKey = ticks > 0L
                ? (fullPath + "|" + ticks.ToString(CultureInfo.InvariantCulture))
                : fullPath;

            for (int i = 0; i < _cache.Count; i++)
            {
                if (string.Equals(_cache[i].Key, cacheKey, StringComparison.OrdinalIgnoreCase) && _cache[i].Sprite != null)
                {
                    sprite = _cache[i].Sprite;
                    return true;
                }
            }

            byte[] bytes;
            try
            {
                bytes = File.ReadAllBytes(fullPath);
            }
            catch (Exception ex)
            {
                error = "读取图片失败：" + ex.Message;
                return false;
            }

            PngDecodedImage decoded;
            if (!PngDecoder.Decode(bytes, MaxDecodedDimension, out decoded, out error))
            {
                return false;
            }

            int w = decoded.Width;
            int h = decoded.Height;
            Color32[] pixels = new Color32[w * h];
            byte[] rgba = decoded.Rgba;
            // PNG 为自顶向下，Unity Texture2D 为自底向上，翻转 Y 轴
            for (int y = 0; y < h; y++)
            {
                int srcRow = (h - 1 - y) * w;
                int dstRow = y * w;
                for (int x = 0; x < w; x++)
                {
                    int si = (srcRow + x) * 4;
                    pixels[dstRow + x] = new Color32(rgba[si], rgba[si + 1], rgba[si + 2], rgba[si + 3]);
                }
            }

            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.filterMode = FilterMode.Bilinear;
            tex.SetPixels32(pixels);
            tex.Apply(false, false);

            Sprite created = Sprite.Create(tex, new Rect(0f, 0f, w, h), new Vector2(0.5f, 0.5f), 100f);

            // 维护有界缓存，避免显存泄漏
            if (_cache.Count >= MaxCacheEntries)
            {
                CacheEntry oldest = _cache[0];
                _cache.RemoveAt(0);
                DestroyEntry(oldest);
            }

            var entry = new CacheEntry();
            entry.Key = cacheKey;
            entry.Texture = tex;
            entry.Sprite = created;
            _cache.Add(entry);

            sprite = created;
            return true;
        }

        public void DisposeAll()
        {
            for (int i = 0; i < _cache.Count; i++)
            {
                DestroyEntry(_cache[i]);
            }
            _cache.Clear();
        }

        static void DestroyEntry(CacheEntry entry)
        {
            if (entry == null) return;
            if (entry.Sprite != null)
            {
                try { UnityEngine.Object.Destroy(entry.Sprite); } catch (Exception) { }
            }
            if (entry.Texture != null)
            {
                try { UnityEngine.Object.Destroy(entry.Texture); } catch (Exception) { }
            }
        }
    }
}
#endif
