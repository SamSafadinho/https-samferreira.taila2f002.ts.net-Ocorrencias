namespace CopomMulher.Web.Services;

public static class InterventionMetrics
{
    public static double ReversalRate(int reversed, int notReversed)
    {
        var denominator = reversed + notReversed;
        return denominator == 0 ? 0 : reversed * 100d / denominator;
    }
}
