WAKE ON LAN
===========

Switches on devices on the network. Replaces the previous scripts
"Wake on LAN (<device>).bat" and the helper program wol.exe by Gammadyne.

Current version: see the About window (click the version number) or
Properties > Details of the EXE (there with the date, e.g. 1.114.2026.1204).

The interface is available in German and English (Settings > Language).
German manual: Liesmich.txt.


WAYS TO WAKE
------------
One or more methods can be switched on per device:

  Magic packet   Classic Wake on LAN (magic packet) to one or more MAC
                 addresses. Sent as a broadcast over all active network
                 adapters (UDP port 9) – naming a specific network adapter,
                 as with wol.exe, is no longer necessary.
                 Optionally an additional target address, e.g. the
                 broadcast address of another network.

  Nudge          Connection attempt to a port (default 445) at the IP
                 address. Wakes network adapters with "Wake on Pattern Match"
                 (as Test-NetConnection did in "All PCs").

  IPMI           Switch on servers via remote management (e.g. Dell iDRAC)
                 with ipmitool. The power state is queried first; only if it
                 is "off" is the server switched on. The password is stored
                 encrypted (Windows data protection, readable only by the
                 current user) and passed to ipmitool in the environment
                 variable IPMI_PASSWORD, not on the command line. If Wake on
                 LAN is running with administrator rights, ipmitool must be
                 located under "Program Files", otherwise it is not started.


STATUS
------
Every 15 seconds (after waking every 3 seconds, for at most 3 minutes),
green = online, red = offline with "last online … ago". Selectable per device
under "Check status via":
  Ping                   default
  TCP port               e.g. 3389 (Remote Desktop), 22 (SSH), 5000 (Synology);
                         for PCs whose firewall blocks ping
  Ping, otherwise TCP port  both, one after the other
  IPMI                   power state of the server
  Off                    no status
Ports 445, 139 and 137 are blocked for the status – a connection attempt
there would wake devices with "Wake on Pattern Match".
If a running Windows PC does not answer ping, enable the firewall rule
"File and Printer Sharing (Echo Request - ICMPv4-In)".

IP automatically via the MAC: if the IP address is left empty and "Otherwise
find the IP automatically via the MAC" is on, the program looks up the current
IP in the Windows ARP table or with a short ARP search in the local network
(wakes nothing, at most every 2 minutes). The IP found is remembered. Works
only in the local network, not across routers or VPN. Cleanest in the long
run: a fixed assignment (DHCP reservation) in the router.


