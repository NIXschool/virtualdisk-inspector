using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;
using VirtualDiskInspector.Core.Crypto;

namespace VirtualDiskInspector.Core.Formats;

/// <summary>
/// Read-only view of the guest disk inside a QEMU QCOW2 image (versions 2 and 3).
/// Supports zlib/zstd compressed clusters, zero clusters, extended L2 entries (sub-clusters), backing-file chains and
/// LUKS encryption (the embedded LUKS header is unlocked by the caller, see <see cref="OpenLuksRegion"/>).
/// Not supported: legacy AES encryption, external data files. Internal snapshots are ignored (the active state is read).
/// Format: https://gitlab.com/qemu-project/qemu/-/blob/master/docs/interop/qcow2.txt
/// </summary>
public sealed class Qcow2Stream : Stream
{
    private const uint Magic = 0x514649FB; // "QFI\xfb"
    private const ulong OffsetMask = 0x00FF_FFFF_FFFF_FE00UL; // bits 9-55
    private const ulong CompressedFlag = 1UL << 62;
    private const int MaxChainDepth = 16;
    private const int L2CacheSize = 64;

    private readonly Stream _file;
    private readonly bool _ownsFile;
    private readonly int _clusterBits;
    private readonly int _clusterSize;
    private readonly bool _extendedL2;
    private readonly int _l2Entries;
    private readonly ulong[] _l1;
    private readonly bool _zstd;
    private readonly Stream? _backing;
    private readonly Dictionary<long, ulong[]> _l2Cache = [];
    private readonly LinkedList<long> _l2Lru = new();
    private long _cachedCompressedKey = -1;
    private byte[]? _cachedCompressed;
    private long _position;
    private ISectorCipher? _cipher;

    private Qcow2Stream(Stream file, bool ownsFile, int clusterBits, long size, ulong[] l1, bool extendedL2, bool zstd, Stream? backing, int version, string? backingName)
    {
        _file = file;
        _ownsFile = ownsFile;
        _clusterBits = clusterBits;
        _clusterSize = 1 << clusterBits;
        _extendedL2 = extendedL2;
        _l2Entries = _clusterSize / (extendedL2 ? 16 : 8);
        _l1 = l1;
        _zstd = zstd;
        _backing = backing;
        Length = size;
        Version = version;
        BackingFileName = backingName;
    }

    public int Version { get; }

    /// <summary>LUKS-encrypted image: data clusters can only be read after <see cref="SetDecryption"/>.</summary>
    public bool IsEncrypted { get; private init; }

    public long LuksOffset { get; private init; }

    public long LuksLength { get; private init; }

    public int ClusterSize => _clusterSize;

    public string? BackingFileName { get; }

    /// <summary>Format description for the UI, e.g. "QCOW2 v3 · 64 KiB clusters · backing file".</summary>
    public string Description => $"QCOW2 v{Version}" + (IsEncrypted ? " (LUKS)" : "") + (BackingFileName != null ? " + backing file" : "");

    /// <summary>The embedded LUKS header area (key slots included), for unlocking with the LUKS implementation.</summary>
    public Stream OpenLuksRegion() => new DiscUtils.Streams.SubStream(_file, LuksOffset, LuksLength);

    /// <summary>Enables decryption of data clusters with the unlocked LUKS master key.</summary>
    internal void SetDecryption(ISectorCipher cipher) => _cipher = cipher;

    public override long Length { get; }

    public static bool IsQcow2(ReadOnlySpan<byte> head) => head.Length >= 4 && BinaryPrimitives.ReadUInt32BigEndian(head) == Magic;

    /// <summary>
    /// Opens a QCOW2 image. <paramref name="path"/> is used to resolve relative backing-file names;
    /// <paramref name="openFile"/> opens such files (default: read-only FileStream).
    /// </summary>
    public static Qcow2Stream Open(Stream file, bool ownsFile, string? path, Func<string, Stream>? openFile = null) =>
        Open(file, ownsFile, path, openFile ?? (p => new FileStream(p, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, 1 << 16)), 0);

