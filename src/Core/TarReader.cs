using System.Text;

namespace VirtualDiskInspector.Core;

/// <summary>One file entry inside a tar archive (data is stored contiguously at <see cref="DataOffset"/>).</summary>
public sealed record TarEntry(string Name, long DataOffset, long Size);

/// <summary>
/// Minimal tar index reader, sufficient for OVA packages (ustar + GNU long names, regular files only).
/// It only reads headers; file data is accessed later through a sub-stream.
/// </summary>
public static class TarReader
{
    public static List<TarEntry> ReadIndex(Stream stream)
    {
        var entries = new List<TarEntry>();
        var header = new byte[512];
        long pos = 0;
        string? longName = null;

        while (pos + 512 <= stream.Length)
        {
            stream.Position = pos;
            if (stream.ReadAtLeast(header, 512, throwOnEndOfStream: false) < 512 || header.All(b => b == 0))
            {
                break;
            }

            var name = ReadString(header, 0, 100);
            var size = ReadOctal(header, 124, 12);
            var type = (char)header[156];
            var magic = ReadString(header, 257, 6);
            if (magic.StartsWith("ustar", StringComparison.Ordinal))
            {
                var prefix = ReadString(header, 345, 155);
                if (prefix.Length > 0)
                {
                    name = prefix + "/" + name;
                }
            }

            var dataOffset = pos + 512;
            if (type == 'L')
            {
                // GNU long name: the data block holds the real name of the following entry.
                var buf = new byte[size];
                stream.Position = dataOffset;
                stream.ReadExactly(buf);
                longName = Encoding.UTF8.GetString(buf).TrimEnd('\0');
            }
            else
            {
                if (longName != null)
                {
                    name = longName;
                    longName = null;
                }

                if (type is '0' or '\0' or '7')
                {
                    entries.Add(new TarEntry(name, dataOffset, size));
                }
            }

            pos = dataOffset + (size + 511) / 512 * 512;
        }

        return entries;
    }

    /// <summary>Quick check whether a stream looks like a tar archive (valid header checksum).</summary>
    public static bool LooksLikeTar(Stream stream)
    {
        if (stream.Length < 512)
        {
            return false;
        }

        var header = new byte[512];
        stream.Position = 0;
        stream.ReadExactly(header);
        var stored = ReadOctal(header, 148, 8);
        long sum = 0;
        for (var k = 0; k < 512; k++)
        {
            sum += k is >= 148 and < 156 ? 32 : header[k];
        }

        return sum == stored;
    }

    private static string ReadString(byte[] buf, int offset, int length)
    {
        var end = Array.IndexOf(buf, (byte)0, offset, length);
        var len = (end < 0 ? offset + length : end) - offset;
        return Encoding.UTF8.GetString(buf, offset, len);
    }

    private static long ReadOctal(byte[] buf, int offset, int length)
    {
        // GNU base-256 encoding for very large files (> 8 GB).
        if ((buf[offset] & 0x80) != 0)
        {
            long v = buf[offset] & 0x7F;
            for (var j = 1; j < length; j++)
            {
                v = (v << 8) | buf[offset + j];
            }

            return v;
        }

        long result = 0;
        var i = offset;
        var end = offset + length;
        while (i < end && buf[i] == ' ')
        {
            i++;
        }

        for (; i < end && buf[i] is >= (byte)'0' and <= (byte)'7'; i++)
        {
            result = result * 8 + (buf[i] - '0');
        }

        return result;
    }
}
