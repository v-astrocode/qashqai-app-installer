using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.ServiceProcess;
using System.Text;
using System.Threading;
using Microsoft.Win32;

namespace Qashqai {
    internal static class Hotspot {
        const string Parameters = @"SYSTEM\CurrentControlSet\Services\SharedAccess\Parameters";
        public static volatile bool ProxyDisabledByUs;

        public static bool IsAdmin() {
            using (var identity = System.Security.Principal.WindowsIdentity.GetCurrent()) {
                var principal = new System.Security.Principal.WindowsPrincipal(identity);
                return principal.IsInRole(System.Security.Principal.WindowsBuiltInRole.Administrator);
            }
        }
        public static int DnsProxyEnabled() {
            try {
                using (var key = Registry.LocalMachine.OpenSubKey(Parameters)) {
                    if (key == null) return -1;
                    object value = key.GetValue("EnableDnsProxy");
                    return value == null ? 1 : (int)value;
                }
            } catch (Exception) { return -1; }
        }
        public static string HotspotAddress() {
            string live = Network.HotspotIPv4();
            if (live != null) return live;
            try {
                using (var key = Registry.LocalMachine.OpenSubKey(Parameters)) {
                    if (key == null) return "192.168.137.1";
                    foreach (string name in new[] { "StandaloneScopeAddress", "ScopeAddress" }) {
                        string value = key.GetValue(name) as string;
                        IPAddress parsed;
                        if (!String.IsNullOrWhiteSpace(value) && IPAddress.TryParse(value, out parsed)) return parsed.ToString();
                    }
                }
            } catch (Exception) { }
            return "192.168.137.1";
        }
        public static string RestartSharedAccess() {
            foreach (string name in new[] { "icssvc", "SharedAccess" }) {
                try {
                    using (var s = new ServiceController(name))
                        if (s.Status != ServiceControllerStatus.Stopped) {
                            s.Stop();
                            s.WaitForStatus(ServiceControllerStatus.Stopped, TimeSpan.FromSeconds(15));
                        }
                } catch (Exception) { }
            }
            using (var service = new ServiceController("SharedAccess")) {
                if (service.Status != ServiceControllerStatus.Running) {
                    service.Start();
                    service.WaitForStatus(ServiceControllerStatus.Running, TimeSpan.FromSeconds(15));
                }
            }
            try {
                using (var hotspotService = new ServiceController("icssvc"))
                    if (hotspotService.Status == ServiceControllerStatus.Stopped) hotspotService.Start();
            } catch (Exception) { }
            using (var check = new ServiceController("SharedAccess")) return "Служба SharedAccess: " + check.Status + ".";
        }
        public static string DisableDnsProxy() {
            using (var key = Registry.LocalMachine.OpenSubKey(Parameters, true)) {
                if (key == null) throw new InvalidOperationException("Не открывается раздел SharedAccess в реестре.");
                key.SetValue("EnableDnsProxy", 0, RegistryValueKind.DWord);
            }
            ProxyDisabledByUs = true;
            return RestartSharedAccess();
        }
        public static string EnableDnsProxy() {
            try {
                using (var key = Registry.LocalMachine.OpenSubKey(Parameters, true)) {
                    if (key != null) key.SetValue("EnableDnsProxy", 1, RegistryValueKind.DWord);
                }
                ProxyDisabledByUs = false;
                return RestartSharedAccess();
            } catch (Exception e) { throw new InvalidOperationException("Не удалось вернуть DNS-прокси: " + e.GetBaseException().Message); }
        }
        public static void RestoreIfChanged() {
            if (!ProxyDisabledByUs) return;
            try { EnableDnsProxy(); } catch (Exception) { }
        }
        public static bool WaitPortFree(int seconds, out string owner) {
            owner = "";
            for (int i = 0; i < seconds; i++) {
                try {
                    var sockets = Network.Owners(true, false, 53);
                    if (sockets.Count == 0) return true;
                    owner = String.Join("; ", sockets.ToArray());
                } catch (Exception e) { owner = e.GetBaseException().Message; }
                Thread.Sleep(1000);
            }
            return false;
        }
        public static void Firewall() {
            string exe = Process.GetCurrentProcess().MainModule.FileName;
            Run("netsh", "advfirewall firewall delete rule name=\"P200 Store Server\"");
            Run("netsh", "advfirewall firewall delete rule name=\"P200 Store Server UDP\"");
            Run("netsh", "advfirewall firewall delete rule name=\"Qashqai App Installer\"");
            Run("netsh", "advfirewall firewall add rule name=\"P200 Store Server\" dir=in action=allow protocol=TCP localport=53,80,443");
            Run("netsh", "advfirewall firewall add rule name=\"P200 Store Server UDP\" dir=in action=allow protocol=UDP localport=53");
            Run("netsh", "advfirewall firewall add rule name=\"Qashqai App Installer\" dir=in action=allow program=\"" + exe + "\" enable=yes");
        }
        static void Run(string exe, string arguments) {
            var info = new ProcessStartInfo(exe, arguments) { UseShellExecute = false, CreateNoWindow = true };
            using (Process p = Process.Start(info)) p.WaitForExit(15000);
        }

