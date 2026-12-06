# Verschlüsselte Volumes (LUKS, BitLocker)

[English](Encrypted-Volumes) · **Deutsch**

Verschlüsselte Volumes erscheinen mit einem Schloss-Symbol. LUKS1 und LUKS2 lassen sich entsperren – auch in Partitionen
und mit LVM darin, dem typischen Aufbau einer verschlüsselten Linux-Installation (Partition → LUKS → LVM → ext4) –, ebenso
BitLocker-Volumes ab Windows 7 (auch in VHD/VHDX-Dateien und BitLocker To Go auf USB-Sticks).

## Entsperren

1. Doppelklick auf das verschlüsselte Volume (oder Rechtsklick → **Entsperren…**, oder die Schaltfläche in der Vorschau).
2. Passwort eingeben – oder eine **Schlüsseldatei** wählen (ihr Inhalt wird unverändert verwendet, wie bei
   `cryptsetup --key-file`). BitLocker: das Passwort, den 48-stelligen **Wiederherstellungsschlüssel** (mit oder ohne
   Bindestriche) oder eine **.BEK**-Schlüsseldatei.
3. **Entsperren** klicken. Die Schlüsselableitung dauert einige Sekunden (Argon2 mit 1 GiB Speicher ≈ 2–4 s; BitLocker < 1 s).

Danach erscheinen die enthaltenen Volumes (Dateisystem, Partitionen oder LVM-Volumes) unter dem verschlüsselten Volume,
und das Root-Dateisystem wird geöffnet. Kommandozeile: siehe [Kommandozeile](Kommandozeile).

## Unterstützt – LUKS

| | |
|---|---|
| Versionen | LUKS1, LUKS2, LUKS-verschlüsseltes QCOW2 |
| Schlüsselableitung | PBKDF2 (SHA-1/256/384/512), Argon2i, Argon2id |
| Verschlüsselung | aes-xts-plain64/plain, aes-cbc-essiv:sha256, aes-cbc-plain64/plain |
| Sektorgrößen | 512 und 4096 Byte |

Nicht unterstützt: andere Verfahren (Serpent, Twofish), getrennte Header.

## Unterstützt – BitLocker

| | |
|---|---|
| Versionen | Windows 7 – 11, BitLocker To Go (FAT32-Sticks; exFAT wird entschlüsselt, aber nur roh exportiert) |
| Schutzarten | Passwort, Wiederherstellungsschlüssel, .BEK-Schlüsseldatei (Systemstart- oder Wiederherstellungsschlüssel), angehaltener Schutz |
| Verschlüsselung | AES-XTS-128/256, AES-CBC-128/256, AES-CBC mit Elephant-Diffuser (Windows 7) |
| Modi | vollständige Verschlüsselung, „nur verwendeter Speicherplatz“ (encrypt-on-write), 512/4096-Byte-Sektoren |

Nicht unterstützt: reiner TPM-Schutz – Windows legt immer einen Wiederherstellungsschlüssel an, diesen verwenden
(Microsoft-Konto, Active Directory/Entra ID oder Ausdruck); BitLocker von Windows Vista.

Freier Speicher eines Volumes mit „nur verwendetem Speicherplatz“ wurde nie verschlüsselt und erscheint nach dem
Entschlüsseln als Zufallsdaten – Dateien sind davon nicht betroffen.

## Sicherheit

- Passwörter und Schlüssel liegen **nur im Arbeitsspeicher** und werden nach Gebrauch überschrieben. Nichts wird gespeichert.
- **Brute-Force-Bremse:** Nach jedem Fehlversuch wird der nächste Versuch für dieses Volume verzögert – 3 s, 6 s, 12 s,
  24 s … bis 5 Minuten. Während der Wartezeit wird selbst das richtige Passwort abgelehnt, der Dialog zeigt einen
  Countdown. Der Zähler wird pro Volume (als Hash) im Benutzerprofil gespeichert, gilt für Oberfläche und Kommandozeile
  und übersteht Neustarts; nach erfolgreichem Entsperren wird er zurückgesetzt.
- Die Bremse schützt Versuche über dieses Programm. Der kryptografische Schutz eines LUKS- oder BitLocker-Volumes selbst ist
  die bewusst langsame Schlüsselableitung – starke Passwörter verwenden.
