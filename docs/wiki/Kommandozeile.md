# Kommandozeile (`vdinspect`)

[English](Command-Line) · **Deutsch**

`vdinspect` bietet die Kernfunktionen für Skripte und Terminal (Windows: `vdinspect.exe`, Linux: `vdinspect`). Pfade im
Image in Unix-Schreibweise; `<vol>` ist die Volume-Nummer aus `info`.

```
vdinspect info    <image>
vdinspect ls      <image> <vol> [pfad]
vdinspect cat     <image> <vol> <pfad>
vdinspect find    <image> <vol> <muster> [pfad]
vdinspect extract <image> <vol> <pfad>... -o <ziel> [--full-path] [--skip|--rename]
vdinspect export-volume <image> <vol> <ziel.img>
vdinspect export-disk   <image> <disk> <ziel.img>
vdinspect extract-all <image> [-o <ziel>] [--skip|--rename]
vdinspect pack    <image> <vol> <pfad>... -o <datei.tar.gz|.tar.zst|.tar|.zip> [--full-path]
vdinspect diff    <imageA> <vol> <imageB> <vol> [--thorough] [--preset auto|linux|windows|none]
                  [--ignore <muster>]... [--json <datei>] [--csv <datei>] [--report <datei.pdf|.html>]
```

Optionen: `--lang en|de|fr|es|it|el` · verschlüsselte Volumes: `--ask-password`, `--password-stdin`, `--keyfile <datei>`

## Beispiele

```sh
# Was ist drin?
vdinspect info server.ovf --lang de
#   Disk: server-1.vmdk  [VMDK]  50 GB
#   [1] Partition 1 · ext · 49 GB
#   [2] Partition 2 · Linux swap · 1022 MB  (nicht durchsuchbar)

# Ordner auflisten und Datei ausgeben
vdinspect ls  server.ovf 1 /etc/nginx
vdinspect cat server.ovf 1 /etc/hostname

# Alle *.conf unterhalb von /etc finden
vdinspect find server.ovf 1 '*.conf' /etc

# /var/www und /etc/nginx mit vollständigem Pfad entpacken
vdinspect extract server.ovf 1 /var/www /etc/nginx -o ./backup --full-path

# Verschlüsselte Linux-Installation: Passwort abfragen (ohne Anzeige)
vdinspect info laptop.vdi --ask-password
vdinspect extract laptop.vdi 4 /home/user/Documents -o ./docs --ask-password

# Alles Lesbare (alle Volumes) in einen Ordner neben dem Image entpacken
vdinspect extract-all server.vmdk

# /etc und /home als eine tar.gz speichern (Rechte, Besitzer und Links bleiben erhalten)
vdinspect pack server.vmdk 1 /etc /home -o backup.tar.gz

# Archive funktionieren wie Images
vdinspect ls backup.tar.gz 1 /etc
vdinspect info geheim.7z --ask-password

# Partition als Rohabbild speichern
vdinspect export-volume disk.vhdx 2 partition2.img

# Ganze Disk (z. B. QCOW2 oder VMDK) in ein Rohabbild umwandeln
vdinspect export-disk vm.qcow2 1 vm.raw

# Zwei Stände eines Servers vergleichen (gründlich, mit PDF-Bericht) – siehe Volumes vergleichen
vdinspect diff vorher.vmdk 1 nachher.qcow2 1 --thorough --report bericht.pdf
```

Rückgabewerte: `0` Erfolg, `1` Aufruf, `2` Entpacken oder Vergleich mit Fehlern beendet (nicht lesbare Einträge), `3` Fehler, `4` falscher Schlüssel,
`5` durch die Brute-Force-Bremse gesperrt.
