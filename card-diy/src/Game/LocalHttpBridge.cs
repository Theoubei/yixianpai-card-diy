#if YX_GAME
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using CardDiy.Core;
using UnityEngine;
using Yx.ModSdk;

namespace CardDiy.Game
{
    /// <summary>
    /// 零后台线程、纯主线程轮询的非阻塞本机 HTTP 桥接服务（仅监听 127.0.0.1）。
    /// 彻底规避 ILRuntime 跨线程委托适配器风险，无需任何外部运行库或防火墙权限。
    /// </summary>
    public sealed class LocalHttpBridge
    {
        const int DefaultStartPort = 28491;
        const int PortProbeCount = 20;
        const int MaxRequestBodyBytes = 16 * 1024 * 1024;
        const float ConnTimeoutSeconds = 18f;

        sealed class ClientConn
        {
            public Socket Sock;
            public float Age;
            public readonly MemoryStream RecvBuf = new MemoryStream();
            public bool HeadersParsed;
            public int HeaderEndOffset;
            public int ContentLength;
            public string Method;
            public string Path;
            public string RawQuery;
            public string HostHeader;
            public string OriginHeader;
            public string TokenHeader;
            public bool WaitingAsync;
            public byte[] SendBuf;
            public int SendOffset;
        }

        sealed class RenderResponseBinder
        {
            readonly LocalHttpBridge _bridge;
            readonly ClientConn _conn;
            public RenderResponseBinder(LocalHttpBridge bridge, ClientConn conn) { _bridge = bridge; _conn = conn; }
            public void OnDone(StudioCaptureResult res) { _bridge.CompleteCaptureResponse(_conn, res); }
        }

        readonly ModContext _ctx;
        readonly CardDiyMod _mod;
        readonly OffscreenCardStudio _studio;
        readonly List<ClientConn> _conns = new List<ClientConn>();
        readonly byte[] _ioScratch = new byte[65536];

        Socket _listener;
        int _port;
        string _sessionToken = "";

        public LocalHttpBridge(ModContext ctx, CardDiyMod mod, OffscreenCardStudio studio)
        {
            _ctx = ctx;
            _mod = mod;
            _studio = studio;
        }

        public int Port { get { return _port; } }
        public string SessionToken { get { return _sessionToken; } }
        public bool IsRunning { get { return _listener != null && _port > 0; } }

        public bool Start(int preferredPort)
        {
            if (_listener != null) return true;
            int start = preferredPort >= 1024 && preferredPort <= 65000 ? preferredPort : DefaultStartPort;

            for (int offset = 0; offset < PortProbeCount; offset++)
            {
                int candidate = start + offset;
                Socket sock = null;
                try
                {
                    sock = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
                    sock.Blocking = false;
                    sock.Bind(new IPEndPoint(IPAddress.Loopback, candidate));
                    sock.Listen(16);
                    _listener = sock;
                    _port = candidate;
                    _sessionToken = ManagedPathGuard.GenerateSessionTokenHex();
                    _ctx.Log.Info("本地工作台服务已启动：http://127.0.0.1:" + _port.ToString(CultureInfo.InvariantCulture) + "/（已启用随机会话令牌保护）");
                    return true;
                }
                catch (Exception)
                {
                    if (sock != null)
                    {
                        try { sock.Close(); } catch (Exception) { }
                    }
                }
            }

            _ctx.Log.Error("未能绑定本地端口（" + start.ToString(CultureInfo.InvariantCulture) + " 起连续尝试均失败）");
            return false;
        }

        public void Stop()
        {
            for (int i = 0; i < _conns.Count; i++) CloseConn(_conns[i]);
            _conns.Clear();
            if (_listener != null)
            {
                try { _listener.Close(); } catch (Exception) { }
                _listener = null;
            }
            _port = 0;
            _sessionToken = "";
        }

