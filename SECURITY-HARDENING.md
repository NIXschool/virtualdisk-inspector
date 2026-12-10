# Security hardening

**English** · [Deutsch](#sicherheits-härtung)

This document describes how VirtualDisk Inspector protects itself and its users against crafted disk images and
archives (since version 0.7.2). How to report a vulnerability is described in [SECURITY.md](SECURITY.md).

## Threat model

Every image and archive is **untrusted input** – it may come from a download, a customer, a forensic case or a
compromised machine. An attacker controls every byte of it: headers, sizes, offsets, file names, references to other
files and the file system metadata inside. The goals of such a file can be:

| Goal | Example |
|------|---------|
| Leak credentials | a reference to `\\attacker\share\disk.vmdk` makes Windows authenticate (NTLM) to a foreign server |
| Read unrelated local files | a QCOW2 backing file `/home/user/.ssh/id_rsa` shown as "disk content" |
| Write outside the target folder | archive entries `../../autostart.bat`, `C:\Windows\…`, `\\server\share\…` |
| Exhaust disk space or memory | 3 MB → 3 GiB decompression bomb, header claims 2 TiB of Argon2 memory |
| Freeze the program | parser loops on damaged metadata or truncated files |
| Trick the user into running code | `rechnung‮fdp.exe` displayed as "rechnungexe.pdf", double-click on a script |

Out of scope: an attacker who already controls the local machine or the program files, and the cryptographic strength of
LUKS/BitLocker themselves (they are as strong as their passphrase and key derivation).

## Mechanisms

### 1. References to other files

Multi-file formats point to further files: OVF `href`, VMDK descriptor extents and `parentFileNameHint`, QCOW2
backing files, VHD parent locators (`W2ku`/`W2ru`/`MacX`) and the VHDX parent locator (`relative_path`, `volume_path`,
`absolute_win32_path`). DiscUtils would follow these on its own, so they are read and checked **before** the image is
handed to DiscUtils (`Core/Security/ReferenceCheck.cs`, `PathSafety.cs`):

- **Refused everywhere:** UNC and network paths (`\\…`, `//…`, mixed slashes), URLs (`…://`, `file:`), NUL bytes,
  device paths (`\\.\…`, `/dev/…`, `/proc/…`, `/sys/…`, `/run/…`).
- **Exception:** a reference to the *same* network share the image itself is opened from (images stored on a NAS), and
  local volume GUID paths `\\?\Volume{…}` used by Hyper-V.
- **OVF and VMDK extents** must stay inside the image's folder (no `..`, no absolute paths).
- **QCOW2 backing files:** relative names first, then the bare file name next to the image (moved chains); absolute
  local paths only if the target is a real disk image (QCOW2 magic or `.img`/`.raw`/`.qcow2`).
- Refused references are shown with a reason; for OVF the remaining disks still open.

### 2. Decompression bombs and lying headers

- **Temp budget:** everything unpacked to the temporary folder (outer `.gz`/`.xz`/`.bz2`/`.zst`, solid 7z/RAR
  content, nested archives) counts against *free space minus a reserve* (2 GiB, on small drives 10 % of their size). When exceeded, unpacking stops with a message.
- **Declared sizes are enforced:** an archive entry whose data is longer than its header claims is stopped
  (`sec.sizeMismatch`) instead of being read to the end.
- **Entry limit:** at most 2,000,000 entries per archive.
- **Free-space check** before temporary copies for "open with default program" and nested images.

### 3. Implausible format parameters

Header values decide how much memory is allocated or how long a computation runs. Values far beyond what the
reference tools create are refused with a clear message:

| Format | Limit |
|--------|-------|
| QCOW2 | L1 table must fit the disk size (≤ 32 Mi entries), backing name ≤ 1023 bytes, cluster bits 9–21 |
| LUKS (PBKDF2) | ≤ 100,000,000 iterations |
| LUKS (Argon2) | ≤ 4 GiB memory and ≤ 80 % of available RAM, time ≤ 1000, threads clamped to CPU count |
| LUKS key slots | key ≤ 128 bytes, anti-forensic stripes ≤ 16,384 |
| VMDK/VHD/VHDX references | descriptors ≤ 1 MiB, locators ≤ 4 KiB, metadata ≤ 64 MiB |
| Folder depth | 512 levels (extraction, archive writing, comparison, tree) – deeper parts are reported, not silently skipped |
| Zip symlink targets | ≤ 4 KiB |
| Proxmox VMA | header ≤ 64 MiB with valid MD5, every extent header checked (magic, archive UUID, MD5, block count); clusters outside the disk or stored twice are refused; the cluster table grows only with clusters actually present (a huge declared disk size costs no memory); `.vma.zst/.lzo/.gz` unpack within the temp budget |
| LZO (`.vma.lzo`) | blocks ≤ 64 MiB, every back reference bounds-checked, Adler-32/CRC-32 of each block verified |

### 4. Parser hangs

Third-party parsers can loop forever on damaged metadata (found by fuzzing: an ext directory record of length 0, and
truncated VHDX/VMDK files whose data blocks lie behind the end of the file).

- **Watchdog** (`Core/Security/Watchdog.cs`): file system calls (detect, open, list, stat, read) run on a worker
  thread with a time limit of 60 s. On timeout the volume is marked as failed with a message, the stuck worker is
  abandoned and a fresh one serves the other volumes. The session lock stays with the caller, so a stuck worker can
  never block the rest of the program.
- **EOF guard** (`EofGuardStream.cs`): self-contained images (VHDX, VHD, VDI, monolithic/stream-optimized VMDK) are read
  through a stream that fails after 64 consecutive zero-byte reads – "The image file ends early" instead of an endless
  loop.

### 5. File names and path traversal

- Extraction never leaves the chosen target folder: `..` and `.` parts are dropped, absolute paths, drive letters and
  UNC prefixes become ordinary folder names.
- Windows-reserved names (`CON`, `NUL`, `COM1` …), trailing dots/spaces and forbidden characters are renamed; every
  rename is listed in the extraction report.
- **Control characters and bidirectional overrides** (U+0000–001F, U+007F, U+200E/F, U+202A–202E, U+2066–2069,
  U+061C) are replaced by `_` on extraction on all platforms and displayed as `�` in the file lists, so a disguised
  extension is visible.
- Symlinks are resolved *inside* the volume only, never against the host's file system; broken links and link loops are
  reported. "Save as archive" (tar) keeps them as links.

### 6. No accidental code execution

- Double-clicking a file in the GUI opens a temporary copy with the default program – **except** for programs, scripts,
  shortcuts and installers (`.exe`, `.bat`, `.ps1`, `.js`, `.vbs`, `.msi`, `.lnk`, `.hta`, `.reg`, `.desktop`, `.sh`,
  `.AppImage` …, and on Linux files with an execute bit that are not well-known data types). Those show a warning and
  must be extracted and checked deliberately.
- **Mark of the Web (Windows):** temporary copies (double-click, drag & drop) get `Zone.Identifier` with `ZoneId=3`
  (Office Protected View, SmartScreen). If the image itself carries a Mark of the Web, every extracted file inherits it.

### 7. General design

- Images are opened **read-only**; nothing is ever written into an image.
- Passphrases and keys stay in memory only and are wiped after use; failed unlock attempts are slowed down.
- Archive passwords are verified (CRC) before content is shown.

## Testing

- **Hostile corpus** (`tests/make-malicious.py`, `tests/attack.sh`, not part of the repository): zip/tar slip,
  3 GiB bomb, lying sizes, 100,000 entries, 10,000 nesting levels, symlink loops, RTL/control-character names, UNC/
  absolute/device references in OVF, VMDK, QCOW2, VHD and VHDX, a QCOW2 with 2³¹ L1 entries, LUKS with 2 TiB Argon2
  memory and 2³¹ stripes. The attack script runs extraction in a sandbox with a 400 MB temp file system and traces all
  file accesses with `strace`.
- **Mutation fuzzer** (`tests/fuzz.py`): random byte changes, "interesting" 32-bit values and truncation of small seeds
  in every format (ext4, FAT, QCOW2, VMDK flat/sparse/stream, VHD, VHDX, VDI, LUKS1/2, BitLocker, ZIP, 7z, TAR, gz,
  xz, RAR, encrypted 7z/RAR); each case runs `info` and `extract-all` with a 1 GiB heap limit, 300 MB temp budget and
  a timeout. Crashes and hangs are kept as findings.
- **VMA/LZO fuzzer** (`tests/vmafuzz.py`): structure-aware – mutates VMA header fields, blob buffer, device table and
  extent headers and then recomputes the MD5 checksums, so the mutations reach the parser; for `.vma.lzo` it also
  strips the block checksums so damaged LZO streams reach the decoder. Test archives come from Proxmox' own `vma`
  tool and from `tests/vmagen.py` (shuffled clusters and RAM state like a live backup), checked with `vma verify`.
- Regression suites: BitLocker (37 cases + real Windows 11 volumes), archives (18 formats byte-exact), comparison,
  LUKS, QCOW2 chains, multi-file VMDK, OVF, VHDX differencing.

Environment variables for tests: `VDI_TEMP_LIMIT` (bytes, lowers the temp budget), `VDI_FS_TIMEOUT` (seconds, watchdog
time limit).

## Known limitations

- An abandoned watchdog worker keeps running (and may use CPU) until the program is closed – .NET cannot abort threads.
- Multi-file VMDKs (descriptor + separate extents) and differencing chains are opened by DiscUtils itself; their
  references are checked, but their extents are not read through the EOF guard (the watchdog still applies).
- Mark of the Web exists only on Windows (NTFS); FAT/exFAT and some network drives cannot store it.
- RAR archives skip the CRC check of the password test (SharpCompress limitation); a wrong password shows an error
  when reading content.

---

## Sicherheits-Härtung

Dieses Dokument beschreibt, wie sich VirtualDisk Inspector (ab Version 0.7.2) und seine Nutzer gegen präparierte
Disk-Images und Archive schützen. Wie Sicherheitslücken gemeldet werden, steht in [SECURITY.md](SECURITY.md).

### Bedrohungsmodell

Jedes Image und jedes Archiv ist **nicht vertrauenswürdig**. Ein Angreifer kontrolliert jedes Byte: Header, Größen,
Offsets, Dateinamen, Verweise auf andere Dateien und die Dateisystem-Metadaten. Mögliche Ziele: Anmeldedaten abgreifen
(Verweis auf `\\angreifer\share`), fremde lokale Dateien einlesen, außerhalb des Zielordners schreiben, Speicher oder
Platte füllen, das Programm einfrieren oder den Nutzer zum Ausführen von Code verleiten (`rechnung‮fdp.exe`).

### Schutzmaßnahmen

1. **Verweise auf andere Dateien** (OVF, VMDK-Extents, QCOW2-Backing, VHD/VHDX-Eltern) werden *vor* DiscUtils geprüft:
   Netzwerk-, URL- und Gerätepfade werden abgelehnt (außer zur selben Freigabe, auf der das Image liegt, und
   `\\?\Volume{…}`); OVF- und VMDK-Verweise müssen im Ordner des Images bleiben; absolute QCOW2-Backing-Pfade nur zu
   echten Disk-Images.
2. **Kompressionsbomben:** Temporäres Entpacken höchstens bis „freier Speicher minus Reserve“ (2 GiB, auf kleinen Laufwerken 10 %); Einträge, die größer als
   angegeben sind, werden gestoppt; höchstens 2 000 000 Einträge; Platzprüfung vor temporären Kopien.
3. **Unplausible Parameter** (QCOW2-L1-Tabelle, LUKS-Iterationen/Argon2-Speicher/Stripes, Ordnertiefe > 512, Proxmox-VMA-Header und -Extents mit MD5-Prüfung, LZO-Blöcke) werden mit
   klarer Meldung abgelehnt bzw. gemeldet – Grenzwerte siehe Tabelle oben.
4. **Hängende Parser:** Watchdog mit 60 s Zeitlimit für alle Dateisystemzugriffe; EOF-Schutz für abgeschnittene
   VHDX/VHD/VDI/VMDK-Dateien („Die Image-Datei endet vorzeitig“).
5. **Dateinamen:** Der Zielordner wird nie verlassen; reservierte Windows-Namen werden umbenannt; Steuerzeichen und
   Bidi-Overrides werden ersetzt und in Listen als `�` angezeigt; alle Umbenennungen stehen im Bericht.
6. **Kein versehentliches Ausführen:** Programme, Skripte, Verknüpfungen und Installer aus einem Image starten nie per
   Doppelklick; temporäre Kopien erhalten unter Windows die *Mark of the Web*, entpackte Dateien erben sie vom Image.
7. **Grundsätzlich:** Images werden nur lesend geöffnet; Passwörter und Schlüssel bleiben nur im Speicher.

### Tests

Feindlicher Testkorpus mit Angriffsskript (Sandbox, 400-MB-Temp, `strace`), Mutations-Fuzzer über alle Formate mit
Speicher-, Platz- und Zeitlimit sowie die Regressionstests (BitLocker, Archive, Vergleich, LUKS, QCOW2, VMDK, OVF,
VHDX). Testvariablen: `VDI_TEMP_LIMIT`, `VDI_FS_TIMEOUT`.

### Bekannte Grenzen

- Ein aufgegebener Watchdog-Thread läuft bis zum Programmende weiter (.NET kann Threads nicht abbrechen).
- Mehrteilige VMDKs und Differenzketten öffnet DiscUtils selbst: Verweise werden geprüft, der EOF-Schutz greift dort
  nicht (der Watchdog schon).
- Die Mark of the Web gibt es nur unter Windows auf NTFS.
- Bei RAR entfällt die CRC-Prüfung des Passworts (Einschränkung von SharpCompress).
