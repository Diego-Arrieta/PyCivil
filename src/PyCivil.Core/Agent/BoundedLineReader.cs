using System.Text;

namespace PyCivil.Core.Agent;

/// <summary>
/// Reads newline-delimited lines from a <see cref="TextReader"/> with a strict character cap
/// so oversized requests are refused without buffering unbounded memory.
/// </summary>
public sealed class BoundedLineReader
{
    /// <summary>Default maximum line length in characters (16 Mi chars).</summary>
    public const int DefaultMaxLineChars = 16 * 1024 * 1024;

    private readonly TextReader _reader;
    private readonly int _maxChars;
    private bool _pendingLineFeed;

    /// <summary>
    /// Initializes a new instance of <see cref="BoundedLineReader"/>.
    /// </summary>
    /// <param name="reader">Underlying text reader.</param>
    /// <param name="maxChars">Maximum allowed characters per line before throwing <see cref="InvalidDataException"/>.</param>
    public BoundedLineReader(TextReader reader, int maxChars = DefaultMaxLineChars)
    {
        _reader = reader ?? throw new ArgumentNullException(nameof(reader));
        if (maxChars < 1)
            throw new ArgumentOutOfRangeException(nameof(maxChars), "Maximum line length must be positive.");
        _maxChars = maxChars;
    }

    /// <summary>
    /// Reads the next line synchronously, returning <see langword="null"/> at EOF.
    /// Throws <see cref="InvalidDataException"/> and drains the remainder if the line exceeds the limit.
    /// </summary>
    public string? ReadLine()
    {
        var sb = new StringBuilder();
        bool sawAny = false;
        bool oversized = false;

        while (true)
        {
            int next = _reader.Read();
            if (next < 0)
            {
                if (oversized)
                    throw new InvalidDataException($"Request line exceeded maximum length of {_maxChars} characters.");
                return sawAny ? sb.ToString() : null;
            }

            char ch = (char)next;
            if (_pendingLineFeed)
            {
                _pendingLineFeed = false;
                if (ch == '\n')
                    continue;
            }

            sawAny = true;
            if (ch == '\r')
            {
                _pendingLineFeed = true;
                break;
            }

            if (ch == '\n')
                break;

            if (!oversized)
            {
                if (sb.Length >= _maxChars)
                {
                    oversized = true;
                    sb.Clear();
                }
                else
                {
                    sb.Append(ch);
                }
            }
        }

        if (oversized)
            throw new InvalidDataException($"Request line exceeded maximum length of {_maxChars} characters.");

        return sb.ToString();
    }

    /// <summary>
    /// Reads the next line asynchronously, returning <see langword="null"/> at EOF.
    /// Throws <see cref="InvalidDataException"/> and drains the remainder if the line exceeds the limit.
    /// </summary>
    /// <param name="cancellationToken">Token used to cancel waiting for input.</param>
    public async Task<string?> ReadLineAsync(CancellationToken cancellationToken = default)
    {
        var sb = new StringBuilder();
        char[] one = new char[1];
        bool sawAny = false;
        bool oversized = false;

        while (true)
        {
            int read = await _reader.ReadAsync(one.AsMemory(0, 1), cancellationToken).ConfigureAwait(false);
            if (read == 0)
            {
                if (oversized)
                    throw new InvalidDataException($"Request line exceeded maximum length of {_maxChars} characters.");
                return sawAny ? sb.ToString() : null;
            }

            char ch = one[0];
            if (_pendingLineFeed)
            {
                _pendingLineFeed = false;
                if (ch == '\n')
                    continue;
            }

            sawAny = true;
            if (ch == '\r')
            {
                _pendingLineFeed = true;
                break;
            }

            if (ch == '\n')
                break;

            if (!oversized)
            {
                if (sb.Length >= _maxChars)
                {
                    oversized = true;
                    sb.Clear();
                }
                else
                {
                    sb.Append(ch);
                }
            }
        }

        if (oversized)
            throw new InvalidDataException($"Request line exceeded maximum length of {_maxChars} characters.");

        return sb.ToString();
    }
}
