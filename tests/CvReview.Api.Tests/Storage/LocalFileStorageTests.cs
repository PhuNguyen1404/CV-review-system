using CvReview.Api.Storage;

namespace CvReview.Api.Tests.Storage;

public sealed class LocalFileStorageTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "cvr-storage-tests", Guid.NewGuid().ToString("N"));
    private readonly LocalFileStorage _storage;

    public LocalFileStorageTests()
    {
        _storage = new LocalFileStorage(_dir);
    }

    public void Dispose()
    {
        if (Directory.Exists(_dir))
        {
            Directory.Delete(_dir, recursive: true);
        }
    }

    [Fact]
    public async Task Save_then_OpenRead_returns_same_bytes()
    {
        var name = LocalFileStorage.NewStoredFileName(".pdf");
        var bytes = "%PDF-1.7 test content"u8.ToArray();

        await _storage.SaveAsync(name, new MemoryStream(bytes), CancellationToken.None);

        using var read = _storage.OpenRead(name);
        Assert.NotNull(read);
        using var ms = new MemoryStream();
        await read.CopyToAsync(ms);
        Assert.Equal(bytes, ms.ToArray());
    }

    [Fact]
    public void OpenRead_returns_null_when_file_is_missing()
    {
        var name = LocalFileStorage.NewStoredFileName(".pdf");

        Assert.Null(_storage.OpenRead(name));
    }

    [Fact]
    public async Task Delete_makes_OpenRead_return_null()
    {
        var name = LocalFileStorage.NewStoredFileName(".pdf");
        await _storage.SaveAsync(name, new MemoryStream("%PDF-"u8.ToArray()), CancellationToken.None);

        _storage.Delete(name);

        Assert.Null(_storage.OpenRead(name));
    }

    [Fact]
    public void Delete_of_missing_file_does_not_throw()
    {
        var name = LocalFileStorage.NewStoredFileName(".pdf");

        _storage.Delete(name);
    }

    [Theory]
    [InlineData("../x.pdf")]
    [InlineData("a/b.pdf")]
    [InlineData("a\\b.pdf")]
    [InlineData("C:\\x.pdf")]
    [InlineData("abc.pdf")]
    [InlineData("0123456789abcdef0123456789abcdef.exe")]
    public async Task Invalid_stored_names_are_rejected_by_every_operation(string name)
    {
        await Assert.ThrowsAsync<ArgumentException>(() =>
            _storage.SaveAsync(name, new MemoryStream("%PDF-"u8.ToArray()), CancellationToken.None));
        Assert.Throws<ArgumentException>(() => _storage.OpenRead(name));
        Assert.Throws<ArgumentException>(() => _storage.Delete(name));
    }

    [Fact]
    public async Task Saving_twice_under_same_name_throws_IOException_and_keeps_first_file()
    {
        var name = LocalFileStorage.NewStoredFileName(".pdf");
        var first = "%PDF-first"u8.ToArray();
        await _storage.SaveAsync(name, new MemoryStream(first), CancellationToken.None);

        await Assert.ThrowsAsync<IOException>(() =>
            _storage.SaveAsync(name, new MemoryStream("%PDF-second"u8.ToArray()), CancellationToken.None));

        using var read = _storage.OpenRead(name);
        Assert.NotNull(read);
        using var ms = new MemoryStream();
        await read.CopyToAsync(ms);
        Assert.Equal(first, ms.ToArray());
    }

    [Fact]
    public async Task Failing_source_stream_leaves_no_partial_file()
    {
        var name = LocalFileStorage.NewStoredFileName(".pdf");

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            _storage.SaveAsync(name, new FailingAfterFourBytesStream(), CancellationToken.None));

        Assert.Empty(Directory.GetFiles(_dir));
        Assert.Null(_storage.OpenRead(name));
    }

    [Fact]
    public async Task Failing_flush_leaves_no_file()
    {
        var storage = new LocalFileStorage(
            _dir, path => new FailingFlushStream(new FileStream(path, FileMode.CreateNew, FileAccess.Write)));
        var name = LocalFileStorage.NewStoredFileName(".pdf");

        await Assert.ThrowsAsync<IOException>(() =>
            storage.SaveAsync(name, new MemoryStream("%PDF-1.7 test content"u8.ToArray()), CancellationToken.None));

        Assert.Empty(Directory.GetFiles(_dir));
    }

    [Fact]
    public void OpenRead_returns_null_when_root_directory_is_gone()
    {
        var name = LocalFileStorage.NewStoredFileName(".pdf");
        Directory.Delete(_dir, recursive: true);

        Assert.Null(_storage.OpenRead(name));
    }

    [Fact]
    public void NewStoredFileName_returns_lowercase_hex_with_normalized_extension()
    {
        var name = LocalFileStorage.NewStoredFileName(".PDF");

        Assert.Matches("^[0-9a-f]{32}\\.pdf$", name);
    }

    [Fact]
    public void NewStoredFileName_returns_different_names_each_call()
    {
        Assert.NotEqual(LocalFileStorage.NewStoredFileName(".pdf"), LocalFileStorage.NewStoredFileName(".pdf"));
    }

    [Fact]
    public void Constructor_rejects_relative_root()
    {
        Assert.Throws<ArgumentException>(() => new LocalFileStorage("relative/storage"));
    }

    // Like a full disk: writes are buffered, and every attempt to push them out fails, Dispose included.
    private sealed class FailingFlushStream(FileStream inner) : Stream
    {
        private bool _pending;

        public override bool CanRead => false;
        public override bool CanSeek => false;
        public override bool CanWrite => true;
        public override long Length => throw new NotSupportedException();
        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override void Write(byte[] buffer, int offset, int count)
        {
            inner.Write(buffer, offset, count);
            _pending = true;
        }

        public override void Flush()
        {
            if (_pending)
            {
                throw new IOException("Simulated flush failure");
            }
        }

        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();

        protected override void Dispose(bool disposing)
        {
            try
            {
                if (disposing)
                {
                    Flush();
                }
            }
            finally
            {
                // The bytes reach the real file: only the cleanup in SaveAsync can remove it.
                inner.Dispose();
                base.Dispose(disposing);
            }
        }
    }

    private sealed class FailingAfterFourBytesStream : Stream
    {
        private bool _served;

        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override int Read(byte[] buffer, int offset, int count)
        {
            if (_served)
            {
                throw new InvalidOperationException("Simulated read failure");
            }

            _served = true;
            var chunk = "%PDF"u8;
            chunk.CopyTo(buffer.AsSpan(offset));
            return chunk.Length;
        }

        public override void Flush() { }
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}
