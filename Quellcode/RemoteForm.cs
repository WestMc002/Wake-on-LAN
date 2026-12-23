// Wake on LAN – Einstellungen "Steuerung per Handy" (Port, Kennwort, HTTPS, QR-Code, Firewall, Autostart)
// Copyright (C) 2026 Günther Schoder · https://www.westmc002.de
// Lizenz: GNU General Public License v3.0 oder später (siehe LICENSE)
// SPDX-License-Identifier: GPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Forms;

namespace WakeOnLan
{
    /// <summary>
    /// Dialog in zwei Spalten: links Grundeinstellungen und HTTPS, rechts QR-Code mit Adresse, Firewall und Kurzanleitung.
    /// </summary>
    internal sealed class RemoteForm : FixedForm, IViewLayout, IHasChanges
    {

        // ---------- Rückfrage bei ungespeicherten Änderungen ----------
        private string _baseline;
        private string State() { return ChangeTracker.Snapshot(this, _newPin != null, _logout); }
        public bool HasChanges { get { return _baseline != null && State() != _baseline; } }
        public void ResetChanges() { _baseline = State(); }
        private readonly float k;
        private readonly DeviceStore _store;
        private RemoteSettings _r;
        private readonly bool _demo;

        private ModernCheck _enabled, _https, _allowHttp, _internet;
        private Label _backHint;
        private ModernTextBox _port, _address, _cert, _key, _certPassword, _certName;
        private ModernButton _setPin, _logoutAll, _checkCert, _copy, _firewallButton, _test;
        private ModernPill _srcFile, _srcStore;
        private readonly List<Control> _fileFields = new List<Control>();
        private readonly List<Control> _storeFields = new List<Control>();
        /// <summary>Neues Kennwort aus dem Dialog (wird erst beim Speichern übernommen).</summary>
        private string _newPin;
        private bool _running;

        /// <summary>
        /// Gesetzt, wenn die Seite im Hauptfenster läuft: übernimmt die gespeicherten Einstellungen (Datei speichern, Server
        /// neu starten). Liefert (läuft, Fehler, Meldung) zurück; die Seite bleibt offen (globale Vorgabe: Speichern schließt nicht).
        /// </summary>
        public Action<Action<Tuple<bool, string, string>>> Saved;
        private string _pairCode;
        private readonly System.Windows.Forms.Timer _qrTimer;
        private Label _pinHint, _certStatus, _url, _firewall, _serverStatus, _testResult;
        private InfoBar _error;
        private QrBox _qr;
        private readonly List<Control> _remoteFields = new List<Control>();
        private readonly List<Control> _httpsFields = new List<Control>();
        private bool _logout;
        private int _certCheck;