    private static Qcow2Stream Open(Stream file, bool ownsFile, string? path, Func<string, Stream> openFile, int depth)
    {
        var h = new byte[112];
        file.Position = 0;
        var n = file.ReadAtLeast(h, h.Length, throwOnEndOfStream: false);
        if (n < 72 || !IsQcow2(h))
        {
            throw new InvalidDataException("Not a QCOW2 image");
        }

        var version = (int)BinaryPrimitives.ReadUInt32BigEndian(h.AsSpan(4));
        if (version is not (2 or 3))
        {
            throw new NotSupportedException($"QCOW version {version} (only QCOW2 v2/v3 are supported)");
        }

        var backingOffset = (long)BinaryPrimitives.ReadUInt64BigEndian(h.AsSpan(8));
        var backingSize = (int)BinaryPrimitives.ReadUInt32BigEndian(h.AsSpan(16));
        var clusterBits = (int)BinaryPrimitives.ReadUInt32BigEndian(h.AsSpan(20));
        var size = (long)BinaryPrimitives.ReadUInt64BigEndian(h.AsSpan(24));
        var cryptMethod = BinaryPrimitives.ReadUInt32BigEndian(h.AsSpan(32));
        var l1Size = (int)BinaryPrimitives.ReadUInt32BigEndian(h.AsSpan(36));
        var l1Offset = (long)BinaryPrimitives.ReadUInt64BigEndian(h.AsSpan(40));
        // header values decide allocations: an L1 table never needs more entries than the virtual size requires
        var maxL1 = clusterBits is >= 9 and <= 21 ? (size >> (clusterBits + clusterBits - 3)) + 2 : 0;
        if (size < 0 || l1Size < 0 || l1Size > Math.Min(maxL1 + 1, 32L << 20) || backingSize is < 0 or > 1023)
        {
            throw new InvalidDataException($"Implausible QCOW2 header (L1 entries {l1Size}, backing name {backingSize} bytes)");
        }

        if (clusterBits is < 9 or > 21)
        {
            throw new InvalidDataException($"Invalid QCOW2 cluster size 2^{clusterBits}");
        }

        if (cryptMethod == 1)
        {
            throw new NotSupportedException("legacy AES-encrypted QCOW (insecure, deprecated by QEMU)");
        }

        var extendedL2 = false;
        var zstd = false;
        uint headerLength = 72;
        if (version >= 3 && n >= 104)
        {
            var incompatible = BinaryPrimitives.ReadUInt64BigEndian(h.AsSpan(72));
            headerLength = BinaryPrimitives.ReadUInt32BigEndian(h.AsSpan(100));
            if ((incompatible & (1 << 2)) != 0)
            {
                throw new NotSupportedException("QCOW2 with external data file");
            }

            if ((incompatible & (1 << 3)) != 0 && headerLength > 104 && n > 104)
            {
                zstd = h[104] == 1;
            }

            extendedL2 = (incompatible & (1 << 4)) != 0;
            var known = 0b11111UL; // dirty, corrupt, external data, compression type, extended L2
            if ((incompatible & ~known) != 0)
            {
                throw new NotSupportedException($"QCOW2 incompatible features 0x{incompatible:X}");
            }
        }

        // Header extensions: we need the location of the LUKS header for encrypted images.
        long luksOffset = 0, luksLength = 0;
        if (cryptMethod == 2)
        {
            var pos = (long)headerLength;
            var ext = new byte[16];
            for (var i = 0; i < 64; i++)
            {
                file.Position = pos;
                if (file.ReadAtLeast(ext, 8, throwOnEndOfStream: false) < 8)
                {
                    break;
                }

                var type = BinaryPrimitives.ReadUInt32BigEndian(ext);
                var len = BinaryPrimitives.ReadUInt32BigEndian(ext.AsSpan(4));
                if (type == 0)
                {
                    break;
                }

                if (type == 0x0537BE77 && len >= 16)
                {
                    file.Position = pos + 8;
                    file.ReadExactly(ext);
                    luksOffset = (long)BinaryPrimitives.ReadUInt64BigEndian(ext);
                    luksLength = (long)BinaryPrimitives.ReadUInt64BigEndian(ext.AsSpan(8));
                }

                pos += 8 + ((len + 7) & ~7u);
            }

            if (luksLength == 0)
            {
                throw new InvalidDataException("Encrypted QCOW2 without LUKS header");
            }
        }

        var l1 = new ulong[l1Size];
        if (l1Size > 0)
        {
            var raw = new byte[l1Size * 8];
            file.Position = l1Offset;
            file.ReadExactly(raw);
            for (var i = 0; i < l1Size; i++)
            {
                l1[i] = BinaryPrimitives.ReadUInt64BigEndian(raw.AsSpan(i * 8));
            }
        }

        Stream? backing = null;
        string? backingName = null;
        if (backingOffset != 0 && backingSize > 0)
        {
            if (depth >= MaxChainDepth)
            {
                throw new InvalidDataException("QCOW2 backing-file chain too deep");
            }

            var nameBytes = new byte[backingSize];
            file.Position = backingOffset;
            file.ReadExactly(nameBytes);
            backingName = Encoding.UTF8.GetString(nameBytes);
            var resolved = ResolveBacking(backingName, path);
            var bf = openFile(resolved);
            try
            {
                var head = new byte[4];
                bf.Position = 0;
                bf.ReadAtLeast(head, 4, throwOnEndOfStream: false);
                backing = IsQcow2(head) ? Open(bf, true, resolved, openFile, depth + 1) : bf; // raw backing files are used as-is
            }
            catch
            {
                bf.Dispose();
                throw;
            }
        }

        return new Qcow2Stream(file, ownsFile, clusterBits, size, l1, extendedL2, zstd, backing, version, backingName)
        {
            IsEncrypted = cryptMethod == 2,
            LuksOffset = luksOffset,
            LuksLength = luksLength,
        };
    }

