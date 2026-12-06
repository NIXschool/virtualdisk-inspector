using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Konscious.Security.Cryptography;

namespace VirtualDiskInspector.Core.Crypto;

/// <summary>Result of a successful unlock: everything needed to decrypt the payload.</summary>
internal sealed class LuksPayload : IDisposable
{
    public required byte[] MasterKey { get; init; }

    public required string Cipher { get; init; }

    /// <summary>Payload start in bytes, relative to the start of the LUKS volume.</summary>
    public required long Offset { get; init; }

    /// <summary>Payload length in bytes, or -1 for "to the end of the device".</summary>
    public long Length { get; init; } = -1;

    public int SectorSize { get; init; } = 512;

    public ulong IvTweak { get; init; }

    public void Dispose() => CryptographicOperations.ZeroMemory(MasterKey);
}

/// <summary>
/// LUKS1 and LUKS2 header parsing and key slot unlocking (read-only, no external tools).
/// Formats: https://gitlab.com/cryptsetup/cryptsetup/-/wikis/Specification
/// </summary>
internal sealed class LuksHeader
{
    private LuksHeader()
    {
    }

    public int Version { get; private set; }

    public string Cipher { get; private set; } = "";

    public string Kdf { get; private set; } = "";

    public int ActiveKeySlots => _slots.Count;

    /// <summary>Human-readable description, e.g. "LUKS2 · aes-xts-plain64 · argon2id".</summary>
    public string Description => $"LUKS{Version} · {Cipher} · {Kdf}";

    private readonly List<KeySlot> _slots = [];
    private Func<byte[], bool>? _verify;
    private Func<byte[], LuksPayload>? _payload;

    private sealed class KeySlot
    {
        public required string KdfType { get; init; }

        public string Hash { get; init; } = "sha1";

        public int Iterations { get; init; }

        public int Time { get; init; }

        public int MemoryKiB { get; init; }

        public int Cpus { get; init; } = 1;

        public required byte[] Salt { get; init; }

        public required long AreaOffset { get; init; }

        public required int AreaKeySize { get; init; }

        public required string AreaCipher { get; init; }

        public required int KeyBytes { get; init; }

        public required int Stripes { get; init; }

        public required string AfHash { get; init; }
    }

    public static bool IsLuks(ReadOnlySpan<byte> head) =>
        head.Length >= 8 && head[0] == 0x4C && head[1] == 0x55 && head[2] == 0x4B && head[3] == 0x53 && head[4] == 0xBA && head[5] == 0xBE;

    public static LuksHeader Read(Stream s)
    {
        var hdr = new byte[4096];
        s.Position = 0;
        s.ReadExactly(hdr);
        if (!IsLuks(hdr))
        {
            throw new InvalidDataException("No LUKS header");
        }

        var version = BinaryPrimitives.ReadUInt16BigEndian(hdr.AsSpan(6));
        return version switch
        {
            1 => ReadV1(hdr),
            2 => ReadV2(s, hdr),
            _ => throw new NotSupportedException($"LUKS version {version}"),
        };
    }

    private static string CStr(ReadOnlySpan<byte> b)
    {
        var n = b.IndexOf((byte)0);
        return Encoding.ASCII.GetString(n < 0 ? b : b[..n]);
    }

    // ── LUKS1 ────────────────────────────────────────────────────────────────

