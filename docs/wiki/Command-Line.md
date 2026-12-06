# Command line (`vdinspect`)

**English** · [Deutsch](Kommandozeile)

`vdinspect` offers the same core functions for scripts and terminals (Windows: `vdinspect.exe`, Linux: `vdinspect`).
Paths inside the image use Unix notation; `<vol>` is the volume number shown by `info`.

```
vdinspect info    <image>
vdinspect ls      <image> <vol> [path]
vdinspect cat     <image> <vol> <path>
vdinspect find    <image> <vol> <pattern> [path]
vdinspect extract <image> <vol> <path>... -o <target> [--full-path] [--skip|--rename]
vdinspect export-volume <image> <vol> <target.img>
vdinspect export-disk   <image> <disk> <target.img>
vdinspect extract-all <image> [-o <target>] [--skip|--rename]
vdinspect pack    <image> <vol> <path>... -o <file.tar.gz|.tar.zst|.tar|.zip> [--full-path]
vdinspect diff    <imageA> <vol> <imageB> <vol> [--thorough] [--preset auto|linux|windows|none]
                  [--ignore <pattern>]... [--json <file>] [--csv <file>] [--report <file.pdf|.html>]
```

Options: `--lang en|de|fr|es|it|el` · encrypted volumes: `--ask-password`, `--password-stdin`, `--keyfile <file>`

## Examples

```sh
# What is inside?
vdinspect info server.ovf
#   Disk: server-1.vmdk  [VMDK]  50 GB
#   [1] Partition 1 · ext · 49 GB
#   [2] Partition 2 · Linux swap · 1022 MB  (not browsable)

# List a folder and print a file
vdinspect ls  server.ovf 1 /etc/nginx
vdinspect cat server.ovf 1 /etc/hostname

# Find all *.conf files below /etc
vdinspect find server.ovf 1 '*.conf' /etc

# Extract /var/www and /etc/nginx keeping the full path
vdinspect extract server.ovf 1 /var/www /etc/nginx -o ./backup --full-path

# Encrypted Linux installation: ask for the passphrase (no echo)
vdinspect info laptop.vdi --ask-password
vdinspect extract laptop.vdi 4 /home/user/Documents -o ./docs --ask-password

# Extract everything readable (all volumes) into a folder next to the image
vdinspect extract-all server.vmdk

# Save /etc and /home as one tar.gz (permissions, owners and links preserved)
vdinspect pack server.vmdk 1 /etc /home -o backup.tar.gz

# Archives work like images
vdinspect ls backup.tar.gz 1 /etc
vdinspect info secret.7z --ask-password

# Save a partition as raw image
vdinspect export-volume disk.vhdx 2 partition2.img

# Convert a whole disk (e.g. QCOW2 or VMDK) into a raw image
vdinspect export-disk vm.qcow2 1 vm.raw

# Compare two states of a server (thorough, with PDF report) – see Comparing volumes
vdinspect diff before.vmdk 1 after.qcow2 1 --thorough --report report.pdf
```

Exit codes: `0` success, `1` usage, `2` extraction or comparison finished with errors (unreadable entries), `3` error, `4` wrong key, `5` locked by the
brute-force brake.
