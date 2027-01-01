using System.Text.RegularExpressions;

namespace CvReview.Api.Storage;

public sealed partial class LocalFileStorage : IFileStorage
{
    private const int BufferSize = 81920;

    private readonly string _root;
    private readonly string _rootPrefix;
    private readonly Func<string, Stream> _createFile;

    public LocalFileStorage(string rootDirectory)
        : this(rootDirectory, CreateNewFile)
    {
    }

    // Tests pass a stream that fails where the disk would (flush, dispose).
    internal LocalFileStorage(string rootDirectory, Func<string, Stream> createFile)
    {
        _createFile = createFile;
        if (!Path.IsPathFullyQualified(rootDirectory))
        {
            throw new ArgumentException("Storage root must be an absolute path.", nameof(rootDirectory));
        }

        _root = Path.GetFullPath(rootDirectory);
        _rootPrefix = Path.EndsInDirectorySeparator(_root) ? _root : _root + Path.DirectorySeparatorChar;
        Directory.CreateDirectory(_root);
    }

    public static string NewStoredFileName(string extension)
    {
        if (!FileTypes.TryGet(extension, out var info))
        {
            throw new ArgumentException("Unsupported file extension.", nameof(extension));
        }

        return $"{Guid.NewGuid():N}{info.Extension}";
    }

    public async Task SaveAsync(string storedFileName, Stream content, CancellationToken ct)
    {
        var path = PathFor(storedFileName);

        // CreateNew fails with IOException when the name is taken; the existing file is left untouched.
        var target = _createFile(path);
        try
        {
            // Flush and dispose inside the try: a buffered write can still fail there, and the file must go too.
            await using (target)
            {
                await content.CopyToAsync(target, ct);
                await target.FlushAsync(ct);
            }
        }
        catch
        {
            File.Delete(path);
            throw;
        }
    }

    public Stream? OpenRead(string storedFileName)
    {
        var path = PathFor(storedFileName);
        try
        {
            return new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, BufferSize, useAsync: true);
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
        {
            return null;
        }
    }

    public void Delete(string storedFileName)
    {
        File.Delete(PathFor(storedFileName));
    }

    private static FileStream CreateNewFile(string path) =>
        new(path, FileMode.CreateNew, FileAccess.Write, FileShare.None, BufferSize, useAsync: true);

    private string PathFor(string storedFileName)
    {
        if (!StoredNamePattern().IsMatch(storedFileName))
        {
            throw new ArgumentException("Invalid stored file name.", nameof(storedFileName));
        }

        var path = Path.Combine(_root, storedFileName);
        if (!Path.GetFullPath(path).StartsWith(_rootPrefix, StringComparison.Ordinal))
        {
            throw new ArgumentException("Invalid stored file name.", nameof(storedFileName));
        }

        return path;
    }

    [GeneratedRegex(@"^[0-9a-f]{32}\.(pdf|png|jpg|jpeg|docx)\z")]
    private static partial Regex StoredNamePattern();
}
