// Wake on LAN – Verlauf (wann welches Gerät geweckt wurde, online kam, heruntergefahren wurde)
// Copyright (C) 2026 Günther Schoder · https://www.westmc002.de
// Lizenz: GNU General Public License v3.0 oder später (siehe LICENSE)
// SPDX-License-Identifier: GPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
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
        private readonly ListView _list;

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
            _list = new ListView
            {
                Dock = DockStyle.Fill,
                View = View.Details,
                FullRowSelect = true,
                HeaderStyle = ColumnHeaderStyle.Nonclickable,
                BorderStyle = BorderStyle.FixedSingle,
                BackColor = Ui.Card,
                ForeColor = Ui.Text
            };
            _list.Columns.Add(Ui.Get(TextId.HistoryTime), S(150));
            _list.Columns.Add(Ui.Get(TextId.HistoryDevice), S(170));
            _list.Columns.Add(Ui.Get(TextId.HistoryEvent), S(520));
            host.Controls.Add(_list);

            Controls.Add(host);
            Controls.Add(bar);
            ClientSize = new Size(S(900), S(560));
            MinimumSize = new Size(S(600), S(360));
            Fill();
            Theme.Apply(this);
            if (Theme.Dark) _list.HandleCreated += (s, e) => DarkList();
        }

        private int S(float v) { return (int)Math.Round(v * k); }

        private void Fill()
        {
            _list.BeginUpdate();
            _list.Items.Clear();
            // gespeichert ist deutsch; angezeigt wird in der eingestellten Sprache
            foreach (var e in History.Read()) _list.Items.Add(new ListViewItem(new[] { e[0], HistoryText.Source(e[1]), HistoryText.Text(e[2]) }));
            if (_list.Items.Count == 0) _list.Items.Add(new ListViewItem(new[] { "", "", Ui.Get(TextId.NoEntriesYet) }));
            _list.EndUpdate();
        }

        [System.Runtime.InteropServices.DllImport("uxtheme.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
        private static extern int SetWindowTheme(IntPtr hwnd, string appName, string idList);

        private void DarkList()
        {
            SetWindowTheme(_list.Handle, "DarkMode_Explorer", null);
        }
    }
}
