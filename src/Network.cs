using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.ServiceProcess;
using System.Threading;
using Microsoft.Win32;
using Windows.Networking.Connectivity;
using Windows.Networking.NetworkOperators;

namespace Qashqai {
    internal static class Network {
        static bool Usable(IPAddress address) {
            if (address.AddressFamily != AddressFamily.InterNetwork || IPAddress.IsLoopback(address)) return false;
            byte[] b = address.GetAddressBytes();
            return b[0] != 0 && b[0] < 224 && !(b[0] == 169 && b[1] == 254);
        }
        static string IPs(NetworkInterface nic) {
            return String.Join(", ", nic.GetIPProperties().UnicastAddresses.Select(a => a.Address).Where(Usable).Distinct());
        }
        [DllImport("iphlpapi.dll")] static extern uint GetBestRoute(uint destination, uint source, [Out] uint[] row);
        internal static string RouteTo(IPAddress peer) {
            if (!Usable(peer)) return "";
            var row = new uint[14];
            uint result = GetBestRoute(BitConverter.ToUInt32(peer.GetAddressBytes(),0), 0, row);
            if (result != 0) return "Windows не нашла маршрут к " + peer;
            using (var socket = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp)) {
                socket.Connect(new IPEndPoint(peer, 9));
                var local = ((IPEndPoint)socket.LocalEndPoint).Address;
                var gateway = new IPAddress(BitConverter.GetBytes(row[3]));
                return "Маршрут ПК: " + local + " → " + peer +
                    (row[3] == 0 || gateway.Equals(peer) ? " (локальная сеть)" : " через " + gateway);
            }
        }
        static bool WirelessDirect(NetworkInterface nic) {
            const string cls = @"SYSTEM\CurrentControlSet\Control\Class\{4d36e972-e325-11ce-bfc1-08002be10318}";
            using (var root = Registry.LocalMachine.OpenSubKey(cls)) {
                if (root == null) return false;
                foreach (string key in root.GetSubKeyNames().Where(n => n.Length == 4 && n.All(Char.IsDigit))) {
                    using (var adapter = root.OpenSubKey(key)) {
                        if (adapter != null && String.Equals(adapter.GetValue("NetCfgInstanceId") as string, nic.Id, StringComparison.OrdinalIgnoreCase))
                            return String.Equals(adapter.GetValue("ComponentId") as string, "ms_wf_wfd", StringComparison.OrdinalIgnoreCase)
                                || String.Equals(adapter.GetValue("MatchingDeviceId") as string, @"{5d624f94-8850-40c3-a3fa-a4fd2080baf3}\vwifimp_wfd", StringComparison.OrdinalIgnoreCase);
                    }
                }
            }
            return false;
        }
        static string FactError(Exception e) {
            var cause = e.GetBaseException();
            return cause.HResult == unchecked((int)0x80070426)
                ? "Сетевая служба Windows остановлена. Проверьте раздел Wi-Fi в параметрах Windows." : cause.Message;
        }
        static string Explain(string value) {
            switch (value) {
                case "DisabledByGroupPolicy": return "общий доступ запрещён политикой Windows";
                case "DisabledByHardwareLimitation": return "проверьте наличие Wi-Fi-адаптера и его драйвер";
                case "DisabledByOperator": return "оператор ограничил общий доступ";
                case "DisabledBySystemCapability": return "Windows ограничивает доступ приложения к управлению раздачей";
                case "WiFiDeviceOff": return "включите Wi-Fi на компьютере и проверьте режим «В самолёте»";
                case "NetworkLimitedConnectivity": return "Windows сообщает об ограниченном подключении";
                case "InTransition": case "OperationInProgress": return "Windows переключает режим раздачи";
                case "Off": return "выключен";
                default: return value;
            }
        }
        public static string StartHotspot() {
            if (!NetworkInterface.GetAllNetworkInterfaces().Any(n => n.NetworkInterfaceType == NetworkInterfaceType.Wireless80211))
                throw new InvalidOperationException("Windows не видит адаптер Wi-Fi. Подключите Wi-Fi-адаптер или используйте общую сеть роутера через Ethernet.");
            using (var wlan = new ServiceController("WlanSvc")) {
                if (wlan.Status == ServiceControllerStatus.Stopped) {
                    try { wlan.Start(); }
                    catch (InvalidOperationException e) { throw new InvalidOperationException("Не удалось запустить службу автонастройки WLAN. Проверьте её в службах Windows. " + FactError(e)); }
                }
                if (wlan.Status == ServiceControllerStatus.StartPending) wlan.WaitForStatus(ServiceControllerStatus.Running, TimeSpan.FromSeconds(10));
            }
            var profile = TetheringProfile();
            if (profile == null) throw new InvalidOperationException("Windows не включает хот-спот без подключения к сети. Подключите ноутбук к интернету (кабель, Wi-Fi или точка доступа телефона) и повторите.");
            var cap = NetworkOperatorTetheringManager.GetTetheringCapabilityFromConnectionProfile(profile);
            if (cap != TetheringCapability.Enabled) throw new InvalidOperationException(Explain(cap.ToString()) + " (" + cap + ").");
            var manager = NetworkOperatorTetheringManager.CreateFromConnectionProfile(profile);
            if (manager.TetheringOperationalState == TetheringOperationalState.On) return "Хот-спот уже включён.";
            if (manager.TetheringOperationalState == TetheringOperationalState.InTransition) return "Windows переключает хот-спот. Состояние обновится автоматически.";
            using (var timeout = new CancellationTokenSource(25000)) {
                var res = manager.StartTetheringAsync().AsTask(timeout.Token).GetAwaiter().GetResult();
                if (res.Status != TetheringOperationStatus.Success)
                    throw new InvalidOperationException(Explain(res.Status.ToString()) + ". " + res.AdditionalErrorMessage);
            }
            return manager.TetheringOperationalState == TetheringOperationalState.On ?
                "Windows включила хот-спот." : "Windows приняла запрос. Ожидается подтверждение состояния.";
        }
        static ConnectionProfile TetheringProfile() {
            var profile = NetworkInformation.GetInternetConnectionProfile();
            if (profile != null) return profile;
            try {
                foreach (var p in NetworkInformation.GetConnectionProfiles()) {
                    if (p.GetNetworkConnectivityLevel() == NetworkConnectivityLevel.None) continue;
                    try { if (NetworkOperatorTetheringManager.GetTetheringCapabilityFromConnectionProfile(p) == TetheringCapability.Enabled) return p; } catch (Exception) { }
                }
            } catch (Exception) { }
            return null;
        }
        public static string StopHotspot() {
            var profile = TetheringProfile();
            if (profile == null) return "Windows не выбрала исходящее подключение.";
            var manager = NetworkOperatorTetheringManager.CreateFromConnectionProfile(profile);
            if (manager.TetheringOperationalState == TetheringOperationalState.Off) return "Хот-спот уже выключен.";
            if (manager.TetheringOperationalState == TetheringOperationalState.InTransition) return "Windows уже переключает хот-спот.";
            using (var timeout = new CancellationTokenSource(20000)) {
                var res = manager.StopTetheringAsync().AsTask(timeout.Token).GetAwaiter().GetResult();
                if (res.Status != TetheringOperationStatus.Success)
                    throw new InvalidOperationException(Explain(res.Status.ToString()) + ". " + res.AdditionalErrorMessage);
            }
            return "Хот-спот выключен.";
        }
        public static string HotspotIPv4() {
            try {
                var addresses = NetworkInterface.GetAllNetworkInterfaces()
                    .Where(n => n.OperationalStatus == OperationalStatus.Up && WirelessDirect(n))
                    .SelectMany(n => n.GetIPProperties().UnicastAddresses.Select(a => a.Address).Where(Usable))
                    .Select(a => a.ToString()).Distinct().ToArray();
                if (addresses.Length == 0) return null;
                return addresses.FirstOrDefault(a => a.StartsWith("192.168.137.")) ??
                    addresses.FirstOrDefault(a => a.StartsWith("192.168.43.")) ?? addresses[0];
            } catch (Exception) { return null; }
        }

