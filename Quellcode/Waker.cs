// Wake on LAN – Wecken (Weckpaket, Anstoßen, IPMI) und Status prüfen
// Copyright (C) 2026 Günther Schoder · https://www.westmc002.de
// Lizenz: GNU General Public License v3.0 oder später (siehe LICENSE)
// SPDX-License-Identifier: GPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace WakeOnLan
{
    internal enum DeviceState { Unknown, Checking, Online, Offline, PowerOff, Error }

    internal sealed class WakeResult
    {
        public bool Ok = true;
        /// <summary>Über die MAC-Adresse gefundene IP (sonst null).</summary>
        public string FoundIp;
        /// <summary>Teilergebnisse in der eingestellten Sprache (Anzeige) und auf Deutsch (Verlauf).</summary>
        public readonly List<string> Parts = new List<string>();
        public readonly List<string> PartsDe = new List<string>();

        public string Message { get { return string.Join(" · ", Parts); } }
        /// <summary>Ergebnis auf Deutsch für den Verlauf.</summary>
        public string MessageDe { get { return string.Join(" · ", PartsDe); } }

        public void Add(string id, params object[] args)
        {
            Parts.Add(L.F(id, args));
            PartsDe.Add(L.De(id, args));
        }

        /// <summary>Fremder Text (z. B. Windows- oder ipmitool-Meldung) unverändert in beide Listen.</summary>
        public void AddRaw(string text)
        {
            Parts.Add(text);
            PartsDe.Add(text);
        }

        public void Fail(string id, params object[] args)
        {
            Ok = false;
            Add(id, args);
        }

        public void Fail(string text)
        {
            Ok = false;
            AddRaw(text);
        }
    }

    internal sealed class StatusResult
    {
        public DeviceState State;
        public string Info = "";
        /// <summary>Über die MAC-Adresse gefundene IP (sonst null).</summary>
        public string FoundIp;
    }

    internal static class Waker
    {
        private const int MagicPort = 9;
        private const int PortTimeoutMs = 3000;
        private const int PingTimeoutMs = 1500;
        private const int IpmiTimeoutMs = 20000;

        // ================================================================== Wecken

        /// <summary>Weckt ein Gerät mit allen eingestellten Arten. Läuft im Hintergrund (kein UI-Zugriff).</summary>
        public static WakeResult Wake(Device d)
        {
            var r = new WakeResult();
            // Adresse über die MAC suchen (für Anstoßen); nur die ARP-Tabelle, ohne Netzsuche – das Weckpaket braucht keine IP
            if (d.UsePort && d.CanFindIp)
            {
                string ip = Arp.FindIp(d.Macs, false);
                if (ip != null) { d.LastIp = ip; r.FoundIp = ip; }
            }
            if (d.UseMagic) SendMagic(d, r);
            if (d.UsePort) Nudge(d, r);
            if (d.UseIpmi) IpmiPowerOn(d, r);
            if (!d.UseMagic && !d.UsePort && !d.UseIpmi) r.Fail("keine Weck-Art eingestellt");
            return r;
        }

        /// <summary>Weckpaket: 6 × FF, dann 16 × die MAC-Adresse, per UDP-Broadcast über jede aktive Netzwerkkarte.</summary>
        private static void SendMagic(Device d, WakeResult r)
        {
            if (d.Macs.Count == 0) { r.Fail("keine MAC-Adresse"); return; }
            var targets = Targets();
            int adapters = 0;
            foreach (string mac in d.Macs)
            {
                byte[] packet = MagicPacket(mac);
                if (packet == null) { r.Fail("MAC {0} ungültig", mac); continue; }
                int sent = 0;
                foreach (var t in targets)
                {
                    try
                    {
                        using (var u = new UdpClient(new IPEndPoint(t.Local, 0)))
                        {
                            u.EnableBroadcast = true;
                            u.Send(packet, packet.Length, new IPEndPoint(t.Broadcast, MagicPort));
                            u.Send(packet, packet.Length, new IPEndPoint(IPAddress.Broadcast, MagicPort));
                            sent++;
                        }
                    }
                    catch { }
                }
                if (targets.Count == 0)
                {
                    // keine Netzwerkkarte erkannt: Windows entscheidet über den Weg
                    try
                    {
                        using (var u = new UdpClient())
                        {
                            u.EnableBroadcast = true;
                            u.Send(packet, packet.Length, new IPEndPoint(IPAddress.Broadcast, MagicPort));
                            sent++;
                        }
                    }
                    catch { }
                }
                // zusätzliche Zieladresse (z. B. Broadcast eines anderen Netzes)
                IPAddress extra;
                if (d.Broadcast.Length > 0 && IPAddress.TryParse(d.Broadcast, out extra))
                {
                    try
                    {
                        using (var u = new UdpClient())
                        {
                            u.EnableBroadcast = true;
                            u.Send(packet, packet.Length, new IPEndPoint(extra, MagicPort));
                            sent++;
                        }
                    }
                    catch { }
                }
                if (sent == 0) r.Fail("Weckpaket an {0} konnte nicht gesendet werden", mac);
                adapters = Math.Max(adapters, sent);
            }
            if (r.Ok)
            {
                int cards = Math.Max(1, targets.Count);
            if (d.Macs.Count == 1) r.Add(cards == 1 ? "Weckpaket gesendet ({0} Netzwerkkarte)" : "Weckpaket gesendet ({0} Netzwerkkarten)", cards);
            else r.Add(cards == 1 ? "{0} Weckpakete gesendet ({1} Netzwerkkarte)" : "{0} Weckpakete gesendet ({1} Netzwerkkarten)", d.Macs.Count, cards);
            }
        }

        internal static byte[] MagicPacket(string mac)
        {
            string n = Device.NormalizeMac(mac);
            if (n == null) return null;
            byte[] m = n.Split(':').Select(h => Convert.ToByte(h, 16)).ToArray();
            var p = new byte[6 + 16 * 6];
            for (int i = 0; i < 6; i++) p[i] = 0xFF;
            for (int i = 0; i < 16; i++) Buffer.BlockCopy(m, 0, p, 6 + i * 6, 6);
            return p;
        }

        private sealed class Target
        {
            public IPAddress Local;
            public IPAddress Broadcast;
        }

        /// <summary>Alle aktiven IPv4-Netzwerkkarten mit ihrer Broadcast-Adresse.</summary>
        private static List<Target> Targets()
        {
            var list = new List<Target>();
            try
            {
                foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (ni.OperationalStatus != OperationalStatus.Up) continue;
                    if (ni.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
                    foreach (var ua in ni.GetIPProperties().UnicastAddresses)
                    {
                        if (ua.Address.AddressFamily != AddressFamily.InterNetwork || ua.IPv4Mask == null) continue;
                        byte[] ip = ua.Address.GetAddressBytes();
                        byte[] mask = ua.IPv4Mask.GetAddressBytes();
                        if (ip[0] == 169 && ip[1] == 254) continue; // keine Adresse vom DHCP (APIPA)
                        var b = new byte[4];
                        for (int i = 0; i < 4; i++) b[i] = (byte)(ip[i] | ~mask[i]);
                        list.Add(new Target { Local = ua.Address, Broadcast = new IPAddress(b) });
                    }
                }
            }
            catch { }
            return list;
        }

        /// <summary>Anstoßen: Verbindungsversuch auf den Port (Standard 445). Weckt Netzwerkkarten, die auf Zugriffe reagieren.</summary>
        private static void Nudge(Device d, WakeResult r)
        {
            string host = d.CurrentHost;
            if (host.Length == 0) { r.Fail(d.AutoIp ? "Anstoßen: keine IP-Adresse (über die MAC nicht gefunden)" : "Anstoßen: keine IP-Adresse"); return; }
            bool answered;
            try
            {
                answered = TryConnect(host, d.Port, PortTimeoutMs);
            }
            catch (SocketException ex)
            {
                if (ex.SocketErrorCode == SocketError.HostNotFound || ex.SocketErrorCode == SocketError.NoData)
                {
                    r.Fail("Anstoßen: {0} nicht gefunden", host);
                    return;
                }
                answered = false;
            }
            r.Add(answered ? "Port {0} angestoßen (antwortet)" : "Port {0} angestoßen", d.Port);
        }

        internal static bool TryConnect(string host, int port, int timeoutMs)
        {
            IPAddress ip;
            if (!IPAddress.TryParse(host, out ip))
                ip = Dns.GetHostAddresses(host).FirstOrDefault(a => a.AddressFamily == AddressFamily.InterNetwork);
            if (ip == null) throw new SocketException((int)SocketError.HostNotFound);
            using (var c = new TcpClient(AddressFamily.InterNetwork))
            {
                var ar = c.BeginConnect(ip, port, null, null);
                if (!ar.AsyncWaitHandle.WaitOne(timeoutMs)) return false;
                try { c.EndConnect(ar); return true; }
                catch { return false; }
            }
        }

        /// <summary>IPMI: erst Status abfragen, bei "aus" einschalten.</summary>
        private static void IpmiPowerOn(Device d, WakeResult r)
        {
            string output;
            int code = RunIpmi(d, "chassis power status", out output);
            if (code == 0 && output.IndexOf("is on", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                r.Add("IPMI: läuft bereits");
                return;
            }
            if (code < 0) { r.Fail("IPMI: " + output); return; }
            code = RunIpmi(d, "chassis power on", out output);
            if (code == 0) r.Add("IPMI: eingeschaltet");
            else if (output.Length > 0) r.Fail("IPMI: " + output);
            else r.Fail("IPMI: Einschalten fehlgeschlagen");
        }

        /// <summary>
        /// Startet ipmitool. Das Kennwort wird über die Umgebungsvariable IPMI_PASSWORD übergeben (Schalter -E),
        /// nicht auf der Befehlszeile. Rückgabe: Exit-Code, -1 wenn ipmitool nicht startet.
        /// </summary>
        /// <summary>
        /// Prüfung direkt vor dem Start eines fremden Programms (globale Vorgabe „Programmstarts“): nur eine .exe, kein
        /// Netzwerkpfad und keine Umleitung (Reparse Point) im Pfad. null = in Ordnung, sonst der Grund.
        /// </summary>
        internal static string NotFound { get { return L.T("nicht gefunden"); } }

        internal static string CheckProgram(string path)
        {
            if (string.IsNullOrEmpty(path)) return NotFound;
            try
            {
                string full = Path.GetFullPath(path);
                if (!string.Equals(Path.GetExtension(full), ".exe", StringComparison.OrdinalIgnoreCase)) return L.T("nur .exe-Dateien werden gestartet");
                if (full.StartsWith(@"\\", StringComparison.Ordinal) || full.StartsWith("//", StringComparison.Ordinal)) return L.T("liegt im Netzwerk");
                string root = Path.GetPathRoot(full);
                if (string.IsNullOrEmpty(root) || root.Length < 2 || root[1] != ':') return L.T("ungewöhnlicher Pfad");
                // fail-closed: lässt sich der Laufwerkstyp nicht sicher bestimmen, gilt der Pfad wie ein Netzwerkpfad
                DriveType type;
                try { type = new DriveInfo(root).DriveType; }
                catch { return L.T("das Laufwerk lässt sich nicht prüfen"); }
                if (type == DriveType.Network) return L.T("liegt auf einem Netzlaufwerk");
                if (type == DriveType.Unknown || type == DriveType.NoRootDirectory) return L.T("das Laufwerk lässt sich nicht prüfen");
                // Datei und alle Ordner darüber: keine Verknüpfung bzw. Umleitung
                for (string p = full; !string.IsNullOrEmpty(p) && p.Length > root.Length; p = Path.GetDirectoryName(p))
                    if ((File.GetAttributes(p) & FileAttributes.ReparsePoint) != 0) return L.T("der Pfad enthält eine Umleitung (Verknüpfung)");
                // Der Pfad steht in Geräte.xml, die jedes Programm des Benutzers ändern kann: mit Administratorrechten nur aus
                // „Programme“ starten, dort können nur Administratoren etwas ablegen (Befund vom 23.12.2026, ab 1.150)
                if (UpdateCheck.IsElevated && !InProgramFiles(full))
                    return L.T("Wake on LAN läuft mit Administratorrechten, dann muss das Programm unter „Programme“ liegen");
                return null;
            }
            catch (FileNotFoundException) { return NotFound; }
            catch (DirectoryNotFoundException) { return NotFound; }
            catch (Exception ex) { return ex.Message; }
        }

        private static bool InProgramFiles(string full)
        {
            foreach (var f in new[] { Environment.SpecialFolder.ProgramFiles, Environment.SpecialFolder.ProgramFilesX86 })
            {
                string dir = Environment.GetFolderPath(f);
                if (dir.Length > 0 && full.StartsWith(dir.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase)) return true;
            }
            return false;
        }

        internal static int RunIpmi(Device d, string command, out string output)
        {
            output = "";
            // erst den Pfad prüfen, dann auf die Datei zugreifen: kein Zugriff auf Netzwerkpfade
            string why = CheckProgram(d.IpmiTool);
            if (why == NotFound) { output = L.F("ipmitool nicht gefunden ({0})", d.IpmiTool); return -1; }
            if (why != null) { output = L.T("ipmitool nicht gestartet: ") + why; return -1; }
            if (d.IpmiHost.Length == 0) { output = L.T("keine BMC-Adresse"); return -1; }
            string pw = d.GetIpmiPassword();
            if (pw == null) { output = L.T("kein Kennwort gespeichert (Gerät bearbeiten)"); return -1; }
            string tool = Path.GetFullPath(d.IpmiTool); // genau der geprüfte Pfad
            var psi = new ProcessStartInfo(tool,
                "-I lanplus -H " + Quote(d.IpmiHost) + " -U " + Quote(d.IpmiUser) + " -E " + command)
            {
                UseShellExecute = false,
                WorkingDirectory = Path.GetDirectoryName(tool),
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = Encoding.Default,
                StandardErrorEncoding = Encoding.Default
            };
            psi.EnvironmentVariables["IPMI_PASSWORD"] = pw;
            try
            {
                using (var p = Process.Start(psi))
                {
                    // Antwort des BMC kommt über ipmitool: Größe begrenzen, die Gesamtdauer begrenzt IpmiTimeoutMs
                    var errTask = ReadCapped(p.StandardError);
                    var outTask = ReadCapped(p.StandardOutput);
                    if (!p.WaitForExit(IpmiTimeoutMs))
                    {
                        try { p.Kill(); } catch { }
                        output = L.F("keine Antwort vom BMC {0}", d.IpmiHost);
                        return -1;
                    }
                    string o = outTask.Wait(5000) ? outTask.Result.Trim() : "";
                    string e2 = errTask.Wait(5000) ? errTask.Result.Trim() : "";
                    output = p.ExitCode == 0 ? o : FirstLine(e2.Length > 0 ? e2 : o);
                    return p.ExitCode;
                }
            }
            catch (Exception ex)
            {
                output = ex.Message;
                return -1;
            }
        }

        /// <summary>Ausgabe eines Programms lesen, höchstens 64 K Zeichen behalten (der Rest wird gelesen und verworfen).</summary>
        private static System.Threading.Tasks.Task<string> ReadCapped(StreamReader reader)
        {
            return System.Threading.Tasks.Task.Factory.StartNew(() =>
            {
                var sb = new StringBuilder();
                var buf = new char[4096];
                try
                {
                    int n;
                    while ((n = reader.Read(buf, 0, buf.Length)) > 0)
                        if (sb.Length < 65536) sb.Append(buf, 0, Math.Min(n, 65536 - sb.Length));
                }
                catch (IOException) { }
                catch (ObjectDisposedException) { }
                return sb.ToString();
            }, System.Threading.Tasks.TaskCreationOptions.LongRunning);
        }

        private static string Quote(string s)
        {
            return "\"" + (s ?? "").Replace("\"", "") + "\"";
        }

        private static string FirstLine(string s)
        {
            int i = s.IndexOfAny(new[] { '\r', '\n' });
            return i < 0 ? s : s.Substring(0, i);
        }

        // ================================================================== Status

        /// <summary>
        /// Status je nach Einstellung: Ping, TCP-Port, Ping und dann Port, IPMI-Einschaltzustand oder aus.
        /// Kein Port, der Geräte mit "Wake on Pattern Match" wecken würde (445, 139, 137).
        /// </summary>
        public static StatusResult Check(Device d)
        {
            var r = new StatusResult();
            if (d.Status == StatusMode.Off) { r.State = DeviceState.Unknown; return r; }
            if (d.Status == StatusMode.Ipmi)
            {
                if (!d.UseIpmi) { r.State = DeviceState.Unknown; return r; }
                IpmiState(d, r, false);
                return r;
            }

            string host = d.CurrentHost;
            if (d.CanFindIp)
            {
                // aktuelle IP über die MAC-Adresse (ARP-Tabelle, bei Bedarf kurze Suche im eigenen Netz)
                string ip = Arp.FindIp(d.Macs, true);
                if (ip != null) { host = ip; r.FoundIp = ip; }
            }
            if (host.Length == 0)
            {
                r.State = DeviceState.Offline;
                r.Info = d.AutoIp ? L.T("IP nicht gefunden") : "";
                return r;
            }

            bool usePing = d.Status == StatusMode.Ping || d.Status == StatusMode.PingPort;
            bool usePort = d.Status == StatusMode.Port || d.Status == StatusMode.PingPort;
            if (usePing)
            {
                try
                {
                    using (var ping = new Ping())
                    {
                        var reply = ping.Send(host, PingTimeoutMs);
                        if (reply != null && reply.Status == IPStatus.Success)
                        {
                            r.State = DeviceState.Online;
                            r.Info = reply.RoundtripTime + " ms";
                            return r;
                        }
                    }
                }
                catch (PingException ex)
                {
                    var se = ex.InnerException as SocketException;
                    if (se != null && (se.SocketErrorCode == SocketError.HostNotFound || se.SocketErrorCode == SocketError.NoData))
                    {
                        r.State = DeviceState.Error;
                        r.Info = L.T("Name nicht gefunden");
                        return r;
                    }
                }
                catch { }
            }
            if (usePort)
            {
                if (Device.IsWakingPort(d.StatusPort))
                {
                    r.State = DeviceState.Error;
                    r.Info = L.F("Port {0} würde das Gerät wecken", d.StatusPort);
                    return r;
                }
                try
                {
                    if (TryConnect(host, d.StatusPort, PingTimeoutMs))
                    {
                        r.State = DeviceState.Online;
                        r.Info = "Port " + d.StatusPort;
                        return r;
                    }
                }
                catch (SocketException ex)
                {
                    if (ex.SocketErrorCode == SocketError.HostNotFound || ex.SocketErrorCode == SocketError.NoData)
                    {
                        r.State = DeviceState.Error;
                        r.Info = L.T("Name nicht gefunden");
                        return r;
                    }
                }
                catch { }
            }
            // keine Antwort: bei IPMI-Geräten zusätzlich den Einschaltzustand zeigen
            if (d.UseIpmi) { IpmiState(d, r, true); return r; }
            r.State = DeviceState.Offline;
            return r;
        }

        /// <summary>Einschaltzustand über IPMI. noAnswer = Ping/Port hat nicht geantwortet.</summary>
        private static void IpmiState(Device d, StatusResult r, bool noAnswer)
        {
            string output;
            int code = RunIpmi(d, "chassis power status", out output);
            if (code == 0 && output.IndexOf("is on", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                // eingeschaltet, aber (noch) keine Antwort: Gerät startet gerade
                r.State = noAnswer ? DeviceState.Offline : DeviceState.Online;
                r.Info = L.T(noAnswer ? "eingeschaltet, keine Antwort" : "eingeschaltet");
            }
            else if (code == 0 && output.IndexOf("is off", StringComparison.OrdinalIgnoreCase) >= 0)
                r.State = DeviceState.PowerOff;
            else
            {
                r.State = DeviceState.Error;
                r.Info = output;
            }
        }

        // ================================================================== Herunterfahren

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private class NetResource
        {
            public int Scope;
            public int Type;
            public int DisplayType;
            public int Usage;
            public string LocalName;
            public string RemoteName;
            public string Comment;
            public string Provider;
        }

        [DllImport("mpr.dll", CharSet = CharSet.Unicode)]
        private static extern int WNetAddConnection2(NetResource resource, string password, string user, int flags);

        [DllImport("mpr.dll", CharSet = CharSet.Unicode)]
        private static extern int WNetCancelConnection2(string name, int flags, bool force);

        [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool InitiateSystemShutdownEx(string machine, string message, int timeout, bool forceAppsClosed, bool reboot, uint reason);

        /// <summary>
        /// Windows-PC herunterfahren bzw. neu starten (wie shutdown /m \\Rechner). Mit hinterlegtem Benutzer meldet sich
        /// das Programm vorher an \\Rechner\IPC$ an und trennt die Verbindung danach wieder.
        /// Der Benutzer braucht auf dem Ziel Administratorrechte.
        /// </summary>
        public static WakeResult ShutdownWindows(Device d, bool restart)
        {
            var r = new WakeResult();
            string host = d.CurrentHost;
            if (d.CanFindIp)
            {
                string ip = Arp.FindIp(d.Macs, false);
                if (ip != null) { host = ip; r.FoundIp = ip; }
            }
            if (host.Length == 0) { r.Fail("keine IP-Adresse"); return r; }
            string machine = "\\\\" + host;
            string ipc = machine + "\\IPC$";
            bool connected = false;
            try
            {
                if (d.ShutdownUser.Length > 0)
                {
                    string pw = d.GetShutdownPassword();
                    if (pw == null) { r.Fail("kein Kennwort gespeichert (Gerät bearbeiten)"); return r; }
                    var res = new NetResource { Type = 0 /* RESOURCETYPE_ANY */, RemoteName = ipc };
                    int code = WNetAddConnection2(res, pw, d.ShutdownUser, 0);
                    if (code == 1219) // ERROR_SESSION_CREDENTIAL_CONFLICT: schon mit anderen Daten verbunden
                    {
                        WNetCancelConnection2(ipc, 0, true);
                        code = WNetAddConnection2(res, pw, d.ShutdownUser, 0);
                    }
                    if (code != 0 && code != 85) // 85 = schon verbunden
                    {
                        r.Fail("Anmeldung als {0} fehlgeschlagen: {1}", d.ShutdownUser, new System.ComponentModel.Win32Exception(code).Message);
                        return r;
                    }
                    connected = code == 0;
                }
                // Grund: geplant, Sonstiges (SHTDN_REASON_FLAG_PLANNED | MAJOR_OTHER | MINOR_OTHER)
                if (InitiateSystemShutdownEx(machine, "Wake on LAN", 0, false, restart, 0x80000000))
                    r.Add(restart ? "wird neu gestartet" : "wird heruntergefahren");
                else
                {
                    int err = Marshal.GetLastWin32Error();
                    string text = new System.ComponentModel.Win32Exception(err).Message;
                    if (err == 5) text += L.T(d.ShutdownUser.Length > 0 ? " (Benutzer braucht Administratorrechte auf dem Ziel)" : " (Benutzer und Kennwort unter „Gerät bearbeiten“ hinterlegen)");
                    r.Fail(text);
                }
            }
            catch (Exception ex)
            {
                r.Fail(ex.Message);
            }
            finally
            {
                if (connected) { try { WNetCancelConnection2(ipc, 0, true); } catch { } }
            }
            return r;
        }

        /// <summary>IPMI: sanft herunterfahren (ACPI, wie kurzer Druck auf den Einschaltknopf).</summary>
        public static WakeResult ShutdownIpmi(Device d)
        {
            var r = new WakeResult();
            string output;
            int code = RunIpmi(d, "chassis power soft", out output);
            if (code == 0) r.Add("IPMI: wird heruntergefahren");
            else if (output.Length > 0) r.Fail("IPMI: " + output);
            else r.Fail("IPMI: Herunterfahren fehlgeschlagen");
            return r;
        }
    }

    /// <summary>
    /// IP-Adresse zu einer MAC-Adresse: zuerst die ARP-Tabelle von Windows, bei Bedarf eine kurze ARP-Suche im
    /// eigenen Netz (höchstens alle 2 Minuten). ARP weckt keine Geräte; viele Netzwerkkarten antworten auch im Standby.
    /// Funktioniert nur im eigenen Netz (nicht über Router oder VPN).
    /// </summary>
    internal static class Arp
    {
        [DllImport("iphlpapi.dll")]
        private static extern int GetIpNetTable(IntPtr table, ref int size, bool order);

        [DllImport("iphlpapi.dll")]
        private static extern int SendARP(int destIp, int srcIp, byte[] mac, ref int macLength);

        private static readonly object Sync = new object();
        private static DateTime _lastSweep = DateTime.MinValue;
        private const int SweepMinutes = 2;

        public static string FindIp(IEnumerable<string> macs, bool allowSweep)
        {
            var wanted = macs.Select(Device.NormalizeMac).Where(m => m != null).ToList();
            if (wanted.Count == 0) return null;
            string ip = Lookup(wanted);
            if (ip != null || !allowSweep) return ip;
            lock (Sync)
            {
                if ((DateTime.Now - _lastSweep).TotalMinutes < SweepMinutes) return Lookup(wanted);
                _lastSweep = DateTime.Now;
                Sweep();
            }
            return Lookup(wanted);
        }

        private static string Lookup(List<string> wanted)
        {
            var table = Table();
            foreach (string mac in wanted)
            {
                string ip;
                if (table.TryGetValue(mac, out ip)) return ip;
            }
            return null;
        }

        /// <summary>ARP-Tabelle: MAC (AA:BB:…) → IP.</summary>
        public static Dictionary<string, string> Table()
        {
            var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            int size = 0;
            GetIpNetTable(IntPtr.Zero, ref size, false);
            if (size <= 0) return result;
            IntPtr buffer = Marshal.AllocHGlobal(size);
            try
            {
                if (GetIpNetTable(buffer, ref size, false) != 0) return result;
                int count = Marshal.ReadInt32(buffer);
                const int rowSize = 24; // dwIndex, dwPhysAddrLen, bPhysAddr[8], dwAddr, dwType
                for (int i = 0; i < count; i++)
                {
                    IntPtr row = IntPtr.Add(buffer, 4 + i * rowSize);
                    int macLen = Marshal.ReadInt32(row, 4);
                    int type = Marshal.ReadInt32(row, 20);
                    if (macLen != 6 || type == 2) continue; // 2 = ungültig
                    var sb = new StringBuilder();
                    for (int b = 0; b < 6; b++)
                    {
                        if (b > 0) sb.Append(':');
                        sb.Append(Marshal.ReadByte(row, 8 + b).ToString("X2"));
                    }
                    var ipBytes = new byte[4];
                    for (int b = 0; b < 4; b++) ipBytes[b] = Marshal.ReadByte(row, 16 + b);
                    string mac = sb.ToString();
                    if (mac == "00:00:00:00:00:00" || mac == "FF:FF:FF:FF:FF:FF") continue;
                    result[mac] = new IPAddress(ipBytes).ToString();
                }
            }
            finally
            {
                Marshal.FreeHGlobal(buffer);
            }
            return result;
        }

        /// <summary>Alle Adressen der eigenen Netze (bis /22) per ARP anfragen; füllt die ARP-Tabelle von Windows.</summary>
        private static void Sweep()
        {
            var targets = Targets();
            if (targets.Count == 0) return;
            Parallel.ForEach(targets, new ParallelOptions { MaxDegreeOfParallelism = 64 }, t =>
            {
                try
                {
                    var mac = new byte[6];
                    int len = mac.Length;
                    SendARP(BitConverter.ToInt32(t.GetAddressBytes(), 0), 0, mac, ref len);
                }
                catch { }
            });
        }

        /// <summary>Ein gefundenes Gerät der Netzwerksuche.</summary>
        internal sealed class Found
        {
            public string Ip = "", Mac = "", HostName = "";
            /// <summary>Eigene Netzwerkkarte dieses PCs.</summary>
            public bool Self;
        }

        /// <summary>Ein IP-Bereich für die Netzwerksuche (erste bis letzte Adresse).</summary>
        internal sealed class Range
        {
            public uint First, Last;
            /// <summary>Anzeige, z. B. "192.168.178.0/24 · Ethernet".</summary>
            public string Name = "";
            public int Count { get { return Last >= First ? (int)Math.Min(int.MaxValue, (long)Last - First + 1) : 0; } }
            public string FirstText { get { return FromUInt(First).ToString(); } }
            public string LastText { get { return FromUInt(Last).ToString(); } }
        }

        /// <summary>Höchstens so viele Adressen je Suche.</summary>
        public const int MaxScan = 4096;

        /// <summary>Die eigenen Netze als Bereiche (ohne Netz- und Broadcast-Adresse), je Netzwerkkarte.</summary>
        public static List<Range> LocalRanges()
        {
            var list = new List<Range>();
            // zuerst das Netz mit Standard-Gateway (Heimnetz), virtuelle Adapter (VPN, Hyper-V) danach
            foreach (var n in LocalNetworks().OrderBy(x => x.Gateway ? 0 : 1))
            {
                int bits = 0;
                for (uint m = n.Mask; m != 0; m <<= 1) bits++;
                uint net = n.Ip & n.Mask, last = net | ~n.Mask;
                if (list.Any(r => r.First == net + 1 && r.Last == last - 1)) continue;
                list.Add(new Range { First = net + 1, Last = last - 1, Name = FromUInt(net) + "/" + bits + (n.Name.Length > 0 ? " · " + n.Name : "") });
            }
            return list;
        }

        /// <summary>IPv4-Adresse als Zahl (null, wenn ungültig).</summary>
        public static uint? ParseIp(string text)
        {
            IPAddress a;
            if (!IPAddress.TryParse((text ?? "").Trim(), out a) || a.AddressFamily != AddressFamily.InterNetwork) return null;
            return ToUInt(a);
        }

        /// <summary>
        /// Netzwerksuche für "Gerät hinzufügen": alle Adressen des Bereichs per ARP anfragen und die antwortenden
        /// Geräte mit MAC-Adresse und (wenn auflösbar) Rechnernamen liefern. ARP weckt nichts und findet auch Geräte, deren
        /// Firewall Ping blockiert – aber nur im eigenen Netz (über Router/VPN gibt es keine Antwort).
        /// progress(geprüft, gesamt) wird aus Hintergrund-Threads aufgerufen; cancel() bricht ab.
        /// </summary>
        public static List<Found> Scan(Range range, Action<int, int> progress, Func<bool> cancel)
        {
            if (range.Count <= 0) throw new ArgumentException(L.T("Die erste Adresse muss vor der letzten liegen."));
            if (range.Count > MaxScan) throw new ArgumentException(L.F("Höchstens {0} Adressen auf einmal (das entspricht einem /20-Netz).", MaxScan));
            var found = new Dictionary<string, Found>();
            var sync = new object();
            var nets = LocalNetworks();
            var own = new HashSet<uint>(nets.Select(n => n.Ip));
            // eigene Netzwerkkarten (antworten nicht auf ARP an sich selbst)
            foreach (var n in nets)
                if (n.Mac.Length > 0 && n.Ip >= range.First && n.Ip <= range.Last)
                    found[FromUInt(n.Ip).ToString()] = new Found { Ip = FromUInt(n.Ip).ToString(), Mac = n.Mac, HostName = Environment.MachineName, Self = true };
            var targets = new List<IPAddress>();
            for (uint a = range.First; a <= range.Last && a != 0; a++)
            {
                if (!own.Contains(a)) targets.Add(FromUInt(a));
                if (a == uint.MaxValue) break;
            }
            int done = 0;
            Parallel.ForEach(targets, new ParallelOptions { MaxDegreeOfParallelism = 64 }, (t, state) =>
            {
                if (cancel()) { state.Stop(); return; }
                try
                {
                    var mac = new byte[6];
                    int len = mac.Length;
                    if (SendARP(BitConverter.ToInt32(t.GetAddressBytes(), 0), 0, mac, ref len) == 0 && len == 6)
                    {
                        string m = string.Join(":", mac.Select(b => b.ToString("X2")));
                        if (m != "00:00:00:00:00:00" && m != "FF:FF:FF:FF:FF:FF")
                            lock (sync) found[t.ToString()] = new Found { Ip = t.ToString(), Mac = m };
                    }
                }
                catch { }
                progress(Interlocked.Increment(ref done), targets.Count);
            });
            var list = found.Values.ToList();
            // Rechnernamen (Router bzw. DNS im Heimnetz), parallel und mit kurzer Wartezeit
            Parallel.ForEach(list.Where(f => !f.Self).ToList(), new ParallelOptions { MaxDegreeOfParallelism = 16 }, f =>
            {
                if (cancel()) return;
                f.HostName = ReverseName(f.Ip);
            });
            return list.OrderBy(f => ToUInt(IPAddress.Parse(f.Ip))).ToList();
        }

        /// <summary>Rechnername zu einer IP (höchstens 2 Sekunden), ohne Domain-Anhang wie ".fritz.box"; sonst "".</summary>
        private static string ReverseName(string ip)
        {
            try
            {
                var task = Dns.GetHostEntryAsync(ip);
                if (!task.Wait(2000)) return "";
                string name = task.Result.HostName ?? "";
                if (name == ip) return "";
                int dot = name.IndexOf('.');
                return dot > 0 ? name.Substring(0, dot) : name;
            }
            catch { return ""; }
        }

        private struct LocalNet { public uint Ip, Mask; public string Mac, Name; public bool Gateway; }

        private static List<LocalNet> LocalNetworks()
        {
            var nets = new List<LocalNet>();
            try
            {
                foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (ni.OperationalStatus != OperationalStatus.Up) continue;
                    if (ni.NetworkInterfaceType == NetworkInterfaceType.Loopback || ni.NetworkInterfaceType == NetworkInterfaceType.Tunnel) continue;
                    byte[] phys = ni.GetPhysicalAddress().GetAddressBytes();
                    bool gateway = ni.GetIPProperties().GatewayAddresses.Any(gw => gw.Address.AddressFamily == AddressFamily.InterNetwork && !gw.Address.Equals(IPAddress.Any));
                    string mac = phys.Length == 6 ? string.Join(":", phys.Select(b => b.ToString("X2"))) : "";
                    foreach (var ua in ni.GetIPProperties().UnicastAddresses)
                    {
                        if (ua.Address.AddressFamily != AddressFamily.InterNetwork || ua.IPv4Mask == null) continue;
                        uint ip = ToUInt(ua.Address), mask = ToUInt(ua.IPv4Mask);
                        if ((ip >> 16) == ((169u << 8) | 254u)) continue; // APIPA
                        uint hosts = ~mask;
                        if (hosts < 2 || hosts > 1024) continue; // nur kleine Netze (bis /22)
                        nets.Add(new LocalNet { Ip = ip, Mask = mask, Mac = mac, Name = ni.Name ?? "", Gateway = gateway });
                    }
                }
            }
            catch { }
            return nets;
        }

        /// <summary>Alle Adressen der eigenen Netze (bis /22) außer den eigenen.</summary>
        private static List<IPAddress> Targets()
        {
            var targets = new List<IPAddress>();
            var seen = new HashSet<uint>();
            var own = new HashSet<uint>(LocalNetworks().Select(n => n.Ip));
            foreach (var n in LocalNetworks())
            {
                uint hosts = ~n.Mask, net = n.Ip & n.Mask;
                for (uint h = 1; h < hosts; h++)
                {
                    uint a = net | h;
                    if (!own.Contains(a) && seen.Add(a)) targets.Add(FromUInt(a));
                }
            }
            return targets;
        }

        private static uint ToUInt(IPAddress a)
        {
            byte[] b = a.GetAddressBytes();
            return ((uint)b[0] << 24) | ((uint)b[1] << 16) | ((uint)b[2] << 8) | b[3];
        }

        private static IPAddress FromUInt(uint v)
        {
            return new IPAddress(new[] { (byte)(v >> 24), (byte)(v >> 16), (byte)(v >> 8), (byte)v });
        }
    }
}
