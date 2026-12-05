using System.Buffers;

namespace VirtualDiskInspector.Core.Crypto;

/// <summary>
/// Read-only, seekable plaintext view of a dm-crypt payload. Decrypts whole sectors on demand.
/// IVs are counted in 512-byte units (cryptsetup does not use iv_large_sectors for LUKS2).
/// </summary>
internal sealed class DecryptingStream : Stream
{
    private readonly Stream _base;
    private readonly ISectorCipher _cipher;
    private readonly long _offset;
    private readonly long _length;
    private readonly int _sectorSize;
    private readonly ulong _ivTweak;
    private long _position;

    public DecryptingStream(Stream baseStream, ISectorCipher cipher, long offset, long length, int sectorSize, ulong ivTweak)
    {
        _base = baseStream;
        _cipher = cipher;
        _offset = offset;
        _length = length >= 0 ? length : baseStream.Length - offset;
        _length -= _length % sectorSize;
        _sectorSize = sectorSize;
        _ivTweak = ivTweak;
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
        var first = _position / _sectorSize * _sectorSize;
        var end = Math.Min(_length, (_position + count + _sectorSize - 1) / _sectorSize * _sectorSize);
        var span = (int)(end - first);
        var tmp = ArrayPool<byte>.Shared.Rent(span);
        try
        {
            _base.Position = _offset + first;
            _base.ReadExactly(tmp, 0, span);
            for (var s = 0; s < span; s += _sectorSize)
            {
                _cipher.DecryptSector(tmp.AsSpan(s, _sectorSize), _ivTweak + (ulong)((first + s) / 512));
            }

            tmp.AsSpan((int)(_position - first), count).CopyTo(buffer);
            _position += count;
            return count;
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(tmp, clearArray: true);
        }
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
            _cipher.Dispose();
            _base.Dispose();
        }

        base.Dispose(disposing);
    }
}
