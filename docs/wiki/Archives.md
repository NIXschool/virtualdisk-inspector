# Archives

**English** · [Deutsch](Archive)

VirtualDisk Inspector opens archives like disk images: tree, preview, search, extraction, drag & drop and
[comparison](Compare) work the same way. Archives are only read, never changed.

## Supported

| Format | Notes |
|---|---|
| ZIP | also password protected (ZipCrypto, AES-256); Unix permissions if created on Linux |
| 7z | LZMA/LZMA2, BZip2, PPMd, solid and non-solid, AES-256 incl. encrypted file names |
| RAR 4 and 5 | also solid and password protected incl. encrypted file names (extraction only) |
| TAR | permissions, owners, times and symbolic links |
| .tar.gz / .tgz, .tar.bz2, .tar.xz, .tar.zst | the outer compression is decompressed into a temporary file first |
| single .gz, .bz2, .xz, .zst | appears as a folder with the one file |

**Password protected archives** appear with a lock: double-click and enter the password – same dialog and brute-force
brake as for encrypted volumes. **Solid archives** (7z, solid RAR) cannot jump to a single file; on the first access the
content is decompressed into a temporary cache once, after that everything is fast.

Limitations: 7z archives created on Linux show no Unix permissions and store symbolic links as small files (the library
does not pass this information on); creating archives in these formats is not offered – use 7-Zip for that.

## Archives and images inside a volume

Double-click a `.zip`, `.tar.gz`, `.vmdk`, `.qcow2` … *inside* an image or archive: it opens here as a further level in
the tree (via a temporary copy), e.g. a backup archive on a server image – no need to extract it first.

## Save as archive

**Extract…** offers *Save as: one archive file*:

| Format | Use |
|---|---|
| `.tar.gz` | recommended – keeps Unix permissions, owners (with names), times and symbolic links |
| `.tar.zst` | like `.tar.gz`, faster and usually smaller |
| `.tar` | uncompressed |
| `.zip` | for Windows recipients; keeps permissions and links, but not owners |

Command line: `vdinspect pack server.vmdk 1 /etc /home/anna -o backup.tar.gz [--full-path]`. Verified: archives
written this way unpack with GNU tar identically to the source (contents, permissions, owners, links, times, long and
non-ASCII names).

## Right-click menu

Archive extensions (`.zip`, `.7z`, `.rar`, `.tar`, `.tgz`, `.gz`, `.bz2`, `.xz`, `.zst` …) get the submenu
*VirtualDisk Inspector* as well. VirtualDisk Inspector does **not** become the default program for them – Windows'
own ZIP handling, 7-Zip or WinRAR stay as they are.
