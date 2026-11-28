using ScamGraph.Api.Infrastructure.Ai;
using Xunit;

namespace ScamGraph.UnitTests;

public sealed class VectorSearchParityTests
{
    [Fact]
    public void CosineSimilarity_Matches_Known_Analytical_Values_Within_Tolerance()
    {
        // Identical vectors -> cosine similarity = 1.0 (distance = 0.0)
        float[] a = [0.6f, 0.8f, 0.0f, 0.0f];
        Assert.Equal(1.0, VectorSearchService.ComputeCosineSimilarity(a, a), precision: 6);

        // Orthogonal vectors -> cosine similarity = 0.0 (distance = 1.0)
        float[] b = [0.0f, 0.0f, 1.0f, 0.0f];
        Assert.Equal(0.0, VectorSearchService.ComputeCosineSimilarity(a, b), precision: 6);

        // Opposite vectors -> cosine similarity = -1.0 (distance = 2.0)
        float[] negA = [-0.6f, -0.8f, 0.0f, 0.0f];
        Assert.Equal(-1.0, VectorSearchService.ComputeCosineSimilarity(a, negA), precision: 6);

        // Known angle: [1, 0] vs [1, 1] -> 1 / sqrt(2) = 0.70710678
        float[] u = [1.0f, 0.0f];
        float[] v = [1.0f, 1.0f];
        Assert.Equal(1.0 / Math.Sqrt(2.0), VectorSearchService.ComputeCosineSimilarity(u, v), precision: 6);
    }

    [Fact]
    public void CosineSimilarity_Handles_ZeroVector_Empty_And_DimensionMismatch_Safely()
    {
        float[] zero = [0f, 0f, 0f];
        float[] unit = [1f, 0f, 0f];
        Assert.Equal(0.0, VectorSearchService.ComputeCosineSimilarity(zero, unit), precision: 6);

        float[] diffDim = [1f, 0f];
        Assert.Equal(-1.0, VectorSearchService.ComputeCosineSimilarity(unit, diffDim), precision: 6);
        Assert.Equal(-1.0, VectorSearchService.ComputeCosineSimilarity([], []), precision: 6);
    }
}
