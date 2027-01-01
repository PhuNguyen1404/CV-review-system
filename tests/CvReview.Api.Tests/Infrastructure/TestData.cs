namespace CvReview.Api.Tests.Infrastructure;

public static class SeedUsers
{
    public const string Student1 = "student1@example.edu";
    public const string Student2 = "student2@example.edu";
    public const string Lecturer1 = "lecturer1@example.edu";
    public const string Lecturer2 = "lecturer2@example.edu";
    public const string Dean1 = "dean1@example.edu";
    public const string Password = "Test-Passw0rd!";
}

public static class TestFiles
{
    public static readonly byte[] Pdf = "%PDF-1.4\n%test\n"u8.ToArray();

    public static readonly byte[] Png =
        [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 0, 0, 0, 0, 0];

    public static readonly byte[] FakeExe = [0x4D, 0x5A, 0x90, 0x00, 0x03, 0x00, 0x00, 0x00];
}
