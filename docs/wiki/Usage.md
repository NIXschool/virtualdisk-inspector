# Usage

**English** · [Deutsch](Bedienung)

## Opening an image

Drag the file onto the window, click **Open** (Ctrl+O), double-click it in Explorer/file manager (after “Open with”
registration) or pass it on the command line. For OVF exports open either the `.ovf` (all disks) or a single `.vmdk`;
`.ova` files are opened directly without unpacking.

The **tree** shows image → disk → volume → folders. With several disks (e.g. an OVF with two VMDKs) the partitions are
grouped below their disk. If an image contains a root file system (`/etc` and `/usr`), it is opened automatically.

## Browsing and preview

![Browsing in dark mode](images/windows-dark.png)

- File list with size, modification time, type, Unix permissions and owner (names from the image's `/etc/passwd`).
- Click a column header to sort (folders always first).
- **Preview:** images, text/configuration/code with syntax highlighting, `.gz` texts (rotated logs, man pages),
  hex view for binaries. Double-click opens a temporary copy with the associated program.
- Navigation: Enter / double-click to open, Backspace or Alt+↑ for the parent folder, Alt+←/→ or the **mouse
  back/forward buttons** for the history, Ctrl+L to type a path (e.g. `/var/www`).

## Search

![Search](images/search.png)

Type a name or wildcard pattern (`*.conf`, `id_?sa*`) into the search box and press Enter (Ctrl+F). The search runs
recursively below the current folder. Right-click a match → **Show in folder** jumps to its location; Esc ends the search.

## Extracting

Select entries and click **Extract…** (Ctrl+E); without a selection the current folder is extracted. Right-click a volume
in the tree to extract the **whole volume** or save it as a **raw image (.img)**.

Options: keep the full source path (`target\var\www\…`), what to do with existing files (overwrite/skip/rename), open
the target folder afterwards. A report lists renamed and skipped entries.

- Symlinks are resolved (with loop protection); broken links and device files are skipped.
- On Windows, invalid names (`: * ? " < > |`, trailing dots, `CON` …) and case collisions are renamed, long paths work.
- On Linux, names are kept unchanged and the Unix permissions (rwx) are applied.
- You can also drag files into Explorer or a Linux file manager (up to 500 MB / 5,000 files).

## Right-click menu (Explorer / file manager)

After installation (or menu `…` → *Add to right-click menu*) disk images get a submenu **VirtualDisk Inspector**:

| Entry | Effect |
|---|---|
| Open | opens the image in the main window |
| Extract to… | small dialog: choose volumes (unlock encrypted ones), target folder and what to do with existing files |
| Extract to folder next to it | starts immediately: everything readable goes into a folder named after the image (`server.vmdk` → `server\`), several volumes into one sub-folder each; the folder opens afterwards |
| Compare with… | opens the [comparison](Compare) with this image as A and asks for B |

**Windows:** with the installer the submenu appears directly in the Windows 11 menu (see [Installation](Installation)); the portable version shows it under *Show more options* (Shift+F10). Windows 10 shows it directly.
**Linux:** Dolphin (KDE) – submenu *VirtualDisk Inspector*; Nemo (Cinnamon) – entries *VirtualDisk Inspector: …*;
Thunar (XFCE) – submenu, after restarting Thunar (`thunar -q`); Nautilus (GNOME) – under *Scripts → VirtualDisk
Inspector* (Nautilus offers no per-file-type menus without extensions). The .deb sets up Dolphin and Nemo for all users;
menu `…` → *Add to application menu, “Open with” and file manager* sets up all installed file managers for the current user.

Command line equivalent: `vdinspect extract-all <image> [-o <target>]`.

## Appearance and language

Menu `…` → **Appearance**: automatic (follows the system), light or dark – applies instantly.
Menu `…` → **Language**: English, Deutsch, Français, Español, Italiano, Ελληνικά (restart; open images are reopened).

![Linux version, dark](images/linux-dark.png)

## Keyboard shortcuts

| Key | Action |
|---|---|
| Ctrl+O | Open image |
| Ctrl+L | Path field |
| Ctrl+F | Search |
| Ctrl+E | Extract |
| Enter | Open folder/file |
| Backspace, Alt+↑ | Parent folder |
| Alt+←/→, mouse back/forward | History |
| F5 | Refresh |
| F1 | Info & licenses |
| Esc | Cancel running operation / end search |
