using System.Text;

namespace RoboControl.Core.Protocol;

/// <summary>
/// Reassembles newline-delimited ASCII lines from arbitrary serial byte chunks,
/// safely handling split lines, multiple lines per chunk, CRLF, and garbage bytes.
/// </summary>
public sealed class LineAssembler
{
    private readonly StringBuilder _buffer = new();
    private readonly int _maxLineLength;

    public LineAssembler(int maxLineLength = 512)
    {
        if (maxLineLength <= 0)
            throw new ArgumentOutOfRangeException(nameof(maxLineLength));
        _maxLineLength = maxLineLength;
    }

    public IReadOnlyList<string> Append(byte[] bytes, int count)
    {
        if (bytes is null)
            throw new ArgumentNullException(nameof(bytes));
        if (count < 0 || count > bytes.Length)
            throw new ArgumentOutOfRangeException(nameof(count));
        return Append(bytes.AsSpan(0, count));
    }

    public IReadOnlyList<string> Append(ReadOnlySpan<byte> chunk)
    {
        var completed = new List<string>();

        foreach (byte b in chunk)
        {
            if (b == (byte)'\n')
            {
                string line = _buffer.ToString().Trim();
                _buffer.Clear();
                if (!string.IsNullOrEmpty(line))
                    completed.Add(line);
                continue;
            }

            if (b == (byte)'\r')
                continue;

            // Keep printable ASCII characters only; ignore serial connection noise / control bytes.
            if (b is >= 0x20 and <= 0x7E)
            {
                if (_buffer.Length < _maxLineLength)
                    _buffer.Append((char)b);
            }
        }

        return completed;
    }

    public void Reset() => _buffer.Clear();
}