        public void Tick()
        {
            if (_listener == null) return;
            float dt = Time.unscaledDeltaTime;
            if (dt <= 0f || dt > 0.2f) dt = 0.016f;

            // 1. 接收新连接（单帧最多 6 个）
            for (int a = 0; a < 6; a++)
            {
                bool hasPending;
                try { hasPending = _listener.Poll(0, SelectMode.SelectRead); }
                catch (Exception) { break; }
                if (!hasPending) break;

                try
                {
                    Socket client = _listener.Accept();
                    if (client != null)
                    {
                        client.Blocking = false;
                        var c = new ClientConn();
                        c.Sock = client;
                        _conns.Add(c);
                    }
                }
                catch (Exception) { break; }
            }

            // 2. 驱动每个活跃连接收发
            for (int i = _conns.Count - 1; i >= 0; i--)
            {
                ClientConn c = _conns[i];
                c.Age += dt;
                if (c.Age > ConnTimeoutSeconds || c.Sock == null)
                {
                    CloseConn(c);
                    _conns.RemoveAt(i);
                    continue;
                }

                if (c.SendBuf != null)
                {
                    if (!PumpSend(c))
                    {
                        CloseConn(c);
                        _conns.RemoveAt(i);
                    }
                    continue;
                }

                if (c.WaitingAsync) continue;

                if (!PumpReceive(c))
                {
                    CloseConn(c);
                    _conns.RemoveAt(i);
                    continue;
                }

                if (c.HeadersParsed)
                {
                    int bodyBytes = (int)c.RecvBuf.Length - c.HeaderEndOffset;
                    if (bodyBytes >= c.ContentLength)
                    {
                        DispatchRequest(c);
                        if (c.SendBuf != null)
                        {
                            if (!PumpSend(c))
                            {
                                CloseConn(c);
                                _conns.RemoveAt(i);
                            }
                        }
                    }
                }
            }
        }

        bool PumpReceive(ClientConn c)
        {
            for (int loop = 0; loop < 8; loop++)
            {
                bool readable;
                try { readable = c.Sock.Poll(0, SelectMode.SelectRead); }
                catch (Exception) { return false; }
                if (!readable) return true;

                int n;
                try
                {
                    // 注意：IL2CPP 裁剪了 Socket.Available，且 5 参 out SocketError 在 ILRuntime 反射路径存在枚举 ref 兼容风险；
                    // 统一使用游戏 System.dll 实际保留的 4 参 Receive + SocketException 判定。
                    n = c.Sock.Receive(_ioScratch, 0, _ioScratch.Length, SocketFlags.None);
                }
                catch (SocketException se)
                {
                    if (se.SocketErrorCode == SocketError.WouldBlock) return true;
                    return false;
                }
                catch (Exception)
                {
                    return false;
                }

                if (n <= 0) return false;

                if (c.RecvBuf.Length + n > MaxRequestBodyBytes + 65536) return false;
                c.RecvBuf.Write(_ioScratch, 0, n);

                if (!c.HeadersParsed) TryParseHeaders(c);
                if (c.HeadersParsed && (int)c.RecvBuf.Length - c.HeaderEndOffset >= c.ContentLength)
                    return true;
            }
            return true;
        }

        void TryParseHeaders(ClientConn c)
        {
            byte[] buf = c.RecvBuf.GetBuffer();
            int len = (int)c.RecvBuf.Length;
            int headerEnd = -1;
            for (int i = 0; i + 3 < len; i++)
            {
                if (buf[i] == 13 && buf[i + 1] == 10 && buf[i + 2] == 13 && buf[i + 3] == 10)
                {
                    headerEnd = i + 4;
                    break;
                }
            }
            if (headerEnd < 0) return;

            string headerText = Encoding.UTF8.GetString(buf, 0, headerEnd - 4);
            string[] lines = headerText.Split(new string[] { "\r\n" }, StringSplitOptions.None);
            if (lines.Length == 0) return;

            string[] reqParts = lines[0].Split(' ');
            c.Method = reqParts.Length > 0 ? reqParts[0].ToUpperInvariant() : "GET";
            string rawUrl = reqParts.Length > 1 ? reqParts[1] : "/";
            int qIdx = rawUrl.IndexOf('?');
            if (qIdx >= 0)
            {
                c.Path = rawUrl.Substring(0, qIdx);
                c.RawQuery = rawUrl.Substring(qIdx + 1);
            }
            else
            {
                c.Path = rawUrl;
                c.RawQuery = "";
            }

            c.ContentLength = 0;
            c.HostHeader = "";
            c.OriginHeader = "";
            c.TokenHeader = "";
            for (int i = 1; i < lines.Length; i++)
            {
                int colon = lines[i].IndexOf(':');
                if (colon <= 0) continue;
                string name = lines[i].Substring(0, colon).Trim();
                string val = lines[i].Substring(colon + 1).Trim();
                if (string.Equals(name, "Content-Length", StringComparison.OrdinalIgnoreCase))
                {
                    int cl;
                    if (int.TryParse(val, NumberStyles.Integer, CultureInfo.InvariantCulture, out cl) && cl > 0)
                        c.ContentLength = cl;
                }
                else if (string.Equals(name, "Host", StringComparison.OrdinalIgnoreCase))
                {
                    c.HostHeader = val;
                }
                else if (string.Equals(name, "Origin", StringComparison.OrdinalIgnoreCase))
                {
                    c.OriginHeader = val;
                }
                else if (string.Equals(name, "X-CardDiy-Token", StringComparison.OrdinalIgnoreCase))
                {
                    c.TokenHeader = val;
                }
            }

            c.HeaderEndOffset = headerEnd;
            c.HeadersParsed = true;
        }

