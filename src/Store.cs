using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Threading;

namespace Qashqai {
    internal static class StoreFiles {
        public static bool Valid(string dir) {
            return !String.IsNullOrEmpty(dir) && File.Exists(Path.Combine(dir, "catalog.json")) && Directory.Exists(Path.Combine(dir, "apks"));
        }
        public static string Locate() {
            string root = AppDomain.CurrentDomain.BaseDirectory;
            foreach (string near in new[] { Path.Combine(root, "server"), Path.Combine(root, "store") })
                if (Valid(near)) return near;
            string dir = root;
            for (int i = 0; i < 4 && dir != null; i++) {
                string server = Path.Combine(dir, "01_Сервер_на_компьютере", "server");
                if (Valid(server)) return server;
                var parent = Directory.GetParent(dir);
                dir = parent == null ? null : parent.FullName;
            }
            string inside = Embedded.Path0("store");
            return Valid(inside) ? inside : null;
        }
        public static string UsbFolder() {
            string root = AppDomain.CurrentDomain.BaseDirectory;
            var dirs = new List<string> { Path.Combine(root, "usb-certificates") };
            string dir = root;
            for (int i = 0; i < 4 && dir != null; i++) {
                dirs.Add(Path.Combine(dir, "usb-certificates"));
                dirs.Add(Path.Combine(dir, "02_Флешка_с_сертификатами"));
                var parent = Directory.GetParent(dir);
                dir = parent == null ? null : parent.FullName;
            }
            string inside = Embedded.Path0("usb");
            if (inside != null) dirs.Add(inside);
            return dirs.FirstOrDefault(d => File.Exists(Path.Combine(d, "Autoboot_VerityCert")) && Directory.Exists(Path.Combine(d, "cert")));
        }
    }

    internal sealed class CatalogApp {
        public string Package, Name, File, VersionName, Description;
        public long VersionCode;
        public bool Present;
    }

    internal sealed class StoreServer : IDisposable {
        public const string Version = "2026-12-07-cs";
        readonly string dir;
        readonly int httpPort, httpsPort;
        TcpListener http, https;
        X509Certificate2 certificate;
        volatile bool stopped;
        readonly object logLock = new object();
        readonly Dictionary<string, string[]> hashes = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase);
        JObj catalog = new JObj();
        DateTime catalogTime = DateTime.MinValue;

        public string Directory { get { return dir; } }
        public bool Https { get { return https != null; } }
        public string HttpsProblem { get; private set; }
        public int Requests;
        public event Action<IPAddress, string> Seen;
        public event Action<IPAddress, string, long, long> Progress;
        public event Action<string> Log;

        public StoreServer(string directory) : this(directory, 80, 443) { }
        public StoreServer(string directory, int http, int https) { dir = directory; httpPort = http; httpsPort = https; }

        public void Start() {
            System.IO.Directory.CreateDirectory(Path.Combine(dir, "logs"));
            http = Listen(httpPort);
            if (httpsPort > 0) {
                try {
                    certificate = LoadCertificate(Path.Combine(dir, "certs", "server.crt"), Path.Combine(dir, "certs", "server.key"));
                    https = Listen(httpsPort);
                } catch (Exception e) {
                    HttpsProblem = e.GetBaseException().Message;
                    if (https != null) { try { https.Stop(); } catch (Exception) { } https = null; }
                }
            }
            new Thread(() => Accept(http, false)) { IsBackground = true, Name = "store-http" }.Start();
            if (https != null) new Thread(() => Accept(https, true)) { IsBackground = true, Name = "store-https" }.Start();
        }
        static TcpListener Listen(int port) {
            var l = new TcpListener(IPAddress.Any, port);
            l.Server.ExclusiveAddressUse = true;
            try { l.Start(200); }
            catch (SocketException e) {
                string owner = "";
                try { var o = Network.Owners(false, false, port); if (o.Count > 0) owner = " (" + String.Join("; ", o.ToArray()) + ")"; } catch (Exception) { }
                throw new IOException("Порт " + port + " занят другой программой" + owner + ". " + e.Message, e);
            }
            return l;
        }
        public int Port { get { return ((IPEndPoint)http.LocalEndpoint).Port; } }
        public int SecurePort { get { return https == null ? 0 : ((IPEndPoint)https.LocalEndpoint).Port; } }

