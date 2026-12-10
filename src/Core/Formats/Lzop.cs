using System.Buffers.Binary;
using VirtualDiskInspector.Core.Localization;

namespace VirtualDiskInspector.Core.Formats;

/// <summary>
/// Decompressor for .lzo files written by lzop (used by Proxmox vzdump for "*.vma.lzo"). Supports the LZO1X methods
/// lzop writes (1-3) and verifies the Adler-32/CRC-32 checksums of the decompressed blocks.
/// Container format: lzop.c (lzop 1.0x); compressed data: LZO1X (lzo1x_d.c).
/// </summary>
public static class Lzop
{
    private static readonly byte[] Magic = [0x89, 0x4C, 0x5A, 0x4F, 0x00, 0x0D, 0x0A, 0x1A, 0x0A];
    private const int MaxBlockSize = 64 << 20; // lzop's own limit

    private const uint FAdler32D = 0x1, FAdler32C = 0x2, FExtraField = 0x40, FCrc32D = 0x100, FCrc32C = 0x200;
    private const uint FMultipart = 0x400, FFilter = 0x800;

    public static bool IsLzop(ReadOnlySpan<byte> head) => head.Length >= Magic.Length && head[..Magic.Length].SequenceEqual(Magic);

    private static InvalidDataException Bad() => new(Loc.T("err.lzoBad"));

    /// <summary>Decompresses <paramref name="input"/> into <paramref name="target"/>, within the temp budget.</summary>
    public static void Decompress(Stream input, Stream target, Security.TempBudget budget, CancellationToken ct = default)
    {
        var magic = new byte[Magic.Length];
        input.ReadExactly(magic);
        if (!IsLzop(magic))
        {
            throw Bad();
        }

        var version = ReadU16(input);
        ReadU16(input); // library version
        if (version >= 0x0940)
        {
            ReadU16(input); // version needed to extract
        }

        var method = input.ReadByte();
        if (version >= 0x0940)
        {
            input.ReadByte(); // level
        }

        if (method is not (1 or 2 or 3))
        {
            throw new NotSupportedException(Loc.T("err.lzoMethod", method));
        }

        var flags = ReadU32(input);
        if ((flags & (FFilter | FMultipart)) != 0)
        {
            throw new NotSupportedException(Loc.T("err.lzoMethod", $"flags 0x{flags:x}"));
        }

        ReadU32(input); // mode
        ReadU32(input); // mtime low
        if (version >= 0x0940)
        {
            ReadU32(input); // mtime high
        }

        var nameLength = input.ReadByte();
        if (nameLength < 0)
        {
            throw Bad();
        }

        input.ReadExactly(new byte[nameLength]);
        ReadU32(input); // header checksum; damaged data is caught by the block checksums below
        if ((flags & FExtraField) != 0)
        {
            var extra = ReadU32(input);
            if (extra > MaxBlockSize)
            {
                throw Bad();
            }

            input.ReadExactly(new byte[extra]);
            ReadU32(input);
        }

        var src = new byte[0];
        var dst = new byte[0];
        while (true)
        {
            ct.ThrowIfCancellationRequested();
            var dstLength = ReadU32(input);
            if (dstLength == 0)
            {
                return;
            }

            var srcLength = ReadU32(input);
            if (dstLength > MaxBlockSize || srcLength > dstLength || srcLength == 0)
            {
                throw Bad();
            }

            uint? adlerD = (flags & FAdler32D) != 0 ? ReadU32(input) : null;
            uint? crcD = (flags & FCrc32D) != 0 ? ReadU32(input) : null;
            if (srcLength < dstLength)
            {
                if ((flags & FAdler32C) != 0) ReadU32(input);
                if ((flags & FCrc32C) != 0) ReadU32(input);
            }

            if (src.Length < srcLength) src = new byte[srcLength];
            if (dst.Length < dstLength) dst = new byte[dstLength];
            input.ReadExactly(src, 0, (int)srcLength);

            ReadOnlySpan<byte> block;
            if (srcLength == dstLength)
            {
                block = src.AsSpan(0, (int)srcLength); // stored uncompressed
            }
            else
            {
                if (Lzo1x.Decompress(src.AsSpan(0, (int)srcLength), dst.AsSpan(0, (int)dstLength)) != dstLength)
                {
                    throw Bad();
                }

                block = dst.AsSpan(0, (int)dstLength);
            }

            if ((adlerD is { } a && Adler32(block) != a) || (crcD is { } c && Crc(block) != c))
            {
                throw Bad();
            }

            budget.Add(block.Length);
            target.Write(block);
        }
    }

    private static ushort ReadU16(Stream s)
    {
        Span<byte> b = stackalloc byte[2];
        s.ReadExactly(b);
        return BinaryPrimitives.ReadUInt16BigEndian(b);
    }

    private static uint ReadU32(Stream s)
    {
        Span<byte> b = stackalloc byte[4];
        s.ReadExactly(b);
        return BinaryPrimitives.ReadUInt32BigEndian(b);
    }

