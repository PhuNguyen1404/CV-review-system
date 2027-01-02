using System.Text.Json.Serialization;
using CvReview.Api.Auth;
using CvReview.Api.Errors;
using CvReview.Api.Features;
using CvReview.Api.Infrastructure;
using CvReview.Api.Outbox;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddJwtAuth(builder.Configuration);
builder.Services.AddApiProblems();
builder.Services.AddUseCases();
builder.Services.AddControllers().AddJsonOptions(o =>
    o.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter(allowIntegerValues: false)));
builder.Services.AddOpenApi();
builder.Services.AddCvReviewInfrastructure(builder.Configuration);
builder.Services.AddOutbox(builder.Configuration);

var app = builder.Build();
app.UseExceptionHandler();
app.UseStatusCodePages();
app.Use(async (ctx, next) =>
{
    // Set when the response starts: UseExceptionHandler clears headers set earlier.
    ctx.Response.OnStarting(() =>
    {
        ctx.Response.Headers.XContentTypeOptions = "nosniff";
        return Task.CompletedTask;
    });
    await next();
});
if (app.Environment.IsDevelopment())
{
    app.MapOpenApi().AllowAnonymous();
    app.UseSwaggerUI(o => o.SwaggerEndpoint("/openapi/v1.json", "CvReview API v1"));
}
app.UseAuthentication();
app.UseRateLimiter();
app.UseAuthorization();
app.MapControllers();
if (app.Environment.IsDevelopment())
{
    await app.InitializeDevelopmentDatabaseAsync();
}

await app.RunAsync();

public partial class Program;
