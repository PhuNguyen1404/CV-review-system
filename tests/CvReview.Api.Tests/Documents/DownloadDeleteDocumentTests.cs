using System.Collections.Concurrent;
using System.Net;
using CvReview.Api.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace CvReview.Api.Tests.Documents;

public sealed class LogCapturingFactory : ApiFactory
{
    private readonly CapturingProvider _provider = new();

    public IReadOnlyCollection<(LogLevel Level, string Message)> Logs => _provider.Entries;

    protected override void ConfigureTestServices(IServiceCollection services) =>
        services.AddSingleton<ILoggerProvider>(_provider);

    private sealed class CapturingProvider : ILoggerProvider, ILogger
    {
        public ConcurrentQueue<(LogLevel Level, string Message)> Entries { get; } = new();

        public ILogger CreateLogger(string categoryName) => this;

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter) =>
            Entries.Enqueue((logLevel, formatter(state, exception)));

        public void Dispose()
        {
        }
    }
}

public sealed class DownloadDeleteDocumentTests(LogCapturingFactory factory) : IClassFixture<LogCapturingFactory>
{
    private async Task<(HttpClient Client, long Id, long DocumentId, string Path)> ArrangeDocumentAsync()
    {
        var client = await factory.LoginAsAsync(SeedUsers.Student1);
        var id = await ApplicationFlow.CreateDraftInDbAsync(factory, SeedUsers.Student1);
        var document = await ApplicationFlow.UploadPdfAsync(client, id);
        var storedName = "";
        await factory.WithDbAsync(async db =>
            storedName = (await db.Documents.SingleAsync(d => d.Id == document.Id)).StoredFileName);

        return (client, id, document.Id, Path.Combine(factory.StorageRoot, storedName));
    }

    private async Task<bool> DocumentExistsAsync(long documentId)
    {
        var exists = false;
        await factory.WithDbAsync(async db => exists = await db.Documents.AnyAsync(d => d.Id == documentId));
        return exists;
    }

    // TC-59
    [Fact]
    public async Task DownloadOfAFileMissingOnDisk_Is404AndLogsTheDocument()
    {
        var (client, id, documentId, path) = await ArrangeDocumentAsync();
        File.Delete(path);

        var response = await client.GetAsync($"/api/applications/{id}/documents/{documentId}/content");

        await ProblemAssert.AssertProblemAsync(response, HttpStatusCode.NotFound, "file_missing");
        Assert.Contains((LogLevel.Error, $"Stored file missing for document {documentId}"), factory.Logs);
    }

    // TC-64
    [Fact]
    public async Task Download_ReturnsTheBytesAsAnAttachment()
    {
        var (client, id, documentId, _) = await ArrangeDocumentAsync();

        var response = await client.GetAsync($"/api/applications/{id}/documents/{documentId}/content");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(TestFiles.Pdf, await response.Content.ReadAsByteArrayAsync());
        Assert.Equal("application/pdf", response.Content.Headers.ContentType?.MediaType);
        var disposition = response.Content.Headers.ContentDisposition;
        Assert.Equal("attachment", disposition?.DispositionType);
        Assert.Equal("bang-diem.pdf", disposition?.FileName?.Trim('"'));
        Assert.Equal("nosniff", Assert.Single(response.Headers.GetValues("X-Content-Type-Options")));
    }

    // TC-65
    [Fact]
    public async Task DeleteOnADraft_Is204AndRemovesRecordAndFile()
    {
        var (client, id, documentId, path) = await ArrangeDocumentAsync();

        var response = await client.DeleteAsync($"/api/applications/{id}/documents/{documentId}");

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.False(File.Exists(path));
        Assert.False(await DocumentExistsAsync(documentId));
    }

    // TC-65
    [Fact]
    public async Task DeleteOnASubmittedApplication_Is409AndKeepsTheFile()
    {
        var (client, id, documentId, path) = await ArrangeDocumentAsync();
        await ApplicationFlow.SubmitAsync(factory, client, id);

        var response = await client.DeleteAsync($"/api/applications/{id}/documents/{documentId}");

        await ProblemAssert.AssertProblemAsync(response, HttpStatusCode.Conflict, "invalid_transition");
        Assert.True(File.Exists(path));
        Assert.True(await DocumentExistsAsync(documentId));
    }

    // TC-65: a file that cannot be removed is only logged.
    [Fact]
    public async Task DeleteWhenTheFileCannotBeRemoved_Is204AndLogsAWarning()
    {
        var (client, id, documentId, path) = await ArrangeDocumentAsync();

        // File.Delete refuses a directory on every platform.
        File.Delete(path);
        Directory.CreateDirectory(path);

        var response = await client.DeleteAsync($"/api/applications/{id}/documents/{documentId}");

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.False(await DocumentExistsAsync(documentId));
        Assert.Contains((LogLevel.Warning, $"Could not delete the file of document {documentId}"), factory.Logs);
    }
}
