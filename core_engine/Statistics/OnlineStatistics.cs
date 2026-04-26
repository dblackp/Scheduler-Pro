// Welford's online algorithm for the running mean and sample variance.
// Reference: Welford, B. P. (1962). Note on a method for calculating
// corrected sums of squares and products. Technometrics 4(3), 419-420.
// Knuth, D. E. The Art of Computer Programming, vol. 2, §4.2.2.
//
// Numerically stable: avoids the catastrophic cancellation that occurs
// when subtracting two near-equal sums of squares in the naive formula.

public sealed class OnlineStatistics
{
    private long _n;
    private double _mean;
    private double _m2;

    public OnlineStatistics() { }

    public OnlineStatistics(long sampleCount, double mean, double m2)
    {
        if (sampleCount < 0) throw new ArgumentOutOfRangeException(nameof(sampleCount));
        if (m2 < 0) throw new ArgumentOutOfRangeException(nameof(m2));
        _n = sampleCount;
        _mean = mean;
        _m2 = m2;
    }

    public long SampleCount => _n;

    public double Mean => _n == 0 ? 0.0 : _mean;

    // Sum of squared deviations from the mean. Persisted alongside the mean
    // so the accumulator can be rehydrated from disk without losing state.
    public double M2 => _m2;

    // Sample variance (Bessel-corrected, divisor n - 1). Returns 0 when
    // fewer than two samples have been observed, since variance is not
    // defined in that regime.
    public double SampleVariance => _n < 2 ? 0.0 : _m2 / (_n - 1);

    public double SampleStandardDeviation => Math.Sqrt(SampleVariance);

    public void Update(double x)
    {
        _n++;
        var delta = x - _mean;
        _mean += delta / _n;
        var delta2 = x - _mean;
        _m2 += delta * delta2;
    }
}
