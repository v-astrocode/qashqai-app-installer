using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Windows.Forms;

[assembly: AssemblyTitle("Qashqai App Installer")]
[assembly: AssemblyProduct("Qashqai App Installer")]
[assembly: AssemblyDescription("Установка приложений на магнитолу Nissan Qashqai (HSAE P200)")]
[assembly: AssemblyVersion("2.0.0.0")]
[assembly: AssemblyFileVersion("2.0.0.0")]

namespace Qashqai {
    internal static class App {
        [STAThread] static int Main(string[] args) {
            if (args.Length == 2 && args[0] == "--network-report") {
                try { File.WriteAllText(args[1], Network.Report(), new UTF8Encoding(true)); return 0; }
                catch { return 1; }
            }
            bool created;
            using (var mutex = new Mutex(true, "Local\\QashqaiAppInstaller", out created)) {
                if (!created && !mutex.WaitOne(TimeSpan.FromSeconds(6))) {
                    MessageBox.Show("Мастер уже запущен. Переключитесь на его окно.", "Qashqai", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return 0;
                }
                Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
                Application.ThreadException += (s, e) => Journal.Write("Ошибка: " + e.Exception);
                AppDomain.CurrentDomain.UnhandledException += (s, e) => { Journal.Write("Сбой: " + e.ExceptionObject); Hotspot.RestoreIfChanged(); };
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                using (var g = Graphics.FromHwnd(IntPtr.Zero)) Ui.Scale = g.DpiX / 96f;
                Settings.Load();
                if (Embedded.Root == null) Journal.Write("Встроенных файлов нет.");
                Journal.Write("Запуск мастера " + Assembly.GetExecutingAssembly().GetName().Version + " из " + AppDomain.CurrentDomain.BaseDirectory);
                Application.Run(new Wizard());
                try { mutex.ReleaseMutex(); } catch (Exception) { }
            }
            return 0;
        }
    }

    internal enum Mode { None, Router, Hotspot, Adb }

