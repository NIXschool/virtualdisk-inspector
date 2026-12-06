<p align="center"><img src="images/welcome.png" width="720" alt="VirtualDisk Inspector"></p>

# VirtualDisk Inspector

[English](Home) · **Deutsch**

Virtuelle Festplatten (VMDK, OVA, OVF, VHD/VHDX, VDI, QCOW2, Raw, ISO …) unter **Windows und Linux** öffnen, Partitionen, LVM
und Dateisysteme durchsuchen, Dateien ansehen und einzelne Dateien oder ganze Ordner entpacken – **ohne eine VM zu
starten**. Verschlüsselte **LUKS**- und **BitLocker**-Volumes lassen sich entsperren, und zwei Disks lassen sich **vergleichen**
(hinzugefügte, entfernte, veränderte Dateien, PDF-Bericht). Images werden nur gelesen und nie verändert.

![Hauptfenster](images/windows-light.png)

## Seiten

- [Installation](Installation-de) – Windows-Installer/portabel, Linux .deb/AppImage/tar.gz
- [Bedienung](Bedienung) – Öffnen, Durchsuchen, Vorschau, Suche, Entpacken, Darstellung, Sprachen
- [Verschlüsselte Volumes](Verschluesselte-Volumes) – LUKS1/LUKS2, BitLocker, Schlüsseldateien, Brute-Force-Bremse
- [Archive](Archive) – ZIP, 7z, RAR, TAR, .tar.gz …, passwortgeschützte Archive, als .tar.gz speichern
- [Volumes vergleichen](Vergleichen) – Unterschiede zwischen zwei Disks, schnell oder per SHA-256, Bericht als PDF/HTML/CSV/JSON
- [Kommandozeile](Kommandozeile) – `vdinspect` mit Beispielen
- [FAQ & Problemlösung](FAQ-de)

## Auf einen Blick

| | |
|---|---|
| Container | VMDK (auch streamOptimized aus OVF-Exporten), OVA, OVF, VHD, VHDX, VDI, QCOW2, Raw, ISO, DMG, XVA |
| Volumes | MBR, GPT, LVM2 |
| Dateisysteme | ext2/3/4, XFS, Btrfs, NTFS, FAT, HFS+, SquashFS, ISO 9660, UDF |
| Verschlüsselung | LUKS1/LUKS2 (PBKDF2, Argon2; AES-XTS, AES-CBC-ESSIV), LUKS-verschlüsseltes QCOW2, BitLocker inkl. To Go (Passwort, Wiederherstellungsschlüssel, .BEK) |
| Archive | ZIP, 7z, RAR, TAR, .tar.gz/.bz2/.xz/.zst, einzelne .gz/.bz2/.xz/.zst – auch passwortgeschützt; Speichern als .tar.gz/.tar.zst/.zip |
| Vergleich | zwei Volumes, schnell (Metadaten) oder gründlich (SHA-256), Zeilenvergleich für Textdateien, Export als PDF/HTML/CSV/JSON |
| Plattformen | Windows 10/11 x64, Linux x64 – eigenständig, kein .NET nötig |
| Sprachen | English, Deutsch, Français, Español, Italiano, Ελληνικά |
| Lizenz | [MIT](https://github.com/NIXschool/virtualdisk-inspector/blob/main/LICENSE) |

Downloads: [Releases](https://github.com/NIXschool/virtualdisk-inspector/releases/latest)
