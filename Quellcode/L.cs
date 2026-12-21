// Wake on LAN – Geräte im Netzwerk einschalten
// Copyright (C) 2026 Günther Schoder · https://www.westmc002.de
// Lizenz: GNU General Public License v3.0 oder später (siehe LICENSE)
// SPDX-License-Identifier: GPL-3.0-or-later
//
// Texte der Oberfläche nach „Sprachen › Texte und weitere Sprachen“ (Referenz KeePass Fluent Theme, L.cs).
// Die Texte stehen im Code auf Deutsch: L.T("deutscher Text"), mit Platzhaltern L.F("… {0} …", wert).
// Je Sprache eine Tabelle „deutscher Text → Übersetzung“ in einer eigenen Datei L.<Code>.cs (partial class L
// mit einer Methode, die das Wörterbuch liefert); diese Datei enthält nur die Technik.
// Gleicher deutscher Text mit verschiedener Bedeutung: L.T("Text", "Kontext"), in den Tabellen K("Text", "Kontext");
// der Kontext wird nie angezeigt (Schlüssel wie bei gettext: Kontext + U+0004 + Text).
// Verlauf, Fehlerprotokoll und technische Details bleiben deutsch: L.De("…", wert) setzt nur die Werte ein.
// Die Handy-Seite antwortet je Anfrage in ihrer Sprache (SetThreadLanguage, gilt nur für den Thread der Anfrage).
// Umgestellt am 21.12.2026 (1.142) aus Ui.cs (TextId) per Skript (Vorlage: Globale Vorgaben\Werkzeuge\Umwandlung-L.py).

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;

namespace WakeOnLan
{
    internal static partial class L
    {
        /// <summary>Eine Sprache: Code (z. B. „en“, „pt-BR“), Name in der Sprache selbst (für die Auswahl) und
        /// Tabelle (null für Deutsch, die Sprache der Texte im Code).</summary>
        internal sealed class Language
        {
            public readonly string Code;
            public readonly string NativeName;
            public readonly Dictionary<string, string> Map;

            public Language(string code, string nativeName, Dictionary<string, string> map)
            {
                Code = code;
                NativeName = nativeName;
                Map = map;
            }
        }

        /// <summary>Wert der Einstellung „Sprache“ für „Automatisch“ (gespeichert wird sonst der Code).</summary>
        internal const string AutoSetting = "Auto";

        /// <summary>Anleitung je Sprache (beide im ZIP; das Update-Skript kennt beide als feste Ziele).</summary>
        internal const string ManualGerman = "Liesmich.txt", ManualEnglish = "Readme.txt";

        private static readonly Dictionary<string, string> s_en;
        private const char ContextSeparator = '\u0004';
        private static readonly Language[] s_languages;
        private static volatile Language s_cur;
        private static volatile string s_selection = AutoSetting;
        [ThreadStatic] private static Language t_thread;
        private static readonly CultureInfo GermanCulture = CultureInfo.GetCultureInfo("de-DE");
        private static readonly CultureInfo EnglishCulture = CultureInfo.GetCultureInfo("en-GB");

        static L()
        {
            s_en = En();
            // Feste Reihenfolge in der Auswahl: de, en, fr, es, pt-BR, pt-PT, it, ru, pl, sk, nl, zh-Hans, ja, tr –
            // nur die vorhandenen. Eine neue Sprache (L.<Code>.cs) kommt hier an ihren festen Platz.
            s_languages = new Language[] {
                new Language("de", "Deutsch", null),
                new Language("en", "English", s_en)
            };
            s_cur = AutoLanguage;
        }

        /// <summary>Alle Sprachen in der festen Reihenfolge (für die Auswahl).</summary>
        internal static Language[] Languages
        {
            get { return (Language[])s_languages.Clone(); }
        }

        /// <summary>Aktuelle Sprache: eine Anfrage der Handy-Seite hat in ihrem Thread Vorrang vor der Sprache des Programms.</summary>
        internal static Language Current
        {
            get { return t_thread ?? s_cur; }
        }

        /// <summary>Die Oberfläche ist deutsch (z. B. für Liesmich.txt und das Datumsformat).</summary>
        internal static bool German
        {
            get { return Current.Map == null; }
        }

