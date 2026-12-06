# Verschlüsselte Volumes (LUKS)

[English](Encrypted-Volumes) · **Deutsch**

Verschlüsselte Volumes erscheinen mit einem Schloss-Symbol. LUKS1 und LUKS2 lassen sich entsperren – auch in Partitionen
und mit LVM darin, dem typischen Aufbau einer verschlüsselten Linux-Installation (Partition → LUKS → LVM → ext4).

## Entsperren

1. Doppelklick auf das verschlüsselte Volume (oder Rechtsklick → **Entsperren…**, oder die Schaltfläche in der Vorschau).
2. Passwort eingeben – oder eine **Schlüsseldatei** wählen (ihr Inhalt wird unverändert verwendet, wie bei
   `cryptsetup --key-file`).
3. **Entsperren** klicken. Die Schlüsselableitung dauert einige Sekunden (Argon2 mit 1 GiB Speicher ≈ 2–4 s).

Danach erscheinen die enthaltenen Volumes (Dateisystem, Partitionen oder LVM-Volumes) unter dem verschlüsselten Volume,
und das Root-Dateisystem wird geöffnet. Kommandozeile: siehe [Kommandozeile](Kommandozeile).

## Unterstützt

| | |
|---|---|
| Versionen | LUKS1, LUKS2, LUKS-verschlüsseltes QCOW2 |
| Schlüsselableitung | PBKDF2 (SHA-1/256/384/512), Argon2i, Argon2id |
| Verschlüsselung | aes-xts-plain64/plain, aes-cbc-essiv:sha256, aes-cbc-plain64/plain |
| Sektorgrößen | 512 und 4096 Byte |

Nicht unterstützt: andere Verfahren (Serpent, Twofish), getrennte Header, BitLocker (nur erkannt – vorher unter Windows
entsperren bzw. mit `manage-bde -off` entschlüsseln).

## Sicherheit

- Passwörter und Schlüssel liegen **nur im Arbeitsspeicher** und werden nach Gebrauch überschrieben. Nichts wird gespeichert.
- **Brute-Force-Bremse:** Nach jedem Fehlversuch wird der nächste Versuch für dieses Volume verzögert – 3 s, 6 s, 12 s,
  24 s … bis 5 Minuten. Während der Wartezeit wird selbst das richtige Passwort abgelehnt, der Dialog zeigt einen
  Countdown. Der Zähler wird pro Volume (als Hash) im Benutzerprofil gespeichert, gilt für Oberfläche und Kommandozeile
  und übersteht Neustarts; nach erfolgreichem Entsperren wird er zurückgesetzt.
- Die Bremse schützt Versuche über dieses Programm. Der kryptografische Schutz eines LUKS-Volumes selbst ist die bewusst
  langsame Schlüsselableitung – starke Passwörter verwenden.
