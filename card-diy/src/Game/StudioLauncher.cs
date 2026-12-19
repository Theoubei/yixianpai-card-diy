#if YX_GAME
using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using UnityEngine;
using Yx.ModSdk;

namespace CardDiy.Game
{
    /// <summary>
    /// 独立桌面工作台拉起器：
    /// 优先调用 Windows 自带 Microsoft Edge（或 Chrome）的 --app 独立桌面应用窗模式
    /// （无地址栏与标签栏、可自由拉伸和拖到副屏）；若找不到浏览器或拉起失败，自动回退 Application.OpenURL。
    /// </summary>
    public static class StudioLauncher
    {
        static readonly string[] CandidateBrowserPaths = new string[]
        {
            @"C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe",
            @"C:\Program Files\Microsoft\Edge\Application\msedge.exe",
            @"C:\Program Files\Google\Chrome\Application\chrome.exe",
            @"C:\Program Files (x86)\Google\Chrome\Application\chrome.exe"
        };

        public static string BuildStudioUrl(int port, string sessionToken)
        {
            string baseUrl = "http://127.0.0.1:" + port.ToString(CultureInfo.InvariantCulture) + "/";
            if (string.IsNullOrEmpty(sessionToken)) return baseUrl;
            return baseUrl + "?token=" + Uri.EscapeDataString(sessionToken);
        }

        public static bool OpenExternalWindow(ModContext ctx, int port, string sessionToken, out string modeDesc)
        {
            string displayUrl = "http://127.0.0.1:" + port.ToString(CultureInfo.InvariantCulture) + "/";
            string url = BuildStudioUrl(port, sessionToken);
            string exe = FindAppModeBrowser();

            if (!string.IsNullOrEmpty(exe))
            {
                string startErr;
                if (TryStartAppModeBrowser(exe, url, out startErr))
                {
                    modeDesc = "独立桌面窗";
                    if (ctx != null) ctx.Log.Info("已拉起独立桌面工作台：" + displayUrl);
                    return true;
                }
                if (ctx != null) ctx.Log.Warn("独立桌面窗拉起失败，改用默认浏览器打开：" + (startErr ?? "未知错误"));
            }

            try
            {
                Application.OpenURL(url);
                modeDesc = "默认浏览器";
                if (ctx != null) ctx.Log.Info("已通过默认浏览器打开工作台：" + displayUrl);
                return true;
            }
            catch (Exception ex)
            {
                modeDesc = "失败：" + ex.Message;
                if (ctx != null) ctx.Log.Error("打开外部工作台失败", ex);
                return false;
            }
        }

        /// <summary>
        /// 注意：游戏 IL2CPP 裁剪了无参 ProcessStartInfo()，仅保留 ProcessStartInfo(string fileName)。
        /// 单独拆成辅助方法，确保即使底层 Process.Start 异常也能稳定回退到 Application.OpenURL。
        /// </summary>
        static bool TryStartAppModeBrowser(string exe, string url, out string error)
        {
            error = null;
            try
            {
                var psi = new ProcessStartInfo(exe);
                psi.Arguments = "--app=" + url + " --window-size=1360,860";
                psi.UseShellExecute = false;
                Process.Start(psi);
                return true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
        }

        static string FindAppModeBrowser()
        {
            for (int i = 0; i < CandidateBrowserPaths.Length; i++)
            {
                try
                {
                    if (File.Exists(CandidateBrowserPaths[i]))
                        return CandidateBrowserPaths[i];
                }
                catch (Exception) { }
            }

            try
            {
                string localApp = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                if (!string.IsNullOrEmpty(localApp))
                {
                    string userEdge = Path.Combine(localApp, @"Microsoft\Edge\Application\msedge.exe");
                    if (File.Exists(userEdge)) return userEdge;
                    string userChrome = Path.Combine(localApp, @"Google\Chrome\Application\chrome.exe");
                    if (File.Exists(userChrome)) return userChrome;
                }
            }
            catch (Exception) { }

            return null;
        }
    }
}
#endif