        public static List<int> PythonOn53() {
            var pids = new List<int>();
            try {
                foreach (string row in Network.Owners(true, false, 53).Concat(Network.Owners(false, false, 53))) {
                    int at = row.IndexOf("PID ", StringComparison.Ordinal);
                    if (at < 0 || row.IndexOf("python", StringComparison.OrdinalIgnoreCase) < 0) continue;
                    int pid;
                    if (Int32.TryParse(new string(row.Substring(at + 4).TakeWhile(Char.IsDigit).ToArray()), out pid)) pids.Add(pid);
                }
            } catch (Exception) { }
            return pids.Distinct().ToList();
        }

        public static void FreePort53(Action<string> say, bool hotspotMode) {
            string owner;
            var owners = new List<string>();
            try { owners = Network.Owners(true, false, 53); } catch (Exception) { }
            bool proxyOn = hotspotMode && DnsProxyEnabled() != 0;
            if (owners.Count == 0 && !proxyOn) { say("Порт 53 свободен."); return; }
            if (owners.Count == 0) {
                say("Хот-спот: отключаю DNS-прокси Windows (EnableDnsProxy = 0), чтобы он не занял порт 53…");
                try { say(Network.StopHotspot()); } catch (Exception e) { say("Не удалось выключить хот-спот: " + e.GetBaseException().Message + " — продолжаю."); }
                say(DisableDnsProxy());
                if (!WaitPortFree(15, out owner))
                    throw new InvalidOperationException("Порт 53 занят: " + owner + ". Закройте VPN, антивирус или программу, которая держит порт, и повторите.");
                say("Порт 53 свободен.");
                return;
            }
            say("Порт 53 занят: " + String.Join("; ", owners.ToArray()));
            var python = PythonOn53();
            if (python.Count > 0) {
                say("Это старая DNS-подмена на Python — закрываю её.");
                foreach (int pid in python) { try { using (var p = Process.GetProcessById(pid)) p.Kill(); } catch (Exception) { } }
                if (WaitPortFree(6, out owner)) { say("Порт 53 свободен."); return; }
            }
            bool svchost = owners.Any(o => o.IndexOf("svchost", StringComparison.OrdinalIgnoreCase) >= 0);
            if (!svchost && !hotspotMode)
                throw new InvalidOperationException("Порт 53 занят программой " + String.Join("; ", owners.ToArray()) +
                    ". Обычно это VPN, антивирус или «общий доступ к интернету». Закройте её и повторите.");
            if (hotspotMode) {
                say("Выключаю хот-спот на время перенастройки…");
                try { say(Network.StopHotspot()); } catch (Exception e) { say("Не удалось выключить: " + e.GetBaseException().Message + " — продолжаю."); }
            }
            say("Отключаю DNS-прокси Windows (EnableDnsProxy = 0) и перезапускаю SharedAccess…");
            say(DisableDnsProxy());
            if (!WaitPortFree(15, out owner))
                throw new InvalidOperationException("Порт 53 остался занят: " + owner + ". Закройте VPN, антивирус или программу, которая держит порт, и повторите.");
            say("Порт 53 свободен.");
        }
    }

