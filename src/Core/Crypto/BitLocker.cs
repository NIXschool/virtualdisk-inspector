using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace VirtualDiskInspector.Core.Crypto;

/// <summary>Key protector types of a BitLocker volume master key (VMK).</summary>
internal enum BitLockerProtector
{
    ClearKey = 0x0000,
    Tpm = 0x0100,
    StartupKey = 0x0200,
    TpmPin = 0x0500,
    SmartCard = 0x1000,
    RecoveryPassword = 0x0800,
    Password = 0x2000,
}

/// <summary>Everything needed to decrypt a BitLocker volume after a successful unlock.</summary>
internal sealed class BitLockerKeys : IDisposable
{
    public required int Method { get; init; }

    /// <summary>Raw FVEK key data (for the diffuser modes: 32 bytes FVEK followed by 32 bytes tweak key).</summary>
    public required byte[] Fvek { get; init; }

    public void Dispose() => CryptographicOperations.ZeroMemory(Fvek);
}

/// <summary>
/// BitLocker (Windows 7 and later, incl. BitLocker To Go) metadata parsing and unlocking with password, recovery
/// password, startup/recovery key file (.BEK) or a clear key (suspended protection). Read-only, no external tools.
/// Format references: libbde "BitLocker Drive Encryption (BDE) format" and the cryptsetup BITLK implementation.
/// </summary>
internal sealed class BitLockerVolume
{
    // Stored at 0xA0 (fixed volumes) or 0x1A8 (BitLocker To Go): full encryption, or "used disk space only"
    private static readonly byte[][] BitLockerGuids =
    [
        new Guid("4967d63b-2e29-4ad8-8399-f6a339e3d001").ToByteArray(),
        new Guid("92a84d3b-dd80-4d0e-9e4e-b1e3284eaed8").ToByteArray(),
    ];

    internal const int MetadataBlockSize = 64 * 1024;

    private const int StretchRounds = 0x100000;

    private readonly List<Vmk> _vmks = [];
    private byte[]? _fvekEncrypted; // nonce(12) | mac(16) | ciphertext

    private BitLockerVolume()
    {
    }

    public int Method { get; private set; }

    public int BytesPerSector { get; private set; } = 512;

    /// <summary>Byte offsets of the FVE metadata blocks (hidden in the plaintext view).</summary>
    public long[] MetadataOffsets { get; private set; } = [];

    /// <summary>Where the original first sectors of the volume are stored (encrypted).</summary>
    public long HeaderOffset { get; private set; }

    public long HeaderSize { get; private set; }

    /// <summary>Bytes from the volume start that are encrypted; beyond that the data is still plaintext.</summary>
    public long EncryptedSize { get; private set; }

    public IEnumerable<BitLockerProtector> Protectors => _vmks.Select(v => v.Protection).Distinct();

    public static string MethodName(int method) => method switch
    {
        0x8000 => "AES-CBC-128 + Diffuser",
        0x8001 => "AES-CBC-256 + Diffuser",
        0x8002 => "AES-CBC-128",
        0x8003 => "AES-CBC-256",
        0x8004 => "AES-XTS-128",
        0x8005 => "AES-XTS-256",
        _ => $"0x{method:x4}",
    };

    public static bool IsSupportedMethod(int method) => method is >= 0x8000 and <= 0x8005;

    /// <summary>True for the first sector of a BitLocker volume (Windows Vista and later, BitLocker To Go).</summary>
    public static bool IsBitLocker(ReadOnlySpan<byte> head) =>
        (head.Length >= 11 && head[3..11].SequenceEqual("-FVE-FS-"u8))
        || (head.Length >= 440 && HasGuid(head, 424));

    private static bool HasGuid(ReadOnlySpan<byte> head, int offset)
    {
        foreach (var g in BitLockerGuids)
        {
            if (head.Slice(offset, 16).SequenceEqual(g))
            {
                return true;
            }
        }

        return false;
    }

    private sealed class Vmk
    {
        public required Guid Id { get; init; }

        public required BitLockerProtector Protection { get; init; }

        public byte[]? Salt { get; init; }

        public byte[]? ClearKey { get; init; }

        public required byte[] Encrypted { get; init; }
    }

