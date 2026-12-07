using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace Qashqai {
    // Операции на магнитоле через ADB. Нужен подключённый device из списка мастера;
    // прошивка P200 (userdebug) даёт root-shell, поэтому команды выполняются от root.
    internal static class HeadUnit {
        // shell-команда без исключений: adb shell возвращает код ошибки,
        // а нам важен текст ответа (Success / Failure / ...).
        public static string Sh(string adb, string serial, int seconds, string command) {
            try { return Adb.Run(adb, seconds, null, "-s", serial, "shell", command); }
            catch (IOException e) { return e.Message; }
        }
        public static string Version(string adb, string serial, string package) {
            string output = Sh(adb, serial, 15, "dumpsys package " + package + " | grep versionName || true");
            var m = Regex.Match(output, @"versionName=([^\r\n]+)");
            return m.Success ? m.Groups[1].Value.Trim() : "";
        }
        // Подключение по IP + постоянная отладка (как папка 04 комплекта).
        public static string Connect(string adb, string ip) {
            string endpoint = ip.Trim();
            if (!endpoint.Contains(":")) endpoint += ":5555";
            string output;
            try { output = Adb.Run(adb, 12, null, "connect", endpoint); }
            catch (IOException e) { output = e.Message; }
            if (!Regex.IsMatch(output, @"(?i)connected"))
                throw new InvalidOperationException("Подключение не удалось (" + output.Trim() + "). Проверьте: магнитола и компьютер в одной сети, на магнитоле включено приложение «ADB по воздуху», IP верный.");
            try { Adb.Run(adb, 10, null, "-s", endpoint, "root"); } catch (Exception) { }
            Thread.Sleep(4000);
            try { Adb.Run(adb, 12, null, "connect", endpoint); } catch (Exception) { }
            Sh(adb, endpoint, 10, "setprop persist.adb.tcp.port 5555");
            Sh(adb, endpoint, 10, "settings put global adb_enabled 1");
            string id = Sh(adb, endpoint, 8, "id");
            return "Магнитола подключена: " + endpoint + " (" + (id.Contains("uid=0") ? "root" : "без root") + "). Отладка по Wi-Fi сделана постоянной.";
        }
        static string EnsureRoot(string adb, string serial, Action<string> log) {
            string id = Sh(adb, serial, 8, "id");
            if (id.Contains("uid=0")) return id;
            if (log != null) log("Запрашиваю root у магнитолы (adbd перезапустится)…");
            string reply;
            try { reply = Adb.Run(adb, 10, null, "-s", serial, "root"); }
            catch (IOException e) { reply = e.Message; }
            Thread.Sleep(4000);
            if (serial.Contains(":")) { try { Adb.Run(adb, 12, null, "connect", serial); } catch (Exception) { } }
            id = Sh(adb, serial, 8, "id");
            if (!id.Contains("uid=0"))
                throw new InvalidOperationException("Root не получен (" + reply.Trim() + "; " + id.Trim() + "). Подключитесь кнопкой «Подключиться по IP» и повторите.");
            return id;
        }
        public static string FreeSpace(string adb, string serial) {
            string df = Sh(adb, serial, 10, "df /data | tail -1").Trim();
            var parts = Regex.Split(df, @"\s+");
            if (parts.Length >= 4 && parts[3].EndsWith("G") || parts.Length >= 4 && parts[3].EndsWith("M")) return parts[3];
            return parts.Length >= 4 ? parts[3] : df;
        }

        // Освобождает место, занятое китайскими картами Amap (~11 ГБ), не трогая прошивку.
        public static string DeleteAmapMaps(string adb, string serial, Action<string> log) {
            string before = FreeSpace(adb, serial);
            if (log != null) log("Свободно на магнитоле было: " + before + " /data.");
            if (log != null) log("Очищаю данные и карты Amap (обратимо через пункт R комплекта)…");
            Sh(adb, serial, 30, "pm clear com.autonavi.amapauto");
            string uninstall = Sh(adb, serial, 30, "pm uninstall --user 0 com.autonavi.amapauto");
            if (log != null) log("    " + uninstall.Trim());
            Sh(adb, serial, 60, "rm -rf /sdcard/amapauto* /sdcard/Android/data/com.autonavi.amapauto /sdcard/Android/obb/com.autonavi.amapauto");
            string after = FreeSpace(adb, serial);
            return "Готово. Свободно на магнитоле: " + before + " -> " + after + " /data. Штатное приложение Amap отключено для пользователя.";
        }

        // Кнопка NAV: подменяет штатный Amap мостом NaviBridge (пакет com.autonavi.amapauto,
        // activity StartupActivity/MainActivity/AutoMapActivity открывают Яндекс.Навигатор).
        // Проверенный сценарий: содержимое vendor-APK перезаписывается через cat (сохраняются
        // inode, права и SELinux-контекст), перезагрузка, затем pm enable + install-existing.
        public static string InstallNavi(string adb, string serial, Action<string> log) {
            string apk = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "NaviBridge.apk");
            if (!File.Exists(apk)) throw new IOException("NaviBridge.apk не найден рядом с мастером.");
            string version = Version(adb, serial, "com.autonavi.amapauto");
            if (version.Contains("yandex-bridge"))
                return Finish(adb, serial, log);
            EnsureRoot(adb, serial, log);
            // где лежит штатный Amap (узнаём до отключения, пока пакет виден)
            string path = Sh(adb, serial, 10, "pm path com.autonavi.amapauto");
            var m = Regex.Match(path, @"package:(\S+)");
            string vendorApk = m.Success ? m.Groups[1].Value : "/vendor/app/Navi/Navi.apk";
            if (Sh(adb, serial, 10, "ls " + vendorApk).Contains("No such file")) vendorApk = null;
            if (vendorApk == null) {
                // предустановленного файла нет — ставим мост как обычное приложение
                if (log != null) log("Штатный Amap уже убран из прошивки — ставлю мост как обычное приложение…");
                Sh(adb, serial, 30, "pm uninstall --user 0 com.autonavi.amapauto");
                string plain = TryInstall(adb, serial, apk);
                if (plain.Trim() != "Success") throw new IOException("Установка не прошла: " + plain.Trim());
                return Finish(adb, serial, log);
            }
            if (log != null) log("Освобождаю карты Amap (~11 ГБ) и отключаю штатный пакет…");
            Sh(adb, serial, 60, "pm clear com.autonavi.amapauto");
            Sh(adb, serial, 30, "pm uninstall --user 0 com.autonavi.amapauto");
            if (log != null) log("Подменяю " + vendorApk + " мостом (оригинал сохранится как .bak)…");
            string dir = vendorApk.Substring(0, vendorApk.LastIndexOf('/'));
            string file = vendorApk.Substring(vendorApk.LastIndexOf('/') + 1);
            string mountPoint = vendorApk.StartsWith("/vendor") ? "/vendor" : "/";
            Push(adb, serial, apk, "/data/local/tmp/NaviBridge.apk");
            Sh(adb, serial, 15, "mount -o remount,rw " + mountPoint + " 2>/dev/null || mount -o remount,rw " + mountPoint + " " + mountPoint);
            string copy = Sh(adb, serial, 60, "cd " + dir + " && { [ -f " + file + ".bak ] || cp -p " + file + " " + file + ".bak; }" +
                " && cat /data/local/tmp/NaviBridge.apk > " + file + " && chmod 644 " + file + " && chown 0:0 " + file +
                " && md5sum " + file + " /data/local/tmp/NaviBridge.apk");
            int hashes = Regex.Matches(copy, @"(?m)([0-9a-f]{32})\s").Cast<Match>().Select(x => x.Groups[1].Value).Distinct().Count();
            if (hashes != 1)
                throw new IOException("Подмена файла не подтверждена (md5): " + copy.Trim());
            if (log != null) log("    Файл заменён, контрольная сумма совпала.");
            Sh(adb, serial, 15, "mount -o remount,ro " + mountPoint + " 2>/dev/null");
            // отладка должна пережить перезагрузку, иначе не сможем продолжить
            Sh(adb, serial, 10, "setprop persist.adb.tcp.port 5555");
            Sh(adb, serial, 10, "settings put global adb_enabled 1");
            if (log != null) log("Перезагружаю магнитолу (1-3 минуты)…");
            Sh(adb, serial, 8, "reboot");
            if (!WaitForDevice(adb, serial))
                throw new InvalidOperationException("Магнитола не вернулась по ADB за 10 минут. Дождитесь загрузки и нажмите кнопку ещё раз — продолжится.");
            Thread.Sleep(8000); // PackageManager дозагружается
            // Amap ранее отключали для user 0 — возвращаем (теперь это мост)
            Sh(adb, serial, 30, "pm enable com.autonavi.amapauto 2>&1; cmd package install-existing com.autonavi.amapauto 2>&1");
            string installed = Version(adb, serial, "com.autonavi.amapauto");
            if (!installed.Contains("yandex-bridge")) {
                if (log != null) log("Прошивка не приняла подмену vendor-пакета — ставлю мост как обычное приложение…");
                string fallback = TryInstall(adb, serial, apk);
                if (fallback.Trim() != "Success") throw new IOException("Установка не прошла: " + fallback.Trim());
            }
            return Finish(adb, serial, log);
        }
        static string Push(string adb, string serial, string local, string remote) {
            try { return Adb.Run(adb, 120, null, "-s", serial, "push", local, remote); }
            catch (IOException e) { throw new IOException("Не удалось передать " + Path.GetFileName(local) + ": " + e.Message); }
        }
        static string TryInstall(string adb, string serial, string apk) {
            try { return Adb.Run(adb, 120, null, "-s", serial, "install", "-r", "-d", apk); }
            catch (IOException e) { return e.Message; }
        }
        static bool WaitForDevice(string adb, string serial) {
            Thread.Sleep(30000); // устройство уходит в перезагрузку, ранние ответы может давать старый adbd
            for (int i = 0; i < 110; i++) {
                Thread.Sleep(5000);
                if (serial.Contains(":")) {
                    try { Adb.Run(adb, 8, null, "connect", serial); } catch (Exception) { continue; }
                }
                if (!Sh(adb, serial, 8, "echo alive").Contains("alive")) continue;
                Thread.Sleep(3000);
                if (Sh(adb, serial, 8, "echo alive").Contains("alive")) return true;
            }
            return false;
        }
        static string Finish(string adb, string serial, Action<string> log) {
            string version = Version(adb, serial, "com.autonavi.amapauto");
            string start = Sh(adb, serial, 12, "am start -n com.autonavi.amapauto/com.dfl.navi.hmi.view.StartupActivity");
            bool ok = version.Contains("yandex-bridge") && start.IndexOf("Error", StringComparison.OrdinalIgnoreCase) < 0;
            string yandex = Sh(adb, serial, 10, "pm list packages ru.yandex.yandexnavi");
            string note = yandex.Contains("package:") ? "Яндекс.Навигатор установлен." :
                "Яндекс.Навигатор ещё не установлен — кнопка NAV откроет RuStore, поставьте Навигатор из него.";
            if (log != null) log("    " + start.Trim());
            return ok ? "Готово: кнопка NAV открывает Яндекс.Навигатор (NaviBridge " + version + "). " + note :
                "NaviBridge установлен, но проверка нажатия NAV не подтверждена (" + start.Trim() + "). " + note;
        }
        // Фикс из папки 08: глушит заводской xml_check, который после перезагрузки стирал RuStore и настройки.
        public static string FixXmlCheck(string adb, string serial, Action<string> log) {
            EnsureRoot(adb, serial, log);
            string script =
                "mount -o remount,rw / 2>/dev/null; " +
                "if [ ! -f /system/bin/xml_check.orig ]; then mv /system/bin/xml_check /system/bin/xml_check.orig; fi; " +
                "printf '#!/system/bin/sh\\n# disabled by owner: xml_check deleted packages.xml after installing apps with autoVerify domains\\nexit 0\\n' > /system/bin/xml_check; " +
                "chmod 755 /system/bin/xml_check; chown root:root /system/bin/xml_check; " +
                "restorecon /system/bin/xml_check /system/bin/xml_check.orig; sync; mount -o remount,ro / 2>/dev/null; " +
                "ls -laZ /system/bin/xml_check /system/bin/xml_check.orig";
            string output = Sh(adb, serial, 40, script);
            if (output.IndexOf("xml_check.orig", StringComparison.Ordinal) < 0)
                throw new IOException("Фикс не подтверждён: " + output.Trim());
            return "Готово. Заводская проверка xml_check отключена (оригинал сохранён). Перезагрузите магнитолу один раз.";
        }
    }
}
