namespace VirtualDiskInspector.Core;

/// <summary>
/// Read-only stream wrapper that serialises every access on a shared lock.
/// DiscUtils objects are not thread-safe, and all streams of one image share the same backing file.
/// </summary>
internal sealed class LockedStream(Stream inner, object sync, bool ownPosition = false, Security.Watchdog? guard = null) : Stream
{
    // With ownPosition the wrapper keeps its own read position, for inner streams that are shared
    // with other readers (e.g. a disk's content stream, also used by the volume manager).
    private long _position;

    public override bool CanRead => true;

    public override bool CanSeek => inner.CanSeek;

    public override bool CanWrite => false;

    public override long Length
    {
        get { lock (sync) return inner.Length; }
    }

    public override long Position
    {
        get
        {
            if (ownPosition) return _position;
            lock (sync) return inner.Position;
        }

        set
        {
            if (ownPosition)
            {
                _position = value;
                return;
            }

            lock (sync) inner.Position = value;
        }
    }

    public override int Read(byte[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));

    public override int Read(Span<byte> buffer)
    {
        if (guard != null)
        {
            // file content of a parsed file system: the read runs through the watchdog (endless loops in parsers)
            var len = buffer.Length;
            var tmp = System.Buffers.ArrayPool<byte>.Shared.Rent(len);
            try
            {
                // the lock stays with the caller: if the parser hangs, the abandoned worker must not hold it forever
                int n;
                lock (sync)
                {
                    n = guard.Run(() => ReadUnlocked(tmp.AsSpan(0, len)));
                }

                tmp.AsSpan(0, n).CopyTo(buffer);
                return n;
            }
            finally
            {
                System.Buffers.ArrayPool<byte>.Shared.Return(tmp);
            }
        }

        return ReadCore(buffer);
    }

    private int ReadCore(Span<byte> buffer)
    {
        lock (sync)
        {
            return ReadUnlocked(buffer);
        }
    }

    private int ReadUnlocked(Span<byte> buffer)
    {
        if (!ownPosition)
        {
            return inner.Read(buffer);
        }

        inner.Position = _position;
        var n = inner.Read(buffer);
        _position += n;
        return n;
    }

    public override long Seek(long offset, SeekOrigin origin)
    {
        if (ownPosition)
        {
            return _position = origin switch
            {
                SeekOrigin.Begin => offset,
                SeekOrigin.Current => _position + offset,
                _ => Length + offset,
            };
        }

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