        bool PumpSend(ClientConn c)
        {
            for (int loop = 0; loop < 16; loop++)
            {
                int remaining = c.SendBuf.Length - c.SendOffset;
                if (remaining <= 0) return false; // 全部发完，关闭短连接

                bool writable;
                try { writable = c.Sock.Poll(0, SelectMode.SelectWrite); }
                catch (Exception) { return false; }
                if (!writable) return true;

                int chunk = remaining > 65536 ? 65536 : remaining;
                int sent;
                try
                {
                    sent = c.Sock.Send(c.SendBuf, c.SendOffset, chunk, SocketFlags.None);
                }
                catch (SocketException se)
                {
                    if (se.SocketErrorCode == SocketError.WouldBlock) return true;
                    return false;
                }
                catch (Exception)
                {
                    return false;
                }

                if (sent <= 0) return false;

                c.SendOffset += sent;
                if (c.SendOffset >= c.SendBuf.Length) return false; // 发完关闭
            }
            return true;
        }

        void DispatchRequest(ClientConn c)
        {
            try
            {
                // 1. 严格校验 Host 为 127.0.0.1:<port>，防止 DNS rebinding
                if (!ManagedPathGuard.IsValidLoopbackHost(c.HostHeader, _port))
                {
                    QueueJson(c, 403, "{\"ok\":false,\"error\":\"非法 Host 头\"}");
                    return;
                }

                // 2. 禁止跨源访问（若存在 Origin 头则必须严格同源）
                if (!ManagedPathGuard.IsAllowedSameOrigin(c.OriginHeader, _port))
                {
                    QueueJson(c, 403, "{\"ok\":false,\"error\":\"禁止跨源访问\"}");
                    return;
                }

                string path = c.Path ?? "/";

                // 3. 校验启动期随机会话令牌（支持 X-CardDiy-Token 请求头或 ?token= 查询参数）
                string suppliedToken = !string.IsNullOrEmpty(c.TokenHeader)
                    ? c.TokenHeader
                    : GetQueryParam(c.RawQuery, "token");
                if (!ManagedPathGuard.FixedTimeEquals(_sessionToken, suppliedToken))
                {
                    if (c.Method == "GET" && (path == "/" || path == "/index.html"))
                    {
                        byte[] deniedHtml = Encoding.UTF8.GetBytes(
                            "<!DOCTYPE html><meta charset=\"utf-8\"><title>需要会话令牌</title>"
                            + "<body style=\"background:#0d131a;color:#e6eef7;font-family:sans-serif;padding:32px\">"
                            + "<h2>访问被拒绝（403）</h2>"
                            + "<p>本地卡牌 DIY 工作台已启用随机会话令牌保护，请在《弈仙牌》游戏内按 <b>F9</b>（或点击右上角「DIY工作台」按钮）重新打开。</p></body>");
                        QueueResponse(c, 403, "Forbidden", "text/html; charset=utf-8", deniedHtml, null);
                        return;
                    }
                    QueueJson(c, 403, "{\"ok\":false,\"error\":\"会话令牌无效或缺失，请在游戏内按 F9 重新打开工作台\"}");
                    return;
                }

                if (c.Method == "GET" && (path == "/" || path == "/index.html"))
                {
                    byte[] htmlBytes = StudioHtmlAsset.GetUtf8Bytes();
                    QueueResponse(c, 200, "OK", "text/html; charset=utf-8", htmlBytes, null);
                    return;
                }

                if (c.Method == "GET" && path == "/api/ping")
                {
                    QueueJson(c, 200, "{\"ok\":true,\"version\":\"0.4.3\",\"port\":" + _port.ToString(CultureInfo.InvariantCulture) + "}");
                    return;
                }

                if (c.Method == "GET" && path == "/api/state")
                {
                    HandleGetState(c);
                    return;
                }

                if (c.Method == "GET" && path == "/api/official-cards")
                {
                    string catalogJson = NativeCardArtBridge.GetOfficialCatalogJson(_ctx);
                    QueueJson(c, 200, catalogJson);
                    return;
                }

                if (c.Method == "POST" && path == "/api/library/save")
                {
                    HandleSaveLibrary(c);
                    return;
                }

                if (c.Method == "POST" && path == "/api/render")
                {
                    HandleRenderCard(c);
                    return;
                }

                if (c.Method == "GET" && path == "/api/official-art")
                {
                    HandleOfficialArt(c);
                    return;
                }

                if (c.Method == "POST" && path == "/api/images/upload")
                {
                    HandleUploadImage(c);
                    return;
                }

                if (c.Method == "GET" && path == "/api/images/file")
                {
                    HandleGetImageFile(c);
                    return;
                }

                if (c.Method == "POST" && path == "/api/images/resolve")
                {
                    HandleResolveImagePath(c);
                    return;
                }

                if (c.Method == "POST" && path == "/api/open-folder")
                {
                    HandleOpenFolder(c);
                    return;
                }

                if (c.Method == "POST" && path == "/api/export/json")
                {
                    HandleExportJsonFile(c);
                    return;
                }

                if (c.Method == "POST" && path == "/api/import/latest-json")
                {
                    HandleImportLatestJson(c);
                    return;
                }

                if (c.Method == "POST" && path == "/api/export/save-gif")
                {
                    HandleSaveGif(c);
                    return;
                }

                if (c.Method == "POST" && path == "/api/anim/start")
                {
                    HandleAnimStart(c);
                    return;
                }

                if (c.Method == "GET" && path == "/api/anim/status")
                {
                    HandleAnimStatus(c);
                    return;
                }

                if (c.Method == "GET" && path == "/api/anim/frame")
                {
                    HandleAnimFrame(c);
                    return;
                }

                QueueJson(c, 404, "{\"ok\":false,\"error\":\"未知接口\"}");
            }
            catch (Exception ex)
            {
                _ctx.Log.Warn("本地工作台请求处理异常：" + ex.Message);
                QueueJson(c, 500, "{\"ok\":false,\"error\":" + DiyCardJson.EscapeString(ex.Message) + "}");
            }
        }