        void Accept(TcpListener listener, bool secure) {
            while (!stopped) {
                TcpClient client;
                try { client = listener.AcceptTcpClient(); }
                catch (Exception) { if (stopped) return; Thread.Sleep(50); continue; }
                ThreadPool.QueueUserWorkItem(delegate { Serve(client, secure); });
            }
        }

        sealed class Request {
            public string Method, Path, Query, Version, Host;
            public IPAddress Client;
            public bool Secure;
            public readonly List<KeyValuePair<string, string>> Headers = new List<KeyValuePair<string, string>>();
            public byte[] Body = new byte[0];
            public string Header(string name) {
                foreach (var h in Headers) if (String.Equals(h.Key, name, StringComparison.OrdinalIgnoreCase)) return h.Value;
                return null;
            }
        }
        void Serve(TcpClient client, bool secure) {
            Stream stream = null;
            try {
                client.ReceiveTimeout = 30000; client.SendTimeout = 60000; client.NoDelay = true;
                IPAddress remote = ((IPEndPoint)client.Client.RemoteEndPoint).Address;
                if (remote.IsIPv4MappedToIPv6) remote = remote.MapToIPv4();
                stream = client.GetStream();
                if (secure) {
                    var ssl = new SslStream(stream, false);
                    ssl.AuthenticateAsServer(certificate, false, SslProtocols.Tls12 | SslProtocols.Tls11 | SslProtocols.Tls, false);
                    stream = ssl;
                }
                var reader = new BufferedInput(stream);
                for (int served = 0; served < 1000 && !stopped; served++) {
                    Request req = ReadRequest(reader, remote, secure);
                    if (req == null) return;
                    bool keep = !String.Equals(req.Header("Connection"), "close", StringComparison.OrdinalIgnoreCase) && req.Version == "HTTP/1.1";
                    Handle(req, stream, keep);
                    if (!keep) return;
                }
            } catch (Exception) {
            } finally {
                try { if (stream != null) stream.Dispose(); } catch (Exception) { }
                try { client.Close(); } catch (Exception) { }
            }
        }
        sealed class BufferedInput {
            readonly Stream s; readonly byte[] buf = new byte[16384]; int pos, len;
            public BufferedInput(Stream stream) { s = stream; }
            public int ReadByte() {
                if (pos >= len) { len = s.Read(buf, 0, buf.Length); pos = 0; if (len <= 0) return -1; }
                return buf[pos++];
            }
            public string ReadLine(int max) {
                var b = new List<byte>();
                while (true) {
                    int c = ReadByte();
                    if (c < 0) return b.Count == 0 ? null : Encoding.UTF8.GetString(b.ToArray());
                    if (c == '\n') break;
                    if (c != '\r') b.Add((byte)c);
                    if (b.Count > max) throw new IOException("Слишком длинная строка заголовка");
                }
                return Encoding.UTF8.GetString(b.ToArray());
            }
            public byte[] Read(int count) {
                var data = new byte[count];
                int got = 0;
                while (got < count) {
                    if (pos < len) { int n = Math.Min(len - pos, count - got); Buffer.BlockCopy(buf, pos, data, got, n); pos += n; got += n; continue; }
                    int r = s.Read(data, got, count - got);
                    if (r <= 0) throw new IOException("Соединение закрыто посреди тела запроса");
                    got += r;
                }
                return data;
            }
        }
        static Request ReadRequest(BufferedInput input, IPAddress remote, bool secure) {
            string line = input.ReadLine(8192);
            while (line != null && line.Length == 0) line = input.ReadLine(8192);
            if (line == null) return null;
            string[] parts = line.Split(' ');
            if (parts.Length < 3) return null;
            var req = new Request { Method = parts[0].ToUpperInvariant(), Version = parts[2].Trim(), Client = remote, Secure = secure };
            string target = parts[1];
            int q = target.IndexOf('?');
            req.Path = Uri.UnescapeDataString(q < 0 ? target : target.Substring(0, q));
            req.Query = q < 0 ? "" : target.Substring(q + 1);
            if (req.Path.StartsWith("http://", StringComparison.OrdinalIgnoreCase) || req.Path.StartsWith("https://", StringComparison.OrdinalIgnoreCase)) {
                Uri abs;
                if (Uri.TryCreate(req.Path, UriKind.Absolute, out abs)) req.Path = abs.AbsolutePath;
            }
            for (int i = 0; i < 100; i++) {
                string h = input.ReadLine(16384);
                if (h == null || h.Length == 0) break;
                int c = h.IndexOf(':');
                if (c > 0) req.Headers.Add(new KeyValuePair<string, string>(h.Substring(0, c).Trim(), h.Substring(c + 1).Trim()));
            }
            req.Host = req.Header("Host") ?? "";
            string length = req.Header("Content-Length");
            int size;
            if (length != null && Int32.TryParse(length, out size) && size > 0) {
                if (size > 16 * 1024 * 1024) throw new IOException("Слишком большое тело запроса");
                req.Body = input.Read(size);
            } else if (String.Equals(req.Header("Transfer-Encoding"), "chunked", StringComparison.OrdinalIgnoreCase)) {
                var body = new MemoryStream();
                while (true) {
                    string sizeLine = input.ReadLine(64);
                    if (sizeLine == null) break;
                    int semi = sizeLine.IndexOf(';');
                    int chunk = Int32.Parse((semi < 0 ? sizeLine : sizeLine.Substring(0, semi)).Trim(), NumberStyles.HexNumber);
                    if (chunk == 0) { while (!String.IsNullOrEmpty(input.ReadLine(16384))) { } break; }
                    if (body.Length + chunk > 16 * 1024 * 1024) throw new IOException("Слишком большое тело запроса");
                    byte[] part = input.Read(chunk);
                    body.Write(part, 0, part.Length);
                    input.ReadLine(8);
                }
                req.Body = body.ToArray();
            }
            return req;
        }