        public RemoteForm(DeviceStore store, bool demo, bool running, string runError)
        {
            _store = store;
            _demo = demo;
            _running = running;
            _r = store.Remote.Clone();
            if (demo)
            {
                _r.Enabled = true;
                _r.Port = RemoteSettings.DefaultPort;
                _r.Address = "wol.example.com";
                _r.Https = true;
                _r.CertFile = @"C:\Zertifikate\wol.example.com.crt";
                _r.KeyFile = @"C:\Zertifikate\wol.example.com.key";
                _r.PinHash = "demo";
            }
            Theme.Refresh();
            Text = L.T("Steuerung per Handy");
            Icon = Ui.WindowIcon();
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            BackColor = Ui.Back;
            Font = new Font("Segoe UI", 9.5f);
            using (var g = CreateGraphics()) k = g.DpiX / 96f;

            // Aufbau wie Sync Pilot (Einstellungen › Steuerung per Handy): links untereinander die Karten
            // Steuerung, Im Hintergrund, HTTPS, Internet; rechts "Auf dem Handy öffnen". Positionen setzt Arrange().

            // ---------- Steuerung per Handy ----------
            _cBasic = NewCard(L.T("Steuerung per Handy"));
            _enabled = Row(_cBasic, 0, L.T("Webseite für Handy und Tablet"),
                L.T("Geräte ansehen, wecken und herunterfahren – im Browser des Handys, ohne App."), _r.Enabled);
            _lPort = FieldLabel(_cBasic, "Port");
            _port = Box(_cBasic, _r.Port.ToString());
            _lAddress = FieldLabel(_cBasic, L.T("Adresse für das Handy"));
            _address = Box(_cBasic, _r.Address.Length > 0 ? _r.Address : DefaultAddress());
            _addressHint = HintLabel(_cBasic, L.T("Rechnername, IP-Adresse oder Domain/DynDNS-Name (wie im Zertifikat). Daraus entstehen Link und QR-Code."));
            _lPass = FieldLabel(_cBasic, L.T("Kennwort"));
            _setPin = new ModernButton(_r.HasPin ? L.T("Ändern …") : L.T("Festlegen …"), MenuHelper.Lock, false, k) { Kind = ButtonKind.Row, Margin = Padding.Empty };
            _setPin.UpdateSize();
            _setPin.Click += (s, e) => ChoosePin();
            _cBasic.Controls.Add(_setPin);
            _logoutAll = new ModernButton(L.T("Alle Handys abmelden"), MenuHelper.Power, false, k) { Kind = ButtonKind.Row, Margin = Padding.Empty };
            _logoutAll.UpdateSize();
            _logoutAll.Enabled = _r.HasPin;
            _logoutAll.Click += (s, e) =>
            {
                _logout = true;
                _logoutAll.Enabled = false;
                _pinHint.Text = L.T("Alle Handys werden beim Speichern abgemeldet und müssen sich neu anmelden.");
                UpdateUrl();
            };
            _cBasic.Controls.Add(_logoutAll);
            _pinHint = HintLabel(_cBasic, "");

            // ---------- Im Hintergrund ----------
            _cBack = NewCard(L.T("Im Hintergrund"));
            // "Im Infobereich weiterlaufen" und "Mit Windows starten" stehen ab 1.91 unter Einstellungen > Allgemein
            // (unabhängig von der Steuerung per Handy); hier nur Hinweis und aktueller Stand
            bool keep = demo || store.KeepInTray, auto = demo || Autostart.Enabled;
            _backHint = HintLabel(_cBack, L.T("Die Handy-Seite ist nur erreichbar, solange Wake on LAN läuft. Ob es nach dem Schließen im Infobereich weiterläuft und mit Windows startet, stellst du unter Einstellungen > Start und Hintergrund ein.") + "\n\n" + L.F("Zurzeit: Im Infobereich weiterlaufen {0} · Mit Windows starten {1}",
                L.T(keep ? "an" : "aus"), L.T(auto ? "an" : "aus")));
            _remoteFields.AddRange(new Control[] { _port, _address, _setPin, _logoutAll });

            // ---------- Verschlüsselung (HTTPS) ----------
            _cTls = NewCard(L.T("Verschlüsselung (HTTPS)"));
            _https = Row(_cTls, 0, L.T("Verschlüsselt über HTTPS"),
                L.T("Mit eigenem Zertifikat, z. B. von Let's Encrypt. Nötig für den Zugriff aus dem Internet."), _r.Https);
            _allowHttp = Row(_cTls, 1, L.T("Unverschlüsselt im Heimnetz erlauben (HTTP)"),
                L.T("Nur ohne Zertifikat. Im selben Netz lassen sich Kennwort, QR-Code und Anmeldung mitlesen. Das Handy bleibt darum nur bis zum Schließen des Browsers angemeldet, höchstens 12 Stunden."), _r.AllowHttp);
            _srcFile = new ModernPill(L.T("Zertifikatsdatei"), k);
            _srcStore = new ModernPill(L.T("Windows-Zertifikatspeicher"), k);
            _srcFile.Checked = !_r.CertFromStore;
            _srcStore.Checked = _r.CertFromStore;
            _srcFile.Click += (s, e) => SetSource(false);
            _srcStore.Click += (s, e) => SetSource(true);
            _cTls.Controls.Add(_srcFile);
            _cTls.Controls.Add(_srcStore);
            _lCert = FieldLabel(_cTls, L.T("Zertifikat (.crt, .pem, .cer, .pfx, .p12)"));
            _cert = Box(_cTls, _r.CertFile);
            _browseCert = BrowseButton(_cTls, () => ChooseFile(_cert, L.T("Zertifikat auswählen"), L.T("Zertifikate") + " (*.crt;*.pem;*.cer;*.pfx;*.p12)|*.crt;*.pem;*.cer;*.pfx;*.p12|" + L.T("Alle Dateien") + " (*.*)|*.*", true));
            _lKey = FieldLabel(_cTls, L.T("Privater Schlüssel (.key, .pem) – nicht bei .pfx/.p12"));
            _key = Box(_cTls, _r.KeyFile);
            _browseKey = BrowseButton(_cTls, () => ChooseFile(_key, L.T("Privaten Schlüssel auswählen"), L.T("Schlüssel") + " (*.key;*.pem)|*.key;*.pem|" + L.T("Alle Dateien") + " (*.*)|*.*", false));
            _lCertPassword = FieldLabel(_cTls, L.T("Kennwort (nur .pfx/.p12)"));
            _certPassword = Box(_cTls, "");
            _certPassword.Password = true;
            _lCertName = FieldLabel(_cTls, L.T("Domain im Zertifikat (z. B. wol.meinedomain.de)"));
            _certName = Box(_cTls, _r.CertName);
            _storeHint = HintLabel(_cTls, L.T("Z. B. von win-acme abgelegt und automatisch verlängert – Wake on LAN nimmt immer das neueste gültige Zertifikat."));
            _fileFields.AddRange(new Control[] { _lCert, _cert, _browseCert, _lKey, _key, _browseKey, _lCertPassword, _certPassword });
            _storeFields.AddRange(new Control[] { _lCertName, _certName, _storeHint });
            _checkCert = new ModernButton(L.T("Prüfen und übernehmen"), MenuHelper.Shield, false, k) { Kind = ButtonKind.Row, Margin = Padding.Empty };
            _checkCert.UpdateSize();
            _checkCert.Click += (s, e) => CheckCertificate();
            _cTls.Controls.Add(_checkCert);
            _certStatus = HintLabel(_cTls, "");
            _httpsFields.AddRange(new Control[] { _srcFile, _srcStore, _cert, _browseCert, _key, _browseKey, _certPassword, _certName, _checkCert, _certStatus });

            // ---------- Zugriff aus dem Internet ----------
            _cNet = NewCard(L.T("Zugriff aus dem Internet"));
            _internet = Row(_cNet, 0, L.T("Auch aus dem Internet erreichbar"),
                L.T("Portweiterleitung im Router auf diesen PC. Nur mit HTTPS und einem Kennwort ab 12 Zeichen."), _r.Internet);
            _netHint = HintLabel(_cNet, L.T("Schutz: Nach 5 falschen Kennwörtern ist eine Adresse 10 Minuten gesperrt, nach 10 in einer Stunde aus einem Netz dieses Netz 30 Minuten – im Heimnetz geht es weiter. Aus: Die Seite nimmt nur Verbindungen aus dem Heimnetz und per VPN an."));

            // ---------- Auf dem Handy öffnen ----------
            _cOpen = NewCard(L.T("Auf dem Handy öffnen"));
            _qr = new QrBox();
            _cOpen.Controls.Add(_qr);
            _url = new Label { ForeColor = Ui.AccentText, BackColor = Ui.Card, AutoSize = false, AutoEllipsis = true, TextAlign = ContentAlignment.MiddleCenter, Font = new Font("Segoe UI Semibold", 9.5f), UseMnemonic = false };
            _cOpen.Controls.Add(_url);
            _copy = new ModernButton(L.T("Link kopieren"), MenuHelper.Copy, false, k) { Kind = ButtonKind.Row, Margin = Padding.Empty };
            _copy.UpdateSize();
            _copy.Click += (s, e) => { try { Clipboard.SetText(CurrentUrl()); SetCopyText(L.T("Kopiert")); } catch { } };
            _cOpen.Controls.Add(_copy);
            _qrHint = HintLabel(_cOpen, L.T("Der QR-Code meldet das Handy ohne Kennwort an. Er gilt nur einmal, nur solange er hier zu sehen ist (höchstens 10 Minuten) und wird von selbst erneuert."));
            _steps = HintLabel(_cOpen, L.T("1. QR-Code mit der Handy-Kamera scannen (Handy im WLAN, per VPN oder – wenn eingeschaltet – aus dem Internet).\n2. Das Handy ist sofort angemeldet und bleibt es. Ohne Kamera: Link öffnen und Kennwort eingeben.\n3. Im Browsermenü „Zum Startbildschirm hinzufügen“ bzw. „App installieren“ – Wake on LAN öffnet sich dann wie eine App (ohne Browserleiste nur mit HTTPS)."));
            // eigene Karte, damit bei drei Spalten keine Spalte viel höher wird als die anderen
            _cStatus = NewCard(L.T("Status"));
            _serverStatus = HintLabel(_cStatus, "");
            ShowServerStatus(demo || running, runError);
            _test = new ModernButton(L.T("Verbindung testen"), MenuHelper.Link, false, k) { Kind = ButtonKind.Row, Margin = Padding.Empty };
            _test.UpdateSize();
            _test.Click += (s, e) => TestConnection();
            _cStatus.Controls.Add(_test);
            _testResult = HintLabel(_cStatus, "");
            _lFirewall = Heading(_cStatus, "Windows-Firewall");
            _firewall = HintLabel(_cStatus, "");
            _firewallButton = new ModernButton(L.T("Freigeben …"), MenuHelper.Share, false, k) { Kind = ButtonKind.Row, Margin = Padding.Empty };
            _firewallButton.UpdateSize();
            _firewallButton.Click += (s, e) => AllowFirewall();
            _cStatus.Controls.Add(_firewallButton);

            foreach (var c in new Control[] { _cBasic, _cBack, _cTls, _cNet, _cOpen, _cStatus }) Controls.Add(c);

            // ---------- Knöpfe ----------
            var cancel = _cancel = new ModernButton(L.T("Abbrechen"), '\0', false, k) { DialogResult = DialogResult.Cancel, Margin = Padding.Empty };
            var save = _save = new ModernButton(L.T("Speichern"), MenuHelper.Save, true, k) { Margin = Padding.Empty };
            ModernButton.SameWidth(cancel, save);
            save.Click += (s, e) => Save();
            _error = new InfoBar(k) { ForeColor = Ui.Red, BackColor = Ui.Back };
            Controls.Add(_error);
            Controls.Add(save);
            Controls.Add(cancel);
            AcceptButton = save;
            CancelButton = cancel;
            // Hinweistexte ändern ihre Höhe: neu anordnen
            foreach (var l in new[] { _pinHint, _certStatus, _serverStatus, _testResult, _firewall }) l.TextChanged += (s, e) => Relayout();
            Arrange(S(1100)); // als eigenes Fenster: zwei Spalten

            _enabled.CheckedChanged += (s, e) => UpdateState();
            _https.CheckedChanged += (s, e) =>
            {
                if (!_https.Checked) _internet.Checked = false; // aus dem Internet nur mit HTTPS
                UpdateState();
                Relayout(); // Zeile „Unverschlüsselt im Heimnetz erlauben“ ein- bzw. ausblenden
                CheckFirewall();
                if (_https.Checked && HasCertInput()) CheckCertificate();
            };
            _internet.CheckedChanged += (s, e) => { UpdateState(); CheckFirewall(); };
            _port.Box.TextChanged += (s, e) => { UpdateUrl(); CheckFirewall(); _testResult.Text = ""; };
            _address.Box.TextChanged += (s, e) => { UpdateUrl(); _testResult.Text = ""; };
            _cert.Box.TextChanged += (s, e) => _certStatus.Text = "";
            _certName.Box.TextChanged += (s, e) => _certStatus.Text = "";
            _qrTimer = new System.Windows.Forms.Timer { Interval = 9 * 60 * 1000 }; // vor Ablauf des 10-Minuten-Codes erneuern
            _qrTimer.Tick += (s, e) => { _pairCode = null; UpdateUrl(); };
            _qrTimer.Start();
            FormClosed += (s, e) => { _qrTimer.Dispose(); if (_pairCode != null) Pairing.Clear(); };
            ShowSource();
            UpdateState();
            UpdatePinHint();
            if (demo)
            {
                _certStatus.Text = "wol.example.com · gültig bis 31.01.2027";
                _certStatus.ForeColor = Ui.Green;
                _firewall.Text = "Port " + _r.Port + " ist freigegeben.";
                _firewall.ForeColor = Ui.Green;
                _testResult.Text = "Die Seite antwortet unter " + CurrentUrl() + " – Zertifikat in Ordnung. Zuletzt verbunden: 192.168.1.57 (vor 3 Min.).";
                _testResult.ForeColor = Ui.Green;
                _firewallButton.Enabled = false;
            }
            else
            {
                CheckFirewall();
                // beim Öffnen nur lokale Dateien ohne Umleitung prüfen (globale Vorgabe „Automatische Dateizugriffe“)
                if (_r.Https && _r.CertFromStore && _r.CertName.Length > 0) Shown += (s, e) => CheckCertificate();
                else if (_r.Https && !_r.CertFromStore && _r.CertFile.Length > 0)
                {
                    if (CertLoader.SafeToTouch(_r.CertFile) && CertLoader.SafeToTouch(_r.KeyFile)) Shown += (s, e) => CheckCertificate();
                    else
                    {
                        _certStatus.ForeColor = Ui.Muted;
                        _certStatus.Text = L.T("Liegt im Netzwerk oder hinter einer Umleitung – wird nur mit „Prüfen und übernehmen“ bzw. „Speichern“ gelesen.");
                    }
                }
            }
            Theme.Apply(this);
        }

        private int S(float v) { return (int)Math.Round(v * k); }

        private static string DefaultAddress()
        {
            var ips = RemoteSettings.LocalAddresses();
            return ips.Count > 0 ? ips[0] : Environment.MachineName;
        }

        // ================================================================== Aufbau (wie Gerät bearbeiten)

        private CardPanel _cBasic, _cBack, _cTls, _cNet, _cOpen, _cStatus;
        private ModernButton _save, _cancel, _browseCert, _browseKey;
        private Label _lPort, _lAddress, _addressHint, _lPass, _lCert, _lKey, _lCertPassword, _lCertName, _storeHint, _netHint,
            _qrHint, _steps, _lFirewall;
        private readonly List<RowRef> _rows = new List<RowRef>();
        private int _lastWidth;
        private bool _arranging;

        private sealed class RowRef
        {
            public CardPanel Card;
            public int Index;
            public Label Title, Desc;
            public ModernCheck Switch;
        }

        private CardPanel NewCard(string title)
        {
            // Überschrift wie bei Sync Pilot: Semibold 11,5 pt bei x 20 / y 16
            return new CardPanel(k) { Title = title, TitleSize = 11.5f, TitleTop = 16 };
        }

        /// <summary>Einstellungszeile wie bei Sync Pilot: Titel, darunter grau die Beschreibung, rechts der Schalter (64 hoch).</summary>
        private ModernCheck Row(CardPanel card, int index, string title, string desc, bool value)
        {
            var sw = new ModernCheck("", k) { Checked = value, Width = S(46), BackColor = Ui.Card };
            sw.AccessibleName = title;
            var t = new Label { Text = title, ForeColor = Ui.Text, BackColor = Ui.Card, AutoSize = true, UseMnemonic = false, Cursor = Cursors.Hand };
            var d = new Label { Text = desc, ForeColor = Ui.Muted, BackColor = Ui.Card, AutoSize = false, UseMnemonic = false, Font = new Font("Segoe UI", 8.75f) };
            t.Click += (s, e) => { if (sw.Enabled) sw.Checked = !sw.Checked; };
            sw.EnabledChanged += (s, e) => { t.ForeColor = sw.Enabled ? Ui.Text : Ui.Disabled; };
            card.Controls.Add(t);
            card.Controls.Add(d);
            card.Controls.Add(sw);
            _rows.Add(new RowRef { Card = card, Index = index, Title = t, Desc = d, Switch = sw });
            return sw;
        }

