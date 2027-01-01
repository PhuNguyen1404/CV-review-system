using CvReview.Api.Storage;

namespace CvReview.Api.Tests.Storage;

public sealed class FileTypesTests
{
    private static readonly byte[] PngHeader = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];
    private static readonly byte[] JpegHeader = [0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x10, 0x4A, 0x46];
    private static readonly byte[] DocxHeader = [0x50, 0x4B, 0x03, 0x04, 0x14, 0x00, 0x06, 0x00];
    private static readonly byte[] ExeHeader = [0x4D, 0x5A, 0x90, 0x00];

    private static FileTypeInfo Get(string extension)
    {
        Assert.True(FileTypes.TryGet(extension, out var info));
        Assert.NotNull(info);
        return info;
    }

    [Fact]
    public void Pdf_matches_PDF_signature()
    {
        var info = Get(".pdf");
        Assert.Equal("application/pdf", info.ContentType);
        Assert.True(FileTypes.MatchesSignature(info, "%PDF-1.7"u8));
    }

    [Fact]
    public void Uppercase_extension_is_accepted()
    {
        var info = Get(".PDF");
        Assert.Equal(".pdf", info.Extension);
    }

    [Fact]
    public void Png_matches_eight_byte_png_signature()
    {
        var info = Get(".png");
        Assert.Equal("image/png", info.ContentType);
        Assert.True(FileTypes.MatchesSignature(info, PngHeader));
    }

    [Theory]
    [InlineData(".jpg")]
    [InlineData(".jpeg")]
    public void Jpeg_extensions_match_FF_D8_FF(string extension)
    {
        var info = Get(extension);
        Assert.Equal("image/jpeg", info.ContentType);
        Assert.True(FileTypes.MatchesSignature(info, JpegHeader));
    }

    [Fact]
    public void Docx_matches_zip_signature()
    {
        var info = Get(".docx");
        Assert.Equal("application/vnd.openxmlformats-officedocument.wordprocessingml.document", info.ContentType);
        Assert.True(FileTypes.MatchesSignature(info, DocxHeader));
    }

    [Fact]
    public void Pdf_does_not_match_executable_header()
    {
        var info = Get(".pdf");
        Assert.False(FileTypes.MatchesSignature(info, ExeHeader));
    }

    [Fact]
    public void Header_shorter_than_signature_does_not_match()
    {
        var info = Get(".png");
        Assert.False(FileTypes.MatchesSignature(info, PngHeader.AsSpan(0, 4)));
    }

    [Theory]
    [InlineData(".exe")]
    [InlineData("")]
    [InlineData(".pdf.exe")]
    [InlineData("pdf")]
    public void Unknown_or_malformed_extensions_are_rejected(string extension)
    {
        Assert.False(FileTypes.TryGet(extension, out var info));
        Assert.Null(info);
    }

    [Fact]
    public void HeaderBytes_covers_the_longest_signature()
    {
        var longest = new[] { ".pdf", ".png", ".jpg", ".jpeg", ".docx" }
            .SelectMany(extension => Get(extension).Signatures)
            .Max(signature => signature.Length);

        Assert.True(
            FileTypes.HeaderBytes >= longest,
            $"HeaderBytes is {FileTypes.HeaderBytes}, the longest signature has {longest} bytes.");
    }
}
