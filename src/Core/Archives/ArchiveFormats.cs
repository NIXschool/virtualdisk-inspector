using System.IO.Compression;
using SharpCompress.Compressors.BZip2;
using SharpCompress.Compressors.Xz;

namespace VirtualDiskInspector.Core.Archives;

public enum ArchiveKind
{
    Zip,
    SevenZip,
    Rar,
    Tar,

    /// <summary>Single compressed stream (.gz, .bz2, .xz, .zst) – may contain a TAR.</summary>
    GZip,
    BZip2,
    Xz,
    Zstd,
}

/// <summary>
/// Read-only file stream that caches the length: archive readers query it for every entry, and each query is a system
/// call – very slow on network or WSL drives (100,000 entries took minutes).
/// </summary>
internal sealed class CachedFileStream(string path) : Stream
{
    private readonly FileStream _inner = new(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 16);
    private readonly long _length = new FileInfo(path).Length;
    private long _position;

    public override bool CanRead => true;

    public override bool CanSeek => true;

    public override bool CanWrite => false;

    public override long Length => _length;

    public override long Position
    {
        get => _position;
        set => _position = value;
    }

    public override int Read(byte[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));

    public override int Read(Span<byte> buffer)
    {
        if (_inner.Position != _position)
        {
            _inner.Position = _position;
        }

        var n = _inner.Read(buffer);
        _position += n;
        return n;
    }

    public override long Seek(long offset, SeekOrigin origin) => _position = origin switch
    {
        SeekOrigin.Begin => offset,
        SeekOrigin.Current => _position + offset,
        _ => _length + offset,
    };

    public override void Flush()
    {
    }

    public override void SetLength(long value) => throw new NotSupportedException();

    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _inner.Dispose();
        }

        base.Dispose(disposing);
    }
}

/// <summary>Recognises archives by signature and removes an outer compression layer.</summary>
public static class ArchiveFormats
{
    public static readonly string[] Extensions =
        [".zip", ".7z", ".rar", ".tar", ".tgz", ".gz", ".tbz", ".tbz2", ".bz2", ".txz", ".xz", ".tzst", ".zst"];

    public static bool HasArchiveExtension(string path) =>
        Extensions.Contains(Path.GetExtension(path).ToLowerInvariant());

    /// <summary>Kind by file signature, or null for anything else.</summary>
    public static ArchiveKind? Detect(Stream s)
    {
        var head = new byte[512];
        s.Position = 0;
        var n = s.ReadAtLeast(head, head.Length, throwOnEndOfStream: false);
        s.Position = 0;
        bool At(int offset, params byte[] sig) => n >= offset + sig.Length && head.AsSpan(offset, sig.Length).SequenceEqual(sig);
        if (At(0, 0x50, 0x4B, 0x03, 0x04) || At(0, 0x50, 0x4B, 0x05, 0x06)) return ArchiveKind.Zip;
        if (At(0, 0x37, 0x7A, 0xBC, 0xAF, 0x27, 0x1C)) return ArchiveKind.SevenZip;
        if (At(0, 0x52, 0x61, 0x72, 0x21, 0x1A, 0x07)) return ArchiveKind.Rar;
        if (At(0, 0x1F, 0x8B)) return ArchiveKind.GZip;
        if (At(0, 0x42, 0x5A, 0x68)) return ArchiveKind.BZip2;
        if (At(0, 0xFD, 0x37, 0x7A, 0x58, 0x5A, 0x00)) return ArchiveKind.Xz;
        if (At(0, 0x28, 0xB5, 0x2F, 0xFD)) return ArchiveKind.Zstd;
        if (At(257, 0x75, 0x73, 0x74, 0x61, 0x72)) return ArchiveKind.Tar; // "ustar"
        return null;
    }

    public static bool IsCompressedStream(ArchiveKind k) => k is ArchiveKind.GZip or ArchiveKind.BZip2 or ArchiveKind.Xz or ArchiveKind.Zstd;

    public static string Label(ArchiveKind k) => k switch
    {
        ArchiveKind.Zip => "ZIP",
        ArchiveKind.SevenZip => "7z",
        ArchiveKind.Rar => "RAR",
        ArchiveKind.Tar => "TAR",
        ArchiveKind.GZip => "GZ",
        ArchiveKind.BZip2 => "BZ2",
        ArchiveKind.Xz => "XZ",
        _ => "ZST",
    };

    /// <summary>Decompresses a .gz/.bz2/.xz/.zst stream into <paramref name="target"/>, within the temp budget (bombs).</summary>
    public static void Decompress(ArchiveKind kind, Stream input, Stream target, Security.TempBudget budget, CancellationToken ct = default)
    {
        using Stream d = kind switch
        {
            ArchiveKind.GZip => new GZipStream(input, CompressionMode.Decompress, leaveOpen: true),
            ArchiveKind.BZip2 => BZip2Stream.Create(input, SharpCompress.Compressors.CompressionMode.Decompress, decompressConcatenated: true, leaveOpen: true),
            ArchiveKind.Xz => new XZStream(input),
            ArchiveKind.Zstd => new ZstdSharp.DecompressionStream(input, leaveOpen: true),
            _ => throw new ArgumentOutOfRangeException(nameof(kind)),
        };
        budget.Copy(d, target, long.MaxValue, ct);
    }

    /// <summary>Name of the content of a single compressed file: "notes.txt.gz" → "notes.txt", "x.tgz" → "x.tar".</summary>
    public static string InnerName(string fileName)
    {
        var ext = Path.GetExtension(fileName).ToLowerInvariant();
        var stem = Path.GetFileNameWithoutExtension(fileName);
        return ext switch
        {
            ".tgz" or ".tbz" or ".tbz2" or ".txz" or ".tzst" => stem + ".tar",
            ".gz" or ".bz2" or ".xz" or ".zst" => stem,
            _ => fileName + ".out",
        };
    }
}
