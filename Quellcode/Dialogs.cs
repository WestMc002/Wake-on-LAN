// Wake on LAN – Meldungen und Rückfragen im Programmdesign
// Copyright (C) 2026 Günther Schoder · https://www.westmc002.de
// Lizenz: GNU General Public License v3.0 oder später (siehe LICENSE)
// SPDX-License-Identifier: GPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace WakeOnLan
{
    /// <summary>
    /// Ersatz für System.Windows.Forms.MessageBox mit denselben Show-Überladungen (globale Vorgabe "Dialogfenster"):
    /// Im Namensraum WakeOnLan hat diese Klasse Vorrang, der vorhandene Code nutzt so automatisch das eigene Fenster.
    /// </summary>
    internal static class MessageBox
    {
        public static DialogResult Show(string text) { return Show(null, text, Ui.AppName, MessageBoxButtons.OK, MessageBoxIcon.None, MessageBoxDefaultButton.Button1); }
        public static DialogResult Show(string text, string caption) { return Show(null, text, caption, MessageBoxButtons.OK, MessageBoxIcon.None, MessageBoxDefaultButton.Button1); }
        public static DialogResult Show(string text, string caption, MessageBoxButtons buttons) { return Show(null, text, caption, buttons, MessageBoxIcon.None, MessageBoxDefaultButton.Button1); }
        public static DialogResult Show(string text, string caption, MessageBoxButtons buttons, MessageBoxIcon icon) { return Show(null, text, caption, buttons, icon, MessageBoxDefaultButton.Button1); }
        public static DialogResult Show(string text, string caption, MessageBoxButtons buttons, MessageBoxIcon icon, MessageBoxDefaultButton def) { return Show(null, text, caption, buttons, icon, def); }
        public static DialogResult Show(IWin32Window owner, string text) { return Show(owner, text, Ui.AppName, MessageBoxButtons.OK, MessageBoxIcon.None, MessageBoxDefaultButton.Button1); }
        public static DialogResult Show(IWin32Window owner, string text, string caption) { return Show(owner, text, caption, MessageBoxButtons.OK, MessageBoxIcon.None, MessageBoxDefaultButton.Button1); }
        public static DialogResult Show(IWin32Window owner, string text, string caption, MessageBoxButtons buttons) { return Show(owner, text, caption, buttons, MessageBoxIcon.None, MessageBoxDefaultButton.Button1); }
        public static DialogResult Show(IWin32Window owner, string text, string caption, MessageBoxButtons buttons, MessageBoxIcon icon) { return Show(owner, text, caption, buttons, icon, MessageBoxDefaultButton.Button1); }

        public static DialogResult Show(IWin32Window owner, string text, string caption, MessageBoxButtons buttons, MessageBoxIcon icon, MessageBoxDefaultButton def)
        {
            try
            {
                using (var d = new MsgDialog(text, buttons, icon, def, null))
                    return d.ShowDialog(OwnerFor(owner));
            }
            catch (Exception)
            {
                // Rückfall nur, wenn das eigene Fenster nicht aufgebaut werden kann (z. B. sehr früh beim Start)
                return System.Windows.Forms.MessageBox.Show(owner, text, Ui.AppName, buttons, icon, def);
            }
        }

        /// <summary>Drei Knöpfe mit eigenen Texten: Retry, Ignore (Vorauswahl, auch Esc und X) und Abort.</summary>
        public static DialogResult Choose(string text, MessageBoxIcon icon, string retry, string ignore, string abort)
        {
            var custom = new List<KeyValuePair<string, DialogResult>>
            {
                new KeyValuePair<string, DialogResult>(retry, DialogResult.Retry),
                new KeyValuePair<string, DialogResult>(ignore, DialogResult.Ignore),
                new KeyValuePair<string, DialogResult>(abort, DialogResult.Abort)
            };
            using (var d = new MsgDialog(text, MessageBoxButtons.AbortRetryIgnore, icon, MessageBoxDefaultButton.Button2, null, custom))
            {
                if (OwnerFor(null) == null) { d.ShowInTaskbar = true; d.StartPosition = FormStartPosition.CenterScreen; }
                return d.ShowDialog(OwnerFor(null));
            }
        }

        /// <summary>Ohne Owner das aktive Programmfenster (nur im selben Thread), sonst bildschirmmittig.</summary>
        private static IWin32Window OwnerFor(IWin32Window owner)
        {
            if (owner != null) return owner;
            var active = Form.ActiveForm;
            if (active != null && !active.InvokeRequired && active.Visible) return active;
            return null;
        }
    }

    /// <summary>Das eigentliche Meldungsfenster: Symbol links, Text, Knöpfe rechts unten, optional ein Kästchen.</summary>
    internal sealed class MsgDialog : FixedForm
    {
        private readonly float k;
        private readonly MessageBoxIcon _icon;
        private readonly MessageBoxButtons _buttons;
        private readonly ModernCheck _check;
        private readonly bool _custom;
        private bool _pressed;

        /// <summary>Zustand des Kästchens (z. B. "Nicht mehr fragen").</summary>
        public bool Checked { get { return _check != null && _check.Checked; } }

        public MsgDialog(string text, MessageBoxButtons buttons, MessageBoxIcon icon, MessageBoxDefaultButton def, string checkText,
                         List<KeyValuePair<string, DialogResult>> custom = null)
        {
            _custom = custom != null;
            _icon = icon;
            _buttons = buttons;
            Theme.Refresh();
            Text = Ui.AppName; // Fenstertitel = Programmname
            Icon = Ui.WindowIcon();
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            BackColor = Ui.Back;
            Font = new Font("Segoe UI", 9.5f);
            using (var g = CreateGraphics()) k = g.DpiX / 96f;

            int pad = S(24), iconSize = S(32), gap = S(16);
            text = (text ?? "").Replace("\r\n", "\n").Replace("\n", "\r\n");

            // Knöpfe wie bei Windows: Ja | Nein | Abbrechen bzw. OK | Abbrechen, rechtsbündig (Lage weiter unten)
            var spec = custom ?? Spec(buttons);
            int index = def == MessageBoxDefaultButton.Button2 ? 1 : def == MessageBoxDefaultButton.Button3 ? 2 : 0;
            if (index >= spec.Count) index = 0;
            var list = new List<ModernButton>();
            for (int i = 0; i < spec.Count; i++)
            {
                var b = new ModernButton(spec[i].Key, '\0', i == index, k) { DialogResult = spec[i].Value, Margin = Padding.Empty };
                b.Click += (s, e) => _pressed = true;
                list.Add(b);
            }
            ModernButton.SameWidth(list.ToArray()); // 120 × 36, ohne Symbol, alle gleich breit

            // Breite nach Textlänge: mindestens 420, höchstens 600 (bei breiten Knöpfen so breit, dass alle Platz haben)
            int textX = pad + (HasIcon ? iconSize + gap : 0);
            int oneLine = TextRenderer.MeasureText(text, Font, new Size(int.MaxValue, 0), TextFormatFlags.NoPrefix).Width;
            int W = Math.Max(S(420), Math.Min(S(600), textX + oneLine + pad + S(4)));
            W = Math.Max(W, 2 * pad + list.Count * list[0].Width + (list.Count - 1) * S(8));
            int textW = W - textX - pad;
            int textH = TextRenderer.MeasureText(text, Font, new Size(textW, 0), TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl | TextFormatFlags.NoPrefix).Height;

            var label = new Label
            {
                Text = text,
                ForeColor = Ui.Text,
                BackColor = Ui.Back,
                AutoSize = false,
                UseMnemonic = false,
                Location = new Point(textX, pad + (HasIcon && textH < iconSize ? (iconSize - textH) / 2 : 0)),
                Size = new Size(textW, textH + S(2))
            };
            Controls.Add(label);
            int y = Math.Max(label.Bottom, HasIcon ? pad + iconSize : 0) + S(16);

            if (!string.IsNullOrEmpty(checkText))
            {
                _check = new ModernCheck(checkText, k) { Location = new Point(textX - S(2), y) };
                _check.Width = textW;
                Controls.Add(_check);
                y += _check.Height + S(12);
            }

            int x = W - pad;
            for (int i = list.Count - 1; i >= 0; i--)
            {
                x -= list[i].Width;
                list[i].Location = new Point(x, y);
                x -= S(8);
                Controls.Add(list[i]);
            }
            AcceptButton = list[index];
            CancelButton = CancelFor(list);
            ClientSize = new Size(W, y + list[0].Height + pad);
            Shown += (s, e) => list[index].Focus();
            Theme.Apply(this);
        }

        private int S(float v) { return (int)Math.Round(v * k); }

        private bool HasIcon { get { return _icon != MessageBoxIcon.None; } }

        private static List<KeyValuePair<string, DialogResult>> Spec(MessageBoxButtons buttons)
        {
            var l = new List<KeyValuePair<string, DialogResult>>();
            Action<string, DialogResult> add = (t, r) => l.Add(new KeyValuePair<string, DialogResult>(t, r));
            switch (buttons)
            {
                case MessageBoxButtons.OKCancel: add("OK", DialogResult.OK); add(L.T("Abbrechen"), DialogResult.Cancel); break;
                case MessageBoxButtons.YesNo: add(L.T("Ja"), DialogResult.Yes); add(L.T("Nein"), DialogResult.No); break;
                case MessageBoxButtons.YesNoCancel: add(L.T("Ja"), DialogResult.Yes); add(L.T("Nein"), DialogResult.No); add(L.T("Abbrechen"), DialogResult.Cancel); break;
                case MessageBoxButtons.RetryCancel: add(L.T("Wiederholen"), DialogResult.Retry); add(L.T("Abbrechen"), DialogResult.Cancel); break;
                case MessageBoxButtons.AbortRetryIgnore: add(L.T("Abbrechen", "Vorgang"), DialogResult.Abort); add(L.T("Wiederholen"), DialogResult.Retry); add(L.T("Ignorieren"), DialogResult.Ignore); break;
                default: add("OK", DialogResult.OK); break;
            }
            return l;
        }

        /// <summary>Esc bzw. X: bei Ja/Nein wie "Nein", bei OK wie "OK", sonst wie "Abbrechen".</summary>
        private IButtonControl CancelFor(List<ModernButton> list)
        {
            foreach (var b in list) if (b.DialogResult == DialogResult.Cancel) return b;
            if (_custom) return list[1];
            if (_buttons == MessageBoxButtons.YesNo) return list[1];
            if (_buttons == MessageBoxButtons.AbortRetryIgnore) return list[0];
            return list[0];
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            // X ohne Knopf: Ergebnis wie Esc
            if (!_pressed)
            {
                var c = CancelButton as Button;
                if (c != null) DialogResult = c.DialogResult;
            }
            base.OnFormClosing(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            if (!HasIcon) return;
            Color back;
            string sign;
            switch (_icon)
            {
                case MessageBoxIcon.Question: back = Ui.Primary; sign = "?"; break;          // auch MessageBoxIcon.Question
                case MessageBoxIcon.Warning: back = Theme.Dark ? Color.FromArgb(252, 160, 40) : Color.FromArgb(230, 126, 0); sign = "!"; break; // = Exclamation
                case MessageBoxIcon.Error: back = Theme.Dark ? Color.FromArgb(255, 99, 82) : Color.FromArgb(196, 43, 28); sign = "×"; break;     // = Hand, Stop
                default: back = Ui.Primary; sign = "i"; break;                                 // Information = Asterisk
            }
            int pad = S(24), size = S(32);
            var r = new Rectangle(pad, pad, size, size);
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var brush = new SolidBrush(back)) g.FillEllipse(brush, r);
            Color fore = back == Ui.Primary ? Ui.PrimaryText : Color.White;
            using (var font = new Font("Segoe UI Semibold", 13f))
                TextRenderer.DrawText(g, sign, font, r, fore, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine);
        }
    }
    /// <summary>
    /// Moderner Ordnerdialog von Windows (wie im Explorer, folgt hell/dunkel) statt der alten Baumansicht des
    /// FolderBrowserDialog. Rückfall auf den FolderBrowserDialog, falls der COM-Dialog nicht verfügbar ist.
    /// </summary>
    /// <summary>
    /// Vorschau vor dem Import einer Geräteliste (globale Vorgabe „Sicherung wiederherstellen“): alle Geräte mit Ziel und
    /// Einstellungen; IPMI und Herunterfahren werden hervorgehoben und nur mit eigenem Schalter übernommen (Standard aus).
    /// Vorauswahl ist „Abbrechen“.
    /// </summary>
    internal sealed class ImportPreview : FixedForm
    {
        private readonly float k;
        private readonly ModernCheck _replace, _risky;

        public bool Replace { get { return _replace != null && _replace.Checked; } }
        public bool TakeRisky { get { return _risky != null && _risky.Checked; } }

        public ImportPreview(string file, IList<Device> devices, Func<string, bool> exists)
        {
            Theme.Refresh();
            Text = Ui.AppName;
            Icon = Ui.WindowIcon();
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            BackColor = Ui.Back;
            Font = new Font("Segoe UI", 9.5f);
            using (var g = CreateGraphics()) k = g.DpiX / 96f;
            int pad = S(24), W = S(640), inner = W - 2 * pad;

            int existing = devices.Count(d => exists(d.Name));
            // vorhandene Geräte behalten ihre lokalen IPMI- und Herunterfahren-Einstellungen: nur neue zählen als riskant
            int risky = devices.Count(d => !exists(d.Name) && (d.UseIpmi || d.ShutdownUser.Length > 0));
            var intro = new Label
            {
                Text = L.F(devices.Count == 1 ? "{0} Gerät in „{1}“. Bitte vor dem Import prüfen.\r\nKennwörter werden nie übernommen." : "{0} Geräte in „{1}“. Bitte vor dem Import prüfen.\r\nKennwörter werden nie übernommen.", devices.Count, System.IO.Path.GetFileName(file)),
                ForeColor = Ui.Text,
                BackColor = Ui.Back,
                AutoSize = false,
                UseMnemonic = false,
                Location = new Point(pad, pad),
                Size = new Size(inner, S(44))
            };
            Controls.Add(intro);

            var sb = new System.Text.StringBuilder();
            foreach (var d in devices)
            {
                sb.Append(exists(d.Name) ? L.T("[vorhanden] ") : L.T("[neu] ")).Append(d.Name);
                if (d.Group.Length > 0) sb.Append(L.F("  (Gruppe {0})", d.Group));
                sb.Append("\r\n    " + L.T("Adresse:") + " ").Append(d.Host.Length > 0 ? d.Host : "–");
                if (d.Macs.Count > 0) sb.Append("  ·  MAC: ").Append(string.Join(", ", d.Macs));
                if (exists(d.Name))
                {
                    if (d.UseIpmi || d.ShutdownUser.Length > 0) sb.Append("\r\n    " + L.T("IPMI und Herunterfahren bleiben wie auf diesem PC"));
                }
                else
                {
                    if (d.UseIpmi) sb.Append("\r\n    ⚠ IPMI: ").Append(d.IpmiHost.Length > 0 ? d.IpmiHost : "–").Append(d.IpmiUser.Length > 0 ? L.F(" (Benutzer {0})", d.IpmiUser) : "");
                    if (d.ShutdownUser.Length > 0) sb.Append("\r\n    ⚠ " + L.F("Herunterfahren mit Benutzer {0}", d.ShutdownUser));
                }
                sb.Append("\r\n");
            }
            var list = new ModernTextBox(k, true, 14) { Location = new Point(pad, intro.Bottom + S(8)), Width = inner };
            list.Box.ReadOnly = true;
            list.Box.WordWrap = true;
            list.Text = sb.ToString();
            Controls.Add(list);
            int y = list.Bottom + S(12);

            if (existing > 0)
            {
                _replace = new ModernCheck(L.F(existing == 1 ? "{0} vorhandenes Gerät mit gleichem Namen ersetzen (sonst überspringen)" : "{0} vorhandene Geräte mit gleichem Namen ersetzen (sonst überspringen)", existing), k)
                { Location = new Point(pad - S(2), y), Width = inner };
                Controls.Add(_replace);
                y += _replace.Height + S(6);
            }
            if (risky > 0)
            {
                _risky = new ModernCheck(L.F(risky == 1 ? "IPMI- und Herunterfahren-Einstellungen übernehmen (⚠, {0} Gerät)" : "IPMI- und Herunterfahren-Einstellungen übernehmen (⚠, {0} Geräte)", risky), k)
                { Location = new Point(pad - S(2), y), Width = inner };
                Controls.Add(_risky);
                y += _risky.Height + S(6);
                var hint = new Label
                {
                    Text = L.T("Aus: Neue Geräte werden nur mit Wecken übernommen; IPMI und Herunterfahren bleiben aus."),
                    ForeColor = Ui.Muted, BackColor = Ui.Back, AutoSize = false, UseMnemonic = false,
                    Location = new Point(pad, y), Size = new Size(inner, S(20))
                };
                Controls.Add(hint);
                y = hint.Bottom;
            }
            y += S(16);

            var cancel = new ModernButton(L.T("Abbrechen"), '\0', true, k) { DialogResult = DialogResult.Cancel, Margin = Padding.Empty };
            var ok = new ModernButton(L.T("Importieren"), MenuHelper.Download, false, k) { DialogResult = DialogResult.OK, Margin = Padding.Empty };
            ModernButton.SameWidth(cancel, ok);
            foreach (var b in new[] { cancel, ok }) Controls.Add(b);
            cancel.Location = new Point(W - pad - cancel.Width, y);
            ok.Location = new Point(cancel.Left - S(10) - ok.Width, y);
            AcceptButton = cancel; // Vorauswahl „Abbrechen“
            CancelButton = cancel;
            ClientSize = new Size(W, y + cancel.Height + pad);
            Shown += (s, e) => cancel.Focus();
            Theme.Apply(this);
        }

        private int S(float v) { return (int)Math.Round(v * k); }
    }

    internal static class FolderPicker
    {
        public static string Pick(IWin32Window owner, string title, string initial = null)
        {
            try
            {
                var dlg = (IFileOpenDialog)new FileOpenDialogCom();
                try
                {
                    uint opts;
                    dlg.GetOptions(out opts);
                    dlg.SetOptions(opts | FOS_PICKFOLDERS | FOS_FORCEFILESYSTEM | FOS_PATHMUSTEXIST);
                    if (!string.IsNullOrEmpty(title)) dlg.SetTitle(title);
                    if (!string.IsNullOrEmpty(initial) && System.IO.Directory.Exists(initial))
                    {
                        IShellItem folder;
                        Guid iid = typeof(IShellItem).GUID;
                        if (SHCreateItemFromParsingName(initial, IntPtr.Zero, ref iid, out folder) == 0) dlg.SetFolder(folder);
                    }
                    int hr = dlg.Show(owner != null ? owner.Handle : IntPtr.Zero);
                    if (hr != 0) return null; // abgebrochen
                    IShellItem item;
                    dlg.GetResult(out item);
                    string path;
                    item.GetDisplayName(SIGDN_FILESYSPATH, out path);
                    return path;
                }
                finally { Marshal.ReleaseComObject(dlg); }
            }
            catch (COMException) { }
            catch (InvalidCastException) { }
            using (var old = new FolderBrowserDialog { Description = title, ShowNewFolderButton = false })
            {
                if (!string.IsNullOrEmpty(initial)) old.SelectedPath = initial;
                return old.ShowDialog(owner) == DialogResult.OK ? old.SelectedPath : null;
            }
        }

        private const uint FOS_PICKFOLDERS = 0x20, FOS_FORCEFILESYSTEM = 0x40, FOS_PATHMUSTEXIST = 0x800;
        private const uint SIGDN_FILESYSPATH = 0x80058000;

        [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = true)]
        private static extern int SHCreateItemFromParsingName(string path, IntPtr pbc, ref Guid riid, out IShellItem item);

        [ComImport, Guid("DC1C5A9C-E88A-4dde-A5A1-60F82A20AEF7")]
        private class FileOpenDialogCom { }

        [ComImport, Guid("d57c7288-d4ad-4768-be02-9d969532d960"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IFileOpenDialog
        {
            [PreserveSig] int Show(IntPtr parent);
            void SetFileTypes(uint count, IntPtr filters);
            void SetFileTypeIndex(uint index);
            void GetFileTypeIndex(out uint index);
            void Advise(IntPtr events, out uint cookie);
            void Unadvise(uint cookie);
            void SetOptions(uint options);
            void GetOptions(out uint options);
            void SetDefaultFolder(IShellItem item);
            void SetFolder(IShellItem item);
            void GetFolder(out IShellItem item);
            void GetCurrentSelection(out IShellItem item);
            void SetFileName([MarshalAs(UnmanagedType.LPWStr)] string name);
            void GetFileName([MarshalAs(UnmanagedType.LPWStr)] out string name);
            void SetTitle([MarshalAs(UnmanagedType.LPWStr)] string title);
            void SetOkButtonLabel([MarshalAs(UnmanagedType.LPWStr)] string text);
            void SetFileNameLabel([MarshalAs(UnmanagedType.LPWStr)] string label);
            void GetResult(out IShellItem item);
            void AddPlace(IShellItem item, int place);
            void SetDefaultExtension([MarshalAs(UnmanagedType.LPWStr)] string ext);
            void Close(int hr);
            void SetClientGuid(ref Guid guid);
            void ClearClientData();
            void SetFilter(IntPtr filter);
            void GetResults(out IntPtr items);
            void GetSelectedItems(out IntPtr items);
        }

        [ComImport, Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IShellItem
        {
            void BindToHandler(IntPtr pbc, ref Guid bhid, ref Guid riid, out IntPtr ppv);
            void GetParent(out IShellItem parent);
            void GetDisplayName(uint sigdn, [MarshalAs(UnmanagedType.LPWStr)] out string name);
            void GetAttributes(uint mask, out uint attributes);
            void Compare(IShellItem other, uint hint, out int order);
        }
    }

    /// <summary>Tooltip im Programmdesign: Kartenfarbe, feiner Rand, Text in Ui.Text – passend zu hell und dunkel.</summary>
    internal sealed class ModernToolTip : ToolTip
    {
        private static readonly Font TipFont = new Font("Segoe UI", 9f);
        // NoPadding: sonst legt Windows beim Messen links und rechts je 3–4 px dazu und der Rand wird größer als vorgegeben
        private const TextFormatFlags Flags = TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | TextFormatFlags.Left | TextFormatFlags.Top;
        private const int PadX = 8, PadY = 5; // Innenabstand × Skalierung

        public ModernToolTip()
        {
            OwnerDraw = true;
            AutoPopDelay = 15000; // statt 5 s, damit auch mehrzeilige Texte lesbar bleiben (verschwindet ohnehin, sobald die Maus weggeht)
            Popup += (s, e) =>
            {
                // mit einem Graphics messen, genau wie gezeichnet wird: ohne Gerätekontext rechnet MeasureText trotz
                // NoPadding den Windows-Zuschlag ein, und der Rand rechts wird größer als links
                float k;
                Size size;
                string text = GetToolTip(e.AssociatedControl) ?? "";
                using (var g = Graphics.FromHwnd(IntPtr.Zero))
                {
                    k = g.DpiX / 96f;
                    size = TextRenderer.MeasureText(g, text, TipFont, new Size((int)(400 * k), 0), Flags);
                }
                // 1 px Reserve in der Breite, damit beim Zeichnen nichts anders umbricht als beim Messen
                e.ToolTipSize = new Size(size.Width + 1 + 2 * (int)(PadX * k), size.Height + 2 * (int)(PadY * k));
            };
            Draw += (s, e) =>
            {
                float k = e.Graphics.DpiX / 96f;
                using (var back = new SolidBrush(Ui.Card)) e.Graphics.FillRectangle(back, e.Bounds);
                using (var pen = new Pen(Ui.Border)) e.Graphics.DrawRectangle(pen, 0, 0, e.Bounds.Width - 1, e.Bounds.Height - 1);
                var r = new Rectangle((int)(PadX * k), (int)(PadY * k), e.Bounds.Width - 2 * (int)(PadX * k), e.Bounds.Height - 2 * (int)(PadY * k));
                TextRenderer.DrawText(e.Graphics, e.ToolTipText, TipFont, r, Ui.Text, Flags);
            };
        }
    }
}