        private Label FieldLabel(CardPanel card, string text)
        {
            var l = new Label { Text = text, ForeColor = Ui.Text, BackColor = Ui.Card, AutoSize = false, AutoEllipsis = true, UseMnemonic = false };
            card.Controls.Add(l);
            return l;
        }

        private Label Heading(CardPanel card, string text)
        {
            var l = new Label { Text = text, ForeColor = Ui.Text, BackColor = Ui.Card, AutoSize = false, UseMnemonic = false, Font = new Font("Segoe UI Semibold", 9.5f) };
            card.Controls.Add(l);
            return l;
        }

        private ModernTextBox Box(CardPanel card, string value)
        {
            var box = new ModernTextBox(k) { Text = value };
            card.Controls.Add(box);
            return box;
        }

        private Label HintLabel(CardPanel card, string text)
        {
            var l = new Label { Text = text, ForeColor = Ui.Muted, BackColor = Ui.Card, AutoSize = false, UseMnemonic = false, Font = new Font("Segoe UI", 8.75f) };
            card.Controls.Add(l);
            return l;
        }

        private ModernButton BrowseButton(CardPanel card, Action click)
        {
            var b = new ModernButton("", MenuHelper.Folder, false, k) { HeightUnits = 32, Margin = Padding.Empty, Tip = L.T("Durchsuchen …") };
            b.UpdateSize();
            b.Click += (s, e) => click();
            card.Controls.Add(b);
            return b;
        }

        // ================================================================== Anordnung (wie Sync Pilot)

        private void Relayout()
        {
            if (_lastWidth > 0) Arrange(_lastWidth);
        }

        /// <summary>
        /// Im Hauptfenster ab 1380 Breite drei Spalten. Zwei Spalten ab 900 Breite (links 58 %: Steuerung, Im Hintergrund, HTTPS, Internet; rechts "Auf dem Handy öffnen",
        /// unten bündig mit links), sonst alles untereinander. Speichern/Abbrechen rechts darunter.
        /// </summary>
        protected override void OnLoad(EventArgs e)
        {
            if (TopLevel && _lastWidth > 0)
            {
                // als eigenes Fenster: jetzt mit dem echten Bildschirm neu anordnen und ganz sichtbar machen
                // (vor base.OnLoad, das die Größe festschreibt)
                Arrange(_lastWidth);
                var wa = Screen.FromControl(this).WorkingArea;
                if (Bottom > wa.Bottom) Top = Math.Max(wa.Top, wa.Bottom - Height);
                if (Top < wa.Top) Top = wa.Top;
            }
            base.OnLoad(e);
        }

        public void Arrange(int width)
        {
            if (_cStatus == null || _arranging) return;
            _arranging = true;
            try
            {
                _lastWidth = width;
                // In einem gescrollten Fenster gelten Positionen relativ zur Ansicht. Eingebettet nicht erst nach oben
                // und wieder zurück scrollen (das flackert sichtbar, z. B. beim Klick auf "Zertifikatsdatei"), sondern
                // die Karten am Ende um die Scrollposition verschieben; währenddessen nicht zeichnen.
                int scrollY = AutoScroll ? -AutoScrollPosition.Y : 0;
                bool embedded = !TopLevel;
                if (scrollY != 0 && !embedded) AutoScrollPosition = new Point(0, 0);
                if (embedded && IsHandleCreated) SendMessage(Handle, WM_SETREDRAW, IntPtr.Zero, IntPtr.Zero);
                SuspendLayout();
                int pad = S(24), gap = S(16);
                // im Hauptfenster ab 1380 Breite drei Spalten (bis 1800), sonst höchstens 1200 breit
                bool three = embedded && width - 2 * pad >= S(1380);
                int W = Math.Max(S(420), Math.Min(width - 2 * pad, three ? S(1800) : S(1200)));
                bool two = W >= S(900);
                int leftW = two ? (W - gap) * 58 / 100 : W;
                int rightW = two ? W - gap - leftW : W;
                int y = pad, bottom;
                if (three)
                {
                    // 1: Steuerung, Internet · 2: HTTPS, Status · 3: Auf dem Handy öffnen, Im Hintergrund –
                    // die jeweils untere Karte reicht bis zur Unterkante der höchsten Spalte
                    int cw = (W - 2 * gap) / 3, cw3 = W - 2 * gap - 2 * cw;
                    int hBasic = LayoutBasic(cw), hNet = LayoutNet(cw), hTls = LayoutTls(cw), hStatus = LayoutStatus(cw);
                    int hOpen = LayoutOpen(cw3), hBack = LayoutBack(cw3);
                    int total = Math.Max(Math.Max(hBasic + gap + hNet, hTls + gap + hStatus), hOpen + gap + hBack);
                    int x2 = pad + cw + gap, x3 = x2 + cw + gap;
                    _cBasic.SetBounds(pad, y, cw, hBasic);
                    _cNet.SetBounds(pad, y + hBasic + gap, cw, total - hBasic - gap);
                    _cTls.SetBounds(x2, y, cw, hTls);
                    _cStatus.SetBounds(x2, y + hTls + gap, cw, total - hTls - gap);
                    _cOpen.SetBounds(x3, y, cw3, hOpen);
                    _cBack.SetBounds(x3, y + hOpen + gap, cw3, total - hOpen - gap);
                    bottom = y + total;
                }
                else if (two)
                {
                    // links Steuerung, HTTPS, Internet; rechts "Auf dem Handy öffnen" und "Im Hintergrund" –
                    // so sind beide Spalten etwa gleich hoch und das Fenster passt auf den Bildschirm
                    int ly = y;
                    foreach (var c in new[] { _cBasic, _cTls, _cNet })
                    {
                        int h = c == _cBasic ? LayoutBasic(leftW) : c == _cTls ? LayoutTls(leftW) : LayoutNet(leftW);
                        c.SetBounds(pad, ly, leftW, h);
                        ly += h + gap;
                    }
                    ly -= gap;
                    int rx = pad + leftW + gap;
                    int openH = LayoutOpen(rightW), statusH = LayoutStatus(rightW), backH = LayoutBack(rightW);
                    _cOpen.SetBounds(rx, y, rightW, openH);
                    _cStatus.SetBounds(rx, y + openH + gap, rightW, statusH);
                    int ry = _cStatus.Bottom + gap;
                    _cBack.SetBounds(rx, ry, rightW, Math.Max(backH, ly - ry)); // unten bündig mit links
                    bottom = Math.Max(ly, _cBack.Bottom);
                }
                else
                {
                    int ly = y;
                    foreach (var c in new CardPanel[] { _cBasic, _cBack, _cTls, _cNet, _cOpen, _cStatus })
                    {
                        int h = c == _cBasic ? LayoutBasic(W) : c == _cBack ? LayoutBack(W) : c == _cTls ? LayoutTls(W) : c == _cNet ? LayoutNet(W)
                            : c == _cOpen ? LayoutOpen(W) : LayoutStatus(W);
                        c.SetBounds(pad, ly, W, h);
                        ly += h + gap;
                    }
                    bottom = ly - gap;
                }
                int by = bottom + S(20);
                // "Abbrechen" links, "Speichern" ganz rechts (globale Vorgabe)
                _save.Location = new Point(pad + W - _save.Width, by);
                _cancel.Location = new Point(_save.Left - S(10) - _cancel.Width, by);
                _error.SetBounds(pad, by, Math.Max(S(40), _cancel.Left - pad - S(12)), _save.Height);
                // eingebettet scrollt das Fenster selbst (AutoScroll); eine feste Höhe würde Windows auf die
                // Bildschirmhöhe begrenzen und die Knöpfe unten abschneiden
                if (TopLevel)
                {
                    // als eigenes Fenster höchstens so hoch wie der Bildschirm, sonst scrollen
                    int need = by + _save.Height + pad;
                    AutoScroll = false;
                    ClientSize = new Size(W + 2 * pad, need);
                    // tatsächliche Fensterhöhe mit Rahmen gegen den Arbeitsbereich prüfen
                    int max = Screen.FromControl(this).WorkingArea.Height - S(8);
                    if (Height > max)
                    {
                        AutoScroll = true;
                        AutoScrollMinSize = new Size(0, need);
                        Theme.DarkScroll(this); // erst hier scrollbar: Leiste sonst im dunklen Modus hell
                        ClientSize = new Size(W + 2 * pad + SystemInformation.VerticalScrollBarWidth, need - (Height - max));
                    }
                }
                if (embedded && scrollY != 0)
                    foreach (Control c in Controls) c.Top -= scrollY;
                ResumeLayout(true);
                if (scrollY != 0 && !embedded) AutoScrollPosition = new Point(0, scrollY);
            }
            finally
            {
                _arranging = false;
                if (!TopLevel && IsHandleCreated)
                {
                    SendMessage(Handle, WM_SETREDRAW, (IntPtr)1, IntPtr.Zero);
                    Invalidate(true);
                }
            }
        }

        private const int WM_SETREDRAW = 0x000B;
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

        /// <summary>Zeilen mit Schalter einer Karte untereinander setzen (ab y = 52, mindestens 64 hoch, die Beschreibung
        /// bekommt so viele Zeilen wie sie braucht). Liefert das y unter der letzten Zeile.</summary>
        private int LayoutRows(CardPanel card, int W)
        {
            int y = S(52);
            foreach (var r in _rows)
            {
                if (r.Card != card) continue;
                // „Unverschlüsselt im Heimnetz erlauben“ nur ohne HTTPS zeigen (mit HTTPS ohne Bedeutung)
                bool show = r.Switch != _allowHttp || !_https.Checked;
                r.Switch.Visible = r.Title.Visible = r.Desc.Visible = show;
                if (!show) continue;
                int dw = Math.Max(S(10), W - S(20) - r.Switch.Width - S(32));
                int dh = Math.Max(S(20), TextHeight(r.Desc, dw));
                int h = Math.Max(S(64), S(31) + dh + S(10));
                r.Switch.SetBounds(W - S(20) - r.Switch.Width, y + (h - r.Switch.Height) / 2, r.Switch.Width, r.Switch.Height);
                r.Title.Location = new Point(S(20), y + S(10));
                r.Desc.SetBounds(S(20), y + S(31), dw, dh);
                y += h;
            }
            return y;
        }

