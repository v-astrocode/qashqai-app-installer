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
        [STAThread] static int Main(string[] args) {
            // Fixture process for checking the real process/argument/exit-code boundary.
            if (args.Length != 0) {
                if (args[0] == "echo") { Console.OutputEncoding = System.Text.Encoding.UTF8; Console.Write(args[1]); return 0; }
                if (args.Length == 4 && args[0] == "-t" && args[1] == "7" && args[2] == "install" && File.Exists(args[3])) {
                    if (Path.GetFileName(args[3]).StartsWith("failed")) { Console.WriteLine("Failure [INSTALL_FAILED_TEST]"); return 0; }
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
            string report = Network.Report();
            Check(report.Contains("IPv4") && report.Contains("UDP IPv4") && report.Contains("TCP IPv6"),"live Windows network report");
            Check(Network.RouteTo(IPAddress.Loopback) == "", "loopback excluded from device routing");
            var localIp = System.Net.NetworkInformation.NetworkInterface.GetAllNetworkInterfaces()
                .Where(n => n.OperationalStatus == System.Net.NetworkInformation.OperationalStatus.Up)
                .SelectMany(n => n.GetIPProperties().UnicastAddresses).Select(a => a.Address)
                .FirstOrDefault(a => a.AddressFamily == AddressFamily.InterNetwork && !IPAddress.IsLoopback(a) && !a.ToString().StartsWith("169.254."));
            if (localIp != null) Check(Network.RouteTo(localIp).Contains(localIp + " → " + localIp), "Windows route and selected source address");
            using (var wizard = new Wizard()) {
                wizard.CreateControl();
                Check(wizard.Controls.Count > 0, "WinForms wizard initializes");
            }
            Console.WriteLine("Passed: " + passed); return 0;
        }
    }
}
