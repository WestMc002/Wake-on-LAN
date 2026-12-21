// Wake on LAN – Geräte aus den alten Batch-Skripten "Wake on LAN (<Gerät>).bat" übernehmen
// Copyright (C) 2026 Günther Schoder · https://www.westmc002.de
// Lizenz: GNU General Public License v3.0 oder später (siehe LICENSE)
// SPDX-License-Identifier: GPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;

using System.Text;
using System.Text.RegularExpressions;

namespace WakeOnLan
{
    /// <summary>
    /// Liest die alten Skripte ein:
    /// - "%WOL%" &lt;MAC&gt; ...                 → Weckpaket
    /// - SET "BMC=...", SET "BENUTZER=...", SET "IPMITOOL=...", SET "KENNWORTDATEI=%~dp0..." → IPMI
    /// - "Alle"-Skript: FOR %%P IN (...) und CALL :Anstossen "Name" IP → "Alle wecken" und Anstoßen
    /// - älteres Format (ab 1.140): Aufrufe eines Weck-Programms "...\Programm.exe" &lt;MAC&gt; [&lt;IP-Adresse&gt;], der
    ///   Gerätename steht in der ECHO-Zeile davor; mehrere Geräte in einem Skript (z. B. "Alle PCs") werden einzeln angelegt
    /// </summary>
    internal static class ScriptImport
    {
        private static readonly Regex FileName = new Regex(@"^Wake on LAN \((?<name>.+)\)\.bat$", RegexOptions.IgnoreCase, Rx.Timeout);
        private static readonly Regex MacLine = new Regex(@"^\s*""%WOL%""\s+(?<mac>[0-9A-F]{2}([:-][0-9A-F]{2}){5})", RegexOptions.IgnoreCase | RegexOptions.Multiline, Rx.Timeout);
        private static readonly Regex SetLine = new Regex(@"^\s*SET\s+""(?<key>[A-Z]+)=(?<value>[^""]*)""", RegexOptions.IgnoreCase | RegexOptions.Multiline, Rx.Timeout);
        private static readonly Regex ForLine = new Regex(@"^\s*FOR\s+%%\w\s+IN\s+\((?<list>[^)]*)\)\s+DO\s+CALL", RegexOptions.IgnoreCase | RegexOptions.Multiline, Rx.Timeout);
        // "C:\Pfad\Programm.exe" 10:7C:61:00:00:01 192.168.1.255 – Programm, MAC und optional eine Zieladresse
        private static readonly Regex ExeLine = new Regex(@"^[ \t]*(?:""[^""\r\n]+\.exe""|[^\s""]+\.exe)[ \t]+(?<mac>[0-9A-F]{2}([:-][0-9A-F]{2}){5})(?:[ \t]+(?<ip>\d{1,3}(?:\.\d{1,3}){3}))?[ \t]*\r?$", RegexOptions.IgnoreCase | RegexOptions.Multiline, Rx.Timeout);
        // ECHO-Zeile mit dem Gerätenamen (nicht ECHO., ECHO OFF/ON und keine Kopfzeilen mit #)
        private static readonly Regex EchoName = new Regex(@"^[ \t]*@?ECHO[ \t]+(?<name>[^#\r\n]*?)[ \t]*\r?$", RegexOptions.IgnoreCase | RegexOptions.Multiline, Rx.Timeout);
        private static readonly Regex NudgeLine = new Regex(@"^\s*CALL\s+:Anstossen\s+""(?<name>[^""]+)""\s+(?<host>\S+)", RegexOptions.IgnoreCase | RegexOptions.Multiline, Rx.Timeout);

        /// <summary>Liest die ausgewählten Skripte (ab 1.140 beliebige Dateinamen, vorher nur "Wake on LAN (&lt;Gerät&gt;).bat"
        /// in einem Ordner). Vorhandene Geräte (gleicher Name) werden nicht verändert.</summary>
        public static List<Device> Read(string[] files, out string summary)
        {
            // fremde Dateien: jede Regex-Prüfung mit Zeitlimit; Zeitüberschreitung = nicht eindeutig prüfbar = nichts übernehmen
            try { return ReadChecked(files, out summary); }
            catch (RegexMatchTimeoutException)
            {
                throw new InvalidDataException(L.T("Ein Skript ließ sich nicht eindeutig prüfen (Zeitlimit überschritten). Es wurde nichts übernommen."));
            }
        }

