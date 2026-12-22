// Wake on LAN – Programmstart, Kommandozeile und Verknüpfungen
// Copyright (C) 2026 Günther Schoder · https://www.westmc002.de
// Lizenz: GNU General Public License v3.0 oder später (siehe LICENSE)
// SPDX-License-Identifier: GPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;

[assembly: AssemblyTitle("Wake on LAN")]
[assembly: AssemblyProduct("Wake on LAN")]
// Version (Haupt.Neben.Jahr.MonatTag) erzeugt Erstellen.bat in VersionInfo.cs (AppInfo.Version)
[assembly: AssemblyDescription("Wake on LAN")]
[assembly: AssemblyCopyright("© 2026 Günther Schoder")]

namespace WakeOnLan
{
    internal static class Program
    {
        /// <summary>Signal "Fenster zeigen" an das laufende Programm (zweiter Start, z. B. aus dem Startmenü).</summary>
        public static EventWaitHandle ShowSignal;
        private static Mutex _instance;

        [STAThread]
        private static int Main(string[] args)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            // Screenshots mit Beispieldaten (hell und dunkel) für GitHub, z. B. aus der Erstellen.bat
            if (args.Length > 0 && string.Equals(args[0], "--screenshots", StringComparison.OrdinalIgnoreCase))
            {
                string outDir = args.Length > 1 ? args[1] : Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Screenshots");
                L.Set("de"); // Screenshots für GitHub immer deutsch
                return Demo.RunScreenshots(outDir) ? 0 : 1;
            }

            // Neustart durch das Update-Skript: wie ein normaler Start, das Fenster meldet das Ergebnis.
            // "--nach-update [<Kennung>] [/tray]": Kennung des Versuchs (32 Hex-Zeichen, ab 1.73; das Ergebnis steht in
            // einer eigenen Datei je Versuch); /tray: war das Fenster vorher zu (automatisches Update), nur im Infobereich
            if (args.Length >= 1 && args.Length <= 3 && string.Equals(args[0], "--nach-update", StringComparison.OrdinalIgnoreCase))
            {
                MainForm.AfterUpdate = true;
                bool tray = false, ok = true;
                for (int i = 1; i < args.Length; i++)
                {
                    if (args[i].Equals("/tray", StringComparison.OrdinalIgnoreCase) || args[i].Equals("/hintergrund", StringComparison.OrdinalIgnoreCase)) tray = true;
                    else if (i == 1 && UpdateCheck.IsAttemptId(args[i])) MainForm.UpdateAttemptId = args[i];
                    else ok = false;
                }
                if (ok) args = tray ? new[] { "/hintergrund" } : new string[0];
                else MainForm.AfterUpdate = false;
            }

            // "--aktualisieren <Prozess-ID> <Kennung> [/tray]": Wake on LAN lief mit Administratorrechten und hat sich für das
            // Update mit normalen Rechten neu gestartet. Ab 1.118 nur mit bestätigtem Updateauftrag (UpdateCheck.AcceptRestart,
            // Named Pipe der alten Instanz) – hier vor der Einzelinstanz-Sperre, weil die alte Instanz sie bis zu ihrem Ende
            // hält. Danach nach dem bestätigten Ende genau dieser Instanz ohne weitere Rückfrage aktualisieren (löst nie einen
            // weiteren Neustart aus). Ohne Auftrag (z. B. von Hand gestartet) läuft Wake on LAN normal, ohne zu installieren.
            if (args.Length >= 1 && args.Length <= 4 && string.Equals(args[0], "--aktualisieren", StringComparison.OrdinalIgnoreCase))
            {
                int pid = 0;
                string token = null;
                int next = 1;
                if (args.Length >= 3 && int.TryParse(args[1], System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out pid)
                    && UpdateCheck.IsAttemptId(args[2])) { token = args[2]; next = 3; }
                bool tray = args.Length == next + 1 && args[next].Equals("/tray", StringComparison.OrdinalIgnoreCase);
                if (args.Length == next || tray)
                {
                    long oldStart;
                    string version, sha256;
                    string refused = UpdateCheck.AcceptRestart(pid, token, out oldStart, out version, out sha256);
                    if (refused == null)
                    {
                        MainForm.InstallNow = true;
                        MainForm.InstallNowWaitFor = pid;
                        MainForm.InstallNowStart = oldStart;
                        MainForm.ApprovedVersion = version;
                        MainForm.ApprovedSha256 = sha256;
                    }
                    else History.Add("Wake on LAN", L.De("Start mit „--aktualisieren“ ohne Updateauftrag – nicht installiert: {0}", refused));
                    args = tray ? new[] { "/hintergrund" } : new string[0];
                }
            }

