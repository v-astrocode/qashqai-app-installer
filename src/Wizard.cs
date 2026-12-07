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
        const TextFormatFlags Wrap = TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl | TextFormatFlags.NoPrefix;
        public override Size GetPreferredSize(Size proposed) {
            int width = proposed.Width > 1 ? proposed.Width : 500;
            int h = TextRenderer.MeasureText(Text, Font, new Size(width - Ui.S(36), Int32.MaxValue), Wrap).Height;
            return new Size(width, Math.Max(Ui.S(24), h + Ui.S(2)));
        }
        protected override void OnTextChanged(EventArgs e) { base.OnTextChanged(e); Invalidate(); if (Parent != null) Parent.PerformLayout(); }
        protected override void OnPaint(PaintEventArgs e) {
            var g = e.Graphics;
            g.Clear(Ui.BackOf(this));
            Ui.Smooth(g);
            var r = new Rectangle(0, Ui.S(1), Ui.S(22), Ui.S(22));
            using (var b = new SolidBrush(Ui.AccentSoft)) g.FillEllipse(b, r);
            TextRenderer.DrawText(g, number, Ui.Semi(9), r, Ui.Accent, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
            TextRenderer.DrawText(g, Text, Font, new Rectangle(Ui.S(36), Ui.S(2), Width - Ui.S(36), Height), Ui.Ink, Wrap);
        }
    }

    internal sealed class Bar : Panel {
        public Bar() { SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.ResizeRedraw, true); BackColor = Color.White; }
        protected override void OnPaint(PaintEventArgs e) {
            base.OnPaint(e);
            using (var p = new Pen(Ui.Border)) e.Graphics.DrawLine(p, 0, 0, Width, 0);
        }
    }

    internal sealed class Wizard : Form {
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
        readonly Txt stepNo = new Txt("", Ui.Semi(9), Ui.Accent), title = new Txt("", Ui.Semi(19), Ui.Ink), lead = new Txt("", Ui.F(10.5f), Ui.Muted);
        readonly Bar bar = new Bar { Dock = DockStyle.Bottom };
        readonly Spinner spinner = new Spinner();
        readonly Txt outcome = new Txt("", Ui.F(9.5f), Ui.Muted);
        readonly UiButton back, next, logToggle;
        readonly Panel logPanel = new Panel { Dock = DockStyle.Bottom, BackColor = Color.FromArgb(12, 16, 32), Visible = false };
        readonly RichTextBox log = new RichTextBox { ReadOnly = true, BorderStyle = BorderStyle.None, Dock = DockStyle.Fill, BackColor = Color.FromArgb(12, 16, 32), ForeColor = Color.FromArgb(200, 210, 228), DetectUrls = false, WordWrap = true };
        readonly Timer timer = new Timer { Interval = 4000 };
        readonly List<Control> actions = new List<Control>();
        readonly Stack[] pages = new Stack[8];
        readonly string[] titles = { "Способ подключения", "Сеть", "Сертификаты", "Магазин на ПК", "Магазин на магнитоле", "Подключение ADB", "Настройка магнитолы", "Готово" };
        readonly string[] leads = {
            "Как компьютер и магнитола окажутся в одной сети. Выбор можно поменять в любой момент.",
            "Компьютер и магнитола должны быть в одной Wi-Fi-сети.",
            "Один раз: магнитола должна доверять серверу магазина. Сертификаты ставятся с флешки.",
            "Мастер сам запускает магазин: DNS-подмену (порт 53) и сервер (порты 80 и 443). Python не нужен.",
            "Дальше — на самой магнитоле. Мастер показывает, что она делает.",
            "Подключение к магнитоле по Wi-Fi, порт 5555. На магнитоле должна быть включена отладка в «ADB по воздуху».",
            "Выполняйте сверху вниз. Каждое действие сохраняет оригинал или обратимо.",
            "Пока окно мастера открыто, магазин работает."
        };
        int step;
        bool busy, refreshing, closed, userNavigated, firstRefresh = true, allowClose;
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
        StatusRow lanRow, hotRow, hotClientsRow, usbRow, certRow, dnsRow, httpRow, httpsRow, catalogRow, proxyRow, folderRow,
            seenRow, listRow, dlRow, toolsRow, devRow, xmlRow, naviRow, amapRow, apkRow, deviceLine;
        Field pcIp, ssid, pass, dnsIp;
        Txt feedText, unitText;
        ComboBox drives, devices;
        UiButton hotOn, writeUsb, certDone, startStore, stopStore, pickFolder, findUnit, byIp, pairBtn, xmlBtn, naviBtn, amapBtn, apkBtn, restoreProxy;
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
            back.Click += (s, e) => Go(step - 1);
            next.Click += (s, e) => Go(step + 1);
            logToggle.Click += (s, e) => { logPanel.Visible = !logPanel.Visible; };
            log.Font = Ui.Mono(9.5f);
            logPanel.Height = Ui.S(190);
            logPanel.Padding = new Padding(Ui.S(16), Ui.S(10), Ui.S(8), Ui.S(10));
            logPanel.Controls.Add(log);
            bar.Height = Ui.S(72);
            spinner.Size = new Size(Ui.S(22), Ui.S(22));
            bar.Controls.AddRange(new Control[] { spinner, outcome, logToggle, back, next });
            bar.Resize += (s, e) => LayoutBar();
            header.Padding = new Padding(Ui.S(40), Ui.S(30), Ui.S(40), Ui.S(14));
            header.Controls.AddRange(new Control[] { stepNo, title, lead });

            var content = new Panel { Dock = DockStyle.Fill, BackColor = Ui.Page };
            content.Controls.Add(scroller);
            content.Controls.Add(logPanel);
            content.Controls.Add(bar);
            content.Controls.Add(header);
            nav.Dock = DockStyle.Left;
            nav.Width = Ui.S(272);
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
                if (!Hotspot.IsAdmin()) Say(State.Warn, "Мастер запущен без прав администратора: магазин и порт 53 не настроятся. Запустите EXE заново и подтвердите запрос Windows.");
                timer.Start();
                await RefreshAsync();
            };
            FormClosing += OnClosing;
        }

        void LayoutBar() {
            int h = bar.ClientSize.Height, pad = Ui.S(28);
            Size n = next.GetPreferredSize(Size.Empty), b = back.GetPreferredSize(Size.Empty), l = logToggle.GetPreferredSize(Size.Empty);
            n.Width = Math.Max(n.Width, Ui.S(130));
            next.SetBounds(bar.Width - pad - n.Width, (h - n.Height) / 2, n.Width, n.Height);
            int x = next.Visible ? next.Left - Ui.S(10) : bar.Width - pad;
            if (back.Visible) { back.SetBounds(x - b.Width, (h - b.Height) / 2, b.Width, b.Height); x = back.Left - Ui.S(10); }
            logToggle.SetBounds(x - l.Width, (h - l.Height) / 2, l.Width, l.Height);
            spinner.Location = new Point(pad, (h - spinner.Height) / 2);
            int ox = spinner.Visible ? pad + Ui.S(34) : pad;
            outcome.Flags = TextFormatFlags.WordBreak | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.VerticalCenter;
            outcome.SetBounds(ox, Ui.S(8), Math.Max(50, logToggle.Left - ox - Ui.S(16)), h - Ui.S(16));
        }
        void FitPage() {
            var page = pages[step];
            for (int pass = 0; pass < 2; pass++) {
                int w = scroller.ClientSize.Width;
                int extra = Math.Max(0, w - Ui.S(960));
                page.Padding = new Padding(Ui.S(40), Ui.S(6), Ui.S(40) + extra, Ui.S(32));
                int h = page.GetPreferredSize(new Size(w, 0)).Height;
                scroller.AutoScrollMinSize = new Size(0, h);
                page.SetBounds(scroller.AutoScrollPosition.X, scroller.AutoScrollPosition.Y, w, h);
            }
            int hw = header.Width;
            header.Padding = new Padding(Ui.S(40), Ui.S(30), Ui.S(40) + Math.Max(0, hw - Ui.S(960)), Ui.S(14));
            header.Height = header.GetPreferredSize(new Size(hw, 0)).Height;
            Ui.Reflow(header);
            Ui.Reflow(page);
        }
        void Go(int index) {
            if (index < 0 || index >= pages.Length) return;
            userNavigated = true;
            pages[step].Visible = false;
            step = index;
            nav.Current = step;
            stepNo.Text = "ШАГ " + (step + 1) + " ИЗ " + pages.Length;
            title.Text = titles[step];
            lead.Text = leads[step];
            scroller.AutoScrollPosition = new Point(0, 0);
            pages[step].Visible = true;
            back.Visible = step > 0;
            next.Visible = step < pages.Length - 1;
            UpdateAll();
            FitPage();
            LayoutBar();
            nav.Invalidate();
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
                "Дома или в гараже. Компьютер (кабелем или по Wi-Fi) и магнитола подключены к одному роутеру. DNS магнитолы указываете на компьютер.");
            chHotspot = new Choice(Ui.IcHotspot, "Ноутбук раздаёт Wi-Fi",
                "В машине без роутера. Ноутбук включает «Мобильный хот-спот», магнитола подключается к нему. Порт 53 мастер освободит сам.");
            chRouter.Click += (s, e) => PickMode(Mode.Router);
            chHotspot.Click += (s, e) => PickMode(Mode.Hotspot);
            page.Controls.Add(chRouter);
            page.Controls.Add(chHotspot);
            var skip = Section("ADB на магнитоле уже включён?", "Если «ADB по воздуху» уже стоит и отладка включена, магазин не нужен — переходите сразу к подключению.");
            skip.Tint(Ui.AccentSoft, Color.FromArgb(214, 211, 250));
            skip.Controls.Add(Row(Btn("Перейти к подключению ADB", Ui.IcNext, Look.Primary, () => Go(5))));
            page.Controls.Add(skip);
            return page;
        }
        void PickMode(Mode mode) {
            Settings.Mode = mode; Settings.Save();
            Journal.Write("Способ подключения: " + mode);
            UpdateAll();
            Go(1);
        }

        Stack BuildNetwork() {
            var page = NewPage();
            routerBox = new Stack(14);
            var pc = Section("Компьютер", null);
            lanRow = new StatusRow("Сеть компьютера");
            pcIp = new Field("IP КОМПЬЮТЕРА — его магнитола будет использовать как DNS");
            pc.Controls.Add(lanRow); pc.Controls.Add(pcIp);
            routerBox.Controls.Add(pc);
            var unitCard = Section("Магнитола", null);
            unitCard.Controls.Add(Steps(
                "Подключите магнитолу к Wi-Fi того же роутера: Настройки → Wi-Fi → ваша сеть.",
                "Компьютер может быть подключён к роутеру кабелем — это та же сеть.",
                "Гостевая сеть роутера не подходит: в ней устройства не видят друг друга."));
            routerBox.Controls.Add(unitCard);
            page.Controls.Add(routerBox);

            hotspotBox = new Stack(14);
            var hot = Section("Мобильный хот-спот Windows", null);
            hotRow = new StatusRow("Хот-спот");
            hotOn = Btn("Включить хот-спот", Ui.IcHotspot, Look.Primary, () => RunOp("Включаю хот-спот", say => Network.StartHotspot()));
            hot.Controls.Add(hotRow);
            ssid = new Field("ИМЯ СЕТИ (SSID)");
            pass = new Field("ПАРОЛЬ");
            hot.Controls.Add(ssid); hot.Controls.Add(pass);
            hot.Controls.Add(Row(hotOn, Btn("Параметры хот-спота", Ui.IcSettings, Look.Secondary, () => Open("ms-settings:network-mobilehotspot"))));
            hotspotBox.Controls.Add(hot);
            var hu = Section("Магнитола", null);
            hotClientsRow = new StatusRow("Подключённые устройства");
            hu.Controls.Add(hotClientsRow);
            hu.Controls.Add(Steps(
                "На магнитоле: Настройки → Wi-Fi → выберите сеть ноутбука и введите пароль (поля выше).",
                "Если Windows не включает хот-спот без интернета — подключите ноутбук к точке доступа телефона, затем включите хот-спот.",
                "Имя и пароль можно поменять в «Параметрах хот-спота»."));
            hotspotBox.Controls.Add(hu);
            page.Controls.Add(hotspotBox);
            return page;
        }

        Stack BuildCerts() {
            var page = NewPage();
            var usb = Section("Флешка", "Нужна флешка в формате FAT32. Мастер запишет в её корень файл Autoboot_VerityCert и папку cert.");
            usbRow = new StatusRow("Флешка");
            drives = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Font = Ui.F(10.5f), FlatStyle = FlatStyle.Flat };
            writeUsb = Btn("Записать на флешку", Ui.IcUsb, Look.Primary, () => WriteUsb());
            usb.Controls.Add(usbRow);
            usb.Controls.Add(drives);
            usb.Controls.Add(Row(writeUsb, Btn("Открыть папку сертификатов", Ui.IcFolder, Look.Ghost, () => {
                string f = StoreFiles.UsbFolder(); if (f != null) Open(f); else Say(State.Bad, "Папка usb-certificates не найдена рядом с мастером.");
            })));
            page.Controls.Add(usb);
            var hu = Section("На магнитоле", null);
            hu.Controls.Add(Steps(
                "Включите магнитолу и вставьте флешку в её USB-разъём.",
                "На экране подтвердите установку сертификата (Да / OK).",
                "Подождите 10–20 секунд и выньте флешку."));
            certRow = new StatusRow("Сертификаты");
            certDone = Btn("Сертификаты установлены", Ui.IcCheck, Look.Success, () => {
                Settings.CertsDone = !Settings.CertsDone; Settings.Save(); UpdateAll();
                if (Settings.CertsDone) Go(3);
            });
            hu.Controls.Add(certRow);
            hu.Controls.Add(Row(certDone));
            page.Controls.Add(hu);
            var trouble = Section("Если на экране ничего не появилось", null).Tint(Ui.WarnSoft, Color.FromArgb(250, 222, 170));
            trouble.Controls.Add(Steps(
                "Флешка должна быть в FAT32 (NTFS и exFAT магнитола не читает).",
                "Файл Autoboot_VerityCert и папка cert — в корне флешки, не в подпапке. Мастер пишет именно так.",
                "Попробуйте другой USB-разъём магнитолы или другую флешку до 32 ГБ."));
            page.Controls.Add(trouble);
            return page;
        }
        async Task WriteUsb() {
            var drive = drives.SelectedItem as Usb.Drive;
            if (drive == null) { Say(State.Bad, "Вставьте флешку и выберите её в списке."); return; }
            string source = StoreFiles.UsbFolder();
            if (source == null) { Say(State.Bad, "Не найдена папка usb-certificates (или 02_Флешка_с_сертификатами) рядом с мастером."); return; }
            await RunOp("Записываю сертификаты на " + drive.Root, say => Usb.Write(source, drive));
        }

        Stack BuildStore() {
            var page = NewPage();
            var store = Section("Магазин", null);
            folderRow = new StatusRow("Файлы магазина");
            pickFolder = Btn("Указать папку…", Ui.IcFolder, Look.Secondary, () => PickStoreFolder());
            folderRow.WithAction(pickFolder);
            dnsRow = new StatusRow("DNS-подмена, порт 53");
            httpRow = new StatusRow("Сервер HTTP, порт 80");
            httpsRow = new StatusRow("Сервер HTTPS, порт 443");
            catalogRow = new StatusRow("Каталог приложений");
            store.Controls.AddRange(new Control[] { folderRow, dnsRow, httpRow, httpsRow, catalogRow });
            startStore = Btn("Запустить магазин", Ui.IcPlay, Look.Primary, () => StartStore());
            stopStore = Btn("Остановить", Ui.IcStop, Look.Secondary, () => StopStore());
            store.Controls.Add(Row(startStore, stopStore));
            page.Controls.Add(store);

            proxyCard = new Card().Tint(Ui.WarnSoft, Color.FromArgb(250, 222, 170));
            proxyRow = new StatusRow("DNS-прокси Windows выключен");
            restoreProxy = Btn("Вернуть", Ui.IcRefresh, Look.Secondary, () => RunOp("Возвращаю DNS-прокси Windows", say => Hotspot.EnableDnsProxy()));
            proxyRow.WithAction(restoreProxy);
            proxyCard.Controls.Add(proxyRow);
            page.Controls.Add(proxyCard);

            routerDns = new Stack(14);
            var dnsCard = Section("Укажите магнитоле DNS = IP компьютера", "Без этого магнитола пойдёт на настоящий сервер и магазин будет пустым.");
            dnsIp = new Field("DNS ДЛЯ МАГНИТОЛЫ");
            dnsCard.Controls.Add(dnsIp);
            dnsCard.Controls.Add(Steps(
                "Способ А, на магнитоле: Настройки → Wi-Fi → ваша сеть → «Изменить» → «Настройки вручную (статический IP)» → DNS = этот адрес → сохранить.",
                "Способ Б, на роутере (если в магнитоле нет ручного DNS): раздел DHCP / LAN → DNS 1 = этот адрес, DNS 2 оставить пустым → сохранить.",
                "Затем на магнитоле выключите и включите Wi-Fi."));
            dnsCard.Controls.Add(new Txt("Не ставьте вторым DNS адрес роутера или 8.8.8.8 — магнитола уйдёт мимо магазина. IP компьютера лучше закрепить в роутере (резервирование DHCP), иначе после перезагрузки он может смениться. Когда закончите — верните DNS на автоматический.", Ui.F(9.5f), Ui.Warn));
            routerDns.Controls.Add(dnsCard);
            page.Controls.Add(routerDns);

            hotspotDns = new Stack(14);
            var hd = Section("DNS настраивать не нужно", "Магнитола получает DNS от хот-спота ноутбука автоматически. Мастер отключает DNS-прокси Windows (он занимает порт 53) и вернёт его при закрытии.");
            hotspotDns.Controls.Add(hd);
            page.Controls.Add(hotspotDns);
            return page;
        }
        void PickStoreFolder() {
            using (var d = new FolderBrowserDialog { Description = "Папка сервера магазина: в ней catalog.json, apks и certs (01_Сервер_на_компьютере\\server)" }) {
                if (d.ShowDialog(this) != DialogResult.OK) return;
                if (!StoreFiles.Valid(d.SelectedPath)) { Say(State.Bad, "В этой папке нет catalog.json и папки apks."); return; }
                Settings.StoreDir = d.SelectedPath; StoreFiles.Custom = d.SelectedPath; Settings.Save();
                UpdateAll();
            }
        }

        Stack BuildStoreOnUnit() {
            var page = NewPage();
            var todo = Section("На магнитоле", null);
            todo.Controls.Add(Steps(
                "Выключите и включите Wi-Fi, чтобы магнитола взяла новый DNS.",
                "Откройте «Все приложения» → «Магазин приложений» (应用商店, значок из четырёх квадратов). Если список пустой — смахните магазин из недавних и откройте снова.",
                "Установите «ADB по воздуху»: «Установить» (安装), дождитесь 100 %.",
                "Откройте «ADB по воздуху» и включите в нём отладку.",
                "RuStore и остальное ставьте после шага «Настройка магнитолы» — иначе после перезагрузки приложения сотрутся."));
            page.Controls.Add(todo);
            var watch = Section("Что видит мастер", null);
            seenRow = new StatusRow("Магнитола обращается к магазину");
            listRow = new StatusRow("Магазин получил список приложений");
            dlRow = new StatusRow("Скачивание приложений");
            watch.Controls.AddRange(new Control[] { seenRow, listRow, dlRow });
            feedText = new Txt("", Ui.Mono(9), Ui.Muted);
            watch.Controls.Add(feedText);
            page.Controls.Add(watch);
            var trouble = Section("Список пустой или не грузится", null).Tint(Ui.WarnSoft, Color.FromArgb(250, 222, 170));
            trouble.Controls.Add(Steps(
                "Нет обращений к магазину — у магнитолы не тот DNS (шаг 4) или она в другой сети (шаг 2).",
                "Обращения есть, а список пустой — не установлены сертификаты (шаг 3).",
                "Магазин всё равно пустой — закройте его из недавних и откройте заново."));
            page.Controls.Add(trouble);
            return page;
        }

        Stack BuildAdb() {
            var page = NewPage();
            toolsCard = Section("Нужен ADB (Android Platform-Tools)", "Мастер ищет adb.exe рядом с собой, в Android SDK и в папках 04/07 комплекта. Если не нашёл — скачайте ZIP у Google и укажите его, мастер распакует сам.");
            toolsCard.Tint(Ui.WarnSoft, Color.FromArgb(250, 222, 170));
            toolsRow = new StatusRow("ADB не найден");
            toolsCard.Controls.Add(toolsRow);
            toolsCard.Controls.Add(Row(Btn("Скачать у Google", Ui.IcDownload, Look.Secondary, () => Open(Adb.Download)),
                Btn("Указать скачанный ZIP…", Ui.IcFolder, Look.Primary, () => ImportTools())));
            page.Controls.Add(toolsCard);

            deviceCard = Section("Магнитола", null);
            devRow = new StatusRow("Магнитола");
            devices = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Font = Ui.F(10.5f), FlatStyle = FlatStyle.Flat, Visible = false };
            devices.SelectedIndexChanged += (s, e) => { UpdateAll(); RequestUnitInfo(); };
            findUnit = Btn("Найти автоматически", Ui.IcSearch, Look.Primary, () => FindUnit());
            byIp = Btn("Ввести IP…", Ui.IcPlug, Look.Secondary, () => ConnectByIp());
            pairBtn = Btn("Сопряжение по коду", Ui.IcLink, Look.Ghost, () => Pair());
            deviceCard.Controls.Add(devRow);
            deviceCard.Controls.Add(devices);
            deviceCard.Controls.Add(Row(findUnit, byIp, pairBtn));
            unitText = new Txt("", Ui.F(9.5f), Ui.Muted);
            deviceCard.Controls.Add(unitText);
            page.Controls.Add(deviceCard);
            var tips = Section("Если не находится", null).Tint(Ui.WarnSoft, Color.FromArgb(250, 222, 170));
            tips.Controls.Add(Steps(
                "Магнитола и компьютер в одной сети (шаг 2).",
                "В «ADB по воздуху» нажата кнопка включения отладки. После перезагрузки магнитолы мастер делает её постоянной — достаточно подключиться один раз.",
                "Антивирус или брандмауэр не блокирует adb.exe.",
                "IP магнитолы: Настройки → Wi-Fi → ваша сеть → сведения. Введите его кнопкой «Ввести IP»."));
            page.Controls.Add(tips);
            return page;
        }

        Stack BuildSetup() {
            var page = NewPage();
            deviceLine = new StatusRow("Магнитола");
            deviceLine.WithAction(Btn("Сменить", Ui.IcPlug, Look.Ghost, () => Go(5)));
            var dc = new Card(); dc.Controls.Add(deviceLine);
            page.Controls.Add(dc);

            var xml = Section("1. Защита от слетания приложений", "Обязательно до установки RuStore. Заводской xml_check после перезагрузки стирает установленные приложения и настройки. Мастер отключает его, оригинал сохраняется как xml_check.orig.");
            xmlRow = new StatusRow("xml_check");
            xmlBtn = Btn("Отключить xml_check", Ui.IcShield, Look.Primary, () => DeviceOp("Отключаю xml_check", (exe, serial, say) => HeadUnit.FixXmlCheck(exe, serial, say), null));
            xml.Controls.Add(xmlRow); xml.Controls.Add(Row(xmlBtn));
            page.Controls.Add(xml);

            var navi = Section("2. Кнопка NAV → Яндекс.Навигатор", "Вместо штатных карт Amap ставится NaviBridge — маленький пакет, который по кнопке NAV открывает Яндекс.Навигатор (если его нет — RuStore). Карты Amap отключаются, освобождается ~11 ГБ. Магнитола один раз перезагрузится.");
            naviRow = new StatusRow("Кнопка NAV");
            naviBtn = Btn("Переназначить NAV", Ui.IcMap, Look.Primary, () => DeviceOp("Ставлю NaviBridge", (exe, serial, say) => HeadUnit.InstallNavi(exe, serial, say),
                "Кнопка NAV будет открывать Яндекс.Навигатор. Карты Amap отключатся, магнитола один раз перезагрузится (1–3 минуты). Продолжить?"));
            navi.Controls.Add(naviRow); navi.Controls.Add(Row(naviBtn));
            page.Controls.Add(navi);

            var amap = Section("3. Освободить место (без NaviBridge)", "Только если NAV переназначать не нужно: очищает данные и карты Amap (~11 ГБ). Вернуть — пунктом R папки 05 комплекта.");
            amapRow = new StatusRow("Свободное место");
            amapBtn = Btn("Удалить карты Amap", Ui.IcDelete, Look.Secondary, () => DeviceOp("Удаляю карты Amap", (exe, serial, say) => HeadUnit.DeleteAmapMaps(exe, serial, say),
                "Очистить данные и карты Amap (~11 ГБ)? Штатное приложение отключится для пользователя."));
            amap.Controls.Add(amapRow); amap.Controls.Add(Row(amapBtn));
            page.Controls.Add(amap);

            var apk = Section("4. Установить APK", "Любые приложения Android. Можно выбрать несколько файлов или перетащить .apk прямо в окно мастера.");
            apkRow = new StatusRow("Установка APK");
            apkBtn = Btn("Выбрать APK…", Ui.IcApp, Look.Primary, () => PickApks());
            apk.Controls.Add(apkRow); apk.Controls.Add(Row(apkBtn));
            page.Controls.Add(apk);
            return page;
        }

        Stack BuildDone() {
            var page = NewPage();
            var sum = Section("Итог", null);
            summary = titles.Take(7).Select(t => new StatusRow(t)).ToArray();
            sum.Controls.AddRange(summary);
            page.Controls.Add(sum);
            var act = Section("Завершение", "Магазин нужен только для установки из штатного магазина. После включения ADB он больше не обязателен.");
            act.Controls.Add(Row(
                Btn("Остановить магазин и вернуть настройки Windows", Ui.IcStop, Look.Secondary, () => StopStore()),
                Btn("Сохранить отчёт", Ui.IcSave, Look.Secondary, () => SaveReport()),
                Btn("Открыть журналы", Ui.IcFolder, Look.Ghost, () => Open(Journal.Folder))));
            page.Controls.Add(act);
            var notes = Section("Запомнить", null);
            notes.Controls.Add(Steps(
                "Магазин работает, пока открыто окно мастера.",
                "Через роутер: когда магазин больше не нужен, верните DNS магнитолы (или роутера) на автоматический. Иначе без запущенного мастера у магнитолы не будет интернета.",
                "ADB на магнитоле постоянный: после перезагрузки снова включать не нужно.",
                "Мастер ничего не меняет необратимо: оригиналы сохраняются (.orig, .bak), приложения отключаются, а не удаляются."));
            page.Controls.Add(notes);
            return page;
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

        string PcAddress() {
            var lan = snap.Lan.FirstOrDefault(l => l.Gateway != null && !l.Hotspot) ?? snap.Lan.FirstOrDefault(l => !l.Hotspot);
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
                var others = snap.Lan.Where(l => l.Address != pc).Select(l => l.Address + " (" + l.Name + ")").ToArray();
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
                if (usbSource == null) usbRow.Set(State.Bad, "Нет файлов сертификатов", "Папка usb-certificates должна лежать рядом с QashqaiAppInstaller.exe.");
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
            if (dir == null) folderRow.Set(State.Bad, "Файлы магазина не найдены", "Нужна папка с catalog.json, apks и certs (01_Сервер_на_компьютере\\server) — положите мастер в комплект или укажите папку.");
            else folderRow.Set(State.Ok, "Файлы магазина найдены", dir);
            pickFolder.Visible = dir == null || server == null;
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
                "У устройств хот-спота не будет интернета по именам. Верните прокси, если магазин больше не нужен.");
            routerDns.Visible = !hotspot; hotspotDns.Visible = hotspot;
            dnsIp.Value = pc;

            if (UnitSeen) {
                var last = seenClients.OrderByDescending(kv => kv.Value).First();
                seenRow.Set(State.Ok, "Магнитола обращается к магазину", "Адрес: " + last.Key + ". DNS-запросов: " + externalDns + ".");
            } else seenRow.Set(StoreRunning ? State.Wait : State.Warn, "Магнитола ещё не обращалась", StoreRunning ? "Перезапустите Wi-Fi на магнитоле и откройте магазин." : "Сначала запустите магазин (шаг 4).");
            listRow.Set(listReceived ? State.Ok : State.Wait, "Магазин получил список приложений", listReceived ? "Витрина должна показать RuStore и «ADB по воздуху»." : "Появится, когда откроете магазин на магнитоле.");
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
            else if (sel == null) devRow.Set(State.Wait, "Магнитола не подключена", "Нажмите «Найти автоматически» или введите IP.");
            else if (sel.Ready) devRow.Set(State.Ok, "Подключено: " + (sel.Model ?? "Android"), sel.Serial);
            else if (sel.State == "unauthorized") devRow.Set(State.Warn, "Подтвердите отладку на экране магнитолы", sel.Serial);
            else devRow.Set(State.Warn, sel.ToString(), "Нет связи — переподключитесь.");
            foreach (var b in new[] { findUnit, byIp, pairBtn }) b.Enabled = !busy && snap.Adb != null;
            unitText.Text = UnitReady && unit != null && unitSerial == sel.Serial ?
                "Модель " + unit.Model + " · Android " + unit.Android + " · IP " + (unit.Ip == "" ? "?" : unit.Ip) + " · " + (unit.Root ? "root есть" : "без root") + " · свободно " + unit.Free : "";

            bool ready = UnitReady;
            bool info = ready && unit != null && unitSerial == sel.Serial;
            deviceLine.Set(ready ? State.Ok : State.Warn, ready ? "Магнитола: " + (sel.Model ?? "Android") + " · " + sel.Serial : "Магнитола не подключена", ready ? null : "Сначала подключитесь на шаге «Подключение ADB».");
            xmlRow.Set(!info ? State.Wait : unit.XmlFixed ? State.Ok : State.Warn, !info ? "Нет данных" : unit.XmlFixed ? "Отключён — приложения не слетят" : "Не отключён", info && !unit.XmlFixed ? "Сделайте это до установки RuStore." : null);
            naviRow.Set(!info ? State.Wait : unit.Bridge ? State.Ok : State.Wait, !info ? "Нет данных" : unit.Bridge ? "NAV открывает Яндекс.Навигатор" : "Штатные карты Amap",
                info ? (unit.Bridge ? "NaviBridge " + unit.NaviVersion + ". " : "") + (unit.Yandex ? "Яндекс.Навигатор установлен." : "Яндекс.Навигатора нет — поставьте из RuStore.") : null);
            amapRow.Set(!info ? State.Wait : unit.AmapPresent ? State.Info : State.Ok, !info ? "Нет данных" : "Свободно: " + unit.Free, info ? (unit.AmapPresent ? "Карты Amap на месте." : "Amap отключён или заменён.") : null);
            if (apkRow.Current == State.Wait || !ready) apkRow.Set(ready ? State.Info : State.Wait, ready ? "Готово к установке" : "Нет подключения", ready ? "Выберите файлы или перетащите их в окно." : null);
            xmlBtn.Visible = !(info && unit.XmlFixed);

            foreach (var c in actions) {
                bool deviceAction = c == xmlBtn || c == naviBtn || c == amapBtn || c == apkBtn;
                c.Enabled = !busy && (!deviceAction || ready);
            }
            foreach (var b in new[] { findUnit, byIp, pairBtn }) b.Enabled = !busy && snap.Adb != null;

            var marks = new State[8];
            var notes = new string[8];
            marks[0] = mode != Mode.None ? State.Ok : State.None; notes[0] = router ? "через роутер" : hotspot ? "хот-спот ноутбука" : "не выбран";
            if (hotspot) { marks[1] = hot != null && hot.On ? (hot.Clients > 0 ? State.Ok : State.Info) : State.Warn; notes[1] = hot == null ? "проверяю…" : hot.On ? "хот-спот вкл · устройств " + hot.Clients : "хот-спот выключен"; }
            else { marks[1] = pc != null ? State.Ok : State.Bad; notes[1] = pc != null ? "IP ПК " + pc : "нет сети"; }
            if (marks[1] == State.Info || mode == Mode.None) marks[1] = State.None;
            marks[2] = Settings.CertsDone ? State.Ok : State.None; notes[2] = Settings.CertsDone ? "установлены" : "флешка";
            marks[3] = StoreRunning ? State.Ok : snap.Proxy == 0 && dns == null ? State.Warn : State.None; notes[3] = StoreRunning ? "работает" : "остановлен";
            marks[4] = AdbEnablerDownloaded || ready ? State.Ok : State.None; notes[4] = AdbEnablerDownloaded ? "ADB по воздуху скачан" : listReceived ? "витрина загружена" : UnitSeen ? "магнитола на связи" : "ждём магнитолу";
            marks[5] = ready ? State.Ok : State.None; notes[5] = ready ? (sel.Model ?? "подключено") : "не подключено";
            marks[6] = info && unit.XmlFixed ? State.Ok : State.None; notes[6] = info ? (unit.XmlFixed ? "защита включена" : "нужен фикс xml_check") : "—";
            marks[7] = State.None; notes[7] = "";
            for (int i = 0; i < 8; i++) { nav.Items[i].Mark = marks[i]; nav.Items[i].Note = notes[i]; }
            for (int i = 0; i < 7; i++) summary[i].Set(marks[i] == State.Ok ? State.Ok : marks[i] == State.Warn || marks[i] == State.Bad ? State.Warn : State.Wait, titles[i], notes[i]);
            nav.Footer = StoreRunning ? "Магазин работает" : "Магазин остановлен";
            nav.FooterNote = StoreRunning ? "не закрывайте мастер, пока ставите из магазина" : (ready ? "магнитола подключена по ADB" : "запускается на шаге 4");
            nav.FooterState = StoreRunning ? State.Ok : State.None;
            nav.Invalidate();

            bool done = marks[step] == State.Ok;
            next.Text = step == 0 && mode == Mode.None ? "Пропустить" : done || step == 0 ? "Далее" : "Пропустить";
            next.Glyph = Ui.IcNext;
            next.Kind = done || step == 0 && mode != Mode.None ? Look.Primary : Look.Secondary;
            next.Invalidate();
            LayoutBar();
            if (pages[step] != null && pages[step].Visible) FitPage();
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
            if (!Hotspot.IsAdmin()) { Say(State.Bad, "Нужны права администратора: закройте мастер и запустите заново, подтвердив запрос Windows."); return; }
            string dir = StoreFiles.Locate();
            if (dir == null) { Say(State.Bad, "Не найдены файлы магазина. Нажмите «Указать папку…»."); return; }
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
                        say("Порт занят старым сервером Python из комплекта — закрываю его: " + row);
                        KillPid(row);
                    }
                    newServer = new StoreServer(dir);
                    newServer.Log += AppendLog;
                    newServer.Seen += (ip, text) => OnSeen(ip, text);
                    newServer.Progress += OnProgress;
                    newServer.Start();
                    say("Сервер магазина запущен: HTTP 80" + (newServer.Https ? ", HTTPS 443." : ". HTTPS не запущен: " + newServer.HttpsProblem));
                    say("Открываю порты 53, 80, 443 в брандмауэре…");
                    Hotspot.Firewall();
                    newServer.Warm();
                    var apps = newServer.Apps();
                    say("Каталог: " + String.Join(", ", apps.Select(a => a.Name + (a.Present ? "" : " (нет файла)")).ToArray()));
                    string answer = newDns.Ask("nvitapp.venucia.com", "127.0.0.1");
                    say("Проверка DNS: nvitapp.venucia.com → " + answer);
                    dns = newDns; server = newServer;
                    string pc = Network.PrimaryIPv4();
                    return mode == Mode.Hotspot ? "Магазин работает. На магнитоле перезапустите Wi-Fi и откройте магазин." :
                        "Магазин работает. Укажите магнитоле DNS = " + pc + " и перезапустите на ней Wi-Fi.";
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
            var oldServer = server; var oldDns = dns;
            server = null; dns = null;
            Mode mode = Settings.Mode;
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
            var own = snap.Lan.Select(l => l.Address).ToList();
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
                    return "Сопряжение выполнено. Устройство появится в списке через несколько секунд.";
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
                if (failed.Count > 0) throw new InvalidOperationException("Установлено " + ok + " из " + apks.Length + ". Ошибка: " + String.Join(", ", failed.ToArray()) + " — подробности в журнале.");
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
            closed = true; allowClose = true;
            timer.Stop();
            Hide();
            try { if (server != null) server.Dispose(); } catch (Exception) { }
            try { if (dns != null) dns.Dispose(); } catch (Exception) { }
            server = null; dns = null;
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
