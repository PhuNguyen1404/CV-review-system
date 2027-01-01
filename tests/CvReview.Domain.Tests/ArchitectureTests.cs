namespace CvReview.Domain.Tests;

public sealed class ArchitectureTests
{
    [Theory]
    [InlineData("Microsoft.EntityFrameworkCore")]
    [InlineData("Microsoft.AspNetCore")]
    public void Domain_does_not_reference(string forbiddenPrefix)
    {
        var references = typeof(Application).Assembly.GetReferencedAssemblies();

        Assert.DoesNotContain(
            references,
            reference => reference.Name!.StartsWith(forbiddenPrefix, StringComparison.Ordinal));
    }
}