    private static uint Crc(ReadOnlySpan<byte> data)
    {
        var crc = new Archives.Crc32();
        crc.Append(data);
        return crc.Value;
    }

    private static uint Adler32(ReadOnlySpan<byte> data)
    {
        uint a = 1, b = 0;
        while (data.Length > 0)
        {
            var n = Math.Min(data.Length, 5552); // largest n without uint overflow before the modulo
            foreach (var x in data[..n])
            {
                a += x;
                b += a;
            }

            a %= 65521;
            b %= 65521;
            data = data[n..];
        }

        return b << 16 | a;
    }
}

/// <summary>Safe LZO1X decompressor: every read and back reference is bounds-checked (crafted input).</summary>
internal ref struct Lzo1x
{
    private readonly ReadOnlySpan<byte> _in;
    private readonly Span<byte> _out;
    private int _ip;
    private int _op;

    private Lzo1x(ReadOnlySpan<byte> input, Span<byte> output)
    {
        _in = input;
        _out = output;
    }

    /// <summary>Returns the number of bytes written to <paramref name="output"/>; throws on malformed input.</summary>
    public static int Decompress(ReadOnlySpan<byte> input, Span<byte> output) => new Lzo1x(input, output).Run();

    private static InvalidDataException Bad() => new(Loc.T("err.lzoBad"));

    private int In() => _ip < _in.Length ? _in[_ip++] : throw Bad();

    /// <summary>Run length: each 0 byte adds 255, the next byte ends the run.</summary>
    private int Length(int baseValue)
    {
        var n = 0;
        int b;
        while ((b = In()) == 0)
        {
            if ((n += 255) > 1 << 28)
            {
                throw Bad(); // longer than any block (64 MiB)
            }
        }

        return n + baseValue + b;
    }

    private void Literals(int count)
    {
        if (count > _in.Length - _ip || count > _out.Length - _op)
        {
            throw Bad();
        }

        _in.Slice(_ip, count).CopyTo(_out[_op..]);
        _ip += count;
        _op += count;
    }

    private void Copy(int from, int count)
    {
        if (from < 0 || count > _out.Length - _op)
        {
            throw Bad();
        }

        // byte by byte: source and destination may overlap (run-length style references)
        for (var i = 0; i < count; i++)
        {
            _out[_op++] = _out[from++];
        }
    }

    // State machine of lzo1x_d.c (the original uses gotos between nested loops).
    private int Run()
    {
        const int top = 0, firstLiteralRun = 1, match = 2, matchDone = 3, matchNext = 4;
        int t = 0, state = top;
        if (_in.Length > 0 && _in[0] > 17)
        {
            t = In() - 17;
            if (t < 4)
            {
                state = matchNext;
            }
            else
            {
                Literals(t);
                state = firstLiteralRun;
            }
        }

        while (true)
        {
            switch (state)
            {
                case top:
                    t = In();
                    if (t >= 16)
                    {
                        state = match;
                        break;
                    }

                    Literals((t == 0 ? Length(15) : t) + 3);
                    state = firstLiteralRun;
                    break;

                case firstLiteralRun:
                    t = In();
                    if (t >= 16)
                    {
                        state = match;
                        break;
                    }

                    Copy(_op - (1 + 0x0800) - (t >> 2) - (In() << 2), 3);
                    state = matchDone;
                    break;

                case match:
                    int from;
                    if (t >= 64)
                    {
                        // M2: 3-8 bytes, distance up to 2 KiB
                        from = _op - 1 - ((t >> 2) & 7) - (In() << 3);
                        t = (t >> 5) - 1;
                    }
                    else if (t >= 32)
                    {
                        // M3: distance up to 16 KiB
                        t &= 31;
                        if (t == 0)
                        {
                            t = Length(31);
                        }

                        var b0 = In();
                        from = _op - 1 - ((b0 >> 2) + (In() << 6));
                    }
                    else if (t >= 16)
                    {
                        // M4: distance 16-48 KiB; distance 0 marks the end of the stream
                        from = _op - ((t & 8) << 11);
                        t &= 7;
                        if (t == 0)
                        {
                            t = Length(7);
                        }

                        var b0 = In();
                        from -= (b0 >> 2) + (In() << 6);
                        if (from == _op)
                        {
                            return _op;
                        }

                        from -= 0x4000;
                    }
                    else
                    {
                        // M1: 2 bytes at a short distance (directly after a match)
                        Copy(_op - 1 - (t >> 2) - (In() << 2), 2);
                        state = matchDone;
                        break;
                    }

                    Copy(from, t + 2);
                    state = matchDone;
                    break;

                case matchDone:
                    t = _in[_ip - 2] & 3;
                    state = t == 0 ? top : matchNext;
                    break;

                default: // matchNext
                    Literals(t);
                    t = In();
                    state = match;
                    break;
            }
        }
    }
}
