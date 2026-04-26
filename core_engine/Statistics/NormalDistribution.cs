// Standard-normal probability density and cumulative distribution.
// Reference: Abramowitz, M., & Stegun, I. A. (1964). Handbook of
// Mathematical Functions, §26.2.17. Maximum absolute error of the
// CDF approximation is 7.5e-8 over the entire real line.
//
// Hand-rolled to comply with project requirements §8 and §10
// (no external library implementing the algorithm).

public static class NormalDistribution
{
    private const double InvSqrt2Pi = 0.39894228040143267793994605993438;

    private const double P  = 0.2316419;
    private const double B1 = 0.319381530;
    private const double B2 = -0.356563782;
    private const double B3 = 1.781477937;
    private const double B4 = -1.821255978;
    private const double B5 = 1.330274429;

    // Standard-normal probability density function.
    //   phi(z) = (1 / sqrt(2 pi)) * exp(-z^2 / 2)
    public static double Phi(double z)
        => InvSqrt2Pi * Math.Exp(-0.5 * z * z);

    // Standard-normal cumulative distribution function.
    //   CDF(z) = P(Z <= z) for Z ~ N(0, 1)
    // For z >= 0 the polynomial in k = 1 / (1 + P |z|) directly approximates
    // the upper-tail integral; for z < 0 we use the symmetry CDF(z) = 1 - CDF(-z).
    public static double Cdf(double z)
    {
        if (double.IsNaN(z)) return double.NaN;
        if (double.IsPositiveInfinity(z)) return 1.0;
        if (double.IsNegativeInfinity(z)) return 0.0;

        var absZ = Math.Abs(z);
        var k = 1.0 / (1.0 + P * absZ);
        var poly = k * (B1 + k * (B2 + k * (B3 + k * (B4 + k * B5))));
        var upperTail = Phi(absZ) * poly;

        return z >= 0 ? 1.0 - upperTail : upperTail;
    }
}