        private static List<Device> ReadChecked(string[] files, out string summary)
        {
            var found = new List<Device>();
            HashSet<string> allMembers = null;
            var nudges = new List<KeyValuePair<string, string>>();
            var fromCollection = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            bool sawScript = false;

            foreach (string file in files.OrderBy(f => f, StringComparer.OrdinalIgnoreCase))
            {
                // Name aus "Wake on LAN (<Gerät>).bat", sonst der Dateiname ohne Endung
                string folder = Path.GetDirectoryName(file);
                var m = FileName.Match(Path.GetFileName(file));
                string name = (m.Success ? m.Groups["name"].Value : Path.GetFileNameWithoutExtension(file)).Trim();
                string text = SafeIo.ReadText(file, 1024 * 1024, Encoding.Default); // ein Öffnen, Grenze beim Lesen
                if (text == null)
                    throw new InvalidDataException(L.F("„{0}“ ist zu groß für ein Wake-on-LAN-Skript (höchstens 1 MB). Es wurde nichts übernommen.", Path.GetFileName(file)));
                sawScript = true;

                // älteres Format: Aufrufe eines Weck-Programms mit MAC-Adresse (ab 1.140)
                var exeMatches = ExeLine.Matches(text);
                if (exeMatches.Count > 0 && !MacLine.IsMatch(text))
                {
                    ReadExeCalls(text, name, exeMatches, found, fromCollection);
                    continue;
                }

                var forMatch = ForLine.Match(text);
                var nudgeMatches = NudgeLine.Matches(text);
                if (forMatch.Success || nudgeMatches.Count > 0)
                {
                    // Sammel-Skript ("Alle PCs")
                    if (forMatch.Success)
                    {
                        if (allMembers == null) allMembers = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                        foreach (string n in forMatch.Groups["list"].Value.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries))
                            allMembers.Add(n.Trim('"'));
                    }
                    foreach (Match nm in nudgeMatches)
                        nudges.Add(new KeyValuePair<string, string>(nm.Groups["name"].Value.Trim(), nm.Groups["host"].Value.Trim()));
                    continue;
                }

                var d = new Device { Name = name };
                foreach (Match mm in MacLine.Matches(text))
                {
                    string mac = Device.NormalizeMac(mm.Groups["mac"].Value);
                    if (mac != null && !d.Macs.Contains(mac)) d.Macs.Add(mac);
                }
                d.UseMagic = d.Macs.Count > 0;

                var sets = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                foreach (Match sm in SetLine.Matches(text)) sets[sm.Groups["key"].Value] = sm.Groups["value"].Value.Trim();
                string bmc;
                if (sets.TryGetValue("BMC", out bmc) && bmc.Length > 0)
                {
                    d.UseIpmi = true;
                    d.IpmiHost = bmc;
                    string v;
                    if (sets.TryGetValue("BENUTZER", out v)) d.IpmiUser = v;
                    // IPMITOOL wird nicht übernommen: das ausgeführte Programm kommt nur aus der lokalen Einstellung
                    // (MainForm.LocalIpmiTool), nie aus einer importierten Datei
                    if (sets.TryGetValue("KENNWORTDATEI", out v) && v.Length > 0)
                    {
                        string pwFile = v.Replace("%~dp0", folder.TrimEnd('\\') + "\\");
                        try
                        {
                            // Kennwortdatei nur als normale Datei direkt im gewählten Importordner (kein anderer Pfad)
                            string full = Path.GetFullPath(Path.Combine(folder, pwFile));
                            bool inside = File.Exists(full)
                                && string.Equals(Path.GetDirectoryName(full).TrimEnd('\\'), Path.GetFullPath(folder).TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)
                                && (File.GetAttributes(full) & (FileAttributes.ReparsePoint | FileAttributes.Directory | FileAttributes.Device)) == 0;
                            string[] pwLines = inside ? SafeIo.ReadLines(full, 4095, Encoding.Default) : null; // ein Öffnen, Grenze beim Lesen
                            if (pwLines != null)
                            {
                                string pw = pwLines.Select(l => l.Trim()).FirstOrDefault(l => l.Length > 0);
                                if (!string.IsNullOrEmpty(pw)) d.SetIpmiPassword(pw);
                            }
                        }
                        catch { }
                    }
                }
                if (d.UseMagic || d.UseIpmi) found.Add(d);
            }