            // "--neustart": nach dem Wechsel der Sprache – wie ein normaler Start, wartet aber auf das Ende der alten Instanz
            if (args.Length == 1 && string.Equals(args[0], "--neustart", StringComparison.OrdinalIgnoreCase))
            {
                MainForm.Relaunch = true;
                args = new string[0];
            }

            var store = new DeviceStore();

            // Autostart: nur im Infobereich starten (Steuerung per Handy)
            bool background = args.Length == 1 && Schedules.IsBackgroundSwitch(args[0]);

            // Kommandozeile: "Wake on LAN.exe" <Gerät> [<Gerät> ...] bzw. /alle – ohne Fenster
            if (args.Length > 0 && !background) return CommandLine.Run(store, args);

            // Nur ein Fenster: läuft das Programm schon (auch versteckt im Infobereich), wird es nach vorne geholt
            // Hält eine Instanz mit Administratorrechten die Sperre (z. B. kurz vor ihrem Ende nach „--aktualisieren“ oder
            // ein normaler Start neben einer erhöhten Instanz), darf eine normale Instanz sie nicht öffnen
            // (UnauthorizedAccessException). Bei einem Neustart dann bis zu 10 s alle 200 ms erneut versuchen, sonst still
            // beenden (Vorbild WindowGrid 1.73).
            bool restart = MainForm.AfterUpdate || MainForm.InstallNow || MainForm.Relaunch;
            bool first = false;
            DateTime until = DateTime.UtcNow.AddSeconds(10);
            while (true)
            {
                try { _instance = new Mutex(true, "Local\\WakeOnLan.Fenster", out first); break; }
                catch (UnauthorizedAccessException)
                {
                    if (!restart || DateTime.UtcNow >= until) break;
                    Thread.Sleep(200);
                }
            }
            if (_instance == null)
            {
                if (restart) History.Add("Wake on LAN", "Wake on LAN wurde nicht gestartet, weil die alte Instanz mit Administratorrechten noch läuft.");
                return 0;
            }
            if (!first && restart)
            {
                // Neustart nach dem Update bzw. für das Update: kurz warten, bis die alte Instanz ganz beendet ist (Einzelinstanz-Mutex)
                try { first = _instance.WaitOne(15000); }
                catch (AbandonedMutexException) { first = true; }
            }
            try { ShowSignal = new EventWaitHandle(false, EventResetMode.AutoReset, "Local\\WakeOnLan.Zeigen"); } catch { }
            if (!first)
            {
                if (!background && ShowSignal != null)
                {
                    AllowSetForegroundWindow(-1); // das laufende Programm darf sein Fenster nach vorne holen
                    ShowSignal.Set();
                }
                return 0;
            }
            if (!background && ActivateRunning()) return 0; // ältere Version ohne Signal
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
            Application.ThreadException += (s, e) => ShowCrash(e.Exception, store);
            AppDomain.CurrentDomain.UnhandledException += (s, e) => ShowCrash(e.ExceptionObject as Exception, store);
            try
            {
                store.Load();
            }
            catch (Exception ex)
            {
                History.Add("Wake on LAN", L.De("Geräteliste nicht gelesen: {0}", ex.Message));
                if (!AskLoadProblem(store, ex.Message)) return 1;
            }
            L.Set(store.Language); // Sprache der Oberfläche (Automatisch oder Code einer Sprache)
            Application.Run(new MainForm(store, false, background));
            GC.KeepAlive(_instance);
            return 0;
        }

