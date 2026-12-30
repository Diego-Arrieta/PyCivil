using System.Text;

namespace PyCivil.Runtime.IronPython;

/// <summary>
/// UTF-8 write-only stream that buffers captured text and optionally forwards chunks in real time.
/// </summary>
internal sealed class CallbackTextStream : Stream
{
    private static readonly Encoding Utf8NoBom = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);

    private readonly object _sync = new();
    private readonly StringBuilder _buffer = new();
    private readonly Decoder _decoder = Utf8NoBom.GetDecoder();
    private readonly Action<string>? _callback;

    public CallbackTextStream(Action<string>? callback = null)
    {
        _callback = callback;
    }

    public override bool CanRead => false;
    public override bool CanSeek => false;
    public override bool CanWrite => true;
    public override long Length => 0;

    public override long Position
    {
        get => 0;
        set => throw new NotSupportedException();
    }

    public string GetText()
    {
        lock (_sync)
        {
            return _buffer.ToString();
        }
    }

    public override void Flush()
    {
        // Chunks are already decoded and forwarded on Write.
    }

    public override void Write(byte[] buffer, int offset, int count)
    {
        if (count <= 0)
            return;

        string chunk;
        lock (_sync)
        {
            int charCount = _decoder.GetCharCount(buffer, offset, count, flush: false);
            if (charCount == 0)
                return;

            char[] chars = new char[charCount];
            int decoded = _decoder.GetChars(buffer, offset, count, chars, 0, flush: false);
            if (decoded == 0)
                return;

            chunk = new string(chars, 0, decoded);
            _buffer.Append(chunk);
        }

        _callback?.Invoke(chunk);
    }

    public void AppendLine(string text)
    {
        string chunk = text + Environment.NewLine;
        lock (_sync)
        {
            _buffer.Append(chunk);
        }

        _callback?.Invoke(chunk);
    }

    public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
    public override void SetLength(long value) => throw new NotSupportedException();
}
