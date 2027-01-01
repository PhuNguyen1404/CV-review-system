using System.Net;
using CvReview.Api.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace CvReview.Api.Tests.Documents;

public sealed class DocumentAccessTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private async Task<(long Id, long DocumentId)> ArrangeDocumentOfStudent1Async()
    {
        var owner = await factory.LoginAsAsync(SeedUsers.Student1);
        var id = await ApplicationFlow.CreateDraftInDbAsync(factory, SeedUsers.Student1);
        var document = await ApplicationFlow.UploadPdfAsync(owner, id);
        return (id, document.Id);
    }

    private async Task AssertOnlyTheOriginalRemainsAsync(long id, long documentId) =>
        await factory.WithDbAsync(async db =>
        {
            var document = await db.Documents.SingleAsync(d => d.ApplicationId == id);
            Assert.Equal(documentId, document.Id);
            Assert.True(File.Exists(Path.Combine(factory.StorageRoot, document.StoredFileName)));
        });

    // TC-63
    [Fact]
    public async Task AnotherStudent_CannotUploadDownloadOrDelete()
    {
        var (id, documentId) = await ArrangeDocumentOfStudent1Async();
        var other = await factory.LoginAsAsync(SeedUsers.Student2);
        var files = Directory.GetFiles(factory.StorageRoot).Length;

        var upload = await UploadDocumentTests.PostFileAsync(other, id, TestFiles.Pdf, "x.pdf");
        var download = await other.GetAsync($"/api/applications/{id}/documents/{documentId}/content");
        var delete = await other.DeleteAsync($"/api/applications/{id}/documents/{documentId}");

        await ProblemAssert.AssertProblemAsync(upload, HttpStatusCode.NotFound, "not_found");
        await ProblemAssert.AssertProblemAsync(download, HttpStatusCode.NotFound, "not_found");
        await ProblemAssert.AssertProblemAsync(delete, HttpStatusCode.NotFound, "not_found");
        Assert.Equal(files, Directory.GetFiles(factory.StorageRoot).Length);
        await AssertOnlyTheOriginalRemainsAsync(id, documentId);
    }

    // TC-63: the document id must not work through one's own application either.
    [Fact]
    public async Task AnotherStudent_CannotReachTheDocumentThroughTheirOwnApplication()
    {
        var (id, documentId) = await ArrangeDocumentOfStudent1Async();
        var other = await factory.LoginAsAsync(SeedUsers.Student2);
        var ownId = await ApplicationFlow.CreateDraftInDbAsync(factory, SeedUsers.Student2);

        var download = await other.GetAsync($"/api/applications/{ownId}/documents/{documentId}/content");
        var delete = await other.DeleteAsync($"/api/applications/{ownId}/documents/{documentId}");

        await ProblemAssert.AssertProblemAsync(download, HttpStatusCode.NotFound, "not_found");
        await ProblemAssert.AssertProblemAsync(delete, HttpStatusCode.NotFound, "document_not_found");
        await AssertOnlyTheOriginalRemainsAsync(id, documentId);
    }
}
