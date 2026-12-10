using System.Buffers.Binary;
using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using VirtualDiskInspector.Core.Localization;

namespace VirtualDiskInspector.Core.Formats;

/// <summary>
/// Read-only access to a Proxmox VE backup archive (VMA, written by vzdump for QEMU/KVM guests).
/// The archive holds the VM configuration files and one or more disk images, interleaved as 64 KiB clusters inside
/// extents; all-zero 4 KiB blocks are not stored. Opening scans the extent headers once and builds a cluster table per
/// disk, so each disk can then be read randomly through <see cref="VmaArchive.Device.Open"/>.
/// The archive must be uncompressed (.vma.zst/.lzo/.gz are decompressed by the caller first).
/// Format: vma_spec.txt and vma-reader.c in Proxmox' pve-qemu repository.
/// </summary>
public sealed class VmaArchive : IDisposable
{
    public const int ClusterSize = 65536;
    private const int BlockSize = 4096;
    private const int HeaderFixedSize = 12288; // sizeof(VmaHeader) without blob buffer
    private const int ExtentHeaderSize = 512;
    private const int BlocksPerExtent = 59;
    private const int MaxHeaderSize = 64 << 20; // 256 configs and names of at most 64 KiB each fit easily
    private const long MaxDeviceSize = (1L << 32) * ClusterSize; // cluster numbers are 32 bit

    private readonly Stream _file;
    private readonly bool _ownsFile;
    private readonly List<Device> _devices = [];

    private VmaArchive(Stream file, bool ownsFile)
    {
        _file = file;
        _ownsFile = ownsFile;
    }

    /// <summary>Disk images in the archive (the RAM state "vmstate" of a snapshot backup is left out).</summary>
    public IReadOnlyList<Device> Devices => _devices;

    /// <summary>Configuration files (qemu-server.conf, firewall rules …) by name.</summary>
    public List<(string Name, byte[] Data)> Configs { get; } = [];

    public DateTimeOffset Created { get; private set; }

    /// <summary>Problems that do not prevent reading (truncated or damaged tail).</summary>
    public List<string> Warnings { get; } = [];

    public static bool IsVma(ReadOnlySpan<byte> head) => head.Length >= 4 && head[..4].SequenceEqual("VMA\0"u8);

    /// <summary>Parses the header and indexes all extents. The stream must be seekable.</summary>
    public static VmaArchive Open(Stream file, bool ownsFile)
    {
        var vma = new VmaArchive(file, ownsFile);
        try
        {
            vma.Load();
            return vma;
        }
        catch
        {
            if (ownsFile)
            {
                file.Dispose();
            }

            throw;
        }
    }

    private static InvalidDataException Bad(string detail) => new(Loc.T("err.vmaBad", detail));

    private void Load()
    {
        var fixedPart = new byte[HeaderFixedSize];
        _file.Position = 0;
        if (_file.ReadAtLeast(fixedPart, fixedPart.Length, throwOnEndOfStream: false) < fixedPart.Length || !IsVma(fixedPart))
        {
            throw Bad("header");
        }

        var headerSize = BinaryPrimitives.ReadUInt32BigEndian(fixedPart.AsSpan(56));
        if (headerSize <= HeaderFixedSize || headerSize > MaxHeaderSize || headerSize % 512 != 0 || headerSize > _file.Length)
        {
            throw Bad($"header size {headerSize}");
        }

        var head = new byte[headerSize];
        fixedPart.CopyTo(head, 0);
        _file.ReadExactly(head, HeaderFixedSize, (int)headerSize - HeaderFixedSize);

        // MD5 over the whole header with the checksum field zeroed
        var stored = head.AsSpan(32, 16).ToArray();
        head.AsSpan(32, 16).Clear();
        if (!MD5.HashData(head).AsSpan().SequenceEqual(stored))
        {
            throw Bad("header checksum");
        }

        var version = BinaryPrimitives.ReadUInt32BigEndian(head.AsSpan(4));
        if (version != 1)
        {
            throw new NotSupportedException(Loc.T("err.vmaVersion", version));
        }

        var uuid = head.AsSpan(8, 16).ToArray();
        var ctime = BinaryPrimitives.ReadInt64BigEndian(head.AsSpan(24));
        Created = ctime is > 0 and < 253402300799 ? DateTimeOffset.FromUnixTimeSeconds(ctime) : DateTimeOffset.UnixEpoch;

        var blobOffset = BinaryPrimitives.ReadUInt32BigEndian(head.AsSpan(48));
        var blobSize = BinaryPrimitives.ReadUInt32BigEndian(head.AsSpan(52));
        if (blobOffset < HeaderFixedSize || (ulong)blobOffset + blobSize > headerSize)
        {
            throw Bad("blob buffer");
        }

        var blobs = ReadBlobs(head, blobOffset, blobSize);

        string? Str(uint ptr)
        {
            // strings are stored NUL-terminated inside a blob
            if (ptr == 0 || !blobs.TryGetValue(ptr, out var b) || b.Length == 0 || head[b.Start + b.Length - 1] != 0)
            {
                return null;
            }

            return Encoding.UTF8.GetString(head, b.Start, b.Length - 1);
        }

        for (var i = 0; i < 256; i++)
        {
            var namePtr = BinaryPrimitives.ReadUInt32BigEndian(head.AsSpan(2044 + i * 4));
            var dataPtr = BinaryPrimitives.ReadUInt32BigEndian(head.AsSpan(3068 + i * 4));
            if (namePtr == 0 || dataPtr == 0)
            {
                continue;
            }

            var name = Str(namePtr);
            if (name == null || !blobs.TryGetValue(dataPtr, out var data))
            {
                throw Bad("config pointer");
            }

            Configs.Add((name, head.AsSpan(data.Start, data.Length).ToArray()));
        }

        // dev_id 0 is reserved; the slot index is the id used in the extents
        var byId = new Device?[256];
        var vmstate = new bool[256];
        for (var id = 1; id < 256; id++)
        {
            var info = head.AsSpan(4096 + id * 32, 32);
            var name = Str(BinaryPrimitives.ReadUInt32BigEndian(info));
            var size = BinaryPrimitives.ReadInt64BigEndian(info[8..]);
            if (name == null || size == 0)
            {
                continue;
            }

            if (name == "vmstate")
            {
                vmstate[id] = true; // RAM of a running VM: not a disk, its clusters are skipped
                continue;
            }

            if (size < 0 || size > MaxDeviceSize)
            {
                throw Bad($"device size {name}");
            }

            var dev = new Device(this, name, size);
            byId[id] = dev;
            _devices.Add(dev);
        }

        if (_devices.Count == 0)
        {
            throw Bad("no disks");
        }

        ScanExtents(headerSize, uuid, byId, vmstate);
    }