        private int TextHeight(Label l, int width)
        {
            if (string.IsNullOrEmpty(l.Text)) return 0;
            return TextRenderer.MeasureText(l.Text, l.Font, new Size(Math.Max(10, width), 0), TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl | TextFormatFlags.NoPrefix).Height + S(2);
        }

        /// <summary>Hinweis an Position y setzen, liefert das neue y darunter.</summary>
        private int PlaceHint(Label l, int x, int y, int w)
        {
            int h = TextHeight(l, w);
            l.SetBounds(x, y, w, Math.Max(1, h));
            // eigener Wert statt l.Visible: das liefert false, solange das Fenster noch nicht angezeigt wird
            bool show = h > 0 && (l != _storeHint || _srcStore.Checked);
            l.Visible = show;
            return show ? y + h + S(10) : y;
        }

        private int LayoutBasic(int W)
        {
            int p = S(20), w = W - 2 * p, g = S(12);
            int y = LayoutRows(_cBasic, W) + S(8);
            int portW = S(96);
            _lPort.SetBounds(p, y, portW, S(22));
            _lAddress.SetBounds(p + portW + g, y, w - portW - g, S(22));
            y += S(24);
            _port.SetBounds(p, y, portW, _port.Height);
            _address.SetBounds(p + portW + g, y, w - portW - g, _address.Height);
            y += _address.Height + S(8);
            y = PlaceHint(_addressHint, p, y, w);
            _lPass.SetBounds(p, y, w, S(22));
            y += S(24);
            _setPin.Location = new Point(p, y);
            _logoutAll.Location = new Point(_setPin.Right + S(8), y);
            y += _setPin.Height + S(8);
            y = PlaceHint(_pinHint, p, y, w);
            return y + S(8);
        }

        private int LayoutBack(int W)
        {
            return PlaceHint(_backHint, S(20), S(52), W - S(40)) + S(10);
        }

        private int LayoutTls(int W)
        {
            int p = S(20), w = W - 2 * p, g = S(8);
            int y = LayoutRows(_cTls, W) + S(8);
            _srcFile.Location = new Point(p, y);
            _srcStore.Location = new Point(_srcFile.Right + g, y);
            y += _srcFile.Height + S(14);
            int bw = _cert.Height; // Symbolknopf quadratisch in Feldhöhe
            if (!_srcStore.Checked)
            {
                _lCert.SetBounds(p, y, w, S(22));
                y += S(24);
                _cert.SetBounds(p, y, w - bw - g, _cert.Height);
                _browseCert.SetBounds(p + w - bw, y, bw, _cert.Height);
                y += _cert.Height + S(12);
                _lKey.SetBounds(p, y, w, S(22));
                y += S(24);
                _key.SetBounds(p, y, w - bw - g, _key.Height);
                _browseKey.SetBounds(p + w - bw, y, bw, _key.Height);
                y += _key.Height + S(12);
                _lCertPassword.SetBounds(p, y, w, S(22));
                y += S(24);
                int pw = Math.Min(S(200), w - _checkCert.Width - g);
                _certPassword.SetBounds(p, y, pw, _certPassword.Height);
                _checkCert.Location = new Point(p + pw + g, y + (_certPassword.Height - _checkCert.Height) / 2);
                y += _certPassword.Height + S(10);
            }
            else
            {
                _lCertName.SetBounds(p, y, w, S(22));
                y += S(24);
                int nw = w - _checkCert.Width - g;
                _certName.SetBounds(p, y, nw, _certName.Height);
                _checkCert.Location = new Point(p + nw + g, y + (_certName.Height - _checkCert.Height) / 2);
                y += _certName.Height + S(10);
                y = PlaceHint(_storeHint, p, y, w);
            }
            y = PlaceHint(_certStatus, p, y, w);
            return y + S(8);
        }

        private int LayoutNet(int W)
        {
            int p = S(20);
            int y = LayoutRows(_cNet, W) + S(4);
            y = PlaceHint(_netHint, p, y, W - 2 * p);
            return y + S(8);
        }

        private int LayoutOpen(int W)
        {
            int p = S(20), w = W - 2 * p;
            int y = S(52);
            int q = Math.Min(S(220), w);
            _qr.SetBounds((W - q) / 2, y, q, q);
            y += q + S(10);
            _url.SetBounds(p, y, w, S(24));
            y += S(28);
            _copy.Location = new Point((W - _copy.Width) / 2, y);
            y += _copy.Height + S(12);
            y = PlaceHint(_qrHint, p, y, w);
            y = PlaceHint(_steps, p, y, w);
            return y + S(6);
        }

        /// <summary>Karte "Status": läuft die Seite, Verbindung testen, Windows-Firewall.</summary>
        private int LayoutStatus(int W)
        {
            int p = S(20), w = W - 2 * p;
            int y = S(48);
            y = PlaceHint(_serverStatus, p, y, w);
            _test.Location = new Point(p, y);
            y += _test.Height + S(10);
            y = PlaceHint(_testResult, p, y, w);
            y += S(4);
            _lFirewall.SetBounds(p, y, w, S(22));
            y += S(24);
            y = PlaceHint(_firewall, p, y, w);
            _firewallButton.Location = new Point(p, y);
            y += _firewallButton.Height + S(16);
            return y;
        }

        private void ChooseFile(ModernTextBox box, string title, string filter, bool isCert)
        {
            using (var dlg = new OpenFileDialog { Title = title, Filter = filter, CheckFileExists = true })
            {
                try
                {
                    string dir = Path.GetDirectoryName(box.Text.Trim().Length > 0 ? box.Text.Trim() : _cert.Text.Trim());
                    if (!string.IsNullOrEmpty(dir) && Directory.Exists(dir)) dlg.InitialDirectory = dir;
                }
                catch { }
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                box.Text = dlg.FileName;
                if (isCert)
                {
                    // passenden Schlüssel daneben vorschlagen, bei .pfx/.p12 keinen
                    if (CertLoader.IsPfx(dlg.FileName)) _key.Text = "";
                    else if (_key.Text.Trim().Length == 0 || !File.Exists(_key.Text.Trim())) _key.Text = CertLoader.GuessKeyFile(dlg.FileName);
                }
                CheckCertificate();
            }
        }

        private void UpdateState()
        {
            bool on = _enabled.Checked;
            foreach (var c in _remoteFields) c.Enabled = on;
            if (on && (!_r.HasPin || _logout || _newPin != null)) _logoutAll.Enabled = false;
            _https.Enabled = on;
            _allowHttp.Enabled = on && !_https.Checked;
            foreach (var c in _httpsFields) c.Enabled = on && _https.Checked;
            ShowSource();
            _internet.Enabled = on && _https.Checked;
            _qr.Enabled = on;
            _copy.Enabled = on;
            _test.Enabled = on && !_testing;
            UpdatePinHint();
            UpdateUrl();
        }

        private void UpdatePinHint()
        {
            if (_logout && _newPin == null) return;
            int min = _internet.Checked ? 12 : 8;
            _pinHint.ForeColor = Ui.Muted;
            if (_newPin != null)
            {
                _pinHint.Text = L.T("Das neue Kennwort wird beim Speichern übernommen – angemeldete Handys müssen sich neu anmelden.");
                if (_newPin.Length < min) { _pinHint.Text = L.F("Das neue Kennwort ist zu kurz (mindestens {0} Zeichen).", min); _pinHint.ForeColor = Ui.Red; }
            }
            else _pinHint.Text = _r.HasPin
                ? L.F("Kennwort ist festgelegt. Mindestens {0} Zeichen. Nur nötig, wenn das Handy keine Kamera hat – sonst meldet der QR-Code an.", min)
                : L.F("Mindestens {0} Zeichen, am besten Buchstaben, Ziffern und Sonderzeichen gemischt. Nur nötig ohne Kamera – sonst meldet der QR-Code an.", min);
        }

        /// <summary>Kennwort zweimal eingeben (wie in Sync Pilot).</summary>
        private void ChoosePin()
        {
            using (var d = new PinForm(_internet.Checked ? 12 : 8, _r.HasPin || _newPin != null))
            {
                if (d.ShowDialog(this) != DialogResult.OK) return;
                _newPin = d.Pin;
            }
            _setPin.Text = L.T("Ändern …");
            _setPin.UpdateSize();
            Relayout();
            _logoutAll.Enabled = false;
            UpdatePinHint();
            UpdateUrl();
        }

        // ================================================================== Herkunft des Zertifikats

        private void SetSource(bool store)
        {
            if (!_srcFile.Enabled) return;
            _srcFile.Checked = !store;
            _srcStore.Checked = store;
            _certStatus.Text = "";
            ShowSource();
            if (HasCertInput()) CheckCertificate();
        }

        private void ShowSource()
        {
            bool store = _srcStore.Checked;
            foreach (var c in _fileFields) c.Visible = !store;
            foreach (var c in _storeFields) c.Visible = store;
            Relayout();
        }

        private bool HasCertInput()
        {
            return _srcStore.Checked ? _certName.Text.Trim().Length > 0 : _cert.Text.Trim().Length > 0;
        }

        /// <summary>Zertifikat so laden, wie es im Dialog gerade eingestellt ist (zum Prüfen mit eigenem Schlüsselnamen).</summary>
        private System.Security.Cryptography.X509Certificates.X509Certificate2 LoadFromForm(string certFile, string keyFile, string password, bool store, string name)
        {
            var t = new RemoteSettings { CertFile = certFile, KeyFile = keyFile, CertMode = store ? "Speicher" : "Datei", CertName = name };
            t.CertPassword = password;
            return t.LoadCertificate(CertLoader.TestKeyName);
        }

        private int PortValue()
        {
            int p;
            return int.TryParse(_port.Text.Trim(), out p) && p >= 1 && p <= 65535 ? p : 0;
        }