        static void Send(Stream s, int status, string type, byte[] body, bool keep, bool head) {
            var h = new StringBuilder();
            h.Append("HTTP/1.1 ").Append(status).Append(' ').Append(Reason(status)).Append("\r\n");
            h.Append("Server: qashqai-store\r\n");
            h.Append("Date: ").Append(DateTime.UtcNow.ToString("r", CultureInfo.InvariantCulture)).Append("\r\n");
            h.Append("Content-Type: ").Append(type).Append("\r\n");
            h.Append("Content-Length: ").Append(body.Length).Append("\r\n");
            h.Append("Connection: ").Append(keep ? "keep-alive" : "close").Append("\r\n\r\n");
            byte[] head0 = Encoding.ASCII.GetBytes(h.ToString());
            s.Write(head0, 0, head0.Length);
            if (!head && body.Length > 0) s.Write(body, 0, body.Length);
            s.Flush();
        }
        static string Reason(int status) {
            switch (status) { case 200: return "OK"; case 206: return "Partial Content"; case 404: return "Not Found"; case 416: return "Range Not Satisfiable"; default: return "Error"; }
        }
        static void SendJson(Stream s, object value, bool keep, bool head) {
            Send(s, 200, "application/json", Encoding.UTF8.GetBytes(Json.Write(value)), keep, head);
        }

