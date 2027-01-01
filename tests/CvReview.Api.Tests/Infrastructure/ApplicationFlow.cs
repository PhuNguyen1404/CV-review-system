using System.Net.Http.Json;
using CvReview.Api.Features.Applications;
using CvReview.Domain;
using Microsoft.EntityFrameworkCore;

namespace CvReview.Api.Tests.Infrastructure;

public static class ApplicationFlow
{
    public static async Task<long> CreateDraftInDbAsync(ApiFactory f, string applicantEmail, string title = "Hồ sơ test")
    {
        long id = 0;
        await f.WithDbAsync(async db =>
        {
            var applicant = await db.Users.SingleAsync(u => u.Email == applicantEmail);
            var now = f.Clock.GetUtcNow();
            var application = Application.Create(applicant.Id, 1, title, "{}", now);
            db.AuditLogs.Add(AuditLog.Record(application, applicant.Id, AuditActions.Created, null, now));
            await db.SaveChangesAsync();
            id = application.Id;
        });
        return id;
    }

    public static async Task<DocumentDto> UploadPdfAsync(HttpClient c, long id)
    {
        using var form = new MultipartFormDataContent
        {
            { new ByteArrayContent(TestFiles.Pdf), "file", "bang-diem.pdf" },
        };
        var response = await c.PostAsync($"/api/applications/{id}/documents", form);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<DocumentDto>())!;
    }

    public static async Task<uint> GetRowVersionAsync(ApiFactory f, long id)
    {
        uint version = 0;
        await f.WithDbAsync(async db =>
            version = (await db.Applications.AsNoTracking().SingleAsync(a => a.Id == id)).Version);
        return version;
    }

    public static async Task<ApplicationStateDto> SubmitAsync(ApiFactory f, HttpClient c, long id)
    {
        var rowVersion = await GetRowVersionAsync(f, id);
        var response = await c.PostAsJsonAsync($"/api/applications/{id}/submit", new RowVersionRequest(rowVersion));
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<ApplicationStateDto>())!;
    }

    public static async Task<long> CreateSubmittedAsync(ApiFactory f, HttpClient applicant, string applicantEmail)
    {
        var id = await CreateDraftInDbAsync(f, applicantEmail);
        await UploadPdfAsync(applicant, id);
        await SubmitAsync(f, applicant, id);
        return id;
    }
}