    /// <summary>
    /// The backing name comes from the image (untrusted): network shares, device paths and pseudo file systems are
    /// refused before anything is touched. The image's own folder is tried first (chains copied from another machine).
    /// </summary>
    private static string ResolveBacking(string name, string? imagePath)
    {
        if (name.StartsWith("json:", StringComparison.Ordinal))
        {
            throw new NotSupportedException($"QCOW2 backing file '{name}'");
        }

        if (Security.PathSafety.IsRemoteOrDevice(name))
        {
            throw new Security.UnsafeReferenceException(name, Localization.Loc.T("sec.remote"));
        }

        var dir = imagePath != null ? Path.GetDirectoryName(Path.GetFullPath(imagePath)) : null;
        if (dir != null)
        {
            // relative to the image, or the same file name next to it (absolute path from another machine)
            var fileName = Path.GetFileName(name.Replace('\\', '/'));
            foreach (var candidate in new[] { name, fileName })
            {
                if (Path.IsPathRooted(candidate) || candidate.Length == 0)
                {
                    continue;
                }

                if (Security.PathSafety.TryResolve(dir, candidate, allowAbsolute: false, out _) is { } p && File.Exists(p))
                {
                    return p;
                }
            }
        }

        if (Path.IsPathRooted(name))
        {
            // absolute local path (e.g. /var/lib/libvirt/images/base.qcow2) – but never devices or /proc, /sys
            var full = Security.PathSafety.Resolve(dir ?? ".", name, allowAbsolute: true);
            if (File.Exists(full))
            {
                // only real disk images: otherwise a crafted image could show e.g. ~/.ssh/id_rsa as "disk content"
                if (!LooksLikeDiskImage(full))
                {
                    throw new Security.UnsafeReferenceException(name, Localization.Loc.T("sec.notImage"));
                }

                return full;
            }
        }

        throw new FileNotFoundException($"QCOW2 backing file not found: {name}", name);
    }