        void Handle(Request req, Stream s, bool keep) {
            bool head = req.Method == "HEAD";
            if (req.Path == "/_health" && req.Method == "GET" || req.Path == "/_health" && head) { SendJson(s, Health(), keep, head); return; }
            if (req.Path.StartsWith("/download/", StringComparison.Ordinal)) {
                string name = req.Path.Substring("/download/".Length);
                if (!SendApk(req, s, name, keep, head)) Send(s, 404, "text/plain; charset=utf-8", Encoding.UTF8.GetBytes("not found"), keep, head);
                return;
            }
            Record(req);
            var form = Form(req.Body);
            string api = form.Str("api");
            if (api == "") api = req.Header("api") ?? "";
            if (api.Contains("tinker")) {
                SendJson(s, new JObj().Add("code", "0").Add("success", true).Add("message", "OK")
                    .Add("data", new JObj().Add("patchUrl", "").Add("patchVersion", 0).Add("md5", "").Add("forceUpdate", 0)), keep, head);
                return;
            }
            if (api.Contains("appStore") || api.ToLowerInvariant().Contains("cert")) {
                var apps = Apps();
                if (api.ToLowerInvariant().Contains("cert")) {
                    if (form.Str("userP10") == "") { Send(s, 200, "application/pkcs7-mime", new byte[0], keep, head); return; }
                    SendJson(s, new JObj().Add("code", 0).Add("success", true).Add("message", "success").Add("data", new JObj()), keep, head);
                    return;
                }
                if (api.Contains("getAppNewVersion")) { SendJson(s, new JObj().Add("appInfo", null).Add("msg", "SUCCESS").Add("result", "1"), keep, head); return; }
                if (api.Contains("allPackageName")) {
                    Note(req, "магазин магнитолы проверяет каталог");
                    var rows = apps.Select(a => (object)new JObj().Add("appType", "1").Add("packageName", a.Package)).ToList();
                    if (!apps.Any(a => a.Package == "com.szlanyou.appstore"))
                        rows.Insert(0, new JObj().Add("appType", "1").Add("packageName", "com.szlanyou.appstore"));
                    SendJson(s, Ok(rows), keep, head);
                    return;
                }
                if (api.Contains("appList")) {
                    Note(req, "магазин магнитолы получил список приложений");
                    SendJson(s, Ok(Rows(apps).Cast<object>().ToList()), keep, head);
                    return;
                }
                if (api.Contains("appDetail")) {
                    string pkg = form.Str("packageName");
                    var app = apps.FirstOrDefault(a => a.Package == pkg);
                    var rows = app == null ? new List<JObj>() : Rows(new List<CatalogApp> { app });
                    SendJson(s, new JObj().Add("appInfo", rows.Count > 0 ? (object)rows[0] : new JObj()).Add("msg", "SUCCESS").Add("result", "1"), keep, head);
                    return;
                }
                SendJson(s, Ok(new List<object>()), keep, head);
                return;
            }
            if (req.Path.EndsWith(".apk", StringComparison.OrdinalIgnoreCase)) {
                string name = req.Path.Substring(req.Path.LastIndexOf('/') + 1);
                if (SendApk(req, s, name, keep, head)) return;
            }
            SendJson(s, new JObj().Add("status", 0).Add("code", 0).Add("success", true).Add("message", "success").Add("data", new JObj()), keep, head);
        }
        static JObj Ok(List<object> rows) { return new JObj().Add("msg", "SUCCESS").Add("result", "1").Add("rows", rows); }
        void Note(Request req, string what) {
            Interlocked.Increment(ref Requests);
            var h = Seen; if (h != null) { try { h(req.Client, what); } catch (Exception) { } }
        }

        static JObj Form(byte[] body) {
            var form = new JObj();
            if (body == null || body.Length == 0) return form;
            string text = Encoding.UTF8.GetString(body).Trim();
            try {
                if (text.StartsWith("{")) { var parsed = Json.Parse(text) as JObj; return parsed ?? form; }
                foreach (string pair in text.Split('&')) {
                    if (pair == "") continue;
                    int eq = pair.IndexOf('=');
                    string k = Decode(eq < 0 ? pair : pair.Substring(0, eq)), v = eq < 0 ? "" : Decode(pair.Substring(eq + 1));
                    if (form[k] == null) form.Add(k, v);
                }
            } catch (Exception) { }
            return form;
        }
        static string Decode(string s) { try { return Uri.UnescapeDataString(s.Replace('+', ' ')); } catch (Exception) { return s; } }

