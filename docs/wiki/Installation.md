# Installation

**English** · [Deutsch](Installation-de)

Download the files from the [latest release](https://github.com/NIXschool/virtualdisk-inspector/releases/latest).
All builds are self-contained – no .NET installation is required. Verify downloads with `SHA256SUMS-<version>.txt`.

## Windows 10/11 (x64)

| File | Use |
|---|---|
| `VirtualDiskInspector-<ver>-setup.exe` | Installer: Program Files, start menu, optional desktop shortcut, “Open with” and right-click menu (open, extract, compare) for disk images. Uninstall via *Settings → Apps*. |
| `VirtualDiskInspector-<ver>-portable.exe` | Single EXE, runs without installation (e.g. from a USB stick). Optional: menu `…` → *Add to right-click menu and “Open with”*. |
| `vdinspect-<ver>-win-x64.exe` | Command line tool |

The installer asks for administrator rights (installation into Program Files). Settings are stored in
`%APPDATA%\VirtualDiskInspector`.

**Windows 11 context menu:** to show *VirtualDisk Inspector* directly in the new right-click menu (without *Show more
options*), Windows requires a signed app package. The installer therefore registers a small package without program files
(only the menu handler `VdiContextMenu.dll` in the installation folder) and adds its **self-signed certificate**
*NIXschool VirtualDisk Inspector* to the certificate store *Trusted People* of this computer. This store only applies to
app packages. Uninstalling removes package and certificate again. The portable version shows the entries under
*Show more options*.

## Linux (x64)

| File | Use |
|---|---|
| `virtualdisk-inspector_<ver>_amd64.deb` | Debian/Ubuntu/Mint: `sudo apt install ./virtualdisk-inspector_<ver>_amd64.deb` – installs to `/opt`, adds `virtualdisk-inspector` and `vdinspect` to the PATH, application menu entry, file associations and right-click menus for Dolphin and Nemo. |
| `VirtualDiskInspector-<ver>-x86_64.AppImage` | Any distribution: `chmod +x VirtualDiskInspector-*.AppImage && ./VirtualDiskInspector-*.AppImage`. Optional: menu `…` → *Add to application menu, “Open with” and file manager*. |
| `VirtualDiskInspector-<ver>-linux-x64.tar.gz` | Portable archive: extract and run `./virtualdisk-inspector`, or `./install.sh` (current user, `~/.local`, incl. file manager menus) / `sudo ./install.sh --system` (all users). Remove with `./install.sh --uninstall`. |
| `vdinspect-<ver>-linux-x64` | Command line tool |

Requirements: X11 or XWayland, fontconfig and ICU – present on every desktop distribution. Settings are stored in
`~/.config/VirtualDiskInspector`.

Reading images often needs no special rights; images owned by other users (e.g. in `/var/lib/libvirt/images`) need
read permission.
