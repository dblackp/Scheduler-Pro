// Log-normal duration model and probability-of-overrun calculation.
//
// Given the arithmetic mean and variance of observed task durations, fit a
// log-normal distribution and return P(X > threshold) for a new draw X.
//
// Why log-normal: durations are non-negative and skewed right (occasional
// big overruns). The log-normal is the standard model in queueing and
// software-effort literature for time-to-finish data.
// Reference: Limpert, E., Stahel, W. A., Abbt, M. (2001). Log-normal
// distributions across the sciences. BioScience 51(5), 341-352.

public static class LogNormalRisk
{
    // Returns P(X > threshold) for X ~ LogNormal(mu, sigma^2) fitted from
    // the arithmetic-space (mean, variance) using the moment-matching
    // identities:
    //   sigma^2 = ln(1 + variance / mean^2)
    //   mu      = ln(mean) - sigma^2 / 2
    // and the closed form
    //   P(X > t) = 1 - CDF((ln(t) - mu) / sigma)
    //
    // Edge cases:
    //   - mean <= 0: not a valid log-normal location. Return 0 (we cannot
    //     model risk from a non-positive central estimate).
    //   - variance <= 0 or sigma collapses to 0: degenerate distribution
    //     concentrated at the mean. Return 1 if threshold < mean, else 0.
    //   - threshold <= 0: a positive random draw always exceeds 0. Return 1.
    public static double ProbabilityExceeds(double mean, double variance, double threshold)
    {
        if (double.IsNaN(mean) || double.IsNaN(variance) || double.IsNaN(threshold))
            return double.NaN;

        if (mean <= 0) return 0.0;
        if (threshold <= 0) return 1.0;

        if (variance <= 0)
            return threshold < mean ? 1.0 : 0.0;

        var sigmaSquared = Math.Log(1.0 + variance / (mean * mean));
        if (sigmaSquared <= 0)
            return threshold < mean ? 1.0 : 0.0;

        var sigma = Math.Sqrt(sigmaSquared);
        var mu = Math.Log(mean) - 0.5 * sigmaSquared;
        var z = (Math.Log(threshold) - mu) / sigma;

        return 1.0 - NormalDistribution.Cdf(z);
    }
}
