# Wake on LAN

**Deutsch** · [English version](README.en.md)

Schaltet Geräte im Netzwerk ein – per Weckpaket (Magic Packet), per Anstoß über einen Port oder bei Servern über IPMI (z. B. Dell iDRAC).
Im Design von Windows 11 (hell und dunkel, mit der Windows-Akzentfarbe), mit Gruppen, Statusanzeige, Zeitplänen, Sprungliste in der Taskleiste und Steuerung per Handy.

| Hell | Dunkel |
|---|---|
| ![Hauptfenster hell](Screenshots/hell.png) | ![Hauptfenster dunkel](Screenshots/dunkel.png) |

<details>
<summary>Weitere Screenshots</summary>

| Hell | Dunkel |
|---|---|
| ![Menü eines Geräts hell](Screenshots/menue-hell.png) | ![Menü eines Geräts dunkel](Screenshots/menue-dunkel.png) |
| ![Gerät bearbeiten hell](Screenshots/geraet-hell.png) | ![Gerät bearbeiten dunkel](Screenshots/geraet-dunkel.png) |
| ![Zeitpläne hell](Screenshots/zeitplaene-hell.png) | ![Zeitpläne dunkel](Screenshots/zeitplaene-dunkel.png) |
| ![Steuerung per Handy hell](Screenshots/handy-hell.png) | ![Steuerung per Handy dunkel](Screenshots/handy-dunkel.png) |
| ![Info hell](Screenshots/info-hell.png) | ![Info dunkel](Screenshots/info-dunkel.png) |

Die Screenshots zeigen erfundene Beispieldaten. Sie entstehen automatisch beim Erstellen (`"Wake on LAN.exe" --screenshots`).
</details>

## Funktionen

- **Drei Arten zu wecken**, je Gerät kombinierbar:
  - Weckpaket an eine oder mehrere MAC-Adressen, als Broadcast über alle aktiven Netzwerkkarten (optional zusätzliche Zieladresse)
  - Anstoßen: Verbindungsversuch auf einen Port (Standard 445) für Netzwerkkarten mit „Wake on Pattern Match“
  - IPMI über `ipmitool`: erst Zustand abfragen, nur bei „aus“ einschalten; Kennwort verschlüsselt gespeichert
