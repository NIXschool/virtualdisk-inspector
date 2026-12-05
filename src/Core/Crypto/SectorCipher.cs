using System.Buffers;
using System.Buffers.Binary;
using System.Security.Cryptography;

namespace VirtualDiskInspector.Core.Crypto;

/// <summary>Decrypts one dm-crypt sector (data unit) in place.</summary>
internal interface ISectorCipher : IDisposable
{
    /// <param name="data">Ciphertext of exactly one sector; replaced by plaintext.</param>
    /// <param name="iv">dm-crypt IV sector number (512-byte units).</param>
    void DecryptSector(Span<byte> data, ulong iv);
}

/// <summary>Parses dm-crypt cipher specifications such as <c>aes-xts-plain64</c> or <c>aes-cbc-essiv:sha256</c>.</summary>
internal static class SectorCipher
{
    public static bool IsSupported(string spec, out string reason)
    {
        try
        {
            Create(spec, new byte[spec.Contains("xts") ? 64 : 32]).Dispose();
            reason = "";
            return true;
        }
        catch (Exception ex)
        {
            reason = ex.Message;
            return false;
        }
    }

    public static ISectorCipher Create(string spec, byte[] key)
    {
        var parts = spec.ToLowerInvariant().Split('-', 3);
        if (parts.Length < 3 || parts[0] != "aes")
        {
            throw new NotSupportedException($"Cipher '{spec}' (only AES is supported)");
        }

        var (mode, iv) = (parts[1], parts[2]);
        return mode switch
        {
            "xts" when iv is "plain64" or "plain64be" or "plain" => new AesXts(key, iv),
            "cbc" when iv is "plain64" or "plain" => new AesCbc(key, null, iv == "plain"),
            "cbc" when iv.StartsWith("essiv:", StringComparison.Ordinal) => new AesCbc(key, iv[6..], false),
            _ => throw new NotSupportedException($"Cipher mode '{mode}-{iv}'"),
        };
    }

    internal static HashAlgorithmName HashName(string name) => name.ToLowerInvariant() switch
    {
        "sha1" => HashAlgorithmName.SHA1,
        "sha256" => HashAlgorithmName.SHA256,
        "sha384" => HashAlgorithmName.SHA384,
        "sha512" => HashAlgorithmName.SHA512,
        _ => throw new NotSupportedException($"Hash '{name}'"),
    };

    private static Aes NewAes(ReadOnlySpan<byte> key)
    {
        var aes = Aes.Create();
        aes.Key = key.ToArray();
        return aes;
    }

    /// <summary>AES-XTS (IEEE 1619) with dm-crypt plain/plain64 IV as tweak.</summary>
    private sealed class AesXts : ISectorCipher
    {
        private readonly Aes _data;
        private readonly Aes _tweak;
        private readonly string _iv;

        public AesXts(byte[] key, string iv)
        {
            if (key.Length is not (32 or 64))
            {
                throw new NotSupportedException($"XTS key size {key.Length * 8} bits");
            }

            var half = key.Length / 2;
            _data = NewAes(key.AsSpan(0, half));
            _tweak = NewAes(key.AsSpan(half));
            _iv = iv;
        }

        public void DecryptSector(Span<byte> data, ulong iv)
        {
            Span<byte> t = stackalloc byte[16];
            t.Clear();
            switch (_iv)
            {
                case "plain":
                    BinaryPrimitives.WriteUInt32LittleEndian(t, (uint)iv);
                    break;
                case "plain64be":
                    BinaryPrimitives.WriteUInt64BigEndian(t[8..], iv);
                    break;
                default:
                    BinaryPrimitives.WriteUInt64LittleEndian(t, iv);
                    break;
            }

            _tweak.EncryptEcb(t, t, PaddingMode.None);

            // Pre-compute all tweaks of the sector, then decrypt the whole sector with one ECB call.
            var tweaks = ArrayPool<byte>.Shared.Rent(data.Length);
            var tmp = ArrayPool<byte>.Shared.Rent(data.Length);
            try
            {
                for (var off = 0; off < data.Length; off += 16)
                {
                    t.CopyTo(tweaks.AsSpan(off, 16));
                    MultiplyAlpha(t);
                }

                var tw = tweaks.AsSpan(0, data.Length);
                Xor(data, tw);
                _data.DecryptEcb(data, tmp.AsSpan(0, data.Length), PaddingMode.None);
                tmp.AsSpan(0, data.Length).CopyTo(data);
                Xor(data, tw);
            }
            finally
            {
                ArrayPool<byte>.Shared.Return(tweaks, clearArray: true);
                ArrayPool<byte>.Shared.Return(tmp, clearArray: true);
            }
        }

        /// <summary>Multiplies the tweak by x in GF(2^128) (little-endian, polynomial 0x87).</summary>
        private static void MultiplyAlpha(Span<byte> t)
        {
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

        public void Dispose()
        {
            _data.Dispose();
            _tweak.Dispose();
        }
    }

    /// <summary>AES-CBC with plain/plain64 or ESSIV IVs.</summary>
    private sealed class AesCbc : ISectorCipher
    {
        private readonly Aes _data;
        private readonly Aes? _essiv;
        private readonly bool _plain32;

        public AesCbc(byte[] key, string? essivHash, bool plain32)
        {
            if (key.Length is not (16 or 24 or 32))
            {
                throw new NotSupportedException($"AES key size {key.Length * 8} bits");
            }

            _data = NewAes(key);
            _plain32 = plain32;
            if (essivHash != null)
            {
                var salt = essivHash.ToLowerInvariant() switch
                {
                    "sha256" => SHA256.HashData(key),
                    "sha1" => SHA1.HashData(key)[..16],
                    "sha512" => SHA512.HashData(key)[..32],
                    _ => throw new NotSupportedException($"ESSIV hash '{essivHash}'"),
                };
                _essiv = NewAes(salt);
                CryptographicOperations.ZeroMemory(salt);
            }
        }

        public void DecryptSector(Span<byte> data, ulong iv)
        {
            Span<byte> ivBlock = stackalloc byte[16];
            ivBlock.Clear();
            if (_plain32)
            {
                BinaryPrimitives.WriteUInt32LittleEndian(ivBlock, (uint)iv);
            }
            else
            {
                BinaryPrimitives.WriteUInt64LittleEndian(ivBlock, iv);
            }

            _essiv?.EncryptEcb(ivBlock, ivBlock, PaddingMode.None);
            var tmp = ArrayPool<byte>.Shared.Rent(data.Length);
            try
            {
                _data.DecryptCbc(data, ivBlock, tmp.AsSpan(0, data.Length), PaddingMode.None);
                tmp.AsSpan(0, data.Length).CopyTo(data);
            }
            finally
            {
                ArrayPool<byte>.Shared.Return(tmp, clearArray: true);
            }
        }

        public void Dispose()
        {
            _data.Dispose();
            _essiv?.Dispose();
        }
    }

    private static void Xor(Span<byte> a, ReadOnlySpan<byte> b)
    {
        for (var i = 0; i < a.Length; i++)
        {
            a[i] ^= b[i];
        }
    }
}
