using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace Qashqai {
    internal sealed class StockApp {
        public string Title, Note;
        public string[] Packages;
        public bool Caution, Installed, Removed;
        public StockApp(string title, string note, bool caution, params string[] packages) {
            Title = title; Note = note; Caution = caution; Packages = packages;
        }
        public StockApp Copy() { return new StockApp(Title, Note, Caution, Packages); }
    }

    internal sealed class UnitLocale {
        public string Locale = "", TimeZone = "", Time = "";
        public bool AutoTime;
        public bool Russian { get { return Locale.StartsWith("ru", StringComparison.OrdinalIgnoreCase); } }
    }

    internal static class Cleanup {
        public static readonly StockApp[] Catalog = {
            new StockApp("QQ Music", "китайская музыка", false, "com.tencent.qqmusiccar"),
            new StockApp("KuGou Music", "китайская музыка", false, "com.kugou.android.auto"),
            new StockApp("XiMaLaYa", "китайские аудиокниги", false, "com.ximalaya.ting.android.car"),
            new StockApp("ChangBa", "караоке", false, "com.changba.sd"),
            new StockApp("ChangBa микрофон", "микрофон для караоке", false, "com.loostone.puremic"),
            new StockApp("Аккаунт ebanma", "китайский аккаунт магазина", false, "com.ebanma.bmas.account"),
            new StockApp("BmasPay", "китайская оплата", false, "com.ebanma.bmas.bmpay"),
            new StockApp("Jarvis", "китайский голосовой помощник", false, "com.ebanma.jarvis"),
            new StockApp("TinyApp", "китайские мини-приложения", false, "com.ebanma.tinyapp"),
            new StockApp("SkinMall", "магазин тем", false, "com.xiaoma.skinmall"),
            new StockApp("Refuel", "китайские заправки", false, "com.jidouauto.nissan.refuel"),
            new StockApp("Погода", "китайская погода", false, "com.dfl.weather"),
            new StockApp("DaVLink", "трансляция телефона через китайское приложение", false, "com.szlanyou.power.damirror"),
            new StockApp("LogApp", "сбор статистики, отчёты в Китай", false, "com.dfl.infocollect"),
            new StockApp("AIoT", "китайский умный дом", false, "com.dfl.aiot"),
            new StockApp("Автотест", "заводской тест", false, "com.hsae.autotest"),
            new StockApp("GPS-утилиты", "инженерные", false, "com.ublox.ucenter", "com.hsae.ubloxsensordemo", "com.unicore.unicorecdt"),
            new StockApp("iFlytek", "голосовой помощник: кнопка голоса может перестать работать", true, "com.iflytek.autofly.autospark", "com.iflytek.cutefly.speechclient.hmi"),
            new StockApp("OTA szlanyou", "обновления по воздуху: магазин перестанет обновляться", true, "com.szlanyou.otaupdate", "com.szlanyou.otaupdateother")
        };

        static HashSet<string> Packages(string output) {
            return new HashSet<string>(output.Split('\n').Select(l => l.Trim())
                .Where(l => l.StartsWith("package:")).Select(l => l.Substring(8).Trim()), StringComparer.Ordinal);
        }

        public static List<StockApp> Scan(string adb, string serial) {
            var installed = Packages(HeadUnit.Sh(adb, serial, 20, "pm list packages --user 0"));
            var known = Packages(HeadUnit.Sh(adb, serial, 20, "pm list packages -u"));
            if (installed.Count == 0) throw new InvalidOperationException("Магнитола не вернула список приложений.");
            var list = new List<StockApp>();
            foreach (var template in Catalog) {
                var app = template.Copy();
                app.Installed = app.Packages.Any(installed.Contains);
                app.Removed = !app.Installed && app.Packages.Any(known.Contains);
                if (app.Installed || app.Removed) list.Add(app);
            }
            return list;
        }

        public static string Remove(string adb, string serial, IEnumerable<StockApp> apps, Action<string> log) {
            int done = 0;
            foreach (var app in apps) {
                if (log != null) log("Отключаю " + app.Title + "…");
                foreach (string p in app.Packages) HeadUnit.Sh(adb, serial, 30, "pm uninstall -k --user 0 " + p + " 2>&1");
                done++;
            }
            return "Отключено приложений: " + done + ". Перезагрузка не нужна. Вернуть: «Вернуть все».";
        }

        public static string RestoreAll(string adb, string serial, Action<string> log) {
            if (log != null) log("Возвращаю штатные приложения…");
            var sb = new StringBuilder();
            foreach (var app in Catalog)
                foreach (string p in app.Packages) sb.Append("cmd package install-existing " + p + " >/dev/null 2>&1; ");
            sb.Append("true");
            HeadUnit.Sh(adb, serial, 120, sb.ToString());
            return "Штатные приложения возвращены.";
        }

        public static UnitLocale Locale(string adb, string serial) {
            string output = HeadUnit.Sh(adb, serial, 15,
                "getprop persist.sys.locale; echo @; getprop persist.sys.timezone; echo @; settings get global auto_time; echo @; date '+%d.%m.%Y %H:%M'");
            var parts = output.Split('@').Select(s => s.Trim()).ToArray();
            var info = new UnitLocale();
            if (parts.Length >= 4) {
                info.Locale = parts[0];
                info.TimeZone = parts[1];
                info.AutoTime = parts[2] == "1";
                info.Time = parts[3];
            }
            return info;
        }

        public static string SetRussian(string adb, string serial, Action<string> log) {
            HeadUnit.EnsureRoot(adb, serial, log);
            if (log != null) log("Ставлю системный язык: русский…");
            string output = HeadUnit.Sh(adb, serial, 20, "setprop persist.sys.locale ru-RU; settings put system system_locales ru-RU; getprop persist.sys.locale");
            if (!output.Contains("ru-RU")) throw new InvalidOperationException("Магнитола не приняла язык: " + output.Trim());
            if (log != null) log("Перезагружаю магнитолу, язык применится после загрузки (1–3 минуты)…");
            HeadUnit.Sh(adb, serial, 8, "reboot");
            if (!HeadUnit.WaitForDevice(adb, serial, log)) throw new InvalidOperationException("Магнитола не вернулась по ADB за 10 минут. Язык уже записан, применится после загрузки.");
            return "Русский язык включён. Заводские программы (рабочий стол, настройки, радио) остаются на английском: русского перевода для них в прошивке нет.";
        }

        public static string IanaZone() {
            string id = TimeZoneInfo.Local.Id;
            var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) {
                { "Kaliningrad Standard Time", "Europe/Kaliningrad" },
                { "Russian Standard Time", "Europe/Moscow" },
                { "Volgograd Standard Time", "Europe/Volgograd" },
                { "Astrakhan Standard Time", "Europe/Astrakhan" },
                { "Saratov Standard Time", "Europe/Saratov" },
                { "Russia Time Zone 3", "Europe/Samara" },
                { "Ekaterinburg Standard Time", "Asia/Yekaterinburg" },
                { "Omsk Standard Time", "Asia/Omsk" },
                { "N. Central Asia Standard Time", "Asia/Novosibirsk" },
                { "Altai Standard Time", "Asia/Barnaul" },
                { "Tomsk Standard Time", "Asia/Tomsk" },
                { "North Asia Standard Time", "Asia/Krasnoyarsk" },
                { "North Asia East Standard Time", "Asia/Irkutsk" },
                { "Transbaikal Standard Time", "Asia/Chita" },
                { "Yakutsk Standard Time", "Asia/Yakutsk" },
                { "Vladivostok Standard Time", "Asia/Vladivostok" },
                { "Sakhalin Standard Time", "Asia/Sakhalin" },
                { "Magadan Standard Time", "Asia/Magadan" },
                { "Russia Time Zone 10", "Asia/Srednekolymsk" },
                { "Russia Time Zone 11", "Asia/Kamchatka" },
                { "Belarus Standard Time", "Europe/Minsk" },
                { "FLE Standard Time", "Europe/Kiev" },
                { "Central Asia Standard Time", "Asia/Almaty" },
                { "West Asia Standard Time", "Asia/Tashkent" },
                { "Caucasus Standard Time", "Asia/Yerevan" },
                { "Georgian Standard Time", "Asia/Tbilisi" },
                { "Azerbaijan Standard Time", "Asia/Baku" },
                { "Turkey Standard Time", "Europe/Istanbul" },
                { "GTB Standard Time", "Europe/Bucharest" },
                { "W. Europe Standard Time", "Europe/Berlin" },
                { "Central European Standard Time", "Europe/Warsaw" },
                { "Arabian Standard Time", "Asia/Dubai" },
                { "China Standard Time", "Asia/Shanghai" }
            };
            string zone;
            if (map.TryGetValue(id, out zone)) return zone;
            int hours = (int)Math.Round(TimeZoneInfo.Local.BaseUtcOffset.TotalHours);
            return hours == 0 ? "Etc/GMT" : "Etc/GMT" + (hours > 0 ? "-" : "+") + Math.Abs(hours);
        }

        public static string SetTime(string adb, string serial, Action<string> log) {
            HeadUnit.EnsureRoot(adb, serial, log);
            string zone = IanaZone();
            string utc = DateTime.UtcNow.ToString("MMddHHmmyyyy.ss", CultureInfo.InvariantCulture);
            if (log != null) log("Часовой пояс " + zone + ", время как на компьютере, автосинхронизация…");
            HeadUnit.Sh(adb, serial, 20,
                "setprop persist.sys.timezone " + zone + "; settings put global auto_time_zone 0; settings put global auto_time 1; " +
                "settings put global ntp_server pool.ntp.org; date -u " + utc + " >/dev/null 2>&1; " +
                "am broadcast -a android.intent.action.TIMEZONE_CHANGED --es time-zone " + zone + " >/dev/null 2>&1; true");
            var now = Locale(adb, serial);
            return "Время: " + (now.Time == "" ? "?" : now.Time) + ", пояс " + (now.TimeZone == "" ? zone : now.TimeZone) + ". Дальше магнитола сверяет время сама по Wi-Fi.";
        }
    }
}