    public static BitLockerVolume Read(Stream s)
    {
        var head = new byte[512];
        s.Position = 0;
        s.ReadExactly(head);
        var v = new BitLockerVolume { BytesPerSector = BinaryPrimitives.ReadUInt16LittleEndian(head.AsSpan(11)) };
        if (v.BytesPerSector is not (512 or 1024 or 2048 or 4096))
        {
            v.BytesPerSector = 512;
        }

        int guidAt;
        if (HasGuid(head, 160))
        {
            guidAt = 160;
        }
        else if (HasGuid(head, 424))
        {
            guidAt = 424;
        }
        else
        {
            throw new NotSupportedException("BitLocker of Windows Vista");
        }

        Exception? last = null;
        for (var i = 0; i < 3; i++)
        {
            var offset = BinaryPrimitives.ReadInt64LittleEndian(head.AsSpan(guidAt + 16 + i * 8));
            try
            {
                v.ParseMetadataBlock(s, offset);
                return v;
            }
            catch (Exception ex) when (ex is InvalidDataException or EndOfStreamException or ArgumentOutOfRangeException)
            {
                last = ex;
                v._vmks.Clear();
                v._fvekEncrypted = null;
            }
        }

        throw new InvalidDataException("No valid BitLocker metadata block: " + last?.Message);
    }

    private void ParseMetadataBlock(Stream s, long offset)
    {
        if (offset <= 0 || offset + 112 > s.Length)
        {
            throw new InvalidDataException($"metadata offset {offset}");
        }

        var block = new byte[MetadataBlockSize];
        s.Position = offset;
        var n = s.ReadAtLeast(block, block.Length, throwOnEndOfStream: false);
        var b = block.AsSpan(0, n);
        if (!b[..8].SequenceEqual("-FVE-FS-"u8))
        {
            throw new InvalidDataException("metadata signature");
        }

        var version = BinaryPrimitives.ReadUInt16LittleEndian(b[10..]);
        if (version != 2)
        {
            throw new InvalidDataException($"metadata version {version}");
        }

        EncryptedSize = BinaryPrimitives.ReadInt64LittleEndian(b[16..]);
        var headerSectors = BinaryPrimitives.ReadUInt32LittleEndian(b[28..]);
        MetadataOffsets =
        [
            BinaryPrimitives.ReadInt64LittleEndian(b[32..]),
            BinaryPrimitives.ReadInt64LittleEndian(b[40..]),
            BinaryPrimitives.ReadInt64LittleEndian(b[48..]),
        ];
        HeaderOffset = BinaryPrimitives.ReadInt64LittleEndian(b[56..]);
        HeaderSize = headerSectors * (long)BytesPerSector;

        // Metadata header (48 bytes) followed by the entries
        var meta = b[64..];
        var metaSize = (int)BinaryPrimitives.ReadUInt32LittleEndian(meta);
        var headerSize = (int)BinaryPrimitives.ReadUInt32LittleEndian(meta[8..]);
        if (metaSize < 48 || metaSize > meta.Length || headerSize != 48)
        {
            throw new InvalidDataException($"metadata size {metaSize}");
        }

        Method = BinaryPrimitives.ReadUInt16LittleEndian(meta[36..]);
        foreach (var e in Entries(meta[48..metaSize]))
        {
            switch (e.Type, e.ValueType)
            {
                case (0x0002, 0x0008):
                    ParseVmk(e.Data);
                    break;
                case (0x0003, 0x0005):
                    _fvekEncrypted = e.Data.ToArray();
                    break;
                case (0x000f, 0x000f) when e.Data.Length >= 16:
                    HeaderOffset = BinaryPrimitives.ReadInt64LittleEndian(e.Data);
                    HeaderSize = BinaryPrimitives.ReadInt64LittleEndian(e.Data[8..]);
                    break;
            }
        }

        if (_fvekEncrypted == null)
        {
            throw new InvalidDataException("no FVEK entry");
        }
    }

    private void ParseVmk(ReadOnlySpan<byte> d)
    {
        if (d.Length < 28)
        {
            return;
        }

        var id = new Guid(d[..16]);
        var protection = (BitLockerProtector)BinaryPrimitives.ReadUInt16LittleEndian(d[26..]);
        byte[]? salt = null, clear = null, encrypted = null;
        foreach (var e in Entries(d[28..]))
        {
            switch (e.ValueType)
            {
                case 0x0003 when e.Data.Length >= 20: // stretch key: method(4) | salt(16) | ...
                    salt = e.Data.Slice(4, 16).ToArray();
                    break;
                case 0x0001 when e.Data.Length > 4: // key: method(4) | key
                    clear = e.Data[4..].ToArray();
                    break;
                case 0x0005:
                    encrypted = e.Data.ToArray();
                    break;
            }
        }

        if (encrypted != null)
        {
            _vmks.Add(new Vmk { Id = id, Protection = protection, Salt = salt, ClearKey = clear, Encrypted = encrypted });
        }
    }