    internal static class Settings {
        public static string Folder {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "QashqaiAppInstaller"); }
        }
        static string File0 { get { return Path.Combine(Folder, "settings.txt"); } }
        public static Mode Mode;
        public static bool CertsDone;
        public static void Load() {
            try {
                if (!File.Exists(File0)) return;
                foreach (string line in File.ReadAllLines(File0)) {
                    int eq = line.IndexOf('=');
                    if (eq < 0) continue;
                    string k = line.Substring(0, eq).Trim(), v = line.Substring(eq + 1).Trim();
                    if (k == "mode") Mode = v == "router" ? Mode.Router : v == "hotspot" ? Mode.Hotspot : v == "adb" ? Mode.Adb : Mode.None;
                    if (k == "certs") CertsDone = v == "1";
                }
            } catch (Exception) { }
        }
        public static void Save() {
            try {
                Directory.CreateDirectory(Folder);
                File.WriteAllLines(File0, new[] {
                    "mode=" + (Mode == Mode.Router ? "router" : Mode == Mode.Hotspot ? "hotspot" : Mode == Mode.Adb ? "adb" : ""),
                    "certs=" + (CertsDone ? "1" : "0")
                });
            } catch (Exception) { }
        }
    }

    internal static class Journal {
        static readonly object gate = new object();
        public static string Folder { get { return Path.Combine(Settings.Folder, "logs"); } }
        public static string Current { get { return Path.Combine(Folder, DateTime.Now.ToString("yyyy-MM-dd") + ".log"); } }
        public static void Write(string line) {
            try {
                lock (gate) {
                    Directory.CreateDirectory(Folder);
                    File.AppendAllText(Current, DateTime.Now.ToString("HH:mm:ss") + "  " + line + Environment.NewLine, new UTF8Encoding(false));
                }
            } catch (Exception) { }
        }
    }

    internal static class Usb {
        public sealed class Drive {
            public string Root, Label, Format;
            public long Size;
            public override string ToString() {
                return Root.TrimEnd('\\') + "  " + (Label == "" ? "Флешка" : Label) + "  ·  " + Format + "  ·  " + (Size / 1024.0 / 1024 / 1024).ToString("0.#") + " ГБ";
            }
        }
        public static List<Drive> List() {
            var list = new List<Drive>();
            foreach (var d in DriveInfo.GetDrives()) {
                try {
                    if (d.DriveType != DriveType.Removable || !d.IsReady) continue;
                    list.Add(new Drive { Root = d.RootDirectory.FullName, Label = d.VolumeLabel ?? "", Format = d.DriveFormat ?? "", Size = d.TotalSize });
                } catch (Exception) { }
            }
            return list;
        }
        public static bool Written(string root) {
            return File.Exists(Path.Combine(root, "Autoboot_VerityCert")) &&
                File.Exists(Path.Combine(root, "cert", "com.szlanyou.usercenter", "stair.cer")) &&
                File.Exists(Path.Combine(root, "cert", "com.szlanyou.usercenter", "second.cer"));
        }
        public static string Write(string source, Drive drive) {
            if (!String.Equals(drive.Format, "FAT32", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Флешка " + drive.Root + " в формате " + drive.Format + ". Магнитола читает только FAT32: отформатируйте её (правый клик → «Форматировать» → FAT32) и повторите.");
            File.Copy(Path.Combine(source, "Autoboot_VerityCert"), Path.Combine(drive.Root, "Autoboot_VerityCert"), true);
            string from = Path.Combine(source, "cert");
            foreach (string file in Directory.GetFiles(from, "*", SearchOption.AllDirectories)) {
                string rel = file.Substring(from.Length).TrimStart('\\');
                string to = Path.Combine(drive.Root, "cert", rel);
                Directory.CreateDirectory(Path.GetDirectoryName(to));
                File.Copy(file, to, true);
            }
            if (!Written(drive.Root)) throw new IOException("После записи файлов на флешке нет. Проверьте флешку и повторите.");
            return "Сертификаты записаны на " + drive.Root.TrimEnd('\\') + ". Извлеките флешку и вставьте в магнитолу.";
        }
    }

    internal abstract class Dialog : Form {
        protected readonly Stack Body = new Stack(10) { Dock = DockStyle.Fill };
        protected Dialog(string title, int width) {
            Text = title; Font = Ui.F(10); BackColor = Ui.CardBg; ForeColor = Ui.Ink;
            FormBorderStyle = FormBorderStyle.FixedDialog; StartPosition = FormStartPosition.CenterParent;
            MaximizeBox = false; MinimizeBox = false; ShowInTaskbar = false;
            AutoScaleMode = AutoScaleMode.None;
            Body.Padding = new Padding(Ui.S(22), Ui.S(18), Ui.S(22), Ui.S(18));
            Body.BackColor = Ui.CardBg;
            HandleCreated += (s, e) => Ui.DarkFrame(this);
            Controls.Add(Body);
            ClientSize = new Size(Ui.S(width), Ui.S(200));
            Shown += (s, e) => Fit();
        }
        protected void Fit() {
            int h = Body.GetPreferredSize(new Size(ClientSize.Width, 0)).Height;
            ClientSize = new Size(ClientSize.Width, h);
            Ui.Reflow(Body);
        }
        protected TextBox Input(string text) {
            var box = new TextBox { Text = text, Font = Ui.F(12), BorderStyle = BorderStyle.FixedSingle };
            Ui.DarkInput(box);
            return box;
        }
    }

    internal sealed class DonateDialog : Dialog {
        public const string Wallet = "TQDMEfmBzCA325yNCccGFVCx6QLSLUfU3B";
        public DonateDialog() : base("Поддержать автора", 640) {
            Icon = null; ShowIcon = false;
            Body.Controls.Add(new Txt("Спасибо, что пользуетесь программой", Ui.Semi(13), Ui.Ink));
            Body.Controls.Add(new Txt("Программа бесплатная. Если она помогла настроить магнитолу, можно поддержать разработку донатом на любую сумму.", Ui.F(10), Ui.Muted));
            var wallet = new Field("USDT TRC20 (TRON)");
            wallet.Value = Wallet;
            Body.Controls.Add(wallet);
            Body.Controls.Add(new Txt("Только сеть TRON (TRC20): монеты из другой сети потеряются.", Ui.F(9f), Ui.Faint));
            var ok = new UiButton("ОК", null, Look.Primary) { DialogResult = DialogResult.OK };
            var row = new Flow(8); row.Controls.Add(ok);
            Body.Controls.Add(row);
            AcceptButton = ok; CancelButton = ok;
            Shown += (s, e) => ok.Focus();
        }
    }

    internal sealed class AppsDialog : Dialog {
        readonly List<Tick> ticks = new List<Tick>();
        public List<StockApp> Chosen { get { return ticks.Where(t => t.Checked).Select(t => (StockApp)t.Tag).ToList(); } }
        public AppsDialog(List<StockApp> apps) : base("Китайские приложения", 560) {
            Body.Controls.Add(new Txt("Что отключить", Ui.Semi(13), Ui.Ink));
            Body.Controls.Add(new Txt("Приложения отключаются для пользователя и остаются в прошивке. Жёлтым отмечено то, что лучше оставить.", Ui.F(9.5f), Ui.Muted));
            var list = new Stack(8);
            foreach (var app in apps) {
                var t = new Tick(app.Title, app.Note) { Checked = !app.Caution, Caution = app.Caution, Tag = app };
                ticks.Add(t);
                list.Controls.Add(t);
            }
            Body.Controls.Add(list);
            var ok = new UiButton("Отключить выбранные", Ui.IcDelete, Look.Primary) { DialogResult = DialogResult.OK };
            var cancel = new UiButton("Отмена", null, Look.Secondary) { DialogResult = DialogResult.Cancel };
            var row = new Flow(8); row.Controls.Add(ok); row.Controls.Add(cancel);
            Body.Controls.Add(row);
            AcceptButton = ok; CancelButton = cancel;
            foreach (var t in ticks) t.Changed += () => { ok.Enabled = ticks.Any(x => x.Checked); };
        }
    }

    internal sealed class IpDialog : Dialog {
        readonly TextBox input;
        public string Address { get { return input.Text.Trim(); } }
        public IpDialog(string suggestion) : base("Подключение по IP", 500) {
            Body.Controls.Add(new Txt("IP магнитолы", Ui.Semi(12), Ui.Ink));
            Body.Controls.Add(new Txt("На магнитоле: Настройки → Wi-Fi → ваша сеть → сведения. Вид: 192.168.x.x. Порт 5555 добавится сам.", Ui.F(9.5f), Ui.Muted));
            input = Input(suggestion ?? "192.168.");
            Body.Controls.Add(input);
            var ok = new UiButton("Подключить", Ui.IcPlug, Look.Primary) { DialogResult = DialogResult.OK };
            var cancel = new UiButton("Отмена", null, Look.Secondary) { DialogResult = DialogResult.Cancel };
            var row = new Flow(8); row.Controls.Add(ok); row.Controls.Add(cancel);
            Body.Controls.Add(row);
            AcceptButton = ok; CancelButton = cancel;
            Shown += (s, e) => { input.Focus(); input.SelectionStart = input.Text.Length; };
        }
    }

    internal sealed class PairDialog : Dialog {
        readonly ComboBox endpoint = new ComboBox { Font = Ui.F(11) };
        readonly TextBox code;
        public string Endpoint { get { return endpoint.Text.Trim(); } }
        public string Code { get { return code.Text.Trim(); } }
        public PairDialog(string[] choices) : base("Сопряжение по Wi-Fi", 540) {
            Body.Controls.Add(new Txt("Сопряжение по коду (Android 11+)", Ui.Semi(12), Ui.Ink));
            Body.Controls.Add(new Txt("На магнитоле: «Беспроводная отладка» → «Сопряжение с помощью кода». Сверьте адрес с экраном.", Ui.F(9.5f), Ui.Muted));
            Body.Controls.Add(new Txt("Адрес и порт сопряжения", Ui.F(9), Ui.Muted));
            Ui.DarkInput(endpoint);
            endpoint.Items.AddRange(choices); if (choices.Length == 1) endpoint.SelectedIndex = 0;
            Body.Controls.Add(endpoint);
            Body.Controls.Add(new Txt("Шестизначный код", Ui.F(9), Ui.Muted));
            code = Input(""); code.MaxLength = 6;
            Body.Controls.Add(code);
            var ok = new UiButton("Соединить", Ui.IcLink, Look.Primary) { DialogResult = DialogResult.OK, Enabled = false };
            var cancel = new UiButton("Отмена", null, Look.Secondary) { DialogResult = DialogResult.Cancel };
            EventHandler validate = (s, e) => ok.Enabled = Adb.Endpoint(Endpoint) && System.Text.RegularExpressions.Regex.IsMatch(Code, "^[0-9]{6}$");
            endpoint.TextChanged += validate; code.TextChanged += validate;
            var row = new Flow(8); row.Controls.Add(ok); row.Controls.Add(cancel);
            Body.Controls.Add(row);
            AcceptButton = ok; CancelButton = cancel;
        }
    }
}