OPERATION
---------
  Navigation                 on the left: Devices, Schedules, History, Phone
                             control, at the bottom Settings and Exit.
                             Pinned with the pin it stays
                             open; unpinned it shows only the icons, ☰
                             expands it, and it collapses again after a
                             choice or when the mouse leaves it (as in Sync
                             Pilot)
  Add device                 button at the top right: "Enter device …"
                             (Ctrl+N) or "Search the network …"
  Search the network         finds switched-on devices in the local network via
                             ARP (wakes nothing, also with blocked ping) with
                             IP, MAC and computer name; devices already in the
                             list are marked. Select one device: opens "Add
                             device" already filled in; several: they are
                             added directly (magic packet to the MAC, IP with
                             automatic search via the MAC). Switched-off
                             devices do not appear – so switch them on first.
                             Network: choose one of your own networks (home
                             network first) or enter From/To yourself (up to
                             4096 addresses) and click "Search" (Enter)
  Edit                       double-click the device
  Device menu                right-click the device: Wake, Edit, Duplicate,
                             Move up/down, Desktop shortcut, Delete
  Wake all                   all devices whose "Wake all" switch is on in
                             their row (the number is shown on the button)
  Groups                     Right-click the list > New group, enter the
                             group when editing, right-click > Move to
                             group, or drag the device with the mouse onto
                             the group heading.
                             Each group has a heading with "Wake group";
                             clicking the heading collapses/expands it,
                             right-click: Move up/down, Sort devices (name,
                             IP address), Rename, Shortcut, Dissolve
  Dragging with the mouse    device onto another device: place it before/after
                             it (also into another group); group heading onto
                             another: order of the groups
  Check status               check now (F5)
  Search                     field above the list (Ctrl+F, Esc clears): name,
                             IP, MAC or group
  Shut down                  right-click > Shut down / Restart (Windows) or
                             Shut down via IPMI (soft, ACPI); group menu >
                             Shut down group. For Windows, store a user (e.g.
                             Office-PC\Admin) and password under "Edit
                             device"; the password is stored encrypted. The
                             user needs administrator rights on the target.
                             On the target PC: allow the firewall rules
                             "Remote Shutdown" or RPC; for local accounts run
                             once
                             reg add HKLM\SOFTWARE\Microsoft\Windows\
                             CurrentVersion\Policies\System /v
                             LocalAccountTokenFilterPolicy /t REG_DWORD /d 1 /f
  Jump list                  right-click the pinned program in the taskbar:
                             Wake all, groups and devices directly
  Notifications              Windows notification when the woken device is
                             online (or is not after 3 minutes) – in the
                             window only if it is not in the foreground; can
                             be switched off under "Settings"
  Schedules                  Navigation > Schedules: e.g. wake group Server
                             Mon–Fri 07:00 and shut it down at 19:00; stored
                             as "Wake on LAN - …" in the Windows Task
                             Scheduler and runs while you are signed in.
                             Change via the pencil or by double-clicking.
                             Shutting down works for groups and single devices
                             (without asking), not for "All"
  History                    Navigation > History: when what was woken, came
                             online, was not reached or was shut down
  Export/import              Settings > Backup and restore (export/import the
                             device list; XML, without IPMI passwords – they
                             can only be read under your Windows user and
                             must be entered again)
  Settings                   at the bottom of the navigation (gear): its own
                             page in the window with "Save" and "Cancel".
                             General: language, notifications. Startup and
                             background: Keep running in the notification
                             area, Start with Windows. Device list: Desktop
                             shortcut "Wake all", Import from old scripts.
                             Window: Remember window position, Default size.
                             Updates: Check automatically, Update
                             automatically. Backup and restore: Export and
                             import the device list, Open device list folder
  Right-click the list       (empty area): Add device, Search the network,
                             New group, Sort (name, IP address, "Wake all"
                             first)
  Window                     always opens centered on the screen it was last
                             on (if that screen is gone: on the screen with
                             the mouse pointer); size and "maximized" are
                             remembered, also with a different display scale.
                             With Settings > Remember window position (off
                             by default) it opens where it was last
  Language                   Settings > Language: Automatic (like the Windows
                             display language, or English if it is not
                             available), Deutsch or English; more languages
                             are added when someone contributes them. Applies
                             after a restart (offered right away). The
                             history (older entries too) and new schedules in
                             the Task Scheduler follow the program's
                             language. With “Automatic” the page on the phone
                             follows the browser's language; a fixed choice
                             applies there as well (right after saving).
                             Technical details stay in German
  Updates                    Shortly after every start the program quietly
                             checks GitHub for a new version (about 15 s
                             later, also when it starts only in the
                             notification area); if it keeps running in the
                             notification area, it looks again every 6 hours
                             (at most once in 20 hours). If there is a new
                             version, a notification bar appears at the top
                             (in the notification area also a message):
                             "Update now" downloads the ZIP, closes the
                             program, replaces the EXE, Liesmich and Readme
                             and restarts (device list, schedules and
                             settings are kept; program folder without write
                             access: Windows asks for administrator rights).
                             "Release page" opens GitHub, "Later" hides the
                             notice.
                             About window (click the version): result of the
                             last check ("Automatic check off" when switched
                             off), "Check now" (with a new version "Update").
                             Settings > Updates: "Check automatically" and
                             "Update automatically".
                             "Update automatically" (off by default, only
                             together with "Check automatically"): if the
                             automatic check finds a new version, it is
                             installed without asking and the program
                             restarts - in the notification area if the
                             window was closed before. If a device is being
                             woken, a dialog is open or the page has unsaved
                             changes, it waits and tries again every 5
                             minutes. If the program is located under
                             "Program Files", Windows asks for administrator
                             rights with every update.
                             From the confirmation of an update on, no new
                             wake or shutdown starts (not even from the
                             phone). If a task, a schedule or a command-line
                             call is still running, the update waits for it
                             for up to 5 minutes and is postponed otherwise.
                             Signature: besides the ZIP, every release
                             contains a manifest with the checksum, signed by
                             the publisher. Wake on LAN only installs an
                             update if this signature is valid; otherwise it
                             only offers the release page.
                             If Wake on LAN is running with administrator
                             rights, it restarts itself with standard rights
                             for the update and installs there (by hand with
                             a confirmation). If the PC has no standard
                             rights (User Account Control off, built-in
                             "Administrator" account on Windows Server), it
                             updates with administrator rights via a
                             protected working folder.
                             If an update was interrupted (e.g. crash or
                             power failure), "Update now" offers to restore
                             the previous version.
                             If Wake on LAN does not start again after an
                             update (e.g. blocked by Windows Security), a
                             message appears; please start it manually then.
                             Only the public release list (api.github.com)
                             is queried, without sign-in and without personal
                             data. In the project folder (with Erstellen.bat)
                             nothing is replaced automatically

PHONE CONTROL
-------------
Navigation > Phone control: Wake on LAN additionally shows the device list as a
web page. On the phone (or tablet, another PC) scan the QR code and wake –
no app of its own is needed. The page shows groups, status (green/red,
refreshed every 3 seconds), "Wake all", "Wake group", "Wake" per device and,
via "…", Shut down, Restart or Switch off via IPMI (with confirmation).
Light/dark like the phone, accent color like Windows.

The dialog: settings (switches) on the left, QR code, link, instructions and
Windows Firewall on the right.

