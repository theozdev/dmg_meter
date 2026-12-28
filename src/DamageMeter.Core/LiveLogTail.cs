using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace DamageMeter.Core;

public sealed record LiveLogBatch(bool IsAvailable, bool NewGeneration, IReadOnlyList<string> Lines, int DroppedLines, bool HasMore, CharacterLog? Header = null);

/// <summary>Reads appended complete lines from one file. Call Poll sequentially from a worker.</summary>
public sealed class LiveLogTail
{
    private const int MaxReadBytes = 1024 * 1024;
    private const int MaxLineBytes = 256 * 1024;
    private readonly string _path;
    private readonly bool _startAtEnd;
    private FileIdentity? _identity;
    private Encoding? _encoding;
    private int _width;
    private int _preambleLength;
    private long _offset;
    private byte[] _anchor = [];
    private byte[] _pending = [];
    private bool _skipUntilNewline;

    public LiveLogTail(string path, bool startAtEnd)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        _path = Path.GetFullPath(path);
        _startAtEnd = startAtEnd;
    }

    public LiveLogBatch Poll()
    {
        FileStream stream;
        try
        {
            stream = new FileStream(_path, FileMode.Open, FileAccess.Read,
                FileShare.ReadWrite | FileShare.Delete, 4096, FileOptions.SequentialScan);
        }
        catch (FileNotFoundException) { return new(false, false, [], 0, false); }
        catch (DirectoryNotFoundException) { return new(false, false, [], 0, false); }

        using (stream)
        {
            var identity = GetIdentity(stream);
            var first = _identity is null;
            var changed = first || _identity != identity || _offset > stream.Length || !AnchorMatches(stream);
            CharacterLog? header = null;
            if (changed)
            {
                var detected = DetectEncoding(stream);
                // Wait for enough bytes to identify a possible BOM before attaching.
                if (detected is null) return new(false, false, [], 0, false);
                (_encoding, _width, _preambleLength) = detected.Value;
                header = GameLogCatalog.ReadHeader(stream, _path);
                _identity = identity;
                _pending = [];
                _skipUntilNewline = false;
                _offset = _preambleLength;
                if (first && _startAtEnd)
                {
                    _offset = stream.Length;
                    if (_width == 2 && (_offset - _preambleLength) % 2 != 0) _offset--;
                    _skipUntilNewline = stream.Length > _preambleLength && !EndsWithNewline(stream, _offset);
                    if (_offset != stream.Length) _skipUntilNewline = true;
                }
                _anchor = ReadAnchor(stream, _offset);
            }

            var available = Math.Max(0, stream.Length - _offset);
            var count = (int)Math.Min(available, MaxReadBytes);
            var data = new byte[_pending.Length + count];
            _pending.CopyTo(data, 0);
            stream.Position = _offset;
            var read = 0;
            while (read < count)
            {
                var n = stream.Read(data, _pending.Length + read, count - read);
                if (n == 0) break;
                read += n;
            }
            _offset += read;
            var length = _pending.Length + read;
            var start = 0;
            var lines = new List<string>();
            var dropped = 0;
            for (var i = 0; i + _width <= length; i += _width)
            {
                if (!IsNewline(data, i)) continue;
                var lineLength = i - start;
                if (!_skipUntilNewline && lineLength <= MaxLineBytes)
                {
                    try { lines.Add(_encoding!.GetString(data, start, lineLength).TrimEnd('\r').TrimStart('\uFEFF')); }
                    catch (DecoderFallbackException) { dropped++; }
                }
                else if (!_skipUntilNewline) dropped++;
                _skipUntilNewline = false;
                start = i + _width;
            }

            var remaining = length - start;
            if (remaining > MaxLineBytes)
            {
                if (!_skipUntilNewline) dropped++;
                _skipUntilNewline = true;
                // Keep one unpaired UTF-16 byte so subsequent code units remain aligned.
                remaining %= _width;
                start = length - remaining;
            }
            _pending = data.AsSpan(start, remaining).ToArray();
            _anchor = ReadAnchor(stream, _offset);
            return new(true, changed, lines, dropped, _offset < stream.Length, header);
        }
    }

    private bool IsNewline(byte[] bytes, int index) => _width == 1 ? bytes[index] == 10
        : _encoding!.CodePage == Encoding.Unicode.CodePage
            ? bytes[index] == 10 && bytes[index + 1] == 0
            : bytes[index] == 0 && bytes[index + 1] == 10;

    private bool EndsWithNewline(FileStream stream, long end)
    {
        if (end - _preambleLength < _width) return false;
        var bytes = new byte[_width];
        stream.Position = end - _width;
        return stream.Read(bytes, 0, bytes.Length) == bytes.Length && IsNewline(bytes, 0);
    }

    private bool AnchorMatches(FileStream stream) => _identity is null || _anchor.AsSpan().SequenceEqual(ReadAnchor(stream, _offset));

    private static byte[] ReadAnchor(FileStream stream, long offset)
    {
        var count = (int)Math.Min(64, offset);
        var bytes = new byte[count];
        stream.Position = offset - count;
        stream.ReadExactly(bytes);
        return bytes;
    }

    private static (Encoding Encoding, int Width, int Preamble)? DetectEncoding(FileStream stream)
    {
        Span<byte> prefix = stackalloc byte[3];
        stream.Position = 0;
        var count = stream.Read(prefix);
        if (count == 0 || (prefix[0] == 0xEF && count < 3) || (prefix[0] is 0xFE or 0xFF && count < 2)) return null;
        if (count >= 2 && prefix[0] == 0xFF && prefix[1] == 0xFE) return (new UnicodeEncoding(false, false, true), 2, 2);
        if (count >= 2 && prefix[0] == 0xFE && prefix[1] == 0xFF) return (new UnicodeEncoding(true, false, true), 2, 2);
        return (new UTF8Encoding(false, true), 1,
            count >= 3 && prefix[0] == 0xEF && prefix[1] == 0xBB && prefix[2] == 0xBF ? 3 : 0);
    }

    private readonly record struct FileIdentity(uint Volume, ulong Index, long Creation);

    private static FileIdentity GetIdentity(FileStream stream)
    {
        if (!OperatingSystem.IsWindows())
            return new(0, 0, File.GetCreationTimeUtc(stream.Name).Ticks);
        if (!GetFileInformationByHandle(stream.SafeFileHandle, out var info))
            throw new IOException("Could not identify the game log file.", Marshal.GetExceptionForHR(Marshal.GetHRForLastWin32Error()));
        var index = ((ulong)info.FileIndexHigh << 32) | info.FileIndexLow;
        var created = ((long)info.CreationTime.dwHighDateTime << 32) | (uint)info.CreationTime.dwLowDateTime;
        return new(info.VolumeSerialNumber, index, created);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct FileInformation
    {
        public uint FileAttributes;
        public FILETIME CreationTime, LastAccessTime, LastWriteTime;
        public uint VolumeSerialNumber, FileSizeHigh, FileSizeLow, NumberOfLinks, FileIndexHigh, FileIndexLow;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetFileInformationByHandle(SafeFileHandle handle, out FileInformation information);
}