    private readonly record struct EntryView(int Type, int ValueType, ReadOnlyMemory<byte> Memory)
    {
        public ReadOnlySpan<byte> Data => Memory.Span;
    }

    /// <summary>Metadata entries: size(2) | type(2) | value type(2) | version(2) | data.</summary>
    private static List<EntryView> Entries(ReadOnlySpan<byte> area)
    {
        var copy = area.ToArray();
        var list = new List<EntryView>();
        var pos = 0;
        while (pos + 8 <= copy.Length)
        {
            var size = BinaryPrimitives.ReadUInt16LittleEndian(copy.AsSpan(pos));
            if (size < 8 || pos + size > copy.Length)
            {
                break;
            }

            list.Add(new EntryView(
                BinaryPrimitives.ReadUInt16LittleEndian(copy.AsSpan(pos + 2)),
                BinaryPrimitives.ReadUInt16LittleEndian(copy.AsSpan(pos + 4)),
                copy.AsMemory(pos + 8, size - 8)));
            pos += size;
        }

        return list;
    }

    /// <summary>
    /// Tries to unlock with <paramref name="secret"/>: a password or 48-digit recovery password (UTF-8 text) or the
    /// content of a .BEK key file. A clear key (suspended protection) always works. Returns null for a wrong key.
    /// </summary>
    public BitLockerKeys? TryUnlock(byte[] secret, CancellationToken ct)
    {
        foreach (var vmk in _vmks.Where(v => v.Protection == BitLockerProtector.ClearKey && v.ClearKey != null))
        {
            if (TryVmk(vmk, vmk.ClearKey!) is { } keys)
            {
                return keys;
            }
        }

        if (ParseBekFile(secret) is { } bek)
        {
            try
            {
                foreach (var vmk in _vmks.Where(v => v.Id == bek.Id || v.Protection == BitLockerProtector.StartupKey))
                {
                    if (TryVmk(vmk, bek.Key) is { } keys)
                    {
                        return keys;
                    }
                }
            }
            finally
            {
                CryptographicOperations.ZeroMemory(bek.Key);
            }

            return null;
        }

        string text;
        try
        {
            text = new UTF8Encoding(false, true).GetString(secret).TrimEnd('\r', '\n');
        }
        catch (DecoderFallbackException)
        {
            return null;
        }

        var candidates = new List<(BitLockerProtector Kind, byte[] Hash)>();
        try
        {
            if (ParseRecoveryPassword(text) is { } recovery)
            {
                candidates.Add((BitLockerProtector.RecoveryPassword, SHA256.HashData(recovery)));
                CryptographicOperations.ZeroMemory(recovery);
            }

            var utf16 = Encoding.Unicode.GetBytes(text);
            candidates.Add((BitLockerProtector.Password, SHA256.HashData(SHA256.HashData(utf16))));
            CryptographicOperations.ZeroMemory(utf16);

            foreach (var (kind, hash) in candidates)
            {
                foreach (var vmk in _vmks.Where(v => v.Protection == kind && v.Salt != null))
                {
                    ct.ThrowIfCancellationRequested();
                    var key = Stretch(hash, vmk.Salt!, ct);
                    try
                    {
                        if (TryVmk(vmk, key) is { } keys)
                        {
                            return keys;
                        }
                    }
                    finally
                    {
                        CryptographicOperations.ZeroMemory(key);
                    }
                }
            }
        }
        finally
        {
            foreach (var (_, hash) in candidates)
            {
                CryptographicOperations.ZeroMemory(hash);
            }
        }

        return null;
    }

    /// <summary>Decrypts the VMK with <paramref name="key"/> and then the FVEK with the VMK.</summary>
    private BitLockerKeys? TryVmk(Vmk vmk, byte[] key)
    {
        var vmkKey = DecryptKey(key, vmk.Encrypted);
        if (vmkKey == null)
        {
            return null;
        }

        try
        {
            var fvek = DecryptKey(vmkKey, _fvekEncrypted!) ?? throw new InvalidDataException("FVEK cannot be decrypted with the VMK");
            return new BitLockerKeys { Method = Method, Fvek = fvek };
        }
        finally
        {
            CryptographicOperations.ZeroMemory(vmkKey);
        }
    }

