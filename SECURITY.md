# Security Policy

**English** · [Deutsch](#sicherheitsrichtlinie)

## Supported versions

Security fixes are provided for the **latest release** only. Please update before reporting.

## Reporting a vulnerability

Please **do not open a public issue** for security problems. Instead:

- use GitHub's [private vulnerability reporting](https://github.com/NIXschool/virtualdisk-inspector/security/advisories/new), or
- send an e-mail to **info@nixschool.com** with the subject “VirtualDisk Inspector security”.

Please include the affected version and platform, a description and – if possible – steps or a minimal sample image to
reproduce. Do not include real passphrases, keys or images with private data. We aim to acknowledge reports within
7 days and will keep you informed about the fix and its release; reporters are credited unless they prefer otherwise.

## Scope

Relevant are, for example: crashes or code execution triggered by crafted disk images or file systems, path traversal
during extraction (writing outside the chosen target folder), flaws in the LUKS implementation or key handling, and
ways to bypass the unlock rate limit within the application.

Notes on the design:

- Images are opened read-only.
- Passphrases and keys are kept in memory only and wiped after use; they are never stored.
- The brute-force brake (delays after failed unlock attempts) protects attempts made *through this application*. The
  cryptographic protection of a LUKS volume itself is its key derivation (PBKDF2/Argon2).

### Hardening against crafted input (since 0.7.2)

Images and archives are treated as untrusted input:

- **References to other files** (OVF `href`, VMDK extents and parent hints, QCOW2 backing files, VHD/VHDX parent
  locators) are checked *before* they are opened: network paths (`\\server\share`, which would make Windows send your
  credentials), device paths (`\\.\…`, `/dev/…`, `/proc/…`) and paths leaving the image's folder are refused. Absolute
  QCOW2 backing paths are only followed to real disk images.
- **Decompression bombs:** temporary unpacking is limited to the free space minus a reserve (2 GiB, 10 % on small drives); entries whose content is larger
  than their header claims are stopped; at most 2,000,000 archive entries.
- **Path manipulation:** `..`, absolute and drive-letter entries never leave the target folder; control characters and
  bidirectional overrides (e.g. `rechnung‮fdp.exe`) are replaced in extracted names and shown as `�` in lists.
- **Implausible headers** (QCOW2 L1 table, LUKS Argon2 memory, PBKDF2 iterations, anti-forensic stripes) are refused
  instead of allocating memory or running for hours; folder depth is limited to 512 levels and reported.
- **Parser hangs:** file system calls run with a time limit; a volume whose parser loops is stopped with a message.
- **No double-click execution:** programs, scripts and shortcuts from an image are never started directly; temporary
  copies (Windows) carry the *Mark of the Web*, and extracted files keep it if the image itself was downloaded.
- These checks are covered by a hostile test corpus and a mutation fuzzer. Full details, limits and known limitations:
  [SECURITY-HARDENING.md](SECURITY-HARDENING.md).

---

## Sicherheitsrichtlinie

Sicherheitsupdates gibt es nur für die **jeweils aktuelle Version**.

Sicherheitslücken bitte **nicht als öffentliches Issue** melden, sondern über GitHubs
[vertrauliche Meldung](https://github.com/NIXschool/virtualdisk-inspector/security/advisories/new) oder per E-Mail an
**info@nixschool.com** (Betreff „VirtualDisk Inspector security“) – mit Version, Plattform, Beschreibung und nach
Möglichkeit einem Weg zum Nachstellen. Bitte keine echten Passwörter, Schlüssel oder Images mit privaten Daten mitschicken.
Wir bestätigen Meldungen innerhalb von 7 Tagen und halten dich über Behebung und Veröffentlichung auf dem Laufenden.

Relevant sind z. B. Abstürze oder Codeausführung durch präparierte Images, Schreiben außerhalb des Zielordners beim
Entpacken, Fehler in der LUKS-Implementierung oder Schlüsselbehandlung sowie das Umgehen der Brute-Force-Bremse innerhalb
des Programms.

### Härtung gegen präparierte Eingaben (ab 0.7.2)

Images und Archive gelten als nicht vertrauenswürdig:

- **Verweise auf andere Dateien** (OVF-`href`, VMDK-Extents, QCOW2-Backing-Dateien, VHD/VHDX-Eltern) werden *vor* dem
  Öffnen geprüft: Netzwerkpfade (über die Windows Anmeldedaten verschicken würde), Gerätepfade und Pfade aus dem Ordner
  des Images heraus werden abgelehnt.
- **Kompressionsbomben:** temporäres Entpacken höchstens bis freier Speicher minus Reserve (2 GiB, auf kleinen Laufwerken 10 %); Inhalte, die größer als im
  Header angegeben sind, werden gestoppt; höchstens 2 000 000 Archiveinträge.
- **Pfadmanipulation:** `..`-, absolute und Laufwerkspfade verlassen den Zielordner nie; Steuerzeichen und
  Bidi-Overrides in Dateinamen werden ersetzt und in Listen als `�` angezeigt.
- **Unplausible Header** (QCOW2, LUKS-Argon2-Speicher, PBKDF2-Iterationen, Stripes) werden abgelehnt; Ordnertiefe
  höchstens 512 Ebenen (wird gemeldet).
- **Hängende Parser:** Dateisystemzugriffe laufen mit Zeitlimit; ein Volume, dessen Parser in einer Schleife hängt, wird
  mit Meldung gestoppt.
- **Kein Starten per Doppelklick:** Programme, Skripte und Verknüpfungen aus einem Image werden nie direkt ausgeführt;
  temporäre Kopien erhalten unter Windows die *Mark of the Web*, entpackte Dateien behalten sie, wenn das Image selbst
  aus dem Internet stammt.
- Alle Details, Grenzwerte und bekannten Einschränkungen: [SECURITY-HARDENING.md](SECURITY-HARDENING.md#sicherheits-härtung).