        private string CurrentUrl()
        {
            var t = new RemoteSettings { Https = _https.Checked, Port = PortValue() > 0 ? PortValue() : RemoteSettings.DefaultPort };
            return t.Url(_address.Text.Trim().Length > 0 ? _address.Text.Trim() : DefaultAddress());
        }

        private void UpdateUrl()
        {
            string url = CurrentUrl();
            _url.Text = url;
            _qr.Text = _enabled.Checked ? QrText(url) : "";
            SetCopyText(L.T("Link kopieren"));
        }

        /// <summary>
        /// Inhalt des QR-Codes: Link mit Einmal-Code (meldet ohne Kennwort an), solange der Server mit diesen Einstellungen läuft;
        /// sonst nur der Link (dann Anmeldung mit Kennwort).
        /// </summary>
        private string QrText(string url)
        {
            // nicht nach "Alle Handys abmelden" bzw. neuem Kennwort: der Anmeldeschlüssel wird beim Speichern ersetzt
            bool same = _running && !_demo && _r.Enabled && PortValue() == _r.Port && _https.Checked == _r.Https && !_logout && _newPin == null;
            if (!same) return url;
            if (_pairCode == null) _pairCode = Pairing.NewCode();
            return url + "#pair=" + _pairCode;
        }

        private void SetCopyText(string text)
        {
            if (_copy.Text == text) return;
            _copy.Text = text;
            _copy.UpdateSize();
            Relayout();
        }

        // ================================================================== Zertifikat und Firewall

        /// <summary>Zertifikat im Hintergrund laden (Zwischenzertifikate nachladen kann einige Sekunden dauern).</summary>
        private void CheckCertificate()
        {
            if (_demo) return;
            string certFile = _cert.Text.Trim(), keyFile = _key.Text.Trim();
            string password = _certPassword.Text.Length > 0 ? _certPassword.Text : _r.CertPassword;
            bool store = _srcStore.Checked;
            string name = _certName.Text.Trim();
            if (!HasCertInput()) { _certStatus.Text = ""; return; }
            int run = ++_certCheck;
            _certStatus.ForeColor = Ui.Muted;
            _certStatus.Text = L.T("Prüfe Zertifikat …");
            ThreadPool.QueueUserWorkItem(_ =>
            {
                string text;
                bool ok = false, warn = false;
                List<string> names = null;
                try
                {
                    using (var cert = LoadFromForm(certFile, keyFile, password, store, name))
                    {
                        names = CertLoader.DnsNames(cert);
                        text = CertLoader.Describe(cert);
                        ok = true;
                        if (cert.NotAfter < DateTime.Now) { text = L.T("Abgelaufen: ") + text; ok = false; }
                        else if (cert.NotAfter < DateTime.Now.AddDays(14)) { text += L.T(" – läuft bald ab"); warn = true; }
                    }
                }
                catch (Exception ex) { text = ex.Message; }
                finally { CertLoader.DeleteTestKey(); }
                if (IsDisposed || !IsHandleCreated) return;
                try
                {
                    BeginInvoke(new Action(() =>
                    {
                        if (run != _certCheck) return;
                        _certStatus.Text = text;
                        _certStatus.ForeColor = !ok ? Ui.Red : warn ? Ui.Yellow : Ui.Green;
                        // Adresse aus dem Zertifikat übernehmen, wenn bisher nur eine IP/der Rechnername drinsteht
                        if (ok && names != null && names.Count > 0 && !MatchesCertificate(_address.Text.Trim(), names) && !names[0].StartsWith("*"))
                        {
                            string a = _address.Text.Trim();
                            System.Net.IPAddress ip;
                            if (a.Length == 0 || System.Net.IPAddress.TryParse(a, out ip) || a.Equals(Environment.MachineName, StringComparison.OrdinalIgnoreCase))
                                _address.Text = names[0];
                        }
                    }));
                }
                catch (InvalidOperationException) { }
            });
        }

        /// <summary>Passt die Adresse zu einem Namen im Zertifikat (auch *.domain)?</summary>
        internal static bool MatchesCertificate(string address, List<string> names)
        {
            if (string.IsNullOrEmpty(address)) return false;
            foreach (string n in names)
            {
                if (string.Equals(n, address, StringComparison.OrdinalIgnoreCase)) return true;
                if (n.StartsWith("*.") && address.EndsWith(n.Substring(1), StringComparison.OrdinalIgnoreCase)
                    && address.Substring(0, address.Length - n.Length + 1).IndexOf('.') < 0) return true;
            }
            return false;
        }

        /// <summary>Zugriff aus dem Internet in der Seite gewählt (nur zusammen mit HTTPS wirksam).</summary>
        private bool InternetChosen { get { return _internet.Checked && _https.Checked; } }

        private void CheckFirewall()
        {
            if (_demo) return;
            int port = PortValue();
            if (port == 0) { _firewall.Text = ""; return; }
            bool internet = InternetChosen;
            _firewall.ForeColor = Ui.Muted;
            _firewall.Text = L.T("Prüfe …");
            ThreadPool.QueueUserWorkItem(_ =>
            {
                string problem = Firewall.Problem(port, internet);
                bool windowsOn = Firewall.WindowsFirewallOn();
                var others = Firewall.OtherFirewalls();
                if (IsDisposed || !IsHandleCreated) return;
                try
                {
                    BeginInvoke(new Action(() =>
                    {
                        if (PortValue() != port || InternetChosen != internet) return;
                        string text = problem != null ? problem + "."
                            : windowsOn ? L.F("Port {0} ist in der Windows-Firewall freigegeben.", port)
                            : L.T("Die Windows-Firewall ist aus – dort ist nichts nötig.");
                        if (others.Count > 0)
                            text += L.F(" Zusätzlich aktiv: {0} – dort eingehend TCP-Port {1} ebenfalls erlauben.", string.Join(", ", others), port);
                        _firewall.Text = text;
                        _firewall.ForeColor = problem != null || others.Count > 0 ? Ui.Yellow : Ui.Green;
                        _firewallButton.Enabled = problem != null;
                    }));
                }
                catch (InvalidOperationException) { }
            });
        }

        private bool _testing;

        /// <summary>
        /// "Verbindung testen": die laufende Seite über die eingetragene Adresse aufrufen. Vom PC selbst aus beweist das nur,
        /// dass Adresse, Server und Zertifikat stimmen – ob die Firewall andere Geräte durchlässt, zeigt der letzte Zugriff
        /// eines Handys (WebServer.LastClient) oder ein Umweg über den Router (Adresse zeigt nicht auf diesen PC).
        /// </summary>
        private void TestConnection()
        {
            if (_demo || _testing) return;
            string address = _address.Text.Trim().Length > 0 ? _address.Text.Trim() : DefaultAddress();
            if (!_running || !_r.Enabled || PortValue() != _r.Port || _https.Checked != _r.Https)
            {
                _testResult.ForeColor = Ui.Yellow;
                _testResult.Text = _running && _r.Enabled ? L.T("Bitte zuerst speichern – getestet wird die laufende Seite mit den gespeicherten Einstellungen.")
                    : L.T("Die Seite läuft nicht – bitte zuerst einschalten und speichern.");
                return;
            }
            string url = CurrentUrl();
            int port = _r.Port;
            bool https = _r.Https;
            _testing = true;
            _test.Enabled = false;
            _testResult.ForeColor = Ui.Muted;
            _testResult.Text = L.F("Teste {0} …", url);
            ThreadPool.QueueUserWorkItem(_ =>
            {
                ConnectionTest.Result r;
                try { r = ConnectionTest.Run(address, port, https); }
                catch (Exception ex) { r = new ConnectionTest.Result { Error = ex.Message }; }
                if (IsDisposed || !IsHandleCreated) return;
                try
                {
                    BeginInvoke(new Action(() =>
                    {
                        _testing = false;
                        _test.Enabled = _enabled.Checked;
                        if (!r.Ok)
                        {
                            _testResult.ForeColor = Ui.Red;
                            _testResult.Text = r.Error;
                            return;
                        }
                        string text = L.F("Die Seite antwortet unter {0}", url) +
                            (!https ? "." : r.CertProblem == null ? L.T(" – Zertifikat in Ordnung.") : L.F(" – aber {0}.", r.CertProblem));
                        DateTime when;
                        string client = WebServer.LastClient(out when);
                        bool proven = client != null || !r.Own;
                        if (client != null)
                            text += L.F(" Zuletzt verbunden: {0} ({1}) – andere Geräte kommen durch die Firewall.", client, DeviceRow.Ago(when));
                        else if (!r.Own)
                            text += L.T(" Die Adresse führt über den Router zurück zu diesem PC – Weiterleitung und Firewall lassen die Verbindung durch.");
                        else
                            text += L.T(" Dieser Test läuft auf dem PC selbst und geht nicht durch die Firewall. Ob andere Geräte durchkommen, steht hier, sobald sich ein Handy verbunden hat – dann noch einmal testen.");
                        _testResult.ForeColor = r.CertProblem != null ? Ui.Yellow : proven ? Ui.Green : Ui.Text;
                        _testResult.Text = text;
                    }));
                }
                catch (InvalidOperationException) { }
            });
        }

        private void AllowFirewall()
        {
            int port = PortValue();
            if (port == 0) { Fail(L.T("Bitte zuerst einen gültigen Port eingeben."), _port); return; }
            string error = Firewall.Allow(port, InternetChosen);
            if (error != null) _error.Text = error;
            CheckFirewall();
        }

        // ================================================================== Speichern