Setup:
  1. Switch "Website for phone and tablet", port (default 8770) and a password under
     "Set …" (at least 8 characters, enter it twice).
  2. "Address for the phone": computer name, IP address or domain/DynDNS name
     – the link and QR code in the dialog are built from it.
  3. Save. The program creates the Windows Firewall rule "Wake on LAN (Handy)"
     for the port when asked (administrator rights). It applies only to TCP,
     only to this program and only in private and domain networks; without
     "Reachable from the internet too" only for addresses from the home
     network and via VPN. A rule widened by hand (more ports, all programs,
     public networks, internet addresses) is reported by the dialog as too
     wide – "Allow …" creates it again.
     If another firewall program is also active (e.g. ESET), the dialog shows
     it – incoming TCP on the port must be allowed there as well (or the home
     network must be classified as trusted).
     "Test connection" opens the page via the address entered (name, port,
     certificate). The test runs on the PC itself and therefore does not pass
     through its firewall; whether other devices get through is shown as soon
     as a phone has connected ("Last connected").
  4. Scan the QR code with the phone camera – the phone is signed in at once,
     without a password, and stays signed in. The QR code contains a one-time
     code (valid for 10 minutes and only once, renewed automatically while the
     dialog is open; becomes invalid as soon as the dialog is closed). The QR
     code only shows the one-time code once phone control is running with
     these settings – so when setting up for the first time, open the dialog
     again after saving. Without a camera: open the link and enter the
     password.
     In the browser menu "Add to Home screen" or "Install app": it then opens
     like an app (without the browser bar only with HTTPS).
  "Sign out all phones" (or a new password) signs out all phones.

Running in the background (Settings > Startup and background, independent of phone control;
needed so that the phone page stays reachable): with "Keep running in the
notification area when closed" the X only closes the window; the program stays active with an icon in
the notification area. Right-click: name, version and phone control status at
the top, then Open, Settings … | Wake all | Start with Windows | About Wake on
LAN, Exit (with a new version "Install update to x …" above them).
"Start with Windows" starts it directly in the notification area at sign-in
(entry "Wake on LAN" under Startup, called with /hintergrund).
In the background, the status of the devices is only checked while a phone has
the page open or a device is being woken. Best on a PC that is always on.

Without HTTPS (unencrypted, home network only): from version 1.148 only when
"Allow unencrypted on the home network (HTTP)" is turned on (taken over once
for an existing setup without HTTPS). On the same network, the password, QR
code and sign-in can be read; the phone therefore only stays signed in until
the browser is closed, at most 12 hours.
Sign-ins over HTTP are never valid over HTTPS and vice versa; they are revoked
when switching to HTTPS. After the update to 1.149 every phone has to sign in
once again.

Encryption (HTTPS): certificate e.g. from Let's Encrypt – either from the
  Windows certificate store (just enter the domain; it is searched for under
  "Personal" of the user and the computer as well as "Web Hosting"; the newest
  valid certificate with a private key is always used, renewals e.g. by
  win-acme are picked up every 30 minutes; if it is stored for the computer,
  your own user needs read access to the private key: certlm.msc >
  certificate > All Tasks > Manage Private Keys) or as a certificate file:
  .crt/.pem/.cer with a private key (.key/.pem, unencrypted, RSA or ECDSA; if
  it lies next to it, it is suggested) or .pfx/.p12 with a password.
  Preferably the file with the whole chain (fullchain); otherwise Windows
  loads the intermediate certificates. The name in the certificate must match
  the "Address for the phone". A renewed certificate (same file) is picked up
  automatically, without a restart. If the certificate file is on the network
  or behind a redirection (e.g. OneDrive), Wake on LAN does not read it on its
  own: at program start, phone control then does not start (please click
  "Save" or put the file in a local folder), and a renewed certificate is not
  picked up automatically. Anyone opening the page with http:// is redirected
  to https://. In the home network, the name must point to this PC or the
  router (e.g. Fritzbox: port forwarding also applies in the home network, or
  a local DNS entry).

Access on the go:
  - Via VPN into the home network (e.g. Fritzbox/WireGuard): nothing else
    needed.
  - Via port forwarding in the router: switch on "Reachable from the
    internet too" (HTTPS only) and forward the TCP port to this PC in the router;
    enter the DynDNS name from the certificate as the address. The password
    must then have at least 12 characters. Protection: after 5 wrong
    passwords (or QR codes) an address is blocked for 10 minutes; after 10
    failed attempts within an hour from the same network, this network is
    throttled for 30 minutes; with very many failed attempts from many
    networks only one attempt every 30 seconds (not for networks without
    failed attempts); the home network keeps working. Sign-ins and blocks are
    recorded in the history.
  Without this option the page only accepts connections from the home network
  or via VPN (private addresses); requests from the internet are dropped at
  once.

Import from old scripts: choose one or more scripts (*.bat, *.cmd); the file
name does not matter. The MAC addresses, the IPMI details including the
password file and, from a collection script such as
"Wake on LAN (Alle PCs).bat", membership in "Wake all" and the devices to
nudge are imported. Scripts that call a wake program with a MAC address
("...\Program.exe" <MAC> [<IP address>]) are read as well: one device per
call, the name comes from the ECHO line before it, the IP address becomes the
additional target address.
Existing devices with the same name stay unchanged.


COMMAND LINE
------------
  "Wake on LAN.exe"                     open the window
  "Wake on LAN.exe" Office-PC           wake a device (name as in the list)
  "Wake on LAN.exe" Office-PC Game-PC   several devices
  "Wake on LAN.exe" /all                all devices of "Wake all"
  "Wake on LAN.exe" "/group:Server"     all devices of a group
  "Wake on LAN.exe" /shutdown Office-PC
  "Wake on LAN.exe" /shutdown "/group:Server"
                                        shut down instead of wake, without
                                        asking (not with /all)
  "Wake on LAN.exe" /background         start only in the notification area
                                        (for the autostart)
  "Wake on LAN.exe" /?                  help

