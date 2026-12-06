# Comparing volumes

**English** · [Deutsch](Vergleichen)

The comparison shows what changed between two virtual disks – useful after migrations, updates or for analysing system
states: which files were **added**, **removed** or **modified**, and where only **metadata** (permissions, owner, time)
changed. The images may have different formats (e.g. VMDK before, QCOW2 after) and may be encrypted.

![Comparison window](images/compare.png)

## Starting a comparison

1. Click **Compare** in the toolbar (opens its own window).
2. Choose volume **A – before** and **B – after**. All open images are offered; *Add image…* opens further ones.
   Encrypted volumes are unlocked when selected.
3. Choose the method:
   - **Quick (metadata)** – compares size, modification time, permissions and owner. Usually takes only seconds.
     Content changes with unchanged size *and* time are not detected.
   - **Thorough (SHA-256 content)** – reads every file of both volumes and compares SHA-256 checksums; detects every
     content change. Roughly 1–3 minutes per 10 GB, large systems can take hours. Progress and remaining time are shown,
     and the checksums appear in the report.
4. **Hide system noise** (on by default) excludes typical volatile paths – for Linux `/proc`, `/sys`, `/dev`, `/run`,
   `/tmp`, `/var/tmp`, `/var/cache`, `/var/log/journal` …, for Windows `pagefile.sys`, `hiberfil.sys`, `$Recycle.Bin`,
   `Windows\Temp`, `Prefetch` …. Further patterns, one per line:
   `/var/log` (path and everything below), `/home/*/.cache` (`*` within one folder level, `**` across levels),
   `*.bak` (name anywhere).
5. Click **Compare**.

## Result

- Filter chips per kind (with counts) and a path filter.
- Select an entry for details: A and B side by side (size, time, permissions, owner, link target, SHA-256).
- **Text files**: line comparison with removed (red) and added (green) lines and three lines of context.
- **Symbolic links** are compared by their target and not followed (e.g. `/lib → usr/lib` is not listed twice).
- Directory modification times are ignored (they change with every file operation inside).

## Export

**Export** saves the result as

| Format | Content |
|---|---|
| PDF report | cover data (images, volumes, method, exclusions), summary, folders with the most changes, all changes (up to 20,000 entries) with checksums |
| HTML report | the same, self-contained (no external resources), with filter and search, light/dark |
| CSV table | one row per change, column separator of your region (opens directly in Excel/LibreOffice) |
| JSON data | complete result for scripts and further processing |

Reports use the language of the user interface.

## Command line

```sh
vdinspect diff before.vmdk 1 after.qcow2 1                      # quick
vdinspect diff before.vmdk 1 after.qcow2 1 --thorough --report report.pdf --csv changes.csv
vdinspect diff a.vhdx 2 b.vhdx 2 --password-stdin --preset windows --ignore '/Users/*/Downloads'
```

`--preset auto|linux|windows|none` selects the system-noise exclusions (default: auto). Output lines start with
`+` added, `-` removed, `M` modified, `m` metadata only. See [Command line](Command-Line).
