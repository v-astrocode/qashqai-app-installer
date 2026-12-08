using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace Qashqai {
    internal sealed class Target {
        public string Serial, Model, State, Transport;
        public bool Ready { get { return State == "device" && Transport != null; } }
        public override string ToString() {
            string status = Ready ? "готово" : State == "unauthorized" ? "подтвердите отладку на устройстве" :
                State == "offline" ? "нет связи" : State == "device" ? "обновите Platform-Tools" : State;
            return (Model ?? "Android") + "  ·  " + Serial + "  ·  " + status;
        }
    }

    internal static class Adb {
        public const string Download = "https://developer.android.com/tools/releases/platform-tools";
        static string UserTools { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "QashqaiAppInstaller", "platform-tools"); } }

        public static string Locate() {
            string root = AppDomain.CurrentDomain.BaseDirectory;
            var dirs = new List<string> { Path.Combine(root, "platform-tools"), UserTools };
            foreach (string sdk in new[] { Environment.GetEnvironmentVariable("ANDROID_HOME"),
                Environment.GetEnvironmentVariable("ANDROID_SDK_ROOT"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Android", "Sdk"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Android", "android-sdk") })
                if (!String.IsNullOrWhiteSpace(sdk)) dirs.Add(Path.Combine(sdk, "platform-tools"));
            string inside = Embedded.Path0("platform-tools");
            if (inside != null) dirs.Insert(1, inside);
            dirs.AddRange((Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator)
                .Select(p => p.Trim().Trim('"')).Where(p => Path.IsPathRooted(p) && p.EndsWith("platform-tools", StringComparison.OrdinalIgnoreCase)));
            foreach (string dir in dirs) {
                string path = Path.Combine(dir, "adb.exe");
                if (File.Exists(path) && File.Exists(Path.Combine(dir, "AdbWinApi.dll"))) return path;
            }
            return null;
        }

        public static string ImportTools(string zip) { return ImportTools(zip, UserTools); }
        internal static string ImportTools(string zip, string dest) {
            string parent = Path.GetDirectoryName(dest);
            Directory.CreateDirectory(parent);
            string stage = Path.Combine(parent, Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(stage);
            try {
                using (var stream = File.OpenRead(zip))
                using (var archive = new ZipArchive(stream, ZipArchiveMode.Read)) {
                    foreach (string name in new[] { "adb.exe","AdbWinApi.dll","AdbWinUsbApi.dll","libwinpthread-1.dll","source.properties","NOTICE.txt" }) {
                        var entry = archive.GetEntry("platform-tools/" + name);
                        if (entry == null && name == "libwinpthread-1.dll") continue;
                        if (entry == null || entry.Length < 1 || entry.Length > 64L * 1024 * 1024)
                            throw new IOException("В ZIP отсутствует ожидаемый компонент SDK: " + name);
                        using (var input = entry.Open())
                        using (var output = File.Create(Path.Combine(stage, name))) input.CopyTo(output);
                    }
                }
                try { Directory.Move(stage, dest); }
                catch (IOException) {
                    if (!new[] {"adb.exe","AdbWinApi.dll","AdbWinUsbApi.dll","source.properties","NOTICE.txt"}
                        .All(n => File.Exists(Path.Combine(dest, n)))) throw;
                }
                return "Platform-Tools готовы.";
            } finally { if (Directory.Exists(stage)) Directory.Delete(stage, true); }
        }

        internal static string Quote(string arg) {
            var b = new StringBuilder("\"");
            int slashes = 0;
            foreach (char c in arg) {
                if (c == '\\') { slashes++; continue; }
                b.Append('\\', c == '"' ? 2 * slashes + 1 : slashes).Append(c);
                slashes = 0;
            }
            return b.Append('\\', 2 * slashes).Append('"').ToString();
        }

        public static string Run(string exe, int seconds, string input, params string[] args) {
            var info = new ProcessStartInfo(exe, String.Join(" ", args.Select(Quote))) {
                UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true,
                RedirectStandardError = true, RedirectStandardInput = true, WorkingDirectory = Path.GetDirectoryName(exe),
                StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8
            };
            using (var p = Process.Start(info)) {
                Task<string> stdout = p.StandardOutput.ReadToEndAsync(), stderr = p.StandardError.ReadToEndAsync();
                if (input != null) p.StandardInput.WriteLine(input);
                p.StandardInput.Close();
                if (!p.WaitForExit(seconds * 1000)) {
                    try { p.Kill(); } catch (InvalidOperationException) { }
                    throw new TimeoutException("ADB не ответил вовремя. Проверьте связь и состояние операции на устройстве.");
                }
                if (!Task.WaitAll(new Task[] { stdout, stderr }, 3000)) throw new IOException("ADB не закрыл поток вывода.");
                string output = stdout.Result.Trim();
                if (p.ExitCode != 0) throw new IOException((stderr.Result.Trim() + " " + output).Trim());
                return output;
            }
        }

        public static Process Stream(string exe, Action<string> line, params string[] args) {
            var info = new ProcessStartInfo(exe, String.Join(" ", args.Select(Quote))) {
                UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true,
                RedirectStandardError = true, WorkingDirectory = Path.GetDirectoryName(exe),
                StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8
            };
            var p = new Process { StartInfo = info };
            p.OutputDataReceived += (s, e) => { if (e.Data != null) line(e.Data); };
            p.ErrorDataReceived += (s, e) => { };
            p.Start();
            p.BeginOutputReadLine();
            p.BeginErrorReadLine();
            return p;
        }
        public static void Stop(Process p) {
            if (p == null) return;
            try { if (!p.HasExited) p.Kill(); } catch (Exception) { }
            try { p.WaitForExit(2000); } catch (Exception) { }
            p.Dispose();
        }

        public static List<Target> ParseDevices(string output) {
            var list = new List<Target>();
            foreach (string line in output.Split('\n')) {
                string[] fields = Regex.Split(line.Trim(), @"\s+");
                if (fields.Length < 2 || !new[] {"device","unauthorized","offline","recovery","sideload","bootloader"}.Contains(fields[1])) continue;
                var target = new Target { Serial = fields[0], State = fields[1] };
                foreach (string f in fields.Skip(2)) {
                    if (f.StartsWith("model:", StringComparison.Ordinal)) target.Model = f.Substring(6).Replace('_',' ');
                    if (Regex.IsMatch(f, @"^transport_id:[0-9]+$")) target.Transport = f.Substring(13);
                }
                list.Add(target);
            }
            return list;
        }

        public static string[] PairServices(string output) {
            return output.Split('\n').Select(l => Regex.Split(l.Trim(), @"\s+"))
                .Where(f => f.Length >= 3 && f[1].TrimEnd('.') == "_adb-tls-pairing._tcp" && Endpoint(f[2]))
                .Select(f => f[2]).Distinct().ToArray();
        }
        public static bool Endpoint(string text) {
            var m = Regex.Match(text ?? "", @"^(\[[0-9a-fA-F:%\.0-9]+\]|(?:[0-9]{1,3}\.){3}[0-9]{1,3}):([0-9]{1,5})$");
            IPAddress ip; int port;
            return m.Success && IPAddress.TryParse(m.Groups[1].Value.Trim('[',']'), out ip)
                && Int32.TryParse(m.Groups[2].Value, out port) && port > 0 && port <= 65535;
        }
        public static string Install(string exe, Target target, string path) {
            if (!target.Ready || !File.Exists(path) || !String.Equals(Path.GetExtension(path), ".apk", StringComparison.OrdinalIgnoreCase))
                throw new IOException("Выберите доступное устройство и файл .apk.");
            string result = Run(exe, 900, null, "-t", target.Transport, "install", "-r", path);
            if (!result.Split('\n').Any(s => s.Trim() == "Success")) throw new IOException("Ответ Android: " + result);
            return "Android подтвердил установку файла " + Path.GetFileName(path) + ".";
        }
    }
}