    private static bool LooksLikeDiskImage(string path)
    {
        try
        {
            using var f = File.OpenRead(path);
            var head = new byte[4];
            if (f.ReadAtLeast(head, 4, throwOnEndOfStream: false) == 4 && IsQcow2(head))
            {
                return true;
            }
        }
        catch
        {
            return false;
        }

        return Path.GetExtension(path).ToLowerInvariant() is ".img" or ".raw" or ".qcow2" or ".qcow";
    }

    public override bool CanRead => true;

    public override bool CanSeek => true;

    public override bool CanWrite => false;

    public override long Position
    {
        get => _position;
        set => _position = value;
    }

    public override int Read(byte[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));

    public override int Read(Span<byte> buffer)
    {
        if (_position >= Length || buffer.Length == 0)
        {
            return 0;
        }

        var total = (int)Math.Min(buffer.Length, Length - _position);
        var done = 0;
        while (done < total)
        {
            var pos = _position + done;
            var inCluster = (int)(pos & (_clusterSize - 1));
            var chunk = Math.Min(total - done, _clusterSize - inCluster);
            ReadCluster(pos - inCluster, inCluster, buffer.Slice(done, chunk));
            done += chunk;
        }

        _position += total;
        return total;
    }

    /// <summary>Reads <paramref name="dest"/>.Length bytes at <paramref name="offset"/> within the guest cluster starting at <paramref name="clusterStart"/>.</summary>
    private void ReadCluster(long clusterStart, int offset, Span<byte> dest)
    {
        var clusterIndex = clusterStart >> _clusterBits;
        var l1Index = clusterIndex / _l2Entries;
        var l2Index = (int)(clusterIndex % _l2Entries);
        if (l1Index >= _l1.Length || (_l1[l1Index] & OffsetMask) == 0)
        {
            ReadFallback(clusterStart + offset, dest);
            return;
        }

        var l2 = GetL2((long)(_l1[l1Index] & OffsetMask));
        var entry = l2[l2Index * (_extendedL2 ? 2 : 1)];

        if ((entry & CompressedFlag) != 0)
        {
            var data = GetCompressed(entry);
            data.AsSpan(offset, dest.Length).CopyTo(dest);
            return;
        }

        if (!_extendedL2)
        {
            var host = (long)(entry & OffsetMask);
            if ((entry & 1) != 0)
            {
                dest.Clear(); // zero cluster
            }
            else if (host == 0)
            {
                ReadFallback(clusterStart + offset, dest);
            }
            else
            {
                ReadHost(host + offset, dest);
            }

            return;
        }

        // Extended L2: 32 sub-clusters with "allocated" (bits 0-31) and "reads as zero" (bits 32-63) flags.
        var bitmap = l2[l2Index * 2 + 1];
        var hostCluster = (long)(entry & OffsetMask);
        var subSize = _clusterSize / 32;
        var done = 0;
        while (done < dest.Length)
        {
            var at = offset + done;
            var sub = at / subSize;
            var len = Math.Min(dest.Length - done, (sub + 1) * subSize - at);
            var part = dest.Slice(done, len);
            if ((bitmap & (1UL << sub)) != 0 && hostCluster != 0)
            {
                ReadHost(hostCluster + at, part);
            }
            else if ((bitmap & (1UL << (32 + sub))) != 0)
            {
                part.Clear();
            }
            else
            {
                ReadFallback(clusterStart + at, part);
            }

            done += len;
        }
    }

    /// <summary>Unallocated data: read from the backing file, or zeros.</summary>
    private void ReadFallback(long guestOffset, Span<byte> dest)
    {
        dest.Clear();
        if (_backing == null || guestOffset >= _backing.Length)
        {
            return;
        }

        _backing.Position = guestOffset;
        var avail = (int)Math.Min(dest.Length, _backing.Length - guestOffset);
        _backing.ReadAtLeast(dest[..avail], avail, throwOnEndOfStream: false);
    }

