using VirtualDiskInspector.Core.Localization;

namespace VirtualDiskInspector.Core.Security;

/// <summary>
/// Read-only pass-through for container files that stops endless loops on truncated images: DiscUtils' readers loop
/// "until the block is complete" and do not advance when the file ends early (VHDX/VMDK data blocks behind EOF), so
/// they would spin forever. After many consecutive zero-byte reads in a row the stream fails instead.
/// </summary>
public sealed class EofGuardStream(Stream inner, bool ownsInner = false) : Stream
{
    private const int MaxZeroReads = 64;
    private int _zeroReads;

    public override bool CanRead => true;

    public override bool CanSeek => inner.CanSeek;

    public override bool CanWrite => false;

    public override long Length => inner.Length;

    public override long Position
    {
        get => inner.Position;
        set => inner.Position = value;
    }

    public override int Read(byte[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));

    public override int Read(Span<byte> buffer)
    {
        var n = inner.Read(buffer);
        if (n > 0 || buffer.Length == 0)
        {
            _zeroReads = 0;
        }
        else if (++_zeroReads > MaxZeroReads)
        {
            _zeroReads = 0;
            throw new EndOfStreamException(Loc.T("sec.truncated"));
        }

        return n;
    }

    public override long Seek(long offset, SeekOrigin origin) => inner.Seek(offset, origin);

    public override void Flush()
    {
    }

    public override void SetLength(long value) => throw new NotSupportedException();

    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

    protected override void Dispose(bool disposing)
    {
        if (disposing && ownsInner)
        {
            inner.Dispose();
        }

        base.Dispose(disposing);
    }
}
