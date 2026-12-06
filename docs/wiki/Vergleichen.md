# Volumes vergleichen

[English](Compare) · **Deutsch**

Der Vergleich zeigt, was sich zwischen zwei virtuellen Festplatten geändert hat – nützlich nach Migrationen, Updates oder
zur Analyse von Systemständen: welche Dateien **hinzugefügt**, **entfernt** oder **verändert** wurden und wo sich nur
**Metadaten** (Rechte, Besitzer, Zeit) geändert haben. Die Images dürfen unterschiedliche Formate haben (z. B. VMDK vorher,
QCOW2 nachher) und verschlüsselt sein.

![Vergleichsfenster](images/compare.png)

## Vergleich starten

1. In der Werkzeugleiste auf **Vergleichen** klicken (öffnet ein eigenes Fenster).
2. Volume **A – vorher** und **B – nachher** wählen. Alle geöffneten Images stehen zur Auswahl; *Image hinzufügen…* öffnet
   weitere. Verschlüsselte Volumes werden beim Auswählen entsperrt.
3. Verfahren wählen:
   - **Schnell (Metadaten)** – vergleicht Größe, Änderungszeit, Rechte und Besitzer. Dauert meist nur Sekunden.
     Inhaltsänderungen bei gleicher Größe *und* Zeit bleiben unerkannt.
   - **Gründlich (SHA-256-Inhalt)** – liest jede Datei beider Volumes und vergleicht SHA-256-Prüfsummen; findet jede
     Inhaltsänderung. Grob 1–3 Minuten pro 10 GB, große Systeme auch Stunden. Fortschritt und Restzeit werden angezeigt,
     die Prüfsummen erscheinen im Bericht.
4. **Systemrauschen ausblenden** (standardmäßig an) schließt typische flüchtige Pfade aus – für Linux `/proc`, `/sys`,
   `/dev`, `/run`, `/tmp`, `/var/tmp`, `/var/cache`, `/var/log/journal` …, für Windows `pagefile.sys`, `hiberfil.sys`,
   `$Recycle.Bin`, `Windows\Temp`, `Prefetch` …. Weitere Muster, eines pro Zeile:
   `/var/log` (Pfad samt Inhalt), `/home/*/.cache` (`*` innerhalb einer Ordnerebene, `**` über Ebenen hinweg),
   `*.bak` (Name an beliebiger Stelle).
5. **Vergleichen** klicken.

## Ergebnis

- Filter je Art (mit Anzahl) und ein Pfadfilter.
- Eintrag auswählen für Details: A und B nebeneinander (Größe, Zeit, Rechte, Besitzer, Link-Ziel, SHA-256).
- **Textdateien**: Zeilenvergleich mit entfernten (rot) und hinzugefügten (grün) Zeilen und drei Zeilen Kontext.
- **Symbolische Links** werden über ihr Ziel verglichen und nicht verfolgt (z. B. erscheint `/lib → usr/lib` nicht doppelt).
- Änderungszeiten von Ordnern werden ignoriert (sie ändern sich bei jeder Dateioperation darin).

## Export

**Exportieren** speichert das Ergebnis als

| Format | Inhalt |
|---|---|
| PDF-Bericht | Eckdaten (Images, Volumes, Verfahren, Ausschlüsse), Zusammenfassung, Ordner mit den meisten Änderungen, alle Änderungen (bis 20.000 Einträge) mit Prüfsummen |
| HTML-Bericht | dasselbe, eigenständig (keine externen Quellen), mit Filter und Suche, hell/dunkel |
| CSV-Tabelle | eine Zeile pro Änderung, Spaltentrenner der Region (öffnet direkt in Excel/LibreOffice) |
| JSON-Daten | vollständiges Ergebnis für Skripte und Weiterverarbeitung |

Berichte erscheinen in der Sprache der Oberfläche.

## Kommandozeile

```sh
vdinspect diff vorher.vmdk 1 nachher.qcow2 1                    # schnell
vdinspect diff vorher.vmdk 1 nachher.qcow2 1 --thorough --report bericht.pdf --csv aenderungen.csv
vdinspect diff a.vhdx 2 b.vhdx 2 --password-stdin --preset windows --ignore '/Users/*/Downloads'
```

`--preset auto|linux|windows|none` wählt die Ausschlüsse für Systemrauschen (Standard: auto). Ausgabezeilen beginnen mit
`+` hinzugefügt, `-` entfernt, `M` verändert, `m` nur Metadaten. Siehe [Kommandozeile](Kommandozeile).
