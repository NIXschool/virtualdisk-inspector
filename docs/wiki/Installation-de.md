# Installation

[English](Installation) · **Deutsch**

Die Dateien gibt es beim [aktuellen Release](https://github.com/NIXschool/virtualdisk-inspector/releases/latest).
Alle Builds sind eigenständig – kein installiertes .NET nötig. Prüfsummen stehen in `SHA256SUMS-<version>.txt`.

## Windows 10/11 (x64)

| Datei | Verwendung |
|---|---|
| `VirtualDiskInspector-<ver>-setup.exe` | Installer: Programme-Ordner, Startmenü, optional Desktop-Verknüpfung, „Öffnen mit“ und Rechtsklick-Menü (Öffnen, Entpacken, Vergleichen) für Disk-Images. Deinstallation über *Einstellungen → Apps*. |
| `VirtualDiskInspector-<ver>-portable.exe` | Einzelne EXE ohne Installation (z. B. vom USB-Stick). Optional: Menü `…` → *Ins Rechtsklick-Menü und „Öffnen mit“ eintragen*. |
| `vdinspect-<ver>-win-x64.exe` | Kommandozeilen-Werkzeug |

Der Installer fragt nach Administratorrechten (Installation in den Programme-Ordner). Einstellungen liegen in
`%APPDATA%\VirtualDiskInspector`.

**Windows-11-Kontextmenü:** Damit *VirtualDisk Inspector* direkt im neuen Rechtsklick-Menü erscheint (ohne *Weitere
Optionen anzeigen*), verlangt Windows ein signiertes App-Paket. Der Installer registriert deshalb ein kleines Paket ohne
Programmdateien (nur der Menü-Handler `VdiContextMenu.dll` im Installationsordner) und trägt dessen **selbstsigniertes
Zertifikat** *NIXschool VirtualDisk Inspector* in den Zertifikatspeicher *Vertrauenswürdige Personen* dieses Computers
ein. Dieser Speicher gilt nur für App-Pakete. Die Deinstallation entfernt Paket und Zertifikat wieder. Die portable Version
zeigt die Einträge unter *Weitere Optionen anzeigen*.

## Linux (x64)

| Datei | Verwendung |
|---|---|
| `virtualdisk-inspector_<ver>_amd64.deb` | Debian/Ubuntu/Mint: `sudo apt install ./virtualdisk-inspector_<ver>_amd64.deb` – installiert nach `/opt`, `virtualdisk-inspector` und `vdinspect` im PATH, Eintrag im Anwendungsmenü, Dateizuordnungen und Rechtsklick-Menüs für Dolphin und Nemo. |
| `VirtualDiskInspector-<ver>-x86_64.AppImage` | Jede Distribution: `chmod +x VirtualDiskInspector-*.AppImage && ./VirtualDiskInspector-*.AppImage`. Optional: Menü `…` → *Ins Anwendungsmenü, „Öffnen mit“ und den Dateimanager eintragen*. |
| `VirtualDiskInspector-<ver>-linux-x64.tar.gz` | Portables Archiv: entpacken und `./virtualdisk-inspector` starten, oder `./install.sh` (eigener Benutzer, `~/.local`, inkl. Dateimanager-Menüs) / `sudo ./install.sh --system` (alle Benutzer). Entfernen mit `./install.sh --uninstall`. |
| `vdinspect-<ver>-linux-x64` | Kommandozeilen-Werkzeug |

Voraussetzungen: X11 oder XWayland, fontconfig und ICU – auf jeder Desktop-Distribution vorhanden. Einstellungen liegen
in `~/.config/VirtualDiskInspector`.

Für Images anderer Benutzer (z. B. in `/var/lib/libvirt/images`) sind Leserechte nötig.