        /// <summary>
        /// Geräteliste nicht lesbar: neu beginnen (alte Datei bleibt als Kopie), ohne Speichern weiter (Vorauswahl) oder beenden.
        /// false = beenden.
        /// </summary>
        private static bool AskLoadProblem(DeviceStore store, string reason)
        {
            string text = L.T("Die Geräteliste konnte nicht gelesen werden:") + "\r\n" + store.FilePath + "\r\n\r\n" + reason + "\r\n\r\n" +
                L.T("Neu beginnen: Start mit einer leeren Liste und Standardeinstellungen. Die alte Datei bleibt als Kopie im selben Ordner.\r\nOhne Speichern weiter: Bis zum Neustart wird nichts gespeichert, die Datei bleibt unverändert.");
            while (true)
            {
                var answer = MessageBox.Choose(text, MessageBoxIcon.Warning, L.T("Neu beginnen"), L.T("Ohne Speichern weiter"), L.T("Beenden"));
                if (answer == DialogResult.Abort) return false;
                if (answer != DialogResult.Retry) return true;
                try
                {
                    string copy = store.StartOver();
                    History.Add("Wake on LAN", L.De("Geräteliste neu begonnen, alte Datei: {0}", copy));
                    return true;
                }
                catch (Exception ex)
                {
                    MessageBox.Show(L.T("Die alte Datei konnte nicht umbenannt werden:") + "\r\n\r\n" + ex.Message, Ui.AppName, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
            }
        }

        /// <summary>Unerwarteter Fehler: Details nach Fehler.log im Ordner der Geräteliste schreiben und kurz melden.</summary>
        private static void ShowCrash(Exception ex, DeviceStore store)
        {
            string log = Path.Combine(store.Folder, "Fehler.log");
            try
            {
                SafeFile.Append(log, DateTime.Now.ToString("dd.MM.yyyy HH:mm:ss") + "  Version " + AppInfo.Version + "\r\n" +
                    (ex == null ? "Unbekannter Fehler" : ex.ToString()) + "\r\n\r\n", 1024 * 1024, "Fehler.alt.log");
            }
            catch { }
            try
            {
                MessageBox.Show(L.F("Unerwarteter Fehler: {0}\r\n\r\nEinzelheiten stehen in\r\n{1}", ex == null ? L.T("unbekannt") : ex.Message, log),
                    Ui.AppName, MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            catch { }
        }

        [DllImport("user32.dll")]
        private static extern bool SetForegroundWindow(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

        [DllImport("user32.dll")]
        private static extern bool IsIconic(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern bool AllowSetForegroundWindow(int processId);

        /// <summary>Läuft das Fenster schon, wird es nach vorne geholt statt ein zweites zu öffnen.</summary>
        private static bool ActivateRunning()
        {
            try
            {
                var me = Process.GetCurrentProcess();
                foreach (var p in Process.GetProcessesByName(me.ProcessName))
                {
                    if (p.Id == me.Id || p.MainWindowHandle == IntPtr.Zero) continue;
                    if (IsIconic(p.MainWindowHandle)) ShowWindow(p.MainWindowHandle, 9); // SW_RESTORE
                    SetForegroundWindow(p.MainWindowHandle);
                    return true;
                }
            }
            catch { }
            return false;
        }
    }

    /// <summary>Wecken über die Kommandozeile, z. B. für Verknüpfungen und Skripte.</summary>
    internal static class CommandLine
    {
        public static string Help { get { return L.T("Aufruf:\r\n  \"Wake on LAN.exe\"                  Fenster öffnen\r\n  \"Wake on LAN.exe\" <Gerät> [...]    Geräte wecken (Name wie in der Liste)\r\n  \"Wake on LAN.exe\" /alle            alle Geräte von „Alle wecken“\r\n  \"Wake on LAN.exe\" \"/gruppe:<Name>\"  alle Geräte einer Gruppe\r\n  \"Wake on LAN.exe\" /herunterfahren <Gerät> bzw. \"/gruppe:<Name>\"\r\n                                     herunterfahren statt wecken, ohne Rückfrage\r\n  \"Wake on LAN.exe\" /hintergrund     nur im Infobereich starten (Steuerung per Handy)\r\n\r\nBeim Wecken über die Kommandozeile öffnet sich kein Fenster. Eine Windows-\r\nBenachrichtigung meldet, wenn die Geräte online sind (abschaltbar im Fenster\r\nunter „Einstellungen“). Exit-Code: 0 = in Ordnung, 1 = Fehler.\r\nDie englischen Parameter (/all, /group:, /shutdown, /background) gehen ebenso."); } }

        private static bool IsShutdownSwitch(string a)
        {
            return Schedules.IsShutdownSwitch(a);
        }

        public static int Run(DeviceStore store, string[] args)
        {
            try { L.Set(new DeviceStore().LoadLanguage()); } catch { }
            if (args.Any(a => a == "/?" || a == "-?" || a.Equals("/hilfe", StringComparison.OrdinalIgnoreCase) || a.Equals("/help", StringComparison.OrdinalIgnoreCase) || a.Equals("--help", StringComparison.OrdinalIgnoreCase)))
            {
                MessageBox.Show(Help, Ui.AppName, MessageBoxButtons.OK, MessageBoxIcon.Information);
                return 0;
            }
            try { store.Load(); }
            catch (Exception ex)
            {
                History.Add("Wake on LAN", L.De("Geräteliste nicht gelesen: {0}", ex.Message));
                MessageBox.Show(L.T("Die Geräteliste konnte nicht gelesen werden:") + "\r\n" + store.FilePath + "\r\n\r\n" + ex.Message, Ui.AppName, MessageBoxButtons.OK, MessageBoxIcon.Error);
                return 1;
            }

            var devices = new List<Device>();
            var errors = new List<string>();
            // "/herunterfahren" (auch aus Zeitplänen): die genannten Geräte bzw. Gruppen herunterfahren statt wecken
            bool shutdown = args.Any(IsShutdownSwitch);
            foreach (string a in args)
            {
                if (IsShutdownSwitch(a)) continue;
                if (shutdown && Schedules.IsAllSwitch(a))
                {
                    errors.Add(L.T("Herunterfahren geht nur für einzelne Geräte oder Gruppen, nicht mit /alle"));
                    continue;
                }
                if (Schedules.IsAllSwitch(a))
                {
                    foreach (var d in store.Devices.Where(x => x.InAll)) if (!devices.Contains(d)) devices.Add(d);
                    continue;
                }
                if (Schedules.GroupSwitch(a) != null)
                {
                    string group = Schedules.GroupSwitch(a);
                    var members = store.Devices.Where(x => group.Length > 0 && Device.SameGroup(x.Group, group)).ToList();
                    if (members.Count == 0) errors.Add(L.F("Gruppe „{0}“: keine Geräte", group));
                    foreach (var m in members) if (!devices.Contains(m)) devices.Add(m);
                    continue;
                }
                var dev = store.Find(a.Trim());
                if (dev == null) errors.Add(L.F("„{0}“: Gerät nicht in der Liste", a));
                else if (!devices.Contains(dev)) devices.Add(dev);
            }

            if (shutdown)
            {
                // Geräte ohne eingerichtetes Herunterfahren auslassen und melden
                foreach (var d in devices.Where(x => !x.AllowShutdown && !x.UseIpmi).ToList())
                {
                    devices.Remove(d);
                    errors.Add(L.F("{0}: Herunterfahren ist nicht eingerichtet", d.Name));
                }
            }

            // alle gleichzeitig wecken (Anstoßen und IPMI warten auf Antworten)
            var results = new WakeResult[devices.Count];
            var threads = new List<Thread>();
            for (int i = 0; i < devices.Count; i++)
            {
                int n = i;
                var t = new Thread(() =>
                {
                    try
                    {
                        var copy = devices[n].Clone();
                        // wie "Gruppe herunterfahren" im Fenster: IPMI-Geräte über IPMI, die anderen über Windows
                        results[n] = !shutdown ? Waker.Wake(copy) : copy.UseIpmi ? Waker.ShutdownIpmi(copy) : Waker.ShutdownWindows(copy, false);
                    }
                    catch (Exception ex) { results[n] = new WakeResult(); results[n].Fail(ex.Message); }
                }) { IsBackground = true };
                threads.Add(t);
                t.Start();
            }
            foreach (var t in threads) t.Join();
            bool changed = false;
            for (int i = 0; i < devices.Count; i++)
            {
                if (results[i].FoundIp != null && results[i].FoundIp != devices[i].LastIp) { devices[i].LastIp = results[i].FoundIp; changed = true; }
                History.Add(devices[i].Name, L.De("{0} (Kommandozeile)", shutdown ? (results[i].Ok ? results[i].MessageDe : L.De("Fehler: {0}", results[i].MessageDe)) : L.De(results[i].Ok ? "geweckt: {0}" : "Fehler beim Wecken: {0}", results[i].MessageDe)));
                if (!results[i].Ok) errors.Add(devices[i].Name + ": " + results[i].Message);
            }
            if (changed) { try { store.Save(); } catch { } }

            if (errors.Count > 0 && devices.Count == 0 && store.Devices.Count == 0)
                errors.Add(L.T("Die Geräteliste ist leer. Bitte zuerst im Fenster Geräte anlegen."));

            // Benachrichtigungen: Fehler sofort, danach warten, bis die Geräte online sind (höchstens 3 Minuten)
            var waitFor = new List<Device>();
            for (int i = 0; i < devices.Count; i++)
                if (!shutdown && results[i].Ok && devices[i].HasStatusTarget) waitFor.Add(devices[i]);
            if (!store.Notify && errors.Count == 0) return 0;
            if (!store.Notify) waitFor.Clear();
            string doneText = !shutdown ? null : devices.Count == 1 ? L.F("{0} fährt herunter.", devices[0].Name) : L.F("{0} Geräte fahren herunter.", devices.Count);
            using (var waiter = new CliWaiter(store, waitFor, errors, devices.Count, doneText))
                Application.Run(waiter);
            return errors.Count == 0 ? 0 : 1;
        }
    }

    /// <summary>
    /// Nach dem Wecken über die Kommandozeile: kurzes Symbol im Infobereich mit Windows-Benachrichtigungen
    /// ("Wecke 3 Geräte …", "Büro-PC ist online (nach 42 s)"), endet von selbst.
    /// </summary>
    internal sealed class CliWaiter : ApplicationContext
    {
        private const int TimeoutSeconds = 180;
        private readonly DeviceStore _store;
        private readonly List<Device> _pending;
        private readonly Notifier _notifier = new Notifier();
        private readonly System.Windows.Forms.Timer _timer = new System.Windows.Forms.Timer { Interval = 3000 };
        private readonly DateTime _start = DateTime.Now;
        private readonly HashSet<Device> _checking = new HashSet<Device>();
        private bool _changed;
        private int _ticks;

        public CliWaiter(DeviceStore store, List<Device> waitFor, List<string> errors, int total, string doneText = null)
        {
            _store = store;
            _pending = new List<Device>(waitFor);
            if (errors.Count > 0)
                _notifier.Show(Ui.AppName + " – " + L.T("Fehler"), string.Join("\n", errors.Take(4)), ToolTipIcon.Warning);
            else if (_pending.Count > 0)
                _notifier.Show(Ui.AppName, _pending.Count == 1 ? L.F("Wecke {0} …", _pending[0].Name) : L.F("Wecke {0} Geräte …", total), ToolTipIcon.Info);
            else
                _notifier.Show(Ui.AppName, doneText ?? (total == 1 ? L.T("Gerät geweckt.") : L.F("{0} Geräte geweckt.", total)), ToolTipIcon.Info);
            _notifier.Clicked += (s, e) => OpenWindow();
            _notifier.BalloonClicked += (s, e) => OpenWindow();
            _timer.Tick += (s, e) => Tick();
            _timer.Start();
        }

        private void Tick()
        {
            _ticks++;
            int elapsed = (int)(DateTime.Now - _start).TotalSeconds;
            if (_pending.Count == 0)
            {
                // Fehlermeldung bzw. letzte Meldung noch kurz stehen lassen
                if (_ticks >= 4) Finish();
                return;
            }
            if (elapsed > TimeoutSeconds)
            {
                string names = string.Join(", ", _pending.Select(d => d.Name));
                _notifier.Show(Ui.AppName, L.F(_pending.Count == 1 ? "{0} antwortet nach {1} Minuten nicht." : "{0} antworten nach {1} Minuten nicht.", names, TimeoutSeconds / 60), ToolTipIcon.Warning);
                foreach (var d in _pending) History.Add(d.Name, L.De("nach {0} Minuten nicht erreicht", TimeoutSeconds / 60));
                _pending.Clear();
                _ticks = 0;
                return;
            }
            foreach (var d in _pending.ToList())
            {
                if (_checking.Contains(d)) continue;
                _checking.Add(d);
                var device = d;
                var copy = d.Clone();
                ThreadPool.QueueUserWorkItem(_ =>
                {
                    StatusResult r;
                    try { r = Waker.Check(copy); } catch { r = new StatusResult { State = DeviceState.Error }; }
                    try { _timerOwner.BeginInvoke(new Action(() => Done(device, r))); } catch { }
                });
            }
        }

        // Fenster-Handle zum Zurückkehren in den UI-Thread
        private readonly Control _timerOwner = CreateOwner();

        private static Control CreateOwner()
        {
            var c = new Control();
            c.CreateControl();
            var h = c.Handle; // Handle erzwingen
            return c;
        }

        private void Done(Device d, StatusResult r)
        {
            _checking.Remove(d);
            if (r.FoundIp != null && r.FoundIp != d.LastIp) { d.LastIp = r.FoundIp; _changed = true; }
            if (r.State != DeviceState.Online || !_pending.Contains(d)) return;
            _pending.Remove(d);
            d.LastOnline = DateTime.Now;
            _changed = true;
            int sec = (int)(DateTime.Now - _start).TotalSeconds;
            _notifier.Show(Ui.AppName, L.F("{0} ist online (nach {1} s).", d.Name, sec), ToolTipIcon.Info);
            History.Add(d.Name, L.De("online nach {0} s", sec));
            _ticks = 0;
        }

        private void OpenWindow()
        {
            try { Process.Start(new ProcessStartInfo(Application.ExecutablePath) { UseShellExecute = true }); } catch { }
        }

        private void Finish()
        {
            _timer.Stop();
            if (_changed) { try { _store.Save(); } catch { } }
            ExitThread();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _timer.Dispose();
                _notifier.Dispose();
                _timerOwner.Dispose();
            }
            base.Dispose(disposing);
        }
    }

    /// <summary>Verknüpfungen (.lnk) über WScript.Shell, ohne zusätzliche Verweise.</summary>
    internal static class Shortcut
    {
        public static string CreateOnDesktop(string title, string arguments)
        {
            string desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
            foreach (char c in Path.GetInvalidFileNameChars()) title = title.Replace(c, '_');
            string path = Path.Combine(desktop, title + ".lnk");
            Type shellType = Type.GetTypeFromProgID("WScript.Shell");
            if (shellType == null) throw new InvalidOperationException(L.T("WScript.Shell ist nicht verfügbar."));
            object shell = Activator.CreateInstance(shellType);
            object link = null;
            try
            {
                link = shellType.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, shell, new object[] { path });
                Type t = link.GetType();
                t.InvokeMember("TargetPath", BindingFlags.SetProperty, null, link, new object[] { Application.ExecutablePath });
                t.InvokeMember("Arguments", BindingFlags.SetProperty, null, link, new object[] { arguments });
                t.InvokeMember("WorkingDirectory", BindingFlags.SetProperty, null, link, new object[] { Application.StartupPath });
                t.InvokeMember("IconLocation", BindingFlags.SetProperty, null, link, new object[] { Application.ExecutablePath + ",0" });
                t.InvokeMember("Description", BindingFlags.SetProperty, null, link, new object[] { title });
                t.InvokeMember("Save", BindingFlags.InvokeMethod, null, link, null);
            }
            finally
            {
                if (link != null) Marshal.ReleaseComObject(link);
                Marshal.ReleaseComObject(shell);
            }
            return path;
        }
    }
}