        public JObj Catalog() {
            string file = Path.Combine(dir, "catalog.json");
            try {
                DateTime time = File.GetLastWriteTimeUtc(file);
                if (time != catalogTime) {
                    var parsed = Json.Parse(File.ReadAllText(file, Encoding.UTF8)) as JObj;
                    if (parsed != null) { catalog = parsed; catalogTime = time; }
                }
            } catch (Exception e) {
                var h = Log; if (h != null) h("catalog.json не читается (" + e.Message + ") — использую предыдущий каталог.");
            }
            return catalog;
        }
        public List<CatalogApp> Apps() {
            var list = new List<CatalogApp>();
            var apps = Catalog()["apps"] as List<object>;
            if (apps == null) return list;
            foreach (var o in apps.OfType<JObj>()) {
                string pkg = o.Str("packageName");
                if (pkg == "") continue;
                string file = o.Str("fileName");
                if (file == "") file = pkg + ".apk";
                long code;
                if (!Int64.TryParse(o.Str("versionCode"), out code)) code = 1;
                list.Add(new CatalogApp {
                    Package = pkg, Name = o.Str("APPNAME") == "" ? pkg : o.Str("APPNAME"), File = file,
                    VersionName = o.Str("versionName") == "" ? "1.0" : o.Str("versionName"), VersionCode = code,
                    Description = o.Str("description"), Present = SafeApk(file) != null
                });
            }
            return list;
        }
        string SafeApk(string name) {
            if (String.IsNullOrEmpty(name) || !name.EndsWith(".apk", StringComparison.OrdinalIgnoreCase) || name.Contains("/") || name.Contains("\\") || name.Contains("..")) return null;
            string path = Path.Combine(dir, "apks", name);
            return File.Exists(path) ? path : null;
        }
        string[] Hashes(string path) {
            var info = new FileInfo(path);
            string key = path + "|" + info.Length + "|" + info.LastWriteTimeUtc.Ticks;
            lock (hashes) {
                string[] cached;
                if (hashes.TryGetValue(key, out cached)) return cached;
            }
            string sha, md5;
            using (var f = File.OpenRead(path)) using (var h = SHA256.Create()) sha = Hex(h.ComputeHash(f));
            using (var f = File.OpenRead(path)) using (var h = MD5.Create()) md5 = Hex(h.ComputeHash(f));
            var result = new[] { sha, md5 };
            lock (hashes) hashes[key] = result;
            return result;
        }
        static string Hex(byte[] b) { var s = new StringBuilder(); foreach (byte x in b) s.Append(x.ToString("x2")); return s.ToString(); }
        public void Warm() { foreach (var a in Apps()) { string p = SafeApk(a.File); if (p != null) { try { Hashes(p); } catch (Exception) { } } } }

        List<JObj> Rows(List<CatalogApp> apps) {
            var rows = new List<JObj>();
            string dl = Catalog().Str("downloadBase");
            if (dl == "") dl = "http://vitota.venucia.com/download/";
            for (int i = 0; i < apps.Count; i++) {
                var a = apps[i];
                string path = SafeApk(a.File);
                if (path == null) continue;
                string[] h = Hashes(path);
                long size = new FileInfo(path).Length;
                rows.Add(new JObj()
                    .Add("activityEndTime", "2099-12-31 10:30:43").Add("activityId", 1000 + i)
                    .Add("activityName", a.Name).Add("activityStartTime", "2020-01-01 10:30:43").Add("activityType", 1)
                    .Add("appIcon", "").Add("appIconMax", "").Add("appId", 100 + i)
                    .Add("appName", a.Name).Add("appType", "1").Add("appVersionId", 1000 + i)
                    .Add("avMatCarType", "p32sccs2plus,NHE32S")
                    .Add("avMatDcmType", "NHE32R,NHX42R,NHX42S,NHE32S,NHX21G,NHX21J,NHX21F,NHX21C,NHX42Q,NHX42P,NHE42Q,NHE42P,NHE21J,NHE21H,NHE21G,NHE21F,NHE21C,NHE21E")
                    .Add("carNumber", 0).Add("fileName", a.File).Add("internal", 0)
                    .Add("isEnableNewCar", 1).Add("isMedia", "0").Add("osVersion", "")
                    .Add("packageName", a.Package).Add("shieldLabel", "")
                    .Add("status", 2).Add("storeVersionCode", "").Add("upgradeType", 1)
                    .Add("versionCode", a.VersionCode).Add("versionFile", dl + a.File)
                    .Add("versionFileHashCode", h[0])
                    .Add("versionFileHashCodeSign", "").Add("versionFileSign", "")
                    .Add("versionId", 1000 + i).Add("versionMd5", h[1])
                    .Add("versionName", a.VersionName).Add("versionSize", size)
                    .Add("shortDesc", a.Description).Add("versionDesc", a.Description));
            }
            return rows;
        }

