using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace Qashqai {
    internal static class App {
        [STAThread] static int Main(string[] args) {
            if (args.Length == 2 && args[0] == "--network-report") {
                try { File.WriteAllText(args[1], Network.Report(), new UTF8Encoding(true)); return 0; }
                catch { return 1; }
            }
            bool autoFix = args.Length == 1 && args[0] == "--fix53";
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new Wizard(autoFix));
            return 0;
        }
    }

    internal sealed class Wizard : Form {
        readonly ComboBox devices = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Dock = DockStyle.Fill };
        readonly TextBox details = new TextBox { ReadOnly = true, Multiline = true, Dock = DockStyle.Fill, ScrollBars = ScrollBars.Vertical };
        readonly TextBox log = new TextBox { ReadOnly = true, Multiline = true, Dock = DockStyle.Fill, ScrollBars = ScrollBars.Vertical, BackColor = SystemColors.Window };
        readonly Label guide = new Label { Dock = DockStyle.Fill, AutoEllipsis = true };
        readonly Label outcome = new Label { Dock = DockStyle.Fill, AutoEllipsis = true };
        readonly Label address = new Label { Dock = DockStyle.Fill, AutoEllipsis = true };
        readonly Label serverState = new Label { AutoSize = true, Margin = new Padding(6, 8, 0, 0) };
        readonly Button install, pairing, hotspot, fix53, server, connect, navi, amap, xmlfix, save, sdk, import, elevate;
        readonly CheckBox restoreProxy = new CheckBox { Text = "При выходе вернуть DNS-прокси Windows", AutoSize = true, Checked = true, Margin = new Padding(8, 6, 0, 0) };
        readonly Timer timer = new Timer { Interval = 6000 };
        bool busy, closed, autoFix;
        DnsRedirect dns;
        string adbPath, lastReport = "", lastShown = "";
        Target Selected { get { return devices.SelectedItem as Target; } }

        static Button Button(string name, EventHandler click) {
            var b = new Button { Text = name, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
                Padding = new Padding(6, 3, 6, 3), Margin = new Padding(0, 0, 6, 0) };
            b.Click += click; return b;
        }
        static Label Title(string text) {
            return new Label { Text = text, AutoSize = true, Font = new Font("Segoe UI", 11, FontStyle.Bold),
                Margin = new Padding(0, 6, 0, 4) };
        }
        static FlowLayoutPanel Row(params Control[] controls) {
            var p = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, WrapContents = true, Margin = Padding.Empty };
            p.Controls.AddRange(controls); return p;
        }
        static void Link(string uri) {
            try { Process.Start(new ProcessStartInfo(uri) { UseShellExecute = true }); }
            catch (Exception e) { MessageBox.Show(e.Message, "Не удалось открыть ссылку"); }
        }
        void RestartElevated(string arguments) {
            try {
                string exe = Process.GetCurrentProcess().MainModule.FileName;
                Process.Start(new ProcessStartInfo(exe, arguments) { UseShellExecute = true, Verb = "runas" });
                Close();
            } catch (System.ComponentModel.Win32Exception) { outcome.Text = "Нужны права администратора — подтвердите запрос Windows."; }
            catch (Exception e) { outcome.Text = "Не удалось перезапустить мастер: " + e.GetBaseException().Message; }
        }
        public Wizard() : this(false) { }
        public Wizard(bool startFix) {
            autoFix = startFix;
            Text = "Qashqai · Установка приложений";
            Font = new Font("Segoe UI", 10); AutoScaleMode = AutoScaleMode.Dpi; AutoScroll = true;
            ClientSize = new Size(880, 760); MinimumSize = new Size(700, 620); StartPosition = FormStartPosition.CenterScreen;
            var table = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(18, 12, 18, 12), ColumnCount = 1, RowCount = 14 };
            table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
            for (int i = 0; i < table.RowCount; i++) table.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            table.RowStyles[2] = new RowStyle(SizeType.Percent, 40);
            table.RowStyles[7] = new RowStyle(SizeType.Absolute, 38);
            table.RowStyles[8] = new RowStyle(SizeType.Absolute, 35);
            table.RowStyles[9] = new RowStyle(SizeType.Absolute, 55);
            table.RowStyles[12] = new RowStyle(SizeType.Absolute, 46);
            table.RowStyles[13] = new RowStyle(SizeType.Percent, 60);
            Controls.Add(table);
            hotspot = Button("Раздать Wi-Fi с ПК", async (s,e) => await RunOp(() => Network.StartHotspot()));
            fix53 = Button("Исправить порт 53 автоматически", async (s,e) => await Fix53());
            server = Button("Запустить сервер магазина", async (s,e) => await RunOp(() => Store.Start(AppendLog)));
            connect = Button("Подключиться по IP…", async (s,e) => await ConnectByIp());
            navi = Button("NAV → Яндекс.Навигатор", async (s,e) => await Navi());
            amap = Button("Удалить карты Amap (11 ГБ)", async (s,e) => await Amap());
            xmlfix = Button("Фикс: приложения не слетают", async (s,e) => await XmlFix());
            elevate = Button("Запустить от администратора", (s,e) => RestartElevated(""));
            elevate.Visible = !Hotspot.IsAdmin();
            save = Button("Сохранить отчёт", (s,e) => SaveReport());
            sdk = Button("Скачать Platform-Tools", (s,e) => Link(Adb.Download));
            import = Button("Открыть ZIP от Google…", async (s,e) => await ImportTools());
            pairing = Button("Сопряжение по Wi-Fi", async (s,e) => await Pair());
            install = Button("Выбрать и установить APK…", async (s,e) => await Install());
            table.Controls.Add(Title("1. Подключение компьютера"), 0, 0);
            table.Controls.Add(Row(hotspot, fix53, Button("Параметры хот-спота", (s,e) => Link("ms-settings:network-mobilehotspot")),
                Button("Обновить", async (s,e) => await RefreshAsync()), save, elevate, restoreProxy), 0, 1);
            table.Controls.Add(details, 0, 2);
            table.Controls.Add(Title("2. Сервер магазина"), 0, 3);
            table.Controls.Add(Row(server, serverState), 0, 4);
            table.Controls.Add(Title("3. Магнитола (ADB)"), 0, 5);
            table.Controls.Add(Row(connect, pairing, sdk, import), 0, 6);
            table.Controls.Add(guide, 0, 7);
            table.Controls.Add(devices, 0, 8);
            table.Controls.Add(address, 0, 9);
            table.Controls.Add(Title("4. Приложение и настройка магнитолы"), 0, 10);
            table.Controls.Add(Row(install, navi, amap, xmlfix), 0, 11);
            table.Controls.Add(outcome, 0, 12);
            table.Controls.Add(log, 0, 13);
            details.Text = "Читаю сетевые интерфейсы Windows…";
            SetButtons();
            devices.SelectedIndexChanged += async (s,e) => { SetButtons(); if (!busy) await RefreshAsync(); };
            Shown += async (s,e) => { timer.Start(); await RefreshAsync(); if (autoFix) await Fix53(); };
            timer.Tick += async (s,e) => await RefreshAsync();
            FormClosed += (s,e) => {
                closed = true; timer.Stop(); timer.Dispose();
                if (dns != null) { try { dns.Dispose(); } catch (Exception) { } dns = null; }
                if (restoreProxy.Checked && Hotspot.DnsProxyEnabled() == 0) { try { Hotspot.EnableDnsProxy(); } catch (Exception) { } }
            };
        }
        void SetButtons() {
            bool ready = !busy && Selected != null && Selected.Ready && adbPath != null;
            install.Enabled = ready; navi.Enabled = ready; amap.Enabled = ready; xmlfix.Enabled = ready;
            hotspot.Enabled = fix53.Enabled = server.Enabled = !busy;
            connect.Enabled = pairing.Enabled = !busy && adbPath != null;
            save.Enabled = !busy && lastReport != "";
            sdk.Visible = import.Visible = adbPath == null; import.Enabled = !busy;
            devices.Enabled = !busy;
        }
        async Task RefreshAsync() {
            if (busy || closed) return;
            busy = true; SetButtons();
            try {
                string report = await Task.Run((Func<string>)Network.Report);
                string health = await Task.Run((Func<string>)Store.Health);
                if (closed) return;
                serverState.Text = health == null ? "Сервер не запущен." : "Сервер отвечает: " + health;
                lastReport = report;
                string shown = report;
                if (dns != null) {
                    string detected = Hotspot.HotspotAddress();
                    if (detected != null) dns.Target = detected;
                    shown += Environment.NewLine + Environment.NewLine + "Мастер держит порт 53: домены магазина -> " + dns.Target + ".";
                }
                if (shown != lastShown) { lastShown = shown; details.Text = shown; }
                adbPath = Adb.Locate();
                var previous = Selected;
                var targets = new List<Target>();
                string note;
                if (adbPath == null) note = "Скачайте SDK Platform-Tools for Windows у Google и выберите ZIP. Мастер сам распакует ADB.";
                else {
                    targets = await Task.Run(() => Adb.ParseDevices(Adb.Run(adbPath, 10, null, "devices", "-l")));
                    note = targets.Count == 0 ? "Подключите USB-кабель с передачей данных и разрешите отладку на магнитоле. Для Wi-Fi используйте общую сеть роутера, телефона или ноутбука и штатное сопряжение." :
                        targets.Count == 1 ? "Проверьте модель и идентификатор перед установкой." : "Обнаружено несколько устройств. Выберите свою магнитолу в списке.";
                }
                if (closed) return;
                var chosen = targets.FirstOrDefault(t => previous != null && t.Serial == previous.Serial && t.Transport == previous.Transport);
                devices.BeginUpdate(); devices.Items.Clear(); devices.Items.AddRange(targets.ToArray());
                if (chosen != null) devices.SelectedItem = chosen;
                else if (targets.Count == 1) devices.SelectedIndex = 0;
                devices.EndUpdate(); guide.Text = note;
                address.Text = "";
                var current = Selected;
                if (current != null && current.Ready) {
                    try {
                        string ips = await Task.Run(() => Adb.Run(adbPath, 7, null, "-t", current.Transport, "shell", "ip", "-o", "-4", "addr", "show", "scope", "global"));
                        if (closed) return;
                        var matches = Regex.Matches(ips, @"(?m)^\d+:\s+(\S+)\s+inet\s+(([0-9.]+)/\d+)").Cast<Match>().ToArray();
                        var entries = matches.Select(m => m.Groups[1].Value + " " + m.Groups[2].Value).ToArray();
                        address.Text = entries.Length == 0 ? "Устройство пока не сообщило адрес IPv4." : "IPv4 устройства: " + String.Join(", ", entries);
                        var peers = matches.Where(m => Regex.IsMatch(m.Groups[1].Value, "^(wlan|swlan|wifi|eth)"))
                            .Select(m => m.Groups[3].Value).Distinct().ToArray();
                        if (peers.Length > 0) {
                            string routes = await Task.Run(() => String.Join("  ·  ", peers.Select(p => Network.RouteTo(IPAddress.Parse(p)))));
                            if (!closed) address.Text += Environment.NewLine + routes;
                        }
                    } catch (Exception e) { if (!closed) address.Text = "Адрес IPv4 недоступен: " + e.Message; }
                } else if (current != null) address.Text = current.ToString();
            } catch (Exception e) {
                if (!closed) { devices.Items.Clear(); address.Text = ""; guide.Text = "Проверка подключения: " + e.GetBaseException().Message; }
            } finally { busy = false; if (!closed) SetButtons(); }
        }
        void AppendLog(string line) {
            if (closed) return;
            try {
                BeginInvoke((Action)delegate { if (!closed) log.AppendText(line + Environment.NewLine); });
            } catch (Exception) { }
        }
        // Сценарий из «Хот-спот_порт_53_инструкция.txt» одной кнопкой: сам находит IP,
        // отключает DNS-прокси SharedAccess, держит подмену на 53 и возвращает всё при выходе.
        async Task Fix53() {
            if (busy || closed) return;
            if (!Hotspot.IsAdmin()) { RestartElevated("--fix53"); return; }
            busy = true; SetButtons(); outcome.Text = "Исправляю порт 53…";
            try {
                if (dns != null) { try { dns.Dispose(); } catch (Exception) { } dns = null; }
                dns = new DnsRedirect(53);
                dns.Log += AppendLog;
                await Task.Run(() => Hotspot.Fix(AppendLog, dns));
                if (!closed) outcome.Text = "Готово. Подмена DNS работает. Подключите магнитолу к хот-споту, перезапустите на ней Wi-Fi и откройте магазин.";
            } catch (Exception e) {
                if (dns != null) { try { dns.Dispose(); } catch (Exception) { } dns = null; }
                if (!closed) outcome.Text = "Не получилось: " + e.GetBaseException().Message;
            } finally { busy = false; if (!closed) SetButtons(); }
            if (!closed) await RefreshAsync();
        }
        async Task Navi() {
            var target = Selected;
            if (target == null || !target.Ready || busy) return;
            if (MessageBox.Show(this, "Кнопка NAV будет открывать Яндекс.Навигатор: мастер поставит крошечный NaviBridge вместо штатных карт Amap.\n" +
                "Карты Amap отключатся (данные и ~11 ГБ освободятся), магнитола может один раз перезагрузиться.\n\nПродолжить?",
                "Кнопка NAV", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            string exe = adbPath, serial = target.Serial;
            await RunOp(() => HeadUnit.InstallNavi(exe, serial, AppendLog));
        }
        async Task Amap() {
            var target = Selected;
            if (target == null || !target.Ready || busy) return;
            if (MessageBox.Show(this, "Очистить данные и карты Amap на магнитоле (~11 ГБ)? Штатное приложение отключится для пользователя; " +
                "вернуть можно пунктом R из папки 05 комплекта.", "Карты Amap", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            string exe = adbPath, serial = target.Serial;
            await RunOp(() => HeadUnit.DeleteAmapMaps(exe, serial, AppendLog));
        }
        async Task XmlFix() {
            var target = Selected;
            if (target == null || !target.Ready || busy) return;
            if (MessageBox.Show(this, "Отключить заводскую проверку xml_check, которая стирает RuStore и настройки после перезагрузки? " +
                "Оригинал сохраняется как xml_check.orig (действие папки 08 комплекта).", "Фикс приложений",
                MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            string exe = adbPath, serial = target.Serial;
            await RunOp(() => HeadUnit.FixXmlCheck(exe, serial, AppendLog));
        }
        async Task ConnectByIp() {
            if (busy || adbPath == null) return;
            using (var dialog = new IpDialog()) {
                timer.Stop();
                try {
                    if (dialog.ShowDialog(this) != DialogResult.OK) return;
                    string exe = adbPath, ip = dialog.Address;
                    await RunOp(() => HeadUnit.Connect(exe, ip));
                } finally { if (!closed) timer.Start(); }
            }
        }
        async Task RunOp(Func<string> operation) {
            if (busy || closed) return;
            busy = true; SetButtons(); outcome.Text = "Выполняется…";
            try { string message = await Task.Run(operation); if (!closed) outcome.Text = message; }
            catch (Exception e) { if (!closed) outcome.Text = "Операция не подтверждена. " + e.GetBaseException().Message; }
            finally { busy = false; if (!closed) SetButtons(); }
            if (!closed) await RefreshAsync();
        }
        async Task Install() {
            var target = Selected;
            if (target == null || !target.Ready || busy) return;
            using (var dialog = new OpenFileDialog { Filter = "Приложения Android (*.apk)|*.apk", Title = "Установка на " + target }) {
                timer.Stop();
                try {
                    if (dialog.ShowDialog(this) != DialogResult.OK) return;
                    string path = dialog.FileName, exe = adbPath;
                    await RunOp(() => Adb.Install(exe, target, path));
                } finally { if (!closed) timer.Start(); }
            }
        }
        async Task ImportTools() {
            if (busy) return;
            using (var dialog = new OpenFileDialog { Filter = "Архив SDK Platform-Tools (*.zip)|*.zip", Title = "Выберите архив SDK Platform-Tools с сайта Google" }) {
                timer.Stop();
                try {
                    if (dialog.ShowDialog(this) != DialogResult.OK) return;
                    string zip = dialog.FileName; await RunOp(() => Adb.ImportTools(zip));
                } finally { if (!closed) timer.Start(); }
            }
        }
        async Task Pair() {
            if (busy || adbPath == null) return;
            busy = true; timer.Stop(); SetButtons();
            string[] endpoints = new string[0];
            try {
                outcome.Text = "Ищу объявления штатного сопряжения Android…";
                try { endpoints = await Task.Run(() => Adb.PairServices(Adb.Run(adbPath, 8, null, "mdns", "services"))); }
                catch (Exception) { /* Devices also display their pairing endpoint when discovery is unavailable. */ }
                if (closed) return;
                using (var prompt = new PairDialog(endpoints)) {
                    if (prompt.ShowDialog(this) != DialogResult.OK) { outcome.Text = ""; return; }
                    string endpoint = prompt.Endpoint, code = prompt.Code, exe = adbPath;
                    outcome.Text = "Выполняется сопряжение…";
                    string reply = await Task.Run(() => Adb.Run(exe, 25, code, "pair", endpoint));
                    if (!closed) outcome.Text = reply.IndexOf("Successfully paired", StringComparison.OrdinalIgnoreCase) >= 0 ?
                        "Сопряжение подтверждено. Ожидаю появления устройства в ADB." : "Сопряжение не подтверждено. " + reply;
                }
            } catch (Exception e) { if (!closed) outcome.Text = "Сопряжение: " + e.GetBaseException().Message; }
            finally { busy = false; if (!closed) { timer.Start(); SetButtons(); } }
            if (!closed) await RefreshAsync();
        }
        void SaveReport() {
            using (var d = new SaveFileDialog { FileName = "qashqai-network.txt", Filter = "Текст (*.txt)|*.txt" }) {
                if (d.ShowDialog(this) != DialogResult.OK) return;
                try { File.WriteAllText(d.FileName, lastReport + Environment.NewLine + guide.Text + Environment.NewLine + address.Text + Environment.NewLine + log.Text, new UTF8Encoding(true)); }
                catch (Exception e) { MessageBox.Show(this,e.Message,"Ошибка записи"); }
            }
        }
    }
    internal sealed class PairDialog : Form {
        readonly ComboBox endpoint = new ComboBox { Dock = DockStyle.Fill };
        readonly TextBox code = new TextBox { Dock = DockStyle.Fill, UseSystemPasswordChar = true, MaxLength = 6 };
        public string Endpoint { get { return endpoint.Text.Trim(); } }
        public string Code { get { return code.Text.Trim(); } }
        public PairDialog(string[] choices) {
            Text = "Сопряжение Android по Wi-Fi"; Font = new Font("Segoe UI", 10);
            ClientSize = new Size(540, 265); FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterParent; MaximizeBox = false; MinimizeBox = false;
            var layout = new TableLayoutPanel { Padding = new Padding(16), Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 6 };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100)); Controls.Add(layout);
            layout.Controls.Add(new Label { AutoSize = true, MaximumSize = new Size(490,0), Text = "На магнитоле откройте «Беспроводная отладка» → «Сопряжение с помощью кода». Сверьте адрес с экраном устройства." });
            layout.Controls.Add(new Label { AutoSize = true, Text = "Адрес и порт сопряжения" }); layout.Controls.Add(endpoint);
            endpoint.Items.AddRange(choices); if (choices.Length == 1) endpoint.SelectedIndex = 0;
            layout.Controls.Add(new Label { AutoSize = true, Text = "Шестизначный код с экрана магнитолы" }); layout.Controls.Add(code);
            var ok = new Button { Text = "Соединить", AutoSize = true, Enabled = false, DialogResult = DialogResult.OK };
            EventHandler validate = (s,e) => ok.Enabled = Adb.Endpoint(Endpoint) && Regex.IsMatch(Code, "^[0-9]{6}$");
            endpoint.TextChanged += validate; code.TextChanged += validate;
            layout.Controls.Add(ok); AcceptButton = ok;
        }
    }
    internal sealed class IpDialog : Form {
        readonly TextBox input = new TextBox { Dock = DockStyle.Fill };
        public string Address { get { return input.Text.Trim(); } }
        static string LastAddress() {
            try {
                string root = AppDomain.CurrentDomain.BaseDirectory;
                foreach (string path in new[] { Path.Combine(root, "last_ip.txt"),
                    Path.Combine(root, "..", "04_ADB_и_установка_любых_APK", "last_ip.txt") }) {
                    if (File.Exists(path)) {
                        string value = File.ReadAllText(path).Trim();
                        if (value != "") return value;
                    }
                }
            } catch (Exception) { }
            return "192.168.137.";
        }
        public IpDialog() {
            Text = "Подключение к магнитоле по ADB"; Font = new Font("Segoe UI", 10);
            ClientSize = new Size(520, 190); FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterParent; MaximizeBox = false; MinimizeBox = false;
            var layout = new TableLayoutPanel { Padding = new Padding(16), Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 4 };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100)); Controls.Add(layout);
            layout.Controls.Add(new Label { AutoSize = true, MaximumSize = new Size(470, 0),
                Text = "IP магнитолы: Настройки → Wi-Fi → ваша сеть → сведения (вид 192.168.x.x). Порт 5555 добавится сам." });
            layout.Controls.Add(new Label { AutoSize = true, Text = "Адрес магнитолы" });
            input.Text = LastAddress();
            layout.Controls.Add(input);
            var ok = new Button { Text = "Подключить", AutoSize = true, DialogResult = DialogResult.OK };
            layout.Controls.Add(ok); AcceptButton = ok;
            input.Focus(); input.SelectAll();
        }
    }
}
