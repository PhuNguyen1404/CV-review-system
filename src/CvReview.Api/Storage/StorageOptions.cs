namespace CvReview.Api.Storage;

public sealed class StorageOptions
{
    public const string SectionName = "Storage";

    public string RootPath { get; set; } = "";

    public long MaxFileBytes { get; set; } = 10 * 1024 * 1024;
}
