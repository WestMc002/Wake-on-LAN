// Wake on LAN – Verlauf (wann welches Gerät geweckt wurde, online kam, heruntergefahren wurde)
// Copyright (C) 2026 Günther Schoder · https://www.westmc002.de
// Lizenz: GNU General Public License v3.0 oder später (siehe LICENSE)
// SPDX-License-Identifier: GPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Forms;

namespace WakeOnLan
{
    /// <summary>
    /// Zeitlimit für Regex-Prüfungen fremder Daten (Dateien, Sicherungen, Netz): 250 ms. Eine Zeitüberschreitung
    /// (RegexMatchTimeoutException) gilt als „nicht eindeutig prüfbar“ und führt zur Ablehnung.
    /// Referenz: Monitor Dimmer ab 2.81 (ActionSeal.RxTimeout).
    /// </summary>
    internal static class Rx
    {
        public static readonly TimeSpan Timeout = TimeSpan.FromMilliseconds(250);
    }

    /// <summary>
    /// Dateien mit Größengrenze: einmal öffnen und die Grenze beim Lesen durchsetzen (nicht erst die Länge prüfen und
    /// dann erneut öffnen – dazwischen könnte die Datei wachsen). Referenz: WindowGrid ab 1.72 (SafeIo.ReadText/ReadLines).
    /// </summary>
    internal static class SafeIo
    {
        /// <summary>Höchstens max Bytes lesen; null, wenn die Datei größer ist.</summary>
        public static byte[] ReadBytes(string path, int max)
        {
            using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                byte[] buf = new byte[max + 1];
                int total = 0, n;
                while (total < buf.Length && (n = fs.Read(buf, total, buf.Length - total)) > 0) total += n;
                if (total > max) return null;
                byte[] result = new byte[total];
                Buffer.BlockCopy(buf, 0, result, 0, total);
                return result;
            }
        }

        /// <summary>Text mit Grenze lesen (BOM wird erkannt, sonst die angegebene Codierung); null, wenn zu groß.</summary>
        public static string ReadText(string path, int max, Encoding encoding)
        {
            byte[] raw = ReadBytes(path, max);
            if (raw == null) return null;
            using (var r = new StreamReader(new MemoryStream(raw), encoding, true)) return r.ReadToEnd();
        }

