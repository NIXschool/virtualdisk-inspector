namespace VirtualDiskInspector.Core;

/// <summary>
/// Read-only stream wrapper that serialises every access on a shared lock.
/// DiscUtils objects are not thread-safe, and all streams of one image share the same backing file.
/// </summary>
internal sealed class LockedStream(Stream inner, object sync) : Stream
{
    public override bool CanRead => true;

    public override bool CanSeek => inner.CanSeek;

    public override bool CanWrite => false;

    public override long Length
    {
        get { lock (sync) return inner.Length; }
    }

    public override long Position
    {
        get { lock (sync) return inner.Position; }
        set { lock (sync) inner.Position = value; }
    }

    public override int Read(byte[] buffer, int offset, int count)
    {
        lock (sync)
        {
            return inner.Read(buffer, offset, count);
        }
    }

    public override int Read(Span<byte> buffer)
    {
        lock (sync)
        {
            return inner.Read(buffer);
        }
    }

    public override long Seek(long offset, SeekOrigin origin)
    {
        lock (sync)
        {
            return inner.Seek(offset, origin);
        }
    }

    public override void Flush()
    {
    }

    public override void SetLength(long value) => throw new NotSupportedException();

    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            lock (sync)
            {
                inner.Dispose();
            }
        }

        base.Dispose(disposing);
    }
}