    /// <summary>
    /// AES-CCM encrypted key: nonce(12) | MAC(16) | ciphertext. The plaintext is a key entry:
    /// size(2) | type(2) | value type(2) | version(2) | method(4) | key. Returns null if the MAC does not match.
    /// </summary>
    private static byte[]? DecryptKey(byte[] key, byte[] blob)
    {
        if (blob.Length <= 28 || key.Length is not (16 or 24 or 32))
        {
            return null;
        }

        var plain = new byte[blob.Length - 28];
        try
        {
            using var ccm = new AesCcm(key);
            ccm.Decrypt(blob.AsSpan(0, 12), blob.AsSpan(28), blob.AsSpan(12, 16), plain);
        }
        catch (CryptographicException)
        {
            CryptographicOperations.ZeroMemory(plain);
            return null;
        }

        try
        {
            var size = BinaryPrimitives.ReadUInt16LittleEndian(plain);
            if (plain.Length < 12 || size < 12 || size > plain.Length)
            {
                return null;
            }

            return plain[12..size];
        }
        finally
        {
            CryptographicOperations.ZeroMemory(plain);
        }
    }

    /// <summary>BitLocker key stretching: 2^20 rounds of SHA-256 over (last | initial | salt | counter).</summary>
    internal static byte[] Stretch(byte[] initial, byte[] salt, CancellationToken ct)
    {
        Span<byte> state = stackalloc byte[88];
        state.Clear();
        initial.CopyTo(state[32..]);
        salt.CopyTo(state[64..]);
        for (ulong i = 0; i < StretchRounds; i++)
        {
            if ((i & 0xFFFF) == 0)
            {
                ct.ThrowIfCancellationRequested();
            }

            BinaryPrimitives.WriteUInt64LittleEndian(state[80..], i);
            SHA256.HashData(state, state[..32]);
        }

        var result = state[..32].ToArray();
        CryptographicOperations.ZeroMemory(state);
        return result;
    }

    /// <summary>48 digits in 8 groups; each group is divisible by 11 and yields 16 bits (little-endian).</summary>
    internal static byte[]? ParseRecoveryPassword(string text)
    {
        var digits = Regex.Replace(text, @"[\s\-]", "");
        if (digits.Length != 48 || !digits.All(char.IsAsciiDigit))
        {
            return null;
        }

        var key = new byte[16];
        for (var g = 0; g < 8; g++)
        {
            var value = int.Parse(digits.AsSpan(g * 6, 6));
            if (value % 11 != 0 || value / 11 > 0xFFFF)
            {
                return null;
            }

            BinaryPrimitives.WriteUInt16LittleEndian(key.AsSpan(g * 2), (ushort)(value / 11));
        }

        return key;
    }

    /// <summary>
    /// .BEK file (startup key or recovery key file): metadata header (48 bytes) followed by an external key entry
    /// (value type 9: GUID(16) | time(8) | nested key entry with the 32-byte key).
    /// </summary>
    internal static (Guid Id, byte[] Key)? ParseBekFile(byte[] file)
    {
        if (file.Length < 48 + 8 || file.Length > 64 * 1024)
        {
            return null;
        }

        var size = (int)BinaryPrimitives.ReadUInt32LittleEndian(file);
        var version = BinaryPrimitives.ReadUInt32LittleEndian(file.AsSpan(4));
        var headerSize = BinaryPrimitives.ReadUInt32LittleEndian(file.AsSpan(8));
        if (version != 1 || headerSize != 48 || size < 56 || size > file.Length)
        {
            return null;
        }

        foreach (var e in Entries(file.AsSpan(48, size - 48)))
        {
            if (e.ValueType != 0x0009 || e.Data.Length < 24)
            {
                continue;
            }

            var id = new Guid(e.Data[..16]);
            foreach (var k in Entries(e.Data[24..]))
            {
                if (k.ValueType == 0x0001 && k.Data.Length == 4 + 32)
                {
                    return (id, k.Data[4..].ToArray());
                }
            }
        }

        return null;
    }
}

