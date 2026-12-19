#if YX_GAME
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using CardDiy.Core;
using UnityEngine;

namespace CardDiy.Game
{
    /// <summary>
    /// 本地目录与文件管理（基于游戏热更域已绑定的 System.IO 与 Application.OpenURL）：
    ///   - <CardDiy>/              ：JSON 单卡/卡包导入导出
    ///   - <CardDiy>/Images/       ：本地自定义 PNG 立绘托管目录
    ///   - <CardDiy>/Exports/      ：高清透明卡面 PNG / 动效 GIF 导出目录
    ///   - <CardDiy>/Exports/Art/  ：纯净原版立绘 PNG 导出目录
    /// </summary>
    public static class DiyFileStorage
    {
        public static string ResolveRootDirectory(string folderName)
        {
            string clean = string.IsNullOrEmpty(folderName) ? "CardDiy" : folderName.Trim();
            if (Path.IsPathRooted(clean)) return clean;
            string baseDir = Application.persistentDataPath;
            if (string.IsNullOrEmpty(baseDir)) baseDir = ".";
            return Path.Combine(baseDir, clean);
        }

        public static string ResolveImagesDirectory(string folderName)
        {
            return Path.Combine(ResolveRootDirectory(folderName), "Images");
        }

        public static string ResolveExportsDirectory(string folderName)
        {
            return Path.Combine(ResolveRootDirectory(folderName), "Exports");
        }

        public static string ResolveArtExportsDirectory(string folderName)
        {
            return Path.Combine(ResolveExportsDirectory(folderName), "Art");
        }

        public static void EnsureWorkspaceDirectories(string folderName)
        {
            try
            {
                string root = ResolveRootDirectory(folderName);
                string imgs = ResolveImagesDirectory(folderName);
                string exps = ResolveExportsDirectory(folderName);
                string art = ResolveArtExportsDirectory(folderName);
                if (!Directory.Exists(root)) Directory.CreateDirectory(root);
                if (!Directory.Exists(imgs)) Directory.CreateDirectory(imgs);
                if (!Directory.Exists(exps)) Directory.CreateDirectory(exps);
                if (!Directory.Exists(art)) Directory.CreateDirectory(art);
            }
            catch (Exception) { }
        }

        /// <summary>
        /// 规整用户手动输入的路径：将中文输入法常见的全角斜杠/冒号/引号转为半角。
        /// </summary>
        public static string NormalizeUserPath(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return "";
            var sb = new StringBuilder(raw.Length);
            for (int i = 0; i < raw.Length; i++)
            {
                char c = raw[i];
                if (c == (char)65340) sb.Append('\\');      // 全角 ＼
                else if (c == (char)65295) sb.Append('/');  // 全角 ／
                else if (c == (char)65306) sb.Append(':');  // 全角 ：
                else if (c == (char)8220 || c == (char)8221 || c == '"') continue; // 引号
                else sb.Append(c);
            }
            return sb.ToString().Trim();
        }

        /// <summary>
        /// 仅允许解析 Images/ 目录内的 .png 托管图片，严格拒绝绝对路径、.. 与目录穿越。
        /// </summary>
        public static bool TryResolveManagedImagePath(
            string folderName,
            string rawFileName,
            out string fullPath,
            out string normalizedName,
            out string error)
        {
            string imagesDir = ResolveImagesDirectory(folderName);
            return ManagedPathGuard.TryResolveManagedPngPath(imagesDir, rawFileName, out fullPath, out normalizedName, out error);
        }

        public static string ResolveImagePath(string folderName, string pathOrFileName)
        {
            string fullPath;
            string norm;
            string err;
            if (TryResolveManagedImagePath(folderName, pathOrFileName, out fullPath, out norm, out err))
                return fullPath;
            return "";
        }

        public static List<string> ListImageFileNames(string folderName)
        {
            var result = new List<string>();
            try
            {
                string dir = ResolveImagesDirectory(folderName);
                if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
                string[] files = Directory.GetFiles(dir, "*.png");
                if (files == null || files.Length == 0) return result;
                for (int i = 0; i < files.Length; i++)
                {
                    string name = Path.GetFileName(files[i]);
                    if (!string.IsNullOrEmpty(name)) result.Add(name);
                }
                for (int i = 1; i < result.Count; i++)
                {
                    string key = result[i];
                    int j = i - 1;
                    while (j >= 0 && string.Compare(result[j], key, StringComparison.OrdinalIgnoreCase) > 0)
                    {
                        result[j + 1] = result[j];
                        j--;
                    }
                    result[j + 1] = key;
                }
            }
            catch (Exception) { }
            return result;
        }

