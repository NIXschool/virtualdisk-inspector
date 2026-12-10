<p align="center"><img src="src/App/Assets/logo.png" width="128" alt="VirtualDisk Inspector"></p>

# VirtualDisk Inspector

**English** · [Deutsch](README.de.md)

Read-only explorer for virtual disk images on **Windows and Linux**: open an image, browse its file systems,
preview files and extract single files or whole directory trees – without starting a VM. Archives (ZIP, 7z, RAR,
TAR, .tar.gz …) open the same way, also inside images. Encrypted LUKS and
BitLocker volumes can be unlocked, and two disks can be compared (added, removed, changed files, PDF report). The image is never modified.

An idea by David Moes & Gerard Grommek · [NIXschool.com](https://nixschool.com) · info@nixschool.com

<p align="center">
  <picture>
    <source media="(prefers-color-scheme: dark)" srcset="docs/images/main-dark.png">
    <source media="(prefers-color-scheme: light)" srcset="docs/images/main-light.png">
    <img src="docs/images/main-light.png" width="900" alt="VirtualDisk Inspector: unlocked LUKS volume with LVM, file list and image preview">
  </picture>
</p>

## Downloads

| Platform | File | Notes |
|---|---|---|
| Windows 10/11 x64 | `VirtualDiskInspector-<ver>-setup.exe` | installer (Program Files, start menu, “Open with”, right-click menu) |
| Windows 10/11 x64 | `VirtualDiskInspector-<ver>-portable.exe` | single EXE, no installation |
| Linux x64 | `virtualdisk-inspector_<ver>_amd64.deb` | Debian/Ubuntu: `sudo apt install ./virtualdisk-inspector_<ver>_amd64.deb` |
| Linux x64 | `VirtualDiskInspector-<ver>-x86_64.AppImage` | single file: `chmod +x`, run |
| Linux x64 | `VirtualDiskInspector-<ver>-linux-x64.tar.gz` | portable; `./install.sh` (user) or `sudo ./install.sh --system` |
| both | `vdinspect-<ver>-win-x64.exe` / `vdinspect-<ver>-linux-x64` | command line tool |

All builds are self-contained – no .NET installation required. Linux needs X11/XWayland, fontconfig and ICU
(present on every desktop distribution). Checksums: `SHA256SUMS-<ver>.txt`.

## Supported formats

| Layer | Formats |
|---|---|
| Containers | VMDK (monolithic, split, **streamOptimized**/OVF exports), OVA (opened directly), OVF (all referenced disks), VHD, VHDX, VDI, **QCOW2** (v2/v3, compressed, backing files, LUKS-encrypted), raw (.img/.dd/.bin), ISO, DMG, XVA, **Proxmox backups** (VMA, also .vma.zst/.lzo/.gz, every disk of the VM) |
| Volumes | MBR, GPT, **LVM2** (also spanning several disks), whole-disk file systems |
| File systems | ext2/3/4, XFS, Btrfs, NTFS, FAT, HFS+, SquashFS, ISO 9660, UDF |
| Archives | ZIP, 7z, RAR (4/5), TAR, .tar.gz/.tgz, .tar.bz2, .tar.xz, .tar.zst, single .gz/.bz2/.xz/.zst – also password protected (ZIP AES/ZipCrypto, 7z AES, RAR incl. encrypted file names) |
| Encryption | **LUKS1/LUKS2**, LUKS-encrypted QCOW2 (passphrase or key file) and **BitLocker** incl. BitLocker To Go (password, recovery key or .BEK file) |

Not supported: QCOW2 with legacy AES encryption or external data file, BitLocker of Windows Vista, TPM-only BitLocker
(use the recovery key).

## Features

- Drag an image onto the window, use *Open*, or pass it on the command line.
- Tree (image → disk → volume → folders), file list with Unix permissions and owner names (from the image's `/etc/passwd`).
- Preview: images, text/config/code with syntax highlighting, `.gz` text (rotated logs, man pages), hex view for binaries.
- Extract selection, folder or whole volume: optional full source path, overwrite/skip/rename, progress and cancel, report of renamed/skipped entries.
- Recursive search with wildcards, raw export of a volume as `.img`.
- **Save as archive:** files and folders can be saved directly as one `.tar.gz`, `.tar.zst`, `.tar` or `.zip` instead of single files – TAR keeps Unix permissions, owners and symbolic links, also on Windows.
- Archives and disk images *inside* a volume open with a double-click as a further level (e.g. a backup `.tar.gz` on a server image).
- **Compare** two volumes (quick or SHA-256) with line diff and PDF/HTML/CSV/JSON report – see below.
- Mouse back/forward buttons (and Alt+←/→) navigate the history; back goes one folder up when there is no history.
- Double-click opens a temporary copy with the associated program.
- Drag & drop into Explorer or a Linux file manager (up to 500 MB / 5,000 files; larger selections via *Extract*), and drop images onto the window to open them.
- Appearance: automatic (follows the system), light or dark – menu `…` → *Appearance*, switches instantly.
- Six languages: English, Deutsch, Français, Español, Italiano, Ελληνικά – follows the system language; menu `…` → *Language* or `--lang de|en|fr|es|it|el`.
- Right-click menu **VirtualDisk Inspector** on disk images – *Open*, *Extract to…*, *Extract to folder next to it*, *Compare with…* – in Windows Explorer and in Dolphin, Nautilus (scripts), Nemo and Thunar on Linux; plus *Open with* / application menu. Set up by the installer/.deb or menu `…`.

Extraction details: symlinks are resolved (cycles detected via inodes); broken links and device files are skipped and listed;
on Windows, invalid names (`: * ? " < > |`, trailing dots, `CON`, …) and case collisions (`Makefile`/`makefile`) are renamed and
long paths are supported; on Linux, original names are kept and Unix permissions (rwx, without setuid/setgid) are applied.
Modification times are preserved.

## Encrypted volumes (LUKS, BitLocker)

LUKS1 and LUKS2 volumes – also inside partitions and with LVM inside (typical encrypted Linux installation) – are unlocked
with a passphrase or key file: double-click the volume or use *Unlock…*; on the CLI `--ask-password`, `--password-stdin`
or `--keyfile <file>`.

| | Supported |
|---|---|
| Key derivation | PBKDF2 (SHA-1/256/384/512), Argon2i, Argon2id |
| Ciphers | aes-xts-plain64/plain, aes-cbc-essiv:sha256, aes-cbc-plain64/plain |
| Sector sizes | 512 and 4096 bytes |

Keys are kept in memory only and wiped after use. **Brute-force brake:** after every failed attempt the next attempt for
that volume is delayed (3 s, 6 s, 12 s … up to 5 min). The counter is stored per volume (hashed id) in the user profile,
applies to GUI and CLI alike and survives restarts; it is reset after a successful unlock. It slows down attempts through
this tool – the real protection of LUKS remains its deliberately slow key derivation.

Verified against volumes created by `cryptsetup` 2.6 (LUKS1 xts/essiv, LUKS2 argon2id/argon2i/pbkdf2, 512/4096-byte sectors,
partition → LUKS2 → LVM → ext4).

**BitLocker** volumes (Windows 7 and later, also in VHD/VHDX files and BitLocker To Go on FAT) are unlocked the same way:

| | Supported |
|---|---|
| Protectors | password, 48-digit recovery key, .BEK key file (startup/recovery key), suspended protection (clear key) |
| Ciphers | AES-XTS-128/256 (Windows 10/11), AES-CBC-128/256, AES-CBC with Elephant diffuser (Windows 7) |
| Modes | full encryption and “used disk space only”, 512 and 4096-byte sectors |

Verified byte for byte against the BitLocker test images of the cryptsetup project (37 combinations of cipher, protector,
To Go, 4K sectors and Unicode passwords) and against VHDX disks encrypted by Windows 11 (XTS-128/256, CBC-128, full
and used-space-only encryption; file contents and `cryptsetup` output identical). Not supported: TPM-only protection (use the recovery key) and Windows Vista volumes.

## Comparing volumes

**Compare** in the toolbar opens its own window: choose volume A (before) and B (after) – from the same or different
images, also encrypted ones – and see which files were **added**, **removed**, **modified** or only changed their
**metadata** (permissions, owner, time). Two methods, selectable with a note on the duration:

- **Quick** – size, modification time, permissions, owner; usually seconds.
- **Thorough** – SHA-256 of every file on both sides; detects every content change (roughly 1–3 min per 10 GB),
  with progress and remaining time.

System noise (`/proc`, `/tmp`, `/var/cache` … or `pagefile.sys`, `Temp`, `Prefetch` …) is excluded by default; own
patterns can be added. Text files show a line diff; symbolic links are compared by target. The result can be exported as
**PDF report**, self-contained **HTML report**, **CSV** or **JSON**. Command line:
`vdinspect diff <imageA> <vol> <imageB> <vol> [--thorough] [--report report.pdf]`.

## Safety with untrusted images

Images and archives from unknown sources are treated as hostile input: references to network or device paths are
refused before anything is opened, decompression bombs and lying headers are stopped, extracted names never leave the
target folder and lose deceptive control/bidi characters, hanging parsers are stopped by a time limit, and programs or
scripts from an image are never started by double-click. Details in [SECURITY-HARDENING.md](SECURITY-HARDENING.md).

## Command line (`vdinspect`)

```
vdinspect info    <image>
vdinspect ls      <image> <vol> [path]
vdinspect cat     <image> <vol> <path>
vdinspect find    <image> <vol> <pattern> [path]
vdinspect extract <image> <vol> <path>... -o <target> [--full-path] [--skip|--rename]
vdinspect export-volume <image> <vol> <target.img>
vdinspect export-disk   <image> <disk> <target.img>
vdinspect extract-all <image> [-o <target>] [--skip|--rename]
vdinspect pack    <image> <vol> <path>... -o <file.tar.gz|.tar.zst|.tar|.zip> [--full-path]
vdinspect diff    <imageA> <vol> <imageB> <vol> [--thorough] [--preset auto|linux|windows|none]
                  [--ignore <pattern>]... [--json <file>] [--csv <file>] [--report <file.pdf|.html>]

options: --lang xx · --ask-password | --password-stdin | --keyfile <file>
```

## Building

Requires the .NET 10 SDK on Linux/WSL, plus `makensis` (NSIS) for the Windows installer, `dpkg-deb` for the .deb and
`appimagetool` for the AppImage (skipped if missing). `./build.sh` writes all artefacts and `SHA256SUMS-<ver>.txt` to
`dist/`; `./release.sh [forgejo|github]` publishes them (tokens via environment or an untracked `.release.env`).

Structure: `src/Core` (DiscUtils wrapper, extraction, LUKS, preview logic, localization – cross-platform), `src/Cli`,
`src/App` (Windows: WPF, Fluent, AvalonEdit), `src/Desktop` (Linux: Avalonia, AvaloniaEdit), `installer/` (NSIS script,
Linux packaging, icon generator). Translations: `src/Core/Localization/Strings.cs` (one row per text, one column per language).

Test hook (both GUIs): `--screenshot out.png <image> [--nav /path] [--select name] [--search pattern] [--about]
[--unlock-dialog] [--compare imageB [--thorough]] [--lang xx] [--theme light|dark] [--switch-theme light|dark]`; on Linux with `xvfb-run`.
`VDI_TEST_PASSWORD` (environment, screenshot mode only) unlocks the first encrypted volume.

## License & disclaimer

VirtualDisk Inspector is licensed under the [MIT License](LICENSE). Contributions are welcome – see
[CONTRIBUTING.md](CONTRIBUTING.md), [CODE_OF_CONDUCT.md](CODE_OF_CONDUCT.md), [SECURITY.md](SECURITY.md) and
[ACCESSIBILITY.md](ACCESSIBILITY.md).

Third-party components: [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md) (also in the app: *Info & licenses*, F1).

Provided “as is” without any warranty; use at your own risk. To the extent permitted by law, the authors and NIXschool.com
accept no liability for any damage, including data loss. Details: [DISCLAIMER.md](DISCLAIMER.md).
