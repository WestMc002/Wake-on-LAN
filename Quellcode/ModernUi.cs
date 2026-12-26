// Wake on LAN – Bausteine der Oberfläche im Windows-11-Stil (Kopf, Karten, Knöpfe, Eingabefelder, Footer, Info-Fenster)
// Copyright (C) 2026 Günther Schoder · https://www.westmc002.de
// Lizenz: GNU General Public License v3.0 oder später (siehe LICENSE)
// SPDX-License-Identifier: GPL-3.0-or-later

using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace WakeOnLan
{
    /// <summary>Gemeinsame Farben und Hilfen für das moderne Fensterdesign (Vorlage: Monitor Dimmer).</summary>
    internal static partial class Ui
    {
        public const string AppName = "Wake on LAN";

        public static Color Back { get { return Theme.Map(Color.FromArgb(243, 243, 243)); } }
        public static Color Card { get { return Theme.Map(Color.White); } }
        public static Color CardHover { get { return Theme.Map(Color.FromArgb(249, 249, 249)); } }
        public static Color Border { get { return Theme.Map(Color.FromArgb(229, 229, 229)); } }
        public static Color Text { get { return Theme.Map(Color.FromArgb(27, 27, 27)); } }
        public static Color Muted { get { return Theme.Map(Color.FromArgb(97, 97, 97)); } }
        public static Color Green { get { return Theme.Map(Color.FromArgb(15, 123, 15)); } }
        public static Color Red { get { return Theme.Map(Color.FromArgb(196, 43, 28)); } }
        public static Color Yellow { get { return Theme.Map(Color.FromArgb(157, 93, 0)); } }
        // Akzentfarbe: Windows-Akzentfarbe (Einstellungen > Personalisierung > Farben) oder festes Blau
        public static Color Primary { get { var p = Accent.Palette; return p != null ? (Theme.Dark ? p[1] : p[4]) : Color.FromArgb(37, 99, 235); } }
        public static Color PrimaryHover { get { var p = Accent.Palette; return p != null ? (Theme.Dark ? p[2] : p[5]) : Color.FromArgb(29, 78, 216); } }
        public static Color PrimaryDown { get { var p = Accent.Palette; return p != null ? (Theme.Dark ? p[3] : p[6]) : Color.FromArgb(30, 64, 175); } }
        /// <summary>Schrift auf dem Akzent-Knopf: weiß, bei hellen Akzentfarben dunkel.</summary>
        public static Color PrimaryText { get { return Accent.Luminance(Primary) > 0.5 ? Color.FromArgb(20, 20, 20) : Color.White; } }
        /// <summary>Akzentfarbe für Schrift und Symbole (Versionsnummer, Link).</summary>
        public static Color AccentText
        {
            get
            {
                var p = Accent.Palette;
                if (p == null) return Theme.Map(Color.FromArgb(29, 78, 216));
                return Theme.Dark ? p[1] : p[5];
            }
        }
        public static Color Hover { get { return Theme.Map(Color.FromArgb(246, 246, 246)); } }
        public static Color Down { get { return Theme.Map(Color.FromArgb(236, 236, 236)); } }
        public static Color NavSelected { get { return Theme.Map(Color.FromArgb(234, 234, 234)); } }
        public static Color Disabled { get { return Theme.Map(Color.FromArgb(157, 157, 157)); } }
        public static Color InfoBack
        {
            get
            {
                var p = Accent.Palette;
                return p != null ? Accent.Mix(p[3], Back, Theme.Dark ? 0.20 : 0.10) : Theme.Dark ? Color.FromArgb(34, 46, 68) : Color.FromArgb(231, 240, 252);
            }
        }
        public static Color InfoBorder
        {
            get
            {
                var p = Accent.Palette;
                return p != null ? Accent.Mix(p[3], Back, Theme.Dark ? 0.42 : 0.30) : Theme.Dark ? Color.FromArgb(58, 78, 118) : Color.FromArgb(190, 210, 240);
            }
        }

        /// <summary>Volle Versionsnummer (Haupt.Neben.Jahr.MonatTag) für Vergleiche, Dateiversion und Fehlerprotokoll.</summary>
        public static string Version
        {
            get { return AppInfo.Version; }
        }

        /// <summary>Angezeigte Version: nur Haupt.Neben (z. B. 1.114); das Datum bleibt intern (Dateiversion, Tooltip im Info-Fenster).</summary>
        public static string DisplayVersion
        {
            get { return ShortVersion(AppInfo.Version); }
        }

        /// <summary>"1.114.2026.1204" → "1.114"; kurze Nummern bleiben unverändert.</summary>
        public static string ShortVersion(string version)
        {
            var parts = (version ?? "").Split('.');
            return parts.Length > 2 ? parts[0] + "." + parts[1] : version ?? "";
        }

        /// <summary>Programm-Icon in der gewünschten Größe (in die EXE eingebettet, sonst Icon der EXE).</summary>
        public static Image AppIcon(int size)
        {
            try
            {
                using (var rs = typeof(Ui).Assembly.GetManifestResourceStream("WakeOnLan.ico"))
                    if (rs != null)
                        using (var ico = new Icon(rs, size, size)) return ico.ToBitmap();
                using (var ico = Icon.ExtractAssociatedIcon(Application.ExecutablePath))
                    return new Bitmap(ico.ToBitmap(), size, size);
            }
            catch
            {
                return null;
            }
        }

        /// <summary>Programm-Icon für die Titelleiste.</summary>
        public static Icon WindowIcon()
        {
            try { return Icon.ExtractAssociatedIcon(Application.ExecutablePath); }
            catch { return null; }
        }

        public static GraphicsPath Rounded(RectangleF r, float radius)
        {
            var p = new GraphicsPath();
            float d = Math.Max(0.5f, Math.Min(radius * 2, Math.Min(r.Width, r.Height)));
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        /// <summary>
        /// Datei, Ordner oder Adresse öffnen. Läuft Wake on LAN als Administrator, öffnet das die Windows-Oberfläche mit ihren
        /// Rechten (UpdateCheck.OpenByShell). Lassen sich deren Konto oder Rechte nicht klären, wird nichts geöffnet, sondern
        /// der Grund gemeldet (ab 1.152, Vorlage RDP Pilot 1.88; 1.150 und 1.151 explorer.exe ohne diese Prüfung).
        /// </summary>
        public static void Open(string path)
        {
            if (!UpdateCheck.IsElevated)
            {
                try { Process.Start(new ProcessStartInfo(path) { UseShellExecute = true }); }
                catch { }
                return;
            }
            string problem = UpdateCheck.OpenByShell(path);
            if (problem == null) return;
            MessageBox.Show(null, L.F("Wake on LAN läuft mit Administratorrechten und hat Folgendes nicht geöffnet:\n{0}\n\nGrund: {1}\n\nBitte selbst öffnen oder Wake on LAN normal starten.", path, problem),
                AppName, MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }

        /// <summary>Fenster mittig auf den Bildschirm mit dem Mauszeiger setzen.</summary>
        public static void CenterOnScreen(Form f)
        {
            var wa = Screen.FromPoint(Cursor.Position).WorkingArea;
            f.Location = new Point(wa.X + Math.Max(0, (wa.Width - f.Width) / 2), wa.Y + Math.Max(0, (wa.Height - f.Height) / 2));
        }
    }

    /// <summary>
    /// Fenster mit normalem Windows-Rahmen und fester Größe (globale Vorgabe "Fensterrahmen"):
    /// Sizable-Rahmen, damit das Icon überall gleich sitzt, Größenänderung am Rand abgeschaltet.
    /// </summary>
    /// <summary>Fenster, das sich als Ansicht im Hauptfenster an die verfügbare Breite anpasst.</summary>
    internal interface IViewLayout
    {
        void Arrange(int width);
    }

    /// <summary>
    /// Ansicht, die den Inhaltsbereich ganz füllt und sich selbst anordnet, ohne eigenes Scrollen (ab 1.141, Regel
    /// „Veränderbare Fenster“: Listen nutzen den zusätzlichen Platz), z. B. die Netzwerksuche.
    /// </summary>
    internal interface IFillView
    {
    }

    /// <summary>
    /// Einstellungsseite mit „Speichern“/„Abbrechen“: merkt sich den Stand beim Öffnen bzw. nach dem Speichern,
    /// damit das Hauptfenster vor dem Verlassen nachfragen kann (globale Vorgabe „Rückfrage bei ungespeicherten Änderungen“).
    /// </summary>
    internal interface IHasChanges
    {
        bool HasChanges { get; }
        void ResetChanges();
    }

    /// <summary>Stand aller Eingaben einer Seite als Text (Felder, Schalter, Auswahl-Pillen, Auswahlknöpfe).</summary>
    internal static class ChangeTracker
    {
        public static string Snapshot(Control root, params object[] extra)
        {
            var sb = new System.Text.StringBuilder();
            Add(sb, root);
            foreach (var x in extra) sb.Append('\u0001').Append(x == null ? "" : x.ToString());
            return sb.ToString();
        }

        private static void Add(System.Text.StringBuilder sb, Control c)
        {
            foreach (Control child in c.Controls)
            {
                var box = child as ModernTextBox;
                var check = child as ModernCheck;
                var pill = child as ModernPill;
                var toggle = child as ToggleSwitch;
                var button = child as ModernButton;
                if (box != null) { sb.Append("T:").Append(box.Text).Append('\u0001'); continue; }
                if (check != null) sb.Append(check.Checked ? "1" : "0");
                else if (pill != null) sb.Append(pill.Checked ? "1" : "0");
                else if (toggle != null) sb.Append(toggle.Checked ? "1" : "0");
                else if (button != null && button.DropDown) sb.Append("D:").Append(button.Text).Append('\u0001');
                Add(sb, child);
            }
        }
    }

    internal enum InfoKind { Info, Success, Warning, Error }

    /// <summary>
    /// Info- und Statuszeile (ab 1.142, Regel „Info- und Statuszeilen“, Referenz RDP Pilot 1.79): eine Zeile mit runden
    /// Ecken (4 × Skalierung), Fläche 8 % und Rand 28 % der Statusfarbe auf der Fensterfarbe, links das Symbol (Erfolg Haken
    /// grün, Hinweis Info in Akzentfarbe, Warnung orange, Fehler rot), Text in Segoe UI Variable Text 10,5 pt, senkrecht mittig.
    /// Ohne Text bleibt die Fläche leer. Passt der Text nicht, wird er gekürzt; ClippedChanged meldet das für den Tooltip.
    /// Padding rückt die Zeile innerhalb des Steuerelements ein.
    /// </summary>
    internal sealed class InfoBar : Control
    {
        private readonly float k;
        private InfoKind _kind = InfoKind.Info;
        private static Font _font;
        private string _reported;

        public InfoBar(float scale)
        {
            k = scale;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = Ui.Back;
        }

        public InfoKind Kind { get { return _kind; } }
        private ToolTip _tip;

        /// <summary>
        /// Für bisherige Fehler- und Ergebniszeilen der Seiten: die Farbe legt die Art fest (grün = Erfolg, rot = Fehler,
        /// orange = Warnung, sonst Hinweis), damit die Aufrufe wie bei einem Label bleiben können.
        /// </summary>
        public override Color ForeColor
        {
            get { return base.ForeColor; }
            set
            {
                base.ForeColor = value;
                _kind = value == Ui.Green ? InfoKind.Success : value == Ui.Red ? InfoKind.Error : value == Ui.Yellow ? InfoKind.Warning : InfoKind.Info;
                Invalidate();
            }
        }
        public bool Clipped { get; private set; }
        public event EventHandler ClippedChanged;

        public void SetMessage(string text, InfoKind kind)
        {
            _kind = kind;
            Text = text ?? "";
            Invalidate();
        }

        protected override void OnTextChanged(EventArgs e) { base.OnTextChanged(e); Invalidate(); }

        public static Color KindColor(InfoKind kind)
        {
            switch (kind)
            {
                case InfoKind.Success: return Ui.Green;
                case InfoKind.Warning: return Ui.Yellow;
                case InfoKind.Error: return Ui.Red;
                default: return Ui.AccentText;
            }
        }

        private static string Glyph(InfoKind kind)
        {
            switch (kind)
            {
                case InfoKind.Success: return "\uE930"; // Completed
                case InfoKind.Warning: return "\uE7BA"; // Warning
                case InfoKind.Error: return "\uEA39";   // ErrorBadge
                default: return "\uE946";               // Info
            }
        }

        private static Font UiFont
        {
            get
            {
                if (_font != null) return _font;
                try
                {
                    var f = new Font("Segoe UI Variable Text", 10.5f);
                    _font = f.Name == "Segoe UI Variable Text" ? f : new Font("Segoe UI", 10.5f);
                }
                catch { _font = new Font("Segoe UI", 10.5f); }
                return _font;
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(Parent != null ? Parent.BackColor : Ui.Back);
            bool clipped = false;
            if (!string.IsNullOrEmpty(Text))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                Color color = KindColor(_kind), back = Parent != null ? Parent.BackColor : Ui.Back;
                var r = new RectangleF(Padding.Left + 0.5f, Padding.Top + 0.5f, Width - Padding.Horizontal - 1f, Height - Padding.Vertical - 1f);
                using (var path = Ui.Rounded(r, 4 * k))
                using (var brush = new SolidBrush(Accent.Mix(color, back, 0.08)))
                using (var pen = new Pen(Accent.Mix(color, back, 0.28))) { g.FillPath(brush, path); g.DrawPath(pen, path); }
                int x = Padding.Left + (int)(12 * k);
                string iconFont = MenuHelper.IconFont();
                if (iconFont != null)
                {
                    using (var f = new Font(iconFont, 11f))
                        TextRenderer.DrawText(g, Glyph(_kind), f, new Rectangle(x, Padding.Top, (int)(20 * k), Height - Padding.Vertical), color,
                            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
                    x += (int)(30 * k);
                }
                var area = new Rectangle(x, Padding.Top, Math.Max(10, Width - Padding.Right - (int)(12 * k) - x), Height - Padding.Vertical);
                var flags = TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis;
                clipped = TextRenderer.MeasureText(g, Text, UiFont, new Size(int.MaxValue, area.Height), flags & ~TextFormatFlags.EndEllipsis).Width > area.Width;
                TextRenderer.DrawText(g, Text, UiFont, area, Ui.Text, flags);
            }
            string state = (clipped ? "1" : "0") + Text;
            if (state != _reported)
            {
                _reported = state;
                Clipped = clipped;
                // gekürzter Text: ganz im Tooltip
                BeginInvoke(new Action(() =>
                {
                    if (IsDisposed) return;
                    if (_tip == null && Clipped) _tip = new ToolTip();
                    if (_tip != null) _tip.SetToolTip(this, Clipped ? Text : null);
                    if (ClippedChanged != null) ClippedChanged(this, EventArgs.Empty);
                }));
            }
        }
    }

    internal class FixedForm : Form
    {
        private const int WM_NCHITTEST = 0x0084, HTCLIENT = 1, HTLEFT = 10, HTBOTTOMRIGHT = 17;

        public FixedForm()
        {
            FormBorderStyle = FormBorderStyle.Sizable;
            SizeGripStyle = SizeGripStyle.Hide;
            MaximizeBox = false;
            MinimizeBox = false;
        }

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            if (!TopLevel) return; // als Ansicht im Hauptfenster eingebettet: Größe bestimmt das Hauptfenster
            MinimumSize = Size;
            MaximumSize = Size;
        }

        protected override void WndProc(ref Message m)
        {
            base.WndProc(ref m);
            if (m.Msg == WM_NCHITTEST)
            {
                int hit = m.Result.ToInt32();
                if (hit >= HTLEFT && hit <= HTBOTTOMRIGHT) m.Result = (IntPtr)HTCLIENT;
            }
        }
    }

    /// <summary>Kopfbereich: Programm-Icon, Titel, Versions-Plakette, Unterzeile; rechts optional ein Knopf.</summary>
    internal sealed class HeaderPanel : Panel
    {
        private readonly float k;
        private readonly Image _icon;
        public string Title;
        public string Subtitle;
        private RectangleF _pill;
        private bool _pillHover;

        public HeaderPanel(string title, string subtitle, float scale)
        {
            Title = title;
            Subtitle = subtitle;
            k = scale;
            _icon = Ui.AppIcon(64);
            Dock = DockStyle.Top;
            Height = (int)(108 * k);
            BackColor = Ui.Back;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        }

        /// <summary>Knopf rechts oben (z. B. "Gerät hinzufügen"). right: Abstand zum rechten Rand in Pixeln (0 = 28 × Skalierung).</summary>
        public void SetRight(Control c, int right = 0)
        {
            c.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            Controls.Add(c);
            Layout += (s, e) => c.Location = new Point(Width - c.Width - (right > 0 ? right : (int)(28 * k)), (int)(32 * k));
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(Ui.Back);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            // Einheitlicher Kopf (globale Vorgabe): Icon links, daneben Name und Untertitel als Block mittig zum Icon,
            // Versions-Plakette rechts neben dem Namen, senkrecht mittig zum Namen, Text mittig in der Plakette
            int x = (int)(28 * k), iconTop = (int)(28 * k), icon = (int)(52 * k);
            if (_icon != null)
            {
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.DrawImage(_icon, x, iconTop, icon, icon);
            }
            int tx = x + icon + (int)(18 * k);
            var flags = TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix;
            using (var fTitle = new Font("Segoe UI Semibold", 17f))
            using (var fSub = new Font("Segoe UI", 10f))
            using (var fPill = new Font("Segoe UI", 10.5f * k, GraphicsUnit.Pixel))
            {
                var ts = TextRenderer.MeasureText(g, Title, fTitle, Size.Empty, flags);
                var ss = string.IsNullOrEmpty(Subtitle) ? Size.Empty : TextRenderer.MeasureText(g, Subtitle, fSub, Size.Empty, flags);
                int gap = ss.Height > 0 ? (int)(4 * k) : 0;
                int top = iconTop + (icon - ts.Height - gap - ss.Height) / 2;
                TextRenderer.DrawText(g, Title, fTitle, new Point(tx, top), Ui.Text, flags);
                if (ss.Height > 0) TextRenderer.DrawText(g, Subtitle, fSub, new Point(tx + (int)(1 * k), top + ts.Height + gap), Ui.Muted, flags);

                // Versions-Plakette nach globaler Vorgabe: 12 neben dem Namen (sichtbarer Abstand zum letzten Buchstaben), Höhe 21,
                // Schrift 10,5 px, Innenabstand je 8, senkrecht mittig zum Namen; Klick öffnet das Info-Fenster
                string v = L.F("Version {0}", Ui.DisplayVersion);
                var vs = TextRenderer.MeasureText(g, v, fPill, Size.Empty, flags);
                int ph = (int)Math.Round(21 * k), pw = vs.Width + (int)Math.Round(16 * k);
                var r = new Rectangle(tx + ts.Width + (int)Math.Round(12 * k), top + (ts.Height - ph) / 2, pw, ph);
                _pill = r;
                Color fill = Accent.Mix(Ui.Primary, Ui.Back, 0.14), border = Accent.Mix(Ui.Primary, Ui.Back, 0.38);
                using (var p = Ui.Rounded(new RectangleF(r.X + 0.5f, r.Y + 0.5f, r.Width - 1, r.Height - 1), (r.Height - 1) / 2f))
                {
                    using (var b = new SolidBrush(_pillHover ? border : fill)) g.FillPath(b, p);
                    using (var pen = new Pen(border)) g.DrawPath(pen, p);
                }
                TextRenderer.DrawText(g, v, fPill, r, Ui.AccentText, flags | TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            bool h = _pill.Contains(e.Location);
            if (h != _pillHover) { _pillHover = h; Cursor = h ? Cursors.Hand : Cursors.Default; Invalidate(); }
            base.OnMouseMove(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            if (_pillHover) { _pillHover = false; Cursor = Cursors.Default; Invalidate(); }
            base.OnMouseLeave(e);
        }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left && _pill.Contains(e.Location)) AboutDialog.ShowFor(FindForm());
            base.OnMouseClick(e);
        }
    }

    /// <summary>Weiße Karte mit abgerundeten Ecken, feinem Rahmen und optionaler Überschrift.</summary>
    internal sealed class CardPanel : Panel
    {
        private readonly float k;
        public string Title;
        /// <summary>Schriftgröße und Abstand oben der Überschrift (Standard 10,5 pt bei 14; wie Sync Pilot 11,5 pt bei 16).</summary>
        public float TitleSize = 10.5f;
        public int TitleTop = 14;

        public CardPanel(float scale)
        {
            k = scale;
            BackColor = Ui.Card;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            Padding = new Padding((int)(20 * k), (int)(16 * k), (int)(20 * k), (int)(16 * k));
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(Parent != null ? Parent.BackColor : Ui.Back);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            using (var p = Ui.Rounded(r, 8 * k))
            {
                using (var b = new SolidBrush(Ui.Card)) g.FillPath(b, p);
                using (var pen = new Pen(Ui.Border)) g.DrawPath(pen, p);
            }
            if (!string.IsNullOrEmpty(Title))
                using (var f = new Font("Segoe UI Semibold", TitleSize))
                    TextRenderer.DrawText(g, Title, f, new Point((int)(20 * k), (int)(TitleTop * k)), Ui.Text, TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
        }
    }

    /// <summary>Runder Knopf mit Symbol. Primary = Akzentfarbe ausgefüllt, sonst weiß mit Rahmen.</summary>
    /// <summary>Knopfarten nach „Design › Einstellungsseiten › Knopfgröße und Aussehen“ (21.12.2026).</summary>
    internal enum ButtonKind
    {
        /// <summary>Knopfpaar unter Karten und in Dialogen („Abbrechen“/„Speichern“): 36 hoch, mindestens 120, Rand 16,
        /// Segoe UI Variable Text 10,5 pt halbfett. Auch Knopfleisten unter bzw. neben einer Liste.</summary>
        Footer,
        /// <summary>Knopf in einer Kartenzeile, in der Hinweisleiste und im Info-Fenster: 32 hoch, mindestens 96, Rand 12, 10 pt.</summary>
        Row
    }

    /// <summary>
    /// Knopf im Windows-11-Stil (ab 1.143 nach „Knopfgröße und Aussehen“, Referenz Monitor Dimmer 2.108): Ecken 4,
    /// Primärknopf in der Akzentfarbe mit weißem Text, Sekundärknopf in Kartenfarbe mit dünnem Rand. Symbol immer
    /// 16 × 16 auf der Knopfmitte, 8 Abstand zum Text, Symbol und Text zusammen mittig. Ohne Text: quadratischer
    /// Symbolknopf so hoch wie der Knopf (Listenzeilen 32, neben einem Feld so hoch wie das Feld), Löschen mit rotem Symbol.
    /// </summary>
    internal sealed class ModernButton : Button
    {
        private readonly float k;
        private bool _hover, _down;
        public bool Primary;
        public char Glyph;
        private ButtonKind _kind = ButtonKind.Footer;
        private int _heightUnits;
        private static Font s_footerFont, s_rowFont;
        /// <summary>Als Auswahlfeld zeichnen: Text links, Pfeil nach unten rechts (wie eine Auswahlliste in Windows 11).</summary>
        public bool DropDown;

        public ModernButton(string text, char glyph, bool primary, float scale)
        {
            k = scale;
            Text = text;
            Glyph = glyph;
            Primary = primary;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            FlatStyle = FlatStyle.Flat;
            FlatAppearance.BorderSize = 0;
            ApplyFont();
            Cursor = Cursors.Hand;
            Margin = new Padding(0, 0, (int)(10 * k), 0);
            AutoSize = false;
            UpdateSize();
        }

        private static ModernToolTip s_tip;
        /// <summary>Tooltip (z. B. „Durchsuchen …“ bei Symbolknöpfen ohne Text).</summary>
        public string Tip { set { (s_tip ?? (s_tip = new ModernToolTip())).SetToolTip(this, value); } }

        /// <summary>Knopfart (Größe, Schrift und Ränder); Standard Footer.</summary>
        public ButtonKind Kind { get { return _kind; } set { _kind = value; ApplyFont(); UpdateSize(); } }

        /// <summary>Höhe in Einheiten (0 = nach der Knopfart: 36 bzw. 32), z. B. so hoch wie ein Feld daneben.</summary>
        public int HeightUnits { get { return _heightUnits > 0 ? _heightUnits : _kind == ButtonKind.Row ? 32 : 36; } set { _heightUnits = value; UpdateSize(); } }

        /// <summary>Feste Breite in Pixeln (0 = nach dem Text). Für Auswahlfelder und Knöpfe mit wechselndem Text.</summary>
        public int FixedWidth { get; set; }
        /// <summary>Symbol und Text links statt mittig (bei FixedWidth: Symbole mehrerer Knöpfe stehen untereinander).</summary>
        public bool AlignLeft { get; set; }

        private static Font Make(string family, string fallback, float size)
        {
            var f = new Font(family, size);
            if (f.Name == family) return f;
            f.Dispose();
            return new Font(fallback, size);
        }

        /// <summary>Segoe UI Variable Text halbfett, 10,5 pt (Footer) bzw. 10 pt (Kartenzeile); ohne die Schrift Segoe UI.</summary>
        private void ApplyFont()
        {
            if (_kind == ButtonKind.Row) Font = s_rowFont ?? (s_rowFont = Make("Segoe UI Variable Text Semibold", "Segoe UI Semibold", 10f));
            else Font = s_footerFont ?? (s_footerFont = Make("Segoe UI Variable Text Semibold", "Segoe UI Semibold", 10.5f));
        }

        private int U(float units) { return (int)Math.Round(units * k); }
        private bool IconOnly { get { return string.IsNullOrEmpty(Text); } }
        private int Pad { get { return _kind == ButtonKind.Row ? U(12) : U(16); } }
        private int MinWidth { get { return _kind == ButtonKind.Row ? U(96) : U(120); } }

        /// <summary>Breite von Symbol und Text zusammen (ohne Rand).</summary>
        private int ContentWidth(Graphics g, out int tw)
        {
            // mit Graphics messen: ohne beachtet MeasureText NoPadding nicht, die Breite wäre zu groß und der Inhalt säße links der Mitte
            tw = IconOnly ? 0 : TextRenderer.MeasureText(g, Text, Font, new Size(int.MaxValue, int.MaxValue), TextFormatFlags.NoPadding | TextFormatFlags.SingleLine).Width;
            int w = tw;
            if (Glyph != '\0') w += U(16) + (IconOnly ? 0 : U(8));
            return w;
        }

        public void UpdateSize()
        {
            if (k <= 0) return;
            int h = U(HeightUnits);
            if (FixedWidth > 0) { Size = new Size(FixedWidth, h); return; }
            if (IconOnly && !DropDown) { Size = new Size(h, h); return; } // Symbolknopf: quadratisch
            int tw, cw;
            using (var g = Graphics.FromHwnd(IntPtr.Zero)) cw = ContentWidth(g, out tw);
            Size = new Size(Math.Max(cw + 2 * Pad, MinWidth), h);
        }

        /// <summary>Knopfpaar bzw. -leiste gleich breit (bei längerem Text werden alle breiter).</summary>
        public static void SameWidth(params ModernButton[] buttons)
        {
            int w = 0;
            foreach (var b in buttons) { b.UpdateSize(); w = Math.Max(w, b.Width); }
            foreach (var b in buttons) b.Width = w;
        }

        /// <summary>
        /// Symbol aus Segoe Fluent Icons in 12 pt (16 Einheiten) in das Feld zeichnen, nach dem sichtbaren Bild mittig
        /// (nicht auf die Grundlinie des Textes). MenuHelper.Glyph zeichnet die Schrift mit 78 % der Bildgröße,
        /// daher ein größeres Bild, mittig über dem Feld.
        /// </summary>
        private static void DrawGlyph(Graphics g, char c, Color color, Rectangle box)
        {
            int size = (int)Math.Ceiling(box.Height / 0.78f);
            using (var img = MenuHelper.Glyph(c, color, size))
                if (img != null)
                    g.DrawImage(img, box.Left + (box.Width - size) / 2, box.Top + (box.Height - size) / 2, size, size);
        }

        protected override void OnTextChanged(EventArgs e)
        {
            base.OnTextChanged(e);
            if (k > 0) UpdateSize();
            Invalidate();
        }

        protected override bool ShowFocusCues { get { return false; } }

        protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _hover = false; _down = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { _down = true; Invalidate(); base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e) { _down = false; Invalidate(); base.OnMouseUp(e); }
        protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(Parent != null ? Parent.BackColor : Ui.Back);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            Color fill, text, border;
            if (Primary && Enabled)
            {
                fill = _down ? Ui.PrimaryDown : _hover ? Ui.PrimaryHover : Ui.Primary;
                text = Ui.PrimaryText;
                border = fill;
            }
            else
            {
                fill = !Enabled ? Ui.Card : _down ? Ui.Down : _hover ? Ui.Hover : Ui.Card;
                text = Enabled ? Ui.Text : Ui.Disabled;
                border = Ui.Border;
            }
            Color glyphColor = Enabled && !Primary && Glyph == MenuHelper.Delete && IconOnly ? Ui.Red : text;
            using (var p = Ui.Rounded(r, 4 * k))
            {
                using (var b = new SolidBrush(fill)) g.FillPath(b, p);
                using (var pen = new Pen(border)) g.DrawPath(pen, p);
            }

            if (DropDown)
            {
                int pad = U(12), gs2 = U(12);
                TextRenderer.DrawText(g, Text, Font, new Rectangle(pad, 0, Width - 2 * pad - gs2 - U(8), Height), text,
                    TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
                var chevron = MenuHelper.Glyph(MenuHelper.ChevronDown, Enabled ? Ui.Muted : Ui.Disabled, gs2);
                if (chevron != null)
                {
                    g.DrawImage(chevron, Width - pad - gs2, (Height - gs2) / 2, gs2, gs2);
                    chevron.Dispose();
                }
                return;
            }
            int tw, cw = ContentWidth(g, out tw);
            int x = AlignLeft ? U(18) : (Width - cw) / 2;
            int gs = U(16);
            if (Glyph != '\0')
            {
                DrawGlyph(g, Glyph, glyphColor, new Rectangle(x, (Height - gs) / 2, gs, gs));
                x += gs + (IconOnly ? 0 : U(8));
            }
            if (tw > 0)
                TextRenderer.DrawText(g, Text, Font, new Rectangle(x, 0, Math.Max(0, Math.Min(tw + 2, Width - x)), Height), text,
                    TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
        }
    }

    /// <summary>
    /// Eintrag der Navigation links (wie bei Sync Pilot): Symbol und Text, ausgewählt mit grauem Hintergrund
    /// und Akzent-Strich links. Eingeklappt (schmal) nur das Symbol. IconOnly: kleiner Symbolknopf (z. B. Anpinnen).
    /// </summary>
    internal sealed class NavButton : Button
    {
        private readonly float k;
        private bool _hover, _down, _selected;
        public char Glyph;
        public bool IconOnly;

        public NavButton(string text, char glyph, float scale)
        {
            k = scale;
            Text = text;
            Glyph = glyph;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            FlatStyle = FlatStyle.Flat;
            FlatAppearance.BorderSize = 0;
            Font = new Font("Segoe UI", 9.5f);
            Cursor = Cursors.Hand;
            Height = (int)(40 * k);
            if (text.Length > 0) AccessibleName = text;
        }

        public bool Selected
        {
            get { return _selected; }
            set { if (_selected != value) { _selected = value; Invalidate(); } }
        }

        protected override bool ShowFocusCues { get { return false; } }

        protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _hover = false; _down = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { if (e.Button == MouseButtons.Left) { _down = true; Invalidate(); } base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e) { _down = false; Invalidate(); base.OnMouseUp(e); }
        protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }
        protected override void OnTextChanged(EventArgs e) { base.OnTextChanged(e); Invalidate(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            Color back = Parent != null ? Parent.BackColor : Ui.Back;
            g.Clear(back);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Color fill = _selected && !IconOnly ? Ui.NavSelected : _down ? Ui.Down : _hover ? Ui.Hover : back;
            Color text = Enabled ? Ui.Text : Ui.Disabled;
            if (fill != back)
                using (var p = Ui.Rounded(new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f), 5 * k))
                using (var b = new SolidBrush(fill)) g.FillPath(b, p);

            // Symbolgrößen wie bei Sync Pilot: Einträge und ☰ 14 pt, Stecknadel 12 pt (eingeklappt wie ausgeklappt)
            int gs = (int)Math.Round((IconOnly ? 12f : 14f) * 96f / 72f * k);
            if (IconOnly)
            {
                DrawGlyph(g, (Width - gs) / 2, gs, text);
                return;
            }
            if (_selected)
                using (var p = Ui.Rounded(new RectangleF(0, Height / 2f - 8 * k, 3 * k, 16 * k), 1.5f * k))
                using (var b = new SolidBrush(Ui.Primary)) g.FillPath(b, p);
            int x = (int)(14 * k);
            if (Glyph != '\0')
            {
                DrawGlyph(g, x + ((int)(20 * k) - gs) / 2, gs, text);
                x += (int)(32 * k);
            }
            // eingeklappt: nur das Symbol
            if (Text.Length > 0 && Width - x - (int)(8 * k) > (int)(20 * k))
                using (var f = _selected ? new Font("Segoe UI Semibold", 9.5f) : null)
                    TextRenderer.DrawText(g, Text, f ?? Font, new Rectangle(x, 0, Width - x - (int)(8 * k), Height), text,
                        TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
        }

        private void DrawGlyph(Graphics g, int x, int gs, Color color)
        {
            var img = MenuHelper.Glyph(Glyph, color, gs);
            if (img == null) return;
            g.DrawImage(img, x, (Height - gs) / 2, gs, gs);
            img.Dispose();
        }
    }

    /// <summary>
    /// Eingabefeld im Windows-11-Stil: abgerundetes Feld mit feinem Rahmen, Akzent-Linie unten bei Fokus.
    /// Innen ein randloses TextBox-Steuerelement.
    /// </summary>
    internal sealed class ModernTextBox : Panel
    {
        private readonly float k;
        public readonly TextBox Box;
        private bool _hover;

        public ModernTextBox(float scale, bool multiline = false, int lines = 1)
        {
            k = scale;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            BackColor = Ui.Card;
            Box = new TextBox
            {
                BorderStyle = BorderStyle.None,
                BackColor = Ui.Card,
                ForeColor = Ui.Text,
                Font = new Font("Segoe UI", 9.5f),
                Multiline = multiline,
                AcceptsReturn = multiline,
                WordWrap = false,
                ScrollBars = multiline ? ScrollBars.Vertical : ScrollBars.None
            };
            int lineH = TextRenderer.MeasureText("Ag", Box.Font).Height;
            Height = multiline ? lineH * lines + (int)(14 * k) : (int)(32 * k);
            Controls.Add(Box);
            Box.GotFocus += (s, e) => Invalidate();
            Box.LostFocus += (s, e) => Invalidate();
            Box.MouseEnter += (s, e) => SetHover(true);
            Box.MouseLeave += (s, e) => SetHover(ClientRectangle.Contains(PointToClient(Cursor.Position)));
            Cursor = Cursors.IBeam;
        }

        public override string Text
        {
            // Box ist während des Basis-Konstruktors noch null
            get { return Box != null ? Box.Text : base.Text; }
            set { if (Box != null) Box.Text = value ?? ""; else base.Text = value; }
        }

        public bool Password
        {
            get { return Box.UseSystemPasswordChar; }
            set { Box.UseSystemPasswordChar = value; }
        }

        private void SetHover(bool h)
        {
            if (h != _hover) { _hover = h; Invalidate(); }
        }

        protected override void OnMouseEnter(EventArgs e) { SetHover(true); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { SetHover(ClientRectangle.Contains(PointToClient(Cursor.Position))); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { Box.Focus(); base.OnMouseDown(e); }

        protected override void OnEnabledChanged(EventArgs e)
        {
            base.OnEnabledChanged(e);
            Box.BackColor = Enabled ? Ui.Card : Ui.Back;
            Box.ForeColor = Enabled ? Ui.Text : Ui.Disabled;
            Invalidate();
        }

        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            int padX = (int)(10 * k);
            if (Box.Multiline)
            {
                int padY = (int)(6 * k);
                Box.SetBounds(padX, padY, Math.Max(10, Width - padX - (int)(4 * k)), Math.Max(10, Height - 2 * padY));
            }
            else
            {
                int h = Box.PreferredHeight;
                Box.SetBounds(padX, (Height - h) / 2 + (int)(1 * k), Math.Max(10, Width - 2 * padX), h);
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(Parent != null ? Parent.BackColor : Ui.Card);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            Color fill = Enabled ? (_hover && !Box.Focused ? Ui.CardHover : Ui.Card) : Ui.Back;
            using (var p = Ui.Rounded(r, 4 * k))
            {
                using (var b = new SolidBrush(fill)) g.FillPath(b, p);
                using (var pen = new Pen(Ui.Border)) g.DrawPath(pen, p);
            }
            if (Box.BackColor != fill) Box.BackColor = fill;
            if (Box.Focused && Enabled)
            {
                // Akzent-Linie unten, innerhalb der Rundung
                var clip = g.Clip;
                using (var p = Ui.Rounded(r, 4 * k))
                {
                    g.SetClip(p);
                    float lh = 2 * k;
                    using (var b = new SolidBrush(Ui.Primary)) g.FillRectangle(b, 0, Height - lh - 0.5f, Width, lh + 1);
                }
                g.Clip = clip;
            }
        }
    }

    /// <summary>Schalter im Windows-11-Stil (Text links, Schalter rechts, Akzentfarbe) – gleich wie in Sync Pilot.</summary>
    internal sealed class ModernCheck : Control
    {
        private readonly float k;
        private bool _checked, _hover;
        public event EventHandler CheckedChanged;

        public ModernCheck(string text, float scale)
        {
            k = scale;
            Text = text;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint
                | ControlStyles.ResizeRedraw | ControlStyles.Selectable | ControlStyles.SupportsTransparentBackColor, true);
            Font = new Font("Segoe UI", 9.5f);
            Cursor = Cursors.Hand;
            TabStop = true;
            UpdateSize();
        }

        public bool Checked
        {
            get { return _checked; }
            set
            {
                if (_checked == value) return;
                _checked = value;
                Invalidate();
                if (CheckedChanged != null) CheckedChanged(this, EventArgs.Empty);
            }
        }

        private void UpdateSize()
        {
            int tw = TextRenderer.MeasureText(Text, Font).Width;
            Size = new Size(tw + (int)(60 * k), (int)(32 * k));
        }

        protected override void OnTextChanged(EventArgs e) { base.OnTextChanged(e); if (k > 0) UpdateSize(); }
        protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left) { Focus(); Checked = !Checked; }
            base.OnMouseClick(e);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Space) { Checked = !Checked; e.Handled = true; }
            base.OnKeyDown(e);
        }

        /// <summary>Schalter wie in den Windows-11-Einstellungen (und in Sync Pilot): Text links, Schalter rechts.</summary>
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(Parent != null ? Parent.BackColor : Ui.Card);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            float tw = 40 * k, th = 20 * k;
            var track = new RectangleF(Width - tw - 2 * k, (Height - th) / 2f, tw, th);
            using (var p = Ui.Rounded(track, th / 2f))
            {
                if (_checked)
                {
                    using (var b = new SolidBrush(!Enabled ? Ui.Disabled : _hover ? Ui.PrimaryHover : Ui.Primary)) g.FillPath(b, p);
                }
                else
                {
                    using (var b = new SolidBrush(_hover && Enabled ? Ui.Hover : Ui.Card)) g.FillPath(b, p);
                    using (var pen = new Pen(Enabled ? Ui.Muted : Ui.Disabled, 1f * k)) g.DrawPath(pen, p);
                }
            }
            float d = (_hover && Enabled ? 14 : 12) * k;
            float kx = _checked ? track.Right - 4 * k - d : track.X + 4 * k, ky = track.Y + (th - d) / 2f;
            using (var b = new SolidBrush(_checked ? (Enabled ? Ui.PrimaryText : Ui.Card) : (Enabled ? Ui.Muted : Ui.Disabled)))
                g.FillEllipse(b, kx, ky, d, d);
            if (Focused && ShowKeyboardCues)
                using (var pen = new Pen(Ui.Text, 1f) { DashStyle = DashStyle.Dot })
                    g.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
            TextRenderer.DrawText(g, Text, Font, new Rectangle((int)(2 * k), 0, (int)(track.X - 12 * k), Height), Enabled ? Ui.Text : Ui.Disabled,
                TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
        }
    }

    /// <summary>Auswahlknopf in Pillenform (wie in Sync Pilot), z. B. für die Herkunft des Zertifikats.</summary>
    internal sealed class ModernPill : Control
    {
        private readonly float k;
        private bool _checked, _hover;

        public ModernPill(string text, float scale)
        {
            k = scale;
            Text = text;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint
                | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            Font = new Font("Segoe UI", 9.5f);
            Cursor = Cursors.Hand;
            TabStop = true;
            Size = new Size(TextRenderer.MeasureText(text, Font).Width + (int)(28 * k), (int)(32 * k));
        }

        public bool Checked
        {
            get { return _checked; }
            set { if (_checked == value) return; _checked = value; Invalidate(); }
        }

        protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }
        protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Space || e.KeyCode == Keys.Enter) { OnClick(EventArgs.Empty); e.Handled = true; }
            base.OnKeyDown(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(Parent != null ? Parent.BackColor : Ui.Card);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            Color fg;
            using (var p = Ui.Rounded(r, r.Height / 2f))
            {
                if (_checked)
                {
                    using (var b = new SolidBrush(!Enabled ? Ui.Disabled : _hover ? Ui.PrimaryHover : Ui.Primary)) g.FillPath(b, p);
                    fg = Enabled ? Ui.PrimaryText : Ui.Card;
                }
                else
                {
                    using (var b = new SolidBrush(_hover && Enabled ? Ui.Hover : Ui.Card)) g.FillPath(b, p);
                    using (var pen = new Pen(Ui.Border, 1f * k)) g.DrawPath(pen, p);
                    fg = Enabled ? Ui.Text : Ui.Disabled;
                }
            }
            if (Focused && ShowKeyboardCues)
                using (var pen = new Pen(Ui.Text, 1f) { DashStyle = DashStyle.Dot })
                    g.DrawRectangle(pen, (int)(3 * k), (int)(3 * k), Width - (int)(7 * k), Height - (int)(7 * k));
            TextRenderer.DrawText(g, Text, Font, ClientRectangle, fg,
                TextFormatFlags.VerticalCenter | TextFormatFlags.HorizontalCenter | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
        }
    }

    /// <summary>Schalter im Windows-11-Stil mit Beschriftung links davon (z. B. "Alle wecken").</summary>
    internal sealed class ToggleSwitch : Control
    {
        private readonly float k;
        private bool _on, _hover;
        public event EventHandler CheckedChanged;

        public ToggleSwitch(string text, float scale)
        {
            k = scale;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint
                | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
            Font = new Font("Segoe UI", 9f);
            Cursor = Cursors.Hand;
            Text = text;
            UpdateSize();
        }

        /// <summary>Ein/aus setzen, ohne CheckedChanged auszulösen.</summary>
        public void SetChecked(bool on)
        {
            if (_on != on) { _on = on; Invalidate(); }
        }

        public bool Checked { get { return _on; } }

        private int SwitchW { get { return (int)(36 * k); } }
        private int SwitchH { get { return (int)(18 * k); } }

        private void UpdateSize()
        {
            int tw = string.IsNullOrEmpty(Text) ? 0 : TextRenderer.MeasureText(Text, Font).Width + (int)(8 * k);
            Size = new Size(tw + SwitchW + 2, (int)(28 * k));
        }

        protected override void OnTextChanged(EventArgs e) { base.OnTextChanged(e); if (k > 0) UpdateSize(); }
        protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); base.OnMouseLeave(e); }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left)
            {
                _on = !_on;
                Invalidate();
                if (CheckedChanged != null) CheckedChanged(this, EventArgs.Empty);
            }
            base.OnMouseClick(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(Parent != null ? Parent.BackColor : Ui.Card);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            int sx = Width - SwitchW - 1;
            if (!string.IsNullOrEmpty(Text))
                TextRenderer.DrawText(g, Text, Font, new Rectangle(0, 0, sx - (int)(8 * k), Height), _on ? Ui.Text : Ui.Muted,
                    TextFormatFlags.VerticalCenter | TextFormatFlags.Right | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
            var r = new RectangleF(sx + 0.5f, (Height - SwitchH) / 2f, SwitchW - 1, SwitchH);
            using (var p = Ui.Rounded(r, r.Height / 2))
            {
                if (_on)
                    using (var b = new SolidBrush(_hover ? Ui.PrimaryHover : Ui.Primary)) g.FillPath(b, p);
                else
                {
                    using (var b = new SolidBrush(_hover ? Ui.Hover : Ui.Card)) g.FillPath(b, p);
                    using (var pen = new Pen(Ui.Muted, 1f * k)) g.DrawPath(pen, p);
                }
            }
            float kd = (_on ? 12 : 10) * k * (_hover ? 1.1f : 1f);
            float kx = _on ? r.Right - 3.5f * k - kd : r.X + 4 * k;
            using (var b = new SolidBrush(_on ? Ui.PrimaryText : Ui.Muted))
                g.FillEllipse(b, kx, r.Y + (r.Height - kd) / 2, kd, kd);
        }
    }

    /// <summary>Fußzeile unten im Fenster: links Copyright, rechts GS-Logo mit Name und Website (anklickbar).</summary>
    internal sealed class SignatureFooter : Panel
    {
        public const string Url = "https://www.westmc002.de";
        private const string Name1 = "Günther Schoder";
        private const string Name2 = "www.westmc002.de";
        private static Image _logo;
        private static bool _logoLoaded;
        private readonly float k;
        private Rectangle _link;
        private bool _hover;

        public SignatureFooter(float scale)
        {
            k = scale;
            Dock = DockStyle.Bottom;
            Height = (int)(64 * k);
            BackColor = Ui.Back;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        }

        /// <summary>GS-Logo: Resources\GS-Logo.png neben der EXE, sonst das von Erstellen.bat eingebettete Logo.</summary>
        public static Image Logo
        {
            get
            {
                if (_logoLoaded) return _logo;
                _logoLoaded = true;
                try
                {
                    string p = Path.Combine(Application.StartupPath, "Resources", "GS-Logo.png");
                    if (File.Exists(p))
                        using (var fs = new FileStream(p, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                        using (var img = Image.FromStream(fs))
                            _logo = new Bitmap(img);
                    else
                        using (var rs = typeof(Ui).Assembly.GetManifestResourceStream("GS-Logo.png"))
                            if (rs != null) using (var img = Image.FromStream(rs)) _logo = new Bitmap(img);
                }
                catch { _logo = null; }
                return _logo;
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(BackColor);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;

            int pad = (int)(28 * k);
            int right = Width - pad;
            using (var f1 = new Font("Segoe UI Semibold", 9.5f))
            using (var f2 = new Font("Segoe UI", 9f, _hover ? FontStyle.Underline : FontStyle.Regular))
            using (var f3 = new Font("Segoe UI", 9f))
            {
                var flags = TextFormatFlags.NoPadding | TextFormatFlags.SingleLine;
                var s1 = TextRenderer.MeasureText(g, Name1, f1, Size.Empty, flags);
                var s2 = TextRenderer.MeasureText(g, Name2, f2, Size.Empty, flags);
                int tw = Math.Max(s1.Width, s2.Width);
                // die Zeilen überlappen: die NoPadding-Höhe enthält oben und unten Platz für Ober- und Unterlängen, sonst wirkt
                // der Textblock höher als das Logo. Abgestuft (globale Vorgabe): 100 % 1 px, 125 % 2 px, ab 150 % 3 × Skalierung
                int gap = k >= 1.5 ? -(int)Math.Round(3 * k) : (k >= 1.25 ? -2 : -1);
                int th = s1.Height + gap + s2.Height;
                int top = (Height - th) / 2;
                int tx = right - tw;
                TextRenderer.DrawText(g, Name1, f1, new Point(tx, top), Ui.Text, flags);
                int y2 = top + s1.Height + gap;
                TextRenderer.DrawText(g, Name2, f2, new Point(tx, y2), _hover ? Ui.AccentText : Ui.Muted, flags);
                _link = new Rectangle(tx, top, tw, th);

                var logo = Logo;
                if (logo != null)
                {
                    int lh = (int)(26 * k);
                    int lw = logo.Width * lh / Math.Max(1, logo.Height);
                    var r = new Rectangle(tx - (int)(10 * k) - lw, (Height - lh) / 2, lw, lh);
                    g.DrawImage(logo, r);
                    _link = Rectangle.Union(_link, r);
                }

                string left = "© " + DateTime.Now.Year + " · " + Ui.AppName;
                var s3 = TextRenderer.MeasureText(g, left, f3, Size.Empty, flags);
                TextRenderer.DrawText(g, left, f3, new Point(pad, (Height - s3.Height) / 2), Ui.Muted, flags);
            }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            bool h = _link.Contains(e.Location);
            if (h != _hover) { _hover = h; Cursor = h ? Cursors.Hand : Cursors.Default; Invalidate(); }
            base.OnMouseMove(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            if (_hover) { _hover = false; Cursor = Cursors.Default; Invalidate(); }
            base.OnMouseLeave(e);
        }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left && _link.Contains(e.Location)) Ui.Open(Url);
            base.OnMouseClick(e);
        }
    }

    /// <summary>"Info über Wake on LAN": großes GS-Logo, Version, Eckdaten, Anleitung (Vorlage: Monitor Dimmer).</summary>
    internal sealed class AboutDialog : FixedForm
    {
        private static AboutDialog _open;
        private readonly float k;
        private CardPanel _card;
        /// <summary>Update-Prüfung des Hauptfensters (Stand, "Jetzt prüfen", automatisch prüfen); null = ohne Updates-Zeilen.</summary>
        public static UpdateHooks Updates;

        public static void ShowFor(Form owner)
        {
            if (_open != null) { _open.Activate(); return; }
            using (var d = new AboutDialog(owner))
            {
                _open = d;
                try { if (owner != null && owner.Visible) d.ShowDialog(owner); else d.ShowDialog(); }
                finally { _open = null; }
            }
        }

        internal AboutDialog(Form owner)
        {
            Theme.Refresh();
            Text = L.F("Info über {0}", Ui.AppName);
            Icon = Ui.WindowIcon();
            ShowInTaskbar = owner == null;
            StartPosition = owner != null && owner.Visible ? FormStartPosition.CenterParent : FormStartPosition.Manual;
            BackColor = Ui.Back;
            Font = new Font("Segoe UI", 9.5f);
            using (var g = CreateGraphics()) k = g.DpiX / 96f;
            int W = S(Updates != null || Demo.Active ? 540 : 480); // mit Updates-Zeilen breiter (wie Fensterpositionen)

            int y = S(24);
            var logo = new PictureBox
            {
                Image = SignatureFooter.Logo,
                SizeMode = PictureBoxSizeMode.Zoom,
                Location = new Point(0, y),
                Size = new Size(W, S(130)),
                BackColor = Color.Transparent
            };
            if (logo.Image == null) logo.Image = Ui.AppIcon(128);
            Controls.Add(logo);
            y += S(146);

            Controls.Add(new Label
            {
                Text = Ui.AppName,
                Font = new Font("Segoe UI Semibold", 15f),
                ForeColor = Ui.Text,
                TextAlign = ContentAlignment.MiddleCenter,
                Location = new Point(0, y),
                Size = new Size(W, S(36))
            });
            y += S(38);
            // Angezeigt wird nur Haupt.Neben; die volle Nummer mit Datum steht im Tooltip
            var versionLabel = new Label
            {
                Text = L.F("Version {0}", Ui.DisplayVersion),
                Font = new Font("Segoe UI", 10.5f),
                ForeColor = Ui.AccentText,
                TextAlign = ContentAlignment.MiddleCenter,
                Location = new Point(0, y),
                Size = new Size(W, S(26))
            };
            Controls.Add(versionLabel);
            new ModernToolTip().SetToolTip(versionLabel, L.F("Vollständige Versionsnummer: {0}", Ui.Version));
            y += S(40);

            // ---------- Karte mit Eckdaten ----------
            // Screenshots: keine Prüfung, Stand fest "Aktuell" (globale Vorgabe)
            var updates = Demo.Active ? new UpdateHooks
            {
                Status = () => new UpdateStatus(UpdateKind.Current, L.T("Aktuell"), L.F("Zuletzt geprüft {0}", L.Date(DateTime.Now))),
                Auto = () => true,
                SetAuto = on => { },
                CheckNow = () => System.Threading.Tasks.Task.FromResult(new UpdateStatus(UpdateKind.Current, L.T("Aktuell"), L.F("Zuletzt geprüft {0}", L.Date(DateTime.Now)))),
                CanInstall = () => false,
                AutoInstall = () => false,
                SetAutoInstall = on => { }
            } : Updates;
            var card = new CardPanel(k) { Location = new Point(S(24), y), Size = new Size(W - S(48), S(140) + (updates != null ? S(49) : 0)) };
            _card = card;
            var table = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, BackColor = Ui.Card };
            table.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, S(118)));
            table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            var tip = new ModernToolTip();
            string built;
            try { built = L.Date(File.GetLastWriteTime(Application.ExecutablePath)); }
            catch { built = "-"; }
            AddRow(table, tip, L.T("Entwickler"), "Günther Schoder");
            AddRow(table, tip, L.T("Erstellt"), built);
            AddRow(table, tip, L.T("Farbschema"), L.T(Theme.Dark ? "dunkel (folgt Windows)" : "hell (folgt Windows)"));
            AddRow(table, tip, L.T("Programm"), Demo.Active ? @"C:\Tools\Wake on LAN" : Application.StartupPath); // Screenshots: kein privater Pfad
            if (updates != null) AddUpdateRows(table, updates);
            card.Controls.Add(table);
            Controls.Add(card);
            y += card.Height + S(24);

            // ---------- Knöpfe ----------
            var manual = new ModernButton(L.T("Anleitung"), MenuHelper.Document, false, k);
            manual.Click += (s, e) =>
            {
                string p = L.ManualPath;
                if (File.Exists(p)) Ui.Open(p);
                else MessageBox.Show(this, L.F("„{0}“ wurde im Programmordner nicht gefunden.", Path.GetFileName(p)), Ui.AppName, MessageBoxButtons.OK, MessageBoxIcon.Information);
            };
            var close = new ModernButton(L.T("Schließen"), '\0', true, k) { DialogResult = DialogResult.Cancel };
            ModernButton.SameWidth(manual, close);
            int gap = S(14);
            int total = manual.Width + close.Width + gap;
            int bx = (W - total) / 2;
            manual.Location = new Point(bx, y);
            close.Location = new Point(manual.Right + gap, y);
            Controls.Add(manual);
            Controls.Add(close);
            CancelButton = close;
            AcceptButton = close;
            y += close.Height + S(22);

            Controls.Add(new Label
            {
                Text = "© " + DateTime.Now.Year + " Günther Schoder",
                ForeColor = Ui.Muted,
                TextAlign = ContentAlignment.MiddleCenter,
                Location = new Point(0, y),
                Size = new Size(W, S(24))
            });
            y += S(24) + S(20);

            ClientSize = new Size(W, y);
            if (StartPosition == FormStartPosition.Manual) Load += (s, e) => Ui.CenterOnScreen(this);
            Shown += (s, e) => close.Focus();
            Theme.Apply(this);
        }

        private int S(float v) { return (int)Math.Round(v * k); }

        /// <summary>
        /// Karte um d Pixel höher oder niedriger (aufgeklappte „Details“): alles darunter und das Fenster rücken mit.
        /// Die feste Fenstergröße (MinimumSize = MaximumSize) vorher lösen und danach neu setzen.
        /// </summary>
        private void GrowCard(int d)
        {
            if (_card == null || d == 0) return;
            bool locked = MinimumSize == MaximumSize && MinimumSize != Size.Empty;
            MinimumSize = Size.Empty;
            MaximumSize = Size.Empty;
            int bottom = _card.Bottom;
            foreach (Control c in Controls) if (c != _card && c.Top >= bottom) c.Top += d;
            _card.Height += d;
            ClientSize = new Size(ClientSize.Width, ClientSize.Height + d);
            if (locked) { MinimumSize = Size; MaximumSize = Size; }
        }

        /// <summary>
        /// Zeile „Updates“ nach globaler Vorgabe (Referenz: Dock Pilot): Raster wie die Zeilen darüber, Symbol und Überschrift,
        /// darunter eine kurze zweite Zeile (bei Fehlern mit aufklappbaren „Details“), Knopf rechts neben beiden Zeilen;
        /// die Schalter für die automatische Prüfung stehen in den Einstellungen.
        /// </summary>
        private void AddUpdateRows(TableLayoutPanel t, UpdateHooks updates)
        {
            int row = t.RowCount;
            t.RowCount = row + 1;
            var rowStyle = new RowStyle(SizeType.Absolute, S(49)); // uy … uy + S(49): Überschrift, zweite Zeile, ggf. Details
            t.RowStyles.Add(rowStyle);
            t.Controls.Add(new Label
            {
                Text = L.T("Updates"),
                ForeColor = Ui.Muted,
                BackColor = Ui.Card,
                AutoSize = false,
                Size = new Size(S(110), S(22)),
                Anchor = AnchorStyles.Top | AnchorStyles.Left,
                Margin = new Padding(3, S(2), 3, 0),
                TextAlign = ContentAlignment.MiddleLeft
            }, 0, row);

            var small = new Font("Segoe UI", 8.75f);
            var cell = new Panel { Dock = DockStyle.Fill, BackColor = Ui.Card, Margin = new Padding(3, 0, 3, 0) };
            var glyph = new StatusGlyph(k) { BackColor = Ui.Card, Size = new Size(S(20), S(22)), Location = new Point(0, S(2)) };
            var title = new Label { ForeColor = Ui.Text, BackColor = Ui.Card, AutoSize = false, AutoEllipsis = true, UseMnemonic = false, TextAlign = ContentAlignment.MiddleLeft };
            var detail = new Label { ForeColor = Ui.Muted, BackColor = Ui.Card, AutoSize = false, AutoEllipsis = true, UseMnemonic = false, TextAlign = ContentAlignment.TopLeft, Font = small };
            var more = new Label { Text = L.T("Details"), ForeColor = Ui.AccentText, BackColor = Ui.Card, AutoSize = false, UseMnemonic = false, TextAlign = ContentAlignment.TopLeft, Font = small, Cursor = Cursors.Hand, Visible = false };
            // aufgeklapptes Feld mit dem technischen Originaltext (markier- und kopierbar)
            var box = new Panel { BackColor = Ui.Back, Visible = false, Padding = new Padding(S(8), S(6), S(8), S(6)) };
            var boxText = new TextBox
            {
                Multiline = true,
                ReadOnly = true,
                WordWrap = true,
                BorderStyle = BorderStyle.None,
                BackColor = Ui.Back,
                ForeColor = Ui.Text,
                Font = small,
                Dock = DockStyle.Fill,
                TabStop = false
            };
            box.Controls.Add(boxText);
            var check = new ModernButton(L.T("Jetzt prüfen"), MenuHelper.Refresh, false, k) { Margin = Padding.Empty };
            var install = new ModernButton(L.T("Aktualisieren"), MenuHelper.Download, true, k) { Margin = Padding.Empty };
            var page = new ModernButton(L.T("Release-Seite"), MenuHelper.Globe, false, k) { Margin = Padding.Empty };
            var tip = new ModernToolTip();
            tip.SetToolTip(install, L.T("Programm beenden, auf die neue Version aktualisieren und neu starten"));
            foreach (var b in new[] { check, install, page })
            {
                b.Kind = ButtonKind.Row; // Info-Fenster: wie Knöpfe in einer Kartenzeile (32 hoch)
                cell.Controls.Add(b);
            }
            cell.Controls.Add(glyph);
            cell.Controls.Add(title);
            cell.Controls.Add(more);
            cell.Controls.Add(detail);
            cell.Controls.Add(box);

            string moreText = "";
            bool open = false;
            int boxHeight = 0; // derzeit aufgeklappte Höhe (Feld + S(8)), um die Karte und Fenster gewachsen sind
            const TextFormatFlags flags = TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix;

            Action layout = () =>
            {
                // Knopf rechtsbündig (Schalter darunter endet 2 px vor dem Rand), Oberkante uy + S(8), neben beiden Zeilen
                int right = cell.Width - S(2);
                foreach (var b in new[] { check, install, page }) b.Location = new Point(right - b.Width, S(8));
                var shown = install.Visible ? install : page.Visible ? page : check;
                int tx = S(23);
                int limit = Math.Max(S(40), shown.Left - S(6) - tx); // zweite Zeile endet vor dem Knopf
                title.SetBounds(tx, S(2), limit, S(22));
                int linkW = more.Visible ? TextRenderer.MeasureText(more.Text, small, Size.Empty, flags).Width + S(2) : 0;
                // Label zeichnet mit kleinem Innenabstand: Breite = Text (NoPadding) + Reserve
                int textW = detail.Text.Length == 0 ? 0 : TextRenderer.MeasureText(detail.Text, small, Size.Empty, flags).Width;
                int room = (more.Visible ? limit - linkW - S(3) : limit) - S(8);
                if (textW > room) textW = Math.Max(0, room); // zu lang: mit „…“ kürzen, ganzer Text im Tooltip
                detail.SetBounds(tx, S(23), Math.Max(1, textW + S(8)), S(20));
                // „Details“ etwa ein Leerzeichen hinter dem Text, ohne Text bündig unter der Überschrift
                int mx = detail.Text.Length == 0 ? tx : tx + textW + S(3);
                more.SetBounds(mx, S(23), linkW, S(20));
                box.SetBounds(0, S(46), cell.Width, Math.Max(0, boxHeight - S(8)));
            };
            cell.Resize += (s, e) => layout();

            Action<bool> setOpen = on =>
            {
                int want = 0;
                if (on && moreText.Length > 0)
                {
                    int w = Math.Max(S(40), cell.Width - S(16));
                    int line = TextRenderer.MeasureText("Ag", small).Height;
                    int h = TextRenderer.MeasureText(moreText, small, new Size(w, 0), TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix).Height;
                    bool scroll = h > line * 6;
                    h = Math.Min(h, line * 6); // höchstens sechs Zeilen, sonst Bildlauf im Feld
                    boxText.ScrollBars = scroll ? ScrollBars.Vertical : ScrollBars.None;
                    want = h + S(12) + S(8);
                }
                else on = false;
                open = on;
                boxText.Text = moreText;
                more.Text = open ? L.T("Weniger") : L.T("Details");
                box.Visible = open;
                int d = want - boxHeight;
                boxHeight = want;
                rowStyle.Height = S(49) + boxHeight;
                GrowCard(d);
                layout();
            };
            more.Click += (s, e) => setOpen(!open);

            Action<UpdateStatus> show = st =>
            {
                switch (st.Kind)
                {
                    case UpdateKind.Current: glyph.Set(MenuHelper.Completed, Ui.Green); break;
                    case UpdateKind.Available: glyph.Set(MenuHelper.Download, Ui.AccentText); break;
                    case UpdateKind.Failed: glyph.Set(MenuHelper.Warning, Ui.Red); break;
                    case UpdateKind.Checking: glyph.Set(MenuHelper.Sync, Ui.Muted); break;
                    default: glyph.Set(MenuHelper.Info, Ui.Muted); break;
                }
                title.Text = st.Title;
                title.ForeColor = st.Kind == UpdateKind.Available ? Ui.AccentText : st.Kind == UpdateKind.Checking ? Ui.Muted : Ui.Text;
                tip.SetToolTip(title, st.Title);
                // automatische Prüfung aus: statt „Zuletzt geprüft …“ der Hinweis, warum nichts gefunden wird (Datum im Tooltip)
                bool autoOff = updates.Auto != null && !updates.Auto() && (st.Kind == UpdateKind.Current || st.Kind == UpdateKind.Unknown && string.IsNullOrEmpty(st.Detail));
                detail.Text = autoOff ? L.T("Automatische Prüfung aus") : st.Detail;
                tip.SetToolTip(detail, autoOff && !string.IsNullOrEmpty(st.Detail) ? st.Detail : detail.Text);
                moreText = st.More ?? "";
                more.Visible = moreText.Length > 0;
                bool available = st.Kind == UpdateKind.Available;
                bool canInstall = available && updates.CanInstall != null && updates.CanInstall();
                install.Visible = canInstall;
                page.Visible = available && !canInstall;
                check.Visible = !available;
                check.Enabled = st.Kind != UpdateKind.Checking;
                // neuer Stand: Feld schließen (auch wenn er keinen Detailtext hat)
                setOpen(false);
            };

            check.Click += async (s, e) =>
            {
                show(new UpdateStatus(UpdateKind.Checking, L.T("Prüfe auf GitHub …"), ""));
                UpdateStatus st;
                try { st = await updates.CheckNow(); }
                catch (Exception ex) { st = UpdateStatus.FromError(ex); }
                if (!IsDisposed) show(st);
            };
            install.Click += (s, e) =>
            {
                Close();
                if (updates.Install != null) updates.Install();
            };
            page.Click += (s, e) => { if (updates.OpenPage != null) updates.OpenPage(); };
            t.Controls.Add(cell, 1, row);
            show(updates.Status());
            // „Automatisch prüfen“ und „Automatisch aktualisieren“ stehen nur in den Einstellungen (Seite „Einstellungen“ > Updates)
        }

        private void AddRow(TableLayoutPanel t, ToolTip tip, string name, string value)
        {
            int row = t.RowCount;
            t.RowCount = row + 1;
            t.RowStyles.Add(new RowStyle(SizeType.Absolute, S(26)));
            t.Controls.Add(new Label { Text = name, ForeColor = Ui.Muted, Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, BackColor = Ui.Card }, 0, row);
            var v = new Label { Text = value, ForeColor = Ui.Text, Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, AutoEllipsis = true, BackColor = Ui.Card };
            tip.SetToolTip(v, value);
            t.Controls.Add(v, 1, row);
        }
    }

    /// <summary>
    /// Windows-Akzentfarbe. Palette wie in Windows 11 (7 Abstufungen):
    /// 0 Hell3, 1 Hell2, 2 Hell1, 3 Basis, 4 Dunkel1, 5 Dunkel2, 6 Dunkel3.
    /// Helles Design: Knöpfe in Dunkel1, dunkles Design: Knöpfe in Hell2 (wie Windows 11).
    /// null = nicht lesbar -> festes Blau.
    /// </summary>
    internal static class Accent
    {
        private static Color[] _palette;
        private static bool _loaded;

        public static void Refresh()
        {
            _loaded = false;
        }

        public static Color[] Palette
        {
            get
            {
                if (!_loaded)
                {
                    _loaded = true;
                    _palette = Read();
                }
                return _palette;
            }
        }

        private static Color[] Read()
        {
            try
            {
                using (var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\Accent"))
                {
                    var b = key == null ? null : key.GetValue("AccentPalette") as byte[];
                    if (b != null && b.Length >= 28)
                    {
                        var p = new Color[7];
                        for (int i = 0; i < 7; i++) p[i] = Color.FromArgb(b[i * 4], b[i * 4 + 1], b[i * 4 + 2]);
                        return p;
                    }
                }
            }
            catch { }
            try
            {
                // Ältere Windows-Versionen: nur die Grundfarbe (DWORD als ABGR)
                using (var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\DWM"))
                {
                    object v = key == null ? null : key.GetValue("AccentColor");
                    if (v is int)
                    {
                        int c = (int)v;
                        var baseColor = Color.FromArgb(c & 0xFF, (c >> 8) & 0xFF, (c >> 16) & 0xFF);
                        return new[]
                        {
                            Mix(Color.White, baseColor, 0.75), Mix(Color.White, baseColor, 0.50), Mix(Color.White, baseColor, 0.25),
                            baseColor,
                            Mix(Color.Black, baseColor, 0.20), Mix(Color.Black, baseColor, 0.40), Mix(Color.Black, baseColor, 0.60)
                        };
                    }
                }
            }
            catch { }
            return null;
        }

        /// <summary>Mischt a in b: t = 0 ergibt b, t = 1 ergibt a.</summary>
        public static Color Mix(Color a, Color b, double t)
        {
            return Color.FromArgb(
                (int)Math.Round(b.R + (a.R - b.R) * t),
                (int)Math.Round(b.G + (a.G - b.G) * t),
                (int)Math.Round(b.B + (a.B - b.B) * t));
        }

        /// <summary>Relative Helligkeit 0..1 (sRGB).</summary>
        public static double Luminance(Color c)
        {
            Func<double, double> lin = v => { v /= 255.0; return v <= 0.03928 ? v / 12.92 : Math.Pow((v + 0.055) / 1.055, 2.4); };
            return 0.2126 * lin(c.R) + 0.7152 * lin(c.G) + 0.0722 * lin(c.B);
        }
    }

    /// <summary>
    /// Schmale Bildlaufleiste wie in Windows 11 (Regel „Listen in Karten“; ab 1.124 im Verlauf, ab 1.127 für alle Listen):
    /// nur der abgerundete Schieber, ohne Bahn und Pfeile, 3 px, beim Überfahren 6 × Skalierung. Liest Stand und
    /// Seitengröße des Ziels über GetScrollInfo (ListView: Zeilen, scrollende Panels: Pixel) und scrollt per LVM_SCROLL
    /// bzw. AutoScrollPosition. Ziehen, Klick neben den Schieber (seitenweise) und Mausrad (an das Ziel weitergereicht).
    /// </summary>
    internal sealed class SlimScrollBar : Control
    {
        private readonly Control _target;
        private readonly float k;
        private int _min, _max, _page, _pos;
        private bool _hover, _drag;
        private int _dragY, _dragPos;

        public SlimScrollBar(Control target, float scale)
        {
            _target = target;
            k = scale;
            BackColor = Ui.Card;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        }

        private int S(float v) { return (int)Math.Round(v * k); }

        private bool Active { get { return _page > 0 && _max - _min + 1 > _page; } }

        /// <summary>Stand des Ziels übernehmen; nur bei Änderung neu zeichnen.</summary>
        public void Sync()
        {
            int min = 0, max = 0, page = 0, pos = 0;
            if (_target.IsHandleCreated && !_target.IsDisposed)
            {
                var si = new SCROLLINFO { cbSize = (uint)Marshal.SizeOf(typeof(SCROLLINFO)), fMask = 0x17 }; // SIF_ALL
                if (GetScrollInfo(_target.Handle, 1, ref si)) { min = si.nMin; max = si.nMax; page = (int)si.nPage; pos = si.nPos; }
                var sc = _target as ScrollableControl;
                if (sc != null && !sc.VerticalScroll.Visible) page = 0; // Panel ohne Bildlauf: Windows lässt alte Werte stehen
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
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var r = Thumb;
            using (var path = Ui.Rounded(new RectangleF(r.X, r.Y, r.Width, r.Height), r.Width / 2f))
            using (var b = new SolidBrush(_hover || _drag ? Ui.Muted : Color.FromArgb(160, Ui.Muted)))
                g.FillPath(b, path);
        }

        private void ScrollTo(int target)
        {
            if (!Active || !_target.IsHandleCreated) return;
            target = Math.Max(_min, Math.Min(target, _max - _page + 1));
            if (target == _pos) return;
            var list = _target as ListView;
            if (list != null)
            {
                if (list.Items.Count == 0) return;
                int row;
                try { row = list.GetItemRect(0).Height; }
                catch (ArgumentException) { return; }
                SendMessage(list.Handle, 0x1014, IntPtr.Zero, (IntPtr)((target - _pos) * row)); // LVM_SCROLL (Pixel)
            }
            else
            {
                var sc = _target as ScrollableControl;
                if (sc == null) return;
                sc.AutoScrollPosition = new Point(-sc.AutoScrollPosition.X, target);
            }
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
            if (!_target.IsHandleCreated) return;
            // wie über der Liste: das Ziel scrollt mit seiner eigenen Schrittweite
            Point screen = PointToScreen(e.Location);
            long wParam = ((long)(short)e.Delta) << 16;
            long lParam = ((screen.Y & 0xFFFF) << 16) | (screen.X & 0xFFFF);
            SendMessage(_target.Handle, 0x20A, (IntPtr)wParam, (IntPtr)lParam);
            Sync();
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

    /// <summary>
    /// Rahmen für eine scrollende Liste (FlowLayoutPanel mit AutoScroll) mit der schmalen Bildlaufleiste (ab 1.127):
    /// Die Liste ist um die Breite der Windows-Leiste breiter als ihr sichtbarer Ausschnitt, deren Leiste liegt also
    /// außerhalb; rechts steht SlimScrollBar. Die Zeilenbreite richtet sich nach VisibleWidth (nicht nach der
    /// Client-Breite der Liste, die ohne Bildlauf um die Breite der Windows-Leiste größer ist).
    /// </summary>
    internal sealed class SlimScrollHost : Panel
    {
        public readonly ScrollableControl Inner;
        public readonly SlimScrollBar Bar;
        private readonly Watch _watch;

        public SlimScrollHost(ScrollableControl inner, float scale, int barWidth)
        {
            Inner = inner;
            BackColor = inner.BackColor;
            inner.Dock = DockStyle.None;
            Bar = new SlimScrollBar(inner, scale) { Dock = DockStyle.Right, Width = barWidth, BackColor = inner.BackColor };
            Controls.Add(inner);
            Controls.Add(Bar);
            Bar.BringToFront();
            Resize += (s, e) => Place();
            inner.Layout += (s, e) => Bar.Sync();
            inner.Scroll += (s, e) => Bar.Sync();
            inner.ClientSizeChanged += (s, e) => Bar.Sync();
            _watch = new Watch(Bar);
            inner.HandleCreated += (s, e) => { _watch.AssignHandle(inner.Handle); Bar.Sync(); };
            inner.HandleDestroyed += (s, e) => _watch.ReleaseHandle();
            if (inner.IsHandleCreated) _watch.AssignHandle(inner.Handle);
        }

        /// <summary>Sichtbare Breite der Liste (ohne die schmale Leiste).</summary>
        public int VisibleWidth { get { return Math.Max(0, ClientSize.Width - Bar.Width); } }

        private void Place()
        {
            var r = new Rectangle(0, 0, VisibleWidth + SystemInformation.VerticalScrollBarWidth, ClientSize.Height);
            if (Inner.Bounds != r) Inner.Bounds = r;
            Bar.Sync();
        }

        /// <summary>Meldet Bildlauf, Mausrad und Neuzeichnen der Liste an die Leiste.</summary>
        private sealed class Watch : NativeWindow
        {
            private readonly SlimScrollBar _bar;
            public Watch(SlimScrollBar bar) { _bar = bar; }

            protected override void WndProc(ref Message m)
            {
                base.WndProc(ref m);
                // WM_VSCROLL, WM_MOUSEWHEEL, WM_PAINT, WM_SIZE
                if (m.Msg == 0x115 || m.Msg == 0x20A || m.Msg == 0x0F || m.Msg == 0x05) _bar.Sync();
            }
        }
    }
}