    private readonly record struct Blob(int Start, int Length);

    /// <summary>Blob buffer: 2-byte little-endian length + data; pointers are offsets relative to the buffer start.</summary>
    private static Dictionary<uint, Blob> ReadBlobs(byte[] head, uint offset, uint size)
    {
        var result = new Dictionary<uint, Blob>();
        long pos = offset + 1L; // offset 0 is "no blob"
        long end = offset + (long)size;
        while (pos + 2 <= end)
        {
            var len = head[pos] | (head[pos + 1] << 8);
            if (pos + 2 + len <= end)
            {
                result[(uint)(pos - offset)] = new Blob((int)pos + 2, len);
            }

            pos += 2 + len;
        }

        return result;
    }

    private void ScanExtents(long start, byte[] uuid, Device?[] byId, bool[] vmstate)
    {
        var header = new byte[ExtentHeaderSize];
        var length = _file.Length;
        var pos = start;
        while (pos < length)
        {
            _file.Position = pos;
            var n = _file.ReadAtLeast(header, header.Length, throwOnEndOfStream: false);
            if (n < header.Length)
            {
                Warnings.Add(Loc.T("warn.vmaTruncated", PathUtil.FormatSize(pos)));
                return;
            }

            if (!header.AsSpan(0, 4).SequenceEqual("VMAE"u8) || !header.AsSpan(8, 16).SequenceEqual(uuid) || !ExtentChecksumOk(header))
            {
                if (header.AsSpan().IndexOfAnyExcept((byte)0) < 0)
                {
                    return; // zero padding at the end (e.g. a block device or tape image)
                }

                Warnings.Add(Loc.T("warn.vmaDamaged", PathUtil.FormatSize(pos)));
                return;
            }

            var blockCount = BinaryPrimitives.ReadUInt16BigEndian(header.AsSpan(6));
            var extentSize = ExtentHeaderSize + (long)blockCount * BlockSize;
            if (pos + extentSize > length)
            {
                Warnings.Add(Loc.T("warn.vmaTruncated", PathUtil.FormatSize(pos)));
                return;
            }

            // first pass: the block counts must add up, otherwise nothing of this extent is trusted
            var blocks = 0;
            for (var i = 0; i < BlocksPerExtent; i++)
            {
                var info = BinaryPrimitives.ReadUInt64BigEndian(header.AsSpan(40 + i * 8));
                if ((byte)(info >> 32) != 0)
                {
                    blocks += BitOperations.PopCount((uint)(info >> 48));
                }
            }

            if (blocks != blockCount)
            {
                Warnings.Add(Loc.T("warn.vmaDamaged", PathUtil.FormatSize(pos)));
                return;
            }

            var data = pos + ExtentHeaderSize;
            for (var i = 0; i < BlocksPerExtent; i++)
            {
                var info = BinaryPrimitives.ReadUInt64BigEndian(header.AsSpan(40 + i * 8));
                var devId = (byte)(info >> 32);
                if (devId == 0)
                {
                    continue;
                }

                var mask = (ushort)(info >> 48);
                var cluster = (uint)info;
                var dev = byId[devId];
                if (dev == null && !vmstate[devId])
                {
                    throw Bad($"unknown device {devId} at {pos}");
                }

                dev?.AddCluster(cluster, data, mask, pos);
                data += (long)BitOperations.PopCount(mask) * BlockSize;
            }

            pos += extentSize;
        }
    }

