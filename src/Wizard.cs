using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Net;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace Qashqai {
    internal sealed class Bullet : Control {
        readonly string number;
        public Bullet(string number, string text) {
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.ResizeRedraw | ControlStyles.UserPaint, true);
            SetStyle(ControlStyles.Selectable, false);
            this.number = number; Text = text; Font = Ui.F(10);
        }
        static int Dot { get { return Ui.S(22); } }
        static int TextX { get { return Dot + Ui.S(12); } }
        int TextTop { get { return Math.Max(0, (Dot - Ui.LineHeight(Font)) / 2); } }
        public override Size GetPreferredSize(Size proposed) {
            int width = proposed.Width > 1 ? proposed.Width : 500;
            int h = TextTop + Ui.WrapHeight(Text, Font, width - TextX);
            return new Size(width, Math.Max(Dot, h) + Ui.S(2));
        }
        protected override void OnTextChanged(EventArgs e) { base.OnTextChanged(e); Invalidate(); if (Parent != null) Parent.PerformLayout(); }
        protected override void OnPaint(PaintEventArgs e) {
            var g = e.Graphics;
            Color back = Ui.BackOf(this);
            g.Clear(back);
            Ui.Smooth(g);
            var r = new Rectangle(0, 0, Dot, Dot);
            using (var b = new SolidBrush(Ui.Mix(back, Color.White, 0.08f))) g.FillEllipse(b, r.X + 0.5f, r.Y + 0.5f, r.Width - 1.5f, r.Height - 1.5f);
            TextRenderer.DrawText(g, number, Ui.Semi(8.5f), r, Ui.Ink, Ui.Center);
            TextRenderer.DrawText(g, Text, Font, new Rectangle(TextX, TextTop, Width - TextX, Height - TextTop), Ui.Ink, Ui.Wrap);
        }
    }

    internal sealed class Bar : Panel {
        public Action Arrange;
        bool arranging;
        public Bar() { SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.ResizeRedraw, true); BackColor = Ui.Well; }
        protected override void OnLayout(LayoutEventArgs e) {
            base.OnLayout(e);
            if (arranging || Arrange == null) return;
            arranging = true;
            try { Arrange(); } finally { arranging = false; }
        }
        protected override void OnPaint(PaintEventArgs e) {
            base.OnPaint(e);
            using (var p = new Pen(Ui.Border)) e.Graphics.DrawLine(p, 0, 0, Width, 0);
        }
    }

    internal sealed class Wizard : Form, IFit {
        sealed class Snap {
            public Network.HotspotState Hot;
            public List<Network.Lan> Lan = new List<Network.Lan>();
            public List<string> Port53 = new List<string>();
            public int Proxy;
            public string Adb;
            public List<Target> Devices = new List<Target>();
            public List<Usb.Drive> Drives = new List<Usb.Drive>();
            public string AdbError;
        }

        readonly StepNav nav = new StepNav();
        readonly Panel scroller = new Panel { Dock = DockStyle.Fill, AutoScroll = true, BackColor = Ui.Page };
        readonly Stack header = new Stack(4) { Dock = DockStyle.Top, BackColor = Ui.Page };
        readonly Txt stepNo = new Txt("", Ui.F(9.5f), Ui.Faint), title = new Txt("", Ui.Semi(20), Ui.Ink), lead = new Txt("", Ui.F(10.5f), Ui.Muted);
        readonly Bar bar = new Bar { Dock = DockStyle.Bottom };
        readonly Spinner spinner = new Spinner();
        readonly Txt outcome = new Txt("", Ui.F(9.5f), Ui.Muted);
        readonly UiButton back, next, logToggle;
        readonly Panel logPanel = new Panel { Dock = DockStyle.Bottom, BackColor = Color.FromArgb(25, 25, 25), Visible = false };
        readonly RichTextBox log = new RichTextBox { ReadOnly = true, BorderStyle = BorderStyle.None, Dock = DockStyle.Fill, BackColor = Color.FromArgb(25, 25, 25), ForeColor = Color.FromArgb(210, 210, 210), DetectUrls = false, WordWrap = true };
        readonly Timer timer = new Timer { Interval = 4000 };
        readonly List<Control> actions = new List<Control>();
        readonly Stack[] pages = new Stack[8];
        readonly string[] titles = { "Способ подключения", "Сеть", "Сертификаты", "Магазин на ПК", "Магазин на магнитоле", "Подключение ADB", "Настройка магнитолы", "Готово" };
        readonly string[] leads = {
            "Выберите, как соединить компьютер и магнитолу.",
            "Подключите компьютер и магнитолу к одной сети.",
            "Установите сертификаты с флешки. Для каждой магнитолы — однократно.",
            "Магазин запускается сам при открытии шага.",
            "Установите «ADB по воздуху» из магазина магнитолы и включите в нём отладку.",
            "Подключите магнитолу по Wi-Fi, порт 5555. В «ADB по воздуху» должна быть включена отладка.",
            "Начните с xml_check, остальное — в любом порядке.",
            "Магазин работает, пока открыто окно мастера."
        };
        int step;
        bool busy, refreshing, closed, userNavigated, firstRefresh = true, allowClose, autoStarted, pushingDns;
        string dnsPushedSerial, dnsPushedPc;
        Snap snap = new Snap();
        StoreServer server;
        DnsRedirect dns;
        UnitInfo unit;
        string unitSerial;

        readonly Dictionary<string, DateTime> seenClients = new Dictionary<string, DateTime>();
        readonly List<string> feed = new List<string>();
        bool listReceived;
        string downloadName; long downloadSent, downloadTotal;
        readonly HashSet<string> downloadedFiles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        int externalDns;

        Choice chRouter, chHotspot;
        Stack routerBox, hotspotBox, routerDns, hotspotDns;
        StatusRow lanRow, hotRow, hotClientsRow, usbRow, certRow, dnsRow, httpRow, httpsRow, catalogRow, proxyRow, folderRow, vpnRow, unitDnsRow,
            seenRow, listRow, dlRow, toolsRow, devRow, xmlRow, naviRow, amapRow, apkRow, deviceLine, appsRow, swcRow, localeRow;
        Hero heroNet, heroCert, heroStore, heroUnit, heroAdb, heroSetup, heroDone;
        Tile tXml, tNav, tAmap, tApk, tApps, tSwc, tLang;
        UiButton hotSettings, toStore, stopAll, reportBtn;
        Card feedCard;
        List<StockApp> stock;
        UnitLocale locale;
        string scannedSerial;
        bool scanning;
        Field pcIp, ssid, pass, dnsIp;
        Txt feedText, unitText;
        ComboBox drives, devices;
        UiButton hotOn, writeUsb, certDone, startStore, stopStore, findUnit, byIp, pairBtn, xmlBtn, naviBtn, navCheck, amapBtn, amapBack, apkBtn, restoreProxy,
            appsOff, appsBack, appsScan, ruBtn, timeBtn, swcBtn, swcBack;
        Card toolsCard, proxyCard, deviceCard;
        StatusRow[] summary;

        Target Selected { get { return devices == null ? null : devices.SelectedItem as Target; } }

        public Wizard() {
            Text = "Qashqai · установка приложений";
            Font = Ui.F(10); AutoScaleMode = AutoScaleMode.None; BackColor = Ui.Page;
            StartPosition = FormStartPosition.CenterScreen;
            var area = Screen.PrimaryScreen.WorkingArea;
            ClientSize = new Size(Math.Min(Ui.S(1140), area.Width - 40), Math.Min(Ui.S(780), area.Height - 40));
            MinimumSize = new Size(Math.Min(Ui.S(940), area.Width), Math.Min(Ui.S(640), area.Height));
            try {
                Stream icon = Ui.Resource("app.ico");
                if (icon != null) Icon = new Icon(icon);
            } catch (Exception) { }

            back = new UiButton("Назад", Ui.IcBack, Look.Secondary);
            next = new UiButton("Далее", null, Look.Primary);
            logToggle = new UiButton("Журнал", Ui.IcLog, Look.Ghost);
            back.Click += (s, e) => Go(Previous(step));
            next.Click += (s, e) => Go(Following(step));
            logToggle.Click += (s, e) => { logPanel.Visible = !logPanel.Visible; };
            log.Font = Ui.Mono(9.5f);
            logPanel.Height = Ui.S(190);
            logPanel.Padding = new Padding(Ui.S(24), Ui.S(12), Ui.S(8), Ui.S(12));
            logPanel.Controls.Add(log);
            bar.Height = Ui.S(72);
            spinner.Size = new Size(Ui.S(22), Ui.S(22));
            bar.Controls.AddRange(new Control[] { spinner, outcome, logToggle, back, next });
            bar.Resize += (s, e) => LayoutBar();
            bar.Arrange = LayoutBar;
            header.Padding = new Padding(Ui.S(40), Ui.S(32), Ui.S(40), Ui.S(18));
            header.Controls.AddRange(new Control[] { stepNo, title, lead });

            var content = new Panel { Dock = DockStyle.Fill, BackColor = Ui.Page };
            content.Controls.Add(scroller);
            content.Controls.Add(logPanel);
            content.Controls.Add(bar);
            content.Controls.Add(header);
            nav.Dock = DockStyle.Left;
            nav.Width = Ui.S(272);
            nav.MinimumSize = new Size(Ui.S(272), 0);
            nav.MaximumSize = new Size(Ui.S(272), 0);
            foreach (string t in titles) nav.Items.Add(new StepNav.Item { Title = t });
            nav.Picked += i => Go(i);
            Controls.Add(content);
            Controls.Add(nav);

            pages[0] = BuildMode();
            pages[1] = BuildNetwork();
            pages[2] = BuildCerts();
            pages[3] = BuildStore();
            pages[4] = BuildStoreOnUnit();
            pages[5] = BuildAdb();
            pages[6] = BuildSetup();
            pages[7] = BuildDone();
            foreach (var p in pages) {
                p.Visible = false;
                p.BackColor = Ui.Page;
                scroller.Controls.Add(p);
            }
            scroller.Resize += (s, e) => FitPage();
            header.Resize += (s, e) => { header.Height = header.GetPreferredSize(new Size(header.Width, 0)).Height; };

            step = Settings.Mode == Mode.None ? 0 : 1;
            Go(step);
            userNavigated = false;
            timer.Tick += async (s, e) => await RefreshAsync();
            Shown += async (s, e) => {
                LayoutBar();
                AcceptDrops(this);
                Application.AddMessageFilter(new DropFilter(this));
                if (!Hotspot.IsAdmin()) Say(State.Warn, "Нет прав администратора: магазин не запустится. Закройте мастер, запустите EXE заново и подтвердите запрос Windows.");
                timer.Start();
                await RefreshAsync();
            };
            FormClosing += OnClosing;
        }
        public void Refit() { FitPage(); }
        protected override void OnHandleCreated(EventArgs e) {
            base.OnHandleCreated(e);
            Ui.DarkFrame(this);
            Ui.DarkScroll(scroller);
            Ui.DarkScroll(log);
        }

        void LayoutBar() {
            int h = bar.ClientSize.Height, pad = Ui.S(24);
            Size n = next.GetPreferredSize(Size.Empty), b = back.GetPreferredSize(Size.Empty), l = logToggle.GetPreferredSize(Size.Empty);
            n.Width = Math.Max(Math.Max(n.Width, next.WidthFor("Пропустить")), Ui.S(136));
            b.Width = Math.Max(b.Width, Ui.S(112));
            next.SetBounds(bar.Width - pad - n.Width, (h - n.Height) / 2, n.Width, n.Height);
            int x = next.Visible ? next.Left - Ui.S(10) : bar.Width - pad;
            if (back.Visible) { back.SetBounds(x - b.Width, (h - b.Height) / 2, b.Width, b.Height); x = back.Left - Ui.S(10); }
            logToggle.SetBounds(x - l.Width, (h - l.Height) / 2, l.Width, l.Height);
            spinner.Location = new Point(pad, (h - spinner.Height) / 2);
            int ox = spinner.Visible ? pad + spinner.Width + Ui.S(12) : pad;
            outcome.Flags = Ui.Wrap | TextFormatFlags.EndEllipsis;
            int ow = Math.Max(Ui.S(60), logToggle.Left - ox - Ui.S(20));
            int line = Ui.LineHeight(outcome.Font), room = Math.Max(line, (h - Ui.S(12)) / line * line);
            int oh = Math.Min(room, Math.Max(line, Ui.WrapHeight(outcome.Text, outcome.Font, ow)));
            outcome.SetBounds(ox, (h - oh) / 2, ow, oh);
        }
        void FitPage() {
            var page = pages[step];
            for (int pass = 0; pass < 2; pass++) {
                int w = scroller.ClientSize.Width;
                int extra = Math.Max(0, w - Ui.S(1000));
                page.Padding = new Padding(Ui.S(40), Ui.S(4), Ui.S(40) + extra, Ui.S(36));
                int h = page.GetPreferredSize(new Size(w, 0)).Height;
                scroller.AutoScrollMinSize = new Size(0, h);
                page.SetBounds(scroller.AutoScrollPosition.X, scroller.AutoScrollPosition.Y, w, h);
            }
            int hw = header.Width;
            header.Padding = new Padding(Ui.S(40), Ui.S(32), Ui.S(40) + Math.Max(0, hw - Ui.S(1000)), Ui.S(18));
            header.Height = header.GetPreferredSize(new Size(hw, 0)).Height;
            Ui.Reflow(header);
            Ui.Reflow(page);
        }
        string Blocker(int index) {
            Mode mode = Settings.Mode;
            if (index == 0) return null;
            if (index == 6) return UnitReady ? null : "Сначала подключите магнитолу по ADB (шаг 6).";
            if (index == 5 || index == 7) return mode != Mode.None || UnitReady ? null : "Сначала выберите способ подключения.";
            return mode != Mode.None ? null : "Сначала выберите способ подключения.";
        }
        int Following(int index) {
            if (Settings.Mode == Mode.Adb && index < 5) return 5;
            return index + 1;
        }
        int Previous(int index) {
            if (Settings.Mode == Mode.Adb && index == 5) return 0;
            return index - 1;
        }
        void Go(int index) {
            if (index < 0 || index >= pages.Length) return;
            string blocker = Blocker(index);
            if (blocker != null && index != step) { Say(State.Warn, blocker); return; }
            userNavigated = true;
            pages[step].Visible = false;
            step = index;
            nav.Current = step;
            stepNo.Text = "Шаг " + (step + 1) + " из " + pages.Length;
            title.Text = titles[step];
            lead.Text = leads[step];
            scroller.AutoScrollPosition = new Point(0, 0);
            pages[step].Visible = true;
            back.Visible = step > 0;
            next.Visible = step < pages.Length - 1;
            if (step == 6) ScanUnit(false);
            UpdateAll();
            FitPage();
            LayoutBar();
            nav.Invalidate();
            if (step == 3 && !autoStarted && !busy && server == null && dns == null && (Settings.Mode == Mode.Router || Settings.Mode == Mode.Hotspot) && Hotspot.IsAdmin() && IsHandleCreated) {
                autoStarted = true;
                BeginInvoke((Action)(async () => { try { await StartStore(); } catch (Exception e) { Say(State.Bad, e.GetBaseException().Message); } }));
            }
        }

        UiButton Btn(string text, string glyph, Look look, Func<Task> click) {
            var b = new UiButton(text, glyph, look);
            b.Click += async (s, e) => { try { await click(); } catch (Exception ex) { Say(State.Bad, ex.GetBaseException().Message); } };
            actions.Add(b);
            return b;
        }
        UiButton Btn(string text, string glyph, Look look, Action click) {
            var b = new UiButton(text, glyph, look);
            b.Click += (s, e) => { try { click(); } catch (Exception ex) { Say(State.Bad, ex.GetBaseException().Message); } };
            return b;
        }
        static Card Section(string heading, string text) {
            var c = new Card();
            c.Controls.Add(new Txt(heading, Ui.Semi(12), Ui.Ink));
            if (!String.IsNullOrEmpty(text)) c.Controls.Add(new Txt(text, Ui.F(9.5f), Ui.Muted));
            return c;
        }
        static Stack Steps(params string[] lines) {
            var s = new Stack(8);
            for (int i = 0; i < lines.Length; i++) s.Controls.Add(new Bullet((i + 1).ToString(), lines[i]));
            return s;
        }
        static Flow Row(params Control[] controls) { var f = new Flow(8); f.Controls.AddRange(controls); return f; }
        static Stack NewPage() { return new Stack(14); }

        Stack BuildMode() {
            var page = NewPage();
            chRouter = new Choice(Ui.IcRouter, "Через роутер",
                "Компьютер (кабелем или по Wi-Fi) и магнитола подключены к одному роутеру. В первый раз DNS на роутере указывается на компьютер.");
            chHotspot = new Choice(Ui.IcHotspot, "Ноутбук раздаёт Wi-Fi",
                "Роутера нет. Ноутбук включает «Мобильный хот-спот», магнитола подключается к нему. Настраивать DNS не нужно.");
            chRouter.Click += (s, e) => PickMode(Mode.Router);
            chHotspot.Click += (s, e) => PickMode(Mode.Hotspot);
            page.Controls.Add(chRouter);
            page.Controls.Add(chHotspot);
            var skip = Section("ADB уже включён", "«ADB по воздуху» стоит на магнитоле, отладка включена: магазин и сертификаты не нужны.");
            skip.Tint(Ui.InfoSoft, Ui.InfoEdge);
            skip.Controls.Add(Row(Btn("Перейти к подключению ADB", Ui.IcNext, Look.Primary, () => PickMode(Mode.Adb))));
            page.Controls.Add(skip);
            return page;
        }
        void PickMode(Mode mode) {
            Settings.Mode = mode; Settings.Save();
            Journal.Write("Способ подключения: " + mode);
            UpdateAll();
            Go(mode == Mode.Adb ? 5 : 1);
        }

        Stack BuildNetwork() {
            var page = NewPage();
            hotOn = Btn("Включить хот-спот", Ui.IcHotspot, Look.Primary, () => RunOp("Включаю хот-спот", say => Network.StartHotspot()));
            hotSettings = Btn("Параметры", Ui.IcSettings, Look.Secondary, () => Open("ms-settings:network-mobilehotspot"));
            heroNet = new Hero(Ui.IcWifi).Add(hotOn, hotSettings);
            page.Controls.Add(heroNet);
            lanRow = new StatusRow("Сеть компьютера");
            hotRow = new StatusRow("Хот-спот");

            routerBox = new Stack(14);
            var pc = Section("IP компьютера", "Понадобится для DNS на роутере.");
            pcIp = new Field("IP КОМПЬЮТЕРА");
            pc.Controls.Add(pcIp);
            routerBox.Controls.Add(pc);
            var unitCard = Section("Магнитола", null);
            unitCard.Controls.Add(Steps(
                "Подключите магнитолу к Wi-Fi того же роутера: Настройки → Wi-Fi → ваша сеть.",
                "Компьютер можно подключить к роутеру кабелем."));
            routerBox.Controls.Add(unitCard);
            routerBox.Controls.Add(new Fold("Если компьютер не видит магнитолу").Add(Steps(
                "Гостевая сеть не подойдёт: в ней устройства не видят друг друга.",
                "Проверьте, что магнитола и компьютер подключены к одному роутеру.")));
            page.Controls.Add(routerBox);

            hotspotBox = new Stack(14);
            var hot = Section("Сеть ноутбука", "Подключите к ней магнитолу.");
            ssid = new Field("ИМЯ СЕТИ (SSID)");
            pass = new Field("ПАРОЛЬ");
            hot.Controls.Add(ssid); hot.Controls.Add(pass);
            hotspotBox.Controls.Add(hot);
            var hu = Section("Магнитола", null);
            hotClientsRow = new StatusRow("Подключённые устройства");
            hu.Controls.Add(hotClientsRow);
            hu.Controls.Add(Steps("На магнитоле: Настройки → Wi-Fi → сеть ноутбука → пароль из поля выше."));
            hotspotBox.Controls.Add(hu);
            hotspotBox.Controls.Add(new Fold("Если хот-спот не включается").Add(Steps(
                "Хот-спот не включается без подключения к сети: подключите ноутбук к точке доступа телефона.",
                "Включите Wi-Fi и выключите режим «в самолёте».",
                "Имя и пароль сети меняются в «Параметры».")));
            page.Controls.Add(hotspotBox);
            return page;
        }

        Stack BuildCerts() {
            var page = NewPage();
            writeUsb = Btn("Записать на флешку", Ui.IcUsb, Look.Primary, () => WriteUsb());
            certDone = Btn("Сертификаты установлены", Ui.IcCheck, Look.Success, () => {
                Settings.CertsDone = !Settings.CertsDone; Settings.Save(); UpdateAll();
                if (Settings.CertsDone) Go(3);
            });
            heroCert = new Hero(Ui.IcUsb).Add(writeUsb, certDone);
            page.Controls.Add(heroCert);
            var usb = Section("Флешка", "FAT32, до 32 ГБ. В корень запишутся Autoboot_VerityCert и папка cert.");
            usbRow = new StatusRow("Флешка");
            drives = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Font = Ui.F(10.5f), FlatStyle = FlatStyle.Flat };
            Ui.DarkInput(drives);
            usb.Controls.Add(usbRow);
            usb.Controls.Add(drives);
            page.Controls.Add(usb);
            var hu = Section("На магнитоле", null);
            hu.Controls.Add(Steps(
                "Включите магнитолу и вставьте флешку в её USB-разъём.",
                "Подтвердите установку сертификата на экране.",
                "Подождите 10–20 секунд, выньте флешку и нажмите «Сертификаты установлены»."));
            certRow = new StatusRow("Сертификаты");
            page.Controls.Add(hu);
            page.Controls.Add(new Fold("Если магнитола не предложила сертификат").Add(Steps(
                "Отформатируйте флешку в FAT32: NTFS и exFAT магнитола не читает.",
                "Проверьте, что Autoboot_VerityCert и папка cert лежат в корне флешки.",
                "Вставьте флешку в другой USB-разъём или возьмите другую флешку до 32 ГБ."),
                Row(Btn("Открыть папку сертификатов", Ui.IcFolder, Look.Ghost, () => {
                    string f = StoreFiles.UsbFolder(); if (f != null) Open(f); else Say(State.Bad, "Файлы сертификатов не найдены. Подробности в журнале.");
                }))));
            return page;
        }
        async Task WriteUsb() {
            var drive = drives.SelectedItem as Usb.Drive;
            if (drive == null) { Say(State.Bad, "Вставьте флешку и выберите её в списке."); return; }
            string source = StoreFiles.UsbFolder();
            if (source == null) { Say(State.Bad, "Файлы сертификатов не найдены. Подробности в журнале."); return; }
            await RunOp("Записываю сертификаты на " + drive.Root, say => Usb.Write(source, drive));
        }

        Stack BuildStore() {
            var page = NewPage();
            startStore = Btn("Запустить магазин", Ui.IcPlay, Look.Primary, () => StartStore());
            stopStore = Btn("Остановить", Ui.IcStop, Look.Secondary, () => StopStore());
            heroStore = new Hero(Ui.IcStore).Add(startStore, stopStore);
            page.Controls.Add(heroStore);

            proxyCard = new Card().Tint(Ui.WarnSoft, Ui.WarnEdge);
            proxyRow = new StatusRow("DNS-прокси Windows выключен");
            restoreProxy = Btn("Вернуть", Ui.IcRefresh, Look.Secondary, () => RunOp("Возвращаю DNS-прокси Windows", say => Hotspot.EnableDnsProxy()));
            proxyRow.WithAction(restoreProxy);
            proxyCard.Controls.Add(proxyRow);
            page.Controls.Add(proxyCard);

            routerDns = new Stack(14);
            var dnsCard = Section("DNS магнитолы", null);
            unitDnsRow = new StatusRow("DNS магнитолы");
            dnsCard.Controls.Add(unitDnsRow);
            dnsIp = new Field("DNS 1 НА РОУТЕРЕ");
            dnsCard.Controls.Add(dnsIp);
            dnsCard.Controls.Add(Steps(
                "Откройте настройки роутера и войдите паролем администратора.",
                "Найдите DNS в разделе «Интернет» (WAN), «LAN» или «DHCP». DNS 1 = адрес выше, DNS 2 пусто. Сохраните.",
                "Выключите и включите Wi-Fi на магнитоле."));
            dnsCard.Controls.Add(Row(Btn("Открыть настройки роутера", Ui.IcGlobe, Look.Secondary, () => OpenRouter())));
            routerDns.Controls.Add(dnsCard);
            routerDns.Controls.Add(new Fold("Зачем менять DNS на роутере").Add(new Txt(
                "На магнитоле нельзя задать DNS вручную, поэтому в первый раз, пока ADB ещё нет, DNS указывается на роутере. Когда мастер подключится к магнитоле по ADB, он перенаправит её DNS сам, и роутер можно вернуть на автоматический DNS. Пока DNS роутера указывает на компьютер, интернет дома работает только при запущенном мастере.", Ui.F(9.5f), Ui.Muted)));
            page.Controls.Add(routerDns);

            hotspotDns = new Stack(14);
            var hd = Section("DNS настраивать не нужно", "Магнитола получает DNS от хот-спота. Мастер освобождает порт 53 при запуске магазина и возвращает настройки Windows при закрытии.");
            hotspotDns.Controls.Add(hd);
            page.Controls.Add(hotspotDns);

            folderRow = new StatusRow("Файлы магазина");
            dnsRow = new StatusRow("DNS-подмена, порт 53");
            httpRow = new StatusRow("Сервер HTTP, порт 80");
            httpsRow = new StatusRow("Сервер HTTPS, порт 443");
            catalogRow = new StatusRow("Каталог приложений");
            vpnRow = new StatusRow("VPN");
            var details = new Card();
            details.Controls.AddRange(new Control[] { folderRow, dnsRow, httpRow, httpsRow, catalogRow, vpnRow });
            page.Controls.Add(new Fold("Подробности: DNS, HTTP, HTTPS, каталог").Add(details));
            return page;
        }
        void OpenRouter() {
            var lan = snap.Lan.FirstOrDefault(l => l.Gateway != null && !l.Vpn);
            Open("http://" + (lan == null ? "192.168.1.1" : lan.Gateway) + "/");
        }

        Stack BuildStoreOnUnit() {
            var page = NewPage();
            toStore = Btn("К магазину на ПК", Ui.IcBack, Look.Secondary, () => Go(3));
            heroUnit = new Hero(Ui.IcCar).Add(toStore);
            page.Controls.Add(heroUnit);
            var todo = Section("На магнитоле", null);
            todo.Controls.Add(Steps(
                "Выключите и включите Wi-Fi.",
                "Откройте «Все приложения» → «Магазин приложений» (应用商店).",
                "Установите «ADB по воздуху»: «Установить» (安装), дождитесь 100 %.",
                "Откройте «ADB по воздуху» и включите отладку.",
                "Остальные приложения ставьте после xml_check на шаге «Настройка магнитолы»."));
            page.Controls.Add(todo);
            seenRow = new StatusRow("Магнитола обращается к магазину");
            listRow = new StatusRow("Магазин получил список приложений");
            dlRow = new StatusRow("Скачивание приложений");
            feedCard = Section("Обращения магнитолы", null);
            feedText = new Txt("", Ui.Mono(9), Ui.Muted);
            feedCard.Controls.Add(feedText);
            page.Controls.Add(feedCard);
            page.Controls.Add(new Fold("Если витрина пустая или не грузится").Add(Steps(
                "Нет обращений: проверьте сеть (шаг 2) и DNS 1 на роутере (шаг 4).",
                "Обращения есть, витрина пустая: установите сертификаты (шаг 3).",
                "Не помогло: смахните магазин из недавних и откройте заново.")));
            return page;
        }

        Stack BuildAdb() {
            var page = NewPage();
            findUnit = Btn("Найти автоматически", Ui.IcSearch, Look.Primary, () => FindUnit());
            byIp = Btn("Ввести IP…", Ui.IcPlug, Look.Secondary, () => ConnectByIp());
            pairBtn = Btn("Сопряжение по коду", Ui.IcLink, Look.Ghost, () => Pair());
            heroAdb = new Hero(Ui.IcPlug).Add(findUnit, byIp);
            page.Controls.Add(heroAdb);

            toolsCard = Section("Нужен ADB", "Встроенный adb.exe не запустился: обычно его блокирует антивирус. Разрешите adb.exe или скачайте Platform-Tools и укажите ZIP.");
            toolsCard.Tint(Ui.WarnSoft, Ui.WarnEdge);
            toolsRow = new StatusRow("ADB не найден");
            toolsCard.Controls.Add(Row(Btn("Скачать у Google", Ui.IcDownload, Look.Secondary, () => Open(Adb.Download)),
                Btn("Указать скачанный ZIP…", Ui.IcFolder, Look.Primary, () => ImportTools())));
            page.Controls.Add(toolsCard);

            devRow = new StatusRow("Магнитола");
            deviceCard = Section("Магнитола", null);
            devices = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Font = Ui.F(10.5f), FlatStyle = FlatStyle.Flat, Visible = false };
            Ui.DarkInput(devices);
            devices.SelectedIndexChanged += (s, e) => { UpdateAll(); RequestUnitInfo(); };
            unitText = new Txt("", Ui.F(9.5f), Ui.Muted);
            deviceCard.Controls.Add(devices);
            deviceCard.Controls.Add(unitText);
            page.Controls.Add(deviceCard);
            page.Controls.Add(new Fold("Если магнитола не находится").Add(Steps(
                "Проверьте, что магнитола и компьютер в одной сети (шаг 2).",
                "Включите отладку в «ADB по воздуху». После первого подключения ADB постоянный.",
                "Разрешите adb.exe в антивирусе и брандмауэре.",
                "Нажмите «Ввести IP…»: IP магнитолы в Настройки → Wi-Fi → ваша сеть → сведения."), Row(pairBtn)));
            return page;
        }

        Stack BuildSetup() {
            var page = NewPage();
            heroSetup = new Hero(Ui.IcCar).Add(Btn("Сменить", Ui.IcPlug, Look.Secondary, () => Go(5)));
            page.Controls.Add(heroSetup);
            deviceLine = new StatusRow("Магнитола");

            xmlBtn = Btn("Отключить", Ui.IcShield, Look.Primary, () => DeviceOp("Отключаю xml_check", (exe, serial, say) => HeadUnit.FixXmlCheck(exe, serial, say), null));
            naviBtn = Btn("Переназначить", Ui.IcMap, Look.Primary, () => DeviceOp("Ставлю NaviBridge", (exe, serial, say) => HeadUnit.InstallNavi(exe, serial, say),
                "Кнопка NAV будет открывать Яндекс.Навигатор. Карты Amap отключатся, магнитола перезагрузится (1–3 минуты). Продолжить?"));
            navCheck = Btn("Проверить", Ui.IcSearch, Look.Ghost, () => CheckNav());
            amapBtn = Btn("Удалить карты", Ui.IcDelete, Look.Secondary, () => DeviceOp("Удаляю карты Amap", (exe, serial, say) => HeadUnit.DeleteAmapMaps(exe, serial, say),
                "Очистить данные и карты Amap (~11 ГБ)? Штатное приложение отключится для пользователя."));
            amapBack = Btn("Вернуть", Ui.IcRefresh, Look.Ghost, () => DeviceOp("Возвращаю Amap", (exe, serial, say) => HeadUnit.RestoreAmap(exe, serial, say), null));
            apkBtn = Btn("Выбрать APK…", Ui.IcApp, Look.Primary, () => PickApks());
            appsOff = Btn("Выбрать…", Ui.IcDelete, Look.Primary, () => RemoveStock());
            appsBack = Btn("Вернуть все", Ui.IcRefresh, Look.Ghost, () => DeviceOp("Возвращаю штатные приложения", (exe, serial, say) => Cleanup.RestoreAll(exe, serial, say), null));
            appsScan = Btn("Обновить", Ui.IcSearch, Look.Ghost, () => { ScanUnit(true); });
            ruBtn = Btn("Русский язык", Ui.IcFlag, Look.Primary, () => DeviceOp("Включаю русский язык", (exe, serial, say) => Cleanup.SetRussian(exe, serial, say),
                "Системный язык станет русским, магнитола перезагрузится (1–3 минуты). Продолжить?"));
            timeBtn = Btn("Время", Ui.IcSync, Look.Secondary, () => DeviceOp("Ставлю время", (exe, serial, say) => Cleanup.SetTime(exe, serial, say), null));
            swcBtn = Btn("Включить", Ui.IcPlay, Look.Primary, () => DeviceOp("Включаю кнопки рула и MEDIA", (exe, serial, say) => SwcBridge.Install(exe, serial, say),
                "После этого кнопки руля будут переключать треки в Яндекс Музыке, MEDIA — открывать её, долгое нажатие HOME — закрывать сторонние приложения. Продолжить?"));
            swcBack = Btn("Вернуть", Ui.IcRefresh, Look.Ghost, () => DeviceOp("Убираю мост кнопок", (exe, serial, say) => SwcBridge.Uninstall(exe, serial, say), null));

            tXml = new Tile(Ui.IcShield, "xml_check", "Без этого после перезагрузки установленные приложения стираются.", "Важно: сделать первым").Add(xmlBtn);
            tNav = new Tile(Ui.IcMap, "Кнопка NAV", "Кнопка NAV будет открывать Яндекс.Навигатор вместо карт Amap. Требуется перезагрузка магнитолы.", null).Add(naviBtn, navCheck);
            tAmap = new Tile(Ui.IcDelete, "Карты Amap", "Освобождает ~11 ГБ. Нужно, только если кнопку NAV не переназначаете.", null).Add(amapBtn, amapBack);
            tApk = new Tile(Ui.IcApp, "Установка APK", "Установка любых APK, можно сразу несколько. Файлы можно перетащить в окно.", null).Add(apkBtn);
            tApps = new Tile(Ui.IcCancel, "Китайские приложения", "Штатные приложения отключаются, но остаются в прошивке. Их можно вернуть.", null).Add(appsOff, appsBack);
            tSwc = new Tile(Ui.IcPlay, "Руль и кнопка MEDIA", "Кнопки руля переключают треки в Яндекс Музыке. MEDIA открывает её. Долгое нажатие HOME закрывает сторонние приложения.", null).Add(swcBtn, swcBack);
            tLang = new Tile(Ui.IcGlobe, "Язык и время", "Русский язык системы, часовой пояс и время как на компьютере.", null).Add(ruBtn, timeBtn);
            xmlRow = tXml.Status; naviRow = tNav.Status; amapRow = tAmap.Status; apkRow = tApk.Status; appsRow = tApps.Status; swcRow = tSwc.Status; localeRow = tLang.Status;
            var grid = new Stack(4);
            grid.Controls.AddRange(new Control[] { tXml, tNav, tAmap, tApk, tApps, tSwc, tLang });
            page.Controls.Add(grid);
            return page;
        }

        Stack BuildDone() {
            var page = NewPage();
            stopAll = Btn("Остановить магазин", Ui.IcStop, Look.Primary, () => StopStore());
            reportBtn = Btn("Сохранить отчёт", Ui.IcSave, Look.Secondary, () => SaveReport());
            heroDone = new Hero(Ui.IcFlag).Add(stopAll, reportBtn);
            page.Controls.Add(heroDone);
            var sum = Section("Итог", null);
            summary = titles.Take(7).Select(t => new StatusRow(t)).ToArray();
            sum.Controls.AddRange(summary);
            page.Controls.Add(sum);
            var thanks = Section("Поддержать автора", "Донат на любую сумму — на кошелёк ниже.");
            var wallet = new Field("USDT TRC20 (TRON)");
            wallet.Value = DonateDialog.Wallet;
            thanks.Controls.Add(wallet);
            thanks.Controls.Add(new Txt("Только сеть TRON (TRC20). Монеты из другой сети потеряются.", Ui.F(9.5f), Ui.Faint));
            page.Controls.Add(thanks);
            page.Controls.Add(new Fold("Что важно помнить").Add(Steps(
                "Магазин работает, пока открыто окно мастера.",
                "Через роутер: после работы верните DNS роутера на автоматический.",
                "ADB на магнитоле постоянный: после перезагрузки включать заново не нужно.",
                "Оригиналы сохраняются (.orig, .bak). Штатные приложения отключаются, а не удаляются."),
                Row(Btn("Открыть журналы", Ui.IcFolder, Look.Ghost, () => Open(Journal.Folder)))));
            return page;
        }

        async void ScanUnit(bool force) {
            var t = Selected;
            string adb = snap.Adb;
            if (t == null || !t.Ready || adb == null || scanning || closed) return;
            if (!force && scannedSerial == t.Serial) return;
            string serial = t.Serial;
            scanning = true;
            appsRow.Set(State.Busy, "Проверяю приложения на магнитоле…", null);
            localeRow.Set(State.Busy, "Читаю язык и время…", null);
            try {
                List<StockApp> found = null;
                UnitLocale loc = null;
                await Task.Run(() => { found = Cleanup.Scan(adb, serial); loc = Cleanup.Locale(adb, serial); });
                if (closed) return;
                stock = found; locale = loc; scannedSerial = serial;
            } catch (Exception e) {
                appsRow.Set(State.Bad, "Список не получен", e.GetBaseException().Message);
            } finally {
                scanning = false;
                if (!closed) UpdateAll();
            }
        }
        async Task RemoveStock() {
            if (stock == null) { Say(State.Warn, "Список приложений ещё не получен."); return; }
            List<StockApp> chosen;
            using (var d = new AppsDialog(stock.Where(a => a.Installed).ToList())) {
                if (d.ShowDialog(this) != DialogResult.OK) return;
                chosen = d.Chosen;
            }
            if (chosen.Count == 0) return;
            await DeviceOp("Отключаю китайские приложения", (exe, serial, say) => Cleanup.Remove(exe, serial, chosen, say), null);
        }

        async Task RefreshAsync() {
            if (refreshing || closed) return;
            refreshing = true;
            try {
                Mode mode = Settings.Mode;
                bool wantUsb = step == 2;
                var s = await Task.Run(() => Gather(mode, wantUsb));
                if (closed) return;
                snap = s;
                RefreshDevices();
                UpdateAll();
                PushDns();
                if (firstRefresh) {
                    firstRefresh = false;
                    if (Selected != null && Selected.Ready && step <= 1 && !userNavigated) Go(6);
                    RequestUnitInfo();
                }
            } catch (Exception e) { Journal.Write("Обновление: " + e); }
            finally { refreshing = false; }
        }
        static Snap Gather(Mode mode, bool usb) {
            var s = new Snap();
            s.Lan = Network.Addresses();
            if (mode == Mode.Hotspot) s.Hot = Network.HotspotNow();
            try { s.Port53 = Network.Owners(true, false, 53); } catch (Exception) { }
            s.Proxy = Hotspot.DnsProxyEnabled();
            s.Adb = Adb.Locate();
            if (s.Adb != null) {
                try { s.Devices = Adb.ParseDevices(Adb.Run(s.Adb, 10, null, "devices", "-l")); }
                catch (Exception e) { s.AdbError = e.GetBaseException().Message; }
            }
            if (usb) s.Drives = Usb.List();
            return s;
        }
        void RefreshDevices() {
            var previous = Selected;
            var list = snap.Devices;
            bool same = devices.Items.Count == list.Count && devices.Items.Cast<Target>().Zip(list, (a, b) => a.Serial == b.Serial && a.State == b.State && a.Transport == b.Transport).All(x => x);
            if (same) return;
            devices.BeginUpdate();
            devices.Items.Clear();
            devices.Items.AddRange(list.ToArray());
            var keep = list.FirstOrDefault(t => previous != null && t.Serial == previous.Serial) ?? list.FirstOrDefault(t => t.Ready) ?? list.FirstOrDefault();
            if (keep != null) devices.SelectedItem = keep;
            devices.EndUpdate();
            devices.Visible = list.Count > 1;
            RequestUnitInfo();
        }
        async void RequestUnitInfo() {
            var t = Selected;
            string adb = snap.Adb;
            if (t == null || !t.Ready || adb == null) { unit = null; unitSerial = null; UpdateAll(); return; }
            string serial = t.Serial;
            try {
                var info = await Task.Run(() => HeadUnit.Info(adb, serial));
                if (closed) return;
                if (Selected != null && Selected.Serial == serial) { unit = info; unitSerial = serial; UpdateAll(); }
            } catch (Exception e) { Journal.Write("Сведения о магнитоле: " + e.Message); }
        }

        string UnitIp(Target t) {
            if (t.Serial.Contains(":")) return t.Serial.Substring(0, t.Serial.LastIndexOf(':'));
            return unit != null && unitSerial == t.Serial && unit.Ip != "" ? unit.Ip : null;
        }
        async void PushDns() {
            var t = Selected;
            string adb = snap.Adb;
            if (t == null || !t.Ready) { dnsPushedSerial = null; return; }
            if (dns == null || server == null || adb == null || pushingDns || busy || closed || dnsPushedSerial == t.Serial) return;
            string serial = t.Serial, ip = UnitIp(t);
            pushingDns = true;
            try {
                string pc = null;
                string result = await Task.Run(() => {
                    IPAddress a;
                    if (ip != null && IPAddress.TryParse(ip, out a)) pc = Network.LocalAddressFor(a);
                    if (pc == null) pc = Network.PrimaryIPv4();
                    if (HeadUnit.DnsRedirected(adb, serial, pc)) return null;
                    return HeadUnit.RedirectDns(adb, serial, pc, AppendLog);
                });
                dnsPushedSerial = serial; dnsPushedPc = pc;
                if (result != null && !closed) { AppendLog(result); Say(State.Ok, result); }
            } catch (Exception e) {
                AppendLog("DNS магнитолы через ADB: " + e.GetBaseException().Message);
            } finally {
                pushingDns = false;
                if (!closed) UpdateAll();
            }
        }
        void ClearUnitDns() {
            var t = Selected;
            string adb = snap.Adb, serial = dnsPushedSerial;
            dnsPushedSerial = null; dnsPushedPc = null;
            if (adb == null || serial == null) return;
            try { HeadUnit.ClearDns(adb, serial); AppendLog("Правило DNS на магнитоле снято."); } catch (Exception) { }
        }

        string PcAddress() {
            var lan = snap.Lan.FirstOrDefault(l => l.Gateway != null && !l.Hotspot && !l.Vpn) ?? snap.Lan.FirstOrDefault(l => !l.Hotspot && !l.Vpn);
            return lan == null ? null : lan.Address;
        }
        bool StoreRunning { get { return server != null && dns != null; } }
        bool UnitReady { get { return Selected != null && Selected.Ready && snap.Adb != null; } }
        bool UnitSeen { get { return seenClients.Count > 0; } }
        bool AdbEnablerDownloaded { get { return downloadedFiles.Any(f => f.IndexOf("Adb", StringComparison.OrdinalIgnoreCase) >= 0); } }

        void UpdateAll() {
            if (closed || chRouter == null) return;
            Mode mode = Settings.Mode;
            bool router = mode == Mode.Router, hotspot = mode == Mode.Hotspot;
            chRouter.Selected = router; chHotspot.Selected = hotspot;
            chRouter.Invalidate(); chHotspot.Invalidate();

            string pc = PcAddress();
            routerBox.Visible = !hotspot; hotspotBox.Visible = hotspot;
            if (pc != null) {
                var lan = snap.Lan.First(l => l.Address == pc);
                var others = snap.Lan.Where(l => l.Address != pc && !l.Vpn).Select(l => l.Address + " (" + l.Name + ")").ToArray();
                lanRow.Set(State.Ok, "Компьютер в сети: " + pc, lan.Name + (lan.Gateway != null ? " · шлюз " + lan.Gateway : "") +
                    (others.Length > 0 ? ". Другие адреса: " + String.Join(", ", others) : ""));
            } else lanRow.Set(State.Bad, "Компьютер не подключён к сети", "Подключите его к роутеру кабелем или по Wi-Fi.");
            pcIp.Value = pc;
            var hot = snap.Hot;
            if (hotspot) {
                if (hot == null) hotRow.Set(State.Wait, "Проверяю хот-спот…", null);
                else if (hot.On) hotRow.Set(State.Ok, "Хот-спот включён", "Адрес ноутбука в хот-споте: " + (hot.Address ?? "определяется…"));
                else if (!hot.Capable) hotRow.Set(State.Bad, "Хот-спот недоступен", hot.Problem);
                else hotRow.Set(State.Warn, "Хот-спот выключен", "Нажмите «Включить хот-спот».");
                hotOn.Visible = hot == null || !hot.On;
                ssid.Value = hot == null ? null : hot.Ssid;
                pass.Value = hot == null ? null : hot.Passphrase;
                if (hot != null && hot.On)
                    hotClientsRow.Set(hot.Clients > 0 ? State.Ok : State.Wait, hot.Clients > 0 ? "Подключено устройств: " + hot.Clients : "Пока никто не подключён",
                        hot.ClientIps.Count > 0 ? "IP: " + String.Join(", ", hot.ClientIps.ToArray()) : "Подключите магнитолу к сети «" + hot.Ssid + "».");
                else hotClientsRow.Set(State.Wait, "Сначала включите хот-спот", null);
            }

            string usbSource = StoreFiles.UsbFolder();
            if (step == 2) {
                var selected = drives.SelectedItem as Usb.Drive;
                var list = snap.Drives;
                if (drives.Items.Count != list.Count || !drives.Items.Cast<Usb.Drive>().Select(d => d.Root).SequenceEqual(list.Select(d => d.Root))) {
                    drives.Items.Clear(); drives.Items.AddRange(list.ToArray());
                    var keep = list.FirstOrDefault(d => selected != null && d.Root == selected.Root) ?? list.FirstOrDefault();
                    if (keep != null) drives.SelectedItem = keep;
                }
                drives.Visible = list.Count > 1;
                var cur = drives.SelectedItem as Usb.Drive;
                if (usbSource == null) usbRow.Set(State.Bad, "Нет файлов сертификатов", "Встроенные файлы не распаковались. Подробности в журнале.");
                else if (cur == null) usbRow.Set(State.Wait, "Вставьте флешку", "Мастер увидит её сам.");
                else if (!String.Equals(cur.Format, "FAT32", StringComparison.OrdinalIgnoreCase)) usbRow.Set(State.Warn, cur.ToString(), "Нужен FAT32: правый клик по флешке → «Форматировать» → FAT32.");
                else if (Usb.Written(cur.Root)) usbRow.Set(State.Ok, cur.ToString(), "Сертификаты на флешке. Вставьте её в магнитолу.");
                else usbRow.Set(State.Info, cur.ToString(), "Готова к записи.");
            }
            certRow.Set(Settings.CertsDone ? State.Ok : State.Wait, Settings.CertsDone ? "Отмечено: сертификаты установлены" : "Ещё не отмечено",
                Settings.CertsDone ? "Повторять не нужно. Нажмите кнопку ещё раз, чтобы снять отметку." : "Когда магнитола приняла сертификат — нажмите кнопку.");
            certDone.Text = Settings.CertsDone ? "Снять отметку" : "Сертификаты установлены";
            certDone.Kind = Settings.CertsDone ? Look.Ghost : Look.Success;
            certDone.Invalidate();

            string dir = server != null ? server.Directory : StoreFiles.Locate();
            var vpn = snap.Lan.Where(l => l.Vpn).Select(l => l.Name).Distinct().ToArray();
            vpnRow.Visible = vpn.Length > 0;
            if (vpn.Length > 0) vpnRow.Set(State.Warn, "Включён VPN: " + String.Join(", ", vpn),
                "VPN перехватывает DNS-запросы этого компьютера: проверка DNS с ПК не проходит. Магнитоле это обычно не мешает. Магнитола не обращается к магазину — выключите VPN.");
            bool builtIn = dir != null && Embedded.Root != null && dir.StartsWith(Embedded.Root, StringComparison.OrdinalIgnoreCase);
            if (dir == null) folderRow.Set(State.Bad, "Файлы магазина не найдены", "Встроенные файлы не распаковались. Подробности в журнале.");
            else folderRow.Set(State.Ok, builtIn ? "Файлы магазина: встроенные" : "Файлы магазина: папка server рядом с EXE", dir);
            folderRow.Visible = dir == null;
            if (dns != null) dnsRow.Set(State.Ok, "DNS-подмена работает (порт 53)", "Домены магазина → этот компьютер. Остальное → обычный DNS. Запросов магазина: " + dns.Hits + ".");
            else if (snap.Port53.Count > 0) dnsRow.Set(State.Warn, "Порт 53 занят", String.Join("; ", snap.Port53.ToArray()) + ". Мастер освободит его при запуске.");
            else dnsRow.Set(State.Wait, "DNS-подмена не запущена", null);
            if (server != null) {
                httpRow.Set(State.Ok, "Сервер работает (порт 80)", "Запросов от магнитолы: " + server.Requests + ".");
                httpsRow.Set(server.Https ? State.Ok : State.Warn, server.Https ? "HTTPS работает (порт 443)" : "HTTPS не запущен", server.Https ? "Сертификат certs\\server.crt." : server.HttpsProblem);
                var apps = server.Apps();
                catalogRow.Set(apps.All(a => a.Present) && apps.Count > 0 ? State.Ok : State.Warn, "В каталоге: " + apps.Count,
                    String.Join(", ", apps.Select(a => a.Name + (a.Present ? "" : " (нет файла " + a.File + ")")).ToArray()));
            } else {
                httpRow.Set(State.Wait, "Сервер не запущен", null);
                httpsRow.Set(State.Wait, "HTTPS не запущен", null);
                catalogRow.Set(State.Wait, "Каталог", dir == null ? "" : Path.Combine(dir, "catalog.json"));
            }
            startStore.Visible = !StoreRunning; stopStore.Visible = server != null || dns != null;
            proxyCard.Visible = snap.Proxy == 0 && dns == null;
            proxyRow.Set(State.Warn, "DNS-прокси Windows выключен, а магазин не запущен",
                "Если магазин больше не нужен, нажмите «Вернуть». Иначе устройства хот-спота останутся без DNS.");
            routerDns.Visible = !hotspot; hotspotDns.Visible = hotspot;
            dnsIp.Value = pc;
            var selUnit = Selected;
            bool unitOk = selUnit != null && selUnit.Ready && snap.Adb != null;
            if (StoreRunning && unitOk && dnsPushedSerial == selUnit.Serial)
                unitDnsRow.Set(State.Ok, "DNS магнитолы перенаправлен через ADB → " + dnsPushedPc, "Роутер и магнитолу настраивать не нужно. После перезагрузки магнитолы мастер повторит сам.");
            else if (unitOk && StoreRunning)
                unitDnsRow.Set(State.Busy, "Перенаправляю DNS магнитолы через ADB…", null);
            else if (unitOk)
                unitDnsRow.Set(State.Wait, "Магнитола подключена по ADB", "После запуска магазина мастер перенаправит её DNS сам.");
            else
                unitDnsRow.Set(State.Info, "Магнитола с «ADB по воздуху» — DNS перенаправится сам", "Мастер подключится к ней по ADB и поставит правило DNS. Роутер не нужен.");

            if (UnitSeen) {
                var last = seenClients.OrderByDescending(kv => kv.Value).First();
                seenRow.Set(State.Ok, "Магнитола обращается к магазину", "Адрес: " + last.Key + ". DNS-запросов: " + externalDns + ".");
            } else seenRow.Set(StoreRunning ? State.Wait : State.Warn, "Магнитола ещё не обращалась", StoreRunning ? "Перезапустите Wi-Fi на магнитоле и откройте магазин." : "Сначала запустите магазин (шаг 4).");
            listRow.Set(listReceived ? State.Ok : State.Wait, "Магазин получил список приложений", listReceived ? "Витрина должна показать RuStore и «ADB по воздуху»." : "Откройте магазин на магнитоле.");
            if (downloadName != null) {
                int pct = downloadTotal > 0 ? (int)(downloadSent * 100 / downloadTotal) : 0;
                dlRow.Set(pct >= 100 ? State.Ok : State.Busy, downloadName + ": " + pct + " %", (downloadSent / 1048576.0).ToString("0.0") + " из " + (downloadTotal / 1048576.0).ToString("0.0") + " МБ");
            } else dlRow.Set(State.Wait, "Скачиваний пока нет", null);
            lock (feed) feedText.Text = String.Join(Environment.NewLine, feed.ToArray());

            toolsCard.Visible = snap.Adb == null;
            toolsRow.Set(State.Bad, "ADB не найден", "Скачайте «SDK Platform-Tools for Windows» и укажите ZIP.");
            var sel = Selected;
            if (snap.Adb == null) devRow.Set(State.Wait, "Сначала нужен ADB", null);
            else if (snap.AdbError != null) devRow.Set(State.Bad, "ADB не отвечает", snap.AdbError);
            else if (sel == null) devRow.Set(State.Wait, "Магнитола не подключена", "Нажмите «Найти автоматически» или «Ввести IP…».");
            else if (sel.Ready) devRow.Set(State.Ok, "Подключено: " + (sel.Model ?? "Android"), sel.Serial);
            else if (sel.State == "unauthorized") devRow.Set(State.Warn, "Подтвердите отладку на экране магнитолы", sel.Serial);
            else devRow.Set(State.Warn, sel.ToString(), "Нет связи. Подключитесь заново.");
            foreach (var b in new[] { findUnit, byIp, pairBtn }) b.Enabled = !busy && snap.Adb != null;
            unitText.Text = UnitReady && unit != null && unitSerial == sel.Serial ?
                "Модель " + unit.Model + " · Android " + unit.Android + " · IP " + (unit.Ip == "" ? "?" : unit.Ip) + " · " + (unit.Root ? "root есть" : "без root") + " · свободно " + unit.Free : "";

            bool ready = UnitReady;
            bool info = ready && unit != null && unitSerial == sel.Serial;
            deviceLine.Set(ready ? State.Ok : State.Warn, ready ? "Магнитола: " + (sel.Model ?? "Android") + " · " + sel.Serial : "Магнитола не подключена", ready ? null : "Подключитесь на шаге «Подключение ADB».");
            xmlRow.Set(!info ? State.Wait : unit.XmlFixed ? State.Ok : State.Warn, !info ? "Нет данных" : unit.XmlFixed ? "Отключён" : "Не отключён", info && !unit.XmlFixed ? "Сделайте это до установки RuStore." : null);
            bool bridgeOff = info && unit.Bridge && !unit.NaviEnabled;
            naviRow.Set(!info ? State.Wait : bridgeOff ? State.Warn : unit.Bridge ? State.Ok : State.Wait,
                !info ? "Нет данных" : bridgeOff ? "NaviBridge отключён" : unit.Bridge ? "NAV открывает Яндекс.Навигатор" : "Штатные карты Amap",
                info ? (bridgeOff ? "Кнопка NAV не работает. Нажмите «Переназначить»: мост включится без перезагрузки. " : unit.Bridge ? "NaviBridge " + unit.NaviVersion + ". " : "") + (unit.Yandex ? "Яндекс.Навигатор установлен." : "Яндекс.Навигатор не установлен. Установите его через «Выбрать APK…».") : null);
            amapRow.Set(!info ? State.Wait : unit.AmapPresent ? State.Info : State.Ok, !info ? "Нет данных" : "Свободно: " + unit.Free, info ? (unit.AmapPresent ? "Карты Amap на месте." : "Amap отключён или заменён.") : null);
            if (apkRow.Current == State.Wait || !ready) apkRow.Set(ready ? State.Info : State.Wait, ready ? "Готово к установке" : "Нет подключения", ready ? "Выберите файлы или перетащите их в окно." : null);
            xmlBtn.Visible = !(info && unit.XmlFixed);
            bool swcOn = info && unit.SwcBridge && unit.SwcRunning;
            swcRow.Set(!info ? State.Wait : swcOn ? State.Ok : unit.SwcBridge ? State.Warn : State.Wait,
                !info ? "Нет данных" : swcOn ? "Включено" : unit.SwcBridge ? "Установлено, но не запущено" : "Кнопки руля не переключают треки",
                !info ? null : swcOn ? (unit.YandexMusic ? "Проверьте кнопки на руле." : "Яндекс Музыка не установлена — поставьте её через «Выбрать APK…».")
                : unit.SwcBridge ? "Нажмите «Включить» ещё раз." : "Нажмите «Включить».");
            swcBtn.Visible = !swcOn;

            foreach (var c in actions) {
                bool deviceAction = c == xmlBtn || c == naviBtn || c == navCheck || c == amapBtn || c == amapBack || c == apkBtn || c == appsOff || c == appsBack || c == appsScan || c == ruBtn || c == timeBtn || c == swcBtn || c == swcBack;
                c.Enabled = !busy && (!deviceAction || ready);
            }
            foreach (var b in new[] { findUnit, byIp, pairBtn }) b.Enabled = !busy && snap.Adb != null;
            bool scanned = info && stock != null && scannedSerial == sel.Serial;
            if (!ready) { appsRow.Set(State.Wait, "Нет подключения", null); localeRow.Set(State.Wait, "Нет подключения", null); }
            else if (scanning) { }
            else if (!scanned) { appsRow.Set(State.Wait, "Список ещё не получен", "Нажмите «Обновить список»."); localeRow.Set(State.Wait, "Нет данных", null); }
            else {
                int on = stock.Count(a => a.Installed), off = stock.Count(a => a.Removed);
                if (on == 0) appsRow.Set(State.Ok, off > 0 ? "Китайские приложения отключены: " + off : "Китайских приложений нет", off > 0 ? "Вернуть: «Вернуть все»." : null);
                else appsRow.Set(State.Warn, "Найдено: " + on + (off > 0 ? " · отключено: " + off : ""), String.Join(", ", stock.Where(a => a.Installed).Select(a => a.Title).Take(6).ToArray()) + (on > 6 ? "…" : ""));
                if (locale != null) {
                    bool ru = locale.Russian;
                    string zone = Cleanup.IanaZone();
                    bool timeOk = locale.AutoTime && String.Equals(locale.TimeZone, zone, StringComparison.OrdinalIgnoreCase);
                    localeRow.Set(ru && timeOk ? State.Ok : State.Info, (ru ? "Русский язык" : "Язык: " + (locale.Locale == "" ? "?" : locale.Locale)) + " · " + (locale.Time == "" ? "время ?" : locale.Time),
                        "Часовой пояс: " + (locale.TimeZone == "" ? "?" : locale.TimeZone) + (timeOk ? ", автосинхронизация включена." : ". На компьютере: " + zone + "."));
                }
            }
            appsOff.Enabled = appsOff.Enabled && scanned && stock.Any(a => a.Installed);
            appsBack.Enabled = appsBack.Enabled && scanned && stock.Any(a => a.Removed);
            ruBtn.Visible = !(scanned && locale != null && locale.Russian);

            var marks = new State[8];
            var notes = new string[8];
            bool direct = mode == Mode.Adb;
            marks[0] = mode != Mode.None ? State.Ok : State.None; notes[0] = router ? "через роутер" : hotspot ? "хот-спот ноутбука" : direct ? "ADB уже включён" : "не выбран";
            if (hotspot) { marks[1] = hot != null && hot.On ? (hot.Clients > 0 ? State.Ok : State.Info) : State.Warn; notes[1] = hot == null ? "проверяю…" : hot.On ? "хот-спот вкл · устройств " + hot.Clients : "хот-спот выключен"; }
            else { marks[1] = pc != null ? State.Ok : State.Bad; notes[1] = pc != null ? "IP ПК " + pc : "нет сети"; }
            if (marks[1] == State.Info || mode == Mode.None) marks[1] = State.None;
            marks[2] = Settings.CertsDone ? State.Ok : State.None; notes[2] = Settings.CertsDone ? "установлены" : "флешка";
            marks[3] = StoreRunning ? State.Ok : snap.Proxy == 0 && dns == null ? State.Warn : State.None; notes[3] = StoreRunning ? "работает" : "остановлен";
            marks[4] = AdbEnablerDownloaded || ready ? State.Ok : State.None; notes[4] = AdbEnablerDownloaded ? "ADB по воздуху скачан" : listReceived ? "витрина загружена" : UnitSeen ? "магнитола на связи" : "ждём магнитолу";
            marks[5] = ready ? State.Ok : State.None; notes[5] = ready ? (sel.Model ?? "подключено") : "не подключено";
            marks[6] = info && unit.XmlFixed ? State.Ok : State.None; notes[6] = info ? (unit.XmlFixed ? "защита включена" : "нужен фикс xml_check") + (swcOn ? ", руль и MEDIA → Яндекс Музыка" : "") : "—";
            marks[7] = State.None; notes[7] = "";
            if (direct) for (int i = 1; i <= 4; i++) { if (marks[i] != State.Ok) { marks[i] = State.None; notes[i] = "не нужно"; } }
            for (int i = 0; i < 8; i++) { nav.Items[i].Mark = marks[i]; nav.Items[i].Note = notes[i]; nav.Items[i].Locked = Blocker(i) != null; }
            Heroes(marks, notes);
            for (int i = 0; i < 7; i++) summary[i].Set(marks[i] == State.Ok ? State.Ok : marks[i] == State.Warn || marks[i] == State.Bad ? State.Warn : State.Wait, titles[i], notes[i]);
            nav.Footer = StoreRunning ? "Магазин работает" : "Магазин остановлен";
            nav.FooterNote = StoreRunning ? "не закрывайте мастер, пока ставите из магазина" : (ready ? "магнитола подключена по ADB" : "запускается на шаге 4");
            nav.FooterState = StoreRunning ? State.Ok : State.None;
            nav.Invalidate();

            bool done = marks[step] == State.Ok;
            bool open = step < pages.Length - 1 && Blocker(Following(step)) == null;
            bool optional = step == 2 || step == 3 || step == 4 || step == 6;
            next.Enabled = open && !busy;
            next.Text = !open || done || step == 0 || step == 1 || !optional ? "Далее" : "Пропустить";
            next.Glyph = Ui.IcNext;
            next.Kind = open && (done || step == 0 || step == 1 || step == 5) ? Look.Primary : Look.Secondary;
            back.Enabled = !busy;
            next.Invalidate();
            LayoutBar();
            if (pages[step] != null && pages[step].Visible) FitPage();
        }

        void Heroes(State[] marks, string[] notes) {
            Mode mode = Settings.Mode;
            bool hotspot = mode == Mode.Hotspot;
            string pc = PcAddress();
            var hot = snap.Hot;
            if (hotspot) {
                if (hot == null) heroNet.Set(State.Busy, "Проверяю хот-спот…", null);
                else if (hot.On) heroNet.Set(hot.Clients > 0 ? State.Ok : State.Info, "Хот-спот включён", hot.Clients > 0 ? "Подключено устройств: " + hot.Clients + "." : "Подключите магнитолу к сети «" + hot.Ssid + "».",
                    new Chip(State.Ok, "Адрес " + (hot.Address ?? "…")), new Chip(hot.Clients > 0 ? State.Ok : State.Wait, "Устройств: " + hot.Clients));
                else if (!hot.Capable) heroNet.Set(State.Bad, "Хот-спот недоступен", hot.Problem);
                else heroNet.Set(State.Warn, "Хот-спот выключен", "Нажмите «Включить хот-спот».");
                hotOn.Visible = hot == null || !hot.On; hotSettings.Visible = true;
            } else {
                hotOn.Visible = false; hotSettings.Visible = false;
                var lan = pc == null ? null : snap.Lan.FirstOrDefault(l => l.Address == pc);
                if (lan != null) heroNet.Set(State.Ok, "Компьютер в сети", "Подключите магнитолу к Wi-Fi того же роутера.",
                    new Chip(State.Ok, "IP " + pc), new Chip(State.Ok, lan.Name), new Chip(lan.Gateway != null ? State.Ok : State.Warn, lan.Gateway != null ? "Роутер " + lan.Gateway : "Нет шлюза"));
                else heroNet.Set(State.Bad, "Компьютер не подключён к сети", "Подключите его к роутеру кабелем или по Wi-Fi.");
            }

            var drive = drives.SelectedItem as Usb.Drive;
            writeUsb.Visible = !Settings.CertsDone;
            if (Settings.CertsDone) heroCert.Set(State.Ok, "Сертификаты установлены", "Повторять не нужно. Нажмите «Снять отметку», если ставите на другую магнитолу.");
            else if (drive == null) heroCert.Set(State.Wait, "Вставьте флешку в компьютер", "FAT32, до 32 ГБ. Мастер увидит её сам.");
            else if (!String.Equals(drive.Format, "FAT32", StringComparison.OrdinalIgnoreCase)) heroCert.Set(State.Warn, "Флешка не в FAT32", drive + ". Отформатируйте её в FAT32.");
            else if (Usb.Written(drive.Root)) heroCert.Set(State.Info, "Сертификаты на флешке", "Вставьте флешку в магнитолу, подтвердите установку и нажмите «Сертификаты установлены».");
            else heroCert.Set(State.Info, "Флешка готова: " + drive.Root, "Нажмите «Записать на флешку».");

            var vpn = snap.Lan.Where(l => l.Vpn).Select(l => l.Name).Distinct().ToArray();
            var storeChips = new List<Chip>();
            if (StoreRunning) {
                storeChips.Add(new Chip(State.Ok, "DNS · запросов " + dns.Hits));
                storeChips.Add(new Chip(State.Ok, "HTTP · " + server.Requests));
                storeChips.Add(new Chip(server.Https ? State.Ok : State.Warn, server.Https ? "HTTPS" : "HTTPS не запущен"));
                var apps = server.Apps();
                storeChips.Add(new Chip(apps.All(a => a.Present) && apps.Count > 0 ? State.Ok : State.Warn, "Каталог: " + apps.Count));
            } else if (snap.Port53.Count > 0) storeChips.Add(new Chip(State.Warn, "Порт 53 занят"));
            if (vpn.Length > 0) storeChips.Add(new Chip(State.Warn, "VPN: " + String.Join(", ", vpn)));
            if (StoreRunning) heroStore.Set(State.Ok, "Магазин работает", "Не закрывайте мастер, пока ставите приложения из магазина магнитолы.", storeChips.ToArray());
            else if (busy && server == null) heroStore.Set(State.Busy, "Магазин запускается…", null, storeChips.ToArray());
            else if (!Hotspot.IsAdmin()) heroStore.Set(State.Bad, "Нет прав администратора", "Закройте мастер, запустите EXE заново и подтвердите запрос Windows.", storeChips.ToArray());
            else heroStore.Set(State.Wait, "Магазин остановлен", "Нажмите «Запустить магазин».", storeChips.ToArray());

            int pct = downloadName != null && downloadTotal > 0 ? (int)(downloadSent * 100 / downloadTotal) : -1;
            var unitChips = new[] {
                new Chip(UnitSeen ? State.Ok : State.Wait, UnitSeen ? "Обращений: " + (externalDns + (server == null ? 0 : server.Requests)) : "Обращений нет"),
                new Chip(listReceived ? State.Ok : State.Wait, listReceived ? "Витрина загружена" : "Витрина"),
                new Chip(pct >= 100 ? State.Ok : pct >= 0 ? State.Busy : State.Wait, pct >= 0 ? downloadName + " · " + pct + " %" : "Скачиваний нет") };
            toStore.Visible = !StoreRunning;
            if (AdbEnablerDownloaded) heroUnit.Set(State.Ok, "«ADB по воздуху» скачан", "Откройте его на магнитоле, включите отладку и переходите к подключению ADB.", unitChips);
            else if (pct >= 0 && pct < 100) heroUnit.Set(State.Busy, "Магнитола скачивает " + downloadName, pct + " %", unitChips);
            else if (listReceived) heroUnit.Set(State.Info, "Витрина загружена", "Установите «ADB по воздуху» из магазина магнитолы.", unitChips);
            else if (UnitSeen) heroUnit.Set(State.Info, "Магнитола на связи", "Откройте «Магазин приложений» на магнитоле.", unitChips);
            else if (StoreRunning) heroUnit.Set(State.Wait, "Ждём магнитолу", "Перезапустите Wi-Fi на магнитоле и откройте «Магазин приложений».", unitChips);
            else heroUnit.Set(State.Warn, "Магазин на ПК не запущен", "Запустите его на шаге «Магазин на ПК».", unitChips);
            feedCard.Visible = feed.Count > 0;

            var sel = Selected;
            bool ready = UnitReady;
            bool info = ready && unit != null && unitSerial == sel.Serial;
            var adbChips = new List<Chip>();
            if (info) {
                adbChips.Add(new Chip(State.Ok, "Android " + unit.Android));
                if (unit.Ip != "") adbChips.Add(new Chip(State.Ok, "IP " + unit.Ip));
                adbChips.Add(new Chip(unit.Root ? State.Ok : State.Warn, unit.Root ? "root" : "без root"));
                adbChips.Add(new Chip(State.Ok, "Свободно " + unit.Free));
            }
            if (snap.Adb == null) heroAdb.Set(State.Bad, "ADB не найден", "Встроенный adb.exe не запустился. Разрешите его в антивирусе.");
            else if (snap.AdbError != null) heroAdb.Set(State.Bad, "ADB не отвечает", snap.AdbError);
            else if (ready) heroAdb.Set(State.Ok, "Подключено: " + (sel.Model ?? "магнитола"), sel.Serial, adbChips.ToArray());
            else if (sel != null && sel.State == "unauthorized") heroAdb.Set(State.Warn, "Подтвердите отладку на экране магнитолы", sel.Serial);
            else if (busy) heroAdb.Set(State.Busy, "Ищу магнитолу…", "Это занимает до минуты.");
            else heroAdb.Set(State.Wait, "Магнитола не подключена", "Нажмите «Найти автоматически». В «ADB по воздуху» должна быть включена отладка.");
            deviceCard.Visible = devices.Visible;
            if (ready) heroSetup.Set(State.Ok, (sel.Model ?? "Магнитола") + " подключена", sel.Serial, adbChips.ToArray());
            else heroSetup.Set(State.Warn, "Магнитола не подключена", "Подключитесь на шаге «Подключение ADB».");
            foreach (var t in new[] { tXml, tNav, tAmap, tApk, tApps, tLang }) t.Invalidate();

            int doneCount = marks.Take(7).Count(m => m == State.Ok);
            stopAll.Visible = StoreRunning;
            if (marks[6] == State.Ok) heroDone.Set(State.Ok, "Магнитола настроена", StoreRunning ? "Остановите магазин, если он больше не нужен." : "Можно закрывать мастер.");
            else heroDone.Set(State.Info, "Выполнено шагов: " + doneCount + " из 7", "Незавершённые шаги отмечены в итоге ниже.");
        }

        void Say(State state, string text) {
            if (closed) return;
            outcome.ForeColor = state == State.Bad ? Ui.Bad : state == State.Ok ? Ui.Good : state == State.Warn ? Ui.Warn : Ui.Muted;
            outcome.Text = text;
            if (state == State.Bad || state == State.Warn) AppendLog((state == State.Bad ? "ОШИБКА: " : "ВНИМАНИЕ: ") + text);
        }
        void AppendLog(string line) {
            Journal.Write(line);
            if (closed) return;
            Action add = () => {
                if (closed) return;
                log.AppendText(DateTime.Now.ToString("HH:mm:ss") + "  " + line + Environment.NewLine);
                log.SelectionStart = log.TextLength; log.ScrollToCaret();
            };
            try { if (InvokeRequired) BeginInvoke(add); else add(); } catch (Exception) { }
        }
        async Task RunOp(string what, Func<Action<string>, string> work) {
            if (busy || closed) return;
            busy = true; spinner.Active = true; LayoutBar();
            Say(State.Info, what + "…");
            AppendLog("== " + what);
            UpdateAll();
            try {
                string result = await Task.Run(() => work(AppendLog));
                if (!closed) { Say(State.Ok, result); AppendLog(result); }
            } catch (Exception e) {
                if (!closed) { Say(State.Bad, e.GetBaseException().Message); logPanel.Visible = true; }
            } finally {
                busy = false;
                if (!closed) { spinner.Active = false; LayoutBar(); UpdateAll(); }
            }
            if (!closed) { await RefreshAsync(); RequestUnitInfo(); if (step == 6) ScanUnit(true); }
        }
        async Task CheckNav() {
            var t = Selected;
            if (t == null || !t.Ready || snap.Adb == null) { Say(State.Bad, "Сначала подключите магнитолу (шаг 6)."); return; }
            if (busy || closed) return;
            logPanel.Visible = true;
            AppendLog("== Проверка кнопки NAV");
            busy = true; UpdateAll();
            try {
                using (var d = new NavProbeDialog(snap.Adb, t.Serial, AppendLog)) {
                    d.ShowDialog(this);
                    if (d.Verdict != null) { if (d.AllOk) AppendLog(d.Verdict); Say(d.AllOk ? State.Ok : State.Warn, d.Verdict); }
                    else AppendLog("Проверка отменена.");
                }
            } finally {
                busy = false;
                if (!closed) UpdateAll();
            }
            if (!closed) { await RefreshAsync(); RequestUnitInfo(); }
        }
        async Task DeviceOp(string what, Func<string, string, Action<string>, string> work, string confirm) {
            var t = Selected;
            if (t == null || !t.Ready || snap.Adb == null) { Say(State.Bad, "Сначала подключите магнитолу (шаг 6)."); return; }
            if (confirm != null && MessageBox.Show(this, confirm, what, MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            string exe = snap.Adb, serial = t.Serial;
            logPanel.Visible = true;
            await RunOp(what, say => work(exe, serial, say));
        }

        async Task StartStore() {
            if (!Hotspot.IsAdmin()) { Say(State.Bad, "Нет прав администратора. Закройте мастер, запустите EXE заново и подтвердите запрос Windows."); return; }
            string dir = StoreFiles.Locate();
            if (dir == null) { Say(State.Bad, "Файлы магазина не найдены. Подробности в журнале."); return; }
            Mode mode = Settings.Mode;
            logPanel.Visible = true;
            await RunOp("Запускаю магазин", say => {
                DnsRedirect newDns = null;
                StoreServer newServer = null;
                try {
                    say("Папка магазина: " + dir);
                    Hotspot.FreePort53(say, mode == Mode.Hotspot);
                    newDns = new DnsRedirect(53);
                    newDns.Log += AppendLog;
                    newDns.Redirected += (ip, name) => OnSeen(ip, null);
                    newDns.Start();
                    say("DNS-подмена запущена на порту 53.");
                    if (mode == Mode.Hotspot) {
                        try { say(Network.StartHotspot()); } catch (Exception e) { say("Хот-спот: " + e.GetBaseException().Message + " Включите его на шаге 2."); }
                    }
                    foreach (string row in SafeOwners(80).Concat(SafeOwners(443)).Where(r => r.IndexOf("python", StringComparison.OrdinalIgnoreCase) >= 0).Distinct().ToList()) {
                        say("Порт занят старым сервером на Python, закрываю: " + row);
                        KillPid(row);
                    }
                    newServer = new StoreServer(dir);
                    newServer.Log += AppendLog;
                    newServer.Seen += (ip, text) => OnSeen(ip, text);
                    newServer.Progress += OnProgress;
                    newServer.Start();
                    say("Сервер магазина запущен: HTTP 80" + (newServer.Https ? ", HTTPS 443." : ". HTTPS не запущен: " + newServer.HttpsProblem));
                    say("Открываю порты 53, 80, 443 в брандмауэре…");
                    try { Hotspot.Firewall(); } catch (Exception e) { say("Брандмауэр: " + e.GetBaseException().Message); }
                    try { newServer.Warm(); } catch (Exception e) { say("Контрольные суммы APK: " + e.Message); }
                    var apps = newServer.Apps();
                    say("Каталог: " + String.Join(", ", apps.Select(a => a.Name + (a.Present ? "" : " (нет файла)")).ToArray()));
                    try {
                        string local = Network.PrimaryIPv4() ?? "127.0.0.1";
                        say("Проверка DNS: nvitapp.venucia.com → " + newDns.Ask("nvitapp.venucia.com", local));
                    } catch (Exception) {
                        var vpnNames = Network.Addresses().Where(l => l.Vpn).Select(l => l.Name).Distinct().ToArray();
                        say("Проверка DNS с этого ПК не прошла: " + (vpnNames.Length > 0 ? "запросы перехватывает VPN (" + String.Join(", ", vpnNames) + ")." : "запросы перехватывает антивирус или VPN.") + " Магнитоле это обычно не мешает. Магнитола не обращается к магазину — выключите VPN.");
                    }
                    dns = newDns; server = newServer;
                    string pc = Network.PrimaryIPv4();
                    return mode == Mode.Hotspot ? "Магазин работает. На магнитоле перезапустите Wi-Fi и откройте магазин." :
                        "Магазин работает. Магнитола с ADB получит DNS сама. Без ADB — DNS 1 = " + pc + " на роутере.";
                } catch (Exception) {
                    if (newServer != null) newServer.Dispose();
                    if (newDns != null) newDns.Dispose();
                    throw;
                }
            });
        }
        static List<string> SafeOwners(int port) { try { return Network.Owners(false, false, port); } catch (Exception) { return new List<string>(); } }
        static void KillPid(string row) {
            int at = row.IndexOf("PID ", StringComparison.Ordinal);
            int pid;
            if (at >= 0 && Int32.TryParse(new string(row.Substring(at + 4).TakeWhile(Char.IsDigit).ToArray()), out pid)) {
                try { using (var p = Process.GetProcessById(pid)) { p.Kill(); p.WaitForExit(5000); } } catch (Exception) { }
            }
        }
        async Task StopStore() {
            if (busy) { Say(State.Warn, "Дождитесь окончания текущей операции."); return; }
            if (server == null && dns == null && !Hotspot.ProxyDisabledByUs) { Say(State.Info, "Магазин не запущен."); return; }
            var oldServer = server; var oldDns = dns;
            server = null; dns = null;
            Mode mode = Settings.Mode;
            await Task.Run(() => ClearUnitDns());
            await RunOp("Останавливаю магазин", say => {
                if (oldServer != null) oldServer.Dispose();
                if (oldDns != null) oldDns.Dispose();
                if (Hotspot.ProxyDisabledByUs) {
                    say("Возвращаю DNS-прокси Windows…");
                    say(Hotspot.EnableDnsProxy());
                    if (mode == Mode.Hotspot) { try { say(Network.StartHotspot()); } catch (Exception e) { say("Хот-спот: " + e.GetBaseException().Message); } }
                }
                return "Магазин остановлен, настройки Windows возвращены.";
            });
        }
        void OnSeen(IPAddress ip, string text) {
            if (ip == null || IPAddress.IsLoopback(ip)) return;
            string key = ip.ToString();
            if (Network.Addresses().Any(l => l.Address == key)) return;
            Action a = () => {
                seenClients[key] = DateTime.Now;
                if (text == null) externalDns++;
                if (text != null) {
                    if (text.Contains("список")) listReceived = true;
                    lock (feed) {
                        feed.Add(DateTime.Now.ToString("HH:mm:ss") + "  " + key + "  " + text);
                        while (feed.Count > 7) feed.RemoveAt(0);
                    }
                }
                if (step == 4 || step == 3) UpdateAll();
            };
            try { BeginInvoke(a); } catch (Exception) { }
        }
        void OnProgress(IPAddress ip, string file, long sent, long total) {
            Action a = () => {
                downloadName = file; downloadSent = sent; downloadTotal = total;
                if (sent >= total) {
                    downloadedFiles.Add(file);
                    AppendLog("Магнитола скачала " + file + ".");
                }
                if (step == 4) UpdateAll(); else nav.Invalidate();
            };
            try { BeginInvoke(a); } catch (Exception) { }
        }

        async Task FindUnit() {
            string adb = snap.Adb;
            if (adb == null) return;
            var preferred = new List<string>();
            preferred.AddRange(seenClients.OrderByDescending(kv => kv.Value).Select(kv => kv.Key));
            if (snap.Hot != null) preferred.AddRange(snap.Hot.ClientIps);
            string last = HeadUnit.LastIp();
            if (last != null) preferred.Add(last);
            var own = snap.Lan.Where(l => !l.Vpn).Select(l => l.Address).ToList();
            logPanel.Visible = true;
            await RunOp("Ищу магнитолу", say => HeadUnit.Discover(adb, preferred, own, say));
        }
        async Task ConnectByIp() {
            if (snap.Adb == null) return;
            string suggestion = seenClients.OrderByDescending(kv => kv.Value).Select(kv => kv.Key).FirstOrDefault() ?? HeadUnit.LastIp();
            if (suggestion == null) {
                var pc = PcAddress();
                suggestion = pc == null ? "192.168." : pc.Substring(0, pc.LastIndexOf('.') + 1);
            }
            using (var d = new IpDialog(suggestion)) {
                if (d.ShowDialog(this) != DialogResult.OK || d.Address == "") return;
                string exe = snap.Adb, ip = d.Address;
                await RunOp("Подключаюсь к " + ip, say => HeadUnit.Connect(exe, ip, say));
            }
        }
        async Task Pair() {
            string adb = snap.Adb;
            if (adb == null || busy) return;
            string[] endpoints = new string[0];
            try { endpoints = await Task.Run(() => Adb.PairServices(Adb.Run(adb, 8, null, "mdns", "services"))); } catch (Exception) { }
            using (var prompt = new PairDialog(endpoints)) {
                if (prompt.ShowDialog(this) != DialogResult.OK) return;
                string endpoint = prompt.Endpoint, code = prompt.Code;
                await RunOp("Сопряжение с " + endpoint, say => {
                    string reply = Adb.Run(adb, 25, code, "pair", endpoint);
                    if (reply.IndexOf("Successfully paired", StringComparison.OrdinalIgnoreCase) < 0) throw new InvalidOperationException("Сопряжение не подтверждено: " + reply);
                    return "Сопряжение выполнено. Магнитола появится в списке через несколько секунд.";
                });
            }
        }
        async Task ImportTools() {
            using (var d = new OpenFileDialog { Filter = "Архив SDK Platform-Tools (*.zip)|*.zip", Title = "Архив platform-tools-latest-windows.zip" }) {
                if (d.ShowDialog(this) != DialogResult.OK) return;
                string zip = d.FileName;
                await RunOp("Распаковываю Platform-Tools", say => Adb.ImportTools(zip));
            }
        }
        async Task PickApks() {
            using (var d = new OpenFileDialog { Filter = "Приложения Android (*.apk)|*.apk", Multiselect = true, Title = "Выберите APK" }) {
                if (d.ShowDialog(this) != DialogResult.OK) return;
                await InstallFiles(d.FileNames);
            }
        }
        internal async Task InstallFiles(string[] files) {
            var apks = files.Where(f => String.Equals(Path.GetExtension(f), ".apk", StringComparison.OrdinalIgnoreCase) && File.Exists(f)).ToArray();
            if (apks.Length == 0) { Say(State.Bad, "Нужны файлы .apk."); return; }
            var t = Selected;
            if (t == null || !t.Ready || snap.Adb == null) { Say(State.Bad, "Сначала подключите магнитолу (шаг 6)."); Go(5); return; }
            if (busy) { Say(State.Warn, "Дождитесь окончания текущей операции."); return; }
            if (step != 6) Go(6);
            string exe = snap.Adb;
            logPanel.Visible = true;
            int ok = 0;
            var failed = new List<string>();
            await RunOp("Устанавливаю " + apks.Length + " APK", say => {
                foreach (string f in apks) {
                    say("Установка " + Path.GetFileName(f) + " (" + (new FileInfo(f).Length / 1048576.0).ToString("0.0") + " МБ)…");
                    try { say(Adb.Install(exe, t, f)); ok++; }
                    catch (Exception e) { failed.Add(Path.GetFileName(f)); say("Не установлено: " + e.GetBaseException().Message); }
                }
                if (failed.Count > 0) throw new InvalidOperationException("Установлено " + ok + " из " + apks.Length + ". Ошибка: " + String.Join(", ", failed.ToArray()) + ". Подробности в журнале.");
                return "Установлено: " + ok + " из " + apks.Length + ".";
            });
            apkRow.Set(failed.Count == 0 ? State.Ok : State.Warn, "Установлено " + ok + " из " + apks.Length, failed.Count == 0 ? String.Join(", ", apks.Select(Path.GetFileName).ToArray()) : "Ошибка: " + String.Join(", ", failed.ToArray()));
        }

        void SaveReport() {
            using (var d = new SaveFileDialog { FileName = "qashqai-report.txt", Filter = "Текст (*.txt)|*.txt" }) {
                if (d.ShowDialog(this) != DialogResult.OK) return;
                try {
                    var b = new StringBuilder();
                    b.AppendLine("Qashqai App Installer " + System.Reflection.Assembly.GetExecutingAssembly().GetName().Version + " · " + DateTime.Now);
                    b.AppendLine("Способ: " + Settings.Mode + " · магазин: " + (StoreRunning ? "работает" : "остановлен"));
                    b.AppendLine();
                    b.AppendLine(Network.Report());
                    b.AppendLine();
                    b.AppendLine("ADB: " + (snap.Adb ?? "не найден"));
                    foreach (var t in snap.Devices) b.AppendLine("  " + t);
                    if (unit != null) b.AppendLine("Магнитола: " + unitText.Text);
                    b.AppendLine();
                    if (HeadUnit.LastNavProbe != "") { b.AppendLine(HeadUnit.LastNavProbe); }
                    b.AppendLine("Журнал:");
                    b.AppendLine(log.Text);
                    File.WriteAllText(d.FileName, b.ToString(), new UTF8Encoding(true));
                    Say(State.Ok, "Отчёт сохранён: " + d.FileName);
                } catch (Exception e) { Say(State.Bad, "Отчёт не сохранён: " + e.Message); }
            }
        }
        void Open(string target) {
            try { Process.Start(new ProcessStartInfo(target) { UseShellExecute = true }); }
            catch (Exception e) { Say(State.Bad, "Не открылось: " + e.Message); }
        }

        void OnClosing(object sender, FormClosingEventArgs e) {
            if (allowClose) return;
            if ((server != null || dns != null) && e.CloseReason == CloseReason.UserClosing) {
                var answer = MessageBox.Show(this, "Магазин работает. Закрыть мастер и остановить магазин?" +
                    (Hotspot.ProxyDisabledByUs ? "\n\nDNS-прокси Windows будет возвращён." : ""), "Qashqai", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
                if (answer != DialogResult.Yes) { e.Cancel = true; return; }
            }
            if (e.CloseReason == CloseReason.UserClosing) {
                try { using (var d = new DonateDialog()) d.ShowDialog(this); } catch (Exception) { }
            }
            closed = true; allowClose = true;
            timer.Stop();
            Hide();
            try { if (server != null) server.Dispose(); } catch (Exception) { }
            try { if (dns != null) dns.Dispose(); } catch (Exception) { }
            server = null; dns = null;
            ClearUnitDns();
            Hotspot.RestoreIfChanged();
            Journal.Write("Мастер закрыт.");
        }

        [DllImport("shell32.dll")] static extern void DragAcceptFiles(IntPtr hwnd, bool accept);
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern uint DragQueryFile(IntPtr hDrop, uint index, StringBuilder file, uint size);
        [DllImport("shell32.dll")] static extern void DragFinish(IntPtr hDrop);
        [DllImport("user32.dll")] static extern bool ChangeWindowMessageFilterEx(IntPtr hwnd, uint msg, uint action, IntPtr filter);
        const int WM_DROPFILES = 0x233;
        static void AcceptDrops(Control c) {
            try {
                ChangeWindowMessageFilterEx(c.Handle, WM_DROPFILES, 1, IntPtr.Zero);
                ChangeWindowMessageFilterEx(c.Handle, 0x4A, 1, IntPtr.Zero);
                ChangeWindowMessageFilterEx(c.Handle, 0x49, 1, IntPtr.Zero);
                DragAcceptFiles(c.Handle, true);
            } catch (Exception) { }
            foreach (Control child in c.Controls) AcceptDrops(child);
        }
        sealed class DropFilter : IMessageFilter {
            readonly Wizard owner;
            public DropFilter(Wizard w) { owner = w; }
            public bool PreFilterMessage(ref Message m) {
                if (m.Msg != WM_DROPFILES) return false;
                var files = new List<string>();
                uint count = DragQueryFile(m.WParam, 0xFFFFFFFF, null, 0);
                for (uint i = 0; i < count; i++) {
                    var b = new StringBuilder(1024);
                    DragQueryFile(m.WParam, i, b, (uint)b.Capacity);
                    files.Add(b.ToString());
                }
                DragFinish(m.WParam);
                var arr = files.ToArray();
                owner.BeginInvoke((Action)(async () => await owner.InstallFiles(arr)));
                return true;
            }
        }
    }
}
