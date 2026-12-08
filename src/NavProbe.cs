using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace Qashqai {
    internal sealed class NavProbe {
        const string Pkg = "com.autonavi.amapauto", Yandex = "ru.yandex.yandexnavi";
        const int Wait = 30;
        static readonly Regex Trigger = new Regex(@"START u0|Unable to start service|Unable to bind|Not allowed to start|FATAL EXCEPTION|Abort background activity|Background activity start", RegexOptions.IgnoreCase);
        static readonly Regex KeyDown = new Regex(@"EV_KEY\s+(\S+)\s+DOWN");
        static readonly Regex Useful = new Regex(@"^KEY |START u0|ActivityNotFound|Unable to find explicit activity|FATAL EXCEPTION|Process: |Background activity|Abort background activity|Unable to start service|Unable to bind|Not allowed to start|amapauto|autonavi|yandexnavi|dfl\.navi|dfl\.launcher", RegexOptions.IgnoreCase);

        sealed class Capture {
            public string Name;
            public bool Seen, Skipped, Touch;
            public string Key = "", Top = "", Text = "";
            public State State = State.Warn;
            public readonly List<string> Lines = new List<string>();
        }

        readonly string adb, serial;
        readonly StringBuilder full = new StringBuilder();
        readonly List<Capture> captures = new List<Capture>();
        volatile bool skip, cancel;
        public Action<string, string> Prompt = (a, b) => { };
        public Action<int, State, string> Step = (i, s, d) => { };
        public Action<string> Log = s => { };
        public bool AllOk { get; private set; }

        public NavProbe(string adb, string serial) { this.adb = adb; this.serial = serial; }
        public void Skip() { skip = true; }
        public void Cancel() { cancel = true; skip = true; }

        string Sh(int seconds, string command) { return HeadUnit.Sh(adb, serial, seconds, command); }
        void Home() { Sh(10, "input keyevent 3"); }

        public string Run() {
            Prompt("Готовлю магнитолу…", "Ничего нажимать не нужно.");
            string version = HeadUnit.Version(adb, serial, Pkg);
            if (!version.Contains("yandex-bridge"))
                return Done("Мост не установлен: Amap " + (version == "" ? "отключён" : version) + ". Нажмите «Переназначить».", false, false);
            if (!Sh(10, "pm list packages " + Pkg).Contains("package:" + Pkg)) {
                Log("Мост был отключён для пользователя. Включаю.");
                Sh(30, "pm enable " + Pkg + " 2>&1; cmd package install-existing " + Pkg + " 2>&1");
            }
            if (!Sh(10, "pm list packages " + Yandex).Contains("package:" + Yandex))
                return Done("Яндекс.Навигатор не установлен. Установите его через «Выбрать APK…».", false, false);

            var nav = Listen(0, "Кнопка NAV", "Нажмите кнопку NAV", "На панели магнитолы или на руле, один раз.", false);
            if (cancel) return null;
            var card = Listen(1, "Плашка навигации", "Нажмите плашку навигации", "Внизу экрана магнитолы, один раз.", true);
            if (cancel) return null;

            Step(2, State.Busy, "Запускаю мост…");
            Prompt("Запускаю мост напрямую…", "Ничего нажимать не нужно.");
            Home();
            Thread.Sleep(1500);
            string direct = Sh(15, "am start -W -n " + Pkg + "/com.dfl.navi.hmi.view.StartupActivity");
            string top = HeadUnit.WaitYandex(adb, serial, 10);
            bool directOk = top.StartsWith(Yandex + "/");
            Step(2, directOk ? State.Ok : State.Bad, directOk ? "Открылся Яндекс.Навигатор." : "Навигатор не открылся" + (top == "" ? "." : ", на экране " + top + "."));
            full.AppendLine("==== Запуск моста напрямую ====").AppendLine(direct.Trim()).AppendLine("На экране: " + top).AppendLine();
            Home();

            string verdict;
            bool ok = nav.State == State.Ok && card.State == State.Ok;
            if (ok) verdict = "Всё работает: кнопка NAV и плашка открывают Яндекс.Навигатор.";
            else if (!directOk) verdict = "Мост не открывает Навигатор даже при прямом запуске" + (top == "" ? "." : " (на экране " + top + ").") + " Нужен отчёт.";
            else {
                var bad = new[] { nav, card }.Where(c => c.State != State.Ok).Select(c => c.Name + ": " + c.Text.TrimEnd('.').ToLowerFirst() + ".");
                verdict = "Мост работает. " + String.Join(" ", bad.ToArray());
            }
            return Done(verdict, ok, true);
        }

        Capture Listen(int index, string name, string title, string hint, bool touch) {
            var c = new Capture { Name = name };
            captures.Add(c);
            skip = false;
            Prompt("Подождите…", "Готовлю следующий шаг.");
            Step(index, State.Busy, "Готовлю…");
            Home();
            Thread.Sleep(1500);
            Sh(10, "logcat -c");
            var sync = new object();
            DateTime? hit = null;
            Action<string> onLog = l => {
                lock (sync) {
                    c.Lines.Add(l);
                    if (hit == null && Trigger.IsMatch(l)) hit = DateTime.Now;
                }
            };
            Action<string> onKey = l => {
                var m = KeyDown.Match(l);
                if (!m.Success) return;
                lock (sync) {
                    bool t = m.Groups[1].Value.StartsWith("BTN_");
                    if (t) c.Touch = true; else c.Key = m.Groups[1].Value;
                    c.Lines.Add("KEY " + l.Trim());
                    if (hit == null && (!t || touch)) hit = DateTime.Now;
                }
            };
            Process logcat = null, events = null;
            try {
                logcat = Adb.Stream(adb, onLog, "-s", serial, "shell", "logcat -v time");
                events = Adb.Stream(adb, onKey, "-s", serial, "shell", "getevent -l");
                Thread.Sleep(800);
                Step(index, State.Busy, "Жду нажатия…");
                Log(title + ". Жду " + Wait + " с.");
                var start = DateTime.Now;
                while (!skip) {
                    DateTime? h;
                    lock (sync) h = hit;
                    if (h != null && (DateTime.Now - h.Value).TotalSeconds >= 3) break;
                    int left = Wait - (int)(DateTime.Now - start).TotalSeconds;
                    if (h == null && left <= 0) break;
                    if (h != null) Prompt("Нажатие получено", "Смотрю, что запустилось…");
                    else Prompt(title, hint + " Осталось " + left + " с.");
                    Thread.Sleep(250);
                }
            } finally {
                Adb.Stop(logcat);
                Adb.Stop(events);
            }
            lock (sync) {
                c.Seen = hit != null;
                c.Skipped = skip && hit == null;
            }
            if (cancel) return c;
            if (c.Seen) Prompt("Нажатие получено", "Смотрю, что открылось…");
            c.Top = HeadUnit.WaitYandex(adb, serial, c.Seen ? 8 : 1);
            List<string> lines;
            lock (sync) lines = c.Lines.ToList();
            full.AppendLine("==== " + name + " ====");
            foreach (var l in lines) full.AppendLine(l);
            full.AppendLine("На экране: " + c.Top).AppendLine();
            State st;
            c.Text = Classify(lines, c.Top, c.Seen, c.Skipped, c.Key, touch, out st);
            c.State = st;
            Step(index, c.State, c.Text);
            Log(name + ": " + c.Text);
            return c;
        }

        internal static string Classify(IList<string> lines, string top, bool seen, bool skipped, string key, bool touch, out State state) {
            string all = String.Join("\n", lines);
            var starts = Regex.Matches(all, @"START u0 \{[^}]*?cmp=([\w\.]+)/([\w\.\$]+)").Cast<Match>()
                .Select(m => m.Groups[1].Value + "/" + (m.Groups[2].Value.StartsWith(".") ? m.Groups[1].Value + m.Groups[2].Value : m.Groups[2].Value))
                .Distinct().ToList();
            var amap = starts.Where(x => x.StartsWith(Pkg + "/")).ToList();
            var unknown = amap.Select(x => x.Substring(Pkg.Length + 1)).Where(x => !HeadUnit.BridgeActivities.Contains(x)).ToList();
            var services = Services(all);
            bool missing = Regex.IsMatch(all, @"Unable to find explicit activity|ActivityNotFoundException");
            bool bridgeCrash = Regex.IsMatch(all, @"FATAL EXCEPTION[\s\S]{0,300}?Process: com\.autonavi\.amapauto");
            bool yandexCrash = Regex.IsMatch(all, @"FATAL EXCEPTION[\s\S]{0,300}?Process: ru\.yandex\.yandexnavi");
            bool blocked = Regex.IsMatch(all, @"Background activity start|Abort background activity", RegexOptions.IgnoreCase);
            bool yandexStarted = starts.Any(x => x.StartsWith(Yandex + "/"));

            state = State.Bad;
            if ((top ?? "").StartsWith(Yandex + "/")) { state = State.Ok; return "Открылся Яндекс.Навигатор."; }
            if (skipped) { state = State.Warn; return "Пропущено."; }
            if (!seen) { state = State.Warn; return touch ? "Касание не замечено." : "Нажатие не замечено. Android не получил ни события кнопки, ни запуска экрана."; }
            if (unknown.Count > 0) return "Вызывает экран " + String.Join(", ", unknown.ToArray()) + ", которого нет в мосте.";
            if (services.Count > 0) return "Обращается к службе Amap " + String.Join(", ", services.ToArray()) + ", которой нет в мосте.";
            if (missing) return "Android не нашёл вызываемый экран.";
            if (bridgeCrash) return "Мост падает при запуске.";
            if (yandexCrash) return "Яндекс.Навигатор падает при запуске.";
            if (blocked) return "Android заблокировал запуск Навигатора из фона.";
            if (yandexStarted) { state = State.Warn; return "Навигатор запускался, но на экране его нет."; }
            if (amap.Count > 0) return "Мост запустился, Навигатор не открылся.";
            if (starts.Count > 0) return "Запускает " + String.Join(", ", starts.ToArray()) + " вместо Amap.";
            if (!String.IsNullOrEmpty(key)) return "Кнопка " + key + " нажата, но система ничего не запустила.";
            return "Нажатие получено, но ничего не запустилось.";
        }
        internal static List<string> Services(string all) {
            var list = new List<string>();
            foreach (Match m in Regex.Matches(all, @"(?:Unable to start service|Unable to bind|Not allowed to start service) Intent \{([^}]*)\}")) {
                string body = m.Groups[1].Value;
                if (body.IndexOf(Pkg, StringComparison.Ordinal) < 0) continue;
                var cmp = Regex.Match(body, @"cmp=" + Regex.Escape(Pkg) + @"/([\w\.\$]+)");
                var act = Regex.Match(body, @"act=([\w\.\$]+)");
                string name = cmp.Success ? (cmp.Groups[1].Value.StartsWith(".") ? Pkg + cmp.Groups[1].Value : cmp.Groups[1].Value) : act.Success ? act.Groups[1].Value : Pkg;
                if (!list.Contains(name)) list.Add(name);
            }
            return list;
        }

        string Done(string verdict, bool ok, bool steps) {
            AllOk = ok;
            string file = null;
            try {
                Directory.CreateDirectory(Journal.Folder);
                file = Path.Combine(Journal.Folder, "nav-" + DateTime.Now.ToString("yyyy-MM-dd_HH-mm-ss") + ".txt");
                File.WriteAllText(file, full.ToString() + "==== dumpsys package " + Pkg + " ====\r\n" + Sh(15, "dumpsys package " + Pkg), new UTF8Encoding(false));
            } catch (Exception) { file = null; }
            var b = new StringBuilder();
            b.AppendLine("Проверка NAV · " + DateTime.Now);
            b.AppendLine("Итог: " + verdict);
            b.AppendLine("Amap: " + HeadUnit.Version(adb, serial, Pkg));
            foreach (var c in captures)
                b.AppendLine(c.Name + ": " + c.Text + (c.Key != "" ? " Клавиша: " + c.Key + "." : "") + (c.Top != "" ? " На экране: " + c.Top + "." : ""));
            if (file != null) b.AppendLine("Полный журнал: " + file);
            if (steps) {
                b.AppendLine("Строки logcat:");
                foreach (var c in captures) {
                    b.AppendLine("  [" + c.Name + "]");
                    foreach (var l in c.Lines.Where(x => Useful.IsMatch(x)).Take(80)) b.AppendLine("  " + l.TrimEnd('\r'));
                }
            }
            HeadUnit.LastNavProbe = b.ToString();
            if (file != null) Log("Полный журнал: " + file);
            return verdict;
        }
    }

    internal static class TextCase {
        public static string ToLowerFirst(this string s) {
            if (String.IsNullOrEmpty(s) || s.Length > 1 && Char.IsUpper(s[1]) || s.StartsWith("Android") || s.StartsWith("Яндекс")) return s;
            return Char.ToLower(s[0]) + s.Substring(1);
        }
    }

    internal sealed class NavProbeDialog : Dialog {
        readonly NavProbe probe;
        readonly Txt big, small;
        readonly StatusRow[] rows;
        readonly UiButton skipBtn, closeBtn;
        bool running;
        public string Verdict { get; private set; }
        public bool AllOk { get; private set; }

        public NavProbeDialog(string adb, string serial, Action<string> log) : base("Проверка кнопки NAV", 560) {
            ShowIcon = false;
            Body.Controls.Add(new Txt("Проверка кнопки NAV", Ui.Semi(13), Ui.Ink));
            Body.Controls.Add(new Txt("Программа следит за магнитолой и подсказывает, что нажать. Мост и Навигатор не меняются.", Ui.F(9.5f), Ui.Muted));
            var card = new Card().Tint(Ui.Well, Ui.Border);
            card.Padding = new Padding(Ui.S(18), Ui.S(16), Ui.S(18), Ui.S(16));
            big = new Txt("Готовлю магнитолу…", Ui.Semi(15), Ui.Ink);
            small = new Txt("", Ui.F(10), Ui.Muted);
            card.Controls.Add(big);
            card.Controls.Add(small);
            Body.Controls.Add(card);
            rows = new[] { new StatusRow("Кнопка NAV"), new StatusRow("Плашка навигации"), new StatusRow("Запуск моста напрямую") };
            var list = new Stack(10);
            foreach (var r in rows) list.Controls.Add(r);
            Body.Controls.Add(list);
            skipBtn = new UiButton("Пропустить шаг", null, Look.Secondary);
            closeBtn = new UiButton("Отмена", null, Look.Secondary) { DialogResult = DialogResult.Cancel };
            var buttons = new Flow(8);
            buttons.Controls.Add(skipBtn);
            buttons.Controls.Add(closeBtn);
            Body.Controls.Add(buttons);
            CancelButton = closeBtn;

            probe = new NavProbe(adb, serial) {
                Prompt = (a, b) => Post(() => {
                    if (big.Text == a && small.Text == b) return;
                    big.Text = a; small.Text = b; Fit();
                }),
                Step = (i, s, d) => Post(() => { rows[i].Set(s, null, d); Fit(); }),
                Log = log
            };
            skipBtn.Click += (s, e) => probe.Skip();
            FormClosing += (s, e) => { if (running) probe.Cancel(); };
            Shown += async (s, e) => {
                running = true;
                string verdict;
                bool failed = false;
                try { verdict = await Task.Run(() => probe.Run()); }
                catch (Exception ex) { verdict = ex.GetBaseException().Message; failed = true; }
                running = false;
                if (IsDisposed || verdict == null) return;
                Verdict = verdict;
                AllOk = !failed && probe.AllOk;
                big.Text = AllOk ? "Всё работает" : "Готово";
                small.Text = verdict + " Результат записан в журнал и в отчёт.";
                skipBtn.Visible = false;
                closeBtn.Text = "Закрыть";
                closeBtn.Kind = Look.Primary;
                closeBtn.DialogResult = DialogResult.OK;
                closeBtn.Invalidate();
                Ui.Reflow(Body);
                Fit();
                closeBtn.Focus();
            };
        }
        void Post(Action a) {
            if (IsDisposed || Disposing) return;
            try { if (InvokeRequired) BeginInvoke((Action)(() => { if (!IsDisposed) a(); })); else a(); } catch (Exception) { }
        }
    }
}
