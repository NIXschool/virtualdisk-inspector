# VirtualDisk Inspector

Read-only explorer for virtual disk images on Windows: open an image, browse its file systems,
preview files and extract single files or whole directory trees – without starting a VM.

## Supported

| Layer        | Formats |
|--------------|---------|
| Containers   | VMDK (monolithic, split, **streamOptimized**/OVF exports), OVA (opened directly, no unpacking), OVF (all referenced disks), VHD, VHDX, VDI, raw (.img/.dd/.bin), ISO, DMG, XVA |
| Volumes      | MBR, GPT, **LVM2** (also spanning several disks), whole-disk file systems |
| File systems | ext2/3/4, XFS, Btrfs, NTFS, FAT, HFS+, SquashFS, ISO 9660, UDF |
| Detected only| LUKS, BitLocker, Linux swap, ReFS (shown with label, can be exported raw) |

Not supported: QCOW2 (convert with `qemu-img convert -O vmdk`), encrypted volumes.

## Languages

English, Deutsch, Français, Español, Italiano, Ελληνικά – follows the Windows display language automatically;
change it in the GUI via `…` → *Language* (restart), or pass `--lang de|en|fr|es|it|el` to either executable.
Translations live in `src/Core/Localization/Strings.cs` (one row per text, one column per language).

## GUI (`VirtualDiskInspector.exe`)

- Drag an image onto the window, use *Öffnen*, or pass it on the command line.
- Tree (image → disk → volume → folders), file list with Unix permissions/owner (names from the image's `/etc/passwd`).
- Preview: images, text/config/code with syntax highlighting, `.gz` text (e.g. rotated logs, man pages), hex view for binaries.
- Mouse back/forward buttons (and Alt+←/→) navigate the history; back goes one folder up when there is no history.
- Double-click opens a temporary copy with the associated Windows program.
- Extract selection / folder / whole volume: optional full source path, overwrite/skip/rename, progress + cancel, report of renamed/skipped entries.
- Drag & drop into Explorer (up to 500 MB / 5,000 files; larger selections via *Entpacken*).
- Recursive search with wildcards, raw export of a volume as `.img`.
- Menu `…` → register in Explorer's *Open with* (per user, no admin rights).

Extraction details: symlinks are resolved (cycles detected via inodes), broken links and device files are skipped and listed,
names invalid on Windows (`: * ? " < > |`, trailing dots, `CON`, …) and case collisions (`Makefile`/`makefile`) are renamed,
long paths are supported, modification times are preserved. The image is never written to.

## CLI (`vdinspect.exe`)

```
vdinspect info    <image>
vdinspect ls      <image> <vol> [path]
vdinspect cat     <image> <vol> <path>
vdinspect find    <image> <vol> <pattern> [path]
vdinspect extract <image> <vol> <path>... -o <target> [--full-path] [--skip|--rename]
vdinspect export-volume <image> <vol> <target.img>
```

## Build

Requires the .NET 10 SDK (Linux/WSL or Windows). `./build.sh` publishes both tools as self-contained
single-file executables into `dist/` – no .NET installation needed on the target machine.

Structure: `src/Core` (DiscUtils wrapper, extraction; cross-platform), `src/Cli`, `src/App` (WPF, Fluent theme, AvalonEdit).
Test hook: `VirtualDiskInspector.exe --screenshot out.png <image> [--nav /path] [--select name] [--search pattern]`.

An idea by David Moes & Gerard Grommek · [NIXschool.com](https://nixschool.com) · info@nixschool.com

Third-party components and licenses: see [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md) (also in the app: *Info & Lizenzen*, F1).

## Disclaimer

Provided “as is” without any warranty; use at your own risk. To the extent permitted by law, the authors and NIXschool.com accept no liability for any damage, including data loss. See [DISCLAIMER.md](DISCLAIMER.md) (EN/DE/FR/ES/IT/EL; also shown in the app and the installer).
