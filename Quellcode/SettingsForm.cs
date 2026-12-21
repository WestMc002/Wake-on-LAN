// Wake on LAN – Seite "Einstellungen" im Hauptfenster (Allgemein, Start und Hintergrund, Geräteliste, Fenster, Updates,
// Sichern und Wiederherstellen)
// Copyright (C) 2026 Günther Schoder · https://www.westmc002.de
// Lizenz: GNU General Public License v3.0 oder später (siehe LICENSE)
// SPDX-License-Identifier: GPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;

using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace WakeOnLan
{
    /// <summary>Werte der Seite "Einstellungen", die erst mit "Speichern" übernommen werden.</summary>
    internal sealed class SettingsValues
    {
        public string Language; // „Auto“ oder Code einer Sprache
        public bool Notify, RememberPosition, UpdateCheck, UpdateAutoInstall, KeepInTray;
        /// <summary>Zeilenhöhe der Geräteliste (40 kompakt, 44 normal, 48 groß).</summary>
        public int RowSize = 44;
        /// <summary>Mit Windows starten; nur übernehmen, wenn AutostartChanged (das Tray-Menü kann es inzwischen geändert haben).</summary>
        public bool Autostart, AutostartChanged;
    }

    /// <summary>
    /// Einstellungen als Seite im Hauptfenster (wie Sync Pilot): Karten mit Schaltern, unten rechts "Abbrechen" und
    /// "Speichern" (globale Vorgabe Einstellungsseiten). Knöpfe sind Aktionen und wirken sofort, weil sie keine
    /// Einstellung ändern. Karten in der festen Reihenfolge der Richtlinie (Allgemein, Start und Hintergrund,
    /// Fachkarten, Fenster, Updates, Sichern und Wiederherstellen); jede Zeile: Titel, grau die Erklärung, rechts
    /// Schalter oder Knopf.
    /// </summary>
    internal sealed class SettingsForm : FixedForm, IViewLayout, IHasChanges
    {
        private readonly float k;
        private string _baseline;
        private string State() { return ChangeTracker.Snapshot(this); }
        public bool HasChanges { get { return _baseline != null && State() != _baseline; } }
        public void ResetChanges() { _baseline = State(); }

        /// <summary>Übernimmt die Werte (Datei speichern usw.); liefert eine Fehlermeldung oder null.</summary>
        public Func<SettingsValues, string> Saved;
        // Aktionen (sofort, ohne Speichern)
        public Action ExportList, ImportList, ImportScripts, ShortcutAll, OpenFolder, ResetSize;
        public Func<bool> ShortcutAllEnabled;

        private CardPanel _cGeneral, _cStart, _cList, _cWindow, _cUpdates, _cBackup;
        private CardPanel[] _cards;
        // Sprachauswahl (ab 1.142, Regel „Texte und weitere Sprachen“): „Automatisch (…)“ und je Sprache ein Feld mit ihrem
        // eigenen Namen in der festen Reihenfolge aus L.Languages; Tag = gespeicherter Wert („Auto“ bzw. Code)
        private readonly List<ModernPill> _langPills = new List<ModernPill>();
        private Label _lLanguage, _langHint;
        private ModernCheck _notify, _keepInTray, _autostart, _position, _check, _auto;
        private bool _autostartWas;
        private ModernButton _rowSize;
        private int _rowSizeValue;
        private ModernButton _resetSize, _export, _import, _scripts, _shortcut, _folder, _save, _cancel;
        private InfoBar _error;
        private readonly List<RowRef> _rows = new List<RowRef>();
        private bool _arranging;

        private sealed class RowRef
        {
            public CardPanel Card;
            public Label Title, Desc;
            public Control Right; // Schalter oder Knopf
        }

        public SettingsForm(DeviceStore store)
        {
            Theme.Refresh();
            Text = L.T("Einstellungen");
            Icon = Ui.WindowIcon();
            ShowInTaskbar = false;
            BackColor = Ui.Back;
            Font = new Font("Segoe UI", 9.5f);
            using (var g = CreateGraphics()) k = g.DpiX / 96f;

            // ---------- Allgemein ----------
            _cGeneral = NewCard(L.T("Allgemein"));
            _lLanguage = new Label { Text = L.T("Sprache"), ForeColor = Ui.Text, BackColor = Ui.Card, AutoSize = true, UseMnemonic = false };
            _cGeneral.Controls.Add(_lLanguage);
            _langPills.Add(new ModernPill(L.F("Automatisch ({0})", L.AutoLanguage.NativeName), k) { Tag = L.AutoSetting });
            foreach (var lang in L.Languages) _langPills.Add(new ModernPill(lang.NativeName, k) { Tag = lang.Code });
            foreach (var p in _langPills)
            {
                var pill = p;
                pill.Click += (s, e) => SetLanguage(pill);
                _cGeneral.Controls.Add(pill);
            }
            SetLanguage(_langPills.FirstOrDefault(p => (string)p.Tag == L.ParseSetting(store.Language)) ?? _langPills[0]);
            _langHint = new Label { Text = L.T("Automatisch richtet sich nach der Anzeigesprache von Windows, gibt es sie nicht, gilt Englisch. Eine neue Sprache gilt nach einem Neustart von Wake on LAN (wird angeboten)."), ForeColor = Ui.Muted, BackColor = Ui.Card, AutoSize = false, UseMnemonic = false, Font = new Font("Segoe UI", 8.75f) };
            _cGeneral.Controls.Add(_langHint);
            _notify = Row(_cGeneral, L.T("Benachrichtigungen"), L.T("Windows-Benachrichtigung, sobald ein geweckter PC online ist oder nicht erreicht wird."), store.Notify);

            // ---------- Start und Hintergrund ----------
            _cStart = NewCard(L.T("Start und Hintergrund"));
            _keepInTray = Row(_cStart, L.T("Beim Schließen im Infobereich weiterlaufen"), L.T("Das X schließt nur das Fenster – das Programm bleibt mit Symbol im Infobereich (Tray-Menü, Steuerung per Handy)."), store.KeepInTray);
            _autostart = Row(_cStart, L.T("Mit Windows starten"), L.T("Bei der Anmeldung gleich im Infobereich starten."), Demo.Active || WakeOnLan.Autostart.Enabled);
            _autostartWas = _autostart.Checked;

            // ---------- Geräteliste (Fachkarte) ----------
            _cList = NewCard(L.T("Geräteliste"));
            // Zeilenhöhe wie im KeePass Fluent Theme (Kompakt 40, Normal 44, Groß 48), gilt beim Speichern
            _rowSizeValue = DeviceStore.ValidRowSize(store.RowSize);
            _rowSize = new ModernButton(RowSizeText(_rowSizeValue), '\0', false, k) { Kind = ButtonKind.Row, DropDown = true, Font = new Font("Segoe UI", 9.5f), FixedWidth = S(150) };
            _rowSize.Click += (s, e) => ShowRowSizeMenu();
            DropRow(_cList, L.T("Zeilenhöhe"), L.T("Höhe der Geräte und Gruppen in der Liste."), _rowSize);
            _shortcut = ActionRow(_cList, L.T("Verknüpfung „Alle wecken“"), L.T("Legt auf dem Desktop eine Verknüpfung an, die alle Geräte weckt."), L.T("Erstellen"), MenuHelper.Link, () => ShortcutAll);
            _scripts = ActionRow(_cList, L.T("Aus alten Skripten übernehmen"), L.T("Liest Geräte aus alten Wake-on-LAN-Batch-Skripten ein (eins oder mehrere auswählen); vorhandene Namen werden übersprungen."), L.T("Übernehmen …"), MenuHelper.Folder, () => ImportScripts);

            // ---------- Fenster ----------
            _cWindow = NewCard(L.T("Fenster"));
            _position = Row(_cWindow, L.T("Fensterposition merken"), L.T("Aus: Das Fenster öffnet mittig auf dem Bildschirm, auf dem es zuletzt war. Ein: Es öffnet genau dort, wo es zuletzt war."), store.WindowRememberPosition);
            _resetSize = ActionRow(_cWindow, L.T("Standardgröße"), L.T("Setzt das Fenster auf die Standardgröße zurück, mittig auf dem aktuellen Bildschirm."), L.T("Wiederherstellen"), MenuHelper.Restore, () => ResetSize);

            // ---------- Updates ----------
            _cUpdates = NewCard(L.T("Updates"));
            _check = Row(_cUpdates, L.T("Automatisch prüfen"), L.T("Kurz nach jedem Start still auf GitHub nach einer neuen Version suchen."), store.UpdateCheck);
            _auto = Row(_cUpdates, L.T("Automatisch aktualisieren"), L.T("Eine neue Version ohne Rückfrage installieren, sobald Wake on LAN nicht beschäftigt ist. Wake on LAN startet danach von selbst neu (im Infobereich, wenn das Fenster vorher zu war)."), store.UpdateAutoInstall);
            _check.CheckedChanged += (s, e) => { _auto.Enabled = _check.Checked; if (!_check.Checked) _auto.Checked = false; };
            _auto.Enabled = _check.Checked;

            // ---------- Sichern und Wiederherstellen ----------
            _cBackup = NewCard(L.T("Sichern und Wiederherstellen"));
            _export = ActionRow(_cBackup, L.T("Geräteliste exportieren"), L.T("Speichert die Geräteliste in einer Datei – als Sicherung oder für einen anderen PC. Kennwörter werden nicht mitgespeichert."), L.T("Exportieren …"), MenuHelper.Export, () => ExportList);
            _import = ActionRow(_cBackup, L.T("Geräteliste importieren"), L.T("Übernimmt Geräte aus einer exportierten Datei; vorher zeigt eine Vorschau, was sich ändert."), L.T("Importieren …"), MenuHelper.Download, () => ImportList);
            _folder = ActionRow(_cBackup, L.T("Ordner der Geräteliste"), L.T("Öffnet den Ordner, in dem Wake on LAN die Geräteliste speichert."), L.T("Öffnen"), MenuHelper.Folder, () => OpenFolder);

            // feste Reihenfolge (globale Vorgabe "Einstellungen: Anordnung")
            _cards = new[] { _cGeneral, _cStart, _cList, _cWindow, _cUpdates, _cBackup };
            foreach (var c in _cards) Controls.Add(c);

            // ---------- Knöpfe ----------
            _cancel = new ModernButton(L.T("Abbrechen"), '\0', false, k) { DialogResult = DialogResult.Cancel, Margin = Padding.Empty };
            _save = new ModernButton(L.T("Speichern"), MenuHelper.Save, true, k) { Margin = Padding.Empty };
            ModernButton.SameWidth(_cancel, _save);
            _save.Click += (s, e) => Save();
            _error = new InfoBar(k) { ForeColor = Ui.Red, BackColor = Ui.Back };
            Controls.Add(_error);
            Controls.Add(_save);
            Controls.Add(_cancel);
            AcceptButton = _save;
            CancelButton = _cancel;
            Shown += (s, e) => { if (ShortcutAllEnabled != null) _shortcut.Enabled = ShortcutAllEnabled(); };
            Arrange(S(1100));
            Theme.Apply(this);
        }

        private int S(float v) { return (int)Math.Round(v * k); }

        private CardPanel NewCard(string title)
        {
            return new CardPanel(k) { Title = title, TitleSize = 11.5f, TitleTop = 16 };
        }

        /// <summary>Einstellungszeile wie auf der Seite "Steuerung per Handy": Titel, darunter grau die Beschreibung, rechts der Schalter.</summary>
        private ModernCheck Row(CardPanel card, string title, string desc, bool value)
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
            _rows.Add(new RowRef { Card = card, Title = t, Desc = d, Right = sw });
            return sw;
        }

        /// <summary>Aktionszeile: Titel, grau die Erklärung, rechts ein Knopf (wirkt sofort).</summary>
        private ModernButton ActionRow(CardPanel card, string title, string desc, string button, char glyph, Func<Action> action)
        {
            var b = new ModernButton(button, glyph, false, k) { Kind = ButtonKind.Row };
            b.AccessibleName = title;
            b.Click += (s, e) => Run(action());
            var t = new Label { Text = title, ForeColor = Ui.Text, BackColor = Ui.Card, AutoSize = true, UseMnemonic = false };
            var d = new Label { Text = desc, ForeColor = Ui.Muted, BackColor = Ui.Card, AutoSize = false, UseMnemonic = false, Font = new Font("Segoe UI", 8.75f) };
            b.EnabledChanged += (s, e) => { t.ForeColor = b.Enabled ? Ui.Text : Ui.Disabled; };
            card.Controls.Add(t);
            card.Controls.Add(d);
            card.Controls.Add(b);
            _rows.Add(new RowRef { Card = card, Title = t, Desc = d, Right = b });
            return b;
        }

        private static void Run(Action a) { if (a != null) a(); }

        /// <summary>Auswahlzeile: Titel, grau die Erklärung, rechts ein Auswahlfeld (gilt beim Speichern).</summary>
        private void DropRow(CardPanel card, string title, string desc, ModernButton drop)
        {
            drop.AccessibleName = title;
            var t = new Label { Text = title, ForeColor = Ui.Text, BackColor = Ui.Card, AutoSize = true, UseMnemonic = false };
            var d = new Label { Text = desc, ForeColor = Ui.Muted, BackColor = Ui.Card, AutoSize = false, UseMnemonic = false, Font = new Font("Segoe UI", 8.75f) };
            card.Controls.Add(t);
            card.Controls.Add(d);
            card.Controls.Add(drop);
            _rows.Add(new RowRef { Card = card, Title = t, Desc = d, Right = drop });
        }

        private static string RowSizeText(int units)
        {
            return L.T(units == 40 ? "Kompakt" : units == 48 ? "Groß" : "Normal");
        }

        private void ShowRowSizeMenu()
        {
            var b = new ModernMenuBuilder(this);
            var menu = b.CreateMenu();
            foreach (int u in new[] { 40, 44, 48 })
            {
                int units = u;
                var item = b.Item(RowSizeText(units), '\0', () => { _rowSizeValue = units; _rowSize.Text = RowSizeText(units); });
                item.Radio = true;
                item.Checked = units == _rowSizeValue;
                menu.Items.Add(item);
            }
            menu.Closed += (s, e) => BeginInvoke(new Action(menu.Dispose));
            MenuHelper.ShowOnScreen(menu, _rowSize, new Point(0, _rowSize.Height));
        }

        private void SetLanguage(ModernPill pill)
        {
            foreach (var p in _langPills) p.Checked = p == pill;
        }

        private string SelectedLanguage
        {
            get { var p = _langPills.FirstOrDefault(x => x.Checked); return p != null ? (string)p.Tag : L.AutoSetting; }
        }

        private void Save()
        {
            if (Saved == null) return;
            _error.Text = "";
            string problem = Saved(new SettingsValues
            {
                Language = SelectedLanguage,
                Notify = _notify.Checked,
                KeepInTray = _keepInTray.Checked,
                Autostart = _autostart.Checked,
                AutostartChanged = _autostart.Checked != _autostartWas,
                RememberPosition = _position.Checked,
                UpdateCheck = _check.Checked,
                UpdateAutoInstall = _check.Checked && _auto.Checked,
                RowSize = _rowSizeValue
            });
            if (IsDisposed) return;
            if (problem != null) { _error.ForeColor = Ui.Red; _error.Text = problem; return; }
            _autostartWas = _autostart.Checked;
            ResetChanges(); // gespeicherter Stand ist der neue Ausgangspunkt
            _error.ForeColor = Ui.Green;
            _error.Text = L.T("Gespeichert.");
            string shown = _error.Text;
            // Erfolgsmeldung nach 5 s ausblenden (Regel „Info- und Statuszeilen“, ab 1.142; vorher 6 s)
            var t = new System.Windows.Forms.Timer { Interval = 5000 };
            t.Tick += (s, e) => { t.Dispose(); if (!IsDisposed && _error.Text == shown) _error.Text = ""; };
            t.Start();
        }

        // ================================================================== Anordnung

        private int TextHeight(Label l, int width)
        {
            if (string.IsNullOrEmpty(l.Text)) return 0;
            return TextRenderer.MeasureText(l.Text, l.Font, new Size(Math.Max(10, width), 0),
                TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl | TextFormatFlags.NoPrefix).Height + S(2);
        }

        private int LayoutRows(CardPanel card, int W, int y)
        {
            foreach (var r in _rows)
            {
                if (r.Card != card) continue;
                int dw = Math.Max(S(10), W - S(20) - r.Right.Width - S(32));
                int dh = Math.Max(S(20), TextHeight(r.Desc, dw));
                int h = Math.Max(S(64), S(31) + dh + S(10));
                r.Right.SetBounds(W - S(20) - r.Right.Width, y + (h - r.Right.Height) / 2, r.Right.Width, r.Right.Height);
                r.Title.Location = new Point(S(20), y + S(10));
                r.Desc.SetBounds(S(20), y + S(31), dw, dh);
                y += h;
            }
            return y;
        }

        private int LayoutGeneral(int W)
        {
            int p = S(20), g = S(8), y = S(52);
            _lLanguage.Location = new Point(p, y + S(2));
            y += S(26);
            int x = p;
                        foreach (var pill in _langPills)

            {
                if (x > p && x + pill.Width > W - p) { x = p; y += pill.Height + g; }
                pill.Location = new Point(x, y);
                x += pill.Width + g;
            }
            y += _langPills[0].Height + S(6);
            int hh = TextHeight(_langHint, W - 2 * p);
            _langHint.SetBounds(p, y, W - 2 * p, Math.Max(1, hh));
            y += hh + S(8);
            return LayoutRows(_cGeneral, W, y) + S(8);
        }

        /// <summary>Höhe einer Karte bei Breite W (ordnet ihren Inhalt dabei an).</summary>
        private int LayoutCard(CardPanel c, int W)
        {
            if (c == _cGeneral) return LayoutGeneral(W);
            return LayoutRows(c, W, S(52)) + S(8);
        }

        public void Arrange(int width)
        {
            if (_cards == null || _arranging) return;
            _arranging = true;
            try
            {
                int scrollY = AutoScroll ? -AutoScrollPosition.Y : 0;
                bool embedded = !TopLevel;
                if (embedded && IsHandleCreated) SendMessage(Handle, WM_SETREDRAW, IntPtr.Zero, IntPtr.Zero);
                SuspendLayout();
                int pad = S(24), gap = S(16);
                // ohne Höchstbreite: die Karten wachsen mit der Fensterbreite (Regel vom 21.12.2026, vorher höchstens 1200)
                int W = Math.Max(S(420), width - 2 * pad);
                bool two = W >= S(900);
                int y = pad, bottom;
                if (two)
                {
                    // zwei Spalten: jede Karte der Reihe nach in die gerade kürzere Spalte (Lesereihenfolge bleibt erhalten)
                    int cw = (W - gap) / 2, cw2 = W - gap - cw, rx = pad + cw + gap;
                    int ly = y, ry = y;
                    foreach (var c in _cards)
                    {
                        bool left = ly <= ry;
                        int w = left ? cw : cw2;
                        int h = LayoutCard(c, w);
                        if (left) { c.SetBounds(pad, ly, w, h); ly += h + gap; }
                        else { c.SetBounds(rx, ry, w, h); ry += h + gap; }
                    }
                    bottom = Math.Max(ly, ry) - gap;
                }
                else
                {
                    int ly = y;
                    foreach (var c in _cards)
                    {
                        int h = LayoutCard(c, W);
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
                if (TopLevel)
                {
                    AutoScroll = false;
                    ClientSize = new Size(W + 2 * pad, by + _save.Height + pad);
                }
                if (embedded && scrollY != 0)
                    foreach (Control c in Controls) c.Top -= scrollY;
                ResumeLayout(true);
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

        [DllImport("user32.dll")]
        private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);
    }
}