        void HandleGetState(ClientConn c)
        {
            _mod.Library.EnsureDefaultCards();
            string folder = _mod.ExportFolderName;
            DiyFileStorage.EnsureWorkspaceDirectories(folder);
            List<string> images = DiyFileStorage.ListImageFileNames(folder);

            var sb = new StringBuilder(2048);
            sb.Append("{\"ok\":true,\"version\":\"0.4.3\",\"selectedIndex\":");
            sb.Append(_mod.Library.SelectedIndex.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"defaultAuthor\":");
            sb.Append(DiyCardJson.EscapeString(_mod.DefaultAuthor));
            sb.Append(",\"pack\":");
            sb.Append(_mod.Library.ExportAllJson(false));
            sb.Append(",\"directories\":{\"root\":");
            sb.Append(DiyCardJson.EscapeString(DiyFileStorage.ResolveRootDirectory(folder)));
            sb.Append(",\"images\":");
            sb.Append(DiyCardJson.EscapeString(DiyFileStorage.ResolveImagesDirectory(folder)));
            sb.Append(",\"exports\":");
            sb.Append(DiyCardJson.EscapeString(DiyFileStorage.ResolveExportsDirectory(folder)));
            sb.Append(",\"art\":");
            sb.Append(DiyCardJson.EscapeString(DiyFileStorage.ResolveArtExportsDirectory(folder)));
            sb.Append("},\"images\":[");
            for (int i = 0; i < images.Count; i++)
            {
                if (i > 0) sb.Append(",");
                sb.Append(DiyCardJson.EscapeString(images[i]));
            }
            sb.Append("]}");
            QueueJson(c, 200, sb.ToString());
        }

        void HandleSaveLibrary(ClientConn c)
        {
            string body = ReadBodyString(c);
            DiyJsonImportResult res = _mod.Library.ImportJson(body, true);
            if (!res.Ok)
            {
                QueueJson(c, 400, "{\"ok\":false,\"error\":" + DiyCardJson.EscapeString(res.Error) + "}");
                return;
            }
            _mod.SaveLibraryNow();
            QueueJson(c, 200, "{\"ok\":true,\"count\":" + _mod.Library.Count.ToString(CultureInfo.InvariantCulture) + "}");
        }

