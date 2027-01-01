namespace CvReview.Domain;

public sealed class ApplicationType
{
    public int Id { get; private set; }
    public string Code { get; private set; } = null!;
    public string Name { get; private set; } = null!;

    // For EF Core materialization.
    private ApplicationType()
    {
    }

    public ApplicationType(int id, string code, string name)
    {
        Id = id;
        Code = code;
        Name = name;
    }
}