- **Status** – grün/rot mit „zuletzt online vor …“, je Gerät über Ping, TCP-Port, beides, IPMI oder aus; Ports, die Geräte wecken würden (445, 139, 137), sind dafür gesperrt
- **IP automatisch über die MAC** – per ARP-Tabelle bzw. kurzer ARP-Suche im eigenen Netz, falls sich die IP per DHCP ändert
- **Gruppen** – ganze Gruppe wecken oder herunterfahren, zuklappen, umbenennen, sortieren; Geräte und Gruppen per Drag & Drop anordnen
- **„Alle wecken“** – Schalter direkt in jeder Gerätezeile, der Knopf zeigt die Anzahl
- **Herunterfahren und Neustart** – Windows-PCs (optional mit hinterlegtem Benutzer und Kennwort) bzw. Server sanft über IPMI
- **Steuerung per Handy** – die Geräteliste als Webseite für Handy und Tablet (keine App nötig): Anmeldung per QR-Code ohne Kennwort (Einmal-Code) oder mit Kennwort, als App auf dem Startbildschirm; optional verschlüsselt mit eigenem Zertifikat (Datei oder Windows-Zertifikatspeicher, z. B. Let's Encrypt, Erneuerung wird automatisch übernommen) und optional per Portfreigabe aus dem Internet erreichbar (mit Sperre nach falschen Kennwörtern). Damit sie erreichbar bleibt, läuft das Programm im Infobereich weiter und startet auf Wunsch mit Windows (Einstellungen › Start und Hintergrund)
- **Zeitpläne** – z. B. „Server Mo–Fr um 07:00 wecken und um 19:00 herunterfahren“, über die Windows-Aufgabenplanung
- **Sprungliste und Kommandozeile** – Alle wecken, Gruppen und Geräte direkt aus der Taskleiste; `"Wake on LAN.exe" Büro-PC`, `/alle`, `"/gruppe:Server"`, `/herunterfahren Büro-PC` (englisch `/all`, `/group:`, `/shutdown` gehen ebenso); Desktop-Verknüpfungen auf Knopfdruck
- **Benachrichtigungen** – Windows-Meldung, sobald das geweckte Gerät online ist
- **Suche, Verlauf, Export/Import** – Suche nach Name, IP, MAC oder Gruppe; Verlauf aller Aktionen; Geräteliste als XML sichern und übertragen
- **Netzwerksuche** – „Gerät hinzufügen“ › „Im Netzwerk suchen“ findet eingeschaltete Geräte im eigenen Netz (per ARP, mit IP, MAC und Rechnername) und übernimmt sie mit einem Klick
- **Update-Prüfung** – sucht kurz nach jedem Start auf GitHub nach einer neuen Version; „Jetzt aktualisieren“ lädt sie herunter, ersetzt die EXE und startet neu (abschaltbar unter Einstellungen › Updates). Auf Wunsch „Automatisch aktualisieren“: installiert neue Versionen ohne Rückfrage, sobald nichts läuft. Installiert werden nur Updates mit gültiger Signatur des Herausgebers (signiertes Manifest neben dem ZIP im Release)
- **Infobereich (Tray)** – Rechtsklick auf das Symbol öffnet ein Menü mit Status der Handy-Steuerung, Öffnen, Einstellungen, Alle wecken, Mit Windows starten, Info und Beenden; bei neuer Version zusätzlich „Update auf … installieren“
- **Einstellungen als eigene Seite** – Allgemein, Start und Hintergrund, Geräteliste, Fenster, Updates sowie Sichern und Wiederherstellen (Export/Import der Geräteliste)
- **Navigation** – links Geräte, Zeitpläne, Verlauf, Steuerung per Handy und Einstellungen; anpinnbar oder eingeklappt nur mit Symbolen (wie bei Sync Pilot)
- **Übernahme alter Skripte** – liest alte Batch-Skripte ein, z. B. `Wake on LAN (<Gerät>).bat` (eins oder mehrere auswählen, beliebiger Dateiname)
- **Deutsch und Englisch** – Sprache unter „Einstellungen“ › „Sprache“ (Automatisch wie Windows, Deutsch oder English); die Handy-Seite folgt bei „Automatisch“ der Sprache des Browsers

## Installation

1. Unter [Releases](../../releases) die neueste `Wake-on-LAN-<Version>.zip` herunterladen.
2. `Wake on LAN.exe` (mit `Liesmich.txt` und `Readme.txt`) in einen eigenen Ordner mit Schreibrechten entpacken, z. B. `C:\Tools\Wake on LAN`.
3. Starten und Geräte anlegen (oder über „Einstellungen“ › „Geräteliste“ › „Aus alten Skripten übernehmen“ einlesen).
4. Zum schnellen Wecken das Programm an die Taskleiste anheften – die Sprungliste (Rechtsklick) zeigt dann Gruppen und Geräte.

Voraussetzungen: Windows 10 (ab Version 1803) oder 11 mit .NET Framework 4.7.2 oder neuer – ist dort vorhanden. Für IPMI wird `ipmitool` gebraucht (z. B. aus den Dell OpenManage BMC Utilities).
Die Geräteliste liegt unter `%LOCALAPPDATA%\Wake on LAN\Geräte.xml`, der Programmordner bleibt unverändert.

## Selbst kompilieren

`Erstellen.bat` im Hauptordner ausführen. Sie nutzt den C#-Compiler aus dem .NET Framework 4, der bei Windows dabei ist – ein Visual Studio ist nicht nötig.
Die Version wird dabei automatisch hochgezählt (angezeigt als Haupt.Neben, z. B. 1.114; die Dateiversion der EXE trägt zusätzlich das Datum: Haupt.Neben.Jahr.MonatTag), die bisherige EXE wird unter `Backup` gesichert; auf Nachfrage werden die Screenshots in `Screenshots` neu erstellt.

## Projektaufbau

| Pfad | Inhalt |
|---|---|
| `Quellcode\` | C#-Quelldateien (WinForms, .NET Framework 4) und `app.manifest` |
| `Resources\` | Icon, GS-Logo, Beispieldaten `Demo.xml` für die Screenshots und die Handy-Webseite `Web\` (werden in die EXE eingebettet) |
| `Screenshots\` | Bilder für diese Seite, hell und dunkel (erzeugt die `Erstellen.bat`) |
| `Erstellen.bat` | Build-Skript |
| `Liesmich.txt` | Ausführliche Beschreibung und Versionsgeschichte |
| `Readme.txt` | Dasselbe auf Englisch |

## Lizenz

GNU General Public License v3.0 oder später – siehe [LICENSE](LICENSE).

Ausnahme: Das GS-Logo (`Resources\GS-Logo.png`) steht nicht unter dieser Lizenz. Alle Rechte vorbehalten; es darf nur unverändert zusammen mit dem Programm weitergegeben werden.

Dieses Projekt ist nicht mit Microsoft oder Dell verbunden. Genannte Marken gehören ihren jeweiligen Inhabern.

## Autor

Günther Schoder · [www.westmc002.de](https://www.westmc002.de)
