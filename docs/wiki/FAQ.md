# FAQ & troubleshooting

**English** · [Deutsch](FAQ-de)

**Is the image modified?** No. Images are opened read-only; nothing is written to them.

**“Archive is truncated”** – the `.ova` (a tar archive) is incomplete, usually an interrupted download. Download it again.

**A partition shows “unknown” or “not browsable”.** The file system is not supported (e.g. ZFS, ReFS) or the partition is
swap. Right-click → *Save as raw image (.img)* exports it for other tools.

**“LVM PV (volume group incomplete?)”** – the LVM volume group spans several disks. Open the `.ovf` (or all disks of the
VM) instead of a single `.vmdk`.

**QCOW2 images** (Proxmox, KVM/libvirt) are supported, including compressed images and backing-file chains – keep the backing files in the same folder. Encrypted QCOW2 is not supported yet: `qemu-img convert --object secret,id=s0,data=… --image-opts … -O qcow2 plain.qcow2` first.

**BitLocker** volumes are detected but cannot be unlocked yet. Unlock them in Windows or decrypt them first
(`manage-bde -off`).

**Some files are “Symlink (broken)”.** The link points outside the volume or to virtual file systems like `/proc` – for
example `/etc/mtab`. These are skipped when extracting and listed in the report.

**File names were changed after extracting (Windows).** Linux allows characters and names that Windows does not
(`:`, `?`, `CON`, `Makefile` next to `makefile` …). They are renamed; the report shows the mapping. On Linux names are kept.

**Wrong passphrase – now I have to wait.** That is the brute-force brake: the delay doubles after every failed attempt
(max. 5 minutes) and is reset after a successful unlock.

**Linux: the window does not start.** Make sure X11 or XWayland is available. For AppImages without FUSE, start with
`APPIMAGE_EXTRACT_AND_RUN=1 ./VirtualDiskInspector-*.AppImage`.

**Where are settings stored?** Windows: `%APPDATA%\VirtualDiskInspector`, Linux: `~/.config/VirtualDiskInspector`.

**Found a bug or have an idea?** Please open an [issue](https://github.com/NIXschool/virtualdisk-inspector/issues/new/choose).
Security problems: see [SECURITY.md](https://github.com/NIXschool/virtualdisk-inspector/blob/main/SECURITY.md).