/// <summary>
/// Plaintext view of a BitLocker volume: decrypts sectors on demand, maps the first sectors to the relocated original
/// volume header and shows the metadata areas as zeros (same layout as <c>cryptsetup open --type bitlk</c>).
/// </summary>
internal sealed class BitLockerStream : Stream
{
    private readonly Stream _base;
    private readonly BitLockerVolume _volume;
    private readonly int _sector;
    private readonly long _length;
    private readonly int _method;
    private readonly Aes _fvek;
    private readonly Aes? _tweak;
    private readonly Aes? _xtsTweak;
    private long _position;

    public BitLockerStream(Stream baseStream, BitLockerVolume volume, BitLockerKeys keys)
    {
        _base = baseStream;
        _volume = volume;
        _sector = volume.BytesPerSector;
        _length = baseStream.Length / _sector * _sector;
        _method = keys.Method;
        var k = keys.Fvek;
        switch (_method)
        {
            case 0x8000 or 0x8001:
            {
                var len = _method == 0x8000 ? 16 : 32;
                if (k.Length < 32 + len)
                {
                    throw new InvalidDataException("FVEK too short");
                }

                _fvek = NewAes(k.AsSpan(0, len));
                _tweak = NewAes(k.AsSpan(32, len));
                break;
            }

            case 0x8002 or 0x8003:
                _fvek = NewAes(k.AsSpan(0, _method == 0x8002 ? 16 : 32));
                break;
            case 0x8004 or 0x8005:
            {
                var half = _method == 0x8004 ? 16 : 32;
                if (k.Length < 2 * half)
                {
                    throw new InvalidDataException("FVEK too short");
                }

                _fvek = NewAes(k.AsSpan(0, half));
                _xtsTweak = NewAes(k.AsSpan(half, half));
                break;
            }

            default:
                throw new NotSupportedException(BitLockerVolume.MethodName(_method));
        }
    }

    private static Aes NewAes(ReadOnlySpan<byte> key)
    {
        var aes = Aes.Create();
        aes.Key = key.ToArray();
        return aes;
    }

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
        if (_position >= _length || buffer.Length == 0)
        {
            return 0;
        }

        var count = (int)Math.Min(buffer.Length, _length - _position);
        var first = _position / _sector * _sector;
        var end = Math.Min(_length, (_position + count + _sector - 1) / _sector * _sector);
        var tmp = new byte[end - first];
        for (long off = first; off < end; off += _sector)
        {
            ReadSector(off, tmp.AsSpan((int)(off - first), _sector));
        }

