using System.Buffers.Binary;
using System.Text;
using System.Text.RegularExpressions;
using VirtualDiskInspector.Core.Localization;

namespace VirtualDiskInspector.Core.Security;

/// <summary>
/// Reads the file references of multi-file image formats *before* DiscUtils opens them (DiscUtils follows them on its
/// own): VMDK descriptor extents and parentFileNameHint, VHD parent locators, VHDX parent locator. Network and device
/// paths are refused – unless they point to the share the image itself is on.
/// </summary>
public static class ReferenceCheck
{
    private static readonly Regex ExtentLine = new(@"^\s*(?:RW|RDONLY|NOACCESS)\s+\d+\s+\w+\s+""([^""]*)""", RegexOptions.Multiline);
    private static readonly Regex ParentHint = new(@"^\s*parentFileNameHint\s*=\s*""([^""]*)""", RegexOptions.Multiline | RegexOptions.IgnoreCase);

    /// <summary>
    /// Checks all references; returns true if the image is self-contained (no extents/parents in other files), so it
    /// can be opened from a single guarded stream.
    /// </summary>
    public static bool Check(string imagePath)
    {
        var ext = Path.GetExtension(imagePath).ToLowerInvariant();
        return ext switch
        {
            ".vmdk" => CheckVmdk(imagePath),
            ".vhd" => CheckVhd(imagePath),
            ".vhdx" or ".avhdx" => CheckVhdx(imagePath),
            ".vdi" => true,
            _ => false,
        };
    }

