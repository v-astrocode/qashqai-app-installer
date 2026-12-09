using System;
using System.IO;

namespace Qashqai {
    internal static class SwcBridge {
        public const string Remote = "/vendor/bin/listenshell.sh", Backup = "/vendor/bin/listenshell.sh.orig",
            Staged = "/data/local/tmp/swc_bridge.sh", Prop = "persist.demoshell.start", Marker = "P200 SWC bridge",
            LogFile = "/data/local/tmp/swc_bridge.log";

        static string Script() {
            string path = Embedded.Path0("swc/swc_bridge.sh");
            if (path == null) throw new IOException("Файл swc_bridge.sh не найден внутри мастера.");
            return path;
        }
        static string Stock() {
            string path = Embedded.Path0("swc/listenshell.sh.orig");
            if (path == null) throw new IOException("Файл listenshell.sh.orig не найден внутри мастера.");
            return path;
        }

        public static string Install(string adb, string serial, Action<string> log) {
            HeadUnit.EnsureRoot(adb, serial, log);
            string selinux = HeadUnit.Sh(adb, serial, 8, "getenforce").Trim();
            if (log != null) log("SELinux: " + selinux);
            if (log != null) log("Копирую мост на магнитолу…");
            HeadUnit.Push(adb, serial, Script(), Staged);
            if (log != null) log("Сохраняю заводской скрипт и включаю мост…");
            string script =
                "setprop " + Prop + " 0; sleep 1; " +
                "mount -o remount,rw /vendor 2>/dev/null || mount -o remount,rw /vendor /vendor 2>/dev/null; " +
                "if [ ! -f " + Backup + " ]; then cp -p " + Remote + " " + Backup + "; fi; " +
                "cat " + Staged + " > " + Remote + "; chmod 755 " + Remote + "; sync; " +
                "mount -o remount,ro /vendor 2>/dev/null; " +
                "setprop " + Prop + " 1; sleep 4; " +
                "echo SVC=$(getprop init.svc.listenshell) MARK=$(grep -c '" + Marker + "' " + Remote + ") " +
                "RUN=$(ps -A -o ARGS 2>/dev/null | grep -c 'logcat -v brief'); tail -n 3 " + LogFile + " 2>/dev/null";
            string output = HeadUnit.Sh(adb, serial, 60, script);
            if (log != null) log(output.Trim());
            if (!output.Contains("SVC=running") || !output.Contains("MARK=1"))
                throw new InvalidOperationException("Мост не запустился. Ответ магнитолы: " + output.Trim());
            string warn = selinux.StartsWith("Enforcing", StringComparison.OrdinalIgnoreCase) ?
                " SELinux в режиме Enforcing: если кнопки не сработают, сохраните отчёт." : "";
            return "Готово: кнопки руля переключают треки в активном плеере, MEDIA открывает Яндекс Музыку, долгое нажатие HOME закрывает сторонние приложения. Работает и после перезагрузки магнитолы." + warn;
        }

        public static string Uninstall(string adb, string serial, Action<string> log) {
            HeadUnit.EnsureRoot(adb, serial, log);
            if (log != null) log("Останавливаю мост и возвращаю заводской скрипт…");
            HeadUnit.Push(adb, serial, Stock(), Staged + ".stock");
            string script =
                "setprop " + Prop + " 0; sleep 1; " +
                "mount -o remount,rw /vendor 2>/dev/null || mount -o remount,rw /vendor /vendor 2>/dev/null; " +
                "if [ -f " + Backup + " ]; then cat " + Backup + " > " + Remote + "; else cat " + Staged + ".stock > " + Remote + "; fi; " +
                "chmod 755 " + Remote + "; sync; mount -o remount,ro /vendor 2>/dev/null; " +
                "rm -f " + Staged + " " + Staged + ".stock; " +
                "echo MARK=$(grep -c '" + Marker + "' " + Remote + ") SVC=$(getprop init.svc.listenshell)";
            string output = HeadUnit.Sh(adb, serial, 60, script);
            if (log != null) log(output.Trim());
            if (!output.Contains("MARK=0")) throw new InvalidOperationException("Возврат не подтверждён: " + output.Trim());
            return "Мост удалён, заводской скрипт возвращён. Кнопки руля снова работают только со штатными приложениями магнитолы.";
        }
    }
}