    internal sealed class DnsRedirect : IDisposable {
        public static readonly string[] Suffixes = { "venucia.com", "dongfeng-nissan.com.cn" };
        Socket udp;
        TcpListener tcp;
        volatile bool stopped;
        volatile string target;
        readonly IPEndPoint[] upstreams;
        volatile int preferred;
        readonly int port;
        readonly ConcurrentDictionary<string, string> localFor = new ConcurrentDictionary<string, string>();
        public int Port { get { return port; } }
        public int Hits;
        public event Action<string> Log;
        public event Action<IPAddress, string> Redirected;
        public string Target { get { return target; } set { target = value; } }

        public DnsRedirect(int listenPort) : this(listenPort, new[] { "8.8.8.8", "77.88.8.8", "1.1.1.1" }.Select(a => new IPEndPoint(IPAddress.Parse(a), 53)).ToArray()) { }
        public DnsRedirect(int listenPort, IPEndPoint upstreamServer) : this(listenPort, new[] { upstreamServer }) { }
        public DnsRedirect(int listenPort, IPEndPoint[] upstreamServers) { port = listenPort; upstreams = upstreamServers; }

        public void Start() {
            udp = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
            udp.ExclusiveAddressUse = true;
            try { udp.IOControl(-1744830452, new byte[] { 0, 0, 0, 0 }, null); } catch (Exception) { }
            udp.Bind(new IPEndPoint(IPAddress.Any, port));
            tcp = new TcpListener(IPAddress.Any, port);
            tcp.Server.ExclusiveAddressUse = true;
            try { tcp.Start(); } catch (Exception) { udp.Close(); throw; }
            new Thread(UdpAccept) { IsBackground = true, Name = "dns-udp" }.Start();
            new Thread(TcpAccept) { IsBackground = true, Name = "dns-tcp" }.Start();
        }
        void Note(string line) { var handler = Log; if (handler != null) handler(line); }

        public string TargetFor(IPAddress client) {
            string fixedTarget = target;
            if (!String.IsNullOrEmpty(fixedTarget)) return fixedTarget;
            if (client == null || IPAddress.Any.Equals(client)) return Network.PrimaryIPv4() ?? "127.0.0.1";
            if (IPAddress.IsLoopback(client)) return "127.0.0.1";
            string key = client.ToString();
            string cached;
            if (localFor.TryGetValue(key, out cached)) return cached;
            string local = Network.LocalAddressFor(client) ?? Network.PrimaryIPv4() ?? "127.0.0.1";
            localFor[key] = local;
            return local;
        }

