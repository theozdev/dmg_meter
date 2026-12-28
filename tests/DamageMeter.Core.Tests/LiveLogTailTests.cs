using System.Text;
using DamageMeter.Core;
using Xunit;

namespace DamageMeter.Core.Tests;

public sealed class LiveLogTailTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "DamageMeterTests", Guid.NewGuid().ToString("N"));
    private readonly string _path;

    public LiveLogTailTests()
    {
        Directory.CreateDirectory(_directory);
        _path = Path.Combine(_directory, "game.txt");
    }

    [Fact]
    public void StartsAtEndAndEmitsOnlyCompleteNewLinesOnce()
    {
        File.WriteAllText(_path, "old entry\n");
        var tail = new LiveLogTail(_path, startAtEnd: true);
        var initial = tail.Poll();
        Assert.True(initial.IsAvailable);
        Assert.True(initial.NewGeneration);
        Assert.Empty(initial.Lines);

        Append(Encoding.UTF8.GetBytes("first new\npartial"));
        Assert.Equal(["first new"], tail.Poll().Lines);
        Assert.Empty(tail.Poll().Lines);
        Append(Encoding.UTF8.GetBytes(" line\r\nnext\n"));
        Assert.Equal(["partial line", "next"], tail.Poll().Lines);
        Assert.Empty(tail.Poll().Lines);
    }

    [Fact]
    public void DoesNotEmitTheRemainderOfAnOldPartialLineAtAttach()
    {
        File.WriteAllText(_path, "old incomplete");
        var tail = new LiveLogTail(_path, startAtEnd: true);
        tail.Poll();
        Append(Encoding.UTF8.GetBytes(" suffix\nnew entry\n"));
        Assert.Equal(["new entry"], tail.Poll().Lines);
    }

    [Fact]
    public void HandlesSplitUtf8CharactersAndSharedWriter()
    {
        File.WriteAllText(_path, "header\n");
        var tail = new LiveLogTail(_path, startAtEnd: true);
        tail.Poll();
        var bytes = Encoding.UTF8.GetBytes("Caldari » target\n");
        int split = Array.IndexOf(bytes, (byte)0xC2) + 1;
        using var writer = new FileStream(_path, FileMode.Append, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete);
        writer.Write(bytes.AsSpan(0, split)); writer.Flush();
        Assert.Empty(tail.Poll().Lines);
        writer.Write(bytes.AsSpan(split)); writer.Flush();
        Assert.Equal(["Caldari » target"], tail.Poll().Lines);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ReadsUtf16WithBomEvenWhenBytesArriveInOddChunks(bool bigEndian)
    {
        var encoding = new UnicodeEncoding(bigEndian, byteOrderMark: true);
        File.WriteAllBytes(_path, encoding.GetPreamble().Concat(encoding.GetBytes("header\r\n")).ToArray());
        var tail = new LiveLogTail(_path, startAtEnd: true);
        tail.Poll();
        var bytes = encoding.GetBytes("new » line\r\n");
        Append(bytes[..3]);
        Assert.Empty(tail.Poll().Lines);
        Append(bytes[3..]);
        Assert.Equal(["new » line"], tail.Poll().Lines);
    }

    [Fact]
    public void DetectsTruncationAndReplaysNewFileFromItsStart()
    {
        File.WriteAllText(_path, "original long content\n");
        var tail = new LiveLogTail(_path, startAtEnd: true);
        tail.Poll();
        File.WriteAllText(_path, "new\n");
        var batch = tail.Poll();
        Assert.True(batch.NewGeneration);
        Assert.Equal(["new"], batch.Lines);
        Assert.Empty(tail.Poll().Lines);
    }

    [Fact]
    public void DetectsAnInPlaceRewriteThatRegrowsPastTheOldOffset()
    {
        File.WriteAllText(_path, "original long content\n");
        var tail = new LiveLogTail(_path, startAtEnd: true);
        tail.Poll();
        File.WriteAllText(_path, "replacement content longer than before\n");
        var batch = tail.Poll();
        Assert.True(batch.NewGeneration);
        Assert.Equal(["replacement content longer than before"], batch.Lines);
    }

    [Fact]
    public void DropsOversizedPartialLinesWithoutEmittingTheirSuffix()
    {
        File.WriteAllText(_path, "header\n");
        var tail = new LiveLogTail(_path, startAtEnd: true);
        tail.Poll();
        Append(Encoding.UTF8.GetBytes(new string('x', 256 * 1024 + 1)));
        var oversized = tail.Poll();
        Assert.Equal(1, oversized.DroppedLines);
        Assert.Empty(oversized.Lines);
        Append(Encoding.UTF8.GetBytes("suffix\nvalid\n"));
        var next = tail.Poll();
        Assert.Equal(["valid"], next.Lines);
        Assert.Equal(0, next.DroppedLines);
    }

    [Fact]
    public void ReadsLargeBacklogsInBatchesWithoutDuplicatingOrLosingLines()
    {
        string line = new('x', 2000);
        File.WriteAllText(_path, string.Concat(Enumerable.Repeat(line + "\n", 600)));
        var tail = new LiveLogTail(_path, startAtEnd: false);
        var first = tail.Poll();
        var second = tail.Poll();
        Assert.True(first.HasMore);
        Assert.False(second.HasMore);
        Assert.Equal(600, first.Lines.Count + second.Lines.Count);
        Assert.All(first.Lines.Concat(second.Lines), item => Assert.Equal(line, item));
        Assert.Empty(tail.Poll().Lines);
    }

    [Fact]
    public void DetectsSamePathReplacementEvenWhenPrefixMatches()
    {
        File.WriteAllText(_path, "header\n");
        var tail = new LiveLogTail(_path, startAtEnd: true);
        tail.Poll();
        var replacement = Path.Combine(_directory, "replacement.txt");
        File.WriteAllText(replacement, "header\nnew entry\n");
        File.Move(replacement, _path, overwrite: true);
        var batch = tail.Poll();
        Assert.True(batch.NewGeneration);
        Assert.Equal(["header", "new entry"], batch.Lines);
    }

    [Fact]
    public void ReportsMissingFileAndRecoversWhenItReappears()
    {
        File.WriteAllText(_path, "header\n");
        var tail = new LiveLogTail(_path, startAtEnd: true);
        tail.Poll();
        File.Delete(_path);
        Assert.False(tail.Poll().IsAvailable);
        File.WriteAllText(_path, "new session\n");
        var batch = tail.Poll();
        Assert.True(batch.IsAvailable);
        Assert.True(batch.NewGeneration);
        Assert.Equal(["new session"], batch.Lines);
    }

    private void Append(byte[] bytes)
    {
        using var stream = new FileStream(_path, FileMode.Append, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete);
        stream.Write(bytes);
    }

    public void Dispose() => Directory.Delete(_directory, recursive: true);
}