        void HandleRenderCard(ClientConn c)
        {
            string body = ReadBodyString(c);
            Dictionary<string, object> req;
            string err;
            if (!DiyCardJson.TryParseJsonObject(body, out req, out err))
            {
                QueueJson(c, 400, "{\"ok\":false,\"error\":" + DiyCardJson.EscapeString(err) + "}");
                return;
            }

            object cardObjVal;
            Dictionary<string, object> cardDict = null;
            if (req.TryGetValue("card", out cardObjVal))
                cardDict = cardObjVal as Dictionary<string, object>;
            if (cardDict == null) cardDict = req;

            DiyCard card = DiyCardJson.ReadCardFromObject(cardDict);
            bool trio = ReadBoolProp(req, "trio", false);
            bool save = ReadBoolProp(req, "save", false);
            float scale = ReadFloatProp(req, "scale", save ? 2.0f : 1.35f);

            c.WaitingAsync = true;
            var binder = new RenderResponseBinder(this, c);
            _studio.RequestRenderCard(card, trio, save, scale, binder.OnDone);
        }

        void HandleOfficialArt(ClientConn c)
        {
            int cardId = ParseIntParam(GetQueryParam(c.RawQuery, "cardId"), 0);
            int skinId = ParseIntParam(GetQueryParam(c.RawQuery, "skinId"), 0);
            string cardName = GetQueryParam(c.RawQuery, "name");
            bool save = GetQueryParam(c.RawQuery, "save") == "1";

            c.WaitingAsync = true;
            var binder = new RenderResponseBinder(this, c);
            _studio.RequestExtractOfficialArt(cardId, skinId, cardName, save, binder.OnDone);
        }

        void CompleteCaptureResponse(ClientConn c, StudioCaptureResult res)
        {
            c.WaitingAsync = false;
            if (res == null || !res.Ok || res.PngBytes == null)
            {
                string msg = res != null && !string.IsNullOrEmpty(res.Error) ? res.Error : "渲染失败";
                QueueJson(c, 500, "{\"ok\":false,\"error\":" + DiyCardJson.EscapeString(msg) + "}");
                return;
            }

            var extraHeaders = new StringBuilder();
            extraHeaders.Append("X-Diy-Native: ");
            extraHeaders.Append(res.UsingNativePrefab ? "1" : "0");
            extraHeaders.Append("\r\n");
            if (!string.IsNullOrEmpty(res.SavedPath))
            {
                extraHeaders.Append("X-Diy-Saved-Path: ");
                extraHeaders.Append(Uri.EscapeDataString(res.SavedPath));
                extraHeaders.Append("\r\n");
            }
            if (!string.IsNullOrEmpty(res.Warning))
            {
                extraHeaders.Append("X-Diy-Warning: ");
                extraHeaders.Append(Uri.EscapeDataString(res.Warning));
                extraHeaders.Append("\r\n");
            }

            QueueResponse(c, 200, "OK", "image/png", res.PngBytes, extraHeaders.ToString());
        }

        void HandleUploadImage(ClientConn c)
        {
            string fileName = GetQueryParam(c.RawQuery, "name");
            if (string.IsNullOrEmpty(fileName)) fileName = "custom_art.png";
            byte[] pngBytes = ReadBodyBytes(c);

            // 先用纯托管 PNG 解码器校验完整性，避免坏图写入
            PngDecodedImage checkImg;
            string decodeErr;
            if (!PngDecoder.Decode(pngBytes, 256, out checkImg, out decodeErr))
            {
                QueueJson(c, 400, "{\"ok\":false,\"error\":" + DiyCardJson.EscapeString(decodeErr) + "}");
                return;
            }

            string savedName;
            string savedFull;
            string saveErr;
            if (!DiyFileStorage.SaveManagedImagePng(_mod.ExportFolderName, fileName, pngBytes, out savedName, out savedFull, out saveErr))
            {
                QueueJson(c, 500, "{\"ok\":false,\"error\":" + DiyCardJson.EscapeString(saveErr) + "}");
                return;
            }

            List<string> images = DiyFileStorage.ListImageFileNames(_mod.ExportFolderName);
            var sb = new StringBuilder(512);
            sb.Append("{\"ok\":true,\"fileName\":");
            sb.Append(DiyCardJson.EscapeString(savedName));
            sb.Append(",\"savedPath\":");
            sb.Append(DiyCardJson.EscapeString(savedFull));
            sb.Append(",\"images\":[");
            for (int i = 0; i < images.Count; i++)
            {
                if (i > 0) sb.Append(",");
                sb.Append(DiyCardJson.EscapeString(images[i]));
            }
            sb.Append("]}");
            QueueJson(c, 200, sb.ToString());
        }

