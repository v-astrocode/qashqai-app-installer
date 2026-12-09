using System;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Windows.Forms;

namespace Qashqai {
    internal static class Checks {
        static int passed;
        static void Check(bool valid, string name) {
            if (!valid) throw new Exception(name);
            Console.WriteLine("OK " + name); passed++;
        }
        static void TestSockets(IPAddress address) {
            bool v6 = address.AddressFamily == AddressFamily.InterNetworkV6;
            using (var socket = new UdpClient(new IPEndPoint(address, 0))) {
                int port = ((IPEndPoint)socket.Client.LocalEndPoint).Port;
                string owner = "PID " + Process.GetCurrentProcess().Id + " ";
                Check(Network.Owners(true, v6, port).Any(row => row.StartsWith(address + " ") && row.Contains(owner)), "UDP listener " + address);
            }
            var tcp = new TcpListener(address, 0);
            tcp.Start();
            try {
                int port = ((IPEndPoint)tcp.LocalEndpoint).Port;
                Check(Network.Owners(false, v6, port).Any(row => row.StartsWith(address + " ") &&
                    row.Contains("PID " + Process.GetCurrentProcess().Id + " ")), "TCP listener " + address);
            } finally { tcp.Stop(); }
        }
        static string Fetch(string url, string body, int[] range, out int status) {
            var request = (HttpWebRequest)WebRequest.Create(url);
            request.Timeout = 8000;
            request.ServerCertificateValidationCallback = (a, b, c, d) => true;
            if (range != null) request.AddRange(range[0], range[1]);
            if (body != null) {
                request.Method = "POST";
                request.ContentType = "application/x-www-form-urlencoded";
                byte[] data = System.Text.Encoding.UTF8.GetBytes(body);
                using (var s = request.GetRequestStream()) s.Write(data, 0, data.Length);
            }
            try {
                using (var response = (HttpWebResponse)request.GetResponse())
                using (var reader = new StreamReader(response.GetResponseStream())) { status = (int)response.StatusCode; return reader.ReadToEnd(); }
            } catch (WebException e) {
                var r = e.Response as HttpWebResponse;
                if (r == null) throw;
                status = (int)r.StatusCode; return "";
            }
        }
        static int FreePort() {
            var l = new TcpListener(IPAddress.Loopback, 0); l.Start();
            int port = ((IPEndPoint)l.LocalEndpoint).Port; l.Stop(); return port;
        }
        static void TestStore() {
            var parsed = Json.Parse("﻿{\"apps\": [{\"packageName\": \"a.b\", \"versionCode\": 3, \"x\": [true, null, 1.5, \"\\u0416\"]}]}") as JObj;
            var app = ((System.Collections.Generic.List<object>)parsed["apps"])[0] as JObj;
            Check(app.Str("packageName") == "a.b" && app.Str("versionCode") == "3" && Json.Write(app["x"]) == "[true, null, 1.5, \"\\u0416\"]", "JSON parse and write");
            string dir = Path.Combine(Path.GetTempPath(), "Qashqai-store-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Path.Combine(dir, "apks"));
            try {
                File.WriteAllText(Path.Combine(dir, "catalog.json"), "{\"apps\": [{\"packageName\": \"cn.test.app\", \"APPNAME\": \"Тест\", \"fileName\": \"test.apk\", \"versionCode\": 7, \"versionName\": \"1.7\"}, {\"packageName\": \"missing.app\", \"fileName\": \"missing.apk\"}]}", new System.Text.UTF8Encoding(true));
                byte[] apk = System.Text.Encoding.ASCII.GetBytes("0123456789abcdef");
                File.WriteAllBytes(Path.Combine(dir, "apks", "test.apk"), apk);
                string md5;
                using (var h = System.Security.Cryptography.MD5.Create()) md5 = BitConverter.ToString(h.ComputeHash(apk)).Replace("-", "").ToLowerInvariant();
                using (var server = new StoreServer(dir, 0, 0)) {
                    server.Start();
                    string root = "http://127.0.0.1:" + server.Port;
                    int status;
                    Check(Fetch(root + "/_health", null, null, out status).Contains("\"status\": \"ok\"") && status == 200, "store health");
                    string all = Fetch(root + "/", "api=iov.appStore.allPackageName", null, out status);
                    Check(all.IndexOf("com.szlanyou.appstore") > 0 && all.IndexOf("com.szlanyou.appstore") < all.IndexOf("cn.test.app"), "allPackageName lists the store app first");
                    string list = Fetch(root + "/api", "api=iov.appStore.appList&x=1", null, out status);
                    Check(list.Contains(md5) && list.Contains("http://vitota.venucia.com/download/test.apk") && !list.Contains("missing.apk") && list.Contains("\"versionCode\": 7"), "appList rows with hashes, only present files");
                    string detail = Fetch(root + "/", "{\"api\": \"iov.appStore.appDetail\", \"packageName\": \"cn.test.app\"}", null, out status);
                    Check(detail.Contains("\"appInfo\": {\"activityEndTime\""), "appDetail with JSON body");
                    Check(Fetch(root + "/download/test.apk", null, null, out status) == "0123456789abcdef" && status == 200, "APK download");
                    Check(Fetch(root + "/download/test.apk", null, new[] { 2, 5 }, out status) == "2345" && status == 206, "APK download resume (Range)");
                    string raw;
                    using (var client = new TcpClient("127.0.0.1", server.Port)) {
                        var stream = client.GetStream();
                        byte[] req = System.Text.Encoding.ASCII.GetBytes("GET /download/..%5C..%5Capks%5Ctest.apk HTTP/1.1\r\nHost: x\r\nConnection: close\r\n\r\n");
                        stream.Write(req, 0, req.Length);
                        raw = new StreamReader(stream).ReadToEnd();
                    }
                    Fetch(root + "/download/nothing.apk", null, null, out status);
                    Check(raw.StartsWith("HTTP/1.1 404") && status == 404, "download refuses paths outside apks");
                    Check(Fetch(root + "/x", "api=ly.app.tinker.latestPatch.get.v2", null, out status).Contains("patchUrl"), "tinker no-patch answer");
                    Check(server.Requests >= 3, "store activity is reported");
                }
                string kit = Path.GetFullPath(Path.Combine(Environment.CurrentDirectory, "..", "01_Сервер_на_компьютере", "server", "certs"));
                if (File.Exists(Path.Combine(kit, "server.key"))) {
                    Directory.CreateDirectory(Path.Combine(dir, "certs"));
                    File.Copy(Path.Combine(kit, "server.crt"), Path.Combine(dir, "certs", "server.crt"));
                    File.Copy(Path.Combine(kit, "server.key"), Path.Combine(dir, "certs", "server.key"));
                    using (var server = new StoreServer(dir, 0, FreePort())) {
                        server.Start();
                        int status;
                        Check(server.Https && Fetch("https://127.0.0.1:" + server.SecurePort + "/_health", null, null, out status).Contains("\"https_cert\": true"), "HTTPS with kit certificate (PEM RSA key)");
                    }
                } else Console.WriteLine("SKIP HTTPS: kit certificate not found");
            } finally { try { Directory.Delete(dir, true); } catch (Exception) { } }
        }
        static string Nav(string[] lines, string top, bool seen, bool skipped, string key, bool touch, out State state) {
            return NavProbe.Classify(lines, top, seen, skipped, key, touch, out state);
        }
        static void TestNavProbe() {
            State st;
            const string bridge = "12-08 22:01:02.100 I/ActivityTaskManager( 912): START u0 {act=android.intent.action.MAIN cat=[android.intent.category.LAUNCHER] flg=0x10200000 cmp=com.autonavi.amapauto/com.dfl.navi.hmi.view.StartupActivity} from uid 1000";
            const string yandex = "12-08 22:01:02.300 I/ActivityTaskManager( 912): START u0 {act=android.intent.action.MAIN cat=[android.intent.category.LAUNCHER] flg=0x10000000 pkg=ru.yandex.yandexnavi cmp=ru.yandex.yandexnavi/ru.yandex.yandexnavi.core.NavigatorActivity} from uid 10087";
            Check(Nav(new[] { bridge, yandex }, "ru.yandex.yandexnavi/ru.yandex.yandexnavi.core.NavigatorActivity", true, false, "", false, out st) == "Открылся Яндекс.Навигатор." && st == State.Ok, "NAV probe: Yandex on screen");
            string text = Nav(new[] { "12-08 22:01:02.100 I/ActivityTaskManager( 912): START u0 {flg=0x10000000 cmp=com.autonavi.amapauto/.hmi.NaviHomeActivity (has extras)} from uid 1000" }, "com.dfl.launcher/.MainActivity", true, false, "", false, out st);
            Check(text.Contains("com.autonavi.amapauto.hmi.NaviHomeActivity") && st == State.Bad, "NAV probe: unknown Amap screen");
            text = Nav(new[] { "12-08 22:01:02.100 W/ActivityManager( 912): Unable to start service Intent { act=com.autonavi.amapauto.ACTION_SHOW pkg=com.autonavi.amapauto } U=0: not found" }, "", true, false, "", true, out st);
            Check(text.Contains("com.autonavi.amapauto.ACTION_SHOW") && st == State.Bad, "NAV probe: service action without component");
            text = Nav(new[] { "12-08 22:01:02.100 W/ActivityManager( 912): Unable to start service Intent { cmp=com.autonavi.amapauto/.service.AutoService } U=0: not found" }, "", true, false, "", true, out st);
            Check(text.Contains("com.autonavi.amapauto.service.AutoService"), "NAV probe: service component");
            Check(NavProbe.Services("Unable to start service Intent { act=a.b pkg=com.other } U=0: not found").Count == 0, "NAV probe: foreign services ignored");
            text = Nav(new[] { bridge, "12-08 22:01:02.200 E/AndroidRuntime( 3001): FATAL EXCEPTION: main", "12-08 22:01:02.200 E/AndroidRuntime( 3001): Process: ru.yandex.yandexnavi, PID: 3001" }, "", true, false, "", false, out st);
            Check(text == "Яндекс.Навигатор падает при запуске.", "NAV probe: Yandex crash");
            text = Nav(new[] { bridge, "12-08 22:01:02.200 E/AndroidRuntime( 3001): FATAL EXCEPTION: main", "12-08 22:01:02.200 E/AndroidRuntime( 3001): Process: com.autonavi.amapauto, PID: 3001" }, "", true, false, "", false, out st);
            Check(text == "Мост падает при запуске.", "NAV probe: bridge crash");
            text = Nav(new[] { bridge, "12-08 22:01:02.200 W/ActivityTaskManager( 912): Background activity start [callingPackage: com.autonavi.amapauto; callingUid: 1000]" }, "", true, false, "", false, out st);
            Check(text.StartsWith("Android заблокировал"), "NAV probe: background start block");
            Check(Nav(new[] { bridge }, "com.dfl.launcher/.MainActivity", true, false, "", false, out st) == "Мост запустился, Навигатор не открылся.", "NAV probe: bridge started, no Yandex");
            Check(Nav(new[] { "KEY /dev/input/event2: EV_KEY       KEY_NAVIGATION       DOWN" }, "", true, false, "KEY_NAVIGATION", false, out st).Contains("KEY_NAVIGATION нажата"), "NAV probe: key without launch");
            Check(Nav(new string[0], "", false, false, "", false, out st).StartsWith("Нажатие не замечено") && st == State.Warn, "NAV probe: nothing seen");
            Check(Nav(new string[0], "", false, true, "", true, out st) == "Пропущено." && st == State.Warn, "NAV probe: skipped");
            Check("Android не нашёл".ToLowerFirst() == "Android не нашёл" && "Мост падает".ToLowerFirst() == "мост падает" && "Яндекс падает".ToLowerFirst() == "Яндекс падает", "NAV probe: verdict casing");
        }
        [STAThread] static int Main(string[] args) {
            if (args.Length != 0) {
                if (args[0] == "echo") { Console.OutputEncoding = System.Text.Encoding.UTF8; Console.Write(args[1]); return 0; }
                if (args.Length == 5 && args[0] == "-t" && args[1] == "7" && args[2] == "install" && args[3] == "-r" && File.Exists(args[4])) {
                    if (Path.GetFileName(args[4]).StartsWith("failed")) { Console.WriteLine("Failure [INSTALL_FAILED_TEST]"); return 0; }
                    Console.WriteLine("Success"); return 0;
                }
                return 3;
            }
            var targets = Adb.ParseDevices("List of devices attached\r\nusb1 device product:x model:Head_Unit transport_id:7\r\nusb2 unauthorized transport_id:11\np3 offline transport_id:12\nold device\n");
            Check(targets.Count == 4 && targets[0].Ready && targets[0].Model == "Head Unit" && targets[0].Transport == "7","multiple devices and selected transport");
            Check(!targets.Skip(1).Any(t => t.Ready),"unauthorized / offline / missing transport ID");
            Check(Adb.ParseDevices("List of devices attached\n").Count == 0,"no devices");
            string services = "x _adb-tls-pairing._tcp. 10.11.12.13:40123\nx _adb-tls-connect._tcp. 10.11.12.13:41000\ny _adb-tls-pairing._tcp. [fd00::1]:54321";
            Check(Adb.PairServices(services).Length == 2,"only advertised pairing services");
            Check(!Adb.Endpoint("10.1.1.1:65536") && !Adb.Endpoint("1.2.3.400:12") && !Adb.Endpoint("1.2.3.4:0") && !Adb.Endpoint("host:123;dir"),"invalid endpoints");
            string exe = Assembly.GetExecutingAssembly().Location;
            string value = "Тест пробелов (x) \"quoted\" x\\";
            Check(Adb.Run(exe, 5, null, "echo", value) == value, "Unicode and escaped arguments");
            var streamed = new System.Collections.Generic.List<string>();
            var echoStream = Adb.Stream(exe, l => { lock (streamed) streamed.Add(l); }, "echo", "поток");
            echoStream.WaitForExit(5000);
            System.Threading.Thread.Sleep(300);
            Adb.Stop(echoStream);
            lock (streamed) Check(streamed.Contains("поток"), "streamed ADB output");
            string temp = Path.Combine(Path.GetTempPath(), "Qashqai-test-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(temp);
            try {
                string ok = Path.Combine(temp, "Тест (1).apk"), fail = Path.Combine(temp, "failed.apk");
                File.WriteAllText(ok,"fixture"); File.WriteAllText(fail,"fixture");
                Check(Adb.Install(exe, targets[0], ok).Contains("Тест (1).apk"),"install response and selected transport");
                bool rejected = false; try { Adb.Install(exe, targets[0], fail); } catch (IOException) { rejected = true; }
                Check(rejected, "Android failure despite exit code zero");
                rejected = false; try { Adb.Install(exe, targets[1], ok); } catch (IOException) { rejected = true; }
                Check(rejected, "unauthorized device blocked");
                File.Delete(ok); File.Delete(fail);
                string zip = Path.Combine(temp, "fixture.zip"), dest = Path.Combine(temp, "platform-tools");
                using (var stream = File.Create(zip)) using (var archive = new ZipArchive(stream, ZipArchiveMode.Create))
                    using (var writer = new StreamWriter(archive.CreateEntry("platform-tools/adb.exe").Open())) writer.Write("fixture");
                rejected = false; try { Adb.ImportTools(zip, dest); } catch (IOException) { rejected = true; }
                Check(rejected && !Directory.Exists(dest), "incomplete SDK archive leaves no installed files");
                using (var stream = File.Open(zip, FileMode.Open)) using (var archive = new ZipArchive(stream, ZipArchiveMode.Update))
                    foreach (string part in new[] {"AdbWinApi.dll","AdbWinUsbApi.dll","source.properties","NOTICE.txt","../unexpected.txt"})
                        using (var writer = new StreamWriter(archive.CreateEntry("platform-tools/" + part).Open())) writer.Write("fixture");
                Adb.ImportTools(zip, dest); Adb.ImportTools(zip, dest);
                Check(File.Exists(Path.Combine(dest,"adb.exe")) && Directory.GetFiles(dest).Length == 5 && !File.Exists(Path.Combine(temp,"unexpected.txt")), "SDK import, fixed filenames and retry");
                foreach (string item in Directory.GetFiles(dest)) File.Delete(item);
                Directory.Delete(dest); File.Delete(zip);
            } finally { Directory.Delete(temp); }
            TestSockets(IPAddress.Loopback);
            if (Socket.OSSupportsIPv6) TestSockets(IPAddress.IPv6Loopback);
            int dnsPort;
            using (var probe = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0))) dnsPort = ((IPEndPoint)probe.Client.LocalEndPoint).Port;
            using (var auto = new DnsRedirect(0, new IPEndPoint(IPAddress.Loopback, 9))) {
                Check(auto.TargetFor(IPAddress.Loopback) == "127.0.0.1" && auto.TargetFor(IPAddress.Parse("8.8.8.8")) == Network.LocalAddressFor(IPAddress.Parse("8.8.8.8")), "DNS answers with the address facing the client");
            }
            using (var redirect = new DnsRedirect(dnsPort, new IPEndPoint(IPAddress.Loopback, 9))) {
                redirect.Target = "192.168.137.99";
                redirect.Start();
                Check(redirect.Ask("nvitapp.venucia.com", "127.0.0.1") == "192.168.137.99", "DNS redirects store domains to target");
                Check(DnsRedirect.Matches("pkiapp.dongfeng-nissan.com.cn") && DnsRedirect.Matches("venucia.com") && !DnsRedirect.Matches("example.com"), "store domain suffixes only");
                int questionEnd;
                byte[] query = DnsRedirect.BuildQuery(7, "a.b.example", 1);
                Check(DnsRedirect.ReadName(query, 12, out questionEnd) == "a.b.example" && query.Length == questionEnd + 4, "DNS query build and name parse");
                using (var socket = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp)) {
                    socket.ReceiveTimeout = 4000;
                    socket.SendTo(DnsRedirect.BuildQuery(0x0901, "example.com", 1), new IPEndPoint(IPAddress.Loopback, dnsPort));
                    byte[] buffer = new byte[512];
                    int size = socket.Receive(buffer);
                    Check(size >= 12 && (buffer[2] & 0x80) != 0 && (buffer[3] & 0x0F) == 2, "SERVFAIL when upstream is unreachable");
                }
                using (var client = new TcpClient()) {
                    client.Connect(IPAddress.Loopback, dnsPort);
                    byte[] framed = DnsRedirect.BuildQuery(0x0902, "nvitapp.venucia.com", 1);
                    byte[] packet = new byte[framed.Length + 2];
                    packet[0] = (byte)(framed.Length >> 8); packet[1] = (byte)framed.Length;
                    Array.Copy(framed, 0, packet, 2, framed.Length);
                    NetworkStream stream = client.GetStream();
                    stream.Write(packet, 0, packet.Length);
                    byte[] prefix = new byte[2];
                    int read = 0;
                    while (read < 2) { int part = stream.Read(prefix, read, 2 - read); if (part <= 0) break; read += part; }
                    byte[] answer = new byte[prefix[0] * 256 + prefix[1]];
                    read = 0;
                    while (read < answer.Length) { int part = stream.Read(answer, read, answer.Length - read); if (part <= 0) break; read += part; }
                    Check(DnsRedirect.ParseA(answer, answer.Length) == "192.168.137.99", "DNS over TCP redirects too");
                }
            }
            string unpack = Path.Combine(Path.GetTempPath(), "Qashqai-files-" + Guid.NewGuid().ToString("N"));
            try {
                string got = Embedded.Extract(unpack);
                Check(got == unpack && File.Exists(Path.Combine(unpack, "store", "catalog.json")) && File.Exists(Path.Combine(unpack, "store", "certs", "server.key"))
                    && File.Exists(Path.Combine(unpack, "usb", "Autoboot_VerityCert")) && File.Exists(Path.Combine(unpack, "usb", "cert", "com.szlanyou.usercenter", "stair.cer"))
                    && new FileInfo(Path.Combine(unpack, "NaviBridge.apk")).Length > 100000 && StoreFiles.Valid(Path.Combine(unpack, "store")), "embedded store, certificates and NaviBridge unpack");
                DateTime first = File.GetLastWriteTimeUtc(Path.Combine(unpack, "store", "apks", "AdbEnabler.apk"));
                Embedded.Extract(unpack);
                Check(File.GetLastWriteTimeUtc(Path.Combine(unpack, "store", "apks", "AdbEnabler.apk")) == first, "unchanged embedded files are not rewritten");
                string bridge = File.ReadAllText(Path.Combine(unpack, "swc", "swc_bridge.sh"));
                Check(bridge.StartsWith("#!/vendor/bin/sh\n") && bridge.IndexOf("\r", StringComparison.Ordinal) < 0 && bridge.Contains("P200 SWC bridge"), "steering wheel bridge script shebang, LF and marker");
                Check(bridge.Contains("*\"gotSystemKeyValueAndState---[27,1]\"*|*\"gotSystemKeyValueAndState---[27,2]\"*)\n        input keyevent 87") && bridge.Contains("*\"gotSystemKeyValueAndState---[26,1]\"*|*\"gotSystemKeyValueAndState---[26,2]\"*)\n        input keyevent 88"), "steering wheel bridge: next=27->87, prev=26->88");
                Check(bridge.Contains("onKeyEventChanged:295,isDown:false") && bridge.Contains("onKeyEventChanged:292,isDown:false"), "steering wheel bridge: MEDIA and HOME handling");
                Check(new FileInfo(Path.Combine(unpack, "swc", "listenshell.sh.orig")).Length == 2120, "stock listenshell.sh backup embedded");
                string[] keys = System.Text.RegularExpressions.Regex.Matches(bridge, @"---\[(\d+),[12]\]""\*\)\n\s+input keyevent (\d+)").Cast<System.Text.RegularExpressions.Match>().Select(m => m.Groups[1].Value + ">" + m.Groups[2].Value).ToArray();
                Check(keys.Length == 2 && keys[0] == "27>87" && keys[1] == "26>88", "key mapping: next=27->87, prev=26->88");
                using (var embedded = new StoreServer(Path.Combine(unpack, "store"), 0, FreePort())) {
                    embedded.Start();
                    Check(embedded.Https && embedded.Apps().Count == 1 && embedded.Apps()[0].Present, "embedded store starts with HTTPS and ADB по воздуху");
                }
            } finally { try { Directory.Delete(unpack, true); } catch (Exception) { } }
            TestStore();
            string report = Network.Report();
            Check(report.Contains("IPv4") && report.Contains("UDP IPv4") && report.Contains("TCP IPv6"),"live Windows network report");
            Check(Network.RouteTo(IPAddress.Loopback) == "", "loopback excluded from device routing");
            var localIp = System.Net.NetworkInformation.NetworkInterface.GetAllNetworkInterfaces()
                .Where(n => n.OperationalStatus == System.Net.NetworkInformation.OperationalStatus.Up)
                .SelectMany(n => n.GetIPProperties().UnicastAddresses).Select(a => a.Address)
                .FirstOrDefault(a => a.AddressFamily == AddressFamily.InterNetwork && !IPAddress.IsLoopback(a) && !a.ToString().StartsWith("169.254."));
            if (localIp != null) Check(Network.RouteTo(localIp).Contains(localIp + " → " + localIp), "Windows route and selected source address");
            TestNavProbe();
            using (var wizard = new Wizard()) {
                wizard.CreateControl();
                Check(wizard.Controls.Count > 0, "WinForms wizard initializes");
            }
            using (var dialog = new NavProbeDialog("adb.exe", "x", s => { })) {
                dialog.CreateControl();
                Check(dialog.Controls.Count > 0, "NAV probe dialog initializes");
            }
            Console.WriteLine("Passed: " + passed); return 0;
        }
    }
}
