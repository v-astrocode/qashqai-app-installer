using System;
using System.IO;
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

        // Кнопка NAV: ставит NaviBridge — крошечный пакет с именем com.autonavi.amapauto,
        // который только запускает Яндекс.Навигатор. Штатный Amap при этом отключается,
        // а если прошивка не даёт заменить подпись — переименовывается в /vendor (обратимо).
        public static string InstallNavi(string adb, string serial, Action<string> log) {
            string apk = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "NaviBridge.apk");
            if (!File.Exists(apk)) throw new IOException("NaviBridge.apk не найден рядом с мастером.");
            string version = Version(adb, serial, "com.autonavi.amapauto");
            if (version.Contains("yandex-bridge"))
                return "NaviBridge уже стоит: кнопка NAV открывает Яндекс.Навигатор.";
            if (log != null) log("Отключаю штатные карты Amap для пользователя (заодно освобождаю их данные)…");
            Sh(adb, serial, 30, "pm uninstall --user 0 com.autonavi.amapauto");
            string result = TryInstall(adb, serial, apk);
            if (result.Trim() == "Success") return Finish(adb, serial, log);
            if (result.IndexOf("UPDATE_INCOMPATIBLE", StringComparison.OrdinalIgnoreCase) < 0)
                throw new IOException("Установка не прошла: " + result.Trim());
            if (log != null) log("Штатная подпись Amap мешает установке. Убираю предустановленный APK из /vendor (обратимо)…");
            EnsureRoot(adb, serial, log);
            string path = Sh(adb, serial, 10, "pm path com.autonavi.amapauto");
            var m = Regex.Match(path, @"package:(\S+)");
            if (!m.Success) throw new IOException("Не нашёл предустановленный Amap (pm path): " + path.Trim());
            string apkPath = m.Groups[1].Value;
            if (log != null) log("    Предустановленный Amap: " + apkPath);
            string mountPoint = apkPath.StartsWith("/vendor/") ? "/vendor" : "/";
            Sh(adb, serial, 15, "mount -o remount,rw " + mountPoint);
            Sh(adb, serial, 15, "mv " + apkPath + " " + apkPath + ".orig");
            string check = Sh(adb, serial, 10, "ls " + apkPath);
            if (check.IndexOf("No such file", StringComparison.OrdinalIgnoreCase) < 0)
                throw new IOException("Не удалось переименовать " + apkPath + ": " + check.Trim());
            Sh(adb, serial, 15, "sync; mount -o remount,ro " + mountPoint + " 2>/dev/null");
            // отладка должна пережить перезагрузку, иначе не сможем продолжить
            Sh(adb, serial, 10, "setprop persist.adb.tcp.port 5555");
            Sh(adb, serial, 10, "settings put global adb_enabled 1");
            if (log != null) log("Перезагружаю магнитолу (примерно минуту)…");
            Sh(adb, serial, 8, "reboot");
            if (!WaitForDevice(adb, serial))
                throw new InvalidOperationException("Магнитола не вернулась в сеть за 4 минуты. Дождитесь загрузки и нажмите кнопку ещё раз — установка продолжится.");
            if (log != null) log("Магнитола загрузилась, ставлю NaviBridge…");
            result = TryInstall(adb, serial, apk);
            if (result.Trim() != "Success")
                throw new IOException("Установка после перезагрузки не прошла: " + result.Trim());
            return Finish(adb, serial, log);
        }

        static string TryInstall(string adb, string serial, string apk) {
            try { return Adb.Run(adb, 120, null, "-s", serial, "install", "-r", "-d", apk); }
            catch (IOException e) { return e.Message; }
        }
        static bool WaitForDevice(string adb, string serial) {
            for (int i = 0; i < 48; i++) {
                Thread.Sleep(5000);
                if (serial.Contains(":")) {
                    try { Adb.Run(adb, 8, null, "connect", serial); } catch (Exception) { continue; }
                }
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