        void UdpAccept() {
            var buffer = new byte[4096];
            while (!stopped) {
                EndPoint remote = new IPEndPoint(IPAddress.Any, 0);
                int size;
                try { size = udp.ReceiveFrom(buffer, ref remote); }
                catch (Exception) { if (stopped) return; continue; }
                byte[] query = new byte[size];
                Array.Copy(buffer, query, size);
                EndPoint to = remote;
                ThreadPool.QueueUserWorkItem(delegate {
                    try { byte[] response = Answer(query, false, ((IPEndPoint)to).Address); if (response != null) udp.SendTo(response, to); }
                    catch (Exception) { }
                });
            }
        }
        void TcpAccept() {
            while (!stopped) {
                Socket client;
                try { client = tcp.AcceptSocket(); }
                catch (Exception) { if (stopped) return; continue; }
                ThreadPool.QueueUserWorkItem(delegate {
                    try {
                        client.ReceiveTimeout = 4000; client.SendTimeout = 4000;
                        byte[] prefix = Read(client, 2);
                        if (prefix == null) return;
                        int size = prefix[0] * 256 + prefix[1];
                        if (size < 12 || size > 4096) return;
                        byte[] query = Read(client, size);
                        if (query == null) return;
                        byte[] response = Answer(query, true, ((IPEndPoint)client.RemoteEndPoint).Address);
                        if (response == null) return;
                        byte[] framed = new byte[response.Length + 2];
                        framed[0] = (byte)(response.Length >> 8); framed[1] = (byte)response.Length;
                        Array.Copy(response, 0, framed, 2, response.Length);
                        client.Send(framed);
                    } catch (Exception) { }
                    finally { try { client.Close(); } catch (Exception) { } }
                });
            }
        }
        static byte[] Read(Socket socket, int size) {
            byte[] data = new byte[size];
            int read = 0;
            while (read < size) {
                int part = socket.Receive(data, read, size - read, SocketFlags.None);
                if (part <= 0) return null;
                read += part;
            }
            return data;
        }
        byte[] Answer(byte[] query, bool viaTcp, IPAddress client) {
            if (query.Length < 12) return null;
            string name = ReadName(query, 12);
            if (name == null) return null;
            if (Matches(name)) {
                string address = TargetFor(client);
                Interlocked.Increment(ref Hits);
                Note("[DNS] " + name + " -> " + address + "  (спросил " + client + ")");
                var h = Redirected; if (h != null) { try { h(client, name); } catch (Exception) { } }
                return RedirectResponse(query, address);
            }
            int start = preferred;
            for (int i = 0; i < upstreams.Length; i++) {
                int index = (start + i) % upstreams.Length;
                try {
                    byte[] proxied = viaTcp ? ProxyTcp(query, upstreams[index]) : ProxyUdp(query, upstreams[index]);
                    if (proxied != null) { preferred = index; return proxied; }
                } catch (Exception e) {
                    if (i == upstreams.Length - 1) Note("[DNS] нет ответа для " + name + " (" + e.GetBaseException().Message + ")");
                }
            }
            return ErrorResponse(query);
        }
        public static bool Matches(string name) {
            if (name == null) return false;
            name = name.TrimEnd('.');
            foreach (string suffix in Suffixes)
                if (String.Equals(name, suffix, StringComparison.OrdinalIgnoreCase) ||
                    name.EndsWith("." + suffix, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        internal static string ReadName(byte[] message, int offset) {
            int end;
            return ReadName(message, offset, out end);
        }
        internal static string ReadName(byte[] message, int offset, out int end) {
            var labels = new StringBuilder();
            end = -1;
            int position = offset, jumps = 0;
            while (true) {
                if (position >= message.Length) return null;
                int length = message[position];
                if (length == 0) { if (end < 0) end = position + 1; break; }
                if ((length & 0xC0) == 0xC0) {
                    if (position + 1 >= message.Length) return null;
                    int pointer = ((length & 0x3F) << 8) | message[position + 1];
                    if (pointer >= position || ++jumps > 8) return null;
                    if (end < 0) end = position + 2;
                    position = pointer;
                    continue;
                }
                if (position + 1 + length > message.Length) return null;
                if (labels.Length > 0) labels.Append('.');
                labels.Append(Encoding.ASCII.GetString(message, position + 1, length));
                position += 1 + length;
            }
            return labels.ToString();
        }
        static int QuestionEnd(byte[] query) {
            int end;
            ReadName(query, 12, out end);
            return end < 0 ? query.Length : Math.Min(query.Length, end + 4);
        }
        static byte[] RedirectResponse(byte[] query, string target) {
            int questionEnd = QuestionEnd(query);
            int qtype = query[questionEnd - 4] * 256 + query[questionEnd - 3];
            ushort flags = (ushort)(0x8000 | 0x0400 | ((query[2] & 0x01) << 8));
            IPAddress address = null;
            bool hasAddress = qtype == 1 && IPAddress.TryParse(target, out address);
            byte[] header = Header(query, flags, hasAddress ? (ushort)1 : (ushort)0);
            byte[] response = new byte[header.Length + (questionEnd - 12) + (hasAddress ? 16 : 0)];
            Array.Copy(header, response, header.Length);
            Array.Copy(query, 12, response, header.Length, questionEnd - 12);
            if (hasAddress) {
                int at = header.Length + (questionEnd - 12);
                byte[] record = { 0xC0, 0x0C, 0x00, 0x01, 0x00, 0x01, 0x00, 0x00, 0x00, 0x1E, 0x00, 0x04 };
                Array.Copy(record, 0, response, at, record.Length);
                Array.Copy(address.GetAddressBytes(), 0, response, at + record.Length, 4);
            }
            return response;
        }
        static byte[] ErrorResponse(byte[] query) {
            int questionEnd = QuestionEnd(query);
            ushort flags = (ushort)(0x8000 | ((query[2] & 0x01) << 8) | 0x0002);
            byte[] header = Header(query, flags, 0);
            byte[] response = new byte[header.Length + (questionEnd - 12)];
            Array.Copy(header, response, header.Length);
            Array.Copy(query, 12, response, header.Length, questionEnd - 12);
            return response;
        }
        static byte[] Header(byte[] query, ushort flags, ushort answers) {
            return new byte[] {
                query[0], query[1], (byte)(flags >> 8), (byte)flags,
                0x00, 0x01, (byte)(answers >> 8), (byte)answers,
                0x00, 0x00, 0x00, 0x00
            };
        }

        static byte[] ProxyUdp(byte[] query, IPEndPoint upstream) {
            using (var socket = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp)) {
                socket.SendTimeout = 2500; socket.ReceiveTimeout = 2500;
                socket.SendTo(query, upstream);
                byte[] buffer = new byte[4096];
                int size = socket.Receive(buffer);
                byte[] answer = new byte[size];
                Array.Copy(buffer, answer, size);
                return answer;
            }
        }
        static byte[] ProxyTcp(byte[] query, IPEndPoint upstream) {
            using (var socket = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp)) {
                socket.SendTimeout = 3000; socket.ReceiveTimeout = 3000;
                socket.Connect(upstream);
                byte[] framed = new byte[query.Length + 2];
                framed[0] = (byte)(query.Length >> 8); framed[1] = (byte)query.Length;
                Array.Copy(query, 0, framed, 2, query.Length);
                socket.Send(framed);
                byte[] prefix = Read(socket, 2);
                if (prefix == null) return null;
                return Read(socket, prefix[0] * 256 + prefix[1]);
            }
        }
        public string Ask(string name, string viaAddress) {
            byte[] query = BuildQuery(0x1234, name, 1);
            using (var socket = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp)) {
                socket.ReceiveTimeout = 3000;
                socket.SendTo(query, new IPEndPoint(IPAddress.Parse(viaAddress), port));
                byte[] buffer = new byte[4096];
                int size = socket.Receive(buffer);
                return ParseA(buffer, size) ?? "(без A-записи)";
            }
        }
        public static byte[] BuildQuery(ushort id, string name, ushort qtype) {
            var packet = new List<byte>();
            packet.Add((byte)(id >> 8)); packet.Add((byte)id);
            packet.Add(0x01); packet.Add(0x00);
            packet.Add(0x00); packet.Add(0x01);
            packet.Add(0x00); packet.Add(0x00);
            packet.Add(0x00); packet.Add(0x00);
            packet.Add(0x00); packet.Add(0x00);
            foreach (string label in name.TrimEnd('.').Split('.')) {
                packet.Add((byte)label.Length);
                packet.AddRange(Encoding.ASCII.GetBytes(label));
            }
            packet.Add(0x00);
            packet.Add((byte)(qtype >> 8)); packet.Add((byte)qtype);
            packet.Add(0x00); packet.Add(0x01);
            return packet.ToArray();
        }
        internal static string ParseA(byte[] message, int size) {
            int end;
            ReadName(message, 12, out end);
            if (end < 0 || end + 4 > size) return null;
            int answers = message[6] * 256 + message[7];
            int position = end + 4;
            for (int i = 0; i < answers; i++) {
                ReadName(message, position, out end);
                if (end < 0 || end + 10 > size) return null;
                int type = message[end] * 256 + message[end + 1];
                int length = message[end + 8] * 256 + message[end + 9];
                position = end + 10;
                if (type == 1 && length == 4 && position + 4 <= size)
                    return new IPAddress(new byte[] { message[position], message[position + 1], message[position + 2], message[position + 3] }).ToString();
                position += length;
            }
            return null;
        }
        public void Dispose() {
            stopped = true;
            try { if (udp != null) udp.Close(); } catch (Exception) { }
            try { if (tcp != null) tcp.Stop(); } catch (Exception) { }
        }
    }
}