    private static LuksHeader ReadV1(byte[] h)
    {
        var cipherName = CStr(h.AsSpan(8, 32));
        var cipherMode = CStr(h.AsSpan(40, 32));
        var hash = CStr(h.AsSpan(72, 32));
        var payloadOffset = BinaryPrimitives.ReadUInt32BigEndian(h.AsSpan(104));
        var keyBytes = (int)BinaryPrimitives.ReadUInt32BigEndian(h.AsSpan(108));
        var mkDigest = h.AsSpan(112, 20).ToArray();
        var mkSalt = h.AsSpan(132, 32).ToArray();
        var mkIter = (int)BinaryPrimitives.ReadUInt32BigEndian(h.AsSpan(164));
        var cipher = $"{cipherName}-{cipherMode}";

        var header = new LuksHeader { Version = 1, Cipher = cipher, Kdf = $"pbkdf2-{hash}" };
        for (var i = 0; i < 8; i++)
        {
            var o = 208 + i * 48;
            if (BinaryPrimitives.ReadUInt32BigEndian(h.AsSpan(o)) != 0x00AC71F3)
            {
                continue; // inactive
            }

            header._slots.Add(new KeySlot
            {
                KdfType = "pbkdf2",
                Hash = hash,
                Iterations = (int)BinaryPrimitives.ReadUInt32BigEndian(h.AsSpan(o + 4)),
                Salt = h.AsSpan(o + 8, 32).ToArray(),
                AreaOffset = BinaryPrimitives.ReadUInt32BigEndian(h.AsSpan(o + 40)) * 512L,
                AreaKeySize = keyBytes,
                AreaCipher = cipher,
                KeyBytes = keyBytes,
                Stripes = (int)BinaryPrimitives.ReadUInt32BigEndian(h.AsSpan(o + 44)),
                AfHash = hash,
            });
        }

        header._verify = mk => CryptographicOperations.FixedTimeEquals(
            Rfc2898DeriveBytes.Pbkdf2(mk, mkSalt, mkIter, SectorCipher.HashName(hash), 20), mkDigest);
        header._payload = mk => new LuksPayload { MasterKey = mk, Cipher = cipher, Offset = payloadOffset * 512L };
        return header;
    }

    // ── LUKS2 ────────────────────────────────────────────────────────────────

    private static LuksHeader ReadV2(Stream s, byte[] bin)
    {
        var hdrSize = (long)BinaryPrimitives.ReadUInt64BigEndian(bin.AsSpan(8));
        if (hdrSize is < 16384 or > 4 * 1024 * 1024)
        {
            throw new InvalidDataException("Invalid LUKS2 header size");
        }

        var json = new byte[hdrSize - 4096];
        s.Position = 4096;
        s.ReadExactly(json);
        var end = Array.IndexOf(json, (byte)0);
        using var doc = JsonDocument.Parse(json.AsMemory(0, end < 0 ? json.Length : end));
        var root = doc.RootElement;

        static long L(JsonElement e) => e.ValueKind == JsonValueKind.String ? long.Parse(e.GetString()!) : e.GetInt64();
        static byte[] B64(JsonElement e) => Convert.FromBase64String(e.GetString()!);

        // First crypt segment (the data area).
        var seg = root.GetProperty("segments").EnumerateObject()
            .Select(p => p.Value).FirstOrDefault(v => v.GetProperty("type").GetString() == "crypt");
        if (seg.ValueKind != JsonValueKind.Object)
        {
            throw new NotSupportedException("LUKS2 without crypt segment");
        }

        var cipher = seg.GetProperty("encryption").GetString()!;
        var segOffset = L(seg.GetProperty("offset"));
        var segSizeEl = seg.GetProperty("size");
        var segSize = segSizeEl.ValueKind == JsonValueKind.String && segSizeEl.GetString() == "dynamic" ? -1 : L(segSizeEl);
        var sectorSize = seg.TryGetProperty("sector_size", out var ss) ? ss.GetInt32() : 512;
        var ivTweak = seg.TryGetProperty("iv_tweak", out var tw) ? (ulong)L(tw) : 0;

        var header = new LuksHeader { Version = 2, Cipher = cipher };
        var kdfs = new HashSet<string>();
        foreach (var p in root.GetProperty("keyslots").EnumerateObject())
        {
            var ks = p.Value;
            if (ks.GetProperty("type").GetString() != "luks2")
            {
                continue;
            }

            var kdf = ks.GetProperty("kdf");
            var area = ks.GetProperty("area");
            var af = ks.GetProperty("af");
            var kdfType = kdf.GetProperty("type").GetString()!;
            kdfs.Add(kdfType);
            header._slots.Add(new KeySlot
            {
                KdfType = kdfType,
                Hash = kdf.TryGetProperty("hash", out var kh) ? kh.GetString()! : "sha256",
                Iterations = kdf.TryGetProperty("iterations", out var it) ? it.GetInt32() : 0,
                Time = kdf.TryGetProperty("time", out var t) ? t.GetInt32() : 0,
                MemoryKiB = kdf.TryGetProperty("memory", out var m) ? m.GetInt32() : 0,
                Cpus = kdf.TryGetProperty("cpus", out var c) ? c.GetInt32() : 1,
                Salt = B64(kdf.GetProperty("salt")),
                AreaOffset = L(area.GetProperty("offset")),
                AreaKeySize = area.GetProperty("key_size").GetInt32(),
                AreaCipher = area.GetProperty("encryption").GetString()!,
                KeyBytes = ks.GetProperty("key_size").GetInt32(),
                Stripes = af.GetProperty("stripes").GetInt32(),
                AfHash = af.GetProperty("hash").GetString()!,
            });
        }

        header.Kdf = string.Join("/", kdfs);
        var digests = root.GetProperty("digests").EnumerateObject().Select(d => d.Value).Where(d => d.GetProperty("type").GetString() == "pbkdf2")
            .Select(d => (Hash: d.GetProperty("hash").GetString()!, Iter: d.GetProperty("iterations").GetInt32(), Salt: B64(d.GetProperty("salt")), Digest: B64(d.GetProperty("digest"))))
            .ToList();
        header._verify = mk => digests.Any(d => CryptographicOperations.FixedTimeEquals(
            Rfc2898DeriveBytes.Pbkdf2(mk, d.Salt, d.Iter, SectorCipher.HashName(d.Hash), d.Digest.Length), d.Digest));
        header._payload = mk => new LuksPayload { MasterKey = mk, Cipher = cipher, Offset = segOffset, Length = segSize, SectorSize = sectorSize, IvTweak = ivTweak };
        return header;
    }

