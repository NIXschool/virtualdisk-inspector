<p align="center"><img src="images/welcome.png" width="720" alt="VirtualDisk Inspector"></p>

# VirtualDisk Inspector

[English](Home) · **Deutsch**

Virtuelle Festplatten (VMDK, OVA, OVF, VHD/VHDX, VDI, QCOW2, Raw, ISO …) unter **Windows und Linux** öffnen, Partitionen, LVM
und Dateisysteme durchsuchen, Dateien ansehen und einzelne Dateien oder ganze Ordner entpacken – **ohne eine VM zu
starten**. Verschlüsselte **LUKS**-Volumes lassen sich entsperren. Images werden nur gelesen und nie verändert.

![Hauptfenster](images/windows-light.png)

## Seiten

- [Installation](Installation-de) – Windows-Installer/portabel, Linux .deb/AppImage/tar.gz
- [Bedienung](Bedienung) – Öffnen, Durchsuchen, Vorschau, Suche, Entpacken, Darstellung, Sprachen
- [Verschlüsselte Volumes](Verschluesselte-Volumes) – LUKS1/LUKS2, Schlüsseldateien, Brute-Force-Bremse
- [Kommandozeile](Kommandozeile) – `vdinspect` mit Beispielen
- [FAQ & Problemlösung](FAQ-de)

## Auf einen Blick

| | |
|---|---|
| Container | VMDK (auch streamOptimized aus OVF-Exporten), OVA, OVF, VHD, VHDX, VDI, QCOW2, Raw, ISO, DMG, XVA |
| Volumes | MBR, GPT, LVM2 |
| Dateisysteme | ext2/3/4, XFS, Btrfs, NTFS, FAT, HFS+, SquashFS, ISO 9660, UDF |
| Verschlüsselung | LUKS1/LUKS2 (PBKDF2, Argon2; AES-XTS, AES-CBC-ESSIV) |
| Plattformen | Windows 10/11 x64, Linux x64 – eigenständig, kein .NET nötig |
| Sprachen | English, Deutsch, Français, Español, Italiano, Ελληνικά |
| Lizenz | [MIT](https://github.com/NIXschool/virtualdisk-inspector/blob/main/LICENSE) |

Downloads: [Releases](https://github.com/NIXschool/virtualdisk-inspector/releases/latest)
