# Bedienung

[English](Usage) · **Deutsch**

## Image öffnen

Datei ins Fenster ziehen, **Öffnen** klicken (Strg+O), im Explorer/Dateimanager doppelklicken (nach Eintrag in
„Öffnen mit“) oder als Argument übergeben. Bei OVF-Exporten entweder die `.ovf` (alle Disks) oder eine einzelne `.vmdk`
öffnen; `.ova`-Dateien werden direkt geöffnet, ohne sie zu entpacken.

Der **Baum** zeigt Image → Disk → Volume → Ordner. Bei mehreren Disks (z. B. OVF mit zwei VMDKs) werden die Partitionen
unter ihrer Disk gruppiert. Enthält ein Image ein Root-Dateisystem (`/etc` und `/usr`), wird es automatisch geöffnet.

## Durchsuchen und Vorschau

![Durchsuchen im Dunkelmodus](images/windows-dark.png)

- Dateiliste mit Größe, Änderungszeit, Typ, Unix-Rechten und Besitzer (Namen aus `/etc/passwd` des Images).
- Klick auf eine Spaltenüberschrift sortiert (Ordner immer zuerst).
- **Vorschau:** Bilder, Text/Konfiguration/Code mit Syntax-Hervorhebung, `.gz`-Texte (rotierte Logs, Manpages),
  Hex-Ansicht für Binärdateien. Doppelklick öffnet eine temporäre Kopie mit dem zugeordneten Programm.
- Navigation: Enter / Doppelklick öffnet, Rücktaste oder Alt+↑ geht zum übergeordneten Ordner, Alt+←/→ oder die
  **Maus-Zurück/Vor-Tasten** für den Verlauf, Strg+L zum Eintippen eines Pfads (z. B. `/var/www`).

## Suche

![Suche](images/search.png)

Namen oder Muster (`*.conf`, `id_?sa*`) ins Suchfeld tippen und Enter drücken (Strg+F). Gesucht wird rekursiv unterhalb
des aktuellen Ordners. Rechtsklick auf einen Treffer → **Im Ordner anzeigen** springt zum Fundort; Esc beendet die Suche.

## Entpacken

Einträge markieren und **Entpacken…** klicken (Strg+E); ohne Markierung wird der aktuelle Ordner entpackt. Rechtsklick
auf ein Volume im Baum entpackt das **komplette Volume** oder speichert es als **Rohabbild (.img)**.

Optionen: vollständigen Pfad beibehalten (`Ziel\var\www\…`), Umgang mit vorhandenen Dateien (überschreiben/überspringen/
umbenennen), Zielordner danach öffnen. Ein Protokoll listet umbenannte und übersprungene Einträge.

- Symlinks werden aufgelöst (mit Schleifenschutz); defekte Links und Gerätedateien werden übersprungen.
- Unter Windows werden ungültige Namen (`: * ? " < > |`, Punkt am Ende, `CON` …) und Groß-/Kleinschreibungs-Kollisionen
  umbenannt, lange Pfade funktionieren.
- Unter Linux bleiben die Namen unverändert und die Unix-Rechte (rwx) werden übernommen.
- Dateien lassen sich auch in den Explorer bzw. einen Linux-Dateimanager ziehen (bis 500 MB / 5.000 Dateien).

## Rechtsklick-Menü (Explorer / Dateimanager)

Nach der Installation (oder Menü `…` → *Ins Rechtsklick-Menü eintragen*) haben Disk-Images ein Untermenü **VirtualDisk Inspector**:

| Eintrag | Wirkung |
|---|---|
| Öffnen | öffnet das Image im Hauptfenster |
| Entpacken nach… | kleiner Dialog: Volumes wählen (verschlüsselte entsperren), Zielordner und Umgang mit vorhandenen Dateien |
| In Ordner daneben entpacken | startet sofort: alles Lesbare landet in einem Ordner mit dem Namen des Images (`server.vmdk` → `server\`), mehrere Volumes in je einem Unterordner; der Ordner öffnet sich danach |
| Vergleichen mit… | öffnet den [Vergleich](Vergleichen) mit diesem Image als A und fragt nach B |

**Windows:** Mit dem Installer erscheint das Untermenü direkt im Windows-11-Menü (siehe [Installation](Installation-de)); die portable Version zeigt es unter *Weitere Optionen anzeigen* (Umschalt+F10). Windows 10 zeigt es direkt.
**Linux:** Dolphin (KDE) – Untermenü *VirtualDisk Inspector*; Nemo (Cinnamon) – Einträge *VirtualDisk Inspector: …*;
Thunar (XFCE) – Untermenü, nach Neustart von Thunar (`thunar -q`); Nautilus (GNOME) – unter *Skripte → VirtualDisk
Inspector* (Nautilus bietet ohne Erweiterungen keine Menüs je Dateityp). Das .deb richtet Dolphin und Nemo für alle Benutzer
ein; Menü `…` → *Ins Anwendungsmenü, „Öffnen mit“ und den Dateimanager eintragen* richtet alle installierten Dateimanager
für den aktuellen Benutzer ein.

Entsprechung auf der Kommandozeile: `vdinspect extract-all <image> [-o <ziel>]`.

## Darstellung und Sprache

Menü `…` → **Darstellung**: automatisch (folgt dem System), hell oder dunkel – wirkt sofort.
Menü `…` → **Sprache**: English, Deutsch, Français, Español, Italiano, Ελληνικά (Neustart; geöffnete Images werden
wieder geöffnet).

![Linux-Version, dunkel](images/linux-dark.png)

## Tastenkürzel

| Taste | Aktion |
|---|---|
| Strg+O | Image öffnen |
| Strg+L | Pfadfeld |
| Strg+F | Suche |
| Strg+E | Entpacken |
| Enter | Ordner/Datei öffnen |
| Rücktaste, Alt+↑ | Übergeordneter Ordner |
| Alt+←/→, Maus-Zurück/Vor | Verlauf |
| F5 | Aktualisieren |
| F1 | Info & Lizenzen |
| Esc | Laufenden Vorgang abbrechen / Suche beenden |
