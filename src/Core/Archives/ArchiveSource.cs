using System.Security.Cryptography;
using SharpCompress.Archives;
using SharpCompress.Readers;
using VirtualDiskInspector.Core.Localization;

namespace VirtualDiskInspector.Core.Archives;

/// <summary>
/// An archive file opened for browsing. An outer compression (.gz/.bz2/.xz/.zst, also .tgz etc.) is decompressed into a
/// temporary file first; a TAR inside is then opened with random access, anything else appears as a single file.
/// Encrypted archives need a password before their content is shown (<see cref="NeedsPassword"/>).
/// </summary>
public sealed class ArchiveSource : IDisposable
{
    private readonly string _tempDir;
    private string _archivePath;
    private ArchiveKind _contentKind;
    private DateTime _modified;
    private Security.TempBudget _budget = new(long.MaxValue);

    private ArchiveSource(string path, string tempDir)
    {
        _archivePath = path;
        _tempDir = tempDir;
    }

    public string SourcePath { get; private set; } = "";

    /// <summary>e.g. "ZIP", "7z", "RAR", "TAR.GZ", "XZ".</summary>
    public string Label { get; private set; } = "";

    public bool NeedsPassword { get; private set; }

    /// <summary>e.g. "7z · AES-256 · encrypted file names".</summary>
    public string? EncryptionDetails { get; private set; }

    public static ArchiveSource Open(string path, string tempDir)
    {
        var src = new ArchiveSource(path, tempDir)
        {
            SourcePath = path,
            _modified = File.GetLastWriteTimeUtc(path),
            _budget = new Security.TempBudget(Security.Limits.TempBudget(tempDir)),
        };
        ArchiveKind kind;
        using (var fs = File.OpenRead(path))
        {
            kind = ArchiveFormats.Detect(fs) ?? throw new InvalidDataException(Loc.T("arc.unknown"));
        }

        src._contentKind = kind;
        src.Label = ArchiveFormats.Label(kind);
        if (ArchiveFormats.IsCompressedStream(kind))
        {
            // remove the outer compression layer
            Directory.CreateDirectory(tempDir);
            var inner = Path.Combine(tempDir, "content-" + Guid.NewGuid().ToString("N")[..8]);
            using (var input = File.OpenRead(path))
            using (var output = File.Create(inner))
            {
                ArchiveFormats.Decompress(kind, input, output, src._budget);
            }

            src._archivePath = inner;
            using (var fs = File.OpenRead(inner))
            {
                src._contentKind = ArchiveFormats.Detect(fs) == ArchiveKind.Tar ? ArchiveKind.Tar : kind;
            }

            if (src._contentKind == ArchiveKind.Tar)
            {
                src.Label = "TAR." + src.Label;
            }
        }

        src.ProbeEncryption();
        return src;
    }

    private void ProbeEncryption()
    {
        if (_contentKind is not (ArchiveKind.Zip or ArchiveKind.SevenZip or ArchiveKind.Rar))
        {
            return;
        }

        try
        {
            using var a = ArchiveFactory.OpenArchive(new CachedFileStream(_archivePath), new ReaderOptions());
            var encrypted = a.IsEncrypted || a.Entries.Any(e => e.IsEncrypted);
            if (encrypted)
            {
                NeedsPassword = true;
                EncryptionDetails = $"{Label} · {Loc.T("arc.encrypted")}";
            }
        }
        catch (Exception ex) when (IsPasswordProblem(ex))
        {
            // header encryption: not even the file list is readable without the password
            NeedsPassword = true;
            EncryptionDetails = $"{Label} · {Loc.T("arc.encryptedNames")}";
        }
    }

    private static bool IsPasswordProblem(Exception ex) =>
        ex is CryptographicException or SharpCompress.Common.CryptographicException
        || ex.Message.Contains("password", StringComparison.OrdinalIgnoreCase)
        || ex.Message.Contains("encrypt", StringComparison.OrdinalIgnoreCase);

    /// <summary>Creates the file system; for encrypted archives returns null if the password is wrong.</summary>
    internal ArchiveFileSystem? CreateFileSystem(string? password, CancellationToken ct = default)
    {
        var cache = Path.Combine(_tempDir, "cache-" + Guid.NewGuid().ToString("N")[..8]);
        if (_contentKind is ArchiveKind.GZip or ArchiveKind.BZip2 or ArchiveKind.Xz or ArchiveKind.Zstd)
        {
            return new ArchiveFileSystem(ArchiveFormats.InnerName(Path.GetFileName(SourcePath)), _archivePath, _modified, Label, cache, _budget);
        }

        IArchive? archive = null;
        try
        {
            // the archive is read lazily: header-encrypted entries fail only when the file list is built
            archive = ArchiveFactory.OpenArchive(new CachedFileStream(_archivePath), new ReaderOptions { Password = password, LeaveStreamOpen = false });
            if (password != null && !VerifyPassword(archive, ct))
            {
                archive.Dispose();
                return null;
            }

            return ArchiveFileSystem.Create(archive, Label, cache, _budget);
        }
        catch (Exception ex) when (password != null && (IsPasswordProblem(ex) || ex is SharpCompress.Common.InvalidFormatException or InvalidDataException))
        {
            archive?.Dispose();
            return null;
        }
    }

    /// <summary>Reads the smallest encrypted file completely and checks its CRC (a wrong key fails or gives garbage).</summary>
    private static bool VerifyPassword(IArchive archive, CancellationToken ct)
    {
        var entry = archive.Entries.Where(e => !e.IsDirectory && e.IsEncrypted).OrderBy(e => e.Size).FirstOrDefault()
            ?? archive.Entries.Where(e => !e.IsDirectory).OrderBy(e => e.Size).FirstOrDefault();
        if (entry == null)
        {
            return true;
        }

        try
        {
            using var s = entry.OpenEntryStream();
            var crc = new Crc32();
            var buf = new byte[1 << 16];
            int n;
            while ((n = s.Read(buf, 0, buf.Length)) > 0)
            {
                ct.ThrowIfCancellationRequested();
                crc.Append(buf.AsSpan(0, n));
            }

            // RAR5 stores a key-dependent checksum for encrypted files; RAR checks the password itself (exception above)
            if (archive.Type == SharpCompress.Common.ArchiveType.Rar && entry.IsEncrypted)
            {
                return true;
            }

            return entry.Crc == 0 || crc.Value == (uint)entry.Crc;
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch
        {
            return false;
        }
    }

    public void Dispose()
    {
        // temporary files are removed together with the session's temp folder
    }
}

/// <summary>CRC-32 (IEEE 802.3), as stored in ZIP/7z/RAR headers.</summary>
internal sealed class Crc32
{
    private static readonly uint[] Table = BuildTable();
    private uint _crc = 0xFFFFFFFF;

    public uint Value => ~_crc;

    public void Append(ReadOnlySpan<byte> data)
    {
        var c = _crc;
        foreach (var b in data)
        {
            c = Table[(c ^ b) & 0xFF] ^ (c >> 8);
        }

        _crc = c;
    }

    private static uint[] BuildTable()
    {
        var t = new uint[256];
        for (uint i = 0; i < 256; i++)
        {
            var c = i;
            for (var k = 0; k < 8; k++)
            {
                c = (c & 1) != 0 ? 0xEDB88320 ^ (c >> 1) : c >> 1;
            }

            t[i] = c;
        }

        return t;
    }
}