        void HandleGetImageFile(ClientConn c)
        {
            string rawName = GetQueryParam(c.RawQuery, "name");
            string fullPath;
            string normName;
            string resolveErr;
            if (!DiyFileStorage.TryResolveManagedImagePath(_mod.ExportFolderName, rawName, out fullPath, out normName, out resolveErr))
            {
                QueueJson(c, 403, "{\"ok\":false,\"error\":" + DiyCardJson.EscapeString(resolveErr ?? "非法图片路径") + "}");
                return;
            }
            if (!File.Exists(fullPath))
            {
                QueueJson(c, 404, "{\"ok\":false,\"error\":\"找不到图片文件\"}");
                return;
            }
            byte[] bytes = File.ReadAllBytes(fullPath);
            QueueResponse(c, 200, "OK", "image/png", bytes, null);
        }

        void HandleResolveImagePath(ClientConn c)
        {
            string body = ReadBodyString(c);
            Dictionary<string, object> req;
            string err;
            if (!DiyCardJson.TryParseJsonObject(body, out req, out err))
            {
                QueueJson(c, 400, "{\"ok\":false,\"error\":" + DiyCardJson.EscapeString(err) + "}");
                return;
            }
            string rawPath = ReadStringProp(req, "path", "");
            string fullPath;
            string normName;
            string resolveErr;
            if (!DiyFileStorage.TryResolveManagedImagePath(_mod.ExportFolderName, rawPath, out fullPath, out normName, out resolveErr))
            {
                QueueJson(c, 200, "{\"ok\":false,\"normalizedPath\":\"\",\"error\":" + DiyCardJson.EscapeString(resolveErr ?? "仅允许使用 Images/ 目录内的 .png 文件") + "}");
                return;
            }
            if (!File.Exists(fullPath))
            {
                QueueJson(c, 200, "{\"ok\":false,\"normalizedPath\":" + DiyCardJson.EscapeString(normName) + ",\"error\":\"Images/ 目录内找不到该图片文件\"}");
                return;
            }

            byte[] bytes = File.ReadAllBytes(fullPath);
            PngDecodedImage img;
            string decodeErr;
            if (!PngDecoder.Decode(bytes, 1024, out img, out decodeErr))
            {
                QueueJson(c, 200, "{\"ok\":false,\"normalizedPath\":" + DiyCardJson.EscapeString(normName) + ",\"error\":" + DiyCardJson.EscapeString(decodeErr) + "}");
                return;
            }

            QueueJson(c, 200, "{\"ok\":true,\"normalizedPath\":" + DiyCardJson.EscapeString(normName)
                + ",\"width\":" + img.Width.ToString(CultureInfo.InvariantCulture)
                + ",\"height\":" + img.Height.ToString(CultureInfo.InvariantCulture) + "}");
        }

        void HandleOpenFolder(ClientConn c)
        {
            string body = ReadBodyString(c);
            string kind = "exports";
            Dictionary<string, object> req;
            string ignore;
            if (DiyCardJson.TryParseJsonObject(body, out req, out ignore))
                kind = ReadStringProp(req, "kind", "exports");

            string opened;
            string err;
            if (DiyFileStorage.OpenFolderInExplorer(_mod.ExportFolderName, kind, out opened, out err))
            {
                QueueJson(c, 200, "{\"ok\":true,\"path\":" + DiyCardJson.EscapeString(opened) + "}");
            }
            else
            {
                QueueJson(c, 500, "{\"ok\":false,\"error\":" + DiyCardJson.EscapeString(err) + "}");
            }
        }

        void HandleExportJsonFile(ClientConn c)
        {
            string body = ReadBodyString(c);
            Dictionary<string, object> req;
            string err;
            if (!DiyCardJson.TryParseJsonObject(body, out req, out err))
            {
                QueueJson(c, 400, "{\"ok\":false,\"error\":" + DiyCardJson.EscapeString(err) + "}");
                return;
            }
            string fileName = ReadStringProp(req, "fileName", "diy_card");
            string jsonContent = ReadStringProp(req, "json", "{}");
            string saved;
            if (DiyFileStorage.ExportJson(_mod.ExportFolderName, fileName, jsonContent, out saved, out err))
                QueueJson(c, 200, "{\"ok\":true,\"savedPath\":" + DiyCardJson.EscapeString(saved) + "}");
            else
                QueueJson(c, 500, "{\"ok\":false,\"error\":" + DiyCardJson.EscapeString(err) + "}");
        }