        public static bool SaveManagedImagePng(string folderName, string rawFileName, byte[] pngBytes, out string savedFileName, out string savedFullPath, out string error)
        {
            savedFileName = null;
            savedFullPath = null;
            error = null;
            if (pngBytes == null || pngBytes.Length == 0)
            {
                error = "上传图片字节为空";
                return false;
            }
            try
            {
                string dir = ResolveImagesDirectory(folderName);
                if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);

                string stem = Path.GetFileNameWithoutExtension(NormalizeUserPath(rawFileName));
                stem = SanitizeFileName(stem);
                string candidate = stem + ".png";
                string fullPath = Path.Combine(dir, candidate);

                int seq = 1;
                while (File.Exists(fullPath))
                {
                    // 如果文件内容完全相同则直接复用，避免重复副本
                    try
                    {
                        byte[] existing = File.ReadAllBytes(fullPath);
                        if (existing.Length == pngBytes.Length && BytesEqual(existing, pngBytes))
                        {
                            savedFileName = candidate;
                            savedFullPath = fullPath;
                            return true;
                        }
                    }
                    catch (Exception) { }
                    candidate = stem + "_" + seq.ToString(CultureInfo.InvariantCulture) + ".png";
                    fullPath = Path.Combine(dir, candidate);
                    seq++;
                }

                File.WriteAllBytes(fullPath, pngBytes);
                savedFileName = candidate;
                savedFullPath = fullPath;
                return true;
            }
            catch (Exception ex)
            {
                error = "托管保存图片失败：" + ex.Message;
                return false;
            }
        }

        public static bool ExportJson(string folderName, string rawFileName, string json, out string savedPath, out string error)
        {
            savedPath = null;
            error = null;
            try
            {
                string dir = ResolveRootDirectory(folderName);
                if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
                savedPath = ResolveUniqueFilePath(dir, rawFileName, ".json");
                File.WriteAllText(savedPath, json ?? "", Encoding.UTF8);
                return true;
            }
            catch (Exception ex)
            {
                error = "写入 JSON 失败：" + ex.Message;
                return false;
            }
        }

        public static bool ImportLatestJson(string folderName, out string json, out string loadedPath, out string error)
        {
            json = null;
            loadedPath = null;
            error = null;
            try
            {
                string dir = ResolveRootDirectory(folderName);
                if (!Directory.Exists(dir))
                {
                    error = "目录不存在：" + dir;
                    return false;
                }
                string[] files = Directory.GetFiles(dir, "*.json");
                if (files == null || files.Length == 0)
                {
                    error = "目录中没有 .json 文件：" + dir;
                    return false;
                }

                string latest = files[0];
                long latestTicks = GetFileLastWriteTicks(latest);
                for (int i = 1; i < files.Length; i++)
                {
                    long t = GetFileLastWriteTicks(files[i]);
                    if (t > latestTicks)
                    {
                        latestTicks = t;
                        latest = files[i];
                    }
                }

                loadedPath = latest;
                json = File.ReadAllText(latest, Encoding.UTF8);
                return true;
            }
            catch (Exception ex)
            {
                error = "读取 JSON 失败：" + ex.Message;
                return false;
            }
        }

        public static bool SavePngBytes(string folderName, string rawFileName, byte[] pngBytes, out string savedPath, out string error)
        {
            return SaveBytesInDir(ResolveExportsDirectory(folderName), rawFileName, ".png", pngBytes, out savedPath, out error);
        }

        public static bool SaveArtPngBytes(string folderName, string rawFileName, byte[] pngBytes, out string savedPath, out string error)
        {
            return SaveBytesInDir(ResolveArtExportsDirectory(folderName), rawFileName, ".png", pngBytes, out savedPath, out error);
        }