    private static bool ExtentChecksumOk(byte[] header)
    {
        Span<byte> copy = stackalloc byte[ExtentHeaderSize];
        header.CopyTo(copy);
        copy.Slice(24, 16).Clear();
        Span<byte> md5 = stackalloc byte[16];
        MD5.HashData(copy, md5);
        return md5.SequenceEqual(header.AsSpan(24, 16));
    }

    public void Dispose()
    {
        if (_ownsFile)
        {
            _file.Dispose();
        }
    }

    /// <summary>One disk image inside the archive, e.g. "drive-scsi0".</summary>
    public sealed class Device
    {
        private const int ChunkBits = 12; // 4096 clusters (256 MiB of disk) per table chunk
        private readonly VmaArchive _owner;

        // cluster → ((file offset / 512) + 1) << 16 | mask of stored 4 KiB blocks; 0 = cluster not in the archive.
        // Allocated in chunks on demand, so a huge declared size costs nothing until clusters actually appear.
        private readonly Dictionary<uint, ulong[]> _table = [];

        internal Device(VmaArchive owner, string name, long size)
        {
            _owner = owner;
            Name = name;
            Size = size;
        }

        public string Name { get; }

        public long Size { get; }

        /// <summary>Clusters of the disk that are missing in the archive (aborted backup); they read as zeros.</summary>
        public long MissingClusters => (Size + ClusterSize - 1) / ClusterSize - _present;

        private long _present;

        internal void AddCluster(uint cluster, long dataOffset, ushort mask, long extentPos)
        {
            if ((long)cluster * ClusterSize >= Size)
            {
                throw Bad($"cluster {cluster} beyond the end of {Name} at {extentPos}");
            }

            var key = cluster >> ChunkBits;
            if (!_table.TryGetValue(key, out var chunk))
            {
                _table[key] = chunk = new ulong[1 << ChunkBits];
            }

            ref var slot = ref chunk[cluster & ((1 << ChunkBits) - 1)];
            if (slot != 0)
            {
                throw Bad($"cluster {cluster} of {Name} stored twice at {extentPos}");
            }

            slot = ((ulong)(dataOffset >> 9) + 1) << 16 | mask;
            _present++;
        }

        internal ulong Lookup(long cluster) =>
            _table.TryGetValue((uint)(cluster >> ChunkBits), out var chunk) ? chunk[cluster & ((1 << ChunkBits) - 1)] : 0;

        /// <summary>Read-only stream over the disk content. Not thread-safe (shares the archive file).</summary>
        public Stream Open() => new DeviceStream(_owner._file, this);
    }

    private sealed class DeviceStream(Stream file, Device dev) : Stream
    {
        private long _position;

        public override bool CanRead => true;

        public override bool CanSeek => true;

        public override bool CanWrite => false;

        public override long Length => dev.Size;

        public override long Position
        {
            get => _position;
            set => _position = value >= 0 ? value : throw new ArgumentOutOfRangeException(nameof(value));
        }

        public override int Read(byte[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));

        public override int Read(Span<byte> buffer)
        {
            var total = 0;
            while (total < buffer.Length && _position < dev.Size)
            {
                var cluster = _position / ClusterSize;
                var inCluster = (int)(_position % ClusterSize);
                var block = inCluster / BlockSize;
                var entry = dev.Lookup(cluster);
                var mask = (int)(entry & 0xFFFF);
                var present = (mask >> block & 1) != 0;

                // run of blocks with the same state inside this cluster
                var end = block + 1;
                while (end < 16 && ((mask >> end & 1) != 0) == present)
                {
                    end++;
                }

                var run = (int)Math.Min(Math.Min(end * BlockSize - inCluster, buffer.Length - total), dev.Size - _position);
                var dst = buffer.Slice(total, run);
                if (present)
                {
                    // stored blocks follow each other: skip the stored blocks before this one
                    var before = BitOperations.PopCount((uint)(mask & ((1 << block) - 1)));
                    var fileOffset = (long)((entry >> 16) - 1) * 512 + (long)before * BlockSize + inCluster % BlockSize;
                    file.Position = fileOffset;
                    if (file.ReadAtLeast(dst, run, throwOnEndOfStream: false) < run)
                    {
                        throw new EndOfStreamException();
                    }
                }
                else
                {
                    dst.Clear();
                }

                total += run;
                _position += run;
            }

            return total;
        }

        public override long Seek(long offset, SeekOrigin origin) => Position = origin switch
        {
            SeekOrigin.Begin => offset,
            SeekOrigin.Current => _position + offset,
            _ => dev.Size + offset,
        };

        public override void Flush()
        {
        }

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}
