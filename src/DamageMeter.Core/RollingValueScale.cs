namespace DamageMeter.Core;

public enum ValueScaleMethod
{
    MedianAndMaximum,
    ProportionOfMaximum
}

/// <summary>A value's reference at the time it entered a display queue.</summary>
public sealed record ValueScaleSnapshot(decimal? Median, decimal? Maximum,
    int SampleCount, int MinimumSamples, double Level)
{
    public bool IsCalibrated => SampleCount >= MinimumSamples;
}

/// <summary>Scales nonnegative values against a bounded recent median and maximum.</summary>
public sealed class RollingValueScale
{
    public const int DefaultSampleSize = 30;
    public const int DefaultMinimumSamples = 5;
    private readonly int _sampleSize;
    private readonly int _minimumSamples;
    private readonly ValueScaleMethod _method;
    private readonly Queue<decimal> _values = new();

    public RollingValueScale(int sampleSize = DefaultSampleSize, int? minimumSamples = null,
        ValueScaleMethod method = ValueScaleMethod.MedianAndMaximum)
    {
        if (sampleSize <= 0) throw new ArgumentOutOfRangeException(nameof(sampleSize));
        if (minimumSamples is <= 0 || minimumSamples > sampleSize)
            throw new ArgumentOutOfRangeException(nameof(minimumSamples));
        if (!Enum.IsDefined(method)) throw new ArgumentOutOfRangeException(nameof(method));
        _sampleSize = sampleSize;
        _minimumSamples = minimumSamples ?? Math.Min(DefaultMinimumSamples, sampleSize);
        _method = method;
    }

    public ValueScaleSnapshot Observe(decimal value)
    {
        if (value < 0) throw new ArgumentOutOfRangeException(nameof(value));
        _values.Enqueue(value);
        if (_values.Count > _sampleSize) _values.Dequeue();
        return CreateSnapshot(value);
    }

    // A miss reports the current reference without changing it.
    public ValueScaleSnapshot Snapshot() => CreateSnapshot(null);
    public void Reset() => _values.Clear();

    private ValueScaleSnapshot CreateSnapshot(decimal? value)
    {
        var sorted = _values.Order().ToArray();
        if (sorted.Length == 0) return new(null, null, 0, _minimumSamples, 0);
        var middle = sorted.Length / 2;
        var median = sorted.Length % 2 == 0
            ? sorted[middle - 1] + (sorted[middle] - sorted[middle - 1]) / 2m
            : sorted[middle];
        var maximum = sorted[^1];
        double level = 0;
        if (value is decimal amount && amount > 0)
        {
            if (_method == ValueScaleMethod.ProportionOfMaximum) level = (double)(amount / maximum);
            else if (median == 0) level = 1;
            else if (amount <= median) level = (double)(amount / median) / 2;
            else level = 0.5 + (double)((amount - median) / (maximum - median)) / 2;
        }
        return new(median, maximum, sorted.Length, _minimumSamples, level);
    }
}