        /// <summary>Unterstützte Sprache zu einem Code oder einer Einstellung, sonst null. Vergleicht den ganzen
        /// Code und den Teil vor dem Bindestrich („en-US“ → „en“); ältere Versionen speicherten „DE“ bzw. „EN“.
        /// Meldet das System nur „pt“, gilt Portugiesisch (Brasilien), solange es nur eine Fassung gibt.</summary>
        internal static Language Find(string code)
        {
            if (string.IsNullOrEmpty(code)) return null;
            string c = code.Trim().Replace('_', '-');
            foreach (Language l in s_languages)
                if (string.Equals(l.Code, c, StringComparison.OrdinalIgnoreCase)) return l;
            int dash = c.IndexOf('-');
            string head = dash > 0 ? c.Substring(0, dash) : c;
            foreach (Language l in s_languages)
                if (string.Equals(l.Code, head, StringComparison.OrdinalIgnoreCase)) return l;
            foreach (Language l in s_languages) // „pt“ → „pt-BR“ (steht vor „pt-PT“)
                if (l.Code.StartsWith(head + "-", StringComparison.OrdinalIgnoreCase)) return l;
            return null;
        }

        /// <summary>Sprache, die „Automatisch“ ergibt: die Anzeigesprache von Windows; gibt es sie nicht, Englisch.</summary>
        internal static Language AutoLanguage
        {
            get
            {
                Language l = null;
                try { l = Find(CultureInfo.CurrentUICulture.Name); } catch { }
                return l ?? Find("en");
            }
        }

        /// <summary>Sprache zu einer Einstellung: Code einer vorhandenen Sprache, sonst automatisch.</summary>
        internal static Language Resolve(string setting)
        {
            if (string.Equals((setting ?? "").Trim(), AutoSetting, StringComparison.OrdinalIgnoreCase)) return AutoLanguage;
            return Find(setting) ?? AutoLanguage;
        }

        /// <summary>Sprache des Programms festlegen (Code oder „Auto“); gilt auch als Einstellung für die Handy-Seite.</summary>
        internal static void Set(string setting)
        {
            s_selection = ParseSetting(setting);
            s_cur = Resolve(setting);
        }

        /// <summary>Einstellung „Sprache“ (Code oder „Auto“), nicht aufgelöst.</summary>
        internal static string Selection { get { return s_selection; } }

        /// <summary>Neue Einstellung für die Handy-Seite sofort übernehmen; das Fenster wechselt erst nach dem Neustart.</summary>
        internal static void SetSelection(string setting) { s_selection = ParseSetting(setting); }

        /// <summary>Wert aus der Geräteliste und für die Geräteliste: Code einer vorhandenen Sprache (auch „DE“/„EN“
        /// älterer Versionen, gespeichert wird dann „de“/„en“), sonst „Auto“.</summary>
        internal static string ParseSetting(string value)
        {
            Language l = Find(value);
            return l != null ? l.Code : AutoSetting;
        }

        /// <summary>
        /// Sprache einer Anfrage der Handy-Seite: Bei fester Einstellung gilt sie auch dort. Bei „Automatisch“ die Sprache
        /// des Browsers: zuerst die Kopfzeile X-Sprache (schickt app.js bei jeder Anfrage), sonst Accept-Language; eine
        /// Sprache, die es nicht gibt, ergibt Englisch. Fehlen beide, die Sprache des Programms.
        /// </summary>
        internal static Language RequestLanguage(string xSprache, string acceptLanguage)
        {
            if (s_selection != AutoSetting) return Resolve(s_selection);
            Language x = Find(xSprache);
            if (x != null) return x;
            string a = (acceptLanguage ?? "").Trim();
            int cut = a.IndexOfAny(new[] { ',', ';' });
            string first = (cut < 0 ? a : a.Substring(0, cut)).Trim();
            if (first.Length == 0 || first == "*") return s_cur;
            return Find(first) ?? Find("en");
        }

        /// <summary>Sprache für den aktuellen Thread setzen (Anfrage der Handy-Seite) bzw. mit null wieder aufheben.
        /// Liefert die vorherige, damit der Aufrufer sie zurücksetzen kann.</summary>
        internal static Language SetThreadLanguage(Language language)
        {
            Language old = t_thread;
            t_thread = language;
            return old;
        }