    private void ReadHost(long hostOffset, Span<byte> dest)
    {
        dest.Clear();
        if (!IsEncrypted)
        {
            _file.Position = hostOffset;
            _file.ReadAtLeast(dest, dest.Length, throwOnEndOfStream: false); // a truncated file reads as zeros
            return;
        }

        if (_cipher == null)
        {
            return; // locked: reads as zeros until unlocked
        }

        // LUKS in QCOW2 encrypts 512-byte sectors; the IV is the host (physical) sector number.
        var first = hostOffset & ~511L;
        var end = (hostOffset + dest.Length + 511) & ~511L;
        var buf = new byte[end - first];
        _file.Position = first;
        _file.ReadAtLeast(buf, buf.Length, throwOnEndOfStream: false);
        for (var s = 0; s < buf.Length; s += 512)
        {
            _cipher.DecryptSector(buf.AsSpan(s, 512), (ulong)((first + s) / 512));
        }

        buf.AsSpan((int)(hostOffset - first), dest.Length).CopyTo(dest);
    }

    private ulong[] GetL2(long offset)
    {
        if (_l2Cache.TryGetValue(offset, out var table))
        {
            _l2Lru.Remove(offset);
            _l2Lru.AddFirst(offset);
            return table;
        }

        var raw = new byte[_clusterSize];
        _file.Position = offset;
        _file.ReadExactly(raw);
        table = new ulong[_clusterSize / 8];
        for (var i = 0; i < table.Length; i++)
        {
            table[i] = BinaryPrimitives.ReadUInt64BigEndian(raw.AsSpan(i * 8));
        }

        _l2Cache[offset] = table;
        _l2Lru.AddFirst(offset);
        if (_l2Lru.Count > L2CacheSize)
        {
            _l2Cache.Remove(_l2Lru.Last!.Value);
            _l2Lru.RemoveLast();
        }

        return table;
    }

    /// <summary>Decompresses a compressed cluster (zlib raw deflate or zstd); the last one is cached.</summary>
    private byte[] GetCompressed(ulong entry)
    {
        var x = 62 - (_clusterBits - 8);
        var hostOffset = (long)(entry & ((1UL << x) - 1));
        if (hostOffset == _cachedCompressedKey && _cachedCompressed != null)
        {
            return _cachedCompressed;
        }

        var sectors = (long)((entry >> x) & ((1UL << (62 - x)) - 1));
        var compressedSize = (int)((sectors + 1) * 512 - (hostOffset & 511));
        var input = new byte[compressedSize];
        _file.Position = hostOffset;
        var read = _file.ReadAtLeast(input, compressedSize, throwOnEndOfStream: false);
        var output = new byte[_clusterSize];
        if (_zstd)
        {
            using var ms = new MemoryStream(input, 0, read);
            using var zs = new ZstdSharp.DecompressionStream(ms);
            zs.ReadAtLeast(output, output.Length, throwOnEndOfStream: false);
        }
        else
        {
            using var ms = new MemoryStream(input, 0, read);
            using var deflate = new DeflateStream(ms, CompressionMode.Decompress);
            deflate.ReadAtLeast(output, output.Length, throwOnEndOfStream: false);
        }

        _cachedCompressedKey = hostOffset;
        _cachedCompressed = output;
        return output;
    }

    public override long Seek(long offset, SeekOrigin origin) => _position = origin switch
    {
        SeekOrigin.Begin => offset,
        SeekOrigin.Current => _position + offset,
        _ => Length + offset,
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
            _cipher?.Dispose();
            _backing?.Dispose();
            if (_ownsFile)
            {
                _file.Dispose();
            }
        }

        base.Dispose(disposing);
    }
}
