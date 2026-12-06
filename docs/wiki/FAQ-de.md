# FAQ & Problemlösung

[English](FAQ) · **Deutsch**

**Wird das Image verändert?** Nein. Images werden nur gelesen; es wird nichts hineingeschrieben.

**„Archiv ist abgeschnitten“** – die `.ova` (ein tar-Archiv) ist unvollständig, meist ein abgebrochener Download. Neu
herunterladen.

**Eine Partition zeigt „unbekannt“ oder „nicht durchsuchbar“.** Das Dateisystem wird nicht unterstützt (z. B. ZFS, ReFS)
oder es ist eine Swap-Partition. Rechtsklick → *Als Rohabbild (.img) speichern* exportiert sie für andere Werkzeuge.

**„LVM-PV (Volume-Gruppe unvollständig?)“** – die LVM-Volume-Gruppe erstreckt sich über mehrere Disks. Statt einer
einzelnen `.vmdk` die `.ovf` (bzw. alle Disks der VM) öffnen.

**QCOW2-Images** (Proxmox, KVM/libvirt) werden unterstützt, auch komprimierte Images und Backing-File-Ketten – die Basis-Dateien müssen im selben Ordner liegen. LUKS-verschlüsselte QCOW2-Images werden wie andere verschlüsselte Volumes entsperrt (Doppelklick auf „Verschlüsselte QCOW2-Disk“).

**BitLocker**-Volumes werden mit Passwort, 48-stelligem Wiederherstellungsschlüssel oder .BEK-Schlüsseldatei entsperrt.
Ein nur per TPM geschütztes Volume lässt sich außerhalb seines Rechners nicht entsperren – dann den
Wiederherstellungsschlüssel verwenden (Microsoft-Konto → *Geräte* → *BitLocker-Wiederherstellungsschlüssel*, Active
Directory/Entra ID oder Ausdruck).

**Manche Dateien sind „Symlink (defekt)“.** Der Link zeigt außerhalb des Volumes oder auf virtuelle Dateisysteme wie
`/proc` – z. B. `/etc/mtab`. Sie werden beim Entpacken übersprungen und im Protokoll aufgeführt.

**Dateinamen wurden beim Entpacken geändert (Windows).** Linux erlaubt Zeichen und Namen, die Windows nicht zulässt
(`:`, `?`, `CON`, `Makefile` neben `makefile` …). Sie werden umbenannt; das Protokoll zeigt die Zuordnung. Unter Linux
bleiben die Namen erhalten.

**Falsches Passwort – jetzt muss ich warten.** Das ist die Brute-Force-Bremse: Die Wartezeit verdoppelt sich nach jedem
Fehlversuch (max. 5 Minuten) und wird nach erfolgreichem Entsperren zurückgesetzt.

**Linux: das Fenster startet nicht.** X11 oder XWayland muss verfügbar sein. AppImages ohne FUSE mit
`APPIMAGE_EXTRACT_AND_RUN=1 ./VirtualDiskInspector-*.AppImage` starten.

**Wo liegen die Einstellungen?** Windows: `%APPDATA%\VirtualDiskInspector`, Linux: `~/.config/VirtualDiskInspector`.

**Fehler gefunden oder eine Idee?** Bitte ein [Issue](https://github.com/NIXschool/virtualdisk-inspector/issues/new/choose)
anlegen. Sicherheitsprobleme: siehe [SECURITY.md](https://github.com/NIXschool/virtualdisk-inspector/blob/main/SECURITY.md).