            // Anstoßen: zum Gerät mit gleichem Namen hinzufügen oder neues Gerät anlegen
            foreach (var n in nudges)
            {
                var d = found.FirstOrDefault(x => string.Equals(x.Name, n.Key, StringComparison.OrdinalIgnoreCase));
                if (d == null)
                {
                    d = new Device { Name = n.Key };
                    found.Add(d);
                    if (allMembers == null) allMembers = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    allMembers.Add(n.Key); // stand im Sammel-Skript
                }
                else if (allMembers != null) allMembers.Add(n.Key);
                d.UsePort = true;
                d.Port = Device.DefaultPort;
                if (d.Host.Length == 0) d.Host = n.Value;
            }

            // Ohne Sammel-Skript gehören alle zu "Alle wecken", sonst nur die dort genannten
            // (Geräte aus einem Skript mit mehreren Aufrufen, z. B. "Alle PCs", gehören immer dazu)
            foreach (var d in found) d.InAll = allMembers == null || allMembers.Contains(d.Name) || fromCollection.Contains(d.Name);

            if (found.Count == 0)
            {
                // Skripte da, aber kein Gerät erkennbar (z. B. nur ein Sammel-Skript mit Namen): genauer melden
                summary = sawScript ? L.T("In den ausgewählten Skripten wurden keine Geräte gefunden (keine MAC-Adresse und kein IPMI-Zugang). Ein Sammel-Skript wie „Alle PCs“ nennt oft nur die Namen – dann bitte die einzelnen Skripte der Geräte mit auswählen.") : null;
                return found;
            }
            int ipmiWithoutPw = found.Count(d => d.UseIpmi && d.GetIpmiPassword() == null);
            summary = found.Count == 1 ? L.T("1 Gerät gefunden") : L.F("{0} Geräte gefunden", found.Count);
            if (ipmiWithoutPw > 0) summary += L.T(" – bei IPMI-Geräten bitte das Kennwort eintragen");
            return found;
        }

        /// <summary>
        /// Aufrufe "...\Programm.exe" &lt;MAC&gt; [&lt;IP&gt;] übernehmen. Name aus der letzten ECHO-Zeile vor dem Aufruf (nach dem
        /// vorherigen Aufruf); ohne ECHO-Namen bei nur einem Aufruf der Name aus dem Dateinamen, sonst die MAC-Adresse.
        /// Die IP-Adresse wird als zusätzliche Zieladresse übernommen (wie beim alten Programm), das Gerät selbst bleibt ohne Adresse.
        /// Mehrere Aufrufe mit demselben Namen werden ein Gerät mit mehreren MAC-Adressen.
        /// </summary>
        private static void ReadExeCalls(string text, string fileName, MatchCollection calls, List<Device> found, HashSet<string> fromCollection)
        {
            int from = 0;
            foreach (Match call in calls)
            {
                string name = null;
                foreach (Match em in EchoName.Matches(text.Substring(from, call.Index - from)))
                {
                    string n = em.Groups["name"].Value.Trim();
                    if (n.Length == 0 || n == "." || n.StartsWith(".", StringComparison.Ordinal)
                        || n.Equals("OFF", StringComparison.OrdinalIgnoreCase) || n.Equals("ON", StringComparison.OrdinalIgnoreCase)) continue;
                    name = n;
                }
                from = call.Index + call.Length;
                string mac = Device.NormalizeMac(call.Groups["mac"].Value);
                if (mac == null) continue;
                if (name == null) name = calls.Count == 1 ? fileName : mac;
                if (name.Length > 64) name = name.Substring(0, 64).Trim();

                var d = found.FirstOrDefault(x => string.Equals(x.Name, name, StringComparison.OrdinalIgnoreCase));
                if (d == null)
                {
                    d = new Device { Name = name };
                    found.Add(d);
                }
                if (!d.Macs.Contains(mac)) d.Macs.Add(mac);
                d.UseMagic = true;
                IPAddress ip;
                string target = call.Groups["ip"].Value;
                if (d.Broadcast.Length == 0 && target.Length > 0 && IPAddress.TryParse(target, out ip)
                    && ip.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork)
                    d.Broadcast = ip.ToString();
                if (calls.Count > 1) fromCollection.Add(name);
            }
        }
    }
}