        public sealed class HotspotState {
            public bool On, Capable;
            public string Ssid = "", Passphrase = "", Address, Problem = "";
            public int Clients;
            public readonly List<string> ClientIps = new List<string>();
        }
        public static HotspotState HotspotNow() {
            var h = new HotspotState();
            try {
                var profile = TetheringProfile();
                if (profile == null) { h.Problem = "нет подключения к сети — Windows не даст включить хот-спот"; return h; }
                var cap = NetworkOperatorTetheringManager.GetTetheringCapabilityFromConnectionProfile(profile);
                if (cap != TetheringCapability.Enabled) { h.Problem = Explain(cap.ToString()); return h; }
                h.Capable = true;
                var manager = NetworkOperatorTetheringManager.CreateFromConnectionProfile(profile);
                try {
                    var config = manager.GetCurrentAccessPointConfiguration();
                    h.Ssid = config.Ssid ?? ""; h.Passphrase = config.Passphrase ?? "";
                } catch (Exception) { }
                h.On = manager.TetheringOperationalState == TetheringOperationalState.On;
                if (!h.On) return h;
                h.Clients = (int)manager.ClientCount;
                h.Address = HotspotIPv4();
                NetworkInterface direct = null;
                try { direct = NetworkInterface.GetAllNetworkInterfaces().FirstOrDefault(n => n.OperationalStatus == OperationalStatus.Up && WirelessDirect(n)); } catch (Exception) { }
                foreach (var client in manager.GetTetheringClients()) {
                    var ips = client.HostNames.Where(x => x.Type == Windows.Networking.HostNameType.Ipv4).Select(x => x.CanonicalName).ToList();
                    if (ips.Count == 0 && direct != null) {
                        try { ips = NeighborIPs(direct.GetIPProperties().GetIPv4Properties().Index, client.MacAddress); } catch (Exception) { }
                    }
                    h.ClientIps.AddRange(ips);
                }
            } catch (Exception e) { h.Problem = FactError(e); }
            return h;
        }
        public sealed class Lan { public string Name, Address, Gateway; public bool Hotspot, Vpn; public int Prefix; }
        static readonly System.Text.RegularExpressions.Regex VpnName = new System.Text.RegularExpressions.Regex(@"(?i)(xray|v2ray|happ|wintun|wireguard|wgd|openvpn|tap|tap-windows|tun|vpn|clash|sing-?box|outline|amnezia|zerotier|tailscale|hamachi|radmin|cloudflare warp)");
        public static List<Lan> Addresses() {
            var list = new List<Lan>();
            try {
                foreach (var n in NetworkInterface.GetAllNetworkInterfaces()) {
                    if (n.OperationalStatus != OperationalStatus.Up || n.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
                    var props = n.GetIPProperties();
                    var gw = props.GatewayAddresses.Select(g => g.Address).FirstOrDefault(Usable);
                    bool hot = false;
                    try { hot = WirelessDirect(n); } catch (Exception) { }
                    foreach (var a in props.UnicastAddresses) {
                        if (!Usable(a.Address)) continue;
                        int prefix = 24;
                        try { prefix = a.PrefixLength; } catch (Exception) { }
                        list.Add(new Lan { Name = n.Name, Address = a.Address.ToString(), Gateway = gw == null ? null : gw.ToString(), Hotspot = hot, Prefix = prefix, Vpn = !hot && (VpnName.IsMatch(n.Name ?? "") || VpnName.IsMatch(n.Description ?? "") || n.NetworkInterfaceType == NetworkInterfaceType.Ppp) });
                    }
                }
            } catch (Exception) { }
            return list.OrderBy(l => l.Vpn).ThenByDescending(l => l.Gateway != null).ThenBy(l => l.Hotspot).ToList();
        }
        public static string PrimaryIPv4() {
            var all = Addresses();
            var lan = all.FirstOrDefault(l => l.Gateway != null && !l.Hotspot && !l.Vpn) ?? all.FirstOrDefault(l => !l.Vpn) ?? all.FirstOrDefault();
            return lan == null ? null : lan.Address;
        }
        public static string LocalAddressFor(IPAddress peer) {
            try {
                using (var socket = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp)) {
                    socket.Connect(new IPEndPoint(peer, 9));
                    var local = ((IPEndPoint)socket.LocalEndPoint).Address;
                    return Usable(local) ? local.ToString() : null;
                }
            } catch (Exception) { return null; }
        }
        public static List<string> OpenPort(IEnumerable<string> hosts, int port, int timeoutMs) {
            var found = new System.Collections.Concurrent.ConcurrentBag<string>();
            var list = hosts.Distinct().ToList();
            System.Threading.Tasks.Parallel.ForEach(list, new System.Threading.Tasks.ParallelOptions { MaxDegreeOfParallelism = 64 }, host => {
                IPAddress ip;
                if (!IPAddress.TryParse(host, out ip)) return;
                using (var socket = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp)) {
                    try {
                        var result = socket.BeginConnect(ip, port, null, null);
                        if (result.AsyncWaitHandle.WaitOne(timeoutMs) && socket.Connected) found.Add(host);
                        else socket.Close();
                    } catch (Exception) { }
                }
            });
            return list.Where(found.Contains).ToList();
        }
        public static IEnumerable<string> Neighbours(string address) {
            IPAddress ip;
            if (!IPAddress.TryParse(address, out ip)) yield break;
            byte[] b = ip.GetAddressBytes();
            for (int i = 1; i < 255; i++) if (i != b[3]) yield return b[0] + "." + b[1] + "." + b[2] + "." + i;
        }
        public static string Report() {
            var lines = new List<string> { "1. Сеть компьютера" };
            NetworkInterface[] nics = new NetworkInterface[0];
            try {
                nics = NetworkInterface.GetAllNetworkInterfaces().Where(n => n.OperationalStatus == OperationalStatus.Up &&
                    n.NetworkInterfaceType != NetworkInterfaceType.Loopback).ToArray();
                int count = 0;
                foreach (var n in nics) {
                    string ip = IPs(n);
                    if (ip == "") continue;
                    var gateways = n.GetIPProperties().GatewayAddresses.Select(g => g.Address).Where(Usable).ToArray();
                    lines.Add(n.Name + "  ·  IPv4 " + ip + (gateways.Length == 0 ? "" : "  ·  шлюз " + String.Join(", ", gateways.AsEnumerable())));
                    count++;
                }
                if (count == 0) lines.Add("Активных интерфейсов с пригодным IPv4 пока нет.");
            } catch (Exception e) { lines.Add("Ошибка чтения сетевых интерфейсов: " + FactError(e)); }

            lines.Add(""); lines.Add("2. Мобильный хот-спот Windows");
            try {
                var profile = NetworkInformation.GetInternetConnectionProfile();
                if (profile == null) lines.Add("Windows не выбрала исходящее подключение. Общая локальная сеть и USB доступны отдельно.");
                else {
                    lines.Add("Исходящее подключение Windows: " + profile.ProfileName);
                    var cap = NetworkOperatorTetheringManager.GetTetheringCapabilityFromConnectionProfile(profile);
                    if (cap != TetheringCapability.Enabled) lines.Add("Раздача: " + Explain(cap.ToString()) + " (" + cap + ").");
                    else {
                        var manager = NetworkOperatorTetheringManager.CreateFromConnectionProfile(profile);
                        var state = manager.TetheringOperationalState;
                        if (state == TetheringOperationalState.On) {
                            lines.Add("Включён. Подключено клиентов: " + manager.ClientCount + ".");
                            try { lines.Add("Имя Wi-Fi: " + manager.GetCurrentAccessPointConfiguration().Ssid); }
                            catch (Exception e) { lines.Add("Имя Wi-Fi недоступно: " + FactError(e)); }
                            NetworkInterface[] direct = new NetworkInterface[0];
                            try { direct = nics.Where(n => IPs(n) != "" && WirelessDirect(n)).ToArray(); }
                            catch (Exception e) { lines.Add("Сведения о драйвере Wi-Fi недоступны: " + FactError(e)); }
                            lines.Add(direct.Length == 1 ? "IPv4 виртуального Wi-Fi-адаптера: " + IPs(direct[0]) :
                                "Однозначно определить IPv4 адаптера раздачи пока не удалось.");
                            foreach (var client in manager.GetTetheringClients()) {
                                var addresses = client.HostNames.Where(h => h.Type == Windows.Networking.HostNameType.Ipv4 ||
                                    h.Type == Windows.Networking.HostNameType.Ipv6).Select(h => h.CanonicalName).Distinct().ToArray();
                                if (direct.Length == 1 && !addresses.Any(a => a.IndexOf(':') < 0)) {
                                    try {
                                        var cached = NeighborIPs(direct[0].GetIPProperties().GetIPv4Properties().Index, client.MacAddress);
                                        addresses = addresses.Concat(cached.Select(a => a + " (кэш соседей Windows)")).ToArray();
                                    } catch (Exception e) { lines.Add("Таблица соседей недоступна: " + FactError(e)); }
                                }
                                lines.Add("Клиент " + client.MacAddress + "  ·  " +
                                    (addresses.Length == 0 ? "Windows пока не сообщила IP" : String.Join(", ", addresses)));
                            }
                        } else lines.Add("Состояние: " + Explain(state.ToString()) + ".");
                    }
                }
            } catch (Exception e) { lines.Add("Состояние хот-спота недоступно: " + FactError(e)); }
            try {
                if (!NetworkInterface.GetAllNetworkInterfaces().Any(n => n.NetworkInterfaceType == NetworkInterfaceType.Wireless80211))
                    lines.Add("Windows не видит сетевого интерфейса Wi-Fi. Для общей сети ПК можно подключить к роутеру кабелем.");
            } catch (NetworkInformationException) { }
            foreach (string service in new[] { "WlanSvc", "SharedAccess", "icssvc" }) {
                try { using (var s = new ServiceController(service)) lines.Add(service + "  ·  " + s.Status); }
                catch (Exception e) { lines.Add(service + "  ·  " + FactError(e)); }
            }
            lines.Add(""); lines.Add("3. Кто слушает порт 53 на компьютере");
            foreach (bool udp in new[] { true, false }) foreach (bool v6 in new[] { false, true }) {
                string label = (udp ? "UDP" : "TCP") + (v6 ? " IPv6" : " IPv4");
                try {
                    var sockets = Owners(udp, v6, 53);
                    if (sockets.Count == 0) lines.Add(label + "  ·  слушателей нет");
                    else lines.AddRange(sockets.Select(s => label + "  ·  " + s));
                } catch (Exception e) { lines.Add(label + "  ·  проверить не удалось: " + FactError(e)); }
            }
            int proxy = Hotspot.DnsProxyEnabled();
            lines.Add(proxy < 0 ? "DNS-прокси SharedAccess: состояние неизвестно." :
                "DNS-прокси SharedAccess (EnableDnsProxy): " + (proxy == 1 ? "включён — при работающем хот-споте занимает порт 53." : "выключен — порт 53 свободен."));
            return String.Join(Environment.NewLine, lines);
        }

        [DllImport("iphlpapi.dll")] static extern uint GetIpNetTable(IntPtr p, ref int size, bool sort);
        internal static List<string> NeighborIPs(int index, string mac) {
            var ips = new List<string>();
            string wanted = (mac ?? "").Replace(":","").Replace("-","");
            if (wanted.Length != 12) return ips;
            int size = 0;
            uint result = GetIpNetTable(IntPtr.Zero, ref size, false);
            for (int attempt = 0; result == 122 && attempt < 4; attempt++) {
                IntPtr buffer = Marshal.AllocHGlobal(size);
                try {
                    result = GetIpNetTable(buffer, ref size, false);
                    if (result != 0) continue;
                    int count = Marshal.ReadInt32(buffer);
                    for (int i = 0; i < count; i++) {
                        IntPtr row = IntPtr.Add(buffer, 4 + 24 * i);
                        int type = Marshal.ReadInt32(row, 20);
                        if (Marshal.ReadInt32(row) != index || Marshal.ReadInt32(row, 4) != 6 || (type != 3 && type != 4)) continue;
                        var physical = new byte[6]; Marshal.Copy(IntPtr.Add(row, 8), physical, 0, 6);
                        if (!String.Equals(BitConverter.ToString(physical).Replace("-",""), wanted, StringComparison.OrdinalIgnoreCase)) continue;
                        var raw = new byte[4]; Marshal.Copy(IntPtr.Add(row,16), raw, 0, 4);
                        var ip = new IPAddress(raw); if (Usable(ip)) ips.Add(ip.ToString());
                    }
                    return ips;
                } finally { Marshal.FreeHGlobal(buffer); }
            }
            if (result == 232) return ips;
            throw new System.ComponentModel.Win32Exception((int)result);
        }
        [DllImport("iphlpapi.dll")] static extern uint GetExtendedTcpTable(IntPtr p, ref int size, bool sort, int family, int table, uint reserved);
        [DllImport("iphlpapi.dll")] static extern uint GetExtendedUdpTable(IntPtr p, ref int size, bool sort, int family, int table, uint reserved);
        internal static List<string> Owners(bool udp, bool v6, int port) {
            int family = v6 ? 23 : 2, size = 0;
            Func<IntPtr, uint> read = p => udp ? GetExtendedUdpTable(p, ref size, false, family, 1, 0) :
                GetExtendedTcpTable(p, ref size, false, family, 3, 0);
            uint result = read(IntPtr.Zero);
            for (int attempt = 0; result == 122 && attempt < 4; attempt++) {
                IntPtr buffer = Marshal.AllocHGlobal(size);
                try {
                    result = read(buffer);
                    if (result != 0) continue;
                    int count = Marshal.ReadInt32(buffer), rowSize = v6 ? (udp ? 28 : 56) : (udp ? 12 : 24);
                    var found = new List<string>();
                    for (int i = 0; i < count; i++) {
                        IntPtr row = IntPtr.Add(buffer, 4 + i * rowSize);
                        int addrOffset = v6 || udp ? 0 : 4, portOffset = v6 ? 20 : addrOffset + 4;
                        if (Marshal.ReadByte(row, portOffset) * 256 + Marshal.ReadByte(row, portOffset + 1) != port) continue;
                        byte[] bytes = new byte[v6 ? 16 : 4];
                        Marshal.Copy(IntPtr.Add(row, addrOffset), bytes, 0, bytes.Length);
                        var addr = v6 ? new IPAddress(bytes, unchecked((uint)Marshal.ReadInt32(row, 16))) : new IPAddress(bytes);
                        int pid = Marshal.ReadInt32(row, rowSize - 4);
                        string name = "";
                        try { using (var p = Process.GetProcessById(pid)) name = "  " + p.ProcessName; } catch (Exception) { }
                        found.Add(addr + "  ·  PID " + pid + name);
                    }
                    return found;
                } finally { Marshal.FreeHGlobal(buffer); }
            }
            throw new System.ComponentModel.Win32Exception((int)result);
        }
    }
}
