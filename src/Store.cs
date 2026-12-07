using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;

namespace Qashqai {
    // Сервер магазина из папки 01 комплекта: находит Python, ставит компоненты, запускает server.py.
    internal static class Store {
        public static string LocateServerDir() {
            string dir = AppDomain.CurrentDomain.BaseDirectory;
            for (int i = 0; i < 4 && dir != null; i++) {
                string server = Path.Combine(dir, "01_Сервер_на_компьютере", "server");
                if (File.Exists(Path.Combine(server, "server.py"))) return server;
                var parent = Directory.GetParent(dir);
                dir = parent == null ? null : parent.FullName;
            }
            return null;
        }
        public static string Health() {
            try {
                var request = (System.Net.HttpWebRequest)System.Net.WebRequest.Create("http://127.0.0.1/_health");
                request.Timeout = 2500; request.ReadWriteTimeout = 2500;
                using (var response = request.GetResponse())
                using (var stream = response.GetResponseStream())
                using (var reader = new StreamReader(stream, Encoding.UTF8))
                    return reader.ReadToEnd().Trim();
            } catch (Exception) { return null; }
        }
        static string Where(string name) {
            foreach (string dir in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator)) {
                if (dir.Trim() == "") continue;
                try {
                    string path = Path.Combine(dir.Trim('"'), name + ".exe");
                    if (File.Exists(path) && path.IndexOf("WindowsApps", StringComparison.OrdinalIgnoreCase) < 0) return path;
                } catch (Exception) { }
            }
            return null;
        }
        static string Probe(string exe) {
            bool launcher = String.Equals(Path.GetFileName(exe), "py.exe", StringComparison.OrdinalIgnoreCase);
            try {
                var info = new ProcessStartInfo(exe, launcher ? "-3 -c \"import sys;print(sys.executable)\"" : "-c \"import sys;print(sys.executable)\"") {
                    UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true
                };
                using (var p = Process.Start(info)) {
                    string output = p.StandardOutput.ReadLine();
                    if (!p.WaitForExit(8000)) { try { p.Kill(); } catch (Exception) { } return null; }
                    output = (output ?? "").Trim();
                    return output.EndsWith("python.exe", StringComparison.OrdinalIgnoreCase) && File.Exists(output) &&
                        output.IndexOf("WindowsApps", StringComparison.OrdinalIgnoreCase) < 0 ? output : null;
                }
            } catch (Exception) { return null; }
        }

        public static string LocatePython() {
            var candidates = new List<string>();
            foreach (string name in new[] { "python", "python3", "py" }) {
                string path = Where(name);
                if (path != null) candidates.Add(path);
            }
            string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            candidates.AddRange(Dirs(Path.Combine(local, "Programs", "Python"), "Python3*", "python.exe"));
            candidates.AddRange(Dirs(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Python3*", "python.exe"));
            string x86 = Environment.GetEnvironmentVariable("ProgramFiles(x86)");
            if (!String.IsNullOrWhiteSpace(x86)) candidates.AddRange(Dirs(x86, "Python3*", "python.exe"));
            foreach (string candidate in candidates.Distinct()) {
                string real = Probe(candidate);
                if (real != null) return real;
            }
            return null;
        }
        static IEnumerable<string> Dirs(string root, string folder, string file) {
            if (!Directory.Exists(root)) yield break;
            var matches = Directory.GetDirectories(root, folder);
            Array.Sort(matches, StringComparer.OrdinalIgnoreCase);
            Array.Reverse(matches); // новые версии первыми
            foreach (string match in matches) {
                string path = Path.Combine(match, file);
                if (File.Exists(path)) yield return path;
            }
        }
        public static string Start(Action<string> log) {
            string server = LocateServerDir();
            if (server == null)
                throw new InvalidOperationException("Не нашёл папку комплекта «01_Сервер_на_компьютере». Запускайте мастер из папки qashqai-app-installer внутри комплекта.");
            string health = Health();
            if (health != null) return "Сервер магазина уже работает: " + health;
            string python = LocatePython();
            if (python == null)
                throw new InvalidOperationException("Python не найден. Один раз запустите 01\\Запуск_сервера.bat при интернете — он поставит Python, затем нажмите кнопку снова.");
            if (log != null) log("Ставлю компоненты Python (fastapi, uvicorn, dnslib)…");
            try { Run(python, "-m pip install -r \"" + Path.Combine(server, "requirements.txt") + "\" --quiet --disable-pip-version-check", 300); }
            catch (Exception e) { if (log != null) log("pip: " + e.GetBaseException().Message + " — пытаюсь запустить сервер как есть."); }
            var info = new ProcessStartInfo(python, "-X utf8 server.py") {
                UseShellExecute = true, WorkingDirectory = server, WindowStyle = ProcessWindowStyle.Minimized
            };
            Process.Start(info);
            for (int i = 0; i < 25; i++) {
                Thread.Sleep(1000);
                health = Health();
                if (health != null) break;
            }
            return health != null ? "Сервер магазина запущен. Ответ: " + health :
                "Сервер не ответил за 25 секунд — разверните свернутое окно сервера и посмотрите ошибку (порт 80 занят другим приложением?).";
        }
        static void Run(string exe, string arguments, int seconds) {
            var info = new ProcessStartInfo(exe, arguments) { UseShellExecute = false, CreateNoWindow = true };
            using (var p = Process.Start(info))
                if (!p.WaitForExit(seconds * 1000)) { try { p.Kill(); } catch (Exception) { } }
        }
    }
}
