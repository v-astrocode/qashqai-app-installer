using System;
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

        public static bool IsAdmin() {
            using (var identity = System.Security.Principal.WindowsIdentity.GetCurrent()) {
                var principal = new System.Security.Principal.WindowsPrincipal(identity);
                return principal.IsInRole(System.Security.Principal.WindowsBuiltInRole.Administrator);
            }
        }
        // 1 = включён, 0 = отключён, -1 = прочитать не удалось.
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
            // Зависимую службу раздача держит за собой; останавливаем обе, затем поднимаем SharedAccess.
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
            using (var check = new ServiceController("SharedAccess")) return "SharedAccess: " + check.Status + ".";
        }
        public static string DisableDnsProxy() {
            using (var key = Registry.LocalMachine.OpenSubKey(Parameters, true)) {
                if (key == null) throw new InvalidOperationException("Не открывается раздел SharedAccess в реестре.");
                key.SetValue("EnableDnsProxy", 0, RegistryValueKind.DWord);
            }
            return RestartSharedAccess();
        }
        public static string EnableDnsProxy() {
            try {
                using (var key = Registry.LocalMachine.OpenSubKey(Parameters, true)) {
                    if (key != null) key.SetValue("EnableDnsProxy", 1, RegistryValueKind.DWord);
                }
                return RestartSharedAccess();
            } catch (Exception e) { throw new InvalidOperationException("Не удалось вернуть DNS-прокси: " + e.GetBaseException().Message); }
        }
        // Ждёт, пока порт 53 освободится (после перезапуска SharedAccess).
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
            Run("netsh", "advfirewall firewall delete rule name=\"P200 Store Server\"");
            Run("netsh", "advfirewall firewall delete rule name=\"P200 Store Server UDP\"");
            Run("netsh", "advfirewall firewall add rule name=\"P200 Store Server\" dir=in action=allow protocol=TCP localport=53,80,443");
            Run("netsh", "advfirewall firewall add rule name=\"P200 Store Server UDP\" dir=in action=allow protocol=UDP localport=53");
        }
        static void Run(string exe, string arguments) {
            var info = new ProcessStartInfo(exe, arguments) { UseShellExecute = false, CreateNoWindow = true };
            using (Process p = Process.Start(info)) p.WaitForExit(15000);
        }

        // Полный сценарий из «Хот-спот_порт_53_инструкция.txt»: сам находит IP, освобождает порт 53,
        // запускает подмену и включает хот-спот обратно. log получает строки прогресса.
        public static string Fix(Action<string> log, DnsRedirect dns) {
            var steps = new StringBuilder();
            Action<string> say = m => { steps.AppendLine(m); if (log != null) log(m); };
            say("Шаг 1. Определяю адрес хот-спота…");
            string address = HotspotAddress();
            dns.Target = address;
            say("    Адрес ноутбука в хот-споте: " + address);
            say("Шаг 2. Выключаю хот-спот на время исправления…");
            try { say("    " + Network.StopHotspot()); }
            catch (Exception e) { say("    Не удалось выключить: " + e.GetBaseException().Message + " — продолжаю."); }
            say("Шаг 3. Отключаю DNS-прокси Windows и перезапускаю SharedAccess…");
            say("    " + DisableDnsProxy());
            say("Шаг 4. Жду освобождения порта 53…");
            string owner;
            if (!WaitPortFree(12, out owner))
                throw new InvalidOperationException("Порт 53 остался занят: " + owner +
                    ". Обычно это VPN, антивирус или другая программа — закройте её и повторите.");
            say("    Порт 53 свободен.");
            say("Шаг 5. Запускаю подмену DNS на порту 53…");
            dns.Start();
            say("    Подмена запущена. Домены магазина идут на " + address + ", остальные — на обычный DNS 8.8.8.8.");
            say("Шаг 6. Включаю хот-спот обратно…");
            try { say("    " + Network.StartHotspot()); }
            catch (Exception e) { say("    Включите «Мобильный хот-спот» вручную: " + e.GetBaseException().Message); }
            string fresh = Network.HotspotIPv4();
            if (fresh != null && fresh != address) { address = fresh; dns.Target = address; say("    Адрес уточнён: " + address); }
            say("Шаг 7. Открываю порты 53, 80, 443 в брандмауэре…");
            Firewall();
            say("    Готово.");
            say("Шаг 8. Проверяю…");
            say(Verify(dns, address));
            return steps.ToString();
        }
        public static string Verify(DnsRedirect dns, string address) {
            var lines = new List<string>();
            try {
                var sockets = Network.Owners(true, false, 53);
                int mine = Process.GetCurrentProcess().Id;
                bool own = sockets.Any(s => s.Contains("PID " + mine + " "));
                lines.Add(own ? "    UDP 53 слушает мастер (PID " + mine + ") — правильно." :
                    "    UDP 53 слушает НЕ мастер: " + String.Join("; ", sockets.ToArray()));
            } catch (Exception e) { lines.Add("    Порт 53 проверить не удалось: " + e.GetBaseException().Message); }
            try {
                string answer = dns.Ask("nvitapp.venucia.com", address);
                lines.Add(answer == address ? "    DNS-проверка: nvitapp.venucia.com -> " + address + " — работает." :
                    "    DNS-проверка вернула «" + answer + "» вместо " + address + ".");
            } catch (Exception e) { lines.Add("    DNS-проверка не удалась: " + e.GetBaseException().Message); }
            return String.Join(Environment.NewLine, lines.ToArray());
        }
    }

    // Крошечный DNS-сервер: домены магазина -> этот компьютер, остальное -> обычный DNS.
    // Заменяет dns_redirect.py из комплекта, чтобы мастер не зависел от Python.
    internal sealed class DnsRedirect : IDisposable {
        public static readonly string[] Suffixes = { "venucia.com", "dongfeng-nissan.com.cn" };
        Socket udp;
        TcpListener tcp;
        Thread udpLoop, tcpLoop;
        volatile bool stopped;
        volatile string target;
        readonly IPEndPoint upstream;
        readonly int port;
        public int Port { get { return port; } }
        public event Action<string> Log;
        public string Target { get { return target; } set { target = value; } }

        public DnsRedirect(int listenPort) : this(listenPort, new IPEndPoint(IPAddress.Parse("8.8.8.8"), 53)) { }
        public DnsRedirect(int listenPort, IPEndPoint upstreamServer) { port = listenPort; upstream = upstreamServer; }

        public void Start() {
            udp = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
            udp.ExclusiveAddressUse = true;
            udp.Bind(new IPEndPoint(IPAddress.Any, port)); // занятый порт даст исключение 10048
            tcp = new TcpListener(IPAddress.Any, port);
            tcp.Server.ExclusiveAddressUse = true;
            tcp.Start();
            udpLoop = new Thread(UdpAccept) { IsBackground = true, Name = "dns-udp" };
            tcpLoop = new Thread(TcpAccept) { IsBackground = true, Name = "dns-tcp" };
            udpLoop.Start(); tcpLoop.Start();
        }
        void Note(string line) { var handler = Log; if (handler != null) handler(line); }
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
                    try { byte[] response = Answer(query); if (response != null) udp.SendTo(response, to); }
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
                        byte[] response = Answer(query, true);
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
        byte[] Answer(byte[] query) { return Answer(query, false); }
        byte[] Answer(byte[] query, bool viaTcp) {
            if (query.Length < 12) return null;
            string name = ReadName(query, 12);
            if (name == null) return null;
            if (Matches(name)) {
                Note("[REDIRECT] " + name + " -> " + target);
                return RedirectResponse(query);
            }
            try {
                byte[] proxied = viaTcp ? ProxyTcp(query) : ProxyUdp(query);
                if (proxied != null) return proxied;
            } catch (Exception e) { Note("[upstream fail] " + name + " (" + e.GetBaseException().Message + ")"); }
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
        byte[] RedirectResponse(byte[] query) {
            int questionEnd = QuestionEnd(query);
            int qtype = query[questionEnd - 4] * 256 + query[questionEnd - 3];
            ushort flags = (ushort)(0x8000 | 0x0400 | ((query[2] & 0x01) << 8)); // ответ, авторитетный, RD из запроса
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
        byte[] ErrorResponse(byte[] query) {
            int questionEnd = QuestionEnd(query);
            ushort flags = (ushort)(0x8000 | ((query[2] & 0x01) << 8) | 0x0002); // SERVFAIL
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

        byte[] ProxyUdp(byte[] query) {
            using (var socket = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp)) {
                socket.SendTimeout = 4000; socket.ReceiveTimeout = 4000;
                socket.SendTo(query, upstream);
                byte[] buffer = new byte[4096];
                int size = socket.Receive(buffer);
                byte[] answer = new byte[size];
                Array.Copy(buffer, answer, size);
                return answer;
            }
        }
        byte[] ProxyTcp(byte[] query) {
            using (var socket = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp)) {
                socket.SendTimeout = 4000; socket.ReceiveTimeout = 4000;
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
        // Локальная проверка: шлёт запрос на собственный слушатель и возвращает первый A-адрес ответа.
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
            packet.Add(0x01); packet.Add(0x00); // стандартный запрос с рекурсией
            packet.Add(0x00); packet.Add(0x01); // один вопрос
            packet.Add(0x00); packet.Add(0x00); // ANCOUNT
            packet.Add(0x00); packet.Add(0x00); // NSCOUNT
            packet.Add(0x00); packet.Add(0x00); // ARCOUNT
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
            int position = end + 4; // за именем вопроса идут QTYPE и QCLASS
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