        void HandleImportLatestJson(ClientConn c)
        {
            string json;
            string path;
            string err;
            if (!DiyFileStorage.ImportLatestJson(_mod.ExportFolderName, out json, out path, out err))
            {
                QueueJson(c, 404, "{\"ok\":false,\"error\":" + DiyCardJson.EscapeString(err) + "}");
                return;
            }
            QueueJson(c, 200, "{\"ok\":true,\"loadedPath\":" + DiyCardJson.EscapeString(path) + ",\"json\":" + DiyCardJson.EscapeString(json) + "}");
        }

        void HandleSaveGif(ClientConn c)
        {
            string fileName = GetQueryParam(c.RawQuery, "name");
            if (string.IsNullOrEmpty(fileName)) fileName = "diy_card_anim";
            byte[] gifBytes = ReadBodyBytes(c);
            if (!ManagedPathGuard.IsValidGifHeader(gifBytes))
            {
                QueueJson(c, 400, "{\"ok\":false,\"error\":\"无效的 GIF 数据\"}");
                return;
            }
            string saved;
            string err;
            if (DiyFileStorage.SaveGifBytes(_mod.ExportFolderName, fileName, gifBytes, out saved, out err))
                QueueJson(c, 200, "{\"ok\":true,\"savedPath\":" + DiyCardJson.EscapeString(saved) + "}");
            else
                QueueJson(c, 500, "{\"ok\":false,\"error\":" + DiyCardJson.EscapeString(err) + "}");
        }

        void HandleAnimStart(ClientConn c)
        {
            string body = ReadBodyString(c);
            Dictionary<string, object> req;
            string err;
            if (!DiyCardJson.TryParseJsonObject(body, out req, out err))
            {
                QueueJson(c, 400, "{\"ok\":false,\"error\":" + DiyCardJson.EscapeString(err) + "}");
                return;
            }
            object cardObjVal;
            Dictionary<string, object> cardDict = null;
            if (req.TryGetValue("card", out cardObjVal))
                cardDict = cardObjVal as Dictionary<string, object>;
            if (cardDict == null) cardDict = req;

            DiyCard card = DiyCardJson.ReadCardFromObject(cardDict);
            bool trio = ReadBoolProp(req, "trio", false);
            int frames = ReadIntProp(req, "frames", 18);
            int fps = ReadIntProp(req, "fps", 12);
            float scale = ReadFloatProp(req, "scale", trio ? 0.90f : 1.05f);

            if (!_studio.StartAnimationCapture(card, trio, frames, fps, scale, out err))
            {
                QueueJson(c, 500, "{\"ok\":false,\"error\":" + DiyCardJson.EscapeString(err) + "}");
                return;
            }
            QueueJson(c, 200, "{\"ok\":true}");
        }

        void HandleAnimStatus(ClientConn c)
        {
            AnimCaptureStatus s = _studio.GetAnimStatus();
            QueueJson(c, 200, "{\"ok\":true,\"state\":" + DiyCardJson.EscapeString(s.State)
                + ",\"captured\":" + s.Captured.ToString(CultureInfo.InvariantCulture)
                + ",\"total\":" + s.Total.ToString(CultureInfo.InvariantCulture)
                + ",\"fps\":" + s.Fps.ToString(CultureInfo.InvariantCulture)
                + ",\"error\":" + DiyCardJson.EscapeString(s.Error ?? "") + "}");
        }

        void HandleAnimFrame(ClientConn c)
        {
            int idx = ParseIntParam(GetQueryParam(c.RawQuery, "idx"), -1);
            byte[] png = _studio.GetAnimFrame(idx);
            if (png == null)
            {
                QueueJson(c, 404, "{\"ok\":false,\"error\":\"帧不存在\"}");
                return;
            }
            QueueResponse(c, 200, "OK", "image/png", png, null);
        }

        byte[] ReadBodyBytes(ClientConn c)
        {
            int avail = (int)c.RecvBuf.Length - c.HeaderEndOffset;
            int len = c.ContentLength < avail ? c.ContentLength : avail;
            if (len <= 0) return new byte[0];
            byte[] dst = new byte[len];
            Buffer.BlockCopy(c.RecvBuf.GetBuffer(), c.HeaderEndOffset, dst, 0, len);
            return dst;
        }