        /// <summary>Wie ReadText, aber als Zeilen (Zeilenenden wie File.ReadAllLines); null, wenn zu groß.</summary>
        public static string[] ReadLines(string path, int max, Encoding encoding)
        {
            string text = ReadText(path, max, encoding);
            if (text == null) return null;
            var lines = new List<string>(text.Split('\n'));
            for (int i = 0; i < lines.Count; i++) if (lines[i].EndsWith("\r")) lines[i] = lines[i].Substring(0, lines[i].Length - 1);
            if (lines.Count > 0 && lines[lines.Count - 1].Length == 0) lines.RemoveAt(lines.Count - 1);
            return lines.ToArray();
        }
    }

    /// <summary>Verlauf in %LOCALAPPDATA%\Wake on LAN\Verlauf.log (eine Zeile je Ereignis, höchstens 2000 Zeilen).</summary>
    internal static class History
    {
        private const int MaxLines = 2000;
        private const int MaxBytes = 4 * 1024 * 1024; // Lesegrenze; normal bleibt der Verlauf unter 400 KB

        /// <summary>Viel zu großen Verlauf als Verlauf.alt.log beiseitelegen (nur unter Sync).</summary>
        private static void SetAside()
        {
            try
            {
                string alt = Path.Combine(Path.GetDirectoryName(FilePath), "Verlauf.alt.log");
                if (File.Exists(alt)) File.Delete(alt);
                File.Move(FilePath, alt);
            }
            catch { }
        }
        private static readonly object Sync = new object();

        /// <summary>Beim Erstellen der Screenshots nichts schreiben.</summary>
        public static bool Disabled;

        public static string FilePath { get { return Path.Combine(DeviceStore.DataFolder, "Verlauf.log"); } }

        private static string Mask(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            var sb = new StringBuilder(s.Length);
            foreach (char c in s) sb.Append(char.IsControl(c) || c == '\u2028' || c == '\u2029' ? ' ' : c);
            return sb.ToString();
        }

        public static void Add(string device, string text)
        {
            if (Disabled) return;
            // Werte (z. B. Gerätenamen aus einer importierten Liste) maskieren: keine Zeilenumbrüche, Tabs oder Steuerzeichen
            string line = DateTime.Now.ToString("dd.MM.yyyy HH:mm:ss") + "\t" + Mask(device) + "\t" + Mask(text);
            lock (Sync)
            {
                try
                {
                    Directory.CreateDirectory(DeviceStore.DataFolder);
                    File.AppendAllText(FilePath, line + "\r\n", Encoding.UTF8);
                    // gelegentlich kürzen (begrenzt gelesen; ist die Datei viel zu groß, wird sie beiseitegelegt statt eingelesen)
                    if (new FileInfo(FilePath).Length > 400 * 1024)
                    {
                        var lines = SafeIo.ReadLines(FilePath, MaxBytes, Encoding.UTF8);
                        if (lines == null) SetAside();
                        else if (lines.Length > MaxLines) File.WriteAllLines(FilePath, lines.Skip(lines.Length - MaxLines), Encoding.UTF8);
                    }
                }
                catch { }
            }
        }

        /// <summary>Einträge, neueste zuerst: Zeit, Gerät, Text.</summary>
        public static List<string[]> Read()
        {
            var result = new List<string[]>();
            lock (Sync)
            {
                try
                {
                    if (!File.Exists(FilePath)) return result;
                    var all = SafeIo.ReadLines(FilePath, MaxBytes, Encoding.UTF8);
                    if (all == null) { SetAside(); return result; }
                    foreach (string line in all.Reverse())
                    {
                        var parts = line.Split('\t');
                        if (parts.Length >= 3) result.Add(new[] { parts[0], parts[1], string.Join(" ", parts.Skip(2)) });
                    }
                }
                catch { }
            }
            return result;
        }

        public static void Clear()
        {
            lock (Sync)
            {
                try { File.Delete(FilePath); } catch { }
            }
        }
    }

    /// <summary>
    /// Verlauf bei der Anzeige übersetzen (Regel 02.12.2026, empfohlener Weg): Verlauf.log bleibt deutsch, damit alte und neue
    /// Einträge einheitlich sind und nach einem Sprachwechsel ebenfalls übersetzt erscheinen. Feste Wörter über eine Tabelle,
    /// Meldungen ohne Platzhalter über den Katalog, Meldungen mit Platzhaltern über Muster, die beim ersten Gebrauch aus den
    /// deutschen Texten des Katalogs (Ui.cs) entstehen; je Zeile nur Muster mit demselben Anfangswort, Regex mit Zeitlimit.
    /// Freie Texte (Fehlermeldungen von Windows, ipmitool, Pfade, technische Update-Details) bleiben im Original.
    /// </summary>
    internal static class HistoryText
    {
        private sealed class Pattern
        {
            public Regex Rx;
            public string En;
            public int[] Order;
            public int Literal;
        }

        private static readonly object Sync = new object();
        private static UiLanguage _builtFor = UiLanguage.Auto;
        private static Dictionary<string, string> _exact;
        private static Dictionary<string, List<Pattern>> _byWord;
        private static List<Pattern> _open;

        /// <summary>Herkunft (zweite Spalte): feste Wörter.</summary>
        private static readonly Dictionary<string, TextId> Sources = new Dictionary<string, TextId>
        {
            { "Handy", TextId.SourcePhone }, { "Zeitplan", TextId.SourceSchedule }, { "Geräteliste", TextId.SourceDeviceList }
        };

        /// <summary>Herkunft an eine Verlaufszeile hängen (deutsch gespeichert): "Handy" über den Katalog, sonst in Klammern.</summary>
        public static string Via(string text, string via)
        {
            if (via == null) return text;
            if (via == "Handy") return Ui.German(TextId.HistViaPhone, text);
            return text + " (" + via + ")";
        }

        public static string Source(string device)
        {
            TextId id;
            if (Ui.IsGerman || device == null || !Sources.TryGetValue(device, out id)) return device;
            return Ui.Get(id);
        }

        public static string Text(string text)
        {
            if (Ui.IsGerman || string.IsNullOrEmpty(text)) return text;
            try
            {
                lock (Sync)
                {
                    if (_exact == null || _builtFor != Ui.Language) Build();
                    return Translate(text, 0);
                }
            }
            catch { return text; } // nur Anzeige: im Zweifel das Original
        }

        private static string FirstWord(string s)
        {
            int i = s.IndexOf(' ');
            string w = i < 0 ? s : s.Substring(0, i);
            return w.IndexOf('{') >= 0 ? null : w;
        }

        private static void Build()
        {
            _exact = new Dictionary<string, string>(StringComparer.Ordinal);
            _byWord = new Dictionary<string, List<Pattern>>(StringComparer.Ordinal);
            _open = new List<Pattern>();
            var placeholder = new Regex(@"\{(\d)\}", RegexOptions.CultureInvariant, Rx.Timeout);
            foreach (var pair in Ui.Pairs())
            {
                string de = pair.Key, en = pair.Value;
                if (string.IsNullOrEmpty(de) || de == en || de.IndexOf('\n') >= 0) continue;
                if (de.IndexOf('{') < 0)
                {
                    string key = de.Trim();
                    if (key.Length > 0 && !_exact.ContainsKey(key)) _exact[key] = en.Trim();
                    continue;
                }
                var sb = new StringBuilder("^");
                var order = new List<int>();
                int last = 0, literal = 0;
                foreach (Match m in placeholder.Matches(de))
                {
                    string lit = de.Substring(last, m.Index - last);
                    sb.Append(Regex.Escape(lit)).Append("(.+?)");
                    literal += lit.Trim().Length;
                    order.Add(m.Groups[1].Value[0] - '0');
                    last = m.Index + m.Length;
                }
                string tail = de.Substring(last);
                sb.Append(Regex.Escape(tail)).Append('$');
                literal += tail.Trim().Length;
                if (literal < 3) continue; // z. B. "{0} ({1})": zu allgemein, würde fremde Texte zerlegen
                var p = new Pattern { Rx = new Regex(sb.ToString(), RegexOptions.CultureInvariant, Rx.Timeout), En = en, Order = order.ToArray(), Literal = literal };
                string first = FirstWord(de);
                if (first == null) _open.Add(p);
                else
                {
                    List<Pattern> list;
                    if (!_byWord.TryGetValue(first, out list)) _byWord[first] = list = new List<Pattern>();
                    list.Add(p);
                }
            }
            // längere feste Teile zuerst: das genauere Muster gewinnt
            foreach (var list in _byWord.Values) list.Sort((a, b) => b.Literal.CompareTo(a.Literal));
            _open.Sort((a, b) => b.Literal.CompareTo(a.Literal));
            _builtFor = Ui.Language;
        }

        private static string Translate(string s, int depth)
        {
            if (depth > 4 || s.Length == 0) return s;
            string t = s.Trim();
            string hit;
            if (_exact.TryGetValue(t, out hit)) return hit;
            // zusammengesetzte Meldungen ("2 Weckpakete gesendet · Port 445 angestoßen"): Teile einzeln
            if (t.IndexOf(" · ", StringComparison.Ordinal) >= 0)
                return string.Join(" · ", t.Split(new[] { " · " }, StringSplitOptions.None).Select(x => One(x, depth)));
            return One(t, depth);
        }

        private static string One(string s, int depth)
        {
            string t = s.Trim(), hit;
            if (t.Length == 0) return s;
            if (_exact.TryGetValue(t, out hit)) return hit;
            string days = Schedules.TranslateDays(t);
            if (days != null) return days;
            List<Pattern> list;
            string first = FirstWord(t);
            var candidates = first != null && _byWord.TryGetValue(first, out list) ? list.Concat(_open) : _open;
            foreach (var p in candidates)
            {
                Match m;
                try { m = p.Rx.Match(t); }
                catch (RegexMatchTimeoutException) { continue; } // nicht eindeutig prüfbar: dieses Muster überspringen
                if (!m.Success) continue;
                var args = new object[10];
                for (int i = 0; i < p.Order.Length; i++)
                    if (args[p.Order[i]] == null) args[p.Order[i]] = Translate(m.Groups[i + 1].Value, depth + 1);
                for (int i = 0; i < args.Length; i++) if (args[i] == null) args[i] = "";
                return string.Format(CultureInfo.InvariantCulture, p.En, args);
            }
            return s;
        }
    }

    /// <summary>Fenster "Verlauf": Liste der Ereignisse, neueste oben.</summary>
    internal sealed class HistoryForm : Form
    {
        private readonly float k;
        private readonly ScrollList _list;
        private readonly Panel _card, _head, _clip;
        private readonly SlimScrollBar _scroll;

        public HistoryForm()
        {
            Theme.Refresh();
            Text = Ui.AppName + " – " + Ui.Get(TextId.History);
            Icon = Ui.WindowIcon();
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            MinimizeBox = false;
            BackColor = Ui.Back;
            Font = new Font("Segoe UI", 9.5f);
            using (var g = CreateGraphics()) k = g.DpiX / 96f;

            var bar = new Panel { Dock = DockStyle.Bottom, Height = S(72), BackColor = Ui.Back, Padding = new Padding(S(24), S(16), S(24), S(16)) };
            var close = new ModernButton(Ui.Get(TextId.Close), '\0', true, k) { Dock = DockStyle.Right, Margin = Padding.Empty, DialogResult = DialogResult.Cancel };
            var clear = new ModernButton(Ui.Get(TextId.ClearHistory), MenuHelper.Delete, false, k) { Dock = DockStyle.Left, Margin = Padding.Empty };
            clear.Click += (s, e) =>
            {
                if (MessageBox.Show(this, Ui.Get(TextId.ConfirmClearHistory), Ui.AppName, MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
                History.Clear();
                Fill();
            };
            bar.Controls.Add(clear);
            bar.Controls.Add(close);
            CancelButton = close;

            var host = new Panel { Dock = DockStyle.Fill, BackColor = Ui.Back, Padding = new Padding(S(24), S(20), S(24), 0) };
            _list = new ScrollList
            {
                View = View.Details,
                FullRowSelect = true,
                // Kopf und Rahmen zeichnet die umgebende Karte selbst: so gibt es Luft zwischen Kopf und erster Zeile
                // und unter der letzten Zeile (der Kopf der ListView lässt sich nicht verlässlich höher machen)
                HeaderStyle = ColumnHeaderStyle.None,
                BorderStyle = BorderStyle.None,
                BackColor = Ui.Card,
                ForeColor = Ui.Text,
                // selbst gezeichnet: Windows setzt den Text nur ca. 6 px vom Rand, hier mit Innenabstand wie in den Karten
                OwnerDraw = true
            };
            // Zeilenhöhe über die Höhe der Bildliste (Windows nimmt sonst nur die Schrifthöhe)
            _list.SmallImageList = new ImageList { ImageSize = new Size(1, S(22)) };
            _list.Columns.Add(Ui.Get(TextId.HistoryTime), S(162));
            _list.Columns.Add(Ui.Get(TextId.HistoryDevice), S(170));
            _list.Columns.Add(Ui.Get(TextId.HistoryEvent), S(520));
            _list.DrawItem += (s, e) =>
            {
                using (var b = new SolidBrush(e.Item.Selected ? Ui.NavSelected : Ui.Card))
                    e.Graphics.FillRectangle(b, e.Bounds);
            };
            _list.DrawSubItem += DrawCell;
            // bekannte Eigenheit selbst gezeichneter Listen: beim Überfahren zeichnet Windows die erste Spalte sonst
            // gelegentlich selbst neu (ohne Innenabstand); doppelt gepuffert und Zeile unter der Maus neu zeichnen
            typeof(Control).GetProperty("DoubleBuffered", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
                .SetValue(_list, true, null);
            ListViewItem hot = null;
            _list.MouseMove += (s, e) =>
            {
                var it = _list.GetItemAt(e.X, e.Y);
                if (it == hot) return;
                if (hot != null && hot.ListView == _list) _list.Invalidate(hot.Bounds);
                hot = it;
                if (hot != null) _list.Invalidate(hot.Bounds);
            };
            // letzte Spalte füllt die restliche Breite (kein leerer Rest rechts, kein Abschneiden)
            _list.ClientSizeChanged += (s, e) => { FitLastColumn(); if (_head != null) _head.Invalidate(); };
            _list.HandleCreated += (s, e) => FitLastColumn();
            _list.ColumnWidthChanged += (s, e) => _head.Invalidate();

            // Karte mit Rahmen: oben der eigene Kopf (Spaltentitel, Linie, darunter Luft), dann die Liste, unten Luft.
            // Ab 1.121 mit abgerundeten Ecken wie alle Karten (CardPanel: 8 × Skalierung): die Karte malt Fensterfarbe
            // und darauf die runde Fläche mit Rahmen; der Kopf ist durchsichtig, damit die oberen Ecken frei bleiben.
            // Die Liste beginnt unter dem Kopf und endet Gap über dem unteren Rand, berührt die Ecken also nicht.
            _card = new Panel { Dock = DockStyle.Top, BackColor = Ui.Back, Padding = new Padding(1, 1, 1, 1 + Gap) };
            typeof(Control).GetProperty("DoubleBuffered", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
                .SetValue(_card, true, null);
            _card.Paint += (s, e) =>
            {
                var g = e.Graphics;
                g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                var r = new RectangleF(0.5f, 0.5f, _card.Width - 1.5f, _card.Height - 1.5f);
                using (var path = Ui.Rounded(r, 8 * k))
                {
                    using (var b = new SolidBrush(Ui.Card)) g.FillPath(b, path);
                    using (var p = new Pen(Ui.Border)) g.DrawPath(p, path);
                }
            };
            _head = new Panel { Dock = DockStyle.Top, Height = HeadHeight + Gap - Optical, BackColor = Color.Transparent };
            _head.Paint += DrawHead;
            // Rahmen und Linie hängen von der Breite ab: bei jeder Größenänderung ganz neu zeichnen
            _card.Resize += (s, e) => _card.Invalidate();
            _head.Resize += (s, e) => _head.Invalidate();
            // Bildlaufleiste (ab 1.124): Die Leiste von Windows reichte nur über die Zeilen und stand mit grauer Bahn und
            // Abstand oben und unten in der Karte. Jetzt schmal wie in Windows 11, ohne Bahn, selbst gezeichnet; die Liste
            // ist um die Breite der Windows-Leiste breiter als ihr Ausschnitt, deren Leiste liegt also außerhalb.
            _clip = new Panel { Dock = DockStyle.Fill, BackColor = Ui.Card };
            _clip.Controls.Add(_list);
            _clip.Resize += (s, e) => PlaceList();
            _scroll = new SlimScrollBar(_list, k) { Dock = DockStyle.Right, Width = S(14) };
            _list.Scrolled += (s, e) => _scroll.Sync();
            _card.Controls.Add(_clip);
            _card.Controls.Add(_scroll);
            _card.Controls.Add(_head);
            host.Controls.Add(_card);
            // Höhe so, dass nur ganze Zeilen sichtbar sind (keine angeschnittene Zeile am unteren Rand)
            host.Resize += (s, e) => FitHeight(host);
            // nicht in HandleCreated selbst: dort hat Windows die Zeilen noch nicht angelegt (GetItemRect wirft)
            _list.HandleCreated += (s, e) => _list.BeginInvoke((Action)(() => { if (!_list.IsDisposed) FitHeight(host); }));

            Controls.Add(host);
            Controls.Add(bar);
            ClientSize = new Size(S(900), S(560));
            MinimumSize = new Size(S(600), S(360));
            Fill();
            Theme.Apply(this);
            if (Theme.Dark) _list.HandleCreated += (s, e) => DarkList();
        }

        private int S(float v) { return (int)Math.Round(v * k); }

        /// <summary>Innenabstand links in jeder Spalte (Kopf und Zeilen gleich).</summary>
        private int Pad { get { return S(12); } }

        private const TextFormatFlags CellFlags = TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine
            | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding;

        /// <summary>Luft zwischen Kopf und erster Zeile sowie unter der letzten Zeile.</summary>
        private int Gap { get { return S(6); } }

        /// <summary>
        /// Ausgleich oben (ab 1.126): Die Zeilen sind senkrecht mittig gesetzt, bei Segoe UI liegt über den Großbuchstaben
        /// aber mehr Raum (Oberlänge minus Versalhöhe, 776/2048 em) als unter der Grundlinie (Unterlänge, 514/2048 em).
        /// Ohne Ausgleich wirkt die Luft unter der Kopflinie um gut 1/8 em größer als unter der letzten Zeile
        /// (bei 175 % 22 gegenüber 20 px gemessen). Abgerundet, damit oben nie weniger Luft ist als unten.
        /// </summary>
        private int Optical
        {
            get { return Math.Max(0, (int)(Font.SizeInPoints * k * 96f / 72f * (776 - 514) / 2048f)); }
        }

        /// <summary>Höhe der Kopfzeile (Schrifthöhe plus Innenabstand, wie der Kopf von Windows).</summary>
        private int HeadHeight
        {
            get { return TextRenderer.MeasureText("Ag", Font, Size.Empty, TextFormatFlags.NoPadding).Height + S(10); }
        }

        /// <summary>Spaltentitel wie bisher im Kopf der Liste, darunter die Linie und Luft bis zur ersten Zeile.</summary>
        private void DrawHead(object sender, PaintEventArgs e)
        {
            var g = e.Graphics;
            int h = HeadHeight, x = 0;
            using (var p = new Pen(Ui.Border))
            {
                g.DrawLine(p, 0, h - 1, _head.Width, h - 1);
                for (int i = 0; i < _list.Columns.Count; i++)
                {
                    var col = _list.Columns[i];
                    // feine Trennlinie zwischen den Spalten (nicht nach der letzten)
                    if (i < _list.Columns.Count - 1)
                        g.DrawLine(p, x + col.Width - 1, S(6), x + col.Width - 1, h - S(6));
                    var r = new Rectangle(x + Pad, 0, Math.Max(0, col.Width - Pad - S(6)), h);
                    TextRenderer.DrawText(g, col.Text, _list.Font, r, Ui.Muted, CellFlags);
                    x += col.Width;
                }
            }
        }

        private void DrawCell(object sender, DrawListViewSubItemEventArgs e)
        {
            // Bounds der ersten Spalte umfassen bei Windows die ganze Zeile: Breite aus der Spalte nehmen
            var col = _list.Columns[e.ColumnIndex];
            var r = new Rectangle(e.Bounds.X + Pad, e.Bounds.Y, Math.Max(0, col.Width - Pad - S(6)), e.Bounds.Height);
            TextRenderer.DrawText(e.Graphics, e.SubItem.Text, _list.Font, r, Ui.Text, CellFlags);
        }

        private void FitLastColumn()
        {
            if (_clip == null || _list.Columns.Count == 0 || !_list.IsHandleCreated) return;
            int used = 0;
            for (int i = 0; i < _list.Columns.Count - 1; i++) used += _list.Columns[i].Width;
            int w = _clip.ClientSize.Width - used; // sichtbare Breite (die Windows-Leiste liegt außerhalb)
            var last = _list.Columns[_list.Columns.Count - 1];
            if (w > S(200) && last.Width != w) last.Width = w;
        }

        private void Fill()
        {
            _list.BeginUpdate();
            _list.Items.Clear();
            // gespeichert ist deutsch; angezeigt wird in der eingestellten Sprache
            foreach (var e in History.Read()) _list.Items.Add(new ListViewItem(new[] { e[0], HistoryText.Source(e[1]), HistoryText.Text(e[2]) }));
            if (_list.Items.Count == 0) _list.Items.Add(new ListViewItem(new[] { "", "", Ui.Get(TextId.NoEntriesYet) }));
            _list.EndUpdate();
            if (_scroll != null) _scroll.Sync();
        }

        /// <summary>Liste im Ausschnitt: so hoch wie er, um die Breite der Windows-Leiste breiter (die liegt dann außerhalb).</summary>
        private void PlaceList()
        {
            var size = new Size(_clip.ClientSize.Width + SystemInformation.VerticalScrollBarWidth, _clip.ClientSize.Height);
            _list.Location = Point.Empty;
            if (_list.Size != size) _list.Size = size;
            FitLastColumn();
            if (_scroll != null) _scroll.Sync();
        }

        /// <summary>ListView, die nach dem Bildlauf und jedem Neuzeichnen Bescheid gibt (für die eigene Leiste).</summary>
        private sealed class ScrollList : ListView
        {
            public event EventHandler Scrolled;

            protected override void WndProc(ref Message m)
            {
                base.WndProc(ref m);
                // WM_VSCROLL, WM_MOUSEWHEEL, WM_PAINT, WM_SIZE
                if (m.Msg == 0x115 || m.Msg == 0x20A || m.Msg == 0x0F || m.Msg == 0x05)
                {
                    var h = Scrolled;
                    if (h != null) h(this, EventArgs.Empty);
                }
            }
        }

        /// <summary>
        /// Schmale Bildlaufleiste wie in Windows 11: nur der abgerundete Schieber, ohne Bahn und Pfeile; beim Überfahren
        /// breiter. Liest Stand und Seitengröße der ListView (GetScrollInfo, Einheit Zeilen) und scrollt per LVM_SCROLL.
        /// Ziehen, Klick neben den Schieber (seitenweise) und Mausrad.
        /// </summary>
        private sealed class SlimScrollBar : Control
        {
            private readonly ListView _list;
            private readonly float k;
            private int _min, _max, _page, _pos;
            private bool _hover, _drag;
            private int _dragY, _dragPos;

            public SlimScrollBar(ListView list, float scale)
            {
                _list = list;
                k = scale;
                BackColor = Ui.Card;
                SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            }

            private int S(float v) { return (int)Math.Round(v * k); }

            private bool Active { get { return _page > 0 && _max - _min + 1 > _page; } }

            /// <summary>Stand der ListView übernehmen; nur bei Änderung neu zeichnen.</summary>
            public void Sync()
            {
                int min = 0, max = 0, page = 0, pos = 0;
                if (_list.IsHandleCreated)
                {
                    var si = new SCROLLINFO { cbSize = (uint)Marshal.SizeOf(typeof(SCROLLINFO)), fMask = 0x17 }; // SIF_ALL
                    if (GetScrollInfo(_list.Handle, 1, ref si)) { min = si.nMin; max = si.nMax; page = (int)si.nPage; pos = si.nPos; }
                }
                if (min == _min && max == _max && page == _page && pos == _pos) return;
                _min = min; _max = max; _page = page; _pos = pos;
                Invalidate();
            }

            private Rectangle Track { get { return new Rectangle(0, S(2), Width, Math.Max(0, Height - S(4))); } }

            private Rectangle Thumb
            {
                get
                {
                    var t = Track;
                    int total = _max - _min + 1;
                    int h = Math.Max(S(24), (int)((long)t.Height * _page / Math.Max(1, total)));
                    h = Math.Min(h, t.Height);
                    int range = Math.Max(1, total - _page);
                    int y = t.Y + (int)((long)(t.Height - h) * (_pos - _min) / range);
                    int w = _hover || _drag ? S(6) : S(3);
                    return new Rectangle(Width - S(4) - w, y, w, h);
                }
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                base.OnPaint(e);
                if (!Active) return;
                var g = e.Graphics;
                g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                var r = Thumb;
                using (var path = Ui.Rounded(new RectangleF(r.X, r.Y, r.Width, r.Height), r.Width / 2f))
                using (var b = new SolidBrush(_hover || _drag ? Ui.Muted : Color.FromArgb(160, Ui.Muted)))
                    g.FillPath(b, path);
            }

            private void ScrollTo(int target)
            {
                if (!Active || !_list.IsHandleCreated || _list.Items.Count == 0) return;
                target = Math.Max(_min, Math.Min(target, _max - _page + 1));
                if (target == _pos) return;
                int row;
                try { row = _list.GetItemRect(0).Height; }
                catch (ArgumentException) { return; }
                SendMessage(_list.Handle, 0x1014, IntPtr.Zero, (IntPtr)((target - _pos) * row)); // LVM_SCROLL (Pixel)
                Sync();
            }

            protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); _hover = true; Invalidate(); }
            protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); _hover = false; Invalidate(); }

            protected override void OnMouseDown(MouseEventArgs e)
            {
                base.OnMouseDown(e);
                if (e.Button != MouseButtons.Left || !Active) return;
                var t = Thumb;
                if (e.Y >= t.Top && e.Y < t.Bottom) { _drag = true; _dragY = e.Y; _dragPos = _pos; Capture = true; Invalidate(); }
                else ScrollTo(_pos + (e.Y < t.Top ? -_page : _page));
            }

            protected override void OnMouseMove(MouseEventArgs e)
            {
                base.OnMouseMove(e);
                if (!_drag) return;
                int free = Track.Height - Thumb.Height;
                if (free <= 0) return;
                int total = _max - _min + 1;
                ScrollTo(_dragPos + (int)Math.Round((double)(e.Y - _dragY) * (total - _page) / free));
            }

            protected override void OnMouseUp(MouseEventArgs e)
            {
                base.OnMouseUp(e);
                if (!_drag) return;
                _drag = false;
                Capture = false;
                _hover = ClientRectangle.Contains(e.Location);
                Invalidate();
            }

            protected override void OnMouseWheel(MouseEventArgs e)
            {
                base.OnMouseWheel(e);
                int lines = SystemInformation.MouseWheelScrollLines;
                if (lines <= 0) lines = 3;
                ScrollTo(_pos - Math.Sign(e.Delta) * lines);
            }

            [StructLayout(LayoutKind.Sequential)]
            private struct SCROLLINFO
            {
                public uint cbSize, fMask;
                public int nMin, nMax;
                public uint nPage;
                public int nPos, nTrackPos;
            }

            [DllImport("user32.dll")]
            private static extern bool GetScrollInfo(IntPtr hwnd, int bar, ref SCROLLINFO info);

            [DllImport("user32.dll")]
            private static extern IntPtr SendMessage(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam);
        }

        /// <summary>Karte so hoch, dass Kopf, Luft und eine ganze Zahl von Zeilen hineinpassen (Rest bleibt als Abstand unten).</summary>
        private void FitHeight(Panel host)
        {
            int avail = host.ClientSize.Height - host.Padding.Vertical;
            if (avail <= 0) return;
            if (!_list.IsHandleCreated || _list.Items.Count == 0) { _card.Height = avail; return; }
            int row;
            try { row = _list.GetItemRect(0).Height; }
            catch (ArgumentException) { _card.Height = avail; return; } // Zeilen noch nicht angelegt
            if (row <= 0) { _card.Height = avail; return; }
            int fixedPart = _card.Padding.Vertical + _head.Height;
            int rows = Math.Max(1, (avail - fixedPart) / row);
            int want = fixedPart + rows * row;
            if (_card.Height != want) _card.Height = want;
        }



        [System.Runtime.InteropServices.DllImport("uxtheme.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
        private static extern int SetWindowTheme(IntPtr hwnd, string appName, string idList);

        private void DarkList()
        {
            SetWindowTheme(_list.Handle, "DarkMode_Explorer", null);
        }
    }
}