    // ── Unlocking ────────────────────────────────────────────────────────────

    /// <summary>Reads the encrypted key material of all active key slots (cheap, done under the session lock).</summary>
    public List<byte[]> ReadKeyMaterial(Stream s)
    {
        var result = new List<byte[]>();
        foreach (var slot in _slots)
        {
            ValidateSlot(slot);
            var len = slot.KeyBytes * slot.Stripes;
            var padded = (len + 511) / 512 * 512;
            var buf = new byte[padded];
            s.Position = slot.AreaOffset;
            s.ReadExactly(buf);
            result.Add(buf);
        }

        return result;
    }

    /// <summary>
    /// Tries the passphrase against every active key slot (expensive: PBKDF2/Argon2, run outside the lock).
    /// Returns the payload description on success, null if the key is wrong.
    /// </summary>
    public LuksPayload? TryUnlock(byte[] passphrase, List<byte[]> keyMaterial, CancellationToken ct)
    {
        if (_slots.Count == 0)
        {
            throw new InvalidDataException("No active LUKS key slot");
        }

        for (var i = 0; i < _slots.Count; i++)
        {
            ct.ThrowIfCancellationRequested();
            var slot = _slots[i];
            var derived = DeriveKey(slot, passphrase);
            byte[]? split = null;
            try
            {
                split = (byte[])keyMaterial[i].Clone();
                using (var cipher = SectorCipher.Create(slot.AreaCipher, derived))
                {
                    for (var off = 0; off < split.Length; off += 512)
                    {
                        cipher.DecryptSector(split.AsSpan(off, 512), (ulong)(off / 512));
                    }
                }

                var mk = AfMerge(split.AsSpan(0, slot.KeyBytes * slot.Stripes), slot.KeyBytes, slot.Stripes, slot.AfHash);
                if (_verify!(mk))
                {
                    return _payload!(mk);
                }

                CryptographicOperations.ZeroMemory(mk);
            }
            finally
            {
                CryptographicOperations.ZeroMemory(derived);
                if (split != null)
                {
                    CryptographicOperations.ZeroMemory(split);
                }
            }
        }

        return null;
    }