        string ReadBodyString(ClientConn c)
        {
            byte[] b = ReadBodyBytes(c);
            if (b.Length == 0) return "";
            return Encoding.UTF8.GetString(b);
        }

        void QueueJson(ClientConn c, int statusCode, string json)
        {
            string reason = statusCode == 200 ? "OK"
                : (statusCode == 400 ? "Bad Request"
                : (statusCode == 403 ? "Forbidden"
                : (statusCode == 404 ? "Not Found" : "Error")));
            byte[] payload = Encoding.UTF8.GetBytes(json ?? "{}");
            QueueResponse(c, statusCode, reason, "application/json; charset=utf-8", payload, null);
        }

        void QueueResponse(ClientConn c, int statusCode, string reason, string contentType, byte[] body, string extraHeaders)
        {
            byte[] safeBody = body ?? new byte[0];
            var hdr = new StringBuilder(256);
            hdr.Append("HTTP/1.1 ");
            hdr.Append(statusCode.ToString(CultureInfo.InvariantCulture));
            hdr.Append(" ");
            hdr.Append(reason);
            hdr.Append("\r\nContent-Type: ");
            hdr.Append(contentType);
            hdr.Append("\r\nContent-Length: ");
            hdr.Append(safeBody.Length.ToString(CultureInfo.InvariantCulture));
            hdr.Append("\r\nCache-Control: no-store\r\nX-Content-Type-Options: nosniff\r\nReferrer-Policy: no-referrer\r\nConnection: close\r\n");
            if (!string.IsNullOrEmpty(extraHeaders)) hdr.Append(extraHeaders);
            hdr.Append("\r\n");

            byte[] hdrBytes = Encoding.ASCII.GetBytes(hdr.ToString());
            byte[] full = new byte[hdrBytes.Length + safeBody.Length];
            Buffer.BlockCopy(hdrBytes, 0, full, 0, hdrBytes.Length);
            if (safeBody.Length > 0) Buffer.BlockCopy(safeBody, 0, full, hdrBytes.Length, safeBody.Length);
            c.SendBuf = full;
            c.SendOffset = 0;
        }

        static void CloseConn(ClientConn c)
        {
            if (c == null) return;
            if (c.Sock != null)
            {
                try { c.Sock.Shutdown(SocketShutdown.Both); } catch (Exception) { }
                try { c.Sock.Close(); } catch (Exception) { }
                c.Sock = null;
            }
            try { c.RecvBuf.Dispose(); } catch (Exception) { }
        }

        static string GetQueryParam(string rawQuery, string key)
        {
            if (string.IsNullOrEmpty(rawQuery)) return "";
            string[] pairs = rawQuery.Split('&');
            for (int i = 0; i < pairs.Length; i++)
            {
                int eq = pairs[i].IndexOf('=');
                if (eq <= 0) continue;
                string k = pairs[i].Substring(0, eq);
                if (string.Equals(k, key, StringComparison.OrdinalIgnoreCase))
                {
                    string rawVal = pairs[i].Substring(eq + 1).Replace('+', ' ');
                    try { return Uri.UnescapeDataString(rawVal); }
                    catch (Exception) { return rawVal; }
                }
            }
            return "";
        }

        static int ParseIntParam(string s, int fallback)
        {
            int v;
            if (!string.IsNullOrEmpty(s) && int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out v))
                return v;
            return fallback;
        }

        static string ReadStringProp(Dictionary<string, object> d, string key, string fallback)
        {
            object v;
            if (d.TryGetValue(key, out v) && v is string) return (string)v;
            return fallback;
        }

        static bool ReadBoolProp(Dictionary<string, object> d, string key, bool fallback)
        {
            object v;
            if (d.TryGetValue(key, out v) && v is bool) return (bool)v;
            return fallback;
        }

        static int ReadIntProp(Dictionary<string, object> d, string key, int fallback)
        {
            object v;
            if (!d.TryGetValue(key, out v) || v == null) return fallback;
            if (v is double) return (int)(double)v;
            if (v is int) return (int)v;
            if (v is long) return (int)(long)v;
            return fallback;
        }

        static float ReadFloatProp(Dictionary<string, object> d, string key, float fallback)
        {
            object v;
            if (!d.TryGetValue(key, out v) || v == null) return fallback;
            if (v is double) return (float)(double)v;
            if (v is float) return (float)v;
            if (v is int) return (float)(int)v;
            return fallback;
        }
    }
}
#endif
