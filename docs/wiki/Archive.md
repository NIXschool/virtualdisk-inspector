# Archive

[English](Archives) · **Deutsch**

VirtualDisk Inspector öffnet Archive wie Disk-Images: Baum, Vorschau, Suche, Entpacken, Drag & Drop und
[Vergleich](Vergleichen) funktionieren genauso. Archive werden nur gelesen, nie verändert.

## Unterstützt

| Format | Hinweise |
|---|---|
| ZIP | auch passwortgeschützt (ZipCrypto, AES-256); Unix-Rechte, wenn unter Linux erstellt |
| 7z | LZMA/LZMA2, BZip2, PPMd, solide und nicht solide, AES-256 inkl. verschlüsselter Dateinamen |
| RAR 4 und 5 | auch solide und passwortgeschützt inkl. verschlüsselter Dateinamen (nur Entpacken) |
| TAR | Rechte, Besitzer, Zeiten und symbolische Links |
| .tar.gz / .tgz, .tar.bz2, .tar.xz, .tar.zst | die äußere Kompression wird zuerst in eine temporäre Datei entpackt |
| einzelne .gz, .bz2, .xz, .zst | erscheint als Ordner mit der einen Datei |

**Passwortgeschützte Archive** erscheinen mit Schloss: Doppelklick und Passwort eingeben – derselbe Dialog und dieselbe
Brute-Force-Bremse wie bei verschlüsselten Volumes. **Solide Archive** (7z, solides RAR) erlauben keinen Sprung zu einer
einzelnen Datei; beim ersten Zugriff wird der Inhalt einmal in einen temporären Zwischenspeicher entpackt, danach ist alles
schnell.

Einschränkungen: Unter Linux erstellte 7z-Archive zeigen keine Unix-Rechte und speichern symbolische Links als kleine
Dateien (die Bibliothek reicht diese Angaben nicht weiter); Archive in diesen Formaten erstellen ist nicht vorgesehen – dafür
7-Zip verwenden.

## Archive und Images innerhalb eines Volumes

Doppelklick auf eine `.zip`, `.tar.gz`, `.vmdk`, `.qcow2` … *innerhalb* eines Images oder Archivs: Sie öffnet sich hier als
weitere Ebene im Baum (über eine temporäre Kopie), z. B. ein Backup-Archiv auf einem Server-Image – ohne es vorher
herauszukopieren.

## Als Archiv speichern

**Entpacken…** bietet *Speichern als: eine Archivdatei*:

| Format | Verwendung |
|---|---|
| `.tar.gz` | empfohlen – behält Unix-Rechte, Besitzer (mit Namen), Zeiten und symbolische Links |
| `.tar.zst` | wie `.tar.gz`, schneller und meist kleiner |
| `.tar` | unkomprimiert |
| `.zip` | für Windows-Empfänger; behält Rechte und Links, aber keine Besitzer |

Kommandozeile: `vdinspect pack server.vmdk 1 /etc /home/anna -o backup.tar.gz [--full-path]`. Geprüft: So geschriebene
Archive entpackt GNU tar identisch zum Original (Inhalte, Rechte, Besitzer, Links, Zeiten, lange und nicht-ASCII-Namen).

## Rechtsklick-Menü

Auch Archiv-Endungen (`.zip`, `.7z`, `.rar`, `.tar`, `.tgz`, `.gz`, `.bz2`, `.xz`, `.zst` …) bekommen das Untermenü
*VirtualDisk Inspector*. VirtualDisk Inspector wird dafür **nicht** Standardprogramm – die ZIP-Funktion von Windows, 7-Zip
oder WinRAR bleiben, wie sie sind.