        /// <summary>Gesetzte Sprache dieses Threads (null = keine, es gilt die Sprache des Programms).</summary>
        internal static Language ThreadLanguage { get { return t_thread; } }

        /// <summary>Text in der aktuellen Sprache (fehlt er, englisch, sonst deutsch).</summary>
        internal static string T(string de)
        {
            Language cur = Current;
            if (de == null || cur.Map == null) return de;
            string s;
            if (cur.Map.TryGetValue(de, out s)) return s;
            if (cur.Map != s_en && s_en.TryGetValue(de, out s)) return s;
            return de;
        }

        /// <summary>Text mit Kontext für gleiche deutsche Texte mit verschiedener Bedeutung; der Kontext wird nicht
        /// angezeigt. Mit Platzhaltern: string.Format(L.T("… {0}", "Kontext"), wert).</summary>
        internal static string T(string de, string context)
        {
            Language cur = Current;
            if (de == null || cur.Map == null) return de;
            string key = K(de, context), s;
            if (cur.Map.TryGetValue(key, out s)) return s;
            if (cur.Map != s_en && s_en.TryGetValue(key, out s)) return s;
            return de;
        }

        /// <summary>Schlüssel eines Eintrags mit Kontext in den Tabellen L.<Code>.cs.</summary>
        private static string K(string de, string context)
        {
            return context + ContextSeparator + de;
        }

        /// <summary>Text mit Platzhaltern {0}, {1} … in der aktuellen Sprache.</summary>
        internal static string F(string de, params object[] args)
        {
            return string.Format(CultureInfo.InvariantCulture, T(de), args);
        }

        /// <summary>Text mit Kontext und Platzhaltern (gleicher deutscher Text mit verschiedener Bedeutung).</summary>
        internal static string FC(string de, string context, params object[] args)
        {
            return string.Format(CultureInfo.InvariantCulture, T(de, context), args);
        }

        /// <summary>Deutsch gespeicherten Text (Verlauf, letztes Ergebnis eines Geräts) in der Oberflächensprache anzeigen;
        /// feste Teile über die Tabelle, Meldungen mit Platzhaltern über Muster (HistoryText).</summary>
        internal static string Shown(string german)
        {
            return HistoryText.Text(german);
        }

        /// <summary>Immer deutsch (Verlauf, Fehlerprotokoll, technische Details): nur die Werte einsetzen.</summary>
        internal static string De(string de, params object[] args)
        {
            return args == null || args.Length == 0 ? de : string.Format(CultureInfo.InvariantCulture, de, args);
        }

        /// <summary>Alle Texte als Paare (Deutsch, aktuelle Sprache) – für die Übersetzung des Verlaufs bei der Anzeige.
        /// Einträge mit Kontext zählen nicht (der Verlauf speichert nur den deutschen Text).</summary>
        internal static IEnumerable<KeyValuePair<string, string>> Pairs()
        {
            foreach (string de in s_en.Keys)
                if (de.IndexOf(ContextSeparator) < 0) yield return new KeyValuePair<string, string>(de, T(de));
        }

        /// <summary>Anleitung in der eingestellten Sprache: Deutsch = Liesmich.txt, sonst Readme.txt. Fehlt die Datei,
        /// die andere.</summary>
        internal static string ManualPath
        {
            get
            {
                string dir = System.Windows.Forms.Application.StartupPath;
                string path = System.IO.Path.Combine(dir, German ? ManualGerman : ManualEnglish);
                if (System.IO.File.Exists(path)) return path;
                string other = System.IO.Path.Combine(dir, German ? ManualEnglish : ManualGerman);
                return System.IO.File.Exists(other) ? other : path;
            }
        }

        /// <summary>Kultur für Datum und Zahlen in der aktuellen Sprache.</summary>
        internal static CultureInfo Culture { get { return German ? GermanCulture : EnglishCulture; } }

        internal static string Date(DateTime value)
        {
            return German ? value.ToString("dd.MM.yyyy", GermanCulture) : value.ToString("d MMM yyyy", EnglishCulture);
        }

        internal static string DateTimeText(DateTime value)
        {
            return German ? value.ToString("dd.MM.yyyy HH:mm", GermanCulture) : value.ToString("d MMM yyyy HH:mm", EnglishCulture);
        }
    }
}
