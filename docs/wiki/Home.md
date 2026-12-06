<p align="center"><img src="images/welcome.png" width="720" alt="VirtualDisk Inspector"></p>

# VirtualDisk Inspector

**English** · [Deutsch](Startseite)

Open virtual disks (VMDK, OVA, OVF, VHD/VHDX, VDI, QCOW2, raw, ISO …) on **Windows and Linux**, browse partitions, LVM and
file systems, preview files and extract single files or whole folders – **without starting a VM**. Encrypted **LUKS** and
**BitLocker** volumes can be unlocked, and two disks can be **compared** (added, removed, changed files, PDF report).
Images are opened read-only and never modified.

![Main window](images/windows-light.png)

## Pages

- [Installation](Installation) – Windows installer/portable, Linux .deb/AppImage/tar.gz
- [Usage](Usage) – open, browse, preview, search, extract, appearance, languages
- [Encrypted volumes](Encrypted-Volumes) – LUKS1/LUKS2, BitLocker, key files, brute-force brake
- [Archives](Archives) – ZIP, 7z, RAR, TAR, .tar.gz …, password protected archives, save as .tar.gz
- [Comparing volumes](Compare) – differences between two disks, quick or SHA-256, PDF/HTML/CSV/JSON report
- [Command line](Command-Line) – `vdinspect` reference with examples
- [FAQ & troubleshooting](FAQ)

## Quick facts

| | |
|---|---|
| Containers | VMDK (incl. streamOptimized from OVF exports), OVA, OVF, VHD, VHDX, VDI, QCOW2, raw, ISO, DMG, XVA |
| Volumes | MBR, GPT, LVM2 |
| File systems | ext2/3/4, XFS, Btrfs, NTFS, FAT, HFS+, SquashFS, ISO 9660, UDF |
| Encryption | LUKS1/LUKS2 (PBKDF2, Argon2; AES-XTS, AES-CBC-ESSIV), LUKS-encrypted QCOW2, BitLocker incl. To Go (password, recovery key, .BEK) |
| Archives | ZIP, 7z, RAR, TAR, .tar.gz/.bz2/.xz/.zst, single .gz/.bz2/.xz/.zst – also password protected; save as .tar.gz/.tar.zst/.zip |
| Comparison | two volumes, quick (metadata) or thorough (SHA-256), line diff for text files, PDF/HTML/CSV/JSON export |
| Platforms | Windows 10/11 x64, Linux x64 – self-contained, no .NET installation needed |
| Languages | English, Deutsch, Français, Español, Italiano, Ελληνικά |
| License | [MIT](https://github.com/NIXschool/virtualdisk-inspector/blob/main/LICENSE) |

Downloads: [Releases](https://github.com/NIXschool/virtualdisk-inspector/releases/latest)