        public static bool SaveGifBytes(string folderName, string rawFileName, byte[] gifBytes, out string savedPath, out string error)
        {
            return SaveBytesInDir(ResolveExportsDirectory(folderName), rawFileName, ".gif", gifBytes, out savedPath, out error);
        }

        public static bool OpenFolderInExplorer(string folderName, string targetKind, out string openedPath, out string error)
        {
            openedPath = null;
            error = null;
            try
            {
                EnsureWorkspaceDirectories(folderName);
                string dir;
                if (string.Equals(targetKind, "images", StringComparison.OrdinalIgnoreCase))
                    dir = ResolveImagesDirectory(folderName);
                else if (string.Equals(targetKind, "art", StringComparison.OrdinalIgnoreCase))
                    dir = ResolveArtExportsDirectory(folderName);
                else if (string.Equals(targetKind, "root", StringComparison.OrdinalIgnoreCase))
                    dir = ResolveRootDirectory(folderName);
                else
                    dir = ResolveExportsDirectory(folderName);

                if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
                openedPath = dir;
                Application.OpenURL("file:///" + dir.Replace('\\', '/'));
                return true;
            }
            catch (Exception ex)
            {
                error = "打开文件夹失败：" + ex.Message;
                return false;
            }
        }

        static bool SaveBytesInDir(string dir, string rawFileName, string ext, byte[] bytes, out string savedPath, out string error)
        {
            savedPath = null;
            error = null;
            if (bytes == null || bytes.Length == 0)
            {
                error = "导出字节为空";
                return false;
            }
            try
            {
                if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
                savedPath = ResolveUniqueFilePath(dir, rawFileName, ext);
                File.WriteAllBytes(savedPath, bytes);
                return true;
            }
            catch (Exception ex)
            {
                error = "保存文件失败：" + ex.Message;
                return false;
            }
        }

        /// <summary>
        /// 同名防覆盖：若目标文件已存在，自动递增追加 _2、_3…… 绝不覆写已有成品。
        /// </summary>
        public static string ResolveUniqueFilePath(string dir, string rawFileName, string ext)
        {
            string clean = SanitizeFileName(rawFileName);
            string stem = clean;
            if (!string.IsNullOrEmpty(ext) && stem.EndsWith(ext, StringComparison.OrdinalIgnoreCase))
                stem = stem.Substring(0, stem.Length - ext.Length);
            if (stem.Length == 0) stem = "diy_card";

            string candidate = Path.Combine(dir, stem + ext);
            if (!File.Exists(candidate)) return candidate;

            int seq = 2;
            while (seq < 10000)
            {
                string next = Path.Combine(dir, stem + "_" + seq.ToString(CultureInfo.InvariantCulture) + ext);
                if (!File.Exists(next)) return next;
                seq++;
            }
            return Path.Combine(dir, stem + "_" + DateTime.UtcNow.Ticks.ToString(CultureInfo.InvariantCulture) + ext);
        }

        static bool BytesEqual(byte[] a, byte[] b)
        {
            if (a.Length != b.Length) return false;
            for (int i = 0; i < a.Length; i++)
            {
                if (a[i] != b[i]) return false;
            }
            return true;
        }

        /// <summary>
        /// 使用游戏 mscorlib 保留的 FileInfo.LastWriteTimeUtc 读取文件修改时间戳
        /// （IL2CPP 裁剪了静态方法 File.GetLastWriteTimeUtc）。
        /// </summary>
        public static long GetFileLastWriteTicks(string fullPath)
        {
            if (string.IsNullOrEmpty(fullPath)) return 0L;
            try
            {
                var info = new FileInfo(fullPath);
                return info.LastWriteTimeUtc.Ticks;
            }
            catch (Exception)
            {
                return 0L;
            }
        }

        public static string SanitizeFileName(string name)
        {
            if (string.IsNullOrEmpty(name)) return "diy_card";
            var sb = new StringBuilder(name.Length);
            for (int i = 0; i < name.Length; i++)
            {
                char c = name[i];
                if (c == '\\' || c == '/' || c == ':' || c == '*' || c == '?' || c == '"' || c == '<' || c == '>' || c == '|')
                    sb.Append('_');
                else
                    sb.Append(c);
            }
            string res = sb.ToString().Trim();
            return res.Length == 0 ? "diy_card" : res;
        }
    }
}
#endif