The German names work too: /alle, "/gruppe:Server", /herunterfahren and
/hintergrund. Shortcuts, schedules and the autostart use the German names.

Without a window. A Windows notification shows "Waking …" and later
"… is online (after 42 s)"; the icon in the notification area then disappears
on its own. Exit code 0 = OK, 1 = error. The program creates suitable shortcuts
on the desktop itself (right-click > Desktop shortcut).


FILES
-----
  Device list    %LOCALAPPDATA%\Wake on LAN\Geräte.xml
                 (created only when saving for the first time)
  History        %LOCALAPPDATA%\Wake on LAN\Verlauf.log (stored in German,
                 shown in the language set)
  Phone          settings in Geräte.xml (password only as a check value,
                 certificate password encrypted; not in the export). The
                 private key of a PEM file is stored as the Windows key
                 "Wake on LAN HTTPS" of the user.
  Manual         Liesmich.txt (German) and Readme.txt (English) next to the
                 EXE; the About window opens the manual in the language set
  Program        Wake on LAN.exe, requires .NET Framework 4.7.2 or later
                 (included in Windows 10 from version 1803 and in Windows 11)


VERSIONS
--------
  1.153          With administrator rights, folders, the manual and web pages
                 are only opened if they are certain to get the rights of the
                 Windows shell; if that is not possible, nothing is opened
                 and a message gives the reason, e.g. if the Windows shell
                 belongs to another account or is itself running with
                 administrator rights
  1.151          Own files: if the folder is on a drive created with SUBST,
                 it is rejected before anything is created there (previously
                 an empty folder was left behind)
  1.150          Message if Wake on LAN does not start again after an update
                 (e.g. blocked by Windows Security). With administrator
                 rights: ipmitool is only started if it is located under
                 "Program Files"; folders, the manual and web pages are
                 opened by Explorer with standard rights; when saving its
                 own files, every folder in the path is checked one by one.
                 The German texts now use one word for "password" everywhere
  1.149          Device list unreadable, damaged or from a newer version:
                 Wake on LAN no longer overwrites the file but asks at
                 startup: "Start over" (the old file is kept as a copy),
                 "Continue without saving" or "Exit". Phone control:
                 sign-ins are only valid on the connection type they were
                 issued for (HTTP or HTTPS); when switching to HTTPS, all
                 sign-ins issued over HTTP are revoked. Every phone has to
                 sign in once again after the update. Fixed time limits and
                 size limits for connections to the phone page and for
                 answers from ipmitool. Own files (device list, history,
                 sign-outs) are saved more safely, also with administrator
                 rights. Update and restore: the scripts no longer compile
                 source code in the temp folder with administrator rights.
                 Text and icon sit exactly in the middle of the buttons
  1.148          Phone control without HTTPS only when "Allow unencrypted on
                 the home network (HTTP)" is turned on (existing setups
                 without HTTPS keep it); over HTTP the phone only stays
                 signed in until the browser is closed, at most 12 hours,
                 older sign-ins over HTTP no longer apply. Icons following
                 the uniform list: "Later" in the notice bar with a clock,
                 "Release page" with a globe, "Allow …" (Windows Firewall)
                 with the share icon. The folder buttons next to the fields
                 for ipmitool, certificate and key are square and as tall as
                 the field (tooltip "Browse …")
  1.143          Buttons in a uniform look: "Cancel" and "Save" as well as
                 the buttons in dialogs have the same size (120 × 36 points,
                 both wider for longer text), "Save" with a disk, "Apply"
                 and "OK" with a check mark. Buttons in the settings rows
                 slightly smaller, with a matching icon (e.g. export,
                 import, restore). Icons 16 points in size and exactly in
                 the middle of the button. Phone control: messages after an
                 action in the look of the info line with an icon; success
                 disappears after 5 seconds, errors stay
  1.142          Info and status lines in a uniform look: one line with
                 rounded corners, icon and status colour (success green,
                 note blue, warning orange, error red), shortened text in
                 the tooltip. Success messages disappear after 5 seconds,
                 warnings and errors stay. Applies to the line at the
                 bottom of the main window, the network search and the
                 pages with "Save". Interface texts restructured (the
                 basis for further languages contributed by others); the
                 language code is now stored, older versions read it too.
                 The settings cards grow with the window width (previously
                 at most 1200 points wide)
  1.141          Narrow window: the device name was missing from the list
                 because the switch, status and "Wake" took up the whole
                 width. Now there is always room for the name; if needed
                 the status column gets narrower and the "Wake all" switch
                 appears without text (explained in the tooltip). The
                 network search uses all the space in a larger window (list
                 wider and taller)
  1.140          Import from old scripts: you now choose the scripts
                 themselves (one or more, any file name) instead of a
                 folder. Scripts that call a wake program with a MAC address
                 are read as well (several devices in one script, name from
                 the ECHO line). If no device is found, the message now says
                 more precisely why
  1.139          If an approved update was not installed after the restart
                 (no update anymore, a different release declined or the
                 installation failed), the program now simply carries on
                 and checks for updates as after every start
  1.138          Phone page in the same style as the program: the devices are
                 shown in one card with a grey column header, groups as tinted
                 rows and fine separator lines
  1.137          A device dragged onto a group heading is now placed there in
                 alphabetical order (previously at the end of the group).
                 Context menus have a little more space below the last item
  1.136          Lists in a uniform style: the device list is now a card with
                 a grey column header. Clicking “Device” sorts by name (A–Z,
                 click again: Z–A); you can still change the order by dragging
                 afterwards. New: Settings › Device list › Row height
                 (Compact, Normal, Large). The history also has a grey column
                 header with a little space below it and below the last row.
                 The device list and the network search have the same slim
                 scroll bar as the history. Context menus have as much space
                 below the last item as above the first. During an update the
                 running version is recognised more reliably, even when it
                 runs with administrator rights
  1.126          History: the same space below the column titles as below the
                 last row. Dark mode: pages such as “Edit device” and “Phone
                 control” now also have a dark scroll bar when the window is
                 too small
  1.124          History: frame with rounded corners like all other cards;
                 slim scroll bar like in Windows 11 (only the thumb, wider on
                 hover) instead of the grey bar
  1.120          Page on the phone: with the language set to “Automatic” it
                 follows the browser's language instead of the program's; a
                 fixed choice (Deutsch or English) applies to the window and
                 the phone. The PC's answers (status, messages, errors) also
                 come in this language
  1.119          Update from an instance with administrator rights: the order
                 to the newly started instance now names the version and the
                 SHA-256 of the update from the signed manifest. Only exactly
                 this update is installed without asking; if another one has
                 been released in the meantime, Wake on LAN asks again. When
                 the update finishes, the restart helper waits at most
                 2 minutes for the installer to end, even if its start time
                 cannot be read
  1.118          Update from an instance with administrator rights: the old
                 instance hands the order to the newly started instance over a
                 channel of its own with a one-time ID, accessible only to the
                 own user account, and only exits after its confirmation. A start
                 with “--aktualisieren” without this order no longer installs
                 anything
  1.117          History: rows a little taller, more space between the header
                 and the first row and below the last row
  1.114          Shorter version number: only the major and minor version
                 are shown (e.g. 1.114) – in the badge, the tray menu, the About
                 window, the notification bar, on the phone page and on GitHub
                 (release, ZIP and manifest). The full number with the date is
                 still in the file properties of the EXE and in the tooltip of
                 the version in the About window
  1.113.2026.1204 Settings as a page of their own in the window (General,
                  Startup and background, Device list, Window, Updates,
                  Backup and restore; every row with an explanation) with
                  "Save" and "Cancel"
                  instead of a menu; Add device, Search, New group and Sort
                  via right-click in the list
                  Notification area menu as in the other programs: header
                  with name, version and phone control status; Open,
                  Settings … | Wake all | Start with Windows | About Wake on
                  LAN, Exit ("Phone control" is in the window's navigation);
                  "Install update to x …" is at the bottom above "About"
                  About window without the switches "Check automatically" and
                  "Update automatically" (now only under Settings > Updates)
                  "Keep running in the notification area" and "Start with
                  Windows" moved from Phone control to Settings > Startup and
                  background and
                  now also work without phone control (until now it only kept
                  running with phone control switched on – that stays as it
                  was); switches in the tray menu keep it open; a new version
                  also shows in the header ("v1.91 → 1.92"); left click on
                  the icon only opens the window (the update only starts by
                  clicking the notification); "ADMIN" badge with
                  administrator rights; "Exit" is always below "Settings" in
                  the navigation
                  Own icon for waking (network) in buttons, menus and on the
                  phone page; the power button now only stands for shut down
                  and exit
                  Window:
                  - opens centered on the screen it was last on (if that
                    screen is gone: on the screen with the mouse pointer)
                  - remembers whether it was maximized; the size is
                    converted for a different display scale and saved
                    shortly after dragging
                  - Settings > Remember window position (off by default):
                    the window opens where it was last
                  - Settings > Restore default size
  1.90.2026.1203 A window that had become too tall through earlier updates
                 is reset to the standard height once at the first start
                 (a smaller saved height is kept)
  1.89.2026.1203 Window size: the window grew by the height of the "New
                 version" notification bar with every update, because it
                 did not shrink again afterwards and the size is saved;
                 now it shrinks again, and the size is saved without the
                 bar (drag a window that is already too large smaller once
                 by hand)
  1.88.2026.1202 History, schedules and command line in both languages:
                 - the history appears in the language set, older entries
                   too; it is still stored in German
                 - new and changed schedules are named in the language set
                   in the Task Scheduler; existing ones keep their name
                   until they are edited
                 - English command-line parameters: /all, /group:,
                   /shutdown, /background (the German ones keep working)
  1.87.2026.1202 German and English:
                 - the interface is now also available in English;
                   Settings > Language: Automatic (like Windows), Deutsch
                   or English, applies after a restart
                 - the page on the phone follows the program's language
                 - English manual Readme.txt in the ZIP; the update
                   replaces it like Liesmich.txt
                 - history, names of the schedules in the Task Scheduler
                   and technical details stay in German
  1.85.2026.1130 Update only when nothing is running any more:
                 - from the confirmation of an update on, no new wake or
                   shutdown starts, not even from the phone
                 - running tasks, schedules and command-line calls are
                   waited for before the download (up to 5 minutes) and
                   checked again right before the replacement; otherwise
                   the update is postponed
  1.84.2026.1129 Restart for the update via the Windows shell:
                 - if Wake on LAN runs with administrator rights, Explorer
                   now starts the program with standard rights for the
                   update (like a double-click); Wake on LAN no longer takes
                   over other access rights for this. Background: some
                   virus scanners had wrongly reported version 1.83 as
                   malware because of the previous method.
                 - the old instance only exits once the new one is running
  1.83.2026.1129 Start next to an instance with administrator rights:
                 - no more crash when Wake on LAN is started normally while
                   it is already running with administrator rights
                 - the restart for the update waits up to 10 seconds until
                   the old instance with administrator rights has exited
  1.81.2026.1128 Security:
                 - restart for the update only in your own user account; if
                   the Windows shell belongs to another account, a notice
                   to start Wake on LAN normally in that account
                 - the restarted instance only installs once the old one
                   has demonstrably exited
                 - files are read in one access with a size limit (update
                   data, device list, import, certificate, history)
                 - cleanup of old update folders never with administrator
                   rights and only without redirection or network
  1.78.2026.1127 Security:
                 - update with administrator rights without a restart only
                   if Windows clearly knows no standard rights (User
                   Account Control off or built-in "Administrator"
                   account); if unclear, the notice to start Wake on LAN
                   normally remains
                 - throttling of wrong sign-ins: a fixed upper limit is
                   never exceeded; the addresses quiet for the longest
                   time are forgotten first
  1.77.2026.1127 Update from an instance with administrator rights:
                 - Wake on LAN restarts itself with standard rights for the
                   update and then installs (by hand with a confirmation,
                   "Update automatically" without)
                 - without standard rights (User Account Control off,
                   built-in administrator account) update with
                   administrator rights via the protected working folder;
                   a restore is possible there as well
  1.76.2026.1126 Firewall and checks according to the rules of 25 Nov:
                 - firewall rule without internet access only for the home
                   network and VPN, without edge traversal; rules that are
                   too wide are reported
                 - checks of scripts, certificates and update data with a
                   time limit; anything that cannot be checked clearly is
                   rejected
  1.75.2026.1125 Self-update and security according to the rules of 25 Nov:
                 - update and restore on the level of RDP Pilot 1.59;
                   control files are read with a limit
                 - if a restore returns to a version before 1.73, the
                   restart helper shows the result itself
                 - if the update process can only be tracked by its number
                   (UAC with another administrator account), there is no
                   restart after 2 minutes without a result; the working
                   folder stays until the end is confirmed
                 - result per attempt in the working folder; the restart
                   helper also recognizes the update by its start time
                 - an open update from version 1.72 (without checksums) is
                   not reset with administrator rights; instead a notice
                   to reinstall
                 - ipmitool: unknown drives count as network
                 - the firewall notice also names other firewalls (e.g.
                   ESET) with the port to allow
                 - a certificate for HTTPS on the network or behind a
                   redirection is not loaded automatically
  1.73.2026.1122 Self-update according to the new rules (template Dock Pilot):
                 - restore journal in the new format with plan, checksum of
                   every backup and durable writing; if it is incomplete or
                   contradictory, nothing is cleaned up silently
                 - the restore checks the whole journal beforehand, holds
                   the same lock as the update and reports "not completed"
                   instead of an error after an interruption midway
                 - under "Program Files": the restart helper starts first
                   and confirms the update; only then may it change files
                 - result of each update in a file of its own
                 - write test with a random name
                 - import of the device list: duplicate names are rejected;
                   existing devices keep their IPMI and shutdown settings
                   from this PC
                 - ipmitool is only started as an .exe, not from the network
                   and not via redirections; firewall rule via fixed system
                   paths
                 - Erstellen.bat stops if it is started from a backup
  1.72.2026.1122 Self-update secured (global rule):
                 - download limited (response from GitHub at most 1 MB, ZIP
                   at most as large as stated and never over 64 MB)
                 - no update while Wake on LAN runs with administrator
                   rights
                 - update script as a file with a verified checksum, only a
                   short loader on the command line
                 - EXE and Liesmich are written directly from the verified
                   ZIP into a helper file and then replaced in one step;
                   journal and backup per file
                 - interrupted update: if nothing was changed, it is
                   cleaned up silently; otherwise "Update now" offers to
                   restore the previous version
                 - restart only after the end of the update is confirmed;
                   error messages short and without technical terms
                   (details in the history)
  1.69.2026.1121 Security:
                 - updates: only the matching release asset, the checksum
                   (SHA-256) is verified, only the EXE and Liesmich are
                   taken over; with administrator rights the work is done
                   in a protected folder, the restart always runs with
                   standard rights
                 - import: the ipmitool path and IPMI passwords are no
                   longer taken from import files (password file only from
                   the chosen folder); when replacing, the password is only
                   kept if the BMC address and user are the same
                 - phone control: every phone gets its own sign-in (valid
                   for 180 days, "Sign out" revokes it); stricter checking
                   of requests, fixed time limits, at most 8 connections
                   per device; password stored with stronger protection;
                   wrong attempts from the internet are throttled instead
                   of blocking for an hour.
                   Signed-in phones have to sign in again once.
                 - after a further review: throttling per network instead
                   of for all together; sign-outs are stored safely; the
                   Windows password for shutting down is not taken over on
                   import; update also with a renamed EXE; with
                   administrator rights no more file work in the Temp
                   folder; the sign-in page on the phone points out with
                   HTTP that the password can be read on the network
                 - signed updates only: the release contains a signed
                   manifest; without a valid signature nothing is
                   installed. Only one update at a time, a working folder
                   of its own per attempt, PowerShell only from the Windows
                   folder
                 - import device list: preview of all devices before the
                   import (preselection "Cancel"); IPMI and shutdown only
                   with a switch of their own; limits for file size and
                   number; if saving fails, the old list stays
                 - notification bar "New version" on two lines when space
                   is short
                 - third review: on import the IP found last is not taken
                   over, the Windows password is only kept with the same
                   fixed address; if saving a sign-out fails, the phone
                   reports it and stays signed in (try again); the shared
                   throttling from the internet only affects networks with
                   wrong attempts
                 - fourth review: the list of wrong sign-in attempts is
                   cleaned up regularly and has a fixed upper limit
  1.68.2026.1119 Notification bar "New version": buttons without light corners
                 on the tinted bar
  1.67.2026.1118 Footer: spacing of name and website adjusted at 100 % and
                 125 % display scale (too tight before)
  1.66.2026.1116 Footer: name and website on the right a little closer
                 together, as high as the logo next to them
  1.65.2026.1116 Update check shortly after every start (without the 20-hour
                 lock); new switch "Update automatically" in the About window
                 (off by default): installs new versions without asking as
                 soon as nothing is running, and restarts (in the notification
                 area if the window was closed)
  1.64.2026.1113 About window, row "Updates" rearranged: button next to both
                 lines, short messages ("No connection.", "No response."
                 etc.) with expandable "Details"; without a final version on
                 GitHub, "Pre-releases only" appears instead of an error
  1.63.2026.1111 Navigation (unpinned) also expands when the mouse rests on it
                 briefly; with several screens, menus stay on the screen
                 where they are opened
  1.62.2026.1111 Question "Discard changes?" when Phone control, Edit device or
                 Edit schedule is left with unsaved changes or the window is
                 closed
  1.61.2026.1111 Phone control: card of its own "Status" (Test connection,
                 firewall), three columns in wide windows; tooltips: margin
                 on the right as large as on the left; screenshot "Phone
                 control" no longer cut off at the bottom
  1.60.2026.1111 Tooltips more compact (margin 8 × 5) and visible for 15
                 instead of 5 seconds
  1.59.2026.1111 New schedule/Edit schedule uses the whole width: cards "What"
                 and "When" side by side, buttons below on the right
  1.58.2026.1111 Schedules: edit (pencil or double-click), also for shutting
                 down groups and devices (command line: /herunterfahren),
                 time everywhere as "07:00"; device list: when space is short,
                 whole details are dropped instead of "Po…", all are in the
                 tooltip; Phone control: "Test connection"; screenshots show
                 the views in the main window
  1.57.2026.1110 Phone control: "Save" stays on the page and shows a short
                 green message with the link; the status is only shown after
                 the web server has started (no more "unknown error")
  1.55.2026.1109 New schedule: the time can also be entered as "0700", "700",
                 "7" or "19.45" and becomes HH:MM automatically; schedules use
                 the whole width in the main window (without "Close");
                 screenshot of the schedules for GitHub
  1.52.2026.1109 Choosing a folder (Import from old scripts) with the modern
                 Windows folder dialog; tooltips matching light and dark;
                 Phone control: no more flicker when switching (e.g.
                 certificate file/certificate store) while the page is
                 scrolled
  1.50.2026.1109 Add/edit device, Find device on the network and New schedule
                 open in the main window instead of a window of their own
                 (cards in 1–3 columns depending on the window width);
                 buttons "Cancel" on the left, "Save" on the right; Enter
                 also saves in "Edit device" (except in the MAC field);
                 messages and questions in the program design (light/dark)
                 instead of the standard Windows window
  1.47.2026.1105 Settings pages with "Save" and "Cancel" (changes only apply
                 when saved); Phone control: "In the background" on the right
                 below "Open on the phone", notes and descriptions complete,
                 as a window of its own fitting the screen; version badge
                 with more space to the name; in the notification area check
                 for updates every 6 hours, clicking the message starts the
                 update, "Install update to x …" at the top of the menu; safe
                 restart after the update
  1.32.2026.1105 About window: updates with an icon for the state, last check
                 on a second line and button "Check now" or "Update"; switch
                 "Check automatically" aligned; navigation icons 14 pt, pin
                 12 pt (as in Sync Pilot); version badge centered to the
                 name; button "Close" dropped (X or Exit in the navigation);
                 phone page: version at the top (tapping shows info with logo
                 and copyright, footer dropped), groups as a card, "…" to the
                 left of "Wake"; Schedules, History and Phone control open in
                 the same window instead of a window of their own; Phone
                 control laid out as in Sync Pilot (cards Control, In the
                 background, HTTPS, Internet on the left, "Open on the phone"
                 on the right, stacked when narrow)
  1.26.2026.1105 Update check via GitHub as in Fensterpositionen: at most once
                 a day, notification bar with "Update now" (self-update with
                 restart), "Release page" and "Later"; state, "Check now" and
                 automatic check in the About window
  1.23.2026.1105 Navigation on the left as in Sync Pilot: collapsible and
                 pinnable (Devices, Schedules, History, Phone control,
                 Settings, Exit – icons as in Sync Pilot) instead of the
                 button "…" at the top right;
                 buttons "…" on devices and groups removed (menu via
                 right-click, also over the buttons of the row)
  1.21.2026.1104 Network search only starts with "Search"; selection field
                 "Network" and button "Search" with a fixed width
  1.20.2026.1104 Network search: choose a network (home network first) or
                 enter a range From/To; result list in columns (name, IP,
                 MAC) without cut-off texts
  1.19.2026.1104 Add device via a network search (IP, MAC and computer name of
                 the switched-on devices in the local network)
  1.18.2026.1103 "Phone control" in three columns (settings, HTTPS, phone side
                 by side) – now also fits Full HD screens, where Save/Cancel
                 were cut off before
  1.17.2026.1103 Rebuilt (screenshots), otherwise like 1.16
  1.16.2026.1102 Schedule: weekdays as toggle buttons (no longer fitted into
                 the window with the new switches); switches in "Edit device"
                 aligned right; certificate also searched for in the store
                 "Web Hosting" (win-acme), notice when access to the key is
                 missing; the one-time code of the QR code becomes invalid
                 when the dialog is closed; the firewall check no longer
                 reports "Public" because of an additional adapter (e.g.
                 Hyper-V, VPN) and shows other firewall programs (e.g. ESET)
  1.15.2026.1102 Phone control: switches instead of check boxes; the QR code
                 signs the phone in without a password (one-time code,
                 10 minutes, renews itself); enter the password twice via
                 "Set …"; certificate also from the Windows certificate store
                 (by domain)
  1.14.2026.1102 Phone control: device list as a web page for phone and tablet
                 (password, QR code, as an app on the home screen), optionally
                 encrypted with your own certificate (e.g. Let's Encrypt,
                 picked up automatically after renewal) and optionally
                 reachable from the internet (port forwarding, with a block
                 after wrong passwords); firewall rule at the push of a
                 button; keep running in the notification area and start
                 with Windows (/hintergrund); only one program window (a
                 second start brings the running one to the front); a moved
                 autostart entry is switched to the new folder like the
                 schedules
  1.13.2026.1102 Program moved: schedules with a program path that no longer
                 exists are switched to the new folder automatically at start
                 (the jump list is rewritten anyway)
  1.12.2026.1101 The dark title bar is kept even when Windows rebuilds the
                 window; selection fields ("Check status via", schedule
                 target) with text on the left and arrow on the right; label
                 "TCP port for the status" no longer cut off
  1.11.2026.1101 Screenshots: error in the sample data fixed (Demo.xml)
  1.10.2026.1101 Preparation for GitHub (README.md, .gitignore, examples in
                 texts with neutral device names)
  1.9.2026.1101  Shut down with a stored user and password per device (stored
                 encrypted, sign-in via IPC$ and a Windows function instead
                 of shutdown.exe, clearer error messages)
  1.8.2026.1101  Status selectable per device (ping, TCP port, both, IPMI,
                 off); IP automatically via the MAC (ARP); jump list in the
                 taskbar; Windows notifications (also when waking via the
                 command line, jump list and schedule); shut down and
                 restart (Windows or IPMI, also a whole group); search field;
                 "last online" and history; export and import the device
                 list; schedules via the Windows Task Scheduler; window "Edit
                 device" in three columns
  1.7.2026.1101  Group menu > Sort devices: order the devices of a group by
                 name or IP address; switch "Wake all" directly in every
                 device row (instead of a yellow tag), the button shows the
                 number ("Wake all (4)"); the window starts larger
                 (1040 × 820)
  1.6.2026.1101  Move devices into groups and reorder them by drag & drop,
                 sort groups by drag & drop or menu, "New group" in the menu
                 at the top (empty groups possible), Sort > Groups by name
  1.5.2026.1101  Groups: group devices, wake a whole group (also via a
                 shortcut or /gruppe:<name>), collapse, rename and dissolve
                 groups; Move up/down within the group
  1.4.2026.1101  Device rows on one line: name, tag and details side by side
                 (much less scrolling); status as an icon: green with a tick
                 = online, red with a cross = offline or switched off; sort
                 the list (name, IP address, "Wake all" first)
  1.3.2026.1101  Screenshots for GitHub ("Wake on LAN.exe" --screenshots,
                 sample data, light and dark; Erstellen.bat asks); "Not in
                 Wake all" as a yellow tag next to the name; the status on the
                 right was cut off ("O…" instead of "Online"); device rows
                 more compact (less scrolling)
  1.2.2026.1101  Crash when adding devices or importing the old scripts fixed;
                 unexpected errors are written to
                 %LOCALAPPDATA%\Wake on LAN\Fehler.log
  1.1.2026.1101  Compiler warnings fixed
  1.0.2026.1101  First version: device list with status, magic packet, nudge
                 and IPMI, Wake all, command line, desktop shortcuts, import
                 of the old scripts; Windows 11 design with accent color,
                 light/dark, footer and About window
