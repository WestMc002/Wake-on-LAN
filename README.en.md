# Wake on LAN

[Deutsche Fassung](README.md) · **English**

Switches on devices on the network – via magic packet, by nudging a port or, for servers, via IPMI (e.g. Dell iDRAC).
In the Windows 11 design (light and dark, with the Windows accent color), with groups, status display, schedules, a jump list in the taskbar and phone control.

| Light | Dark |
|---|---|
| ![Main window, light](Screenshots/hell.png) | ![Main window, dark](Screenshots/dunkel.png) |

<details>
<summary>More screenshots</summary>

| Light | Dark |
|---|---|
| ![Device menu, light](Screenshots/menue-hell.png) | ![Device menu, dark](Screenshots/menue-dunkel.png) |
| ![Edit device, light](Screenshots/geraet-hell.png) | ![Edit device, dark](Screenshots/geraet-dunkel.png) |
| ![Schedules, light](Screenshots/zeitplaene-hell.png) | ![Schedules, dark](Screenshots/zeitplaene-dunkel.png) |
| ![Phone control, light](Screenshots/handy-hell.png) | ![Phone control, dark](Screenshots/handy-dunkel.png) |
| ![About, light](Screenshots/info-hell.png) | ![About, dark](Screenshots/info-dunkel.png) |

The screenshots show made-up sample data and the German interface. They are created automatically during the build (`"Wake on LAN.exe" --screenshots`).
</details>

## Features

- **Three ways to wake**, combinable per device:
  - Magic packet to one or more MAC addresses, as a broadcast over all active network adapters (optional additional target address)
  - Nudge: connection attempt to a port (default 445) for network adapters with “Wake on Pattern Match”
  - IPMI via `ipmitool`: query the state first, switch on only if it is “off”; password stored encrypted
- **Status** – green/red with “last online … ago”, per device via ping, TCP port, both, IPMI or off; ports that would wake devices (445, 139, 137) are blocked for this
- **IP automatically via the MAC** – via the ARP table or a short ARP search in the local network, in case the IP changes via DHCP
- **Groups** – wake or shut down a whole group, collapse, rename, sort; arrange devices and groups by drag & drop
- **“Wake all”** – a switch directly in every device row, the button shows the number
- **Shut down and restart** – Windows PCs (optionally with a stored user and password) or servers softly via IPMI
- **Phone control** – the device list as a web page for phone and tablet (no app needed): sign in via QR code without a password (one-time code) or with a password, as an app on the home screen; optionally encrypted with your own certificate (file or Windows certificate store, e.g. Let's Encrypt, renewals are picked up automatically) and optionally reachable from the internet via port forwarding (with a block after wrong passwords). To stay reachable, the program keeps running in the notification area and starts with Windows if desired (Settings › Startup and background)
- **Schedules** – e.g. “wake Server Mon–Fri at 07:00 and shut it down at 19:00”, via the Windows Task Scheduler
- **Jump list and command line** – Wake all, groups and devices directly from the taskbar; `"Wake on LAN.exe" Office-PC`, `/all`, `"/group:Server"`, `/shutdown Office-PC` (the German names `/alle`, `/gruppe:`, `/herunterfahren` work too); desktop shortcuts at the push of a button
- **Notifications** – Windows notification as soon as the woken device is online
- **Search, history, export/import** – search by name, IP, MAC or group; history of all actions; back up and transfer the device list as XML
- **Network search** – “Add device” › “Search the network” finds switched-on devices in the local network (via ARP, with IP, MAC and computer name) and adds them with one click
- **Update check** – checks GitHub for a new version shortly after every start; “Update now” downloads it, replaces the EXE and restarts (can be switched off under Settings › Updates). Optionally “Update automatically”: installs new versions without asking as soon as nothing is running. Only updates with a valid signature from the publisher are installed (signed manifest next to the ZIP in the release)
- **Notification area (tray)** – right-clicking the icon opens a menu with the phone control status, Open, Settings, Wake all, Start with Windows, About and Exit; with a new version also “Install update to …”
- **Settings as a page of their own** – General, Startup and background, Device list, Window, Updates and Backup and restore (export/import of the device list)
- **Navigation** – Devices, Schedules, History, Phone control and Settings on the left; pinnable or collapsed to icons only (as in Sync Pilot)
- **Import of old scripts** – reads old batch scripts, e.g. `Wake on LAN (<device>).bat` (choose one or more, any file name)
- **German and English** – language under “Settings” › “Language” (Automatic like Windows, Deutsch or English); with “Automatic” the phone page follows the browser's language

## Installation

1. Download the newest `Wake-on-LAN-<version>.zip` from [Releases](../../releases).
2. Extract `Wake on LAN.exe` (with `Liesmich.txt` and `Readme.txt`) into a folder of its own with write access, e.g. `C:\Tools\Wake on LAN`.
3. Start it and add devices (or import them via “Settings” › “Device list” › “Import from old scripts”).
4. For quick waking, pin the program to the taskbar – the jump list (right-click) then shows groups and devices.

Requirements: Windows 10 (version 1803 or later) or 11 with .NET Framework 4.7.2 or later – already included there. IPMI needs `ipmitool` (e.g. from the Dell OpenManage BMC Utilities).
The device list is stored in `%LOCALAPPDATA%\Wake on LAN\Geräte.xml`; the program folder stays unchanged.

## Building it yourself

Run `Erstellen.bat` in the main folder. It uses the C# compiler of the .NET Framework 4 that comes with Windows – Visual Studio is not needed.
The version is counted up automatically (shown as major.minor, e.g. 1.114; the file version of the EXE also carries the date: major.minor.year.monthday), the previous EXE is backed up in `Backup`; on request, the screenshots in `Screenshots` are created again.

## Project structure

| Path | Content |
|---|---|
| `Quellcode\` | C# source files (WinForms, .NET Framework 4) and `app.manifest`; interface texts in German in the code, translations in `L.<code>.cs` (e.g. `L.en.cs`) |
| `Resources\` | Icon, GS logo, sample data `Demo.xml` for the screenshots and the phone web page `Web\` (embedded in the EXE) |
| `Screenshots\` | Images for this page, light and dark (created by `Erstellen.bat`) |
| `Erstellen.bat` | Build script |
| `Liesmich.txt` | Full description and version history (German) |
| `Readme.txt` | Full description and version history (English) |

## License

GNU General Public License v3.0 or later – see [LICENSE](LICENSE).

Exception: the GS logo (`Resources\GS-Logo.png`) is not covered by this license. All rights reserved; it may only be passed on unchanged together with the program.

This project is not affiliated with Microsoft or Dell. Trademarks mentioned belong to their respective owners.

## Author

Günther Schoder · [www.westmc002.de](https://www.westmc002.de)
