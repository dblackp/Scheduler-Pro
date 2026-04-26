
public sealed record ScoreWeights(double Alpha, double Beta, double Gamma, double Delta, double Epsilon)
{
    public static ScoreWeights CreateNormalized(double alpha, double beta, double gamma, double delta, double epsilon)
    {
        var sum = alpha + beta + gamma + delta + epsilon;
        if (sum <= 0)
        {
            throw new ArgumentException("At least one weight must be positive.");
        }

        return new ScoreWeights(alpha / sum, beta / sum, gamma / sum, delta / sum, epsilon / sum);
    }
}
