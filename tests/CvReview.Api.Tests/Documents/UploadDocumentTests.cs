using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using CvReview.Api.Features.Applications;
using CvReview.Api.Tests.Infrastructure;
using CvReview.Domain;
using Microsoft.EntityFrameworkCore;

namespace CvReview.Api.Tests.Documents;

public sealed class SmallUploadLimitFactory : ApiFactory
{
    protected override IDictionary<string, string?> ExtraSettings =>
        new Dictionary<string, string?> { ["Storage:MaxFileBytes"] = "1024" };
}

public sealed class UploadDocumentTests(
    ApiFactory factory,
    SmallUploadLimitFactory smallLimitFactory,
    FailingSaveFactory failingSaveFactory)
    : IClassFixture<ApiFactory>, IClassFixture<SmallUploadLimitFactory>, IClassFixture<FailingSaveFactory>
{
    internal static async Task<HttpResponseMessage> PostFileAsync(
        HttpClient client,
        long applicationId,
        byte[] bytes,
        string fileName,
        string clientContentType = "application/octet-stream")
    {
        var part = new ByteArrayContent(bytes);
        part.Headers.ContentType = new MediaTypeHeaderValue(clientContentType);
        using var form = new MultipartFormDataContent { { part, "file", fileName } };
        return await client.PostAsync($"/api/applications/{applicationId}/documents", form);
    }

    private static string[] StoredFiles(ApiFactory f) =>
        Directory.Exists(f.StorageRoot) ? Directory.GetFiles(f.StorageRoot).Order().ToArray() : [];

    private static async Task<int> DocumentCountAsync(ApiFactory f, long applicationId)
    {
        var count = 0;
        await f.WithDbAsync(async db =>
            count = await db.Documents.CountAsync(d => d.ApplicationId == applicationId));
        return count;
    }

    // TC-60
    [Fact]
    public async Task UploadPdf_Is201AndStoredUnderRandomName()
    {
        var client = await factory.LoginAsAsync(SeedUsers.Student1);
        var id = await ApplicationFlow.CreateDraftInDbAsync(factory, SeedUsers.Student1);
        var before = StoredFiles(factory);

        var response = await PostFileAsync(client, id, TestFiles.Pdf, "bang diem.pdf", "text/html");

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var dto = (await response.Content.ReadFromJsonAsync<DocumentDto>())!;
        Assert.Equal("bang diem.pdf", dto.FileName);
        Assert.Equal("application/pdf", dto.ContentType);
        Assert.Equal(TestFiles.Pdf.Length, dto.SizeBytes);
        Assert.Equal($"/api/applications/{id}/documents/{dto.Id}/content", response.Headers.Location?.ToString());

        var stored = Assert.Single(StoredFiles(factory).Except(before));
        Assert.Matches(@"^[0-9a-f]{32}\.pdf$", Path.GetFileName(stored));
        Assert.Equal(TestFiles.Pdf, await File.ReadAllBytesAsync(stored));
    }

    // TC-61
    [Theory]
    [InlineData("virus.exe", "exe")]
    [InlineData("fake.pdf", "exe")]
    [InlineData("empty.pdf", "empty")]
    public async Task UploadBadFile_Is422AndWritesNothing(string fileName, string content)
    {
        var client = await factory.LoginAsAsync(SeedUsers.Student1);
        var id = await ApplicationFlow.CreateDraftInDbAsync(factory, SeedUsers.Student1);
        var before = StoredFiles(factory);
        byte[] bytes = content == "empty" ? [] : TestFiles.FakeExe;

        var response = await PostFileAsync(client, id, bytes, fileName);

        await ProblemAssert.AssertProblemAsync(
            response,
            HttpStatusCode.UnprocessableEntity,
            content == "empty" ? "empty_file" : "unsupported_file_type");
        Assert.Equal(before, StoredFiles(factory));
        Assert.Equal(0, await DocumentCountAsync(factory, id));
    }

    // TC-61
    [Fact]
    public async Task UploadWithoutFile_Is422AndWritesNothing()
    {
        var client = await factory.LoginAsAsync(SeedUsers.Student1);
        var id = await ApplicationFlow.CreateDraftInDbAsync(factory, SeedUsers.Student1);
        var before = StoredFiles(factory);
        using var form = new MultipartFormDataContent { { new StringContent("x"), "note" } };

        var response = await client.PostAsync($"/api/applications/{id}/documents", form);

        await ProblemAssert.AssertProblemAsync(response, HttpStatusCode.UnprocessableEntity, "empty_file");
        Assert.Equal(before, StoredFiles(factory));
    }

    // TC-61
    [Fact]
    public async Task UploadOverSizeLimit_Is413AndWritesNothing()
    {
        var client = await smallLimitFactory.LoginAsAsync(SeedUsers.Student1);
        var id = await ApplicationFlow.CreateDraftInDbAsync(smallLimitFactory, SeedUsers.Student1);
        var before = StoredFiles(smallLimitFactory);
        var bytes = new byte[2048];
        TestFiles.Pdf.CopyTo(bytes, 0);

        var response = await PostFileAsync(client, id, bytes, "big.pdf");

        await ProblemAssert.AssertProblemAsync(response, HttpStatusCode.RequestEntityTooLarge, "file_too_large");
        Assert.Equal(before, StoredFiles(smallLimitFactory));
        Assert.Equal(0, await DocumentCountAsync(smallLimitFactory, id));
    }

    // TC-62
    [Fact]
    public async Task EleventhDocument_Is422AndWritesNothing()
    {
        var client = await factory.LoginAsAsync(SeedUsers.Student1);
        var id = await ApplicationFlow.CreateDraftInDbAsync(factory, SeedUsers.Student1);
        for (var i = 0; i < Application.MaxDocuments; i++)
        {
            await ApplicationFlow.UploadPdfAsync(client, id);
        }

        var before = StoredFiles(factory);

        var response = await PostFileAsync(client, id, TestFiles.Pdf, "one-more.pdf");

        await ProblemAssert.AssertProblemAsync(response, HttpStatusCode.UnprocessableEntity, "too_many_documents");
        Assert.Equal(before, StoredFiles(factory));
        Assert.Equal(Application.MaxDocuments, await DocumentCountAsync(factory, id));
    }

    // TC-68
    [Fact]
    public async Task SaveFailureAfterWritingTheFile_Is500AndRemovesTheFile()
    {
        var client = await failingSaveFactory.LoginAsAsync(SeedUsers.Student1);
        var id = await ApplicationFlow.CreateDraftInDbAsync(failingSaveFactory, SeedUsers.Student1);
        var before = StoredFiles(failingSaveFactory);
        failingSaveFactory.Interceptor.FailNext = true;

        var response = await PostFileAsync(client, id, TestFiles.Pdf, "bang-diem.pdf");

        await ProblemAssert.AssertProblemAsync(response, HttpStatusCode.InternalServerError, "internal_error");
        Assert.False(failingSaveFactory.Interceptor.FailNext);
        Assert.Equal(before, StoredFiles(failingSaveFactory));
        Assert.Equal(0, await DocumentCountAsync(failingSaveFactory, id));
    }
}