    /// <summary>
    /// Key slot parameters come from the (untrusted) header and decide memory and CPU time: anything far beyond what
    /// cryptsetup creates is refused instead of allocating gigabytes or running for hours.
    /// </summary>
    private static void ValidateSlot(KeySlot slot)
    {
        bool ok = slot.KeyBytes is > 0 and <= 128 && slot.Stripes is > 0 and <= 16384 && slot.AreaKeySize is > 0 and <= 128 && slot.Salt.Length <= 1024;
        switch (slot.KdfType)
        {
            case "pbkdf2":
                ok &= slot.Iterations is > 0 and <= 100_000_000;
                break;
            case "argon2i" or "argon2id":
                ok &= slot.Time is > 0 and <= 1000 && slot.MemoryKiB is > 0 and <= 4 * 1024 * 1024 && slot.Cpus is > 0 and <= 64;
                break;
        }

        if (!ok)
        {
            throw new InvalidDataException(Localization.Loc.T("sec.luksParams"));
        }

        if (slot.KdfType.StartsWith("argon2", StringComparison.Ordinal))
        {
            var available = GC.GetGCMemoryInfo().TotalAvailableMemoryBytes;
            if (available > 0 && slot.MemoryKiB * 1024L > available * 8 / 10)
            {
                throw new InvalidDataException(Localization.Loc.T("sec.luksMemory", PathUtil.FormatSize(slot.MemoryKiB * 1024L)));
            }
        }
    }

    private static byte[] DeriveKey(KeySlot slot, byte[] passphrase)
    {
        ValidateSlot(slot);
        switch (slot.KdfType)
        {
            case "pbkdf2":
                return Rfc2898DeriveBytes.Pbkdf2(passphrase, slot.Salt, slot.Iterations, SectorCipher.HashName(slot.Hash), slot.AreaKeySize);
            case "argon2i":
            case "argon2id":
            {
                Argon2 a = slot.KdfType == "argon2id" ? new Argon2id(passphrase) : new Argon2i(passphrase);
                a.Salt = slot.Salt;
                a.Iterations = slot.Time;
                a.MemorySize = slot.MemoryKiB;
                a.DegreeOfParallelism = Math.Clamp(slot.Cpus, 1, Environment.ProcessorCount);
                return a.GetBytes(slot.AreaKeySize);
            }

            default:
                throw new NotSupportedException($"KDF '{slot.KdfType}'");
        }
    }

    /// <summary>LUKS anti-forensic merge: reverses AF-split of the master key over <paramref name="stripes"/> stripes.</summary>
    private static byte[] AfMerge(ReadOnlySpan<byte> src, int blockSize, int stripes, string hash)
    {
        var d = new byte[blockSize];
        for (var i = 0; i < stripes - 1; i++)
        {
            var block = src.Slice(i * blockSize, blockSize);
            for (var j = 0; j < blockSize; j++)
            {
                d[j] ^= block[j];
            }

            Diffuse(d, hash);
        }

        var last = src.Slice((stripes - 1) * blockSize, blockSize);
        for (var j = 0; j < blockSize; j++)
        {
            d[j] ^= last[j];
        }

        return d;
    }

    private static void Diffuse(byte[] d, string hash)
    {
        using var h = IncrementalHash.CreateHash(SectorCipher.HashName(hash));
        var digestSize = h.HashLengthInBytes;
        Span<byte> iv = stackalloc byte[4];
        Span<byte> outBuf = stackalloc byte[64];
        for (int i = 0, pos = 0; pos < d.Length; i++, pos += digestSize)
        {
            var len = Math.Min(digestSize, d.Length - pos);
            BinaryPrimitives.WriteUInt32BigEndian(iv, (uint)i);
            h.AppendData(iv);
            h.AppendData(d, pos, len);
            h.GetHashAndReset(outBuf);
            outBuf[..len].CopyTo(d.AsSpan(pos, len));
        }
    }
}