        tmp.AsSpan((int)(_position - first), count).CopyTo(buffer);
        CryptographicOperations.ZeroMemory(tmp);
        _position += count;
        return count;
    }

    private bool? _plainHeader;

    /// <summary>
    /// With "used disk space only" (encrypt-on-write) Windows may keep the relocated volume header unencrypted.
    /// Decide once: use the plaintext copy if only that one is a valid boot sector.
    /// </summary>
    private bool PlainHeader
    {
        get
        {
            if (_plainHeader is { } known)
            {
                return known;
            }

            var raw = new byte[_sector];
            _base.Position = _volume.HeaderOffset;
            _base.ReadExactly(raw);
            var decrypted = raw.ToArray();
            DecryptSector(decrypted, _volume.HeaderOffset);
            static bool IsBootSector(byte[] b) => b[510] == 0x55 && b[511] == 0xAA && b[0] is 0xEB or 0xE9;
            _plainHeader = !IsBootSector(decrypted) && IsBootSector(raw);
            return _plainHeader.Value;
        }
    }

    private void ReadSector(long offset, Span<byte> data)
    {
        var physical = offset;
        if (offset < _volume.HeaderSize)
        {
            physical = _volume.HeaderOffset + offset;
            if (PlainHeader)
            {
                _base.Position = physical;
                _base.ReadExactly(data);
                return;
            }
        }
        else if (IsHidden(offset))
        {
            data.Clear();
            return;
        }

        _base.Position = physical;
        _base.ReadExactly(data);
        if (_volume.EncryptedSize > 0 && physical >= _volume.EncryptedSize)
        {
            return; // not (yet) encrypted
        }

        DecryptSector(data, physical);
    }

    private bool IsHidden(long offset)
    {
        foreach (var m in _volume.MetadataOffsets)
        {
            if (m > 0 && offset >= m && offset < m + BitLockerVolume.MetadataBlockSize)
            {
                return true;
            }
        }

        return _volume.HeaderSize > 0 && offset >= _volume.HeaderOffset && offset < _volume.HeaderOffset + _volume.HeaderSize;
    }

    private void DecryptSector(Span<byte> data, long offset)
    {
        Span<byte> iv = stackalloc byte[16];
        if (_xtsTweak != null)
        {
            iv.Clear();
            BinaryPrimitives.WriteUInt64LittleEndian(iv, (ulong)(offset / _sector));
            _xtsTweak.EncryptEcb(iv, iv, PaddingMode.None);
            XtsDecrypt(data, iv);
            return;
        }

        // CBC: IV = AES(FVEK, byte offset)
        iv.Clear();
        BinaryPrimitives.WriteUInt64LittleEndian(iv, (ulong)offset);
        _fvek.EncryptEcb(iv, iv, PaddingMode.None);
        var tmp = new byte[data.Length];
        _fvek.DecryptCbc(data, iv, tmp, PaddingMode.None);
        tmp.CopyTo(data);
        CryptographicOperations.ZeroMemory(tmp);
        if (_tweak == null)
        {
            return;
        }

        // Elephant diffuser (Windows Vista/7): diffuser B, diffuser A, then XOR with the sector key
        Diffuser.DecryptB(data);
        Diffuser.DecryptA(data);
        Span<byte> sectorKey = stackalloc byte[32];
        sectorKey.Clear();
        BinaryPrimitives.WriteUInt64LittleEndian(sectorKey, (ulong)offset);
        sectorKey[16..].Clear();
        BinaryPrimitives.WriteUInt64LittleEndian(sectorKey[16..], (ulong)offset);
        sectorKey[31] = 0x80;
        _tweak.EncryptEcb(sectorKey[..16], sectorKey[..16], PaddingMode.None);
        _tweak.EncryptEcb(sectorKey[16..], sectorKey[16..], PaddingMode.None);
        for (var i = 0; i < data.Length; i++)
        {
            data[i] ^= sectorKey[i % 32];
        }
    }

    private void XtsDecrypt(Span<byte> data, Span<byte> t)
    {
        var tweaks = new byte[data.Length];
        for (var off = 0; off < data.Length; off += 16)
        {
            t.CopyTo(tweaks.AsSpan(off, 16));
            var carry = t[15] >> 7;
            for (var i = 15; i > 0; i--)
            {
                t[i] = (byte)((t[i] << 1) | (t[i - 1] >> 7));
            }

            t[0] = (byte)(t[0] << 1);
            if (carry != 0)
            {
                t[0] ^= 0x87;
            }
        }

        for (var i = 0; i < data.Length; i++)
        {
            data[i] ^= tweaks[i];
        }

        var tmp = new byte[data.Length];
        _fvek.DecryptEcb(data, tmp, PaddingMode.None);
        for (var i = 0; i < data.Length; i++)
        {
            data[i] = (byte)(tmp[i] ^ tweaks[i]);
        }

        CryptographicOperations.ZeroMemory(tmp);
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
            _fvek.Dispose();
            _tweak?.Dispose();
            _xtsTweak?.Dispose();
            _base.Dispose();
        }

        base.Dispose(disposing);
    }
}

/// <summary>Elephant diffuser of BitLocker AES-CBC with diffuser (decryption direction).</summary>
internal static class Diffuser
{
    public static void DecryptA(Span<byte> sector) => Run(sector, 5, [9, 0, 13, 0], -2, -5);

    public static void DecryptB(Span<byte> sector) => Run(sector, 3, [0, 10, 0, 25], 2, 5);

    private static void Run(Span<byte> sector, int cycles, int[] rot, int d1, int d2)
    {
        var n = sector.Length / 4;
        var w = new uint[n];
        for (var i = 0; i < n; i++)
        {
            w[i] = BinaryPrimitives.ReadUInt32LittleEndian(sector[(i * 4)..]);
        }

        while (cycles-- > 0)
        {
            for (var i = 0; i < n; i++)
            {
                w[i] += w[(i + d1 + n) % n] ^ uint.RotateLeft(w[(i + d2 + n) % n], rot[i % 4]);
            }
        }

        for (var i = 0; i < n; i++)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(sector[(i * 4)..], w[i]);
        }
    }
}
