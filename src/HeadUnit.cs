using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace Qashqai {
    internal sealed class UnitInfo {
        public string Model = "", Android = "", Ip = "", Free = "", NaviVersion = "";
        public bool Root, XmlFixed, Bridge, AmapPresent, Yandex, NaviEnabled;
    }

    internal static class HeadUnit {
        public static string Sh(string adb, string serial, int seconds, string command) {
            try { return Adb.Run(adb, seconds, null, "-s", serial, "shell", command); }
            catch (IOException e) { return e.Message; }
        }
        public static string Version(string adb, string serial, string package) {
            string output = Sh(adb, serial, 15, "dumpsys package " + package + " | grep versionName || true");
            var m = Regex.Match(output, @"versionName=([^\r\n]+)");
            return m.Success ? m.Groups[1].Value.Trim() : "";
        }

        static IEnumerable<string> IpFiles() {
            string root = AppDomain.CurrentDomain.BaseDirectory;
            yield return Path.Combine(Settings.Folder, "last_ip.txt");
            yield return Path.Combine(root, "last_ip.txt");
        }
        public static string LastIp() {
            foreach (string path in IpFiles()) {
                try {
                    if (!File.Exists(path)) continue;
                    string value = File.ReadAllText(path).Trim();
                    if (value != "") return value;
                } catch (Exception) { }
            }
            return null;
        }
        public static void SaveIp(string ip) {
            foreach (string path in IpFiles()) {
                try {
                    string dir = Path.GetDirectoryName(Path.GetFullPath(path));
                    if (!Directory.Exists(dir)) continue;
                    File.WriteAllText(path, ip);
                } catch (Exception) { }
            }
        }

        static bool Alive(string adb, string endpoint) {
            return Sh(adb, endpoint, 8, "echo alive").Contains("alive");
        }
        static bool Reconnect(string adb, string endpoint, int seconds) {
            for (int waited = 0; waited < seconds; waited += 2) {
                if (endpoint.Contains(":")) { try { Adb.Run(adb, 8, null, "connect", endpoint); } catch (Exception) { } }
                if (Alive(adb, endpoint)) return true;
                Thread.Sleep(2000);
            }
            return false;
        }

        public static string Connect(string adb, string ip, Action<string> log) {
            string endpoint = ip.Trim();
            if (!endpoint.Contains(":")) endpoint += ":5555";
            if (log != null) log("Подключаюсь к " + endpoint + "…");
            string output;
            try { output = Adb.Run(adb, 12, null, "connect", endpoint); }
            catch (Exception e) { output = e.Message; }
            if (!Regex.IsMatch(output, @"(?i)\bconnected to\b"))
                throw new InvalidOperationException("Магнитола не ответила на " + endpoint + " (" + output.Trim() +
                    "). Проверьте: магнитола в той же сети, в приложении «ADB по воздуху» отладка включена, IP верный.");
            Thread.Sleep(800);
            if (Sh(adb, endpoint, 8, "echo alive").IndexOf("unauthorized", StringComparison.OrdinalIgnoreCase) >= 0)
                throw new InvalidOperationException("Магнитола просит разрешить отладку. Подтвердите запрос на её экране и подключитесь ещё раз.");
            if (!Sh(adb, endpoint, 8, "id").Contains("uid=0")) {
                if (log != null) log("Получаю root (adbd на магнитоле перезапустится)…");
                try { Adb.Run(adb, 10, null, "-s", endpoint, "root"); } catch (Exception) { }
                Thread.Sleep(2500);
                Reconnect(adb, endpoint, 20);
            }
            Sh(adb, endpoint, 10, "setprop persist.adb.tcp.port 5555");
            Sh(adb, endpoint, 10, "settings put global adb_enabled 1");
            string id = Sh(adb, endpoint, 8, "id");
            SaveIp(endpoint.Substring(0, endpoint.LastIndexOf(':')));
            return "Магнитола подключена: " + endpoint + (id.Contains("uid=0") ? ", root есть" : ", без root") + ". Отладка по Wi-Fi сделана постоянной.";
        }

        public static string Discover(string adb, IEnumerable<string> preferred, IEnumerable<string> ownAddresses, Action<string> log) {
            var first = preferred.Where(p => !String.IsNullOrWhiteSpace(p)).Select(p => p.Split(':')[0]).Distinct().ToList();
            if (first.Count > 0) {
                if (log != null) log("Проверяю известные адреса: " + String.Join(", ", first.ToArray()));
                var open = Network.OpenPort(first, 5555, 1200);
                foreach (string ip in open) {
                    try { return Connect(adb, ip, log); } catch (Exception e) { if (log != null) log(e.Message); }
                }
            }
            var own = ownAddresses.Distinct().ToList();
            foreach (string mine in own) {
                if (log != null) log("Ищу магнитолу в сети " + Regex.Replace(mine, @"\.\d+$", ".0/24") + " (порт 5555)…");
                var open = Network.OpenPort(Network.Neighbours(mine).Where(a => !own.Contains(a)), 5555, 700);
                foreach (string ip in open) {
                    if (log != null) log("Порт 5555 открыт на " + ip);
                    try { return Connect(adb, ip, log); } catch (Exception e) { if (log != null) log(e.Message); }
                }
            }
            throw new InvalidOperationException("Магнитола с открытым ADB (порт 5555) в сети не найдена. Проверьте, что она в той же сети и в «ADB по воздуху» включена отладка, или нажмите «Ввести IP…».");
        }

        public static UnitInfo Info(string adb, string serial) {
            var info = new UnitInfo();
            string script = "getprop ro.product.model; getprop ro.build.version.release; id; " +
                "ls /system/bin/xml_check.orig 2>/dev/null; echo @; dumpsys package com.autonavi.amapauto | grep -m1 versionName; echo @; " +
                "pm list packages ru.yandex.yandexnavi; echo @; df -h /data | tail -1; echo @; ip -o -4 addr show wlan0 2>/dev/null; echo @; pm list packages com.autonavi.amapauto";
            string output = Sh(adb, serial, 20, script);
            string[] parts = output.Split('@');
            string[] head = parts[0].Split(new[] { '\n' }, StringSplitOptions.RemoveEmptyEntries).Select(l => l.Trim()).ToArray();
            if (head.Length > 0) info.Model = head[0];
            if (head.Length > 1) info.Android = head[1];
            info.Root = parts[0].Contains("uid=0");
            info.XmlFixed = parts[0].Contains("xml_check.orig");
            if (parts.Length > 1) {
                var m = Regex.Match(parts[1], @"versionName=([^\r\n]+)");
                info.NaviVersion = m.Success ? m.Groups[1].Value.Trim() : "";
                info.Bridge = info.NaviVersion.Contains("yandex-bridge");
            }
            info.NaviEnabled = parts.Length > 5 && parts[5].Contains("package:com.autonavi.amapauto");
            info.AmapPresent = info.NaviVersion != "" && !info.Bridge && info.NaviEnabled;
            if (parts.Length > 2) info.Yandex = parts[2].Contains("package:");
            if (parts.Length > 3) {
                var cols = Regex.Split(parts[3].Trim(), @"\s+");
                if (cols.Length >= 4) info.Free = cols[3];
            }
            if (parts.Length > 4) {
                var m = Regex.Match(parts[4], @"inet\s+([0-9.]+)");
                if (m.Success) info.Ip = m.Groups[1].Value;
            }
            return info;
        }

        public static bool DnsRedirected(string adb, string serial, string pc) {
            return Sh(adb, serial, 10, "iptables -t nat -S QDNS 2>/dev/null").Contains(pc + ":53");
        }
        public static string RedirectDns(string adb, string serial, string pc, Action<string> log) {
            EnsureRoot(adb, serial, log);
            string script = "iptables -t nat -N QDNS 2>/dev/null; iptables -t nat -F QDNS; " +
                "iptables -t nat -A QDNS -d " + pc + " -j RETURN; " +
                "iptables -t nat -A QDNS -p udp --dport 53 -j DNAT --to-destination " + pc + ":53; " +
                "iptables -t nat -A QDNS -p tcp --dport 53 -j DNAT --to-destination " + pc + ":53; " +
                "iptables -t nat -C OUTPUT -j QDNS 2>/dev/null || iptables -t nat -I OUTPUT -j QDNS; " +
                "iptables -t nat -S QDNS";
            string output = Sh(adb, serial, 20, script);
            if (!output.Contains(pc + ":53")) throw new IOException("Магнитола не приняла правило DNS: " + output.Trim());
            return "DNS магнитолы перенаправлен на " + pc + ". На магнитоле откройте магазин.";
        }
        public static void ClearDns(string adb, string serial) {
            Sh(adb, serial, 10, "while iptables -t nat -D OUTPUT -j QDNS 2>/dev/null; do :; done; iptables -t nat -F QDNS 2>/dev/null; iptables -t nat -X QDNS 2>/dev/null; true");
        }

        internal static string EnsureRoot(string adb, string serial, Action<string> log) {
            string id = Sh(adb, serial, 8, "id");
            if (id.Contains("uid=0")) return id;
            if (log != null) log("Запрашиваю root у магнитолы (adbd перезапустится)…");
            string reply;
            try { reply = Adb.Run(adb, 10, null, "-s", serial, "root"); }
            catch (IOException e) { reply = e.Message; }
            Thread.Sleep(2500);
            Reconnect(adb, serial, 20);
            id = Sh(adb, serial, 8, "id");
            if (!id.Contains("uid=0"))
                throw new InvalidOperationException("Root не получен (" + reply.Trim() + "; " + id.Trim() + "). Переподключитесь на шаге «Подключение ADB» и повторите.");
            return id;
        }
        public static string FreeSpace(string adb, string serial) {
            string df = Sh(adb, serial, 10, "df -h /data | tail -1").Trim();
            var parts = Regex.Split(df, @"\s+");
            return parts.Length >= 4 ? parts[3] : "?";
        }

        public static string RestoreAmap(string adb, string serial, Action<string> log) {
            EnsureRoot(adb, serial, log);
            Sh(adb, serial, 30, "pm enable com.autonavi.amapauto 2>&1; cmd package install-existing com.autonavi.amapauto 2>&1");
            string version = Version(adb, serial, "com.autonavi.amapauto");
            if (version == "") throw new InvalidOperationException("Amap не вернулся: в прошивке его нет.");
            return "Amap возвращён (" + version + "). Карты он скачает заново при первом запуске.";
        }
        public static string DeleteAmapMaps(string adb, string serial, Action<string> log) {
            if (Version(adb, serial, "com.autonavi.amapauto").Contains("yandex-bridge"))
                return "Вместо Amap стоит NaviBridge, карт на магнитоле нет. Удалять нечего.";
            string before = FreeSpace(adb, serial);
            if (log != null) log("Свободно на магнитоле: " + before);
            if (log != null) log("Очищаю данные и карты Amap…");
            Sh(adb, serial, 60, "pm clear com.autonavi.amapauto");
            string uninstall = Sh(adb, serial, 30, "pm uninstall --user 0 com.autonavi.amapauto");
            if (log != null) log(uninstall.Trim());
            Sh(adb, serial, 120, "rm -rf /sdcard/amapauto* /sdcard/Android/data/com.autonavi.amapauto /sdcard/Android/obb/com.autonavi.amapauto");
            string after = FreeSpace(adb, serial);
            return "Готово. Свободно было " + before + ", стало " + after + ". Amap отключён для пользователя.";
        }

        public static string InstallNavi(string adb, string serial, Action<string> log) {
            string apk = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "NaviBridge.apk");
            if (!File.Exists(apk)) apk = Embedded.Path0("NaviBridge.apk");
            if (apk == null) throw new IOException("NaviBridge.apk не найден.");
            EnsureRoot(adb, serial, log);
            Sh(adb, serial, 30, "pm enable com.autonavi.amapauto 2>&1; cmd package install-existing com.autonavi.amapauto 2>&1");
            string version = Version(adb, serial, "com.autonavi.amapauto");
            if (version.Contains("yandex-bridge"))
                return Finish(adb, serial, log);
            if (Sh(adb, serial, 10, "pm path com.autonavi.amapauto").Contains("/data/")) {
                if (log != null) log("Amap обновлён поверх прошивки — удаляю обновление…");
                Sh(adb, serial, 60, "pm uninstall com.autonavi.amapauto 2>&1; cmd package install-existing com.autonavi.amapauto 2>&1");
            }
            string vendorApk = AmapApk(adb, serial);
            if (vendorApk == null) {
                if (version != "")
                    throw new IOException("Не найден файл штатного Amap (" + Regex.Match(Sh(adb, serial, 15, "dumpsys package com.autonavi.amapauto"), @"codePath=(\S+)").Groups[1].Value + "). Нажмите «Вернуть» в пункте «Карты Amap» и повторите.");
                if (log != null) log("Штатного Amap в прошивке нет — ставлю мост как обычное приложение…");
                Sh(adb, serial, 30, "pm uninstall --user 0 com.autonavi.amapauto");
                string plain = TryInstall(adb, serial, apk);
                if (plain.Trim() != "Success") throw new IOException("Установка не прошла: " + plain.Trim());
                return Finish(adb, serial, log);
            }
            if (log != null) log("Освобождаю карты Amap (~11 ГБ) и отключаю штатный пакет…");
            Sh(adb, serial, 60, "pm clear com.autonavi.amapauto");
            Sh(adb, serial, 30, "pm uninstall --user 0 com.autonavi.amapauto");
            if (log != null) log("Подменяю " + vendorApk + " (оригинал сохраняется как .bak)…");
            string dir = vendorApk.Substring(0, vendorApk.LastIndexOf('/'));
            string file = vendorApk.Substring(vendorApk.LastIndexOf('/') + 1);
            string mountPoint = vendorApk.StartsWith("/vendor") ? "/vendor" : "/";
            Push(adb, serial, apk, "/data/local/tmp/NaviBridge.apk");
            Sh(adb, serial, 15, "mount -o remount,rw " + mountPoint + " 2>/dev/null || mount -o remount,rw " + mountPoint + " " + mountPoint);
            string copy = Sh(adb, serial, 60, "cd " + dir + " && { [ -f " + file + ".bak ] || cp -p " + file + " " + file + ".bak; }" +
                " && cat /data/local/tmp/NaviBridge.apk > " + file + " && chmod 644 " + file + " && chown 0:0 " + file +
                " && sync && md5sum " + file + " /data/local/tmp/NaviBridge.apk");
            int hashes = Regex.Matches(copy, @"(?m)([0-9a-f]{32})\s").Cast<Match>().Select(x => x.Groups[1].Value).Distinct().Count();
            if (hashes != 1)
                throw new IOException("Подмена файла не подтверждена (md5): " + copy.Trim());
            if (log != null) log("Файл заменён, контрольная сумма совпала.");
            Sh(adb, serial, 15, "mount -o remount,ro " + mountPoint + " 2>/dev/null");
            Sh(adb, serial, 10, "setprop persist.adb.tcp.port 5555");
            Sh(adb, serial, 10, "settings put global adb_enabled 1");
            if (log != null) log("Перезагружаю магнитолу (1–3 минуты)…");
            Sh(adb, serial, 8, "reboot");
            if (!WaitForDevice(adb, serial, log))
                throw new InvalidOperationException("Магнитола не вернулась по ADB за 10 минут. Дождитесь загрузки и нажмите кнопку ещё раз — установка продолжится.");
            Thread.Sleep(8000);
            Sh(adb, serial, 30, "pm enable com.autonavi.amapauto 2>&1; cmd package install-existing com.autonavi.amapauto 2>&1");
            string installed = Version(adb, serial, "com.autonavi.amapauto");
            if (!installed.Contains("yandex-bridge"))
                throw new IOException("Прошивка не приняла подмену: Amap " + (installed == "" ? "не найден" : installed) + ". Оригинал сохранён как " + vendorApk + ".bak.");
            return Finish(adb, serial, log);
        }
        static string AmapApk(string adb, string serial) {
            var m = Regex.Match(Sh(adb, serial, 10, "pm path com.autonavi.amapauto"), @"package:(\S+\.apk)");
            if (m.Success && !m.Groups[1].Value.StartsWith("/data/") && !Sh(adb, serial, 10, "ls " + m.Groups[1].Value).Contains("No such file")) return m.Groups[1].Value;
            string dir = Regex.Match(Sh(adb, serial, 15, "dumpsys package com.autonavi.amapauto"), @"codePath=(\S+)").Groups[1].Value;
            if (dir.StartsWith("/data/")) dir = "";
            foreach (string d in new[] { dir,"/vendor/app/Navi", "/system/app/Navi", "/product/app/Navi" }) {
                if (d == "") continue;
                var f = Regex.Match(Sh(adb, serial, 10, "ls " + d + "/*.apk 2>/dev/null"), @"(/\S+\.apk)");
                if (f.Success) return f.Groups[1].Value;
            }
            return null;
        }
        static string Resumed(string adb, string serial) {
            string act = Sh(adb, serial, 15, "dumpsys activity activities | grep -m1 ResumedActivity");
            var m = Regex.Match(act, @"u0 ([\w\.]+/[\w\.\$]+)");
            return m.Success ? m.Groups[1].Value : "";
        }
        public static string LastNavProbe = "";
        static readonly string[] BridgeActivities = { "com.dfl.navi.hmi.view.StartupActivity", "com.dfl.navi.hmi.view.MainActivity", "com.autonavi.amap.AutoMapActivity" };
        public static string ProbeNav(string adb, string serial, Action<string> log) {
            Sh(adb, serial, 10, "logcat -c");
            if (log != null) log("Нажмите кнопку NAV на магнитоле 2–3 раза. Жду 20 секунд…");
            for (int left = 15; left >= 0; left -= 5) {
                Thread.Sleep(5000);
                if (left > 0 && log != null) log("Осталось " + left + " с…");
            }
            string raw = Sh(adb, serial, 40, "logcat -d -v time");
            string pkg = Sh(adb, serial, 15, "dumpsys package com.autonavi.amapauto");
            bool yandex = Sh(adb, serial, 10, "pm list packages ru.yandex.yandexnavi").Contains("package:");
            bool enabled = Sh(adb, serial, 10, "pm list packages com.autonavi.amapauto").Contains("package:com.autonavi.amapauto");
            if (log != null) log("Запускаю мост напрямую…");
            Sh(adb, serial, 10, "input keyevent 3");
            Thread.Sleep(2000);
            string direct = Sh(adb, serial, 15, "am start -W -n com.autonavi.amapauto/com.dfl.navi.hmi.view.StartupActivity");
            Thread.Sleep(4000);
            string top = Resumed(adb, serial);
            bool directOk = top.StartsWith("ru.yandex.yandexnavi/");
            string file = null;
            try {
                Directory.CreateDirectory(Journal.Folder);
                file = Path.Combine(Journal.Folder, "nav-" + DateTime.Now.ToString("yyyy-MM-dd_HH-mm-ss") + ".txt");
                File.WriteAllText(file, raw + "\r\n\r\n==== am start StartupActivity ====\r\n" + direct + "\r\nНа экране: " + top +
                    "\r\n\r\n==== dumpsys package com.autonavi.amapauto ====\r\n" + pkg, new UTF8Encoding(false));
            } catch (Exception) { file = null; }

            string version = Regex.Match(pkg, @"versionName=(\S+)").Groups[1].Value;
            string codePath = Regex.Match(pkg, @"codePath=(\S+)").Groups[1].Value;
            var starts = Regex.Matches(raw, @"START u0 \{[^}]*?cmp=([\w\.]+)/([\w\.\$]+)").Cast<Match>()
                .Select(m => m.Groups[1].Value + "/" + (m.Groups[2].Value.StartsWith(".") ? m.Groups[1].Value + m.Groups[2].Value : m.Groups[2].Value))
                .Distinct().ToList();
            var key = new Regex(@"START u0|ActivityNotFound|Unable to find explicit activity|FATAL EXCEPTION|Process: |Background activity start|Abort background activity|Unable to start service|Unable to bind|Not allowed to start|amapauto|autonavi|yandexnavi|dfl\.navi|dfl\.launcher", RegexOptions.IgnoreCase);
            var lines = raw.Split(new[] { "\n" }, StringSplitOptions.None).Select(l => l.TrimEnd((char)13)).Where(l => key.IsMatch(l)).Take(150).ToList();

            bool bridge = version.Contains("yandex-bridge");
            var amapStarts = starts.Where(s => s.StartsWith("com.autonavi.amapauto/")).ToList();
            var unknown = amapStarts.Where(s => !BridgeActivities.Contains(s.Substring(s.IndexOf((char)47) + 1))).ToList();
            bool missing = Regex.IsMatch(raw, @"Unable to find explicit activity|ActivityNotFoundException");
            bool crash = Regex.IsMatch(raw, @"FATAL EXCEPTION[\s\S]{0,300}?Process: ru\.yandex\.yandexnavi");
            bool blocked = Regex.IsMatch(raw, @"Background activity start|Abort background activity", RegexOptions.IgnoreCase);
            bool navStarted = starts.Any(s => s.StartsWith("ru.yandex.yandexnavi/"));
            bool bridgeCrash = Regex.IsMatch(raw, @"FATAL EXCEPTION[\s\S]{0,300}?Process: com\.autonavi\.amapauto");
            var services = Regex.Matches(raw, @"(?:Unable to start service|Unable to bind|Not allowed to start service) Intent \{[^}]*?(?:act=(\S+))?[^}]*?(?:pkg|cmp)=com\.autonavi\.amapauto(?:/(\S+))?[^}]*\}").Cast<Match>()
                .Select(m => m.Groups[2].Success && m.Groups[2].Value != "" ? m.Groups[2].Value : m.Groups[1].Value).Where(s => s != "").Distinct().ToList();

            string verdict;
            if (!bridge) verdict = "Мост не установлен: Amap " + (version == "" ? "отключён" : "версии " + version) + ". Нажмите «Переназначить».";
            else if (!enabled) verdict = "Мост отключён (так бывает после «Удалить карты»). Нажмите «Переназначить»: он включится без перезагрузки.";
            else if (unknown.Count > 0) verdict = "NAV вызывает экран, которого нет в мосте: " + String.Join(", ", unknown.ToArray()) + ".";
            else if (services.Count > 0) verdict = "NAV обращается к службе Amap, которой нет в мосте: " + String.Join(", ", services.ToArray()) + ".";
            else if (missing) verdict = "Android не нашёл экран, который вызывает NAV. Нужен файл журнала.";
            else if (bridgeCrash) verdict = "Мост падает при запуске. Нужен файл журнала.";
            else if (crash) verdict = "Яндекс.Навигатор падает при запуске. Переустановите его.";
            else if (!yandex) verdict = "Яндекс.Навигатор не установлен.";
            else if (!directOk) verdict = "Мост не открывает Яндекс.Навигатор даже при прямом запуске (на экране " + (top == "" ? "не определено" : top) + ").";
            else if (starts.Count == 0) verdict = "Мост работает, но нажатие NAV не запускает ни одного экрана. Лаунчер вызывает Amap другим способом — нужен файл журнала.";
            else if (blocked) verdict = "Android 10 заблокировал запуск Навигатора из фона.";
            else if (navStarted) verdict = "NAV сработал: Яндекс.Навигатор запускался.";
            else if (amapStarts.Count > 0) verdict = "Мост запускается, но Навигатор не открылся.";
            else verdict = "NAV запускает не Amap: " + String.Join(", ", starts.ToArray()) + ".";

            var b = new StringBuilder();
            b.AppendLine("Проверка NAV · " + DateTime.Now);
            b.AppendLine("Итог: " + verdict);
            b.AppendLine("Amap: " + (version == "" ? "нет" : version) + (codePath == "" ? "" : " · " + codePath));
            b.AppendLine("Яндекс.Навигатор: " + (yandex ? "установлен" : "нет"));
            b.AppendLine("Прямой запуск моста: " + (directOk ? "открыл Навигатор" : "не открыл, на экране " + (top == "" ? "не определено" : top)));
            b.AppendLine("Запуски экранов: " + (starts.Count == 0 ? "нет" : String.Join(", ", starts.ToArray())));
            if (file != null) b.AppendLine("Полный журнал: " + file);
            b.AppendLine("Строки logcat:");
            foreach (var l in lines) b.AppendLine("  " + l);
            LastNavProbe = b.ToString();
            if (log != null) {
                log("Amap: " + (version == "" ? "нет" : version) + (codePath == "" ? "" : " · " + codePath));
                log("Запуски экранов: " + (starts.Count == 0 ? "нет" : String.Join(", ", starts.ToArray())));
                log("Прямой запуск моста: " + (directOk ? "открыл Навигатор" : "не открыл"));
                if (file != null) log("Полный журнал: " + file);
            }
            return verdict;
        }
        static string Push(string adb, string serial, string local, string remote) {
            try { return Adb.Run(adb, 180, null, "-s", serial, "push", local, remote); }
            catch (IOException e) { throw new IOException("Не удалось передать " + Path.GetFileName(local) + ": " + e.Message); }
        }
        static string TryInstall(string adb, string serial, string apk) {
            try { return Adb.Run(adb, 180, null, "-s", serial, "install", "-r", "-d", apk); }
            catch (IOException e) { return e.Message; }
        }
        internal static bool WaitForDevice(string adb, string serial, Action<string> log) {
            Thread.Sleep(30000);
            var started = DateTime.Now;
            int lastNote = 30;
            while ((DateTime.Now - started).TotalMinutes < 10) {
                Thread.Sleep(5000);
                int waited = 30 + (int)(DateTime.Now - started).TotalSeconds;
                if (log != null && waited - lastNote >= 30) { lastNote = waited; log("Жду загрузку магнитолы… " + waited + " с"); }
                if (serial.Contains(":")) {
                    try { Adb.Run(adb, 8, null, "connect", serial); } catch (Exception) { continue; }
                }
                if (!Alive(adb, serial)) continue;
                Thread.Sleep(3000);
                if (Alive(adb, serial)) return true;
            }
            return false;
        }
        static string Finish(string adb, string serial, Action<string> log) {
            string version = Version(adb, serial, "com.autonavi.amapauto");
            bool yandex = Sh(adb, serial, 10, "pm list packages ru.yandex.yandexnavi").Contains("package:");
            if (!version.Contains("yandex-bridge")) throw new IOException("NaviBridge не установлен: Amap " + (version == "" ? "не найден" : version) + ".");
            if (!yandex) return "NaviBridge установлен (" + version + "). Яндекс.Навигатор не установлен: кнопка NAV откроет RuStore. Установите Навигатор через «Выбрать APK…».";
            string start = Sh(adb, serial, 12, "am start -W -n com.autonavi.amapauto/com.dfl.navi.hmi.view.StartupActivity");
            if (log != null) log(start.Trim());
            Thread.Sleep(4000);
            string top = Resumed(adb, serial);
            if (log != null) log("На экране: " + (top == "" ? "не определено" : top));
            if (top.StartsWith("ru.yandex.yandexnavi/"))
                return "NaviBridge установлен (" + version + "), запуск моста открыл Яндекс.Навигатор. Если кнопка NAV не срабатывает, нажмите «Проверить».";
            return "NaviBridge установлен (" + version + "), но Яндекс.Навигатор после запуска моста не открылся" + (top == "" ? "" : " (на экране " + top + ")") + ". Нажмите «Проверить» и сохраните отчёт.";
        }
        public static string FixXmlCheck(string adb, string serial, Action<string> log) {
            EnsureRoot(adb, serial, log);
            string script =
                "mount -o remount,rw / 2>/dev/null; " +
                "if [ ! -f /system/bin/xml_check.orig ]; then mv /system/bin/xml_check /system/bin/xml_check.orig; fi; " +
                "printf '#!/system/bin/sh\\nexit 0\\n' > /system/bin/xml_check; " +
                "chmod 755 /system/bin/xml_check; chown root:root /system/bin/xml_check; " +
                "restorecon /system/bin/xml_check /system/bin/xml_check.orig; sync; mount -o remount,ro / 2>/dev/null; " +
                "ls -laZ /system/bin/xml_check /system/bin/xml_check.orig";
            string output = Sh(adb, serial, 40, script);
            if (output.IndexOf("xml_check.orig", StringComparison.Ordinal) < 0)
                throw new IOException("Фикс не подтверждён: " + output.Trim());
            if (log != null) log(output.Trim());
            return "Готово. Заводская проверка xml_check отключена, оригинал сохранён. Перезагрузите магнитолу.";
        }
    }
}