        bool SendApk(Request req, Stream s, string name, bool keep, bool head) {
            string path = SafeApk(name);
            if (path == null) return false;
            using (var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 65536)) {
                long total = file.Length, from = 0, to = total - 1;
                int status = 200;
                string range = req.Header("Range");
                if (range != null && range.StartsWith("bytes=", StringComparison.OrdinalIgnoreCase) && !range.Contains(",")) {
                    string[] r = range.Substring(6).Split('-');
                    long a, b;
                    if (r.Length == 2) {
                        if (r[0] == "" && Int64.TryParse(r[1], out b)) { from = Math.Max(0, total - b); status = 206; }
                        else if (Int64.TryParse(r[0], out a)) {
                            from = a; status = 206;
                            if (r[1] != "" && Int64.TryParse(r[1], out b)) to = Math.Min(b, total - 1);
                        }
                    }
                    if (from >= total || from > to) {
                        var bad = Encoding.ASCII.GetBytes("HTTP/1.1 416 Range Not Satisfiable\r\nContent-Range: bytes */" + total + "\r\nContent-Length: 0\r\nConnection: " + (keep ? "keep-alive" : "close") + "\r\n\r\n");
                        s.Write(bad, 0, bad.Length); s.Flush();
                        return true;
                    }
                }
                long length = to - from + 1;
                var h = new StringBuilder();
                h.Append("HTTP/1.1 ").Append(status).Append(' ').Append(Reason(status)).Append("\r\n");
                h.Append("Server: qashqai-store\r\nContent-Type: application/vnd.android.package-archive\r\n");
                h.Append("Content-Disposition: attachment; filename=\"").Append(name).Append("\"\r\n");
                h.Append("Accept-Ranges: bytes\r\nContent-Length: ").Append(length).Append("\r\n");
                if (status == 206) h.Append("Content-Range: bytes ").Append(from).Append('-').Append(to).Append('/').Append(total).Append("\r\n");
                h.Append("Connection: ").Append(keep ? "keep-alive" : "close").Append("\r\n\r\n");
                byte[] header = Encoding.ASCII.GetBytes(h.ToString());
                s.Write(header, 0, header.Length);
                if (head) { s.Flush(); return true; }
                Note(req, "скачивает " + name + (from > 0 ? " (докачка)" : ""));
                file.Position = from;
                var buffer = new byte[65536];
                long sent = 0, reported = 0;
                var progress = Progress;
                while (sent < length) {
                    int n = file.Read(buffer, 0, (int)Math.Min(buffer.Length, length - sent));
                    if (n <= 0) break;
                    s.Write(buffer, 0, n);
                    sent += n;
                    if (progress != null && (sent - reported > total / 50 || sent == length)) {
                        reported = sent;
                        try { progress(req.Client, name, from + sent, total); } catch (Exception) { }
                    }
                }
                s.Flush();
            }
            return true;
        }

        public JObj Health() {
            var apks = new List<object>();
            try { apks.AddRange(System.IO.Directory.GetFiles(Path.Combine(dir, "apks"), "*.apk").Select(p => (object)Path.GetFileName(p))); } catch (Exception) { }
            return new JObj().Add("status", "ok").Add("server_version", Version)
                .Add("catalog_path", Path.Combine(dir, "catalog.json")).Add("apks", apks)
                .Add("catalog_apps", Apps().Select(a => (object)a.Package).ToList()).Add("https_cert", Https);
        }

        void Record(Request req) {
            try {
                string body;
                int shown = Math.Min(req.Body.Length, 8192);
                try {
                    body = new UTF8Encoding(false, true).GetString(req.Body, 0, shown);
                    if (req.Body.Length > shown) body += "...<+" + (req.Body.Length - shown) + " bytes>";
                } catch (ArgumentException) { body = "<" + req.Body.Length + " bytes binary>"; }
                var headers = new JObj();
                foreach (var kv in req.Headers) headers.Add(kv.Key.ToLowerInvariant(), kv.Value);
                var entry = new JObj().Add("ts", DateTime.Now.ToString("s", CultureInfo.InvariantCulture))
                    .Add("client", req.Client.ToString()).Add("method", req.Method).Add("host", req.Host)
                    .Add("path", req.Path).Add("query", req.Query).Add("headers", headers).Add("body", body);
                lock (logLock) File.AppendAllText(Path.Combine(dir, "logs", "requests.jsonl"), Json.Write(entry) + "\n", new UTF8Encoding(false));
            } catch (Exception) { }
            var h = Log; if (h != null) h(">> " + req.Method + " " + req.Host + req.Path + " от " + req.Client);
        }

        internal static X509Certificate2 LoadCertificate(string crtPath, string keyPath) {
            if (!File.Exists(crtPath) || !File.Exists(keyPath)) throw new FileNotFoundException("Нет certs\\server.crt или certs\\server.key — HTTPS не запущен.");
            byte[] der = Pem(File.ReadAllText(crtPath), "CERTIFICATE");
            string keyText = File.ReadAllText(keyPath);
            RSAParameters p;
            if (keyText.Contains("BEGIN RSA PRIVATE KEY")) p = Pkcs1(Pem(keyText, "RSA PRIVATE KEY"));
            else if (keyText.Contains("BEGIN PRIVATE KEY")) p = Pkcs8(Pem(keyText, "PRIVATE KEY"));
            else throw new InvalidDataException("server.key: нужен ключ RSA в формате PEM.");
            using (var cert = new X509Certificate2(der))
            using (var rsa = new RSACryptoServiceProvider(new CspParameters { KeyContainerName = "QashqaiStore-" + Guid.NewGuid().ToString("N"), Flags = CspProviderFlags.NoFlags })) {
                rsa.PersistKeyInCsp = false;
                rsa.ImportParameters(p);
                using (var withKey = cert.CopyWithPrivateKey(rsa)) {
                    byte[] pfx = withKey.Export(X509ContentType.Pfx, "");
                    return new X509Certificate2(pfx, "", X509KeyStorageFlags.UserKeySet);
                }
            }
        }
        static byte[] Pem(string text, string label) {
            string begin = "-----BEGIN " + label + "-----", end = "-----END " + label + "-----";
            int a = text.IndexOf(begin, StringComparison.Ordinal), b = text.IndexOf(end, StringComparison.Ordinal);
            if (a < 0 || b < a) throw new InvalidDataException("В файле нет блока " + label + ".");
            return Convert.FromBase64String(text.Substring(a + begin.Length, b - a - begin.Length).Replace("\r", "").Replace("\n", "").Trim());
        }
        sealed class Der {
            readonly byte[] d; int p;
            public Der(byte[] data) { d = data; }
            int Length() {
                int b = d[p++];
                if (b < 0x80) return b;
                int n = b & 0x7F, len = 0;
                for (int i = 0; i < n; i++) len = (len << 8) | d[p++];
                return len;
            }
            public void Enter(byte tag) { if (d[p++] != tag) throw new InvalidDataException("Неожиданная структура ключа."); Length(); }
            public byte[] Take(byte tag) {
                if (d[p++] != tag) throw new InvalidDataException("Неожиданная структура ключа.");
                int len = Length(); var r = new byte[len]; Buffer.BlockCopy(d, p, r, 0, len); p += len; return r;
            }
            public void Skip() { p++; int len = Length(); p += len; }
        }
        static byte[] Unsigned(byte[] v, int size) {
            int start = 0;
            while (start < v.Length - 1 && v[start] == 0) start++;
            int len = v.Length - start;
            var r = new byte[Math.Max(size, len)];
            Buffer.BlockCopy(v, start, r, r.Length - len, len);
            return r;
        }
        internal static RSAParameters Pkcs1(byte[] der) {
            var r = new Der(der);
            r.Enter(0x30);
            r.Take(0x02);
            byte[] n = r.Take(0x02), e = r.Take(0x02), d = r.Take(0x02), p = r.Take(0x02), q = r.Take(0x02), dp = r.Take(0x02), dq = r.Take(0x02), qi = r.Take(0x02);
            byte[] modulus = Unsigned(n, 0);
            int half = (modulus.Length + 1) / 2;
            return new RSAParameters {
                Modulus = modulus, Exponent = Unsigned(e, 0), D = Unsigned(d, modulus.Length),
                P = Unsigned(p, half), Q = Unsigned(q, half), DP = Unsigned(dp, half), DQ = Unsigned(dq, half), InverseQ = Unsigned(qi, half)
            };
        }
        static RSAParameters Pkcs8(byte[] der) {
            var r = new Der(der);
            r.Enter(0x30);
            r.Take(0x02);
            r.Skip();
            return Pkcs1(r.Take(0x04));
        }

        public void Dispose() {
            stopped = true;
            try { if (http != null) http.Stop(); } catch (Exception) { }
            try { if (https != null) https.Stop(); } catch (Exception) { }
            try { if (certificate != null) certificate.Reset(); } catch (Exception) { }
        }
    }
}