    /// <summary>"\\server\share" of a UNC path, or null.</summary>
    private static string? ShareOf(string path)
    {
        var p = path.Replace('/', '\\');
        if (!p.StartsWith(@"\\", StringComparison.Ordinal) || p.StartsWith(@"\\?\", StringComparison.Ordinal) || p.StartsWith(@"\\.\", StringComparison.Ordinal))
        {
            return null;
        }

        var parts = p[2..].Split('\\', 3);
        return parts.Length >= 2 ? @"\\" + parts[0] + @"\" + parts[1] : null;
    }

    /// <summary>Fails for network/device references, except to the share the image itself lives on.</summary>
    private static void Verify(string imagePath, string reference)
    {
        if (string.IsNullOrEmpty(reference) || !PathSafety.IsRemoteOrDevice(reference))
        {
            if (!string.IsNullOrEmpty(reference) && Path.IsPathRooted(reference) && !OperatingSystem.IsWindows()
                && (reference.StartsWith("/dev/", StringComparison.Ordinal) || reference.StartsWith("/proc/", StringComparison.Ordinal)
                    || reference.StartsWith("/sys/", StringComparison.Ordinal)))
            {
                throw new UnsafeReferenceException(reference, Loc.T("sec.device"));
            }

            return;
        }

        var own = ShareOf(Path.GetFullPath(imagePath));
        var target = ShareOf(reference);
        if (own != null && target != null && string.Equals(own, target, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        throw new UnsafeReferenceException(reference, Loc.T("sec.remote"));
    }

    // ------------------------------------------------------------------ VMDK

    private static bool CheckVmdk(string path)
    {
        using var fs = File.OpenRead(path);
        var head = new byte[512];
        var n = fs.ReadAtLeast(head, head.Length, throwOnEndOfStream: false);
        string? descriptor = null;
        if (n >= 4 && head.AsSpan(0, 4).SequenceEqual("KDMV"u8) && n >= 44)
        {
            // hosted sparse extent with embedded descriptor: offset/size in sectors
            var offset = BinaryPrimitives.ReadInt64LittleEndian(head.AsSpan(28)) * 512;
            var size = BinaryPrimitives.ReadInt64LittleEndian(head.AsSpan(36)) * 512;
            if (offset > 0 && size is > 0 and <= 1 << 20 && offset + size <= fs.Length)
            {
                var buf = new byte[size];
                fs.Position = offset;
                fs.ReadExactly(buf);
                descriptor = Encoding.UTF8.GetString(buf).TrimEnd('\0');
            }
        }
        else if (fs.Length <= 1 << 20)
        {
            var buf = new byte[fs.Length];
            fs.Position = 0;
            fs.ReadExactly(buf);
            var text = Encoding.UTF8.GetString(buf);
            if (text.Contains("createType", StringComparison.OrdinalIgnoreCase))
            {
                descriptor = text;
            }
        }

        if (descriptor == null)
        {
            // sparse extent without embedded descriptor or unknown content: let DiscUtils decide
            return n >= 4 && head.AsSpan(0, 4).SequenceEqual("KDMV"u8);
        }

        var selfContained = n >= 4 && head.AsSpan(0, 4).SequenceEqual("KDMV"u8);

        foreach (Match m in ExtentLine.Matches(descriptor))
        {
            var name = m.Groups[1].Value;
            Verify(path, name);
            if (!PathSafety.IsRemoteOrDevice(name))
            {
                // extents of the descriptor itself: they must stay in its folder
                PathSafety.Resolve(Path.GetDirectoryName(Path.GetFullPath(path))!, name, allowAbsolute: false);
            }
        }

        foreach (Match m in ParentHint.Matches(descriptor))
        {
            Verify(path, m.Groups[1].Value);
            selfContained = false;
        }

        return selfContained;
    }

    // ------------------------------------------------------------------ VHD

    private static bool CheckVhd(string path)
    {
        using var fs = File.OpenRead(path);
        if (fs.Length < 512)
        {
            return false;
        }

        var footer = new byte[512];
        fs.Position = fs.Length - 512;
        fs.ReadExactly(footer);
        if (!footer.AsSpan(0, 8).SequenceEqual("conectix"u8))
        {
            fs.Position = 0;
            fs.ReadExactly(footer);
            if (!footer.AsSpan(0, 8).SequenceEqual("conectix"u8))
            {
                return false;
            }
        }

        if (BinaryPrimitives.ReadUInt32BigEndian(footer.AsSpan(60)) != 4)
        {
            return true; // not a differencing disk
        }

        var dynOffset = (long)BinaryPrimitives.ReadUInt64BigEndian(footer.AsSpan(16));
        if (dynOffset <= 0 || dynOffset + 1024 > fs.Length)
        {
            return false;
        }

        var dyn = new byte[1024];
        fs.Position = dynOffset;
        fs.ReadExactly(dyn);
        for (var i = 0; i < 8; i++)
        {
            var e = dyn.AsSpan(576 + i * 24, 24);
            var code = Encoding.ASCII.GetString(e[..4]);
            var length = BinaryPrimitives.ReadInt32BigEndian(e[8..]);
            var offset = (long)BinaryPrimitives.ReadUInt64BigEndian(e[16..]);
            if (length is <= 0 or > 4096 || offset <= 0 || offset + length > fs.Length)
            {
                continue;
            }

            var data = new byte[length];
            fs.Position = offset;
            fs.ReadExactly(data);
            var text = code switch
            {
                "W2ru" or "W2ku" => Encoding.Unicode.GetString(data),
                "MacX" => Encoding.UTF8.GetString(data),
                "Wi2r" or "Wi2k" => Encoding.Latin1.GetString(data),
                _ => null,
            };
            if (text != null)
            {
                Verify(path, text.TrimEnd('\0'));
            }
        }

        return false;
    }

    // ------------------------------------------------------------------ VHDX

    private static readonly Guid MetadataRegion = new("8B7CA206-4790-4B9A-B8FE-575F050F886E");
    private static readonly Guid ParentLocatorItem = new("A8D35F2D-B30B-454D-ABF7-D3D84834AB0C");

    private static bool CheckVhdx(string path)
    {
        using var fs = File.OpenRead(path);
        var sig = new byte[8];
        if (fs.ReadAtLeast(sig, 8, throwOnEndOfStream: false) < 8 || !sig.AsSpan().SequenceEqual("vhdxfile"u8))
        {
            return false;
        }

        var selfContained = true;

        foreach (var tableOffset in new[] { 192L * 1024, 256L * 1024 })
        {
            if (tableOffset + 65536 > fs.Length)
            {
                continue;
            }

            var table = new byte[65536];
            fs.Position = tableOffset;
            fs.ReadExactly(table);
            if (!table.AsSpan(0, 4).SequenceEqual("regi"u8))
            {
                continue;
            }

            var count = Math.Min(BinaryPrimitives.ReadUInt32LittleEndian(table.AsSpan(8)), 2047u);
            for (var i = 0; i < count; i++)
            {
                var e = table.AsSpan(16 + i * 32, 32);
                if (new Guid(e[..16]) != MetadataRegion)
                {
                    continue;
                }

                var offset = (long)BinaryPrimitives.ReadUInt64LittleEndian(e[16..]);
                var length = BinaryPrimitives.ReadUInt32LittleEndian(e[24..]);
                if (offset > 0 && length is > 0 and <= 64 << 20 && offset + length <= fs.Length)
                {
                    var meta = new byte[length];
                    fs.Position = offset;
                    fs.ReadExactly(meta);
                    selfContained &= CheckVhdxMetadata(path, meta);
                }
            }

            return selfContained; // first valid region table is enough
        }

        return false;
    }

    /// <summary>Returns false if the metadata contains a parent locator (differencing disk).</summary>
    private static bool CheckVhdxMetadata(string path, byte[] meta)
    {
        if (meta.Length < 32 || !meta.AsSpan(0, 8).SequenceEqual("metadata"u8))
        {
            return true;
        }

        var selfContained = true;

        var count = Math.Min((int)BinaryPrimitives.ReadUInt16LittleEndian(meta.AsSpan(10)), 2047);
        for (var i = 0; i < count && 32 + (i + 1) * 32 <= meta.Length; i++)
        {
            var e = meta.AsSpan(32 + i * 32, 32);
            if (new Guid(e[..16]) != ParentLocatorItem)
            {
                continue;
            }

            var offset = (int)BinaryPrimitives.ReadUInt32LittleEndian(e[16..]);
            var length = (int)BinaryPrimitives.ReadUInt32LittleEndian(e[20..]);
            if (offset < 0 || length < 20 || offset + length > meta.Length)
            {
                continue;
            }

            selfContained = false;
            var loc = meta.AsSpan(offset, length);
            var pairs = BinaryPrimitives.ReadUInt16LittleEndian(loc[18..]);
            for (var k = 0; k < pairs && 20 + (k + 1) * 12 <= loc.Length; k++)
            {
                var kv = loc.Slice(20 + k * 12, 12);
                var keyOffset = (int)BinaryPrimitives.ReadUInt32LittleEndian(kv);
                var valueOffset = (int)BinaryPrimitives.ReadUInt32LittleEndian(kv[4..]);
                var keyLength = BinaryPrimitives.ReadUInt16LittleEndian(kv[8..]);
                var valueLength = BinaryPrimitives.ReadUInt16LittleEndian(kv[10..]);
                if (keyOffset < 0 || valueOffset < 0 || keyOffset + keyLength > loc.Length || valueOffset + valueLength > loc.Length)
                {
                    continue;
                }

                var key = Encoding.Unicode.GetString(loc.Slice(keyOffset, keyLength));
                if (key is "relative_path" or "volume_path" or "absolute_win32_path")
                {
                    Verify(path, Encoding.Unicode.GetString(loc.Slice(valueOffset, valueLength)));
                }
            }
        }

        return selfContained;
    }
}
