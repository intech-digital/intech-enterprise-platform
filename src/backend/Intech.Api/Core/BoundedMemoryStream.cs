namespace Intech.Api.Core;

public sealed class BoundedMemoryStream(long limit) : MemoryStream
{
    private void Check(int count) { if (Position + count > limit) throw new IOException("Object exceeds its validated size."); }
    public override void Write(byte[] buffer, int offset, int count) { Check(count); base.Write(buffer, offset, count); }
    public override void Write(ReadOnlySpan<byte> buffer) { Check(buffer.Length); base.Write(buffer); }
    public override Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) { Check(count); return base.WriteAsync(buffer, offset, count, cancellationToken); }
    public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default) { Check(buffer.Length); return base.WriteAsync(buffer, cancellationToken); }
}
