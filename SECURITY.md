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