        private void Save()
        {
            _error.Text = "";
            bool on = _enabled.Checked;
            int port = PortValue();
            string pin = _newPin ?? "";
            string address = _address.Text.Trim();
            if (on)
            {
                if (port == 0) { Fail(L.T("Der Port muss zwischen 1 und 65535 liegen."), _port); return; }
                if (address.Length == 0) { Fail(L.T("Bitte die Adresse für das Handy eingeben."), _address); return; }
                if (address.Contains("/") || address.Contains(" ")) { Fail(L.T("Bitte nur den Namen bzw. die IP eintragen, ohne http:// und ohne Pfad."), _address); return; }
                int min = _internet.Checked ? 12 : 8;
                if (pin.Length > 0 && pin.Trim().Length < min) { Fail(L.F("Das Kennwort braucht mindestens {0} Zeichen – bitte unter „Ändern …“ ein längeres festlegen.", min), null); return; }
                if (pin.Length == 0 && !_r.HasPin) { Fail(L.F("Bitte unter „Festlegen …“ ein Kennwort festlegen (mindestens {0} Zeichen).", min), null); return; }
                if (pin.Length == 0 && _internet.Checked && !_r.Internet)
                {
                    Fail(L.T("Für den Zugriff aus dem Internet bitte unter „Ändern …“ ein neues Kennwort mit mindestens 12 Zeichen festlegen."), null);
                    return;
                }
                if (!_https.Checked && !_allowHttp.Checked)
                {
                    Fail(L.T("Bitte HTTPS einrichten oder „Unverschlüsselt im Heimnetz erlauben“ einschalten."), null);
                    return;
                }
                if (_https.Checked)
                {
                    string certFile = _cert.Text.Trim();
                    bool store = _srcStore.Checked;
                    if (store && _certName.Text.Trim().Length == 0) { Fail(L.T("Bitte die Domain des Zertifikats eintragen."), _certName); return; }
                    ModernTextBox certField = store ? _certName : _cert;
                    if (!store && certFile.Length == 0) { Fail(L.T("Bitte das Zertifikat auswählen."), certField); return; }
                    string password = _certPassword.Text.Length > 0 ? _certPassword.Text : _r.CertPassword;
                    List<string> names;
                    Cursor = Cursors.WaitCursor;
                    try
                    {
                        using (var cert = LoadFromForm(certFile, _key.Text.Trim(), password, store, _certName.Text.Trim()))
                        {
                            names = CertLoader.DnsNames(cert);
                            if (cert.NotAfter < DateTime.Now) { Fail(L.F("Das Zertifikat ist abgelaufen ({0}).", L.Date(cert.NotAfter)), certField); return; }
                        }
                    }
                    catch (Exception ex) { Fail(ex.Message, certField); return; }
                    finally { Cursor = Cursors.Default; CertLoader.DeleteTestKey(); }
                    if (!MatchesCertificate(address, names) &&
                        MessageBox.Show(this, L.F("Die Adresse „{0}“ steht nicht im Zertifikat (gilt für {1}).\r\n\r\nDas Handy zeigt dann eine Sicherheitswarnung. Trotzdem speichern?", address, string.Join(", ", names)), Ui.AppName, MessageBoxButtons.YesNo, MessageBoxIcon.Warning,
                            MessageBoxDefaultButton.Button2) != DialogResult.Yes)
                    {
                        _address.Box.Focus();
                        return;
                    }
                }
            }

            // übernehmen
            var r = _store.Remote;
            r.Enabled = on;
            if (port > 0) r.Port = port;
            r.Address = address;
            // Wechsel auf HTTPS: alle über HTTP (im Klartext) vergebenen Anmeldungen widerrufen, auch für einen späteren Wechsel zurück
            if (_https.Checked && !r.Https) r.HttpNotBefore = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            r.Https = _https.Checked;
            r.AllowHttp = _allowHttp.Checked;
            r.Internet = _internet.Checked && _https.Checked;
            r.CertFile = _cert.Text.Trim();
            r.KeyFile = CertLoader.IsPfx(r.CertFile) ? "" : _key.Text.Trim();
            r.CertMode = _srcStore.Checked ? "Speicher" : "Datei";
            r.CertName = _certName.Text.Trim();
            if (_certPassword.Text.Length > 0) r.CertPassword = _certPassword.Text;
            if (pin.Length > 0) r.SetPin(pin.Trim());
            else if (_logout || (r.HasPin && r.Token() == null)) r.NewSecret();
            if (!_demo)
            {
                if (on)
                {
                    string problem = Firewall.Problem(r.Port, r.InternetActive);
                    if (problem != null && MessageBox.Show(this, problem + ".\r\n\r\n" + L.F("Damit das Handy diesen PC erreicht, muss die Windows-Firewall Port {0} freigeben. Jetzt freigeben? (Windows fragt nach Administratorrechten.)", r.Port), Ui.AppName, MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes)
                    {
                        string error = Firewall.Allow(r.Port, r.InternetActive);
                        if (error != null) MessageBox.Show(this, error, Ui.AppName, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    }
                }
            }
            if (Saved != null && !TopLevel)
            {
                _error.ForeColor = Ui.Muted;
                _error.Text = on ? L.T("Speichern … Webserver startet.") : L.T("Speichern …");
                Saved(result => { if (!IsDisposed) AfterSaved(result); });
                return;
            }
            DialogResult = DialogResult.OK;
            Close();
        }

        private void ShowServerStatus(bool running, string runError)
        {
            if (running) { _serverStatus.Text = L.T("Läuft – Handys können sich verbinden."); _serverStatus.ForeColor = Ui.Green; }
            else if (!string.IsNullOrEmpty(runError)) { _serverStatus.Text = L.T("Nicht gestartet: ") + runError; _serverStatus.ForeColor = Ui.Red; }
            else if (!_enabled.Checked) { _serverStatus.Text = L.T("Ausgeschaltet."); _serverStatus.ForeColor = Ui.Muted; }
            else { _serverStatus.Text = L.T("Startet nach dem Speichern."); _serverStatus.ForeColor = Ui.Muted; }
        }

        /// <summary>Nach dem Speichern im Hauptfenster: Stand neu einlesen, Seite bleibt offen, kurze grüne Meldung.</summary>
        private void AfterSaved(Tuple<bool, string, string> result)
        {
            _running = result.Item1;
            _r = _store.Remote.Clone();
            _newPin = null;
            _logout = false;
            _pairCode = null;
            _certPassword.Text = "";
            _testResult.Text = "";
            ShowServerStatus(_running, result.Item2);
            UpdateState();
            UpdateUrl();
            ResetChanges(); // gespeicherter Stand ist der neue Ausgangspunkt
            _error.ForeColor = string.IsNullOrEmpty(result.Item2) ? Ui.Green : Ui.Red;
            _error.Text = string.IsNullOrEmpty(result.Item2) ? result.Item3 : L.T("Gespeichert, aber nicht gestartet: ") + result.Item2;
            if (!string.IsNullOrEmpty(result.Item2)) return; // Fehler bleiben stehen
            // Erfolgsmeldung nach 5 s ausblenden (Regel „Info- und Statuszeilen“, ab 1.142; vorher 6 s, auch bei Fehlern)
            var t = new System.Windows.Forms.Timer { Interval = 5000 };
            string shown = _error.Text;
            t.Tick += (s, e) => { t.Dispose(); if (!IsDisposed && _error.Text == shown) _error.Text = ""; };
            t.Start();
        }

        private void Fail(string text, ModernTextBox field)
        {
            _error.ForeColor = Ui.Red;
            _error.Text = text;
            if (field != null) { field.Box.Focus(); field.Box.SelectAll(); }
        }
    }

    /// <summary>Kennwort für die Handy-Steuerung festlegen: zweimal eingeben (wie in Sync Pilot).</summary>
    internal sealed class PinForm : FixedForm
    {
        private readonly float k;
        private readonly ModernTextBox _p1, _p2;
        private readonly InfoBar _error;
        private readonly int _min;

        public string Pin { get { return _p1.Text.Trim(); } }

        public PinForm(int minLength, bool change)
        {
            _min = minLength;
            Theme.Refresh();
            Text = change ? L.T("Kennwort ändern") : L.T("Kennwort festlegen");
            Icon = Ui.WindowIcon();
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            BackColor = Ui.Back;
            Font = new Font("Segoe UI", 9.5f);
            using (var g = CreateGraphics()) k = g.DpiX / 96f;
            int pad = S(24), w = S(360), y = S(20);
            var info = new Label
            {
                Text = L.F("Mit diesem Kennwort meldet sich ein Handy ohne Kamera an. Mindestens {0} Zeichen, am besten Buchstaben, Ziffern und Sonderzeichen gemischt.", minLength) + (change ? L.T(" Angemeldete Handys müssen sich danach neu anmelden.") : ""),
                ForeColor = Ui.Muted, BackColor = Ui.Back, AutoSize = false, Font = new Font("Segoe UI", 8.5f),
                Location = new Point(pad, y), Size = new Size(w, S(52))
            };
            Controls.Add(info);
            y += S(60);
            Controls.Add(new Label { Text = L.T("Kennwort"), ForeColor = Ui.Text, BackColor = Ui.Back, AutoSize = false, Location = new Point(pad, y), Size = new Size(w, S(22)) });
            y += S(24);
            _p1 = new ModernTextBox(k) { Location = new Point(pad, y), Width = w, Password = true };
            _p1.Box.AccessibleName = L.T("Kennwort");
            Controls.Add(_p1);
            y += _p1.Height + S(12);
            Controls.Add(new Label { Text = L.T("Kennwort wiederholen"), ForeColor = Ui.Text, BackColor = Ui.Back, AutoSize = false, Location = new Point(pad, y), Size = new Size(w, S(22)) });
            y += S(24);
            _p2 = new ModernTextBox(k) { Location = new Point(pad, y), Width = w, Password = true };
            _p2.Box.AccessibleName = L.T("Kennwort wiederholen");
            Controls.Add(_p2);
            y += _p2.Height + S(8);
            _error = new InfoBar(k) { ForeColor = Ui.Red, BackColor = Ui.Back, Location = new Point(pad, y), Size = new Size(w, S(30)) };
            Controls.Add(_error);
                        y += S(38);
            var cancel = new ModernButton(L.T("Abbrechen"), '\0', false, k) { DialogResult = DialogResult.Cancel, Margin = Padding.Empty };
            // Unterdialog, der selbst nichts speichert: "Übernehmen" (globale Vorgabe), "Abbrechen" links daneben
            var ok = new ModernButton(L.T("Übernehmen"), MenuHelper.Accept, true, k) { Margin = Padding.Empty };
            ModernButton.SameWidth(cancel, ok);
            ok.Click += (s, e) => Accept();
            ok.Location = new Point(pad + w - ok.Width, y);
            cancel.Location = new Point(ok.Left - S(10) - cancel.Width, y);
            Controls.Add(ok);
            Controls.Add(cancel);
            AcceptButton = ok;
            CancelButton = cancel;
            ClientSize = new Size(w + 2 * pad, y + ok.Height + pad);
            Theme.Apply(this);
        }

        private int S(float v) { return (int)Math.Round(v * k); }

        private void Accept()
        {
            if (_p1.Text.Trim().Length < _min) { _error.Text = L.F("Mindestens {0} Zeichen.", _min); _p1.Box.Focus(); return; }
            if (_p1.Text != _p2.Text) { _error.Text = L.T("Die beiden Eingaben sind nicht gleich."); _p2.Box.Focus(); return; }
            DialogResult = DialogResult.OK;
            Close();
        }
    }

    /// <summary>QR-Code als Bild (dunkle Module auf weißem Grund, auch im Dunkelmodus).</summary>
    internal sealed class QrBox : Control
    {
        private QrCode _code;

        public QrBox()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        }

        protected override void OnTextChanged(EventArgs e)
        {
            base.OnTextChanged(e);
            try { _code = string.IsNullOrEmpty(Text) ? null : QrCode.Encode(Text); }
            catch { _code = null; }
            Invalidate();
        }

        protected override void OnEnabledChanged(EventArgs e) { base.OnEnabledChanged(e); Invalidate(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(Parent != null ? Parent.BackColor : Ui.Card);
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            using (var path = Ui.Rounded(new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f), 8))
            {
                using (var b = new SolidBrush(Color.White)) g.FillPath(b, path);
                using (var pen = new Pen(Ui.Border)) g.DrawPath(pen, path);
            }
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.None;
            if (_code == null || !Enabled)
            {
                TextRenderer.DrawText(g, Enabled ? "" : L.T("Ausgeschaltet"), Font, ClientRectangle, Color.FromArgb(157, 157, 157),
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                return;
            }
            int modules = _code.Size + 8; // 4 Module Ruhezone ringsum
            int cell = Math.Max(1, Math.Min(Width, Height) / modules);
            int total = cell * modules;
            int ox = (Width - total) / 2 + 4 * cell, oy = (Height - total) / 2 + 4 * cell;
            using (var b = new SolidBrush(Color.FromArgb(20, 20, 20)))
                for (int y = 0; y < _code.Size; y++)
                    for (int x = 0; x < _code.Size; x++)
                        if (_code[x, y]) g.FillRectangle(b, ox + x * cell, oy + y * cell, cell, cell);
        }
    }

    /// <summary>Windows-Firewall: Freigabe "Wake on LAN (Handy)" für den Port prüfen und (mit Administratorrechten) anlegen.</summary>
    internal static class Firewall
    {
        public const string RuleName = "Wake on LAN (Handy)";

        /// <summary>Heimnetz und VPN – dieselben Bereiche, die der Webserver ohne Internet-Option annimmt (WebServer.IsLocalNetwork).</summary>
        private static readonly string[] LocalRanges =
        {
            "10.0.0.0/8", "172.16.0.0/12", "192.168.0.0/16", "169.254.0.0/16", "100.64.0.0/10", "fc00::/7", "fe80::/10"
        };

        private const int TcpProtocol = 6;
        private const int ProfileDomain = 1, ProfilePrivate = 2, ProfilePublic = 4;

        /// <summary>
        /// null = alles in Ordnung (oder nicht prüfbar), sonst eine kurze Beschreibung des Problems.
        /// internet = Zugriff aus dem Internet eingeschaltet (nur mit HTTPS); sonst muss die Regel auf Heimnetz und VPN begrenzt sein.
        /// Referenz: Sync Pilot ab 1.104 (Firewall.Problem, RuleProblem, PortProblem, OnlyLocal).
        /// </summary>
        public static string Problem(int port, bool internet)
        {
            try
            {
                Type t = Type.GetTypeFromProgID("HNetCfg.FwPolicy2");
                if (t == null) return null;
                dynamic policy = Activator.CreateInstance(t);
                int current = policy.CurrentProfileTypes;
                bool active = false;
                foreach (int profile in new[] { ProfileDomain, ProfilePrivate, ProfilePublic })
                {
                    if ((current & profile) == 0) continue;
                    object on = t.InvokeMember("FirewallEnabled", System.Reflection.BindingFlags.GetProperty, null, (object)policy, new object[] { profile });
                    if (on is bool && (bool)on) active = true;
                }
                if (!active) return null; // Windows-Firewall aus (z. B. anderes Firewall-Programm)
                // alle Regeln dieses Namens prüfen (von Hand angelegte Doppel eingeschlossen)
                var rules = new List<object>();
                foreach (dynamic r in policy.Rules)
                {
                    string name = r.Name;
                    if (string.Equals(name, RuleName, StringComparison.OrdinalIgnoreCase)) rules.Add(r);
                }
                if (rules.Count == 0) return L.T("Die Windows-Firewall-Freigabe fehlt");
                string problem = null;
                bool usable = false;
                foreach (dynamic rule in rules)
                {
                    string p = RuleProblem(rule, port, current, internet);
                    if (p == null) usable = true;
                    else if (problem == null || p.StartsWith("!", StringComparison.Ordinal)) problem = p;
                }
                // zu weit gefasste Regeln („!“) zählen immer, sonst genügt eine passende
                if (problem != null && (problem.StartsWith("!", StringComparison.Ordinal) || !usable)) return problem.TrimStart('!');
                return null;
            }
            catch
            {
                return L.T("Die Windows-Firewall konnte nicht geprüft werden");
            }
        }

        /// <summary>Problem einer Regel; „!“ am Anfang = die Regel reicht weiter als vorgesehen.</summary>
        private static string RuleProblem(dynamic rule, int port, int current, bool internet)
        {
            bool enabled = rule.Enabled;
            int action = rule.Action, direction = rule.Direction, profiles = rule.Profiles, protocol = rule.Protocol;
            string ports = rule.LocalPorts;
            string app = rule.ApplicationName;
            string remote = rule.RemoteAddresses;
            bool edge = false;
            try { edge = rule.EdgeTraversal; } catch { }
            if (!enabled || action != 1 || direction != 1) return L.T("Die Firewall-Freigabe ist ausgeschaltet");
            // zu weit: ohne Programmbindung, für alle Protokolle, weitere Ports, auch öffentliche Netze, Internet-Adressen, Edge Traversal
            if (string.IsNullOrEmpty(app)) return "!" + L.T("Die Firewall-Freigabe gilt für alle Programme – bitte neu freigeben");
            if (!string.Equals(app, Application.ExecutablePath, StringComparison.OrdinalIgnoreCase))
                return L.T("Die Firewall-Freigabe gilt für einen anderen Programmordner");
            if (protocol != TcpProtocol)
                return protocol == 256 ? "!" + L.T("Die Firewall-Freigabe gilt für alle Protokolle – bitte neu freigeben") : L.T("Die Firewall-Freigabe gilt nicht für TCP");
            string portProblem = PortProblem(ports, port);
            if (portProblem != null) return portProblem;
            if ((profiles & ProfilePublic) != 0) return "!" + L.T("Die Firewall-Freigabe gilt auch in öffentlichen Netzen – bitte neu freigeben");
            if (edge) return "!" + L.T("Die Firewall-Freigabe lässt Verbindungen über Edge Traversal zu – bitte neu freigeben");
            if (!internet)
            {
                if (!OnlyLocal(remote)) return "!" + L.T("Die Firewall-Freigabe gilt auch für Adressen aus dem Internet – bitte neu freigeben");
            }
            else if (remote != "*") return L.T("Die Firewall-Freigabe gilt nur für das Heimnetz – für den Zugriff aus dem Internet bitte neu freigeben");
            // CurrentProfileTypes enthält die Profile aller Verbindungen: ein öffentlicher Zusatzadapter (VPN, Hyper-V)
            // setzt „Öffentlich“ mit. Nur warnen, wenn kein Netz privat bzw. Domäne ist.
            if ((current & (ProfilePrivate | ProfileDomain)) == 0)
                return L.T("Das Netzwerk ist in Windows als „Öffentlich“ eingestuft – bitte auf „Privat“ umstellen");
            return null;
        }

        /// <summary>
        /// Lokale Ports: genau der eigene Port = in Ordnung. Listen, Bereiche und Schlüsselwörter, die den eigenen Port
        /// und mehr freigeben, gelten als zu weit („!“); fehlt der eigene Port, gilt die Regel für einen anderen Port.
        /// </summary>
        private static string PortProblem(string ports, int port)
        {
            string own = port.ToString(System.Globalization.CultureInfo.InvariantCulture);
            string all = (ports ?? "").Trim();
            if (all == own) return null;
            if (all == "*") return "!" + L.T("Die Firewall-Freigabe gilt für alle Ports – bitte neu freigeben");
            bool covers = false, other = false;
            foreach (string raw in all.Split(','))
            {
                string e = raw.Trim();
                if (e.Length == 0) continue;
                int a, b, dash = e.IndexOf('-');
                if (dash > 0 && int.TryParse(e.Substring(0, dash).Trim(), out a) && int.TryParse(e.Substring(dash + 1).Trim(), out b))
                {
                    if (a <= port && port <= b) covers = true;
                    if (a != port || b != port) other = true;
                }
                else if (int.TryParse(e, out a))
                {
                    if (a == port) covers = true; else other = true;
                }
                else other = true; // Schlüsselwörter (z. B. RPC) oder Unlesbares
            }
            if (!covers) return L.T("Die Firewall-Freigabe gilt für einen anderen Port");
            if (other) return "!" + L.T("Die Firewall-Freigabe gilt auch für weitere Ports – bitte neu freigeben");
            return null;
        }

        /// <summary>Liegt jeder Eintrag der Remote-Adressen ganz in den Heimnetz-/VPN-Bereichen? Unbekanntes zählt als nein.</summary>
        private static bool OnlyLocal(string remote)
        {
            if (string.IsNullOrEmpty(remote)) return false;
            foreach (string raw in remote.Split(','))
            {
                string e = raw.Trim();
                if (e.Length == 0) continue;
                if (e.Equals("LocalSubnet", StringComparison.OrdinalIgnoreCase)) continue; // nur das eigene Teilnetz
                byte[] lo, hi;
                if (!Range(e, out lo, out hi)) return false; // "*", Schlüsselwörter wie "Internet", Unlesbares
                bool inside = false;
                foreach (string block in LocalRanges)
                {
                    byte[] blo, bhi;
                    if (Range(block, out blo, out bhi) && blo.Length == lo.Length && Compare(lo, blo) >= 0 && Compare(hi, bhi) <= 0) { inside = true; break; }
                }
                if (!inside) return false;
            }
            return true;
        }

        /// <summary>Eintrag „Adresse“, „Adresse/Maske“, „Adresse/Präfix“ oder „Von-Bis“ als Bereich (Bytes).</summary>
        private static bool Range(string e, out byte[] lo, out byte[] hi)
        {
            lo = hi = null;
            System.Net.IPAddress a, b;
            int dash = e.IndexOf('-');
            if (dash > 0)
            {
                if (!System.Net.IPAddress.TryParse(e.Substring(0, dash), out a) || !System.Net.IPAddress.TryParse(e.Substring(dash + 1), out b)) return false;
                lo = a.GetAddressBytes(); hi = b.GetAddressBytes();
                return lo.Length == hi.Length && Compare(lo, hi) <= 0;
            }
            int slash = e.IndexOf('/');
            if (slash < 0)
            {
                if (!System.Net.IPAddress.TryParse(e, out a)) return false;
                lo = a.GetAddressBytes(); hi = (byte[])lo.Clone();
                return true;
            }
            if (!System.Net.IPAddress.TryParse(e.Substring(0, slash), out a)) return false;
            byte[] addr = a.GetAddressBytes();
            string m = e.Substring(slash + 1);
            int prefix;
            System.Net.IPAddress mask;
            if (!int.TryParse(m, out prefix))
            {
                if (a.AddressFamily != System.Net.Sockets.AddressFamily.InterNetwork || !System.Net.IPAddress.TryParse(m, out mask)) return false;
                prefix = 0;
                foreach (byte x in mask.GetAddressBytes()) for (int bit = 7; bit >= 0; bit--) if ((x & (1 << bit)) != 0) prefix++;
            }
            if (prefix < 0 || prefix > addr.Length * 8) return false;
            lo = new byte[addr.Length]; hi = new byte[addr.Length];
            for (int i = 0; i < addr.Length; i++)
            {
                int bits = Math.Max(0, Math.Min(8, prefix - i * 8));
                byte keep = (byte)(bits == 0 ? 0 : 0xFF << (8 - bits));
                lo[i] = (byte)(addr[i] & keep);
                hi[i] = (byte)(addr[i] | ~keep);
            }
            return true;
        }

        private static int Compare(byte[] x, byte[] y)
        {
            for (int i = 0; i < x.Length; i++) if (x[i] != y[i]) return x[i] < y[i] ? -1 : 1;
            return 0;
        }

        /// <summary>Ist die Windows-Firewall für ein aktives Netzwerkprofil eingeschaltet?</summary>
        public static bool WindowsFirewallOn()
        {
            try
            {
                Type t = Type.GetTypeFromProgID("HNetCfg.FwPolicy2");
                if (t == null) return false;
                object policy = Activator.CreateInstance(t);
                int current = (int)t.InvokeMember("CurrentProfileTypes", System.Reflection.BindingFlags.GetProperty, null, policy, null);
                foreach (int profile in new[] { 1, 2, 4 })
                {
                    if ((current & profile) == 0) continue;
                    object on = t.InvokeMember("FirewallEnabled", System.Reflection.BindingFlags.GetProperty, null, policy, new object[] { profile });
                    if (on is bool && (bool)on) return true;
                }
            }
            catch { }
            return false;
        }

        /// <summary>
        /// Weitere bei Windows registrierte Firewall-Programme (z. B. ESET), ohne die Windows-Firewall: zuerst über
        /// HNetCfg.FwProducts (globale Vorgabe „Firewall-Anzeige“), zusätzlich über das Windows-Sicherheitscenter.
        /// </summary>
        public static List<string> OtherFirewalls()
        {
            var names = new List<string>();
            try
            {
                Type p = Type.GetTypeFromProgID("HNetCfg.FwProducts");
                if (p != null)
                {
                    dynamic products = Activator.CreateInstance(p);
                    int count = products.Count;
                    for (int i = 0; i < count && i < 32; i++)
                    {
                        string name = products.Item(i).DisplayName;
                        if (!string.IsNullOrEmpty(name) && name.IndexOf("Windows", StringComparison.OrdinalIgnoreCase) < 0 && !names.Contains(name)) names.Add(name);
                    }
                }
            }
            catch { }
            try
            {
                Type t = Type.GetTypeFromProgID("WbemScripting.SWbemLocator");
                if (t == null) return names;
                dynamic locator = Activator.CreateInstance(t);
                dynamic service = locator.ConnectServer(".", "root\\SecurityCenter2");
                foreach (dynamic product in service.ExecQuery("SELECT displayName FROM FirewallProduct"))
                {
                    string name = product.displayName;
                    if (!string.IsNullOrEmpty(name) && name.IndexOf("Windows", StringComparison.OrdinalIgnoreCase) < 0 && !names.Contains(name)) names.Add(name);
                }
            }
            catch { }
            return names;
        }

        /// <summary>
        /// Freigabe (neu) anlegen – mit Administratorrechten (Windows fragt nach). Rückgabe: Fehlertext oder null.
        /// Nur TCP, nur diese EXE, nur Privat und Domäne, edge=no; ohne Internet-Zugriff nur Heimnetz- und VPN-Adressen.
        /// </summary>
        public static string Allow(int port, bool internet)
        {
            string exe = Application.ExecutablePath;
            if (exe.IndexOfAny(new[] { '"', '&', '|', '<', '>', '^', '%' }) >= 0)
                return L.F("Der Programmpfad enthält Sonderzeichen – bitte die Freigabe von Hand anlegen (TCP-Port {0}).", port);
            // Systemprogramme nur über feste Pfade, nie über den Suchpfad
            string system = Environment.GetFolderPath(Environment.SpecialFolder.System);
            string netsh = "\"" + Path.Combine(system, "netsh.exe") + "\"";
            // ohne Internet-Zugriff begrenzt schon die Firewall auf Heimnetz und VPN (der Webserver prüft zusätzlich)
            string remote = internet ? "any" : string.Join(",", LocalRanges);
            string inner = netsh + " advfirewall firewall delete rule name=\"" + RuleName + "\" >nul 2>&1 & " +
                netsh + " advfirewall firewall add rule name=\"" + RuleName + "\" dir=in action=allow protocol=TCP localport=" + port +
                " remoteip=" + remote + " profile=private,domain edge=no program=\"" + exe + "\" enable=yes";
            var psi = new ProcessStartInfo(Path.Combine(system, "cmd.exe"), "/d /s /c \"" + inner + "\"")
            {
                Verb = "runas",
                UseShellExecute = true,
                WindowStyle = ProcessWindowStyle.Hidden
            };
            try
            {
                using (var p = Process.Start(psi))
                {
                    if (p == null) return L.T("Die Freigabe konnte nicht angelegt werden.");
                    p.WaitForExit(30000);
                    if (!p.HasExited || p.ExitCode != 0) return L.T("Die Freigabe konnte nicht angelegt werden (netsh).");
                }
            }
            catch (Win32Exception ex)
            {
                if (ex.NativeErrorCode == 1223) return L.T("Freigabe abgebrochen (keine Administratorrechte erteilt).");
                return L.T("Die Freigabe konnte nicht angelegt werden: ") + ex.Message;
            }
            History.Add("Handy", L.De(internet ? "Firewall-Freigabe für TCP-Port {0} angelegt (auch aus dem Internet)" : "Firewall-Freigabe für TCP-Port {0} angelegt (nur Heimnetz und VPN)", port));
            return null;
        }
    }

    /// <summary>Mit Windows starten: Eintrag "Wake on LAN" unter HKCU\…\Run mit /hintergrund.</summary>
    internal static class Autostart
    {
        private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string ValueName = "Wake on LAN";

        private static string Command { get { return "\"" + Application.ExecutablePath + "\" /hintergrund"; } }

        public static bool Enabled
        {
            get
            {
                try
                {
                    using (var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(RunKey))
                    {
                        string v = key == null ? null : key.GetValue(ValueName) as string;
                        return v != null && v.IndexOf(Application.ExecutablePath, StringComparison.OrdinalIgnoreCase) >= 0;
                    }
                }
                catch { return false; }
            }
        }

        public static void Set(bool on)
        {
            using (var key = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(RunKey))
            {
                if (on) key.SetValue(ValueName, Command);
                else if (key.GetValue(ValueName) != null) key.DeleteValue(ValueName, false);
            }
        }

        /// <summary>Nach dem Verschieben des Programms: vorhandenen Autostart-Eintrag auf den neuen Pfad umstellen.</summary>
        public static bool Repair()
        {
            try
            {
                using (var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(RunKey, true))
                {
                    string v = key == null ? null : key.GetValue(ValueName) as string;
                    if (v == null || v.IndexOf(Application.ExecutablePath, StringComparison.OrdinalIgnoreCase) >= 0) return false;
                    int a = v.IndexOf('"'), b = a >= 0 ? v.IndexOf('"', a + 1) : -1;
                    string old = b > a ? v.Substring(a + 1, b - a - 1) : v;
                    if (File.Exists(old)) return false; // gehört zu einer anderen Kopie des Programms
                    key.SetValue(ValueName, Command);
                    return true;
                }
            }
            catch { return false; }
        }
    }
}
