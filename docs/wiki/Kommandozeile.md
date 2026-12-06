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

# Partition als Rohabbild speichern
vdinspect export-volume disk.vhdx 2 partition2.img

# Ganze Disk (z. B. QCOW2 oder VMDK) in ein Rohabbild umwandeln
vdinspect export-disk vm.qcow2 1 vm.raw
```

Rückgabewerte: `0` Erfolg, `1` Aufruf, `2` Entpacken mit Fehlern beendet, `3` Fehler, `4` falscher Schlüssel,
`5` durch die Brute-Force-Bremse gesperrt.
