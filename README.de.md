<p align="center"><img src="src/App/Assets/logo.png" width="128" alt="VirtualDisk Inspector"></p>

# VirtualDisk Inspector

[English](README.md) · **Deutsch**

Virtuelle Festplatten unter **Windows und Linux** öffnen, durchsuchen, Dateien ansehen und einzelne Dateien oder ganze
Ordner entpacken – ohne eine VM zu starten. Archive (ZIP, 7z, RAR, TAR, .tar.gz …) öffnen sich genauso, auch innerhalb von Images. Verschlüsselte LUKS- und BitLocker-Volumes lassen sich entsperren, und zwei Disks lassen sich vergleichen (hinzugefügte,
entfernte, veränderte Dateien, PDF-Bericht). Das Image wird nie verändert.

Eine Idee von David Moes & Gerard Grommek · [NIXschool.com](https://nixschool.com) · info@nixschool.com

<p align="center">
  <picture>
    <source media="(prefers-color-scheme: dark)" srcset="docs/images/main-dark-de.png">
    <source media="(prefers-color-scheme: light)" srcset="docs/images/main-light-de.png">
    <img src="docs/images/main-light-de.png" width="900" alt="VirtualDisk Inspector: entsperrtes LUKS-Volume mit LVM, Dateiliste und Bildvorschau">
  </picture>
</p>

## Downloads

| Plattform | Datei | Hinweis |
|---|---|---|
| Windows 10/11 x64 | `VirtualDiskInspector-<ver>-setup.exe` | Installer (Programme-Ordner, Startmenü, „Öffnen mit“, Rechtsklick-Menü) |
| Windows 10/11 x64 | `VirtualDiskInspector-<ver>-portable.exe` | einzelne EXE, ohne Installation |
| Linux x64 | `virtualdisk-inspector_<ver>_amd64.deb` | Debian/Ubuntu: `sudo apt install ./virtualdisk-inspector_<ver>_amd64.deb` |
| Linux x64 | `VirtualDiskInspector-<ver>-x86_64.AppImage` | einzelne Datei: `chmod +x`, starten |
| Linux x64 | `VirtualDiskInspector-<ver>-linux-x64.tar.gz` | portabel; `./install.sh` (Benutzer) oder `sudo ./install.sh --system` |
| beide | `vdinspect-<ver>-win-x64.exe` / `vdinspect-<ver>-linux-x64` | Kommandozeilen-Werkzeug |

Alle Builds sind eigenständig – kein installiertes .NET nötig. Linux braucht X11/XWayland, fontconfig und ICU
(auf jeder Desktop-Distribution vorhanden). Prüfsummen: `SHA256SUMS-<ver>.txt`.

## Unterstützte Formate

| Ebene | Formate |
|---|---|
| Container | VMDK (monolithisch, gesplittet, **streamOptimized**/OVF-Exporte), OVA (direkt geöffnet), OVF (alle referenzierten Disks), VHD, VHDX, VDI, **QCOW2** (v2/v3, komprimiert, Backing-Files, LUKS-verschlüsselt), Raw (.img/.dd/.bin), ISO, DMG, XVA, **Proxmox-Backups** (VMA, auch .vma.zst/.lzo/.gz, alle Disks der VM) |
| Volumes | MBR, GPT, **LVM2** (auch über mehrere Disks), Dateisysteme ohne Partitionstabelle |
| Dateisysteme | ext2/3/4, XFS, Btrfs, NTFS, FAT, HFS+, SquashFS, ISO 9660, UDF |
| Archive | ZIP, 7z, RAR (4/5), TAR, .tar.gz/.tgz, .tar.bz2, .tar.xz, .tar.zst, einzelne .gz/.bz2/.xz/.zst – auch passwortgeschützt (ZIP AES/ZipCrypto, 7z AES, RAR inkl. verschlüsselter Dateinamen) |
| Verschlüsselung | **LUKS1/LUKS2**, LUKS-verschlüsseltes QCOW2 (Passwort oder Schlüsseldatei) und **BitLocker** inkl. BitLocker To Go (Passwort, Wiederherstellungsschlüssel oder .BEK-Datei) |

Nicht unterstützt: QCOW2 mit alter AES-Verschlüsselung oder externer Datendatei, BitLocker von Windows Vista, BitLocker
nur mit TPM (dann den Wiederherstellungsschlüssel verwenden).

## Funktionen

- Image ins Fenster ziehen, *Öffnen* klicken oder als Argument übergeben.
- Baum (Image → Disk → Volume → Ordner), Dateiliste mit Unix-Rechten und Besitzernamen (aus `/etc/passwd` des Images).
- Vorschau: Bilder, Text/Konfiguration/Code mit Syntax-Hervorhebung, `.gz`-Texte (rotierte Logs, Manpages), Hex-Ansicht für Binärdateien.
- Auswahl, Ordner oder ganzes Volume entpacken: optional mit vollständigem Pfad, Überschreiben/Überspringen/Umbenennen, Fortschritt und Abbrechen, Protokoll umbenannter/übersprungener Einträge.
- Rekursive Suche mit Platzhaltern, Rohabbild-Export eines Volumes als `.img`.
- **Als Archiv speichern:** Dateien und Ordner lassen sich direkt als eine `.tar.gz`, `.tar.zst`, `.tar` oder `.zip` speichern statt als einzelne Dateien – TAR behält Unix-Rechte, Besitzer und Symlinks, auch unter Windows.
- Archive und Disk-Images *innerhalb* eines Volumes öffnen sich per Doppelklick als weitere Ebene (z. B. ein Backup-`.tar.gz` auf einem Server-Image).
- Zwei Volumes **vergleichen** (schnell oder per SHA-256) mit Zeilenvergleich und Bericht als PDF/HTML/CSV/JSON – siehe unten.
- Maus-Zurück/Vor-Tasten (und Alt+←/→) navigieren im Verlauf; Zurück geht ohne Verlauf einen Ordner nach oben.
- Doppelklick öffnet eine temporäre Kopie mit dem zugeordneten Programm.
- Drag & Drop in den Explorer bzw. einen Linux-Dateimanager (bis 500 MB / 5.000 Dateien; größere Auswahlen über *Entpacken*); Images zum Öffnen ins Fenster ziehen.
- Darstellung: automatisch (folgt dem System), hell oder dunkel – Menü `…` → *Darstellung*, wirkt sofort.
- Sechs Sprachen: English, Deutsch, Français, Español, Italiano, Ελληνικά – folgt der Systemsprache; Menü `…` → *Sprache* oder `--lang de|en|fr|es|it|el`.
- Rechtsklick-Menü **VirtualDisk Inspector** auf Disk-Images – *Öffnen*, *Entpacken nach…*, *In Ordner daneben entpacken*, *Vergleichen mit…* – im Windows-Explorer sowie unter Linux in Dolphin, Nautilus (Skripte), Nemo und Thunar; dazu „Öffnen mit“ bzw. Anwendungsmenü. Eingerichtet über Installer/.deb oder Menü `…`.

Details zum Entpacken: Symlinks werden aufgelöst (Schleifen über Inodes erkannt); defekte Links und Gerätedateien werden
übersprungen und aufgelistet; unter Windows werden ungültige Namen (`: * ? " < > |`, Punkte am Ende, `CON`, …) und
Groß-/Kleinschreibungs-Kollisionen (`Makefile`/`makefile`) umbenannt und lange Pfade unterstützt; unter Linux bleiben die
Originalnamen erhalten und die Unix-Rechte (rwx, ohne setuid/setgid) werden übernommen. Änderungszeiten bleiben erhalten.

## Verschlüsselte Volumes (LUKS, BitLocker)

LUKS1- und LUKS2-Volumes – auch in Partitionen und mit LVM darin (typische verschlüsselte Linux-Installation) – werden per
Passwort oder Schlüsseldatei entsperrt: Doppelklick auf das Volume oder *Entsperren…*; in der Kommandozeile
`--ask-password`, `--password-stdin` oder `--keyfile <datei>`.

| | Unterstützt |
|---|---|
| Schlüsselableitung | PBKDF2 (SHA-1/256/384/512), Argon2i, Argon2id |
| Verschlüsselung | aes-xts-plain64/plain, aes-cbc-essiv:sha256, aes-cbc-plain64/plain |
| Sektorgrößen | 512 und 4096 Byte |

Schlüssel liegen nur im Arbeitsspeicher und werden nach Gebrauch überschrieben. **Brute-Force-Bremse:** Nach jedem
Fehlversuch wird der nächste Versuch für dieses Volume verzögert (3 s, 6 s, 12 s … bis 5 min). Der Zähler wird pro Volume
(als Hash) im Benutzerprofil gespeichert, gilt für Oberfläche und Kommandozeile gleichermaßen und übersteht Neustarts;
nach erfolgreichem Entsperren wird er zurückgesetzt. Er bremst Versuche über dieses Werkzeug – der eigentliche Schutz von
LUKS bleibt die bewusst langsame Schlüsselableitung.

Geprüft gegen mit `cryptsetup` 2.6 erzeugte Volumes (LUKS1 xts/essiv, LUKS2 argon2id/argon2i/pbkdf2, 512/4096-Byte-Sektoren,
Partition → LUKS2 → LVM → ext4).

**BitLocker**-Volumes (ab Windows 7, auch in VHD/VHDX-Dateien und BitLocker To Go auf FAT) werden genauso entsperrt:

| | Unterstützt |
|---|---|
| Schutzarten | Passwort, 48-stelliger Wiederherstellungsschlüssel, .BEK-Schlüsseldatei (Systemstart-/Wiederherstellungsschlüssel), angehaltener Schutz (Klartext-Schlüssel) |
| Verschlüsselung | AES-XTS-128/256 (Windows 10/11), AES-CBC-128/256, AES-CBC mit Elephant-Diffuser (Windows 7) |
| Modi | vollständige Verschlüsselung und „nur verwendeter Speicherplatz“, 512- und 4096-Byte-Sektoren |

Byte-genau geprüft gegen die BitLocker-Testimages des cryptsetup-Projekts (37 Kombinationen aus Verfahren, Schutzart,
To Go, 4K-Sektoren und Unicode-Passwörtern) sowie gegen unter Windows 11 verschlüsselte VHDX-Disks (XTS-128/256, CBC-128,
vollständig und nur verwendeter Speicherplatz; Dateiinhalte und `cryptsetup`-Ausgabe identisch). Nicht unterstützt: reiner TPM-Schutz (Wiederherstellungsschlüssel verwenden)
und Volumes von Windows Vista.

## Volumes vergleichen

**Vergleichen** in der Werkzeugleiste öffnet ein eigenes Fenster: Volume A (vorher) und B (nachher) wählen – aus demselben
oder verschiedenen Images, auch verschlüsselte – und sehen, welche Dateien **hinzugefügt**, **entfernt**, **verändert**
wurden oder nur ihre **Metadaten** (Rechte, Besitzer, Zeit) geändert haben. Zwei Verfahren, auswählbar mit Hinweis zur Dauer:

- **Schnell** – Größe, Änderungszeit, Rechte, Besitzer; meist Sekunden.
- **Gründlich** – SHA-256 jeder Datei auf beiden Seiten; findet jede Inhaltsänderung (grob 1–3 min pro 10 GB),
  mit Fortschritt und Restzeit.

Systemrauschen (`/proc`, `/tmp`, `/var/cache` … bzw. `pagefile.sys`, `Temp`, `Prefetch` …) wird standardmäßig
ausgeblendet; eigene Muster lassen sich ergänzen. Textdateien zeigen einen Zeilenvergleich, symbolische Links werden über
ihr Ziel verglichen. Das Ergebnis lässt sich als **PDF-Bericht**, eigenständiger **HTML-Bericht**, **CSV** oder **JSON**
exportieren. Kommandozeile: `vdinspect diff <imageA> <vol> <imageB> <vol> [--thorough] [--report bericht.pdf]`.

## Sicherheit bei fremden Images

Images und Archive aus unbekannter Quelle gelten als feindliche Eingabe: Verweise auf Netzwerk- oder Gerätepfade werden
vor dem Öffnen abgelehnt, Kompressionsbomben und gelogene Header gestoppt, entpackte Namen verlassen nie den Zielordner
und verlieren täuschende Steuer-/Bidi-Zeichen, hängende Parser werden per Zeitlimit beendet, und Programme oder Skripte
aus einem Image starten nie per Doppelklick. Details in [SECURITY-HARDENING.md](SECURITY-HARDENING.md#sicherheits-härtung).

## Kommandozeile (`vdinspect`)

```
vdinspect info    <image>
vdinspect ls      <image> <vol> [pfad]
vdinspect cat     <image> <vol> <pfad>
vdinspect find    <image> <vol> <muster> [pfad]
vdinspect extract <image> <vol> <pfad>... -o <ziel> [--full-path] [--skip|--rename]
vdinspect export-volume <image> <vol> <ziel.img>
vdinspect export-disk   <image> <disk> <ziel.img>
vdinspect extract-all <image> [-o <ziel>] [--skip|--rename]
vdinspect pack    <image> <vol> <pfad>... -o <datei.tar.gz|.tar.zst|.tar|.zip> [--full-path]
vdinspect diff    <imageA> <vol> <imageB> <vol> [--thorough] [--preset auto|linux|windows|none]
                  [--ignore <muster>]... [--json <datei>] [--csv <datei>] [--report <datei.pdf|.html>]

Optionen: --lang xx · --ask-password | --password-stdin | --keyfile <datei>
```

## Bauen

Benötigt das .NET 10 SDK unter Linux/WSL, dazu `makensis` (NSIS) für den Windows-Installer, `dpkg-deb` für das .deb und
`appimagetool` für die AppImage (wird übersprungen, falls nicht vorhanden). `./build.sh` legt alle Dateien und
`SHA256SUMS-<ver>.txt` in `dist/` ab; `./release.sh [forgejo|github]` veröffentlicht sie (Tokens per Umgebungsvariable
oder in einer nicht versionierten `.release.env`).

Aufbau: `src/Core` (DiscUtils-Anbindung, Entpacken, LUKS, Vorschau-Logik, Übersetzungen – plattformübergreifend), `src/Cli`,
`src/App` (Windows: WPF, Fluent, AvalonEdit), `src/Desktop` (Linux: Avalonia, AvaloniaEdit), `installer/` (NSIS-Skript,
Linux-Pakete, Icon-Generator). Übersetzungen: `src/Core/Localization/Strings.cs` (eine Zeile pro Text, eine Spalte pro Sprache).

Test-Modus (beide Oberflächen): `--screenshot out.png <image> [--nav /pfad] [--select name] [--search muster] [--about]
[--unlock-dialog] [--compare imageB [--thorough]] [--lang xx] [--theme light|dark] [--switch-theme light|dark]`; unter Linux mit `xvfb-run`.
`VDI_TEST_PASSWORD` (Umgebungsvariable, nur im Screenshot-Modus) entsperrt das erste verschlüsselte Volume.

## Lizenz & Haftungsausschluss

VirtualDisk Inspector steht unter der [MIT-Lizenz](LICENSE). Beiträge sind willkommen – siehe
[CONTRIBUTING.md](CONTRIBUTING.md), [CODE_OF_CONDUCT.md](CODE_OF_CONDUCT.md), [SECURITY.md](SECURITY.md) und
[ACCESSIBILITY.md](ACCESSIBILITY.md).

Drittanbieter-Komponenten: [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md) (auch im Programm: *Info & Lizenzen*, F1).

Die Software wird „wie besehen“ ohne jede Gewährleistung bereitgestellt; die Nutzung erfolgt auf eigenes Risiko. Soweit
gesetzlich zulässig, übernehmen die Autoren und NIXschool.com keine Haftung für Schäden, insbesondere Datenverlust.
Details: [DISCLAIMER.md](DISCLAIMER.md).
