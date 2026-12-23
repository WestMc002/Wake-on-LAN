// Wake on LAN – Hauptfenster mit der Geräteliste
// Copyright (C) 2026 Günther Schoder · https://www.westmc002.de
// Lizenz: GNU General Public License v3.0 oder später (siehe LICENSE)
// SPDX-License-Identifier: GPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace WakeOnLan
{
    internal sealed class MainForm : Form, IRemoteHost
    {
        private const int CheckIntervalSeconds = 15;
        private const int WakingCheckSeconds = 3;
        private const int WakingTimeoutSeconds = 180;

        private readonly DeviceStore _store;
        private readonly float k;
        private readonly HeaderPanel _header;
        private readonly FlowLayoutPanel _list;
        /// <summary>Rahmen der Geräteliste mit der schmalen Bildlaufleiste (ab 1.127, Regel „Listen in Karten“).</summary>
        private readonly SlimScrollHost _listHost;
        private readonly Panel _bar;
        private readonly InfoBar _message;
        // Stand der Info-Zeile, auch für die Handy-Seite (Web-Thread liest nur diese Felder)
        private volatile string _messageText = "";
        private volatile string _messageKind = "info";
        // Erfolgsmeldungen verschwinden nach 5 s (Regel „Info- und Statuszeilen“); danach bleibt eine Warnung oder ein
        // Fehler von davor stehen, sonst ist die Zeile leer
        private System.Windows.Forms.Timer _successTimer;
        private string _keepText = "";
        private InfoKind _keepKind = InfoKind.Info;
        private readonly ModernButton _wakeAll;
        private readonly ToolTip _tip = new ModernToolTip();
        private readonly System.Windows.Forms.Timer _timer = new System.Windows.Forms.Timer { Interval = 1000 };
        private readonly List<DeviceRow> _rows = new List<DeviceRow>();
        private readonly List<GroupHeader> _headers = new List<GroupHeader>();

        // Navigation links (wie bei Sync Pilot): angepinnt = immer offen und schiebt den Inhalt;
        // sonst nur Symbole, ☰ klappt sie über dem Inhalt aus, nach der Auswahl bzw. beim Verlassen klappt sie wieder ein
        private readonly Panel _nav, _navSpacer;
        private readonly SignatureFooter _footer;
        private readonly NavButton _navMenu, _navPin, _navDevices, _navSchedules, _navHistory, _navRemote, _navMore, _navQuit;

        // Update-Prüfung über GitHub: erst 15 s nach dem Start, danach stündlich nachsehen, ob 24 h seit der letzten Prüfung vorbei sind
        private readonly System.Windows.Forms.Timer _updateTimer = new System.Windows.Forms.Timer { Interval = 15000 };
        private UpdateInfo _update;          // neuere Version (null = keine)
        private bool _updateRunning, _installing, _updateBalloon, _updateBalloonShown;
        private UpdateStatus _updateError; // Fehler bzw. „Nur Vorabversionen“ der letzten Prüfung (Info-Fenster)
        private readonly Panel _updateHost;  // Hinweisleiste oben im Inhalt, nur sichtbar bei neuer Version
        private readonly UpdateBar _updateBar;
        /// <summary>Neustart durch das Update-Skript (--nach-update): Ergebnis melden.</summary>
        public static bool AfterUpdate;
        /// <summary>Neustart nach dem Wechsel der Sprache („--neustart“): auf das Ende der alten Instanz warten.</summary>
        public static bool Relaunch;
        /// <summary>Versuchskennung aus „--nach-update &lt;Kennung&gt;“ (ab 1.73), sonst null: Ergebnis aus der Datei dieses Versuchs.</summary>
        public static string UpdateAttemptId;
        /// <summary>„--aktualisieren“: mit normalen Rechten neu gestartet, um das Update ohne weitere Rückfrage zu installieren.</summary>
        public static bool InstallNow;
        /// <summary>Prozess-ID der alten Instanz bei „--aktualisieren“; installiert wird erst nach ihrem bestätigten Ende.</summary>
        public static int InstallNowWaitFor;
        /// <summary>Startzeit der alten Instanz (FILETIME UTC) aus dem Updateauftrag: bindet das Warten auf ihr Ende an genau diesen Prozess.</summary>
        public static long InstallNowStart;
        /// <summary>Version und SHA-256 (klein) des Release aus dem Updateauftrag (ab 1.119): nur dieses wird ohne Rückfrage installiert.</summary>
        public static string ApprovedVersion, ApprovedSha256;
        private readonly System.Windows.Forms.Timer _navTimer = new System.Windows.Forms.Timer { Interval = 400 };
        private bool _navOpen;

        // Ansichten im selben Fenster (wie Sync Pilot): Zeitpläne, Verlauf und Steuerung per Handy erscheinen im
        // Inhaltsbereich statt als eigenes Fenster. Technisch das bisherige Fenster ohne Rahmen, eingebettet.
        private readonly Panel _viewHost, _viewBody;
        private readonly Label _viewTitle;
        private Panel _searchBar;
        private Form _view;
        private Action<DialogResult> _viewDone;
        private EventHandler _viewResize;

        private readonly bool _demo;
        private readonly Notifier _notifier;
        private readonly ModernTextBox _search;
        private string _filter = "";
        /// <summary>Geänderte LastIp/LastOnline, die noch gespeichert werden müssen (höchstens einmal pro Minute).</summary>
        private bool _dirty;
        private DateTime _lastSave = DateTime.Now;

        // Steuerung per Handy und Weiterlaufen im Infobereich
        private WebServer _web, _pendingWeb;
        private int _webGeneration;
        private string _webError;
        private bool _startHidden, _started, _exit, _trayHintShown;
        private ContextMenuStrip _trayMenu;

        [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
        private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, string lParam);

        /// <summary>
        /// demo = true: Beispieldaten für die Screenshots (kein Ping, kein Timer, nichts wird gespeichert).
        /// startHidden = true: nur im Infobereich starten (Autostart mit /hintergrund).
        /// </summary>
        public MainForm(DeviceStore store, bool demo = false, bool startHidden = false)
        {
            _store = store;
            DeviceRow.Units = store.RowSize;
            _demo = demo;
            _startHidden = startHidden && !demo;
            Theme.Refresh();
            Text = Ui.AppName;
            Icon = Ui.WindowIcon();
            BackColor = Ui.Back;
            Font = new Font("Segoe UI", 9.5f);
            KeyPreview = true;
            StartPosition = FormStartPosition.Manual;
            using (var g = CreateGraphics()) k = g.DpiX / 96f;

            // ---------- Kopf ----------
            _header = new HeaderPanel(Ui.AppName, L.T("Geräte im Netzwerk einschalten – per Weckpaket, Anstoßen oder IPMI"), k);
            var headButtons = new FlowLayoutPanel { AutoSize = true, WrapContents = false, BackColor = Ui.Back, Margin = Padding.Empty, Padding = Padding.Empty };
            var add = new ModernButton(L.T("Gerät hinzufügen"), MenuHelper.Add, true, k) { Margin = Padding.Empty };
            add.Click += (s, e) => ShowAddMenu(add);
            headButtons.Controls.Add(add);
            _header.SetRight(headButtons, RightInset);

            // ---------- Suche ----------
            var searchBar = _searchBar = new Panel { Dock = DockStyle.Top, Height = S(48), BackColor = Ui.Back };
            _search = new ModernTextBox(k) { Location = new Point(S(28), S(4)), Width = S(340) };
            _search.Box.HandleCreated += (s, e) => SendMessage(_search.Box.Handle, 0x1501 /* EM_SETCUEBANNER */, (IntPtr)1, L.T("Suchen: Name, IP, MAC oder Gruppe (Strg+F)"));
            _search.Box.TextChanged += (s, e) => { _filter = _search.Text.Trim(); BuildRows(); };
            _search.Box.KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Escape && _search.Text.Length > 0) { _search.Text = ""; e.Handled = true; e.SuppressKeyPress = true; }
            };
            searchBar.Controls.Add(_search);

            // ---------- Geräteliste ----------
            _list = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                FlowDirection = FlowDirection.TopDown,
                WrapContents = false,
                AutoScroll = true,
                BackColor = Ui.Back,
                Padding = new Padding(S(28), S(2), RightInset - S(14), S(8))
            };
            // schmale Bildlaufleiste wie in Windows 11 rechts im Rand; die Leiste von Windows liegt außerhalb
            _listHost = new SlimScrollHost(_list, k, S(14)) { Dock = DockStyle.Fill };
            // Geräteliste als eine Karte (ab 1.127, Regel „Listen in Karten“): Rahmen und runde Ecken malt die Liste
            // hinter den Zeilen, vom grauen Spaltenkopf (ListHead) bis zum Fuß (ListFoot) mit 4 × Skalierung Luft
            typeof(Control).GetProperty("DoubleBuffered", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
                .SetValue(_list, true, null);
            _list.Paint += PaintListCard;
            // nachholen, wenn die Liste verborgen aufgebaut wurde (andere Seite offen, Fenster im Infobereich)
            _listHost.VisibleChanged += (s, e) =>
            {
                if (_listHost.Visible && _rebuildOnShow && IsHandleCreated)
                    BeginInvoke(new Action(() => { if (_rebuildOnShow && _listHost.Visible) { _rebuildOnShow = false; BuildRows(); FitRows(); } }));
            };
            _list.Layout += (s, e) => _list.Invalidate();
            _listHost.Resize += (s, e) => FitRows();
            _list.ClientSizeChanged += (s, e) => FitRows();
            _list.MouseUp += (s, e) => { if (e.Button == MouseButtons.Right) ShowMainMenu(_list, e.Location); };

            // ---------- Knopfleiste ----------
            _bar = new Panel { Dock = DockStyle.Bottom, Height = S(68), BackColor = Ui.Back, Padding = new Padding(S(28), S(16), RightInset, S(16)) };
            var left = new FlowLayoutPanel { Dock = DockStyle.Left, AutoSize = true, WrapContents = false, BackColor = Ui.Back, Margin = Padding.Empty };
            _wakeAll = new ModernButton(L.T("Alle wecken"), MenuHelper.Wake, true, k);
            _wakeAll.Click += (s, e) => WakeAll();
            var refresh = new ModernButton(L.T("Status prüfen"), MenuHelper.Refresh, false, k);
            refresh.Click += (s, e) => CheckAll();
            _tip.SetToolTip(refresh, L.T("Status aller Geräte jetzt prüfen (F5)"));
            left.Controls.Add(_wakeAll);
            left.Controls.Add(refresh);
            _message = new InfoBar(k)
            {
                Dock = DockStyle.Fill,
                BackColor = Ui.Back,
                Padding = new Padding(S(12), 0, S(12), 0)
            };
            
            _bar.Controls.Add(_message);
            _bar.Controls.Add(left);
            // kein Knopf "Schließen" (wie Sync Pilot): Fenster schließen über das X, ganz beenden über "Beenden" in der Navigation

            // ---------- Navigation ----------
            _navSpacer = new Panel { Dock = DockStyle.Left, BackColor = Ui.Back };
            _nav = new Panel { BackColor = Ui.Back };
            _nav.Paint += (s, e) =>
            {
                // ausgeklappt über dem Inhalt: feine Trennlinie rechts
                if (_navOpen && !_store.NavPinned)
                    using (var p = new Pen(Ui.Border)) e.Graphics.DrawLine(p, _nav.Width - 1, 0, _nav.Width - 1, _nav.Height);
            };
            _navMenu = AddNav("", MenuHelper.Menu, () =>
            {
                if (_store.NavPinned) SetNavPinned(false);
                else { _navOpen = !_navOpen; ApplyNav(); }
            });
            _navMenu.AccessibleName = L.T("Navigation aus- bzw. einklappen");
            _tip.SetToolTip(_navMenu, L.T("Navigation aus- bzw. einklappen"));
            _navPin = AddNav("", MenuHelper.Pin, () => SetNavPinned(!_store.NavPinned));
            _navPin.IconOnly = true;
            _navDevices = AddNav(L.T("Geräte"), MenuHelper.Devices, () => { CloseNav(); if (ConfirmLeaveView()) CloseView(); });
            _navDevices.Selected = true;
            _navSchedules = AddNav(L.T("Zeitpläne"), MenuHelper.Clock, ShowSchedules);
            _navHistory = AddNav(L.T("Verlauf"), MenuHelper.History, () => ShowView(_navHistory, new HistoryForm(), null));
            _navRemote = AddNav(L.T("Steuerung per Handy"), MenuHelper.Phone, OpenRemoteSettings);
            // Einstellungen und übrige Funktionen (früher Knopf "…" oben rechts; auch per Rechtsklick in die freie
            // Fläche der Liste). Unten wie bei Sync Pilot: Einstellungen (Zahnrad), Beenden (Ein/Aus)
            _navMore = AddNav(L.T("Einstellungen"), MenuHelper.Settings, ShowSettings);
            // komplett beenden (sonst schließt das X nur das Fenster und das Programm läuft im Infobereich weiter)
            _navQuit = AddNav(L.T("Beenden"), MenuHelper.Power, () => { CloseNav(); ExitProgram(); });
            _navQuit.AccessibleName = L.T("Wake on LAN beenden");
            _nav.Resize += (s, e) => LayoutNav();
            _navTimer.Tick += (s, e) =>
            {
                // ausgeklappt, nicht angepinnt: wieder einklappen, sobald die Maus die Navigation verlässt
                if (!_navOpen || _store.NavPinned || _nav.Capture || !Visible) return;
                if (!_nav.RectangleToScreen(_nav.ClientRectangle).Contains(Cursor.Position)) { _navOpen = false; ApplyNav(); }
            };
            _navTimer.Start();
            // nicht angepinnt: Verweilt die Maus ca. 400 ms auf der eingeklappten Navigation, klappt sie aus (wie ☰, über dem
            // Inhalt); kurzes Überfahren löst nichts aus. Einklappen übernimmt _navTimer. Referenz: Dock Pilot.
            _navHover.Tick += (s, e) =>
            {
                _navHover.Stop();
                if (_store.NavPinned || _navOpen || !Visible || !OverNav()) return;
                _navOpen = true;
                ApplyNav();
            };
            HookNavHover(_nav);
            _footer = new SignatureFooter(k);

            // ---------- Update-Hinweis (wie Fensterpositionen) ----------
            _updateBar = new UpdateBar(k) { Dock = DockStyle.Fill };
            _updateBar.Install.Click += async (s, e) => await InstallUpdate();
            _updateBar.Page.Click += (s, e) => OpenReleasePage();
            _updateBar.Later.Click += (s, e) => ShowUpdateBar(false);
            _updateHost = new Panel { Dock = DockStyle.Top, Height = S(64), BackColor = Ui.Back, Padding = new Padding(S(28), S(10), RightInset, S(2)), Visible = false };
            _updateHost.Controls.Add(_updateBar);

            // Andockreihenfolge: Kopf und Fußzeile über die volle Breite, dann Navigation, dann Suche, Knopfleiste und Liste
            // ---------- Ansicht im Inhaltsbereich (statt eigener Fenster) ----------
            _viewTitle = new Label
            {
                Dock = DockStyle.Top,
                Height = S(56),
                Font = new Font("Segoe UI Semibold", 20f),
                ForeColor = Ui.Text,
                BackColor = Ui.Back,
                TextAlign = ContentAlignment.MiddleLeft,
                UseMnemonic = false
            };
            _viewBody = new Panel { Dock = DockStyle.Fill, BackColor = Ui.Back, AutoScroll = true };
            _viewHost = new Panel { Dock = DockStyle.Fill, BackColor = Ui.Back, Visible = false, Padding = new Padding(S(4), S(4), RightInset - S(24), S(4)) };
            _viewHost.Controls.Add(_viewBody);
            _viewHost.Controls.Add(_viewTitle);
            // die eingebetteten Fenster haben selbst 24 Rand: Überschrift und Inhalt beginnen so beide bei 28
            _viewTitle.Padding = new Padding(S(24), 0, 0, 0);

            Controls.Add(_viewHost);
            Controls.Add(_listHost);
            Controls.Add(_bar);
            Controls.Add(searchBar);
            Controls.Add(_updateHost);
            Controls.Add(_navSpacer);
            Controls.Add(_footer);
            Controls.Add(_header);
            Controls.Add(_nav); // nicht angedockt: liegt ausgeklappt über dem Inhalt
            _nav.BringToFront();
            Resize += (s, e) => ApplyNav();
            _footer.LocationChanged += (s, e) => ApplyNav();
            _header.SizeChanged += (s, e) => ApplyNav();
            ApplyNav();

            // ---------- Fenstergröße ----------
            MinimumSize = new Size(S(860), S(520));
            // ab Layout 2 größer (Schalter "Alle wecken" in jeder Zeile); kleinere gespeicherte Größe aus älteren Versionen verwerfen.
            // Layout 3: Navigation links – gespeicherte Breite aus Layout 2 um die Navigation verbreitern.
            bool keep = _store.LayoutVersion >= 2 && _store.WindowWidth > 0 && _store.WindowHeight > 0;
            int w = keep ? _store.WindowWidth + (_store.LayoutVersion < 3 ? S(230) : 0) : S(1260);
            int h = keep ? _store.WindowHeight : S(820);
            // Layout 4 (ab 1.90): bis 1.89 wuchs das Fenster mit jedem Update um die Hinweisleiste und blieb so gespeichert –
            // einmalig höchstens auf die Standardhöhe zurücksetzen (eine kleinere gespeicherte Höhe bleibt)
            if (keep && _store.LayoutVersion < 4) h = Math.Min(h, S(820));
            // Größe skalierungsunabhängig: bei anderer Anzeigeskalierung als beim Speichern umrechnen
            if (keep && _store.WindowScale > 0 && _store.WindowScale != ScalePercent)
            {
                w = (int)Math.Round(w * (double)ScalePercent / _store.WindowScale);
                h = (int)Math.Round(h * (double)ScalePercent / _store.WindowScale);
            }
            // immer mittig – auf dem Bildschirm, auf dem das Fenster zuletzt war; fehlt er (oder beim ersten Start):
            // auf dem Bildschirm mit dem Mauszeiger (globale Vorgabe „Fenstergröße und -position“)
            Screen screen = Screen.FromPoint(Cursor.Position);
            if (!_demo && !string.IsNullOrEmpty(_store.WindowScreen))
                foreach (var sc in Screen.AllScreens)
                    if (string.Equals(sc.DeviceName, _store.WindowScreen, StringComparison.OrdinalIgnoreCase)) { screen = sc; break; }
            var wa = screen.WorkingArea;
            Size = new Size(Math.Max(MinimumSize.Width, Math.Min(w, wa.Width)), Math.Max(MinimumSize.Height, Math.Min(h, wa.Height)));
            Location = new Point(wa.X + (wa.Width - Width) / 2, wa.Y + (wa.Height - Height) / 2);
            // „Fensterposition merken“: an der gespeicherten Stelle (relativ zum Bildschirm), ganz im Arbeitsbereich gehalten;
            // nur wenn der gespeicherte Bildschirm noch da ist, sonst mittig wie oben
            if (!_demo && keep && _store.WindowRememberPosition && screen.DeviceName == _store.WindowScreen)
            {
                double f = _store.WindowScale > 0 ? (double)ScalePercent / _store.WindowScale : 1;
                int x = wa.X + (int)Math.Round(_store.WindowX * f), y = wa.Y + (int)Math.Round(_store.WindowY * f);
                x = Math.Max(wa.Left, Math.Min(x, wa.Right - Width));
                y = Math.Max(wa.Top, Math.Min(y, wa.Bottom - Height));
                Location = new Point(x, y);
            }
            if (!_demo && keep && _store.WindowMaximized) WindowState = FormWindowState.Maximized;
            // auch beim Ziehen speichern (kurz danach), damit nach einem Absturz nicht die alte Größe zurückkommt
            _sizeSave.Tick += (s, e) => { _sizeSave.Stop(); SaveWindowSize(); };
            ResizeEnd += (s, e) => { if (!_demo) { _sizeSave.Stop(); _sizeSave.Start(); } };
            SizeChanged += (s, e) =>
            {
                if (_demo || !IsHandleCreated || WindowState == _lastState) return;
                _lastState = WindowState; // Maximieren/Wiederherstellen
                if (WindowState != FormWindowState.Minimized) { _sizeSave.Stop(); _sizeSave.Start(); }
            };

            if (!_demo)
            {
                _notifier = new Notifier();
                // Linksklick (auch Doppelklick) auf das Symbol = "Öffnen", Rechtsklick = Menü (für alle Programme gleich)
                _notifier.Clicked += (s, e) => ShowFromTray();
                _notifier.BalloonClicked += (s, e) =>
                {
                    ShowFromTray();
                    // Klick auf die Meldung "Update verfügbar" startet das Update (mit Rückfrage)
                    if (_updateBalloon && _update != null) { _updateBalloon = false; Post(() => { var t = InstallUpdate(); }); }
                    else _updateBalloon = false;
                };
                AboutDialog.Updates = MakeUpdateHooks(); // Info-Fenster: Stand, "Jetzt prüfen", automatisch prüfen
            }
            BuildRows();
            _timer.Tick += (s, e) => Tick();
            if (!_demo) Shown += (s, e) => StartUp();
            Theme.Apply(this);
        }

        /// <summary>Start mit /hintergrund: Fenster gar nicht erst anzeigen, nur das Symbol im Infobereich.</summary>
        protected override void SetVisibleCore(bool value)
        {
            if (_startHidden)
            {
                _startHidden = false;
                if (!IsHandleCreated) CreateHandle();
                value = false;
                BeginInvoke(new Action(StartUp));
            }
            base.SetVisibleCore(value);
        }

        /// <summary>Einmal nach dem Start: Statusprüfung, Zeitpläne, Handy-Steuerung, Infobereich.</summary>
        private void StartUp()
        {
            if (_started) return;
            _started = true;
            _timer.Start();
            Tick();
            if (_store.Problem != null)
                SetMessage(L.T("Die Geräteliste wurde nicht gelesen – bis zum Neustart wird nichts gespeichert."), Ui.Yellow);
            else RepairSchedules(); // ohne geladene Einstellungen nichts außerhalb der Datei ändern
            if (_store.Problem == null && Autostart.Repair()) History.Add("Autostart", L.De("auf neuen Programmpfad umgestellt ({0})", Application.StartupPath));
            StartRemote();
            UpdateTray();
            StartUpdateTimer();
            // Zweiter Programmstart (z. B. Verknüpfung) holt dieses Fenster aus dem Infobereich
            if (Program.ShowSignal != null)
                ThreadPool.RegisterWaitForSingleObject(Program.ShowSignal, (st, timeout) => Post(ShowFromTray), null, -1, false);
        }

        private int S(float v) { return (int)Math.Round(v * k); }

        /// <summary>
        /// Einheitlicher rechter Rand des Inhalts (Kopf-Knopf, Hinweisleiste, Zeilen, Knopfleiste):
        /// 28 plus die Breite der senkrechten Bildlaufleiste, die rechts in der Liste ihren festen Platz hat.
        /// </summary>
        private int RightInset { get { return S(28) + SystemInformation.VerticalScrollBarWidth; } }

        // ================================================================== Navigation

        private readonly System.Windows.Forms.Timer _navHover = new System.Windows.Forms.Timer { Interval = 400 };

        private bool OverNav() { return _nav.RectangleToScreen(_nav.ClientRectangle).Contains(Cursor.Position); }

        private void HookNavHover(Control c)
        {
            c.MouseEnter += (s, e) => { if (!_store.NavPinned && !_navOpen && !_navHover.Enabled) _navHover.Start(); };
            c.MouseLeave += (s, e) => { if (!OverNav()) _navHover.Stop(); }; // Wechsel zwischen den Einträgen zählt nicht als Verlassen
            foreach (Control child in c.Controls) HookNavHover(child);
        }

        private NavButton AddNav(string text, char glyph, Action click)
        {
            var b = new NavButton(text, glyph, k);
            b.Click += (s, e) => click();
            _nav.Controls.Add(b);
            return b;
        }

        /// <summary>Ausgeklappte (nicht angepinnte) Navigation nach einer Auswahl wieder einklappen.</summary>
        private void CloseNav()
        {
            if (!_store.NavPinned && _navOpen) { _navOpen = false; ApplyNav(); }
        }

        // ================================================================== Ansichten im selben Fenster

        /// <summary>
        /// Zeigt ein bisheriges Dialogfenster als Ansicht im Inhaltsbereich (ohne Rahmen, eingebettet).
        /// "Schließen", "Abbrechen" bzw. "Speichern" des Fensters führen zurück zur Geräteliste; done erhält das Ergebnis.
        /// </summary>
        private void ShowView(NavButton item, Form f, Action<DialogResult> done, string title = null)
        {
            if (title == null) title = item.Text;
            CloseNav();
            if (_view != null && _viewTitle.Tag == item && _viewTitle.Text == title) { f.Dispose(); return; } // schon offen
            if (!ConfirmLeaveView()) { f.Dispose(); return; } // ungespeicherte Änderungen: auf der Seite bleiben
            CloseView();
            if (!Visible) ShowFromTray();

            var size = f.ClientSize;
            // Verlauf und anpassbare Ansichten (Steuerung per Handy) füllen den Bereich; feste Fenster behalten ihre Größe
            bool fill = !(f is FixedForm) || f is IViewLayout || f is IFillView;
            f.TopLevel = false;
            f.FormBorderStyle = FormBorderStyle.None;
            f.ShowInTaskbar = false;
            f.ClientSize = size;
            if (fill) f.Dock = DockStyle.Fill;
            else f.Location = new Point(0, 0);
            // Knöpfe mit DialogResult schließen ein eingebettetes Fenster nicht von selbst
            foreach (var b in AllButtons(f))
            {
                var button = b;
                if (button.DialogResult != DialogResult.None)
                    button.Click += (s, e) => { f.DialogResult = button.DialogResult; BeginInvoke(new Action(f.Close)); };
            }
            f.FormClosed += (s, e) => BeginInvoke(new Action(() => EndView(f)));

            _view = f;
            _viewDone = done;
            _viewTitle.Text = title;
            _viewTitle.Tag = item;
            foreach (var n in new[] { _navDevices, _navSchedules, _navHistory, _navRemote, _navMore }) n.Selected = n == item;

            _listHost.Visible = false;
            _searchBar.Visible = false;
            _bar.Visible = false;
            _viewBody.Controls.Add(f);
            _viewHost.Visible = true;
            _viewHost.BringToFront();
            _nav.BringToFront();
            f.Show();
            var adaptive = f as IViewLayout;
            if (adaptive != null)
            {
                // an die Breite anpassen (z. B. Karten untereinander); das Fenster scrollt selbst, nur senkrecht
                f.AutoScroll = true;
                f.AutoScrollMargin = new Size(0, S(24));
                Theme.DarkScroll(f); // Theme.Apply der Seite lief vor AutoScroll: Leiste sonst hell
                _viewResize = (s, e) =>
                {
                    if (_view != f || f.IsDisposed) return;
                    // Positionen gelten in einem gescrollten Fenster relativ zur Ansicht: erst nach oben, dann zurück
                    int y = -f.AutoScrollPosition.Y;
                    f.AutoScrollPosition = new Point(0, 0);
                    f.SuspendLayout();
                    adaptive.Arrange(f.ClientSize.Width);
                    f.ResumeLayout(true);
                    f.AutoScrollPosition = new Point(0, y);
                };
                f.ClientSizeChanged += _viewResize;
                _viewResize(this, EventArgs.Empty);
            }
            f.Focus();
            // Stand für die Rückfrage merken, wenn die Seite fertig aufgebaut ist
            var tracked = f as IHasChanges;
            if (tracked != null) BeginInvoke(new Action(() => { if (_view == f && !f.IsDisposed) tracked.ResetChanges(); }));
        }

        /// <summary>
        /// Vor dem Verlassen einer Seite mit ungespeicherten Änderungen nachfragen (globale Vorgabe).
        /// true = verlassen (keine Änderungen oder „Ja“), false = auf der Seite bleiben.
        /// </summary>
        private bool ConfirmLeaveView()
        {
            var tracked = _view as IHasChanges;
            if (tracked == null || _view.IsDisposed || !tracked.HasChanges) return true;
            if (!Visible) ShowFromTray();
            return MessageBox.Show(this, L.F("Die Änderungen auf der Seite „{0}“ sind noch nicht gespeichert.\r\n\r\nÄnderungen verwerfen?", _viewTitle.Text),
                Ui.AppName, MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) == DialogResult.Yes;
        }

        private static IEnumerable<Button> AllButtons(Control c)
        {
            foreach (Control child in c.Controls)
            {
                var b = child as Button;
                if (b != null) yield return b;
                foreach (var inner in AllButtons(child)) yield return inner;
            }
        }

        /// <summary>Offene Ansicht schließen (wie "Abbrechen") und zur Geräteliste zurück.</summary>
        private void CloseView()
        {
            var f = _view;
            if (f == null) return;
            _closingForNav = true; // eine andere Seite wird geöffnet: Rücksprünge (z. B. zur Zeitplan-Liste) entfallen
            try
            {
                f.DialogResult = DialogResult.Cancel;
                f.Close();
                EndView(f);
            }
            finally { _closingForNav = false; }
        }

        private bool _closingForNav;

        private void EndView(Form f)
        {
            if (_view != f) return;
            var done = _viewDone;
            var result = f.DialogResult;
            _view = null;
            _viewDone = null;
            if (_viewResize != null) { f.ClientSizeChanged -= _viewResize; _viewResize = null; }
            _viewTitle.Tag = null;
            _viewBody.Controls.Remove(f);
            if (!f.IsDisposed) f.Dispose();
            _viewHost.Visible = false;
            _bar.Visible = true;
            _searchBar.Visible = true;
            _listHost.Visible = true;
            foreach (var n in new[] { _navSchedules, _navHistory, _navRemote }) n.Selected = false;
            _navDevices.Selected = true;
            _nav.BringToFront();
            FitRows();
            if (done != null) done(result);
        }

        private void SetNavPinned(bool pinned)
        {
            _store.NavPinned = pinned;
            try { _store.Save(); } catch { }
            _navOpen = pinned;
            ApplyNav();
        }

        private void ApplyNav()
        {
            if (_nav == null || _footer == null || _header == null) return;
            bool pinned = _store.NavPinned;
            bool open = pinned || _navOpen;
            int full = S(230), compact = S(68);
            if (_navSpacer.Width != (pinned ? full : compact))
            {
                _navSpacer.Width = pinned ? full : compact;
                FitRows();
            }
            int top = _header.Bottom, h = Math.Max(0, _footer.Top - _header.Bottom);
            _nav.SetBounds(0, top, open ? full : compact, h);
            _nav.BringToFront();
            _navPin.Visible = open;
            _navPin.Glyph = pinned ? MenuHelper.Unpin : MenuHelper.Pin;
            string pinText = pinned ? L.T("Navigation lösen (einklappbar)") : L.T("Navigation anpinnen");
            _navPin.AccessibleName = pinText;
            _tip.SetToolTip(_navPin, pinText);
            _nav.Invalidate();
            _navPin.Invalidate();
            LayoutNav();
        }

        private void LayoutNav()
        {
            if (_navQuit == null) return;
            int x = S(10), w = _nav.Width - S(20), h = _navDevices.Height;
            int y = S(4);
            _navMenu.SetBounds(x, y, S(48), h);
            _navPin.SetBounds(_nav.Width - S(10) - S(36), y + (h - S(36)) / 2, S(36), S(36));
            y += h + S(10);
            foreach (var b in new[] { _navDevices, _navSchedules, _navHistory, _navRemote })
            {
                b.SetBounds(x, y, w, h);
                y += h + S(4);
            }
            int bottom = _nav.Height - S(14);
            // "Beenden" immer unter "Einstellungen" (einheitlich in allen Programmen, auch wenn das X schon beendet)
            _navQuit.SetBounds(x, bottom - h, w, h);
            bottom -= h + S(4);
            _navMore.SetBounds(x, bottom - h, w, h);
        }

        // ================================================================== Update-Prüfung (wie Fensterpositionen wiederherstellen)

        private void StartUpdateTimer()
        {
            if (AfterUpdate)
            {
                // Neustart durch das Update-Skript: Ergebnis melden
                string result = UpdateCheck.LastResult(UpdateAttemptId);
                if (result != null && result.StartsWith("OK"))
                {
                    string v = Ui.ShortVersion(result.Substring(2).Trim());
                    SetMessage(L.F("Update auf Version {0} installiert.", v), Ui.Green);
                    // im Infobereich gestartet (automatisches Update bei geschlossenem Fenster): kurze Meldung dort
                    if (!Visible && _notifier != null) _notifier.Show(Ui.AppName, L.F("Update auf Version {0} installiert.", v), ToolTipIcon.Info);
                    History.Add("Wake on LAN", L.De("Update auf Version {0} installiert", v));
                }
                else if (result != null && result.StartsWith("ZURUECK"))
                {
                    SetMessage(L.T("Vorherige Version wiederhergestellt – das Update kann jetzt erneut installiert werden."), Ui.Green);
                    if (!Visible && _notifier != null) _notifier.Show(Ui.AppName, L.T("Vorherige Version wiederhergestellt."), ToolTipIcon.Info);
                    History.Add("Wake on LAN", "Vorherige Version wiederhergestellt");
                }
                else if (result != null)
                {
                    // kurze, verständliche Meldung ohne Pfade und Technik; der Originaltext steht im Verlauf
                    History.Add("Wake on LAN", L.De("Update nicht installiert: {0}", result));
                    SetMessage(L.T("Update nicht installiert – die bisherige Version läuft weiter. Einzelheiten stehen im Verlauf."), Ui.Red);
                    if (!Visible && _notifier != null) _notifier.Show(Ui.AppName, L.T("Update nicht installiert – die bisherige Version läuft weiter."), ToolTipIcon.Warning);
                }
            }
            // „--aktualisieren“: gleich prüfen und installieren (ohne neue Rückfrage); Fehler werden gemeldet
            if (InstallNow && !_demo && !UpdateCheck.IsElevated)
                Post(async () =>
                {
                    try { await RunInstallOrder(); }
                    finally
                    {
                        // Auftrag erledigt, ohne dass installiert wurde (kein Update mehr, anderes Release abgelehnt,
                        // Installation gescheitert, alte Instanz nicht beendet): Merker zurücksetzen (ab 1.139, Regel vom
                        // 13.12.2026, Referenz RDP Pilot 1.74)
                        ClearInstallOrder();
                    }
                    // danach die übliche Prüfung nach dem Start (ohne 20-Stunden-Sperre); nicht, wenn das Programm für das
                    // Update gerade beendet wird
                    if (!_exit && !_installing && !IsDisposed) await CheckForUpdates(false, true);
                });
            else if (InstallNow)
                ClearInstallOrder(); // erhöht gestartet oder Demo: der Auftrag gilt nicht, der Merker darf nicht stehen bleiben
            // still kurz nach jedem Start (ca. 15 s, auch wenn das Programm nur im Infobereich startet), beim Start ohne
            // die 20-Stunden-Sperre; danach alle 6 Stunden nachsehen, ob die Prüfung fällig ist (läuft oft tagelang im Infobereich)
            bool atStart = true;
            _updateTimer.Tick += async (s, e) =>
            {
                _updateTimer.Interval = 6 * 3600000;
                bool first = atStart;
                atStart = false;
                await CheckForUpdates(false, first);
            };
            _updateTimer.Start();
        }

        /// <summary>Updateauftrag aus „--aktualisieren“ ausführen: Ende der alten Instanz abwarten, prüfen und nur genau
        /// das zugestimmte Release ohne Rückfrage installieren.</summary>
        private async Task RunInstallOrder()
        {
            // erst nach dem bestätigten Ende der alten Instanz installieren (Befund P3 aus Fensterpositionen
            // wiederherstellen 2.73, Referenz 2.74: WaitForOldInstance); sonst melden und nichts tun
            int old = InstallNowWaitFor;
            long oldStart = InstallNowStart;
            string waitProblem = await Task.Run(() => WaitForOldInstance(old, oldStart, 10000));
            if (waitProblem != null)
            {
                History.Add("Wake on LAN", L.De("Update nicht installiert: {0}", waitProblem));
                MessageBox.Show(this, L.F("Update nicht installiert – {0}\r\n\r\nBitte Wake on LAN vollständig beenden, neu starten und dann aktualisieren.", waitProblem),
                    "Update", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            await CheckForUpdates(true);
            if (_update == null || !UpdateCheck.CanInstall(_update)) return;
            // ohne Rückfrage nur genau das Release aus dem Auftrag (Version und SHA-256 aus dem signierten Manifest);
            // ist inzwischen ein anderes da, erneut fragen (ab 1.119, Referenz Dock Pilot 1.97)
            if (string.Equals(_update.Version, ApprovedVersion, StringComparison.Ordinal)
                && string.Equals(_update.Sha256, ApprovedSha256, StringComparison.OrdinalIgnoreCase))
            {
                await InstallUpdate(true, true);
                return;
            }
            History.Add("Wake on LAN", L.De("Gefundenes Update {0} entspricht nicht dem Updateauftrag ({1}) – erneut gefragt", _update.Version, ApprovedVersion ?? "?"));
            if (!Visible) ShowFromTray();
            await InstallUpdate(false, true);
        }

        private UpdateHooks MakeUpdateHooks()
        {
            return new UpdateHooks
            {
                Status = UpdateState,
                Auto = () => _store.UpdateCheck,
                SetAuto = on =>
                {
                    _store.UpdateCheck = on;
                    try { _store.Save(); } catch { }
                },
                CheckNow = () => CheckForUpdates(true),
                AutoInstall = () => _store.UpdateAutoInstall,
                SetAutoInstall = on =>
                {
                    _store.UpdateAutoInstall = on;
                    try { _store.Save(); } catch { }
                    if (on && _update != null) TryAutoUpdate(); // schon eine neue Version bekannt: gleich versuchen
                },
                CanInstall = () => UpdateCheck.CanInstall(_update) || (_update != null && UpdateCheck.RepairPending) || (!InstallNow && UpdateCheck.OnlyElevationBlocks(_update)),
                Install = () => Post(() => { var t = InstallUpdate(); }), // erst nach dem Schließen des Info-Fensters
                OpenPage = OpenReleasePage
            };
        }

        /// <summary>Stand für das Info-Fenster: Symbol, Überschrift und zweite Zeile.</summary>
        private UpdateStatus UpdateState()
        {
            string last = _store.UpdateLast == DateTime.MinValue ? "" : L.F("Zuletzt geprüft {0}", L.Date(_store.UpdateLast));
            // Fehler (auch beim automatischen Installieren) vor „Version x verfügbar“: Kurzmeldung mit „Details“
            if (_updateError != null && _updateError.Kind == UpdateKind.Failed) return _updateError;
            if (_update != null && _update.Problem != null)
                return new UpdateStatus(UpdateKind.Available, L.F("Version {0} verfügbar", Ui.ShortVersion(_update.Version)), _update.Problem) { More = _update.ProblemDetail ?? "" };
            if (_update != null) return new UpdateStatus(UpdateKind.Available, L.F("Version {0} verfügbar", Ui.ShortVersion(_update.Version)), last);
            if (_updateError != null) return _updateError;
            if (_store.UpdateLast == DateTime.MinValue) return new UpdateStatus(UpdateKind.Unknown, L.T("Noch nicht geprüft"), "");
            return new UpdateStatus(UpdateKind.Current, L.T("Aktuell"), last);
        }

        /// <summary>Merker des Updateauftrags (über die Named Pipe) zurücksetzen; danach gilt wieder der normale Update-Ablauf,
        /// auch der Neustart mit normalen Rechten (!InstallNow &amp;&amp; OnlyElevationBlocks).</summary>
        private static void ClearInstallOrder()
        {
            InstallNow = false;
            InstallNowWaitFor = 0;
            InstallNowStart = 0;
            ApprovedVersion = null;
            ApprovedSha256 = null;
        }

        private Task<UpdateStatus> CheckForUpdates(bool manual) { return CheckForUpdates(manual, false); }

        /// <summary>
        /// Neueste Version auf GitHub abfragen. Automatisch (manual = false) still: beim Start (atStart) immer,
        /// die Nachprüfung alle 6 Stunden höchstens alle 20 Stunden. Fehler stehen nur im Info-Fenster.
        /// </summary>
        private async Task<UpdateStatus> CheckForUpdates(bool manual, bool atStart)
        {
            if (_demo || _updateRunning) return UpdateState();
            // Einstellungen nicht geladen: ob die automatische Prüfung gewünscht ist, ist unbekannt – nur von Hand
            if (!manual && _store.Problem != null) return UpdateState();
            if (!manual && (!_store.UpdateCheck || (!atStart && (DateTime.Now - _store.UpdateLast).TotalHours < 20))) return UpdateState();
            _updateRunning = true;
            try
            {
                // Reste unterbrochener Updates, bei denen nichts zurückzusetzen ist, still aufräumen (nur unter der Sperre)
                var release = await Task.Run(() => { UpdateCheck.QuietCleanup(); return UpdateCheck.Latest(); });
                _updateError = null;
                _store.UpdateLast = DateTime.Now;
                try { _store.Save(); } catch { }
                if (UpdateCheck.IsNewer(release.Version))
                {
                    bool fresh = _update == null || _update.Version != release.Version;
                    _update = release;
                    ShowUpdateBar(true);
                    // „Automatisch aktualisieren“: ohne Rückfrage installieren, sobald nichts mehr läuft (nicht bei „Jetzt prüfen“)
                    if (_store.UpdateAutoInstall && !manual && (UpdateCheck.CanInstall(release) || (!InstallNow && UpdateCheck.OnlyElevationBlocks(release))))
                    {
                        Post(TryAutoUpdate);
                        return UpdateState();
                    }
                    // im Infobereich: einmal je Version und Programmstart melden; Klick startet das Update
                    if ((fresh || !_updateBalloonShown) && !manual && !Visible && _notifier != null)
                    {
                        _updateBalloon = true;
                        _updateBalloonShown = true;
                        _notifier.Show(L.T("Update verfügbar"), L.F("Wake on LAN {0} ist verfügbar (installiert: {1}). Klicken zum Aktualisieren.", Ui.ShortVersion(release.Version), Ui.DisplayVersion), ToolTipIcon.Info);
                    }
                }
                else
                {
                    _update = null;
                    ShowUpdateBar(false);
                    // keine Meldung im Hauptfenster: der Stand steht im Info-Fenster, dort wurde geprüft
                }
            }
            catch (Exception ex)
            {
                var st = UpdateStatus.FromError(ex);
                if (st.Kind != UpdateKind.Failed)
                {
                    // „Nur Vorabversionen“ ist kein Fehler: gilt als geprüft
                    _update = null;
                    _updateError = st;
                    _store.UpdateLast = DateTime.Now;
                    try { _store.Save(); } catch { }
                }
                else _updateError = st; // Fehler nur im Info-Fenster, keine Meldung (auch bei der automatischen Prüfung)
            }
            finally { _updateRunning = false; }
            return UpdateState();
        }

        private void ShowUpdateBar(bool show)
        {
            show = show && _update != null;
            if (show)
            {
                _updateBar.Text = L.F("Neue Version {0} verfügbar – installiert ist {1}.", Ui.ShortVersion(_update.Version), Ui.DisplayVersion);
                string blocker = UpdateCheck.InstallBlocker();
                if (blocker == null && _update.Problem != null)
                    blocker = L.T("Wake on LAN installiert dieses Update nicht: ") + _update.Problem + " " + _update.ProblemDetail + L.T(" Die Release-Seite ist trotzdem erreichbar.");
                // nicht abgeschlossenes Update: „Jetzt aktualisieren“ bietet die Wiederherstellung an
                bool repair = blocker == UpdateCheck.PendingText;
                bool restart = !InstallNow && UpdateCheck.OnlyElevationBlocks(_update);
                _updateBar.Install.Enabled = UpdateCheck.CanInstall(_update) || repair || restart;
                if (repair) blocker += L.T(" Ein Klick stellt die vorherige Version wieder her.");
                if (restart) blocker = L.T("Wake on LAN läuft mit Administratorrechten: Ein Klick startet es mit normalen Rechten neu und installiert dann das Update.");
                _tip.SetToolTip(_updateBar.Install, blocker ?? (string.IsNullOrEmpty(_update.ZipUrl) ? L.T("Im Release ist keine passende ZIP-Datei.") :
                    L.T("ZIP herunterladen, Programm beenden, EXE und Liesmich ersetzen und neu starten.\r\nGeräteliste, Zeitpläne und Einstellungen bleiben erhalten.")));
                _tip.SetToolTip(_updateBar, string.IsNullOrEmpty(_update.Notes) ? L.T("Die Änderungen stehen auf der Release-Seite.") : L.T("Änderungen:") + "\r\n" + _update.Notes);
            }
            if (show == _updateHost.Visible) return;
            _updateHost.Visible = show;
            // Fenster um die Leiste vergrößern, soweit der Bildschirm reicht (globale Vorgabe), und beim Ausblenden
            // um genau diesen Betrag wieder verkleinern; sonst wuchs das Fenster mit jedem Update, weil die Größe gespeichert wird
            if (show && WindowState == FormWindowState.Normal)
            {
                var wa = Screen.FromControl(this).WorkingArea;
                int grow = Math.Min(_updateHost.Height, wa.Bottom - Bottom);
                if (grow > 0) { Height += grow; _barGrow = grow; }
            }
            else if (!show && _barGrow > 0)
            {
                if (WindowState == FormWindowState.Normal) Height = Math.Max(MinimumSize.Height, Height - _barGrow);
                _barGrow = 0;
            }
        }

        /// <summary>Um so viel ist das Fenster für die Hinweisleiste gewachsen (zählt nicht zur gespeicherten Größe).</summary>
        private int _barGrow;

        private void OpenReleasePage()
        {
            Ui.Open(_update != null && !string.IsNullOrEmpty(_update.Url) ? _update.Url : UpdateCheck.ReleasesPage);
        }

        private readonly System.Windows.Forms.Timer _autoUpdateRetry = new System.Windows.Forms.Timer { Interval = 5 * 60 * 1000 };
        private bool _autoUpdateHooked;

        /// <summary>
        /// Beschäftigt: ein Gerät wird gerade geweckt, die offene Seite hat ungespeicherte Änderungen oder ein Dialog ist offen.
        /// Dann nicht automatisch aktualisieren (Neustart würde stören).
        /// </summary>
        private bool BusyForUpdate()
        {
            if (_rows.Any(r => r.WakeStart.HasValue)) return true;
            var tracked = _view as IHasChanges;
            if (tracked != null && !_view.IsDisposed && tracked.HasChanges) return true;
            foreach (Form f in Application.OpenForms)
                if (f.Visible && f.Modal) return true;
            return false;
        }

        // Hintergrundarbeit vor dem Beenden (Regel vom 29.11.2026, Vorbild Sync Pilot 1.113): Ab der Bestätigung des Updates
        // startet kein neues Wecken oder Herunterfahren mehr (auch nicht per Handy); laufende Vorgänge werden vor dem Download
        // abgewartet und unmittelbar vor dem Start des Update-Skripts noch einmal geprüft.
        private bool _updateGate;
        private int _ops; // laufende Weck- und Herunterfahr-Vorgänge (Interlocked)
        private static string GateText { get { return L.T("Wake on LAN wird gerade aktualisiert – bitte in einer Minute erneut versuchen."); } }
        private const int DrainTimeout = 5 * 60 * 1000;

        /// <summary>Läuft noch etwas, das ein Beenden unterbrechen würde? null = nein, sonst der Grund (auch aus dem Hintergrund-Thread).</summary>
        private string RunningWork()
        {
            if (Volatile.Read(ref _ops) > 0) return L.T("Es läuft noch ein Wecken oder Herunterfahren.");
            if (UpdateCheck.OtherInstanceRunning()) return L.T("Wake on LAN läuft noch in einem Zeitplan bzw. über die Kommandozeile.");
            return null;
        }

        /// <summary>Grund aus RunningWork für den Verlauf auf Deutsch (der Verlauf bleibt immer deutsch).</summary>
        internal static string WorkGerman(string still)
        {
            if (still == L.T("Es läuft noch ein Wecken oder Herunterfahren.")) return "Es läuft noch ein Wecken oder Herunterfahren.";
            if (still == L.T("Wake on LAN läuft noch in einem Zeitplan bzw. über die Kommandozeile.")) return "Wake on LAN läuft noch in einem Zeitplan bzw. über die Kommandozeile.";
            return still;
        }

        /// <summary>Wartet, bis nichts mehr läuft (höchstens timeout ms). null = frei, sonst der Grund.</summary>
        private async Task<string> DrainForUpdate(int timeout)
        {
            var timer = System.Diagnostics.Stopwatch.StartNew();
            while (true)
            {
                string still = await Task.Run(() => RunningWork());
                if (still == null) return null;
                if (timer.ElapsedMilliseconds >= timeout) return still;
                await Task.Delay(500);
            }
        }

        /// <summary>Automatisches Update später erneut versuchen (alle 5 Minuten).</summary>
        private void RetryAutoUpdateLater()
        {
            if (!_autoUpdateHooked)
            {
                _autoUpdateHooked = true;
                _autoUpdateRetry.Tick += (s, e) => { _autoUpdateRetry.Stop(); TryAutoUpdate(); };
            }
            _autoUpdateRetry.Stop();
            _autoUpdateRetry.Start();
        }

        /// <summary>
        /// Läuft Wake on LAN mit Administratorrechten: Sperre setzen, laufende Vorgänge abwarten und mit normalen Rechten
        /// neu starten (die neue Instanz installiert). true = neu gestartet (jetzt beenden), false = Neustart gescheitert,
        /// null = verschoben, weil noch etwas läuft (bereits gemeldet). Außer bei true ist die Sperre wieder offen.
        /// </summary>
        private async Task<bool?> RestartForUpdate(bool automatic)
        {
            _updateGate = true;
            if (RunningWork() != null) SetMessage(L.T("Update: warte auf laufende Vorgänge …"), Ui.Muted);
            string still = await DrainForUpdate(DrainTimeout);
            if (still == null && UpdateCheck.RestartUnelevated(!Visible, _update)) return true;
            _updateGate = false;
            if (still == null) return false;
            History.Add("Wake on LAN", L.De("Update verschoben: {0}", WorkGerman(still)));
            if (automatic) RetryAutoUpdateLater();
            else MessageBox.Show(this, L.F("Das Update wurde verschoben: {0}\r\n\r\nBitte später erneut versuchen.", still), "Update", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return null;
        }

        /// <summary>„Automatisch aktualisieren“: installieren, wenn nichts läuft – sonst alle 5 Minuten erneut versuchen.</summary>
        private void TryAutoUpdate()
        {
            if (_update == null || _installing || _demo || !_store.UpdateAutoInstall || !_store.UpdateCheck) return;
            // läuft Wake on LAN mit Administratorrechten: mit normalen Rechten neu starten und dort installieren
            // (nie nach „--aktualisieren“, damit sich nichts im Kreis startet)
            bool restart = !InstallNow && UpdateCheck.OnlyElevationBlocks(_update);
            if (!restart && (!UpdateCheck.CanInstall(_update) || UpdateCheck.Busy)) return;
            if (BusyForUpdate() || _updateGate)
            {
                RetryAutoUpdateLater();
                return;
            }
            if (restart)
            {
                Post(async () => { if (await RestartForUpdate(true) == true) { _exit = true; Close(); } });
                return;
            }
            Post(() => { var t = InstallUpdate(true); });
        }

        /// <summary>
        /// Wartet höchstens timeout ms auf das Ende der Instanz mit dieser Prozess-ID (die alte, erhöhte Instanz vor dem
        /// Neustart mit normalen Rechten). null = Ende steht fest (beendet oder keine solche Prozess-ID mehr), sonst der Grund.
        /// Über PROCESS_QUERY_LIMITED_INFORMATION und GetExitCodeProcess, weil ein normaler Prozess auf einen erhöhten nicht
        /// mit SYNCHRONIZE warten darf. Referenz: Fensterpositionen wiederherstellen ab 2.74.
        /// </summary>
        private static string WaitForOldInstance(int pid, long start, int timeout)
        {
            if (pid <= 0) return L.T("Die vorherige Instanz ist unbekannt (Start ohne Prozess-ID).");
            if (pid == System.Diagnostics.Process.GetCurrentProcess().Id) return L.T("Ungültige Prozess-ID der vorherigen Instanz.");
            IntPtr h = OpenProcess(0x1000, false, pid);
            if (h == IntPtr.Zero)
            {
                int error = System.Runtime.InteropServices.Marshal.GetLastWin32Error();
                if (error == 87) return null; // ERROR_INVALID_PARAMETER: kein Prozess mit dieser ID mehr
                return L.F("Kein Zugriff auf die vorherige Instanz (Windows-Fehler {0}).", error);
            }
            try
            {
                var timer = System.Diagnostics.Stopwatch.StartNew();
                while (true)
                {
                    uint code;
                    if (!GetExitCodeProcess(h, out code))
                        return L.F("Zustand der vorherigen Instanz nicht lesbar (Windows-Fehler {0}).", System.Runtime.InteropServices.Marshal.GetLastWin32Error());
                    if (code != 259) return null; // nicht mehr STILL_ACTIVE
                    // andere Startzeit: die Prozess-ID gehört inzwischen einem anderen Prozess, die alte Instanz ist beendet
                    long c, x, kt, ut;
                    if (start > 0 && GetProcessTimes(h, out c, out x, out kt, out ut) && c != start) return null;
                    if (timer.ElapsedMilliseconds >= timeout) return L.F("Die vorherige Instanz läuft nach {0} Sekunden noch.", timeout / 1000);
                    Thread.Sleep(200);
                }
            }
            finally { CloseHandle(h); }
        }

        [System.Runtime.InteropServices.DllImport("kernel32.dll", SetLastError = true, EntryPoint = "OpenProcess")]
        private static extern IntPtr OpenProcess(uint access, bool inherit, int pid);
        [System.Runtime.InteropServices.DllImport("kernel32.dll", SetLastError = true, EntryPoint = "GetExitCodeProcess")]
        private static extern bool GetExitCodeProcess(IntPtr process, out uint code);
        [System.Runtime.InteropServices.DllImport("kernel32.dll", EntryPoint = "CloseHandle")]
        private static extern bool CloseHandle(IntPtr handle);
        [System.Runtime.InteropServices.DllImport("kernel32.dll", SetLastError = true, EntryPoint = "GetProcessTimes")]
        private static extern bool GetProcessTimes(IntPtr process, out long creation, out long exit, out long kernel, out long user);

        private Task InstallUpdate() { return InstallUpdate(false, false); }
        private Task InstallUpdate(bool automatic) { return InstallUpdate(automatic, false); }

        /// <param name="report">Fehler melden, auch ohne Rückfrage (nach „--aktualisieren“ wollte der Benutzer das Update ausdrücklich).</param>
        private async Task InstallUpdate(bool automatic, bool report)
        {
            if (_update == null || _installing) return;
            var info = _update;
            if (!automatic && UpdateCheck.Busy)
            {
                MessageBox.Show(this, L.T("Ein Update läuft bereits."), "Update", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            UpdateCheck.QuietCleanup();
            if (!automatic && UpdateCheck.RepairPending)
            {
                // ein früheres Update wurde nicht abgeschlossen: erst die vorherige Version wiederherstellen
                if (UpdateCheck.OfferRepair(this, !Visible))
                {
                    History.Add("Wake on LAN", "Vorherige Version wird wiederhergestellt");
                    _exit = true; // das Skript wartet auf das Programmende und startet danach neu
                    Close();
                }
                return;
            }
            if (!automatic && !InstallNow && UpdateCheck.OnlyElevationBlocks(info))
            {
                // nicht mit Administratorrechten aktualisieren, sondern mit normalen Rechten neu starten und dort installieren
                if (MessageBox.Show(this, L.F("Wake on LAN läuft gerade mit Administratorrechten. Für das Update startet Wake on LAN mit normalen Rechten neu und installiert dann Version {0}.\r\nGeräteliste, Zeitpläne und Einstellungen bleiben erhalten.\r\n\r\nJetzt aktualisieren?", Ui.ShortVersion(info.Version)),
                    "Update", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
                if (_installing || _updateGate) return;
                bool? restarted = await RestartForUpdate(false);
                if (restarted == true)
                {
                    _exit = true; // die neue Instanz wartet auf die Einzelinstanz-Sperre und installiert dann
                    Close();
                    return;
                }
                if (restarted == null) return; // verschoben, schon gemeldet
                // Neustart nicht möglich: wie bisher auf den normalen Start verweisen (Meldung unten)
            }
            if (!automatic && !UpdateCheck.CanInstall(info))
            {
                string why = UpdateCheck.InstallBlocker() ?? (info.Problem != null ? L.T("Wake on LAN installiert dieses Update nicht: ") + info.Problem +
                    (string.IsNullOrEmpty(info.ProblemDetail) ? "" : "\r\n\r\n" + info.ProblemDetail) : L.T("Im Release ist keine passende ZIP-Datei."));
                if (MessageBox.Show(this, why + "\r\n\r\n" + L.T("Release-Seite auf GitHub öffnen?"), "Update", MessageBoxButtons.YesNo, MessageBoxIcon.Information) == DialogResult.Yes)
                    OpenReleasePage();
                return;
            }
            if (!automatic)
            {
                string text = L.F("Wake on LAN wird beendet, auf Version {0} aktualisiert und neu gestartet.\r\nGeräteliste, Zeitpläne und Einstellungen bleiben erhalten.", Ui.ShortVersion(info.Version));
                if (_web != null) text += "\r\n" + L.T("Die Steuerung per Handy ist dabei kurz nicht erreichbar.");
                if (MessageBox.Show(this, text + "\r\n\r\n" + L.T("Jetzt aktualisieren?"), "Update", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            }
            if (_installing || _updateGate) return;
            _installing = true;
            _updateGate = true; // ab jetzt kein neues Wecken oder Herunterfahren
            foreach (var b in new[] { _updateBar.Install, _updateBar.Page, _updateBar.Later }) b.Enabled = false;
            string barText = _updateBar.Text;
            try
            {
                bool hidden = !Visible; // im Infobereich: nach dem Update wieder nur dort starten
                if (RunningWork() != null)
                {
                    _updateBar.Text = L.T("Warte auf laufende Vorgänge …");
                    string still = await DrainForUpdate(DrainTimeout);
                    if (still != null)
                    {
                        var later = new Exception(L.T("Update verschoben: ") + still);
                        later.Data["Verschoben"] = true;
                        later.Data["Grund"] = still;
                        throw later;
                    }
                }
                _updateBar.Text = L.F("Lade Version {0} …", Ui.ShortVersion(info.Version));
                UpdateCheck.BeforeStart = RunningWork; // letzte Prüfung direkt vor dem Start des Update-Skripts
                try { await UpdateCheck.Install(info, percent => Post(() => _updateBar.Text = L.F("Lade Version {0} …", Ui.ShortVersion(info.Version)) + " " + percent + " %"), hidden); }
                finally { UpdateCheck.BeforeStart = null; }
                History.Add("Wake on LAN", L.De(automatic ? "Update auf Version {0} wird automatisch installiert" : "Update auf Version {0} wird installiert", info.Version));
                _exit = true; // wirklich beenden, nicht in den Infobereich – das Skript wartet darauf und startet neu
                Close();      // versteckt bleibt das Fenster dabei unsichtbar (kein Aufblitzen)
            }
            catch (Exception ex)
            {
                _updateGate = false; // nicht beendet: Wecken und Herunterfahren wieder erlauben
                if (automatic && !report && ex.Data["Verschoben"] is bool)
                {
                    // etwas lief noch: kein Fehler, in 5 Minuten erneut versuchen
                    _updateBar.Text = barText;
                    foreach (var b in new[] { _updateBar.Page, _updateBar.Later }) b.Enabled = true;
                    _updateBar.Install.Enabled = UpdateCheck.CanInstall(info) || UpdateCheck.RepairPending;
                    _installing = false;
                    History.Add("Wake on LAN", L.De("Automatisches Update verschoben: {0}", WorkGerman(ex.Data["Grund"] as string)));
                    RetryAutoUpdateLater();
                    return;
                }
                if (automatic)
                {
                    // automatisch: keine Meldung – Hinweisleiste bleibt, Kurzmeldung mit „Details“ steht im Info-Fenster
                    _updateError = UpdateStatus.FromError(ex);
                    _updateBar.Text = barText;
                    foreach (var b in new[] { _updateBar.Page, _updateBar.Later }) b.Enabled = true;
                    _updateBar.Install.Enabled = UpdateCheck.CanInstall(info) || UpdateCheck.RepairPending;
                    _installing = false;
                    History.Add("Wake on LAN", L.De("Automatisches Update fehlgeschlagen: {0}", ex.Message));
                    if (report)
                        MessageBox.Show(this, L.T("Update nicht installiert – Wake on LAN läuft in der bisherigen Version weiter.") + "\r\n\r\n" + ex.Message,
                            "Update", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
                MessageBox.Show(this, ex.Message, "Update", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                _updateBar.Text = barText;
                _updateBar.Page.Enabled = true;
                _updateBar.Later.Enabled = true;
                _updateBar.Install.Enabled = UpdateCheck.CanInstall(info) || UpdateCheck.RepairPending;
                _installing = false;
            }
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (_view != null) { base.OnKeyDown(e); return; } // Tastenkürzel der Geräteliste nur dort
            if (e.KeyCode == Keys.F5) { CheckAll(); e.Handled = true; }
            else if (e.KeyCode == Keys.N && e.Control) { AddDevice(); e.Handled = true; }
            else if (e.KeyCode == Keys.F && e.Control) { _search.Box.Focus(); _search.Box.SelectAll(); e.Handled = true; }
            base.OnKeyDown(e);
        }

        /// <summary>Im Hintergrund weiterlaufen: Handy-Steuerung ist eingeschaltet und "Im Infobereich weiterlaufen" gewählt.</summary>
        private bool KeepRunning { get { return !_demo && _store.KeepInTray; } }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (!_exit && !_demo && e.CloseReason == CloseReason.UserClosing && KeepRunning)
            {
                // Schließen = in den Infobereich; Beenden über das Symbol bzw. das Menü
                e.Cancel = true;
                SaveWindowSize();
                if (_dirty) { try { _store.Save(); } catch { } _dirty = false; }
                Hide();
                UpdateTray();
                if (!_trayHintShown && _notifier != null)
                {
                    _trayHintShown = true;
                    _notifier.Show(Ui.AppName, L.T("Läuft im Infobereich weiter – die Steuerung per Handy bleibt erreichbar. Beenden: Rechtsklick auf das Symbol."), ToolTipIcon.Info);
                }
                base.OnFormClosing(e);
                return;
            }
            if (!_exit && !_demo && e.CloseReason == CloseReason.UserClosing && !ConfirmLeaveView())
            {
                e.Cancel = true;
                base.OnFormClosing(e);
                return;
            }
            _timer.Stop();
            if (_web != null) { _web.Dispose(); _web = null; }
            if (_pendingWeb != null) { _pendingWeb.Dispose(); _pendingWeb = null; }
            if (_dirty) { try { _store.Save(); } catch { } _dirty = false; }
            if (_notifier != null) _notifier.Dispose();
            SaveWindowSize();
            base.OnFormClosing(e);
        }

        private readonly System.Windows.Forms.Timer _sizeSave = new System.Windows.Forms.Timer { Interval = 1000 };
        private FormWindowState _lastState = FormWindowState.Normal;
        private int ScalePercent { get { return (int)Math.Round(k * 100); } }

        /// <summary>„Standardgröße wiederherstellen“: Standardgröße, mittig auf dem aktuellen Bildschirm.</summary>
        private void ResetWindowSize()
        {
            WindowState = FormWindowState.Normal;
            if (_barGrow > 0) _barGrow = 0;
            var wa = Screen.FromControl(this).WorkingArea;
            Size = new Size(Math.Min(S(1260), wa.Width), Math.Min(S(820) + (_updateHost.Visible ? _updateHost.Height : 0), wa.Height));
            if (_updateHost.Visible) _barGrow = _updateHost.Height;
            Location = new Point(wa.X + (wa.Width - Width) / 2, wa.Y + (wa.Height - Height) / 2);
            SaveWindowSize();
        }

        private void SaveWindowSize()
        {
            if (_demo) return;
            bool changed = false;
            // minimiert: Bildschirm und „maximiert“ nicht aus dem minimierten Zustand ablesen, die bisherigen Werte bleiben
            if (WindowState != FormWindowState.Minimized && IsHandleCreated)
            {
                bool maximized = WindowState == FormWindowState.Maximized;
                var normal = WindowState == FormWindowState.Normal ? Bounds : RestoreBounds;
                var scr = maximized ? Screen.FromControl(this) : Screen.FromRectangle(normal);
                string screen = scr.DeviceName;
                int x = normal.X - scr.WorkingArea.X, y = normal.Y - scr.WorkingArea.Y;
                if (maximized != _store.WindowMaximized || !string.Equals(screen, _store.WindowScreen, StringComparison.Ordinal) ||
                    x != _store.WindowX || y != _store.WindowY)
                {
                    _store.WindowMaximized = maximized;
                    _store.WindowScreen = screen;
                    _store.WindowX = x;
                    _store.WindowY = y;
                    changed = true;
                }
            }
            if (ScalePercent != _store.WindowScale) { _store.WindowScale = ScalePercent; changed = true; }
            var size = WindowState == FormWindowState.Normal ? Size : RestoreBounds.Size;
            // ohne die Höhe der Hinweisleiste speichern, sonst kommt das Fenster nach dem Update-Neustart größer zurück
            if (_barGrow > 0) size = new Size(size.Width, Math.Max(MinimumSize.Height, size.Height - _barGrow));
            if (changed || size.Width != _store.WindowWidth || size.Height != _store.WindowHeight || _store.LayoutVersion != DeviceStore.CurrentLayout)
            {
                _store.LayoutVersion = DeviceStore.CurrentLayout;
                _store.WindowWidth = size.Width;
                _store.WindowHeight = size.Height;
                try { _store.Save(); } catch { }
            }
        }

        /// <summary>Fenster aus dem Infobereich (bzw. minimiert) wieder anzeigen.</summary>
        private void ShowFromTray()
        {
            if (IsDisposed) return;
            if (!Visible) Show();
            if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
            Activate();
            BringToFront();
            UpdateTray();
        }

        /// <summary>Programm wirklich beenden (auch wenn es sonst im Infobereich weiterläuft).</summary>
        private void ExitProgram()
        {
            if (FocusOpenDialog()) return;
            if (!ConfirmLeaveView()) return;
            _exit = true;
            Close();
        }

        /// <summary>Sprache speichern; weicht die Sprache der Oberfläche dadurch ab, Neustart anbieten (sonst gilt sie beim nächsten Start).</summary>
        /// <summary>
        /// Seite "Einstellungen" (ersetzt das frühere Menü über dem Zahnrad): Schalter gelten erst mit "Speichern";
        /// Aktionen der Geräteliste und "Standardgröße wiederherstellen" wirken sofort.
        /// </summary>
        private void ShowSettings()
        {
            if (FocusOpenDialog()) return;
            var f = new SettingsForm(_store)
            {
                ExportList = ExportDevices,
                ImportList = ImportDevices,
                ImportScripts = ImportScripts,
                ShortcutAll = () => CreateShortcut(L.T("Alle"), "/alle"),
                ShortcutAllEnabled = () => _store.Devices.Any(d => d.InAll),
                OpenFolder = () =>
                {
                    try { SafeFile.CreateFolder(_store.Folder); } catch { }
                    Ui.Open(_store.Folder);
                },
                ResetSize = ResetWindowSize
            };
            f.Saved = v =>
            {
                var old = new SettingsValues { Language = _store.Language, Notify = _store.Notify, RememberPosition = _store.WindowRememberPosition,
                    UpdateCheck = _store.UpdateCheck, UpdateAutoInstall = _store.UpdateAutoInstall, KeepInTray = _store.KeepInTray,
                    RowSize = _store.RowSize };
                _store.Language = v.Language;
                _store.RowSize = DeviceStore.ValidRowSize(v.RowSize);
                _store.Notify = v.Notify;
                _store.KeepInTray = v.KeepInTray;
                _store.WindowRememberPosition = v.RememberPosition;
                _store.UpdateCheck = v.UpdateCheck;
                _store.UpdateAutoInstall = v.UpdateAutoInstall;
                try
                {
                    _store.LayoutVersion = 0; // Fenster-Angaben (Position merken) sicher mitschreiben
                    SaveWindowSize();
                    _store.Save();
                }
                catch (Exception ex)
                {
                    _store.Language = old.Language;
                    _store.Notify = old.Notify;
                    _store.KeepInTray = old.KeepInTray;
                    _store.WindowRememberPosition = old.RememberPosition;
                    _store.UpdateCheck = old.UpdateCheck;
                    _store.UpdateAutoInstall = old.UpdateAutoInstall;
                    _store.RowSize = old.RowSize;
                    return L.T("Speichern fehlgeschlagen: ") + ex.Message;
                }
                // Mit Windows starten: nur schreiben, wenn auf der Seite umgeschaltet wurde (das Tray-Menü kann es inzwischen geändert haben)
                if (v.AutostartChanged && !_demo)
                {
                    try { Autostart.Set(v.Autostart); }
                    catch (Exception ex) { return L.T("Autostart konnte nicht eingerichtet werden: ") + ex.Message; }
                }
                if (_store.RowSize != old.RowSize)
                {
                    DeviceRow.Units = _store.RowSize; // Geräteliste mit neuer Zeilenhöhe neu aufbauen
                    BuildRows();
                    FitRows();
                }
                if (v.KeepInTray != old.KeepInTray) UpdateTray(); // Symbol im Infobereich und "Beenden" in der Navigation
                if (v.UpdateAutoInstall && !old.UpdateAutoInstall && _update != null) Post(TryAutoUpdate); // schon eine neue Version bekannt
                if (v.Language != old.Language)
                {
                    History.Add("Wake on LAN", L.De("Sprache: {0}", v.Language == L.AutoSetting ? "Automatisch" : L.Resolve(v.Language).NativeName));
                    // erst nach dem Speichern der Seite fragen (sonst zählt die Seite noch als geändert)
                    L.SetSelection(v.Language); // die Handy-Seite folgt sofort, das Fenster nach dem Neustart
                    if (L.Resolve(v.Language) != L.Current) Post(OfferLanguageRestart);
                }
                return null;
            };
            ShowView(_navMore, f, null);
        }

        /// <summary>Neue Sprache gilt nach einem Neustart: anbieten (globale Vorgabe Sprachen, Wake on LAN ab 1.87).</summary>
        private void OfferLanguageRestart()
        {
            if (MessageBox.Show(this, L.T("Die neue Sprache gilt nach einem Neustart von Wake on LAN. Jetzt neu starten?"), Ui.AppName, MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes
                || FocusOpenDialog() || !ConfirmLeaveView())
            {
                SetMessage(L.T("Die neue Sprache gilt nach dem nächsten Start."), Ui.Muted);
                return;
            }
            string still = RunningWork();
            if (still != null)
            {
                SetMessage(still + " " + L.T("Die neue Sprache gilt nach dem nächsten Start."), Ui.Yellow);
                return;
            }
            try
            {
                // die neue Instanz wartet über die Einzelinstanz-Sperre, bis diese beendet ist („--neustart“)
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(Application.ExecutablePath, "--neustart") { UseShellExecute = false });
            }
            catch (Exception ex)
            {
                SetMessage(L.T("Die neue Sprache gilt nach dem nächsten Start.") + " (" + ex.Message + ")", Ui.Yellow);
                return;
            }
            _exit = true;
            Close();
        }

        /// <summary>Ist gerade ein Dialog offen (z. B. aus dem Infobereich aufgerufen), diesen nach vorne holen statt weiterzumachen.</summary>
        private bool FocusOpenDialog()
        {
            if (OwnedForms.Length == 0) return false;
            ShowFromTray();
            OwnedForms[0].Activate();
            return true;
        }

        // ================================================================== Liste

        /// <summary>Liste wurde aufgebaut, während eine andere Seite offen war (z. B. Einstellungen gespeichert):
        /// beim Zurückkehren noch einmal aufbauen. Im verborgenen Zustand ordnet das FlowLayoutPanel wiederverwendete
        /// Zeilen nicht zuverlässig ein (gefunden 10.12.2026: Gruppenköpfe landeten am Ende der Liste).</summary>
        private bool _rebuildOnShow;

        private void BuildRows()
        {
            _rebuildOnShow = _listHost != null && !_listHost.Visible;
            // vorhandene Zeilen (mit ihrem Status) wiederverwenden
            var old = _rows.ToDictionary(r => r.Device);
            _list.SuspendLayout();
            var previous = _list.Controls.Cast<Control>().ToList();
            _list.Controls.Clear();
            foreach (var c in previous) if (!(c is DeviceRow)) c.Dispose(); // z. B. Hinweis "Noch keine Geräte"
            _rows.Clear();
            _headers.Clear();
            // Karte: grauer Spaltenkopf oben (Klick auf "Gerät" sortiert nach Name), danach Gruppen und Geräte ohne
            // Abstand mit feiner Trennlinie, unten der Fuß mit Luft und runden Ecken
            var head = new ListHead(k, _tip) { SortState = NameSortState() };
            head.SortClicked += (s, e) => BeginInvoke(new Action(SortByNameFromHead));
            head.MenuRequested += (s, e) => ShowMainMenu(_list, _list.PointToClient(((Control)s).PointToScreen(e.Location)));
            _list.Controls.Add(head);
            // Mit Gruppen: Überschrift je Gruppe (alphabetisch), Geräte ohne Gruppe zuletzt unter "Ohne Gruppe"
            bool grouped = _store.Groups().Count > 0;
            var sections = grouped ? _store.Groups().Concat(new[] { "" }).ToList() : new List<string> { "" };
            foreach (string group in sections)
            {
                var devices = _store.Devices.Where(d => Device.SameGroup(d.Group, group)).ToList();
                if (devices.Count == 0 && group.Length == 0) continue; // "Ohne Gruppe" nur, wenn es solche Geräte gibt
                bool filtering = _filter.Length > 0;
                bool anyMatch = devices.Any(d => Matches(d)) || (filtering && group.Length > 0 && group.IndexOf(_filter, StringComparison.CurrentCultureIgnoreCase) >= 0);
                if (filtering && !anyMatch) { foreach (var d in devices) KeepRow(old, d); continue; }
                GroupHeader header = null;
                if (grouped)
                {
                    header = new GroupHeader(group, _store.Collapsed.Contains(group), k, _tip);
                    // erst nach dem Mausereignis neu aufbauen (der Kopf wird dabei ersetzt)
                    header.ToggleRequested += (s, e) => { var h = (GroupHeader)s; BeginInvoke(new Action(() => ToggleGroup(h))); };
                    header.WakeClicked += (s, e) => WakeGroup((GroupHeader)s);
                    header.MenuRequested += (s, e) => ShowGroupMenu((GroupHeader)s, e.Location);
                    header.DragEnter += (s, e) => HeaderDragOver((GroupHeader)s, e);
                    header.DragOver += (s, e) => HeaderDragOver((GroupHeader)s, e);
                    header.DragLeave += (s, e) => { var h = (GroupHeader)s; SetDropHighlight(h, false); if (h.DropMark != 0) { h.DropMark = 0; h.Invalidate(); } };
                    header.DragDrop += (s, e) => HeaderDrop((GroupHeader)s, e);
                    if (header.WakeButton != null) header.WakeButton.Enabled = devices.Count > 0;
                    header.TopLine = _list.Controls.Count > 1;
                    _headers.Add(header);
                    _list.Controls.Add(header);
                }
                foreach (var d in devices)
                {
                    DeviceRow row;
                    if (!old.TryGetValue(d, out row))
                    {
                        row = new DeviceRow(d, k, _tip);
                        row.WakeClicked += (s, e) => Wake((DeviceRow)s, null);
                        row.EditRequested += (s, e) => EditDevice(((DeviceRow)s).Device);
                        row.InAllChanged += (s, e) => SetInAll((DeviceRow)s);
                        row.MenuRequested += (s, e) => ShowRowMenu((DeviceRow)s, e.Location);
                        row.DragEnter += (s, e) => RowDragOver((DeviceRow)s, e);
                        row.DragOver += (s, e) => RowDragOver((DeviceRow)s, e);
                        row.DragLeave += (s, e) => SetDropMark((DeviceRow)s, 0);
                        row.DragDrop += (s, e) => RowDrop((DeviceRow)s, e);
                    }
                    else old.Remove(d);
                    // wiederverwendete Zeile: Zeilenhöhe (Rechtsklick › Zeilenhöhe) und Kartenende neu setzen
                    row.Height = DeviceRow.RowHeight(k);
                    row.LastInCard = false;
                    _rows.Add(row);
                    if (header != null) header.Rows.Add(row);
                    // bei der Suche: nur Treffer zeigen, zugeklappte Gruppen dabei aufklappen
                    if (filtering ? Matches(d) || (header != null && group.IndexOf(_filter, StringComparison.CurrentCultureIgnoreCase) >= 0)
                                  : header == null || !header.Collapsed)
                    {
                        row.TopLine = _list.Controls.Count > 1;
                        // direkt unter einer Gruppe: Linie über die volle Breite (Grenze der getönten Gruppenzeile, wie Sync Pilot)
                        row.TopLineFull = _list.Controls[_list.Controls.Count - 1] is GroupHeader;
                        _list.Controls.Add(row);
                    }
                }
            }
            foreach (var r in old.Values) r.Dispose();
            if (_list.Controls.Count > 1)
            {
                // die letzte Zeile zeichnet den Rest der unteren runden Ecken (Radius größer als der Fuß)
                var last = _list.Controls[_list.Controls.Count - 1];
                var foot = new ListFoot(k);
                if (last is DeviceRow) ((DeviceRow)last).LastInCard = true;
                else if (last is GroupHeader) { ((GroupHeader)last).LastInCard = true; foot.Fill = last.BackColor; }
                // Luft unter dem Kopf und unter der letzten Zeile in der Farbe der angrenzenden Zeile,
                // damit unter bzw. über einer getönten Gruppenzeile kein weißer Streifen entsteht
                var first = _list.Controls[1];
                if (first is GroupHeader) head.GapColor = first.BackColor;
                _list.Controls.Add(foot);
            }
            else { _list.Controls.Remove(head); head.Dispose(); } // ohne Zeilen kein Kopf (Hinweiskarte bzw. "keine Treffer")
            if (_rows.Count == 0 && _filter.Length == 0) _list.Controls.Add(BuildEmptyCard());
            if (_filter.Length > 0 && _list.Controls.Count == 0)
                _list.Controls.Add(new Label { Text = L.F("Keine Treffer für „{0}“.", _filter), ForeColor = Ui.Muted, BackColor = Ui.Back, AutoSize = true, Margin = new Padding(S(4), S(12), 0, 0) });
            _list.ResumeLayout();
            FitRows();
            _wakeAll.Enabled = _store.Devices.Any(d => d.InAll);
            UpdateWakeAllText();
            if (!_demo) JumpListHelper.Update(_store);
        }

        /// <summary>Suchtreffer: Name, Gruppe, Adresse, zuletzt gefundene IP oder MAC (mit oder ohne Trennzeichen).</summary>
        private bool Matches(Device d)
        {
            if (_filter.Length == 0) return true;
            Func<string, bool> has = t => !string.IsNullOrEmpty(t) && t.IndexOf(_filter, StringComparison.CurrentCultureIgnoreCase) >= 0;
            if (has(d.Name) || has(d.Group) || has(d.Host) || has(d.LastIp) || has(d.IpmiHost)) return true;
            string plain = _filter.Replace(":", "").Replace("-", "").Replace(".", "");
            return plain.Length >= 2 && d.Macs.Any(m => m.Replace(":", "").IndexOf(plain, StringComparison.OrdinalIgnoreCase) >= 0);
        }

        /// <summary>Zeile einer ausgeblendeten Gruppe behalten (Status läuft weiter), aber nicht anzeigen.</summary>
        private void KeepRow(Dictionary<Device, DeviceRow> old, Device d)
        {
            DeviceRow row;
            if (old.TryGetValue(d, out row)) { old.Remove(d); _rows.Add(row); }
        }

        private Control BuildEmptyCard()
        {
            var card = new CardPanel(k) { Title = L.T("Noch keine Geräte"), Height = S(150), Margin = new Padding(0) };
            card.Controls.Add(new Label
            {
                Text = L.T("Lege ein Gerät an oder übernimm die Geräte aus deinen bisherigen Skripten\r\n„Wake on LAN (<Gerät>).bat“ (Ordner auswählen)."),
                ForeColor = Ui.Muted,
                BackColor = Ui.Card,
                Location = new Point(S(20), S(42)),
                Size = new Size(S(600), S(44))
            });
            var add = new ModernButton(L.T("Gerät hinzufügen"), MenuHelper.Add, true, k) { Location = new Point(S(20), S(92)) };
            add.Click += (s, e) => AddDevice();
            var scan = new ModernButton(L.T("Im Netzwerk suchen …"), MenuHelper.Search, false, k) { Location = new Point(add.Right + S(10), S(92)) };
            scan.Click += (s, e) => AddFromScan();
            var import = new ModernButton(L.T("Aus alten Skripten übernehmen …"), MenuHelper.Folder, false, k) { Location = new Point(scan.Right + S(10), S(92)) };
            import.Click += (s, e) => ImportScripts();
            card.Controls.Add(add);
            card.Controls.Add(scan);
            card.Controls.Add(import);
            return card;
        }

        /// <summary>Rahmen der Karte hinter den Zeilen: vom Spaltenkopf bis zum Fuß, runde Ecken (8 × Skalierung).</summary>
        private void PaintListCard(object sender, PaintEventArgs e)
        {
            ListHead head = null;
            ListFoot foot = null;
            foreach (Control c in _list.Controls)
            {
                if (head == null) head = c as ListHead;
                if (c is ListFoot) foot = (ListFoot)c;
            }
            if (head == null || foot == null) return;
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var r = new RectangleF(head.Left - 1 + 0.5f, head.Top + 0.5f, head.Width + 1, foot.Bottom - head.Top - 1);
            using (var path = Ui.Rounded(r, 8 * k))
            {
                using (var b = new SolidBrush(Ui.Card)) g.FillPath(b, path);
                using (var p = new Pen(Ui.Border)) g.DrawPath(p, path);
            }
        }

        /// <summary>Reihenfolge nach Name? 1 = A–Z, -1 = Z–A, 0 = eigene Reihenfolge (z. B. nach dem Ziehen).</summary>
        private int NameSortState()
        {
            var list = _store.Devices;
            if (list.Count < 2) return 0;
            var cmp = StringComparer.CurrentCultureIgnoreCase;
            if (list.SequenceEqual(list.OrderBy(d => d.Name, cmp))) return 1;
            if (list.SequenceEqual(list.OrderByDescending(d => d.Name, cmp))) return -1;
            return 0;
        }

        /// <summary>
        /// Klick auf "Gerät" im Spaltenkopf: nach Name A–Z, beim nächsten Klick Z–A. Wie Rechtsklick › Sortieren stellt
        /// das die Reihenfolge dauerhaft um; Ziehen und "Nach oben/unten" ändern sie danach weiter (der Pfeil verschwindet).
        /// </summary>
        private void SortByNameFromHead()
        {
            if (_store.Devices.Count < 2) return;
            var cmp = StringComparer.CurrentCultureIgnoreCase;
            if (NameSortState() == 1)
                SortDevices(L.T("Name (Z–A)"), _store.Devices.OrderByDescending(d => d.Name, cmp));
            else
                SortDevices(L.T("Name"), _store.Devices.OrderBy(d => d.Name, cmp));
        }

        private void FitRows()
        {
            // rechter Rand einheitlich (RightInset ab dem Fensterrand): Die Zeilen richten sich nach der sichtbaren Breite
            // (ab 1.127 mit der schmalen Leiste; die Liste selbst ist um die Windows-Leiste breiter, die liegt außerhalb)
            if (_listHost == null) return;
            int w = _listHost.VisibleWidth - _list.Padding.Horizontal;
            if (w <= 0) return;
            int y = -_list.AutoScrollPosition.Y;
            _list.SuspendLayout();
            foreach (Control c in _list.Controls) c.Width = w - c.Margin.Horizontal;
            _list.ResumeLayout(true);
            // Wird die Liste schmaler (z. B. Navigation angepinnt), waren die Zeilen kurz zu breit: WinForms schiebt den
            // Inhalt dann seitlich weg und lässt die waagrechte Bildlaufleiste stehen. Zurück an den linken Rand.
            if (_list.AutoScrollPosition.X != 0 || _list.HorizontalScroll.Visible)
            {
                _list.AutoScrollPosition = new Point(0, y);
                _list.PerformLayout();
            }
        }

        // ================================================================== Status

        private void Tick()
        {
            var now = DateTime.Now;
            if (_dirty && (now - _lastSave).TotalSeconds >= 60)
            {
                try { _store.Save(); } catch { }
                _dirty = false;
                _lastSave = now;
            }
            // Status nur prüfen, wenn jemand hinschaut: Fenster sichtbar, Handy verbunden oder ein Gerät wird gerade geweckt
            bool watched = (Visible && WindowState != FormWindowState.Minimized) || (_web != null && _web.RecentlyUsed);
            if (!watched && !_rows.Any(r => r.WakeStart.HasValue)) return;
            foreach (var row in _rows)
            {
                if (row.WakeStart.HasValue && (now - row.WakeStart.Value).TotalSeconds > WakingTimeoutSeconds)
                {
                    row.WakeStart = null;
                    if (row.State != DeviceState.Online)
                    {
                        string text = L.F("{0} antwortet nach {1} Minuten noch nicht.", row.Device.Name, WakingTimeoutSeconds / 60);
                        SetMessage(text, Ui.Yellow);
                        History.Add(row.Device.Name, L.De("nach {0} Minuten nicht erreicht", WakingTimeoutSeconds / 60));
                        Notify(text, ToolTipIcon.Warning);
                    }
                }
                if (row.WakeStart.HasValue) row.Invalidate(); // Sekunden weiterzählen
                if (row.Checking || !row.Device.HasStatusTarget) continue;
                int interval = row.WakeStart.HasValue ? WakingCheckSeconds : CheckIntervalSeconds;
                if ((now - row.LastCheck).TotalSeconds >= interval) StartCheck(row);
            }
            foreach (var h in _headers) h.Invalidate(); // "2 von 3 online"
        }

        private void CheckAll()
        {
            foreach (var row in _rows)
                if (!row.Checking && row.Device.HasStatusTarget) StartCheck(row);
        }

        private void StartCheck(DeviceRow row)
        {
            row.Checking = true;
            row.LastCheck = DateTime.Now;
            if (row.State == DeviceState.Unknown) { row.State = DeviceState.Checking; row.Invalidate(); }
            var device = row.Device.Clone();
            ThreadPool.QueueUserWorkItem(_ =>
            {
                StatusResult result;
                try { result = Waker.Check(device); }
                catch (Exception ex) { result = new StatusResult { State = DeviceState.Error, Info = ex.Message }; }
                Post(() =>
                {
                    row.Checking = false;
                    row.LastCheck = DateTime.Now;
                    if (row.IsDisposed) return;
                    var original = row.Device;
                    if (result.FoundIp != null && result.FoundIp != original.LastIp) { original.LastIp = result.FoundIp; _dirty = true; }
                    if (result.State == DeviceState.Online)
                    {
                        // "zuletzt online" höchstens minutengenau merken
                        if (!original.LastOnline.HasValue || (DateTime.Now - original.LastOnline.Value).TotalMinutes >= 1) { original.LastOnline = DateTime.Now; _dirty = true; }
                    }
                    bool cameOnline = row.WakeStart.HasValue && result.State == DeviceState.Online;
                    if (cameOnline)
                    {
                        int sec = (int)(DateTime.Now - row.WakeStart.Value).TotalSeconds;
                        row.WakeStart = null;
                        SetMessage(L.F("{0} ist online (nach {1} s).", row.Device.Name, sec), Ui.Green);
                        History.Add(row.Device.Name, L.De("online nach {0} s", sec));
                        Notify(L.F("{0} ist online (nach {1} s).", row.Device.Name, sec), ToolTipIcon.Info);
                    }
                    row.SetStatus(result.State, result.Info);
                });
            });
        }

        private void Post(Action a)
        {
            if (IsDisposed || !IsHandleCreated) return;
            try { BeginInvoke(a); } catch (InvalidOperationException) { }
        }

        // ================================================================== Wecken

        /// <summary>Sammelt die Ergebnisse von "Alle wecken".</summary>
        private sealed class WakeAllRun
        {
            public int Remaining, Total, Failed;
            public string Label;
            public Control Button;
        }

        /// <summary>Herkunft für die Meldung: " (Handy)" in der Sprache der Oberfläche; via selbst bleibt deutsch (Verlauf).</summary>
        private static string ViaText(string via)
        {
            return via == null ? "" : " (" + (via == "Handy" ? L.T("Handy", "klein") : via) + ")";
        }

        /// <summary>Gerät wecken. via: Herkunft für den Verlauf (z. B. "Handy"), sonst null.</summary>
        private void Wake(DeviceRow row, WakeAllRun all, string via = null)
        {
            if (row.Busy) { if (all != null) Finish(all, true); return; }
            if (_updateGate) { if (all != null) Finish(all, false); else SetMessage(GateText, Ui.Muted); return; }
            row.Busy = true;
            row.Invalidate();
            var device = row.Device.Clone();
            if (all == null) SetMessage(L.F("Wecke {0} …", device.Name), Ui.Muted);
            Interlocked.Increment(ref _ops);
            ThreadPool.QueueUserWorkItem(_ =>
            {
                WakeResult result;
                try { result = Waker.Wake(device); }
                catch (Exception ex) { result = new WakeResult(); result.Fail(ex.Message); }
                finally { Interlocked.Decrement(ref _ops); }
                Post(() =>
                {
                    row.Busy = false;
                    if (result.FoundIp != null && result.FoundIp != row.Device.LastIp) { row.Device.LastIp = result.FoundIp; _dirty = true; }
                    History.Add(device.Name, HistoryText.Via(L.De(result.Ok ? "geweckt: {0}" : "Fehler beim Wecken: {0}", result.MessageDe), via));
                    if (!row.IsDisposed)
                    {
                        if (result.Ok && row.State != DeviceState.Online && device.HasStatusTarget)
                        {
                            row.WakeStart = DateTime.Now;
                            row.LastCheck = DateTime.Now; // erste Prüfung nach wenigen Sekunden
                        }
                        row.LastResult = result.Message;
                        row.LastResultDe = result.MessageDe;
                        row.LastResultOk = result.Ok;
                        row.Invalidate();
                    }
                    if (all == null)
                        SetMessage(device.Name + ": " + result.Message, result.Ok ? Ui.Green : Ui.Red);
                    else
                        Finish(all, result.Ok);
                });
            });
        }

        private void WakeAll()
        {
            var rows = _rows.Where(r => r.Device.InAll).ToList();
            if (rows.Count == 0) { SetMessage(L.T("Kein Gerät ist für „Alle wecken“ vorgesehen."), Ui.Muted); return; }
            WakeMany(rows, L.T("Alle wecken"), _wakeAll);
        }

        private void WakeGroup(GroupHeader header)
        {
            var rows = header.Rows.Where(r => !r.IsDisposed).ToList();
            if (rows.Count == 0) return;
            WakeMany(rows, L.F("Gruppe „{0}“", header.Title), header.WakeButton);
        }

        /// <summary>Mehrere Geräte gleichzeitig wecken (Alle wecken, Gruppe wecken).</summary>
        private void WakeMany(List<DeviceRow> rows, string label, Control button, string via = null)
        {
            if (_updateGate) { SetMessage(GateText, Ui.Muted); return; }
            var run = new WakeAllRun { Remaining = rows.Count, Total = rows.Count, Label = label, Button = button };
            if (button != null) button.Enabled = false;
            SetMessage(L.F(rows.Count == 1 ? "{0}: wecke {1} Gerät …" : "{0}: wecke {1} Geräte …", label, rows.Count) + ViaText(via), Ui.Muted);
            foreach (var r in rows) Wake(r, run, via);
        }

        private void Finish(WakeAllRun run, bool ok)
        {
            if (!ok) run.Failed++;
            if (--run.Remaining > 0) return;
            if (run.Button != null && !run.Button.IsDisposed) run.Button.Enabled = true;
            _wakeAll.Enabled = _store.Devices.Any(d => d.InAll);
            if (run.Failed == 0)
                SetMessage(L.F(run.Total == 1 ? "{0}: {1} Gerät angestoßen." : "{0}: {1} Geräte angestoßen.", run.Label, run.Total), Ui.Green);
            else
                SetMessage(L.F("{0}: {1} von {2} Geräten angestoßen, {3} mit Fehler (Maus auf das Gerät zeigt Details).", run.Label, run.Total - run.Failed, run.Total, run.Failed), Ui.Red);
        }

        /// <summary>
        /// Meldung in der Info-Zeile (ab 1.142 im einheitlichen Aussehen, Regel „Info- und Statuszeilen“). Die Farbe der
        /// Aufrufe bestimmt die Art: grün = Erfolg (verschwindet nach 5 s), rot = Fehler, orange = Warnung, sonst Hinweis.
        /// </summary>
        private void SetMessage(string text, Color color)
        {
            InfoKind kind = color == Ui.Green ? InfoKind.Success : color == Ui.Red ? InfoKind.Error : color == Ui.Yellow ? InfoKind.Warning : InfoKind.Info;
            ShowMessage(text, kind);
            if (_successTimer != null) _successTimer.Stop();
            if (kind != InfoKind.Success)
            {
                // Warnungen und Fehler bleiben, auch nach einer späteren Erfolgsmeldung; Hinweise sind meist Zwischenstände
                bool keep = kind == InfoKind.Warning || kind == InfoKind.Error;
                _keepText = keep ? text ?? "" : "";
                _keepKind = kind;
                return;
            }
            if (_demo) return; // Screenshots: Meldung stehen lassen
            if (_successTimer == null)
            {
                _successTimer = new System.Windows.Forms.Timer { Interval = 5000 };
                _successTimer.Tick += (s, e) =>
                {
                    _successTimer.Stop();
                    if (IsDisposed || _message.Kind != InfoKind.Success) return;
                    ShowMessage(_keepText, _keepKind);
                };
                Disposed += (s, e) => _successTimer.Dispose();
            }
            _successTimer.Start();
        }

        private void ShowMessage(string text, InfoKind kind)
        {
            _message.SetMessage(text, kind);
            _messageText = text ?? "";
            _messageKind = kind == InfoKind.Error ? "error" : kind == InfoKind.Success ? "ok" : kind == InfoKind.Warning ? "warn" : "info";
        }

        // ================================================================== Bearbeiten

        /// <summary>Knopf "Gerät hinzufügen": selbst eingeben oder im Netzwerk suchen.</summary>
        private void ShowAddMenu(Control button)
        {
            var b = new ModernMenuBuilder(this);
            var menu = b.CreateMenu();
            menu.Items.Add(b.Item(L.T("Gerät eingeben …"), MenuHelper.Edit, AddDevice));
            menu.Items.Add(b.Item(L.T("Im Netzwerk suchen …"), MenuHelper.Search, AddFromScan));
            menu.Closed += (s, e) => BeginInvoke(new Action(menu.Dispose));
            MenuHelper.ShowOnScreen(menu, button, new Point(0, button.Height));
        }

        /// <summary>Geräte über die Netzwerksuche übernehmen: eines zum Bearbeiten, mehrere direkt (Name, IP, MAC).</summary>
        private void AddFromScan()
        {
            // Suche als Ansicht im Hauptfenster; nach "Hinzufügen" geht es (bei einem Gerät) mit "Gerät hinzufügen" weiter
            var f = new ScanForm(_store);
            ShowView(_navDevices, f, result =>
            {
                if (result != DialogResult.OK) return;
                var picked = f.Selected.ToList();
                if (picked.Count > 0 && !_closingForNav) BeginInvoke(new Action(() => AddPicked(picked)));
            }, L.T("Gerät im Netzwerk suchen"));
        }

        private void AddPicked(List<Arp.Found> picked)
        {
            if (picked.Count == 1)
            {
                EditInView(ScanForm.ToDevice(picked[0], _store), true, d =>
                {
                    _store.Devices.Add(d);
                    SaveAndRebuild();
                    SetMessage(L.F("{0} hinzugefügt.", d.Name), Ui.Muted);
                });
                return;
            }
            var names = new List<string>();
            foreach (var found in picked)
            {
                var d = ScanForm.ToDevice(found, _store);
                _store.Devices.Add(d);
                names.Add(d.Name);
            }
            SaveAndRebuild();
            SetMessage(L.F("{0} Geräte hinzugefügt: {1} – bei Bedarf per Doppelklick anpassen.", names.Count, string.Join(", ", names)), Ui.Green);
        }

        /// <summary>
        /// Gerät bearbeiten bzw. anlegen als Ansicht im Hauptfenster (wie Sync Pilot); "Speichern" ruft saved mit dem
        /// geänderten Gerät auf, "Abbrechen" oder ein Wechsel über die Navigation verwirft.
        /// </summary>
        private void EditInView(Device device, bool isNew, Action<Device> saved)
        {
            var f = new DeviceForm(device, _store, isNew);
            string title = isNew ? L.T("Gerät hinzufügen") : L.F("Gerät bearbeiten – {0}", device.Name);
            ShowView(_navDevices, f, result => { if (result == DialogResult.OK && f.Result != null) saved(f.Result); }, title);
        }

        private void EditSchedule(ScheduleEntry entry)
        {
            var f = new ScheduleEditForm(_store, entry);
            ShowView(_navSchedules, f, r => { if (!_closingForNav) BeginInvoke(new Action(ShowSchedules)); }, f.Text);
        }

        private void ShowSchedules()
        {
            var f = new ScheduleForm(_store);
            // "Neuer Zeitplan" bzw. "Zeitplan bearbeiten" ebenfalls im selben Fenster; danach zurück zur Liste der Zeitpläne
            f.OpenEdit = entry => BeginInvoke(new Action(() => EditSchedule(entry)));
            ShowView(_navSchedules, f, null);
        }

        private void AddDevice()
        {
            EditInView(null, true, d =>
            {
                _store.Devices.Add(d);
                SaveAndRebuild();
                SetMessage(L.F("{0} hinzugefügt.", d.Name), Ui.Muted);
            });
        }

        private void EditDevice(Device device)
        {
            EditInView(device, false, d =>
            {
                int i = _store.Devices.IndexOf(device);
                if (i < 0) return;
                _store.Devices[i] = d;
                // Zeile behalten, Status neu prüfen
                var row = _rows.FirstOrDefault(r => r.Device == device);
                if (row != null) row.Replace(d);
                SaveAndRebuild();
            });
        }

        private void DuplicateDevice(Device device)
        {
            var copy = device.Clone();
            string baseName = device.Name + " (" + L.T("Kopie") + ")";
            copy.Name = baseName;
            for (int n = 2; _store.Find(copy.Name) != null; n++) copy.Name = device.Name + " (" + L.T("Kopie") + " " + n + ")";
            EditInView(copy, true, d =>
            {
                int at = _store.Devices.IndexOf(device);
                _store.Devices.Insert(at < 0 ? _store.Devices.Count : at + 1, d);
                SaveAndRebuild();
            });
        }

        private void DeleteDevice(Device device)
        {
            if (MessageBox.Show(this, L.F("„{0}“ wirklich löschen?", device.Name), Ui.AppName,
                MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
            _store.Devices.Remove(device);
            SaveAndRebuild();
            SetMessage(L.F("{0} gelöscht.", device.Name), Ui.Muted);
        }

        /// <summary>Innerhalb der eigenen Gruppe nach oben/unten (tauscht mit dem Nachbarn derselben Gruppe).</summary>
        private void MoveDevice(Device device, int delta)
        {
            var same = _store.Devices.Where(d => Device.SameGroup(d.Group, device.Group)).ToList();
            int i = same.IndexOf(device), j = i + delta;
            if (i < 0 || j < 0 || j >= same.Count) return;
            int a = _store.Devices.IndexOf(device), b = _store.Devices.IndexOf(same[j]);
            _store.Devices[a] = same[j];
            _store.Devices[b] = device;
            SaveAndRebuild();
        }

        private bool CanMove(Device device, int delta)
        {
            var same = _store.Devices.Where(d => Device.SameGroup(d.Group, device.Group)).ToList();
            int j = same.IndexOf(device) + delta;
            return same.IndexOf(device) >= 0 && j >= 0 && j < same.Count;
        }

        // ================================================================== Ziehen und Ablegen

        private void SetDropMark(DeviceRow row, int mark)
        {
            if (row.DropMark != mark) { row.DropMark = mark; row.Invalidate(); }
        }

        private void SetDropHighlight(GroupHeader header, bool on)
        {
            if (header.DropHighlight != on) { header.DropHighlight = on; header.Invalidate(); }
        }

        private void RowDragOver(DeviceRow target, DragEventArgs e)
        {
            var dragged = DeviceRow.Dragged(e);
            if (dragged == null || dragged == target) { e.Effect = DragDropEffects.None; SetDropMark(target, 0); return; }
            var p = target.PointToClient(new Point(e.X, e.Y));
            SetDropMark(target, p.Y < target.Height / 2 ? -1 : 1);
            e.Effect = DragDropEffects.Move;
            ScrollWhileDragging();
        }

        private void RowDrop(DeviceRow target, DragEventArgs e)
        {
            var dragged = DeviceRow.Dragged(e);
            bool after = target.DropMark > 0;
            SetDropMark(target, 0);
            if (dragged == null || dragged == target) return;
            var device = dragged.Device;
            var next = target.Device;
            // erst nach dem Ablegen neu aufbauen
            BeginInvoke(new Action(() => MoveNextTo(device, next, after)));
        }

        private void HeaderDragOver(GroupHeader header, DragEventArgs e)
        {
            // Gruppe auf Gruppe: Reihenfolge ändern ("Ohne Gruppe" bleibt am Ende)
            string draggedGroup = GroupHeader.DraggedGroup(e);
            if (draggedGroup != null)
            {
                bool valid = !Device.SameGroup(draggedGroup, header.Group);
                e.Effect = valid ? DragDropEffects.Move : DragDropEffects.None;
                int mark = 0;
                if (valid)
                {
                    var p = header.PointToClient(new Point(e.X, e.Y));
                    mark = header.Group.Length == 0 ? -1 : (p.Y < header.Height / 2 ? -1 : 1);
                }
                if (header.DropMark != mark) { header.DropMark = mark; header.Invalidate(); }
                if (valid) ScrollWhileDragging();
                return;
            }
            var dragged = DeviceRow.Dragged(e);
            bool ok = dragged != null;
            e.Effect = ok ? DragDropEffects.Move : DragDropEffects.None;
            SetDropHighlight(header, ok);
            if (ok) ScrollWhileDragging();
        }

        private void HeaderDrop(GroupHeader header, DragEventArgs e)
        {
            string draggedGroup = GroupHeader.DraggedGroup(e);
            if (draggedGroup != null)
            {
                bool after = header.DropMark > 0;
                header.DropMark = 0;
                header.Invalidate();
                if (Device.SameGroup(draggedGroup, header.Group)) return;
                string target = header.Group;
                BeginInvoke(new Action(() => MoveGroupNextTo(draggedGroup, target, after)));
                return;
            }
            var dragged = DeviceRow.Dragged(e);
            SetDropHighlight(header, false);
            if (dragged == null) return;
            var device = dragged.Device;
            string group = header.Group;
            BeginInvoke(new Action(() => MoveToGroupEnd(device, group)));
        }

        /// <summary>Gerät vor bzw. hinter ein anderes Gerät setzen und in dessen Gruppe übernehmen.</summary>
        private void MoveNextTo(Device device, Device target, bool after)
        {
            bool groupChanged = !Device.SameGroup(device.Group, target.Group);
            _store.Devices.Remove(device);
            int i = _store.Devices.IndexOf(target);
            if (i < 0) _store.Devices.Add(device);
            else _store.Devices.Insert(after ? i + 1 : i, device);
            device.Group = target.Group;
            SaveAndRebuild();
            if (groupChanged) SetMessage(device.Group.Length > 0 ? L.F("{0} ist jetzt in der Gruppe „{1}“.", device.Name, device.Group) : L.F("{0} ist jetzt ohne Gruppe.", device.Name), Ui.Muted);
        }

        /// <summary>Gerät in eine Gruppe verschieben (Ablegen auf der Gruppen-Überschrift): dort alphabetisch einordnen
        /// (globale Vorgabe „Reihenfolge per Drag and Drop“, ab 1.137; vorher ans Ende der Gruppe).</summary>
        private void MoveToGroupEnd(Device device, string group)
        {
            if (Device.SameGroup(device.Group, group)) return;
            _store.Devices.Remove(device);
            var cmp = StringComparer.CurrentCultureIgnoreCase;
            int next = _store.Devices.FindIndex(d => Device.SameGroup(d.Group, group) && cmp.Compare(d.Name, device.Name) > 0);
            int last = _store.Devices.FindLastIndex(d => Device.SameGroup(d.Group, group));
            if (next >= 0) _store.Devices.Insert(next, device);
            else if (last < 0) _store.Devices.Add(device);
            else _store.Devices.Insert(last + 1, device);
            device.Group = group;
            SaveAndRebuild();
            SetMessage(group.Length > 0 ? L.F("{0} ist jetzt in der Gruppe „{1}“.", device.Name, group) : L.F("{0} ist jetzt ohne Gruppe.", device.Name), Ui.Muted);
        }

        /// <summary>Gruppe vor bzw. hinter eine andere setzen; Ziel "" (Ohne Gruppe) = ans Ende.</summary>
        private void MoveGroupNextTo(string group, string target, bool after)
        {
            var order = _store.Groups();
            string moving = order.FirstOrDefault(g => Device.SameGroup(g, group));
            if (moving == null) return;
            order.Remove(moving);
            int i = target.Length == 0 ? order.Count : order.FindIndex(g => Device.SameGroup(g, target));
            if (i < 0) i = order.Count;
            else if (after && target.Length > 0) i++;
            order.Insert(Math.Min(i, order.Count), moving);
            _store.SetGroupOrder(order);
            SaveAndRebuild();
        }

        /// <summary>Nur die Geräte einer Gruppe neu ordnen; die übrigen behalten ihre Plätze.</summary>
        private void SortGroup(string group, string by, Func<List<Device>, IEnumerable<Device>> order)
        {
            var slots = new List<int>();
            for (int i = 0; i < _store.Devices.Count; i++)
                if (Device.SameGroup(_store.Devices[i].Group, group)) slots.Add(i);
            var sorted = order(slots.Select(slot => _store.Devices[slot]).ToList()).ToList();
            for (int n = 0; n < slots.Count; n++) _store.Devices[slots[n]] = sorted[n];
            SaveAndRebuild();
            SetMessage(L.F("Gruppe „{0}“ sortiert: {1}.", group.Length > 0 ? group : L.T("Ohne Gruppe"), by), Ui.Muted);
        }

        private void MoveGroup(string group, int delta)
        {
            var order = _store.Groups();
            int i = order.FindIndex(g => Device.SameGroup(g, group)), j = i + delta;
            if (i < 0 || j < 0 || j >= order.Count) return;
            string t = order[i]; order[i] = order[j]; order[j] = t;
            _store.SetGroupOrder(order);
            SaveAndRebuild();
        }

        /// <summary>Beim Ziehen am oberen bzw. unteren Rand der Liste weiterscrollen.</summary>
        private void ScrollWhileDragging()
        {
            var p = _list.PointToClient(Cursor.Position);
            int zone = S(40), step = S(24);
            int y = -_list.AutoScrollPosition.Y;
            if (p.Y < zone) y -= step;
            else if (p.Y > _list.ClientSize.Height - zone) y += step;
            else return;
            _list.AutoScrollPosition = new Point(0, Math.Max(0, y));
        }

        // ================================================================== Gruppen

        /// <summary>Schalter "Alle wecken" in der Zeile: sofort speichern, ohne die Liste neu aufzubauen.</summary>
        private void SetInAll(DeviceRow row)
        {
            row.Device.InAll = row.InAllSwitch;
            try { _store.Save(); }
            catch (Exception ex) { SetMessage(L.T("Speichern fehlgeschlagen: ") + ex.Message, Ui.Red); return; }
            _wakeAll.Enabled = _store.Devices.Any(d => d.InAll);
            UpdateWakeAllText();
            SetMessage(L.F(row.Device.InAll ? "{0} ist bei „Alle wecken“ dabei." : "{0} ist nicht mehr bei „Alle wecken“ dabei.", row.Device.Name), Ui.Muted);
        }

        /// <summary>Anzahl auf dem Knopf: "Alle wecken (4)".</summary>
        private void UpdateWakeAllText()
        {
            int n = _store.Devices.Count(d => d.InAll);
            _wakeAll.Text = n > 0 ? L.T("Alle wecken") + " (" + n + ")" : L.T("Alle wecken");
        }

        private void SetGroup(Device device, string group)
        {
            device.Group = group ?? "";
            SaveAndRebuild();
            SetMessage(device.Group.Length > 0 ? L.F("{0} ist jetzt in der Gruppe „{1}“.", device.Name, device.Group) : L.F("{0} ist jetzt ohne Gruppe.", device.Name), Ui.Muted);
        }

        /// <summary>Leere Gruppe anlegen; Geräte kommen per Ziehen, "In Gruppe" oder beim Bearbeiten hinein.</summary>
        private void NewGroup()
        {
            string name = TextPrompt.Ask(this, L.T("Neue Gruppe"), L.T("Name der neuen Gruppe:"), "");
            if (string.IsNullOrEmpty(name)) return;
            if (_store.Groups().Any(g => Device.SameGroup(g, name)))
            {
                SetMessage(L.F("Die Gruppe „{0}“ gibt es schon.", name), Ui.Yellow);
                return;
            }
            var order = _store.Groups();
            order.Add(name);
            _store.SetGroupOrder(order);
            SaveAndRebuild();
            SetMessage(L.F("Gruppe „{0}“ angelegt – Geräte einfach auf die Überschrift ziehen.", name), Ui.Muted);
        }

        private void ToggleGroup(GroupHeader header)
        {
            if (header.Collapsed) _store.Collapsed.Remove(header.Group);
            else _store.Collapsed.Add(header.Group);
            SaveAndRebuild();
        }

        private void RenameGroup(string group)
        {
            string name = TextPrompt.Ask(this, L.T("Gruppe umbenennen"), L.F("Neuer Name der Gruppe „{0}“:", group), group);
            if (string.IsNullOrEmpty(name) || name == group) return;
            // gibt es den Namen schon, landen die Geräte in dieser Gruppe (zusammenführen)
            string target = _store.Groups().FirstOrDefault(g => Device.SameGroup(g, name)) ?? name;
            _store.SetGroupOrder(_store.Groups().Select(g => Device.SameGroup(g, group) ? target : g));
            foreach (var dev in _store.Devices.Where(x => Device.SameGroup(x.Group, group))) dev.Group = target;
            if (_store.Collapsed.Remove(group)) _store.Collapsed.Add(target);
            SaveAndRebuild();
            SetMessage(L.F("Gruppe umbenannt: „{0}“ → „{1}“.", group, target), Ui.Muted);
        }

        private void DissolveGroup(string group)
        {
            if (MessageBox.Show(this, L.F("Gruppe „{0}“ auflösen? Die Geräte bleiben erhalten und stehen danach unter „Ohne Gruppe“.", group), Ui.AppName,
                MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
            foreach (var dev in _store.Devices.Where(x => Device.SameGroup(x.Group, group))) dev.Group = "";
            _store.RemoveGroup(group);
            SaveAndRebuild();
            SetMessage(L.F("Gruppe „{0}“ aufgelöst.", group), Ui.Muted);
        }

        private void ShowGroupMenu(GroupHeader header, Point location)
        {
            var b = new ModernMenuBuilder(this);
            var menu = b.CreateMenu();
            string g = header.Group;
            menu.Items.Add(b.Item(L.T("Gruppe wecken"), MenuHelper.Wake, () => WakeGroup(header)));
            menu.Items.Add(b.Item(header.Collapsed ? L.T("Aufklappen") : L.T("Zuklappen"), header.Collapsed ? MenuHelper.ChevronDown : MenuHelper.ChevronRight, () => ToggleGroup(header)));
            menu.Items.Add(new ToolStripSeparator());
            var groups = _store.Groups();
            int gi = groups.FindIndex(x => Device.SameGroup(x, g));
            var gUp = b.Item(L.T("Gruppe nach oben"), MenuHelper.Up, () => MoveGroup(g, -1));
            gUp.Enabled = gi > 0;
            var gDown = b.Item(L.T("Gruppe nach unten"), MenuHelper.Down, () => MoveGroup(g, 1));
            gDown.Enabled = gi >= 0 && gi < groups.Count - 1;
            menu.Items.Add(gUp);
            menu.Items.Add(gDown);
            // Geräte nur dieser Gruppe sortieren
            var sortGroup = b.Item(L.T("Geräte sortieren"), MenuHelper.Sort, null);
            sortGroup.DropDownItems.Add(b.Item(L.T("Nach Name (A–Z)"), MenuHelper.Sort, () => SortGroup(g, L.T("Name"),
                list => list.OrderBy(d => d.Name, StringComparer.CurrentCultureIgnoreCase))));
            sortGroup.DropDownItems.Add(b.Item(L.T("Nach IP-Adresse"), MenuHelper.Sort, () => SortGroup(g, L.T("IP-Adresse"),
                list => list.OrderBy(d => IpKey(d)).ThenBy(d => d.Name, StringComparer.CurrentCultureIgnoreCase))));
            b.StyleDropDown(sortGroup);
            sortGroup.Enabled = header.Rows.Count > 1;
            menu.Items.Add(sortGroup);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(b.Item(L.T("Umbenennen …"), MenuHelper.Edit, () => RenameGroup(g)));
            menu.Items.Add(b.Item(L.T("Verknüpfung auf dem Desktop"), MenuHelper.Link, () => CreateShortcut(L.T("Gruppe") + " " + g, "\"/gruppe:" + g + "\"")));
            var off = b.Item(L.T("Gruppe herunterfahren …"), MenuHelper.Power, () => ShutdownGroup(header));
            off.Enabled = header.Rows.Any(r => r.Device.AllowShutdown || r.Device.UseIpmi);
            menu.Items.Add(off);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(b.Item(L.T("Gruppe auflösen …"), MenuHelper.Delete, () => DissolveGroup(g)));
            menu.Closed += (s, e) => BeginInvoke(new Action(menu.Dispose));
            MenuHelper.ShowOnScreen(menu, header, location);
        }

        private void ImportScripts()
        {
            // moderner Ordnerdialog (wie im Explorer) statt der alten Baumansicht
            // ab 1.140 die Skripte selbst auswählen (eins oder mehrere, beliebiger Name) statt eines Ordners
            string[] files;
            using (var dlg = new OpenFileDialog { Title = L.T("Alte Wake-on-LAN-Skripte auswählen (auch mehrere)"), Filter = L.T("Batch-Skripte") + " (*.bat; *.cmd)|*.bat;*.cmd", CheckFileExists = true, Multiselect = true })
            {
                if (dlg.ShowDialog(this) != DialogResult.OK || dlg.FileNames.Length == 0) return;
                files = dlg.FileNames;
            }
            {
                string summary;
                List<Device> found;
                try { found = ScriptImport.Read(files, out summary); }
                catch (Exception ex)
                {
                    MessageBox.Show(this, L.T("Die Skripte konnten nicht gelesen werden:") + "\r\n\r\n" + ex.Message, Ui.AppName, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
                int added = 0, skipped = 0;
                string localTool = LocalIpmiTool();
                foreach (var d in found)
                {
                    if (_store.Find(d.Name) != null) { skipped++; continue; }
                    d.IpmiTool = localTool; // ipmitool-Pfad nie aus dem Skript übernehmen
                    _store.Devices.Add(d);
                    added++;
                }
                if (found.Count == 0)
                {
                    MessageBox.Show(this, summary ?? L.T("In den ausgewählten Dateien wurden keine Geräte gefunden."), Ui.AppName, MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }
                SaveAndRebuild();
                SetMessage(summary + ": " + L.F("{0} übernommen", added) + (skipped > 0 ? ", " + L.F("{0} schon vorhanden", skipped) : "") + ".", Ui.Green);
            }
        }

        /// <summary>ipmitool-Pfad aus der lokalen Einstellung (erstes eigenes IPMI-Gerät mit vorhandenem Programm, sonst Standard).</summary>
        private string LocalIpmiTool()
        {
            foreach (var d in _store.Devices)
                if (!string.IsNullOrEmpty(d.IpmiTool) && System.IO.File.Exists(d.IpmiTool)) return d.IpmiTool;
            return Device.DefaultIpmiTool;
        }

        private void SaveAndRebuild()
        {
            try { _store.Save(); }
            catch (Exception ex)
            {
                MessageBox.Show(this, L.T("Die Geräteliste konnte nicht gespeichert werden:") + "\r\n" + _store.FilePath + "\r\n\r\n" + ex.Message,
                    Ui.AppName, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
            BuildRows();
        }

        // ================================================================== Menüs

        private void ShowRowMenu(DeviceRow row, Point location)
        {
            var menu = BuildRowMenu(row);
            menu.Closed += (s, e) => BeginInvoke(new Action(menu.Dispose));
            MenuHelper.ShowOnScreen(menu, row, location);
        }

        private ContextMenuStrip BuildRowMenu(DeviceRow row)
        {
            var b = new ModernMenuBuilder(this);
            var menu = b.CreateMenu();
            var d = row.Device;
            menu.Items.Add(b.Item(L.T("Wecken"), MenuHelper.Wake, () => Wake(row, null)));
            menu.Items.Add(b.Item(L.T("Bearbeiten …"), MenuHelper.Edit, () => EditDevice(d)));
            menu.Items.Add(b.Item(L.T("Duplizieren …"), MenuHelper.Copy, () => DuplicateDevice(d)));
            menu.Items.Add(new ToolStripSeparator());
            var up = b.Item(L.T("Nach oben"), MenuHelper.Up, () => MoveDevice(d, -1));
            up.Enabled = CanMove(d, -1);
            var down = b.Item(L.T("Nach unten"), MenuHelper.Down, () => MoveDevice(d, 1));
            down.Enabled = CanMove(d, 1);
            menu.Items.Add(up);
            menu.Items.Add(down);
            // In Gruppe verschieben: vorhandene Gruppen, neue Gruppe, ohne Gruppe
            var move = b.Item(L.T("In Gruppe"), MenuHelper.Group, null);
            foreach (string g in _store.Groups())
            {
                string group = g;
                var item = b.Item(group, MenuHelper.Group, () => SetGroup(d, group));
                item.Enabled = !Device.SameGroup(d.Group, group);
                move.DropDownItems.Add(item);
            }
            if (move.DropDownItems.Count > 0) move.DropDownItems.Add(new ToolStripSeparator());
            move.DropDownItems.Add(b.Item(L.T("Neue Gruppe …"), MenuHelper.Add, () =>
            {
                string name = TextPrompt.Ask(this, L.T("Neue Gruppe"), L.F("Name der neuen Gruppe für „{0}“:", d.Name), "");
                if (string.IsNullOrEmpty(name)) return;
                SetGroup(d, _store.Groups().FirstOrDefault(x => Device.SameGroup(x, name)) ?? name);
            }));
            var none = b.Item(L.T("Ohne Gruppe"), MenuHelper.Delete, () => SetGroup(d, ""));
            none.Enabled = d.Group.Trim().Length > 0;
            move.DropDownItems.Add(none);
            b.StyleDropDown(move);
            menu.Items.Add(move);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(b.Item(L.T("Verknüpfung auf dem Desktop"), MenuHelper.Link, () => CreateShortcut(d.Name, "\"" + d.Name + "\"")));
            if (d.AllowShutdown || d.UseIpmi)
            {
                menu.Items.Add(new ToolStripSeparator());
                if (d.AllowShutdown)
                {
                    menu.Items.Add(b.Item(L.T("Herunterfahren …"), MenuHelper.Power, () => Shutdown(row, false, false)));
                    menu.Items.Add(b.Item(L.T("Neu starten …"), MenuHelper.Refresh, () => Shutdown(row, true, false)));
                }
                if (d.UseIpmi)
                    menu.Items.Add(b.Item(L.T("Über IPMI herunterfahren …"), MenuHelper.Power, () => Shutdown(row, false, true)));
            }
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(b.Item(L.T("Löschen …"), MenuHelper.Delete, () => DeleteDevice(d)));
            return menu;
        }

        // ================================================================== Steuerung per Handy

        /// <summary>Webserver nach den Einstellungen (neu) starten; Zertifikat laden kann dauern -> im Hintergrund.</summary>
        /// <summary>Startet den Webserver im Hintergrund neu; done (optional) bekommt danach den Fehler bzw. null.</summary>
        private void StartRemote(Action<string> done = null, bool chosen = false)
        {
            int generation = ++_webGeneration;
            if (_web != null) { _web.Dispose(); _web = null; }
            if (_pendingWeb != null) { _pendingWeb.Dispose(); _pendingWeb = null; }
            _webError = null;
            if (_demo || !_store.Remote.Enabled) { UpdateTray(); if (done != null) done(null); return; }
            var server = new WebServer(_store.Remote, this);
            _pendingWeb = server;
            ThreadPool.QueueUserWorkItem(_ =>
            {
                string error = null;
                try { server.Start(chosen); }
                catch (Exception ex) { error = ex.Message; }
                Post(() =>
                {
                    if (_pendingWeb == server) _pendingWeb = null;
                    if (generation != _webGeneration || IsDisposed) { server.Dispose(); return; }
                    if (error != null)
                    {
                        server.Dispose();
                        _webError = error;
                        SetMessage(L.T("Steuerung per Handy") + ": " + error, Ui.Red);
                        History.Add("Handy", L.De("Start fehlgeschlagen: {0}", error));
                        if (!Visible) Notify(L.T("Steuerung per Handy") + ": " + error, ToolTipIcon.Warning);
                    }
                    else
                    {
                        _web = server;
                        CheckFirewallLater();
                    }
                    UpdateTray();
                    if (done != null) done(error);
                });
            });
        }

        /// <summary>Fehlt die Firewall-Freigabe (z. B. nach dem Verschieben des Programms), einen Hinweis zeigen.</summary>
        private void CheckFirewallLater()
        {
            int port = _store.Remote.Port;
            bool internet = _store.Remote.InternetActive;
            ThreadPool.QueueUserWorkItem(_ =>
            {
                string problem = Firewall.Problem(port, internet);
                if (problem == null) return;
                Post(() => SetMessage(L.F("Steuerung per Handy: {0} (siehe „Steuerung per Handy“ in der Navigation).", problem), Ui.Yellow));
            });
        }

        private void OpenRemoteSettings()
        {
            if (FocusOpenDialog()) return;
            if (!Visible) ShowFromTray();
            var f = new RemoteForm(_store, _demo, _demo || _web != null, _webError);
            // "Speichern" übernimmt und startet den Server neu, die Seite bleibt offen (globale Vorgabe)
            // der Server startet im Hintergrund: Ergebnis erst melden, wenn der Start fertig ist
            f.Saved = report =>
            {
                string saveError = null;
                try { _store.Save(); }
                catch (Exception ex) { saveError = L.T("Speichern fehlgeschlagen: ") + ex.Message; }
                StartRemote(startError =>
                {
                    UpdateTray();
                    string text = _store.Remote.Enabled ? L.F("Gespeichert – Steuerung per Handy: {0}", _store.Remote.Url(_store.Remote.Address)) : L.T("Gespeichert – Steuerung per Handy ausgeschaltet.");
                    report(Tuple.Create(_web != null, saveError ?? startError, text));
                }, true);
            };
            ShowView(_navRemote, f, null);
        }

        /// <summary>Symbol im Infobereich: dauerhaft, solange das Programm im Hintergrund weiterläuft oder versteckt ist.</summary>
        private void UpdateTray()
        {
            if (_notifier == null || IsDisposed) return;
            bool persistent = KeepRunning || !Visible;
            if (persistent && _trayMenu == null) _trayMenu = BuildTrayMenu();
            string tip = Ui.AppName;
            if (_store.Remote.Enabled) tip += _web != null ? L.F(" – Handy: Port {0}", _web.Port) : L.T(" – Handy: nicht gestartet");
            _notifier.SetPersistent(persistent, _trayMenu, tip);
        }

        private ContextMenuStrip BuildTrayMenu()
        {
            var b = new ModernMenuBuilder(this);
            var menu = b.CreateMenu();
            // Kopf: Icon, Name, Version und Status (wie Monitor Dimmer und WindowGrid)
            Image appIcon = null;
            try { using (var ico = new Icon(Icon.ExtractAssociatedIcon(Application.ExecutablePath), 64, 64)) appIcon = ico.ToBitmap(); } catch { }
            string version = "v" + Ui.DisplayVersion;
            var header = new MenuHeader(b.Theme, b.Scale, appIcon)
            {
                Title = Ui.AppName,
                Version = version,
                Badge = !_demo && UpdateCheck.IsElevated ? "ADMIN" : null // läuft mit Administratorrechten
            };
            menu.Items.Add(header);
            menu.Items.Add(new ToolStripSeparator());
            // fett "Update auf x installieren …" (nur wenn eine neue Version gefunden wurde) steht unten über "Info"
            var update = b.Item(L.T("Update installieren …"), MenuHelper.Download, () => { ShowFromTray(); var t = InstallUpdate(); });
            update.Font = new Font(menu.Font, FontStyle.Bold);
            menu.Opening += (s, e) =>
            {
                bool on = _update != null && !_installing;
                update.Visible = on;
                if (on) update.Text = L.F("Update auf {0} installieren …", Ui.ShortVersion(_update.Version));
                // neue Version auch im Kopf: "v1.97 → 1.98" in Akzentfarbe
                header.VersionHighlight = on;
                header.Version = on ? version + " \u2192 " + Ui.ShortVersion(_update.Version) : version;
                // Status: Steuerung per Handy (die Online-Anzeige der Geräte wäre im Hintergrund veraltet)
                if (!_store.Remote.Enabled) { header.Status = L.T("Steuerung per Handy aus"); header.StatusColor = MenuHeader.StatusOff; }
                else if (_web != null) { header.Status = L.F("Steuerung per Handy an · Port {0}", _web.Port); header.StatusColor = MenuHeader.StatusActive; }
                else { header.Status = L.T("Steuerung per Handy nicht gestartet"); header.StatusColor = MenuHeader.StatusError; }
                header.Size = header.GetPreferredSize(Size.Empty);
            };
            // "Öffnen" fett: dasselbe wie ein Klick auf das Symbol
            var open = b.Item(L.T("Öffnen"), MenuHelper.Open, ShowFromTray);
            open.Font = new Font(menu.Font, FontStyle.Bold);
            menu.Items.Add(open);
            // Aufbau (für alle Programme gleich): Öffnen, Einstellungen | Funktionen | Mit Windows starten (Programm-Schalter)
            // | Update, Info, Beenden
            menu.Items.Add(b.Item(L.T("Einstellungen …"), MenuHelper.Settings, () => { ShowFromTray(); ShowSettings(); }));
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(b.Item(L.T("Alle wecken"), MenuHelper.Wake, () => { WakeAll(); }));
            menu.Items.Add(new ToolStripSeparator());
            // Mit Windows starten (gleicher Schalter wie unter Einstellungen > Allgemein): startet im Infobereich
            GlyphMenuItem autostart = null;
            autostart = b.Item(L.T("Mit Windows starten"), MenuHelper.Startup, () =>
            {
                ToggleAutostart();
                autostart.ToggleOn = !_demo && Autostart.Enabled; // Menü bleibt offen: Schalter sofort neu zeichnen
                autostart.Invalidate();
            });
            autostart.IsToggle = true;
            autostart.ShortcutKeyDisplayString = "\u2007\u2007\u2007\u2007\u2007\u2007"; // Platz rechts für den Schalter
            menu.Items.Add(autostart);
            menu.Opening += (s, e) =>
            {
                autostart.ToggleOn = !_demo && Autostart.Enabled;
            };
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(update);
            menu.Items.Add(b.Item(L.F("Info über {0}", Ui.AppName), MenuHelper.Info, () => AboutDialog.ShowFor(Visible ? this : null)));
            menu.Items.Add(b.Item(L.T("Beenden"), MenuHelper.Power, ExitProgram));
            return menu;
        }

        /// <summary>Tray-Menü: "Mit Windows starten" umschalten.</summary>
        private void ToggleAutostart()
        {
            if (_demo) return;
            try { Autostart.Set(!Autostart.Enabled); }
            catch (Exception ex) { MessageBox.Show(Visible ? this : null, L.T("Autostart konnte nicht eingerichtet werden: ") + ex.Message, Ui.AppName, MessageBoxButtons.OK, MessageBoxIcon.Warning); }
        }

        /// <summary>
        /// Aufruf aus dem Webserver (anderer Thread) im Fenster-Thread ausführen, in der Sprache der Anfrage (ab 1.120:
        /// die Handy-Seite kann eine andere Sprache haben als das Fenster; gilt nur während des Aufrufs).
        /// </summary>
        private string OnUi(Func<string> f, string fallback)
        {
            if (IsDisposed || !IsHandleCreated) return fallback;
            if (!InvokeRequired) return f();
            L.Language lang = L.ThreadLanguage;
            Func<string> g = () =>
            {
                L.Language before = L.SetThreadLanguage(lang);
                try { return f(); }
                finally { L.SetThreadLanguage(before); }
            };
            try { return (string)Invoke(g); }
            catch (Exception) { return fallback; }
        }

        string IRemoteHost.Snapshot()
        {
            return OnUi(BuildSnapshot, "{\"error\":" + Json.Str(L.T("Programm wird beendet")) + "}");
        }

        string IRemoteHost.Act(string action, string name, string mode)
        {
            return OnUi(() => RemoteAct(action, name ?? "", mode ?? ""), Answer(false, L.T("Das Programm wird gerade beendet.")));
        }

        string IRemoteHost.ThemeCss()
        {
            return OnUi(BuildThemeCss, "");
        }

        void IRemoteHost.Log(string text)
        {
            History.Add("Handy", text);
        }

        /// <summary>Prüfwert des Kennworts beim Anmelden auf das neue Format umgestellt: im UI-Thread übernehmen und speichern.</summary>
        void IRemoteHost.PinUpgraded(string oldHash, string newHash)
        {
            Post(() =>
            {
                if (_store.Remote.PinHash != oldHash) return; // inzwischen anderes Kennwort gespeichert
                _store.Remote.PinHash = newHash;
                try { _store.Save(); } catch { }
            });
        }

        private static string Answer(bool ok, string text)
        {
            return "{\"ok\":" + Json.Bool(ok) + ",\"text\":" + Json.Str(text) + "}";
        }

        /// <summary>Geräte nach Gruppen (Reihenfolge wie im Fenster) mit Status als JSON für die Handy-Seite.</summary>
        private string BuildSnapshot()
        {
            var sb = new StringBuilder();
            string msgKind = _messageKind;
            sb.Append("{\"app\":").Append(Json.Str(Ui.AppName))
              .Append(",\"pc\":").Append(Json.Str(Environment.MachineName))
              .Append(",\"version\":").Append(Json.Str(Ui.DisplayVersion))
              .Append(",\"year\":").Append(DateTime.Now.Year)
              .Append(",\"all\":").Append(_store.Devices.Count(d => d.InAll))
              .Append(",\"message\":").Append(Json.Str(_messageText))
              .Append(",\"messageKind\":").Append(Json.Str(msgKind))
              .Append(",\"groups\":[");
            bool grouped = _store.Groups().Count > 0;
            var sections = grouped ? _store.Groups().Concat(new[] { "" }).ToList() : new List<string> { "" };
            bool firstGroup = true;
            foreach (string g in sections)
            {
                var devices = _store.Devices.Where(d => Device.SameGroup(d.Group, g)).ToList();
                if (devices.Count == 0) continue;
                if (!firstGroup) sb.Append(',');
                firstGroup = false;
                sb.Append("{\"name\":").Append(Json.Str(g))
                  .Append(",\"title\":").Append(Json.Str(grouped ? (g.Length > 0 ? g : L.T("Ohne Gruppe")) : ""))
                  .Append(",\"devices\":[");
                for (int i = 0; i < devices.Count; i++)
                {
                    var d = devices[i];
                    var row = _rows.FirstOrDefault(r => r.Device == d);
                    string kind = "unknown", text = d.HasStatusTarget ? L.T("Prüfe …") : L.T("Kein Status");
                    if (row != null) text = row.WebStatus(out kind);
                    // Ergebnis deutsch gespeichert, in der Sprache der Anfrage angezeigt (wie der Verlauf)
                    string error = row != null && !row.LastResultOk ? L.Shown(row.LastResultDe) : "";
                    if (i > 0) sb.Append(',');
                    sb.Append("{\"name\":").Append(Json.Str(d.Name))
                      .Append(",\"kind\":").Append(Json.Str(kind))
                      .Append(",\"text\":").Append(Json.Str(text))
                      .Append(",\"ip\":").Append(Json.Str(d.Host.Length > 0 ? d.Host : d.LastIp))
                      .Append(",\"inAll\":").Append(Json.Bool(d.InAll))
                      .Append(",\"shutdown\":").Append(Json.Bool(d.AllowShutdown))
                      .Append(",\"ipmi\":").Append(Json.Bool(d.UseIpmi))
                      .Append(",\"error\":").Append(Json.Str(error))
                      .Append('}');
                }
                sb.Append("]}");
            }
            sb.Append("]}");
            return sb.ToString();
        }

        private string RemoteAct(string action, string name, string mode)
        {
            const string via = "Handy";
            if (_updateGate && (action == "wake" || action == "group" || action == "all" || action == "shutdown"))
                return Answer(false, GateText);
            switch (action)
            {
                case "wake":
                    {
                        var row = _rows.FirstOrDefault(r => string.Equals(r.Device.Name, name, StringComparison.OrdinalIgnoreCase));
                        if (row == null) return Answer(false, L.F("„{0}“ ist nicht in der Liste.", name));
                        if (row.Busy) return Answer(true, L.F("{0} wird gerade geweckt.", row.Device.Name));
                        Wake(row, null, via);
                        return Answer(true, L.F("Wecke {0} …", row.Device.Name));
                    }
                case "group":
                    {
                        var rows = _rows.Where(r => Device.SameGroup(r.Device.Group, name)).ToList();
                        if (rows.Count == 0) return Answer(false, L.T("In dieser Gruppe sind keine Geräte."));
                        string title = name.Length > 0 ? name : L.T("Ohne Gruppe");
                        var header = _headers.FirstOrDefault(h => Device.SameGroup(h.Group, name));
                        WakeMany(rows, L.F("Gruppe „{0}“", title), header != null ? header.WakeButton : null, via);
                        return Answer(true, L.F(rows.Count == 1 ? "{0}: wecke {1} Gerät …" : "{0}: wecke {1} Geräte …", L.F("Gruppe „{0}“", title), rows.Count));
                    }
                case "all":
                    {
                        var rows = _rows.Where(r => r.Device.InAll).ToList();
                        if (rows.Count == 0) return Answer(false, L.T("Kein Gerät ist für „Alle wecken“ vorgesehen."));
                        WakeMany(rows, L.T("Alle wecken"), _wakeAll, via);
                        return Answer(true, L.F(rows.Count == 1 ? "Wecke {0} Gerät …" : "Wecke {0} Geräte …", rows.Count));
                    }
                case "shutdown":
                    {
                        var d = _store.Find(name);
                        if (d == null) return Answer(false, L.F("„{0}“ ist nicht in der Liste.", name));
                        bool ipmi = mode == "ipmi", restart = mode == "restart";
                        if (ipmi ? !d.UseIpmi : !d.AllowShutdown) return Answer(false, L.F("Für {0} ist das nicht eingerichtet.", d.Name));
                        DoShutdown(d, restart, ipmi, via);
                        return Answer(true, d.Name + ": " + L.T(ipmi ? "über IPMI herunterfahren" : restart ? "neu starten" : "herunterfahren") + " …");
                    }
            }
            return Answer(false, L.T("Unbekannte Aktion."));
        }

        /// <summary>Windows-Akzentfarbe für die Handy-Seite (hell und dunkel), wie im Fenster.</summary>
        private string BuildThemeCss()
        {
            Accent.Refresh();
            var p = Accent.Palette;
            Color light = p != null ? p[4] : Color.FromArgb(37, 99, 235);
            Color lightHover = p != null ? p[5] : Color.FromArgb(29, 78, 216);
            Color lightText = p != null ? p[5] : Color.FromArgb(29, 78, 216);
            Color dark = p != null ? p[1] : Color.FromArgb(96, 165, 250);
            Color darkHover = p != null ? p[2] : Color.FromArgb(147, 180, 255);
            Color darkText = p != null ? p[1] : Color.FromArgb(147, 180, 255);
            Func<Color, string> hex = c => "#" + c.R.ToString("X2") + c.G.ToString("X2") + c.B.ToString("X2");
            Func<Color, string> on = c => Accent.Luminance(c) > 0.5 ? "#141414" : "#FFFFFF";
            return ":root{--akzent:" + hex(light) + ";--akzent-hover:" + hex(lightHover) + ";--akzent-schrift:" + hex(lightText) + ";--auf-akzent:" + on(light) + "}\n" +
                "@media (prefers-color-scheme: dark){:root{--akzent:" + hex(dark) + ";--akzent-hover:" + hex(darkHover) + ";--akzent-schrift:" + hex(darkText) + ";--auf-akzent:" + on(dark) + "}}\n";
        }

        // ================================================================== Beispieldaten (Screenshots)

        /// <summary>Feste Zustände für die Screenshots: online, wird geweckt, ausgeschaltet, keine Antwort, kein Status.</summary>
        internal void ApplyDemoStatus()
        {
            foreach (var r in _rows)
            {
                switch (r.Device.Name)
                {
                    case "Spiele-PC": r.SetStatus(DeviceState.Online, ""); break;
                    case "Büro-Laptop": r.SetStatus(DeviceState.Offline, ""); r.WakeStart = DateTime.Now.AddSeconds(-12); break;
                    case "Medienserver": r.SetStatus(DeviceState.Online, ""); break;
                    case "Hyper-V-Host": r.SetStatus(DeviceState.PowerOff, ""); break;
                    case "NAS": r.SetStatus(DeviceState.Offline, ""); break;
                }
            }
            foreach (var h in _headers) h.Invalidate();
            SetMessage("Büro-Laptop: 2 Weckpakete gesendet (2 Netzwerkkarten) · Port 445 angestoßen", Ui.Green);
        }

        /// <summary>
        /// Screenshots: eine Ansicht im Hauptfenster öffnen, so wie man sie im Programm sieht
        /// ("geraet" = Gerät bearbeiten, "zeitplaene", "handy"; alles andere = Geräteliste).
        /// </summary>
        internal void DemoShowView(string what, string deviceName)
        {
            switch (what)
            {
                case "geraet":
                    var d = _store.Find(deviceName) ?? _store.Devices.FirstOrDefault();
                    if (d != null) EditInView(d, false, x => { });
                    break;
                case "zeitplaene": ShowSchedules(); break;
                case "handy": OpenRemoteSettings(); break;
                default: CloseView(); break;
            }
        }

        /// <summary>
        /// Screenshots: Fenster so hoch machen, dass die Ansicht ohne Scrollen passt (höchstens maxHeight).
        /// Rückgabe: true, wenn die Höhe geändert wurde.
        /// </summary>
        internal bool DemoFitView(int maxHeight)
        {
            var f = _view;
            if (f == null || !f.AutoScroll) return false;
            int missing = f.DisplayRectangle.Height - f.ClientSize.Height;
            int height = Math.Min(maxHeight, Height + Math.Max(0, missing));
            if (height == Height) return false;
            Height = height;
            return true;
        }

        /// <summary>Kontextmenü eines Geräts für die Screenshots (nicht angezeigt).</summary>
        internal ContextMenuStrip DemoRowMenu(string name)
        {
            var row = _rows.FirstOrDefault(r => r.Device.Name == name);
            return row != null ? BuildRowMenu(row) : null;
        }

        internal Rectangle DemoRowScreenBounds(string name)
        {
            var row = _rows.FirstOrDefault(r => r.Device.Name == name);
            return row != null ? row.RectangleToScreen(row.ClientRectangle) : Rectangle.Empty;
        }

        private void ShowMainMenu(Control owner, Point location, ToolStripDropDownDirection direction = ToolStripDropDownDirection.Default, Action closed = null)
        {
            var b = new ModernMenuBuilder(this);
            var menu = b.CreateMenu();
            menu.Items.Add(b.Item(L.T("Gerät hinzufügen …"), MenuHelper.Add, AddDevice));
            menu.Items.Add(b.Item(L.T("Im Netzwerk suchen …"), MenuHelper.Search, AddFromScan));
            menu.Items.Add(b.Item(L.T("Neue Gruppe …"), MenuHelper.Group, NewGroup));
            var sort = b.Item(L.T("Sortieren"), MenuHelper.Sort, null);
            sort.DropDownItems.Add(b.Item(L.T("Nach Name (A–Z)"), MenuHelper.Sort, () => SortDevices(L.T("Name"),
                _store.Devices.OrderBy(d => d.Name, StringComparer.CurrentCultureIgnoreCase))));
            sort.DropDownItems.Add(b.Item(L.T("Nach IP-Adresse"), MenuHelper.Sort, () => SortDevices(L.T("IP-Adresse"),
                _store.Devices.OrderBy(d => IpKey(d)).ThenBy(d => d.Name, StringComparer.CurrentCultureIgnoreCase))));
            sort.DropDownItems.Add(b.Item(L.T("„Alle wecken“ zuerst, dann Name"), MenuHelper.Sort, () => SortDevices(L.T("„Alle wecken“ zuerst"),
                _store.Devices.OrderBy(d => d.InAll ? 0 : 1).ThenBy(d => d.Name, StringComparer.CurrentCultureIgnoreCase))));
            if (_store.Groups().Count > 1)
            {
                sort.DropDownItems.Add(new ToolStripSeparator());
                sort.DropDownItems.Add(b.Item(L.T("Gruppen nach Name (A–Z)"), MenuHelper.Group, () =>
                {
                    _store.SetGroupOrder(_store.Groups().OrderBy(x => x, StringComparer.CurrentCultureIgnoreCase));
                    SaveAndRebuild();
                    SetMessage(L.T("Gruppen sortiert: nach Name."), Ui.Muted);
                }));
            }
            b.StyleDropDown(sort);
            sort.Enabled = _store.Devices.Count > 1;
            menu.Items.Add(sort);
            menu.Closed += (s, e) =>
            {
                if (closed != null) closed();
                BeginInvoke(new Action(menu.Dispose));
            };
            MenuHelper.ShowOnScreen(menu, owner, location, direction);
        }

        /// <summary>Nach dem Verschieben des Programms: Zeitpläne mit altem Programmpfad still auf den neuen Pfad umstellen.</summary>
        private void RepairSchedules()
        {
            ThreadPool.QueueUserWorkItem(_ =>
            {
                int n;
                try { n = Schedules.RepairPaths(); } catch { return; }
                if (n == 0) return;
                Post(() =>
                {
                    SetMessage(L.F(n == 1 ? "{0} Zeitplan auf den neuen Programmordner umgestellt." : "{0} Zeitpläne auf den neuen Programmordner umgestellt.", n), Ui.Muted);
                    History.Add("Zeitplan", L.De("{0} auf neuen Programmpfad umgestellt ({1})", n, Application.StartupPath));
                });
            });
        }

        // ================================================================== Benachrichtigung, Herunterfahren, Export/Import

        /// <summary>Windows-Benachrichtigung, nur wenn eingeschaltet und das Fenster gerade nicht im Vordergrund ist.</summary>
        private void Notify(string text, ToolTipIcon icon)
        {
            if (_notifier == null || !_store.Notify) return;
            if (Form.ActiveForm == this && WindowState != FormWindowState.Minimized) return;
            _notifier.Show(Ui.AppName, text, icon);
        }

        /// <summary>Herunterfahren bzw. neu starten (Windows) oder über IPMI sanft ausschalten – mit Sicherheitsabfrage.</summary>
        private void Shutdown(DeviceRow row, bool restart, bool ipmi)
        {
            var d = row.Device;
            string what = L.T(ipmi ? "über IPMI herunterfahren" : restart ? "neu starten" : "herunterfahren");
            if (MessageBox.Show(this, L.F("„{0}“ wirklich {1}?", d.Name, what) + (ipmi ? "" : "\r\n\r\n" + L.T("Nicht gespeicherte Daten auf dem Gerät können verloren gehen.")),
                Ui.AppName, MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
            DoShutdown(d, restart, ipmi, null);
        }

        /// <summary>Herunterfahren ohne Rückfrage (nach der Abfrage im Fenster bzw. auf dem Handy).</summary>
        private void DoShutdown(Device d, bool restart, bool ipmi, string via)
        {
            string what = L.T(ipmi ? "über IPMI herunterfahren" : restart ? "neu starten" : "herunterfahren");
            if (_updateGate) { SetMessage(GateText, Ui.Muted); return; }
            var copy = d.Clone();
            SetMessage(d.Name + ": " + what + " …" + ViaText(via), Ui.Muted);
            Interlocked.Increment(ref _ops);
            ThreadPool.QueueUserWorkItem(_ =>
            {
                WakeResult r;
                try { r = ipmi ? Waker.ShutdownIpmi(copy) : Waker.ShutdownWindows(copy, restart); }
                catch (Exception ex) { r = new WakeResult(); r.Fail(ex.Message); }
                finally { Interlocked.Decrement(ref _ops); }
                Post(() =>
                {
                    if (r.FoundIp != null && r.FoundIp != d.LastIp) { d.LastIp = r.FoundIp; _dirty = true; }
                    SetMessage(d.Name + ": " + r.Message, r.Ok ? Ui.Muted : Ui.Red);
                    History.Add(d.Name, HistoryText.Via(r.Ok ? r.MessageDe : L.De("Fehler: {0}", r.MessageDe), via));
                });
            });
        }

        /// <summary>Alle Geräte einer Gruppe herunterfahren: IPMI-Geräte über IPMI, die anderen über Windows.</summary>
        private void ShutdownGroup(GroupHeader header)
        {
            var targets = header.Rows.Where(r => !r.IsDisposed && (r.Device.UseIpmi || r.Device.AllowShutdown)).Select(r => r.Device).ToList();
            if (targets.Count == 0) return;
            if (MessageBox.Show(this, L.F("Alle {0} Geräte der Gruppe „{1}“ herunterfahren?", targets.Count, header.Title) + "\r\n\r\n" +
                string.Join(", ", targets.Select(x => x.Name)), Ui.AppName, MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
            if (_updateGate) { SetMessage(GateText, Ui.Muted); return; }
            int remaining = targets.Count, failed = 0;
            string label = L.F("Gruppe „{0}“", header.Title), labelDe = L.De("Gruppe „{0}“", header.TitleDe);
            SetMessage(L.F("{0}: fahre {1} Geräte herunter …", label, targets.Count), Ui.Muted);
            foreach (var t in targets)
            {
                var device = t;
                var copy = t.Clone();
                Interlocked.Increment(ref _ops);
                ThreadPool.QueueUserWorkItem(_ =>
                {
                    WakeResult res;
                    try { res = copy.UseIpmi ? Waker.ShutdownIpmi(copy) : Waker.ShutdownWindows(copy, false); }
                    catch (Exception ex) { res = new WakeResult(); res.Fail(ex.Message); }
                    finally { Interlocked.Decrement(ref _ops); }
                    Post(() =>
                    {
                        History.Add(device.Name, L.De("{0} (Gruppe „{1}“)", res.Ok ? res.MessageDe : L.De("Fehler: {0}", res.MessageDe), header.TitleDe));
                        if (!res.Ok) failed++;
                        if (--remaining > 0) return;
                        SetMessage(failed > 0 ? L.F("{0}: {1} von {2} Geräten fahren herunter, {3} mit Fehler (siehe Verlauf).", label, targets.Count - failed, targets.Count, failed) : L.F("{0}: {1} von {1} Geräten fahren herunter.", label, targets.Count), failed > 0 ? Ui.Red : Ui.Muted);
                    });
                });
            }
        }

        private void ExportDevices()
        {
            using (var dlg = new SaveFileDialog { Title = L.T("Geräteliste exportieren"), Filter = L.T("Geräteliste (*.xml)|*.xml"), FileName = L.T("Wake on LAN Geräte.xml") })
            {
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                try
                {
                    _store.Export(dlg.FileName);
                    SetMessage(L.F("Geräteliste exportiert ({0} Geräte, ohne IPMI-Kennwörter).", _store.Devices.Count), Ui.Green);
                }
                catch (Exception ex)
                {
                    MessageBox.Show(this, L.T("Export fehlgeschlagen:") + "\r\n\r\n" + ex.Message, Ui.AppName, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
            }
        }

        private void ImportDevices()
        {
            using (var dlg = new OpenFileDialog { Title = L.T("Geräteliste importieren"), Filter = L.T("Geräteliste (*.xml)|*.xml"), CheckFileExists = true })
            {
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                // fremde Datei: Größe begrenzen (beim Lesen, ein Öffnen), erst vollständig lesen und prüfen, dann Vorschau
                var other = new DeviceStore(dlg.FileName) { MaxBytes = DeviceStore.MaxExchangeBytes };
                try { other.Load(); }
                catch (Exception ex)
                {
                    MessageBox.Show(this, L.T("Die Datei konnte nicht gelesen werden:") + "\r\n\r\n" + ex.Message, Ui.AppName, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
                if (other.Devices.Count == 0) { SetMessage(L.T("Die Datei enthält keine Geräte."), Ui.Yellow); return; }
                if (other.Devices.Count > 1000)
                {
                    MessageBox.Show(this, L.F("Die Datei enthält zu viele Geräte ({0}, höchstens 1000).", other.Devices.Count), Ui.AppName, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
                // doppelte Namen (der Name ist die Kennung eines Geräts) schon vor der Vorschau ablehnen
                var dup = other.Devices.GroupBy(x => x.Name.Trim(), StringComparer.OrdinalIgnoreCase).FirstOrDefault(gr => gr.Count() > 1);
                if (dup != null)
                {
                    MessageBox.Show(this, L.F("Die Datei enthält mehrere Geräte mit dem Namen „{0}“ und wird deshalb nicht importiert.", dup.Key), Ui.AppName, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
                int existing = other.Devices.Count(x => _store.Find(x.Name) != null);
                bool replace, takeRisky;
                using (var preview = new ImportPreview(dlg.FileName, other.Devices, n => _store.Find(n) != null))
                {
                    if (preview.ShowDialog(this) != DialogResult.OK) return;
                    replace = preview.Replace;
                    takeRisky = preview.TakeRisky;
                }
                // Vorschau und Übernahme nutzen dieselbe geprüfte Liste (other.Devices), die Datei wird nicht neu gelesen.
                // bisherigen Stand merken: scheitert das Speichern, wird er zurückgeholt
                var before = _store.Devices.ToList();
                var beforeOrder = _store.Groups();
                int added = 0, replaced = 0;
                string localTool = LocalIpmiTool();
                foreach (var d in other.Devices)
                {
                    var mine = _store.Find(d.Name);
                    // Sicherheit: ein importiertes Kennwort und einen importierten ipmitool-Pfad nie übernehmen – das
                    // gestartete Programm kommt nur aus der lokalen Einstellung, das Kennwort nur vom eigenen Gerät
                    d.IpmiPasswordProtected = "";
                    d.ShutdownPasswordProtected = ""; // ebenso das Windows-Kennwort fürs Herunterfahren
                    // die zuletzt gefundene Adresse nie übernehmen: sie könnte das Ziel der Windows-Anmeldung bestimmen
                    // (bei „IP automatisch“ wird sie neu gesucht)
                    d.LastIp = "";
                    if (mine == null)
                    {
                        if (!takeRisky)
                        {
                            // ohne Zustimmung: nur Wecken übernehmen, IPMI und Herunterfahren aus
                            d.UseIpmi = false;
                            d.IpmiHost = d.IpmiUser = "";
                            d.ShutdownUser = "";
                            d.AllowShutdown = false;
                        }
                        d.IpmiTool = localTool;
                        if (d.Status == StatusMode.Ipmi && !d.UseIpmi) d.Status = StatusMode.Ping;
                        _store.Devices.Add(d);
                        added++;
                        continue;
                    }
                    if (!replace) continue;
                    // Gerät gibt es schon: die lokalen Aktionsfelder (IPMI, Herunterfahren samt Kennwörtern) bleiben wie
                    // auf diesem PC; aus der Datei kommen nur Name, Gruppe, Adresse, MAC-Adressen und Anzeige-Einstellungen
                    d.UseIpmi = mine.UseIpmi;
                    d.IpmiHost = mine.IpmiHost;
                    d.IpmiUser = mine.IpmiUser;
                    d.IpmiTool = mine.IpmiTool;
                    d.IpmiPasswordProtected = mine.IpmiPasswordProtected;
                    d.AllowShutdown = mine.AllowShutdown;
                    d.ShutdownUser = mine.ShutdownUser;
                    // Windows-Kennwort nur behalten, wenn die fest eingetragene Zieladresse gleich geblieben ist und keine
                    // automatische Adresssuche dazukommt (sonst bestimmt eine andere Adresse das Ziel der Anmeldung)
                    if (d.Host.Trim().Length > 0 && d.AutoIp == mine.AutoIp
                        && string.Equals(d.Host.Trim(), mine.Host.Trim(), StringComparison.OrdinalIgnoreCase))
                        d.ShutdownPasswordProtected = mine.ShutdownPasswordProtected;
                    if (d.Status == StatusMode.Ipmi && !d.UseIpmi) d.Status = StatusMode.Ping;
                    _store.Devices[_store.Devices.IndexOf(mine)] = d;
                    replaced++;
                }
                var order = _store.Groups();
                foreach (string g in other.Groups()) if (!order.Any(x => Device.SameGroup(x, g))) order.Add(g);
                _store.SetGroupOrder(order);
                try { _store.Save(); }
                catch (Exception ex)
                {
                    // Speichern gescheitert: alten Stand zurückholen
                    _store.Devices.Clear();
                    _store.Devices.AddRange(before);
                    _store.SetGroupOrder(beforeOrder);
                    BuildRows();
                    MessageBox.Show(this, L.T("Der Import konnte nicht gespeichert werden; die bisherige Geräteliste bleibt.") + "\r\n\r\n" + ex.Message, Ui.AppName, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
                BuildRows();
                History.Add("Geräteliste", L.De("importiert aus {0}: {1} neu, {2} ersetzt", System.IO.Path.GetFileName(dlg.FileName), added, replaced));
                SetMessage(L.F("Import: {0} neu, {1} ersetzt", added, replaced) + (existing - replaced > 0 ? L.F(", {0} übersprungen", existing - replaced) : "") + ". " + L.T("Kennwörter (IPMI, Herunterfahren) bei Bedarf neu eingeben."), Ui.Green);
            }
        }

        /// <summary>Neue Reihenfolge übernehmen und speichern (danach weiter mit "Nach oben/unten" anpassbar).</summary>
        private void SortDevices(string by, IEnumerable<Device> ordered)
        {
            var list = ordered.ToList();
            _store.Devices.Clear();
            _store.Devices.AddRange(list);
            SaveAndRebuild();
            SetMessage(L.F("Liste sortiert: {0}.", by), Ui.Muted);
        }

        /// <summary>Sortierschlüssel für IPv4-Adressen (Zahl statt Text, damit .5 vor .40 kommt); Rechnernamen und leere Adressen ans Ende.</summary>
        private static string IpKey(Device d)
        {
            System.Net.IPAddress ip;
            string h = d.Host.Trim();
            if (h.Length > 0 && System.Net.IPAddress.TryParse(h, out ip) && ip.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork)
            {
                var b = ip.GetAddressBytes();
                return "0" + ((uint)(b[0] << 24 | b[1] << 16 | b[2] << 8 | b[3])).ToString("D10");
            }
            return (h.Length > 0 ? "1" : "2") + h.ToLowerInvariant();
        }

        private void CreateShortcut(string label, string arguments)
        {
            try
            {
                string path = Shortcut.CreateOnDesktop(Ui.AppName + " (" + label + ")", arguments);
                SetMessage(L.T("Verknüpfung erstellt: ") + System.IO.Path.GetFileName(path), Ui.Green);
            }
            catch (Exception ex)
            {
                SetMessage(L.T("Verknüpfung konnte nicht erstellt werden: ") + ex.Message, Ui.Red);
            }
        }
    }

    /// <summary>Eine Zeile der Geräteliste: Karte mit Status-Punkt, Name, Details, Status und Knöpfen.</summary>
    internal sealed class DeviceRow : Panel
    {
        private readonly float k;
        private readonly ToolTip _tip;
        private readonly ModernButton _wake;
        private readonly ToggleSwitch _all;
        private bool _hover;
        private string _tipText = "";
        /// <summary>Breite der Statusspalte (gleich in allen Zeilen, damit die Schalter untereinander stehen).</summary>
        private int StatusWidth { get { return StatusWidthFor(Width, k); } }

        /// <summary>
        /// Statusspalte je nach Breite (ab 1.141): normal 170, bei schmalem Fenster bis 90, damit für den Namen mindestens
        /// NameMin bleibt. Gleiche Rechnung in ListHead, damit „Status“ über der Spalte steht.
        /// </summary>
        public static int StatusWidthFor(int width, float k)
        {
            // feste Teile: Rand, "Wecken", Abstände, Schalter ohne Text, Statuspunkt vorne
            int fixedW = (int)(8 * k) + GroupHeader.WakeWidth(k) + (int)(16 * k) + (int)(12 * k) + (int)(36 * k) + 2 + (int)(16 * k) + (int)(42 * k);
            int free = width - fixedW - NameMin(k);
            return Math.Max((int)(90 * k), Math.Min((int)(170 * k), free));
        }

        /// <summary>Mindestbreite für den Gerätenamen; reicht der Platz nicht, entfällt zuerst der Text „Alle wecken“.</summary>
        private static int NameMin(float k) { return (int)(140 * k); }

        public Device Device { get; private set; }
        public DeviceState State = DeviceState.Unknown;
        public string StateInfo = "";
        /// <summary>Zeitpunkt des Weckens (Eigenschaft statt Feld: Steuerelemente sind MarshalByRefObject, CS1690).</summary>
        public DateTime? WakeStart { get; set; }
        public DateTime LastCheck = DateTime.MinValue;
        public bool Checking, Busy;
        public string LastResult = "";
        /// <summary>Dasselbe Ergebnis deutsch (für die Handy-Seite, die eine andere Sprache haben kann).</summary>
        public string LastResultDe = "";
        public bool LastResultOk = true;

        public event EventHandler WakeClicked, EditRequested, InAllChanged;

        /// <summary>Stellung des Schalters "Alle wecken".</summary>
        public bool InAllSwitch { get { return _all.Checked; } }
        public event MouseEventHandler MenuRequested;

        public DeviceRow(Device device, float scale, ToolTip tip)
        {
            Device = device;
            k = scale;
            _tip = tip;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            BackColor = Ui.Card;
            Height = RowHeight(k); // eine Zeile in der Karte, Standard 44 × Skalierung (ab 1.127)
            // ab 1.127 Zeile in der gemeinsamen Karte: 1 px links und rechts für den Rahmen, kein Abstand
            Margin = new Padding(1, 0, 1, 0);

            // gleich breit wie "Gruppe wecken", damit die Knöpfe rechts eine ruhige Spalte bilden
            _wake = new ModernButton(L.T("Wecken"), MenuHelper.Wake, false, k) { Kind = ButtonKind.Row, HeightUnits = 28, Margin = Padding.Empty, FixedWidth = GroupHeader.WakeWidth(k), AlignLeft = true };
            _wake.UpdateSize();
            _wake.Click += (s, e) => { if (WakeClicked != null) WakeClicked(this, EventArgs.Empty); };
            // Schalter "Alle wecken" direkt in der Zeile
            _all = new ToggleSwitch(L.T("Alle wecken"), k);
            _all.SetChecked(device.InAll);
            _all.CheckedChanged += (s, e) => { if (InAllChanged != null) InAllChanged(this, EventArgs.Empty); };
            tip.SetToolTip(_all, L.T("Gehört zu „Alle wecken“ (ein/aus)"));
            Controls.Add(_all);
            Controls.Add(_wake);
            foreach (Control c in Controls)
            {
                // Rechtsklick auch über dem Schalter bzw. "Wecken": Menü des Geräts
                c.MouseUp += (s, e) =>
                {
                    var src = (Control)s;
                    if (e.Button == MouseButtons.Right && MenuRequested != null)
                        MenuRequested(this, new MouseEventArgs(MouseButtons.Right, 1, src.Left + e.X, src.Top + e.Y, 0));
                };
                c.MouseEnter += (s, e) => SetHover(true);
                c.MouseLeave += (s, e) => SetHover(ClientRectangle.Contains(PointToClient(Cursor.Position)));
                // Ablegen auch über den Knöpfen: an die Zeile weiterreichen
                c.AllowDrop = true;
                c.DragEnter += (s, e) => OnDragEnter(e);
                c.DragOver += (s, e) => OnDragOver(e);
                c.DragLeave += (s, e) => OnDragLeave(e);
                c.DragDrop += (s, e) => OnDragDrop(e);
            }
            AllowDrop = true;
            if (!device.HasStatusTarget) State = DeviceState.Unknown;
        }

        /// <summary>Nach dem Bearbeiten: neues Gerät übernehmen, Status neu prüfen.</summary>
        public void Replace(Device d)
        {
            Device = d;
            if (_all != null) _all.SetChecked(d.InAll);
            State = DeviceState.Unknown;
            StateInfo = "";
            WakeStart = null;
            LastCheck = DateTime.MinValue;
            Invalidate();
        }

        public void SetStatus(DeviceState state, string info)
        {
            State = state;
            StateInfo = info ?? "";
            Invalidate();
        }

        private void SetHover(bool h)
        {
            if (h == _hover) return;
            _hover = h;
            // BackColor = Kartenfarbe: die Knöpfe zeichnen ihre Ecken in der Farbe ihres Elternelements
            BackColor = h ? Ui.CardHover : Ui.Card;
            Invalidate(true);
        }

        protected override void OnMouseEnter(EventArgs e) { SetHover(true); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { SetHover(ClientRectangle.Contains(PointToClient(Cursor.Position))); base.OnMouseLeave(e); }

        protected override void OnMouseDoubleClick(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left && EditRequested != null) EditRequested(this, EventArgs.Empty);
            base.OnMouseDoubleClick(e);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            _pressed = false;
            if (e.Button == MouseButtons.Right && MenuRequested != null) MenuRequested(this, e);
            base.OnMouseUp(e);
        }

        // ---------- Ziehen und Ablegen ----------
        public const string DragFormat = "WakeOnLan.DeviceRow";
        private bool _pressed;
        private Point _down;
        /// <summary>Einfügemarke beim Ziehen: -1 = davor (oben), 1 = dahinter (unten), 0 = keine.</summary>
        public int DropMark;
        /// <summary>Feine Trennlinie oben (nicht direkt unter dem Spaltenkopf).</summary>
        public bool TopLine;
        /// <summary>Trennlinie oben über die volle Breite (direkt unter einer Gruppenzeile).</summary>
        public bool TopLineFull;
        /// <summary>Letzte Zeile der Karte: zeichnet den oberen Teil der unteren runden Ecken mit.</summary>
        public bool LastInCard;

        /// <summary>Zeilenhöhe in der Gerätekarte (Geräte und Gruppen), einstellbar unter Einstellungen › Geräteliste › Zeilenhöhe.</summary>
        public static int Units = 44;
        public static int RowHeight(float k) { return (int)(Units * k); }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left) { _pressed = true; _down = e.Location; }
            base.OnMouseDown(e);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (_pressed && e.Button == MouseButtons.Left)
            {
                var ds = SystemInformation.DragSize;
                if (Math.Abs(e.X - _down.X) > ds.Width || Math.Abs(e.Y - _down.Y) > ds.Height)
                {
                    _pressed = false;
                    DoDragDrop(new DataObject(DragFormat, this), DragDropEffects.Move);
                }
            }
            base.OnMouseMove(e);
        }

        public static DeviceRow Dragged(DragEventArgs e)
        {
            return e.Data != null && e.Data.GetDataPresent(DragFormat) ? e.Data.GetData(DragFormat) as DeviceRow : null;
        }

        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            // Windows ordnet schon beim Setzen der Höhe im Konstruktor an - da gibt es die Knöpfe noch nicht
            if (_wake == null || _all == null) return;
            int pad = (int)(8 * k);
            _wake.Location = new Point(Width - pad - _wake.Width, (Height - _wake.Height) / 2);
            // [Text …] [Alle wecken ◯] [Status] [Wecken] – weitere Funktionen per Rechtsklick
            // Bei schmalem Fenster nur den Schalter ohne Text „Alle wecken“ zeigen (Tooltip erklärt ihn), damit der Name
            // Platz behält (ab 1.141; vorher bekam der Name bei schmalem Fenster keine Breite und fehlte ganz)
            string label = L.T("Alle wecken");
            int fullW = TextRenderer.MeasureText(label, _all.Font).Width + (int)(8 * k) + (int)(36 * k) + 2;
            int nameSpace = _wake.Left - (int)(16 * k) - StatusWidth - (int)(12 * k) - fullW - (int)(16 * k) - (int)(42 * k);
            string want = nameSpace >= NameMin(k) ? label : "";
            if (_all.Text != want) _all.Text = want;
            _all.Location = new Point(_wake.Left - (int)(16 * k) - StatusWidth - (int)(12 * k) - _all.Width, (Height - _all.Height) / 2);
        }

        private string StatusText(out Color color, out Color dot, out bool filled)
        {
            filled = true;
            if (Busy) { color = dot = Ui.AccentText; return L.T("Sende …"); }
            if (WakeStart.HasValue && State != DeviceState.Online)
            {
                color = dot = Ui.AccentText;
                return L.F("Wird geweckt … {0} s", (int)(DateTime.Now - WakeStart.Value).TotalSeconds);
            }
            switch (State)
            {
                case DeviceState.Online:
                    color = dot = Ui.Green;
                    return "Online";
                case DeviceState.Offline:
                    color = dot = Ui.Red;
                    if (StateInfo.Length > 0) return StateInfo;
                    return Device.LastOnline.HasValue ? L.T("Offline") + " · " + Ago(Device.LastOnline.Value) : L.T("Offline");
                case DeviceState.PowerOff:
                    color = dot = Ui.Red;
                    return L.T("Ausgeschaltet");
                case DeviceState.Error:
                    color = dot = Ui.Yellow;
                    return L.T("Fehler");
                case DeviceState.Checking:
                    color = Ui.Muted; dot = Ui.Disabled; filled = false;
                    return L.T("Prüfe …");
                default:
                    color = Ui.Disabled; dot = Ui.Disabled; filled = false;
                    return Device.HasStatusTarget ? "" : L.T("Kein Status");
            }
        }

        /// <summary>Status für die Handy-Seite: Text wie in der Zeile und Art (online, offline, off, error, checking, waking, busy, unknown).</summary>
        internal string WebStatus(out string kind)
        {
            Color color, dot;
            bool filled;
            string text = StatusText(out color, out dot, out filled);
            if (Busy) kind = "busy";
            else if (WakeStart.HasValue && State != DeviceState.Online) kind = "waking";
            else
            {
                switch (State)
                {
                    case DeviceState.Online: kind = "online"; break;
                    case DeviceState.Offline: kind = "offline"; break;
                    case DeviceState.PowerOff: kind = "off"; break;
                    case DeviceState.Error: kind = "error"; break;
                    case DeviceState.Checking: kind = "checking"; break;
                    default: kind = Device.HasStatusTarget ? "checking" : "unknown"; break;
                }
            }
            // Lief die Prüfung im Hintergrund nicht (niemand hat hingeschaut), ist der alte Stand nicht verlässlich
            if ((kind == "online" || kind == "offline" || kind == "off" || kind == "error") && Device.HasStatusTarget && (DateTime.Now - LastCheck).TotalSeconds > 60)
            {
                kind = "checking";
                text = L.T("Prüfe …");
            }
            if (text.Length == 0) text = kind == "checking" ? L.T("Prüfe …") : L.T("Kein Status");
            return text;
        }

        /// <summary>"vor 5 Min.", "vor 2 Std.", "vor 3 Tagen", ältere als Datum.</summary>
        internal static string Ago(DateTime t)
        {
            var span = DateTime.Now - t;
            if (span.TotalMinutes < 1) return L.T("gerade eben");
            if (span.TotalMinutes < 60) return L.F("vor {0} Min.", (int)span.TotalMinutes);
            if (span.TotalHours < 24) return L.F("vor {0} Std.", (int)span.TotalHours);
            if (span.TotalDays < 14) return L.F((int)span.TotalDays == 1 ? "vor {0} Tag" : "vor {0} Tagen", (int)span.TotalDays);
            return L.F("seit {0}", L.Date(t));
        }

        private const string DetailGap = "  ·  ";

        private List<string> Details()
        {
            var parts = new List<string>();
            var d = Device;
            if (d.UseMagic && d.Macs.Count > 0) parts.Add(string.Join(", ", d.Macs));
            if (d.Host.Length > 0) parts.Add(d.Host);
            else if (d.AutoIp) parts.Add(d.LastIp.Length > 0 ? d.LastIp + " (" + L.T("automatisch") + ")" : L.T("IP automatisch"));
            if (d.UsePort) parts.Add("Port " + d.Port);
            if (d.UseIpmi) parts.Add("IPMI " + d.IpmiHost);
            return parts;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            // Zeile in der gemeinsamen Karte: flach, oben feine Trennlinie (Rahmen und Ecken malt die Liste)
            if (LastInCard) ListFoot.PaintLastRow(g, Width, Height, k, _hover ? Ui.CardHover : Ui.Card);
            else g.Clear(_hover ? Ui.CardHover : Ui.Card);
            if (TopLine)
            {
                int inset = TopLineFull ? 0 : (int)(12 * k);
                using (var pen = new Pen(Ui.Border)) g.DrawLine(pen, inset, 0, Width - inset, 0);
            }
            g.SmoothingMode = SmoothingMode.AntiAlias;

            Color statusColor, dotColor;
            bool filled;
            string status = StatusText(out statusColor, out dotColor, out filled);

            // Status-Symbol: grün mit Haken = online, rot mit Kreuz = offline/aus, sonst Punkt bzw. Ring
            float d = 16 * k, cx = 22 * k, cy = Height / 2f;
            bool settled = !Busy && !WakeStart.HasValue;
            bool online = settled && State == DeviceState.Online;
            bool offline = settled && (State == DeviceState.Offline || State == DeviceState.PowerOff);
            if (online || offline)
            {
                using (var b = new SolidBrush(dotColor)) g.FillEllipse(b, cx - d / 2, cy - d / 2, d, d);
                Color mark = Theme.Dark ? Color.FromArgb(20, 20, 20) : Color.White;
                using (var pen = new Pen(mark, 1.6f * k))
                {
                    pen.StartCap = pen.EndCap = LineCap.Round;
                    pen.LineJoin = LineJoin.Round;
                    float m = 3.6f * k;
                    if (online)
                        g.DrawLines(pen, new[] { new PointF(cx - m, cy + 0.2f * k), new PointF(cx - m / 3, cy + m * 0.75f), new PointF(cx + m, cy - m * 0.7f) });
                    else
                    {
                        float c = 3f * k;
                        g.DrawLine(pen, cx - c, cy - c, cx + c, cy + c);
                        g.DrawLine(pen, cx + c, cy - c, cx - c, cy + c);
                    }
                }
            }
            else
            {
                float dd = 10 * k;
                if (filled)
                    using (var b = new SolidBrush(dotColor)) g.FillEllipse(b, cx - dd / 2, cy - dd / 2, dd, dd);
                else
                    using (var pen = new Pen(dotColor, 1.5f * k)) g.DrawEllipse(pen, cx - dd / 2, cy - dd / 2, dd, dd);
            }

            int x = (int)(42 * k);
            int statusX = (_wake != null ? _wake.Left : Width) - (int)(16 * k) - StatusWidth;
            int textRight = (_all != null ? _all.Left : statusX) - (int)(16 * k);
            var flags = TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis;
            var measure = TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix;
            using (var fName = new Font("Segoe UI Semibold", 10f))
            using (var fSmall = new Font("Segoe UI", 9f))
            {
                // Alles in einer Zeile: Name und Details – rechts Schalter, Status, Knöpfe
                var nameSize = TextRenderer.MeasureText(g, "Ag", fName, Size.Empty, measure);
                var smallSize = TextRenderer.MeasureText(g, "Ag", fSmall, Size.Empty, measure);
                int nameTop = (Height - nameSize.Height) / 2;
                int smallTop = (Height - smallSize.Height) / 2 + (int)(1 * k); // gleiche Grundlinie wie der Name
                int nameW = TextRenderer.MeasureText(g, Device.Name, fName, Size.Empty, measure).Width;
                int nameMax = Math.Max(0, textRight - x);
                TextRenderer.DrawText(g, Device.Name, fName, new Rectangle(x, nameTop, nameMax, nameSize.Height), Ui.Text, flags);

                // Details (MAC, IP, Port, IPMI) grau dahinter. Bei Platzmangel fallen ganze Angaben von hinten weg
                // (kein abgeschnittenes "Po…"); alle stehen im Tooltip. Nur eine einzelne zu lange Angabe bekommt "…".
                int dx = x + Math.Min(nameW, nameMax) + (int)(16 * k);
                if (dx < textRight)
                {
                    var parts = Details();
                    string shown = string.Join(DetailGap, parts);
                    while (parts.Count > 1 && TextRenderer.MeasureText(g, shown, fSmall, Size.Empty, measure).Width > textRight - dx)
                    {
                        parts.RemoveAt(parts.Count - 1);
                        shown = string.Join(DetailGap, parts);
                    }
                    TextRenderer.DrawText(g, shown, fSmall, new Rectangle(dx, smallTop, textRight - dx, smallSize.Height), Ui.Muted, flags);
                }
                if (status.Length > 0)
                    TextRenderer.DrawText(g, status, fSmall, new Rectangle(statusX, smallTop, StatusWidth, smallSize.Height), statusColor, flags);
            }

            // Einfügemarke beim Ziehen (Akzentfarbe, oben oder unten in der Karte)
            if (DropMark != 0)
            {
                float lh = 3 * k;
                var mark = new RectangleF(8 * k, DropMark < 0 ? 2 * k : Height - lh - 2 * k, Width - 16 * k, lh);
                using (var mp = Ui.Rounded(mark, lh / 2))
                using (var mb = new SolidBrush(Ui.Primary))
                    g.FillPath(mb, mp);
            }

            // Tooltip mit Einzelheiten
            string tip = Device.Name;
            foreach (string part in Details()) tip += "\r\n" + part;
            if (StateInfo.Length > 0) tip += "\r\n" + L.T("Status: ") + StateInfo;
            if (Device.LastOnline.HasValue) tip += "\r\n" + L.T("Zuletzt online: ") + L.DateTimeText(Device.LastOnline.Value) + " (" + Ago(Device.LastOnline.Value) + ")";
            if (Device.HasStatusTarget)
                tip += "\r\n" + L.T("Status über: ") + Device.StatusModeText(Device.Status) + (Device.Status == StatusMode.Port || Device.Status == StatusMode.PingPort ? " " + Device.StatusPort : "");
            else if (Device.Status != StatusMode.Off)
                tip += "\r\n" + L.T("Für den Status eine IP-Adresse eintragen (Bearbeiten).");
            if (LastResult.Length > 0) tip += "\r\n" + L.T("Zuletzt: ") + LastResult;
            tip += "\r\n" + L.T("Doppelklick: bearbeiten · Rechtsklick: weitere Funktionen");
            if (tip != _tipText) { _tipText = tip; _tip.SetToolTip(this, tip); }
        }
    }

    /// <summary>
    /// Überschrift einer Gruppe: Pfeil zum Auf-/Zuklappen, Name, "3 Geräte · 2 online",
    /// rechts "Gruppe wecken" (weitere Funktionen per Rechtsklick). "Ohne Gruppe" hat keine Knöpfe.
    /// </summary>
    internal sealed class GroupHeader : Panel
    {
        private static int _wakeWidth;
        private static float _wakeScale;

        /// <summary>Gemeinsame Breite von "Gruppe wecken" und "Wecken" (Breite des längeren Texts).</summary>
        public static int WakeWidth(float k)
        {
            if (_wakeWidth > 0 && _wakeScale == k) return _wakeWidth;
            using (var b = new ModernButton(L.T("Gruppe wecken"), MenuHelper.Wake, false, k) { Kind = ButtonKind.Row, HeightUnits = 28 })
            {
                b.UpdateSize();
                _wakeWidth = b.Width;
            }
            _wakeScale = k;
            return _wakeWidth;
        }

        private readonly float k;
        private readonly ModernButton _wake;
        private bool _hover;
        public readonly string Group;
        public readonly bool Collapsed;
        public readonly List<DeviceRow> Rows = new List<DeviceRow>();

        public event EventHandler ToggleRequested, WakeClicked;
        public event MouseEventHandler MenuRequested;

        public string Title { get { return Group.Length > 0 ? Group : L.T("Ohne Gruppe"); } }
        public string TitleDe { get { return Group.Length > 0 ? Group : "Ohne Gruppe"; } }
        /// <summary>Hervorhebung, während ein Gerät über die Überschrift gezogen wird.</summary>
        public bool DropHighlight;
        public Control WakeButton { get { return _wake; } }

        public GroupHeader(string group, bool collapsed, float scale, ToolTip tip)
        {
            Group = group ?? "";
            Collapsed = collapsed;
            k = scale;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            // Überschrift als Karte in der Hover-Farbe der Zeilen (auch zugeklappt als Block erkennbar);
            // BackColor = Kartenfarbe, weil "Gruppe wecken" seine Ecken in der Farbe des Elternelements zeichnet
            BackColor = Ui.CardHover;
            Cursor = Cursors.Hand;
            if (Group.Length > 0)
            {
                // Knöpfe vor dem Setzen der Höhe anlegen (OnLayout greift darauf zu)
                _wake = new ModernButton(L.T("Gruppe wecken"), MenuHelper.Wake, false, k) { Kind = ButtonKind.Row, HeightUnits = 28, Margin = Padding.Empty, FixedWidth = WakeWidth(k), AlignLeft = true };
                _wake.UpdateSize();
                _wake.Click += (s, e) => { if (WakeClicked != null) WakeClicked(this, EventArgs.Empty); };
                Controls.Add(_wake);
                foreach (Control c in Controls)
                {
                    c.Cursor = Cursors.Hand;
                    c.MouseEnter += (s, e) => SetHover(true);
                    c.MouseLeave += (s, e) => SetHover(ClientRectangle.Contains(PointToClient(Cursor.Position)));
                    // Rechtsklick auch über "Gruppe wecken": Menü der Gruppe
                    c.MouseUp += (s, e) =>
                    {
                        var src = (Control)s;
                        if (e.Button == MouseButtons.Right && MenuRequested != null)
                            MenuRequested(this, new MouseEventArgs(MouseButtons.Right, 1, src.Left + e.X, src.Top + e.Y, 0));
                    };
                    c.AllowDrop = true;
                    c.DragEnter += (s, e) => OnDragEnter(e);
                    c.DragOver += (s, e) => OnDragOver(e);
                    c.DragLeave += (s, e) => OnDragLeave(e);
                    c.DragDrop += (s, e) => OnDragDrop(e);
                }
            }
            AllowDrop = true;
            tip.SetToolTip(this, L.T(collapsed ? "Klick: aufklappen · Rechtsklick: weitere Funktionen" : "Klick: zuklappen · Rechtsklick: weitere Funktionen"));
            Height = DeviceRow.RowHeight(k); // so hoch wie eine Gerätezeile
            // ab 1.127 Zeile in der gemeinsamen Karte (getönt), 1 px links und rechts für den Rahmen
            Margin = new Padding(1, 0, 1, 0);
        }

        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            if (_wake == null) return;
            int pad = (int)(8 * k);
            _wake.Location = new Point(Width - pad - _wake.Width, (Height - _wake.Height) / 2);
        }

        private void SetHover(bool h)
        {
            if (h == _hover) return;
            _hover = h;
            BackColor = h ? Ui.Hover : Ui.CardHover;
            Invalidate(true);
        }

        protected override void OnMouseEnter(EventArgs e) { SetHover(true); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { SetHover(ClientRectangle.Contains(PointToClient(Cursor.Position))); base.OnMouseLeave(e); }

        // ---------- Gruppe ziehen (Reihenfolge) ----------
        public const string DragFormat = "WakeOnLan.Group";
        private bool _pressed;
        private Point _down;
        /// <summary>Einfügemarke beim Ziehen einer Gruppe: -1 = davor, 1 = dahinter, 0 = keine.</summary>
        public int DropMark;
        /// <summary>Feine Trennlinie oben (nicht direkt unter dem Spaltenkopf).</summary>
        public bool TopLine;
        /// <summary>Letzte Zeile der Karte: zeichnet den oberen Teil der unteren runden Ecken mit.</summary>
        public bool LastInCard;

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left) { _pressed = true; _down = e.Location; }
            base.OnMouseDown(e);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (_pressed && e.Button == MouseButtons.Left && Group.Length > 0)
            {
                var ds = SystemInformation.DragSize;
                if (Math.Abs(e.X - _down.X) > ds.Width || Math.Abs(e.Y - _down.Y) > ds.Height)
                {
                    _pressed = false; // kein Auf-/Zuklappen nach dem Ziehen
                    DoDragDrop(new DataObject(DragFormat, Group), DragDropEffects.Move);
                }
            }
            base.OnMouseMove(e);
        }

        public static string DraggedGroup(DragEventArgs e)
        {
            return e.Data != null && e.Data.GetDataPresent(DragFormat) ? e.Data.GetData(DragFormat) as string : null;
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            bool click = _pressed;
            _pressed = false;
            if (e.Button == MouseButtons.Left && click && ToggleRequested != null) ToggleRequested(this, EventArgs.Empty);
            else if (e.Button == MouseButtons.Right && MenuRequested != null && Group.Length > 0) MenuRequested(this, e);
            base.OnMouseUp(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            // Gruppe als getönte Zeile in der gemeinsamen Karte (ab 1.127), oben feine Trennlinie
            if (LastInCard) ListFoot.PaintLastRow(g, Width, Height, k, BackColor);
            else g.Clear(BackColor);
            if (TopLine) using (var pen = new Pen(Ui.Border)) g.DrawLine(pen, 0, 0, Width, 0);
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            if (DropHighlight)
            {
                var hr = new RectangleF(2 * k, 2 * k, Width - 4 * k, Height - 4 * k);
                using (var hp = Ui.Rounded(hr, 4 * k))
                {
                    using (var hb = new SolidBrush(Ui.InfoBack)) g.FillPath(hb, hp);
                    using (var pen = new Pen(Ui.Primary, 1.5f * k)) g.DrawPath(pen, hp);
                }
            }
            if (DropMark != 0)
            {
                g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                float lh = 3 * k;
                var mark = new RectangleF(8 * k, DropMark < 0 ? 0 : Height - lh, Width - 16 * k, lh);
                using (var mp = Ui.Rounded(mark, lh / 2))
                using (var mb = new SolidBrush(Ui.Primary))
                    g.FillPath(mb, mp);
            }
            int gs = (int)(14 * k);
            var chevron = MenuHelper.Glyph(Collapsed ? MenuHelper.ChevronRight : MenuHelper.ChevronDown, _hover ? Ui.Text : Ui.Muted, gs);
            if (chevron != null)
            {
                g.DrawImage(chevron, (int)(13 * k), (Height - gs) / 2, gs, gs);
                chevron.Dispose();
            }
            var measure = TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix;
            int x = (int)(42 * k);
            int right = (_wake != null ? _wake.Left : Width) - (int)(16 * k);
            using (var fTitle = new Font("Segoe UI Semibold", 11f))
            using (var fInfo = new Font("Segoe UI", 9f))
            {
                var ts = TextRenderer.MeasureText(g, Title, fTitle, Size.Empty, measure);
                int ty = (Height - ts.Height) / 2;
                TextRenderer.DrawText(g, Title, fTitle, new Rectangle(x, ty, Math.Max(0, right - x), ts.Height), Ui.Text, measure | TextFormatFlags.EndEllipsis);
                int total = Rows.Count, online = Rows.Count(r => r.State == DeviceState.Online);
                string info = total == 0 ? L.T("leer – Geräte hierher ziehen")
                    : L.F(total == 1 ? "{0} Gerät" : "{0} Geräte", total) + (online > 0 ? " · " + L.F("{0} online", online) : "");
                var isz = TextRenderer.MeasureText(g, info, fInfo, Size.Empty, measure);
                int ix = x + ts.Width + (int)(12 * k);
                if (ix < right)
                    TextRenderer.DrawText(g, info, fInfo, new Rectangle(ix, ty + ts.Height - isz.Height - (int)(1 * k), right - ix, isz.Height),
                        online > 0 ? Ui.Green : Ui.Muted, measure | TextFormatFlags.EndEllipsis);
            }
        }
    }

    /// <summary>
    /// Grauer Spaltenkopf der Geräteliste (ab 1.127, Regel „Listen in Karten“): 34 × Skalierung, darunter 4 × Skalierung
    /// Luft. "Gerät" sortiert per Klick nach Name (A–Z, erneut Z–A) und zeigt den Pfeil, solange die Reihenfolge so ist;
    /// beim Zeigen darauf ein grauer Pfeil als Hinweis. "Status" steht über der Statusspalte der Zeilen.
    /// Durchsichtig: die Liste malt darunter die Karte, der Kopf nur die graue Fläche in den runden Ecken.
    /// </summary>
    internal sealed class ListHead : Panel
    {
        private readonly float k;
        private bool _hoverName;
        /// <summary>1 = Name A–Z, -1 = Z–A, 0 = eigene Reihenfolge.</summary>
        public int SortState;
        /// <summary>Farbe der Luft unter dem Kopf (erste Zeile ist eine getönte Gruppe); ohne Wert die Kartenfarbe.</summary>
        public Color? GapColor;
        public event EventHandler SortClicked;
        public event MouseEventHandler MenuRequested;

        public ListHead(float scale, ToolTip tip)
        {
            k = scale;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint |
                ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent;
            Height = HeadHeight + (int)(4 * k);
            Margin = new Padding(1, 0, 1, 0);
            _tip = tip;
        }

        private readonly ToolTip _tip;
        private int HeadHeight { get { return (int)(34 * k); } }
        private static readonly TextFormatFlags Flags = TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix;

        private Font LabelFont { get { return Font; } }

        /// <summary>Klickfläche von "Gerät" samt Pfeil.</summary>
        private Rectangle NameArea
        {
            get
            {
                int w = TextRenderer.MeasureText(L.T("Gerät"), LabelFont, Size.Empty, Flags).Width;
                return new Rectangle((int)(34 * k), 1, w + (int)(32 * k), HeadHeight - 1);
            }
        }

        /// <summary>Linke Kante der Statusspalte, wie in DeviceRow (rechts "Wecken", davor 16 Abstand und 170 Status).</summary>
        private int StatusX { get { return Width - (int)(8 * k) - GroupHeader.WakeWidth(k) - (int)(16 * k) - DeviceRow.StatusWidthFor(Width, k); } }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            bool h = NameArea.Contains(e.Location);
            if (h != _hoverName)
            {
                _hoverName = h;
                Cursor = h ? Cursors.Hand : Cursors.Default;
                _tip.SetToolTip(this, h ? L.T("Nach Name sortieren (erneut klicken: umgekehrt). Die Reihenfolge lässt sich danach weiter per Ziehen ändern.") : "");
                Invalidate();
            }
            base.OnMouseMove(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            if (_hoverName) { _hoverName = false; Cursor = Cursors.Default; Invalidate(); }
            base.OnMouseLeave(e);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left && NameArea.Contains(e.Location) && SortClicked != null) SortClicked(this, EventArgs.Empty);
            else if (e.Button == MouseButtons.Right && MenuRequested != null) MenuRequested(this, e);
            base.OnMouseUp(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            // graue Fläche: oben in die runden Ecken der Karte eingepasst (Kartenrand 1 px links und rechts außerhalb)
            var outer = new RectangleF(-1 + 0.5f, 0.5f, Width + 1, HeadHeight + 16 * k);
            using (var path = Ui.Rounded(outer, 8 * k))
            {
                var clip = g.Clip;
                g.SetClip(path, CombineMode.Intersect);
                g.SetClip(new Rectangle(0, 1, Width, HeadHeight), CombineMode.Intersect);
                using (var b = new SolidBrush(Accent.Mix(Ui.Card, Ui.Back, 0.5))) g.FillRectangle(b, 0, 0, Width, HeadHeight + 1);
                g.Clip = clip;
            }
            g.SmoothingMode = SmoothingMode.None;
            // Luft unter dem Kopf in der Farbe der ersten Zeile
            if (GapColor.HasValue)
                using (var b = new SolidBrush(GapColor.Value)) g.FillRectangle(b, 0, HeadHeight + 1, Width, Height - HeadHeight - 1);

            var font = LabelFont;
            string name = L.T("Gerät");
            var size = TextRenderer.MeasureText(g, name, font, Size.Empty, Flags);
            int x = (int)(42 * k), y = 1 + (HeadHeight - 1 - size.Height) / 2;
            bool sorted = SortState != 0;
            TextRenderer.DrawText(g, name, font, new Point(x, y), sorted || _hoverName ? Ui.Text : Ui.Muted, Flags);
            if (sorted || _hoverName)
            {
                // Sortierpfeil Segoe Fluent Icons: E70E aufsteigend, E70D absteigend; beim Zeigen ohne Sortierung grau
                char arrow = SortState < 0 ? '' : '';
                int gs = (int)(10 * k);
                var img = MenuHelper.Glyph(arrow, sorted ? Ui.Text : Ui.Muted, gs);
                if (img != null)
                {
                    g.DrawImage(img, x + size.Width + (int)(8 * k), 1 + (HeadHeight - 1 - gs) / 2, gs, gs);
                    img.Dispose();
                }
            }
            string status = L.T("Status");
            int sx = StatusX;
            if (sx > x + size.Width + (int)(40 * k))
                TextRenderer.DrawText(g, status, font, new Point(sx, y), Ui.Muted, Flags);
        }
    }

    /// <summary>Fuß der Geräteliste: 4 × Skalierung Luft unter der letzten Zeile; Rahmen und runde Ecken malt die Liste.</summary>
    internal sealed class ListFoot : Panel
    {
        private readonly float k;

        public ListFoot(float k)
        {
            this.k = k;
            SetStyle(ControlStyles.SupportsTransparentBackColor | ControlStyles.UserPaint, true);
            BackColor = Color.Transparent;
            Height = FootHeight(k);
            Margin = new Padding(1, 0, 1, 0);
        }

        /// <summary>Farbe der Luft unter der letzten Zeile (getönte Gruppenzeile); ohne Wert die Kartenfarbe der Liste.</summary>
        public Color? Fill;

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            if (!Fill.HasValue) return;
            // unterer Teil der Kartenform (gleiche Form wie PaintLastRow, nach oben verschoben)
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            float top = -100 * k;
            var r = new RectangleF(-0.5f, top, Width + 1, Height - 0.5f - top);
            using (var path = Ui.Rounded(r, 8 * k))
            {
                using (var b = new SolidBrush(Fill.Value)) g.FillPath(b, path);
                using (var p = new Pen(Ui.Border)) g.DrawPath(p, path);
            }
        }

        public static int FootHeight(float k) { return (int)(4 * k) + 1; }

        /// <summary>
        /// Letzte Zeile über dem Fuß: Fensterfarbe, darin die Kartenfläche mit den unteren runden Ecken – dieselbe Form,
        /// die die Liste malt (Kartenrand 1 px links und rechts außerhalb der Zeile, Unterkante im Fuß).
        /// </summary>
        public static void PaintLastRow(Graphics g, int width, int height, float k, Color fill)
        {
            g.Clear(Ui.Back);
            var old = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            float top = -50 * k;
            var r = new RectangleF(-0.5f, top, width + 1, height + FootHeight(k) - 0.5f - top);
            using (var path = Ui.Rounded(r, 8 * k))
            {
                using (var b = new SolidBrush(fill)) g.FillPath(b, path);
                using (var p = new Pen(Ui.Border)) g.DrawPath(p, path);
            }
            g.SmoothingMode = old;
        }
    }
}
