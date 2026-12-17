using System.Text;
using Microsoft.Extensions.Configuration;
using Shouldly;
using UniVerein.Api.Storage;
using Xunit;

namespace UniVerein.IntegrationTests.Tests;

public class LocalFileStorageTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), $"uv-storage-{Guid.NewGuid():N}");
    private readonly LocalFileStorage _storage;

    public LocalFileStorageTests()
    {
        _storage = new LocalFileStorage(new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["RECEIPT_STORAGE_PATH"] = _root })
            .Build());
    }

    public void Dispose()
    {
        if (Directory.Exists(_root))
            Directory.Delete(_root, recursive: true);
    }

    [Fact]
    public async Task SaveAsync_WritesTheFlatGuidFileOfTheCurrentLayout()
    {
        // Arrange
        FileKey key = new(Guid.NewGuid(), Guid.NewGuid());
        byte[] content = Encoding.UTF8.GetBytes("receipt");

        // Act
        await _storage.SaveAsync(key, new MemoryStream(content));

        // Assert
        File.ReadAllBytes(Path.Combine(_root, key.FileId.ToString())).ShouldBe(content);
        _storage.GetStorageKey(key).ShouldBe(key.FileId.ToString());
        _storage.Kind.ShouldBe("local");
        Directory.GetFiles(_root, "*", SearchOption.AllDirectories).Length.ShouldBe(1);
    }

    [Fact]
    public async Task OpenReadAsync_ReadsAFileThatWasWrittenByTheOldVersion()
    {
        // Arrange
        Guid fileId = Guid.NewGuid();
        Directory.CreateDirectory(_root);
        await File.WriteAllTextAsync(Path.Combine(_root, fileId.ToString()), "written by the old version");

        // Act
        await using Stream? stream = await _storage.OpenReadAsync(new FileKey(Guid.NewGuid(), fileId));

        // Assert
        stream.ShouldNotBeNull();
        using StreamReader reader = new(stream);
        (await reader.ReadToEndAsync()).ShouldBe("written by the old version");
        (await _storage.ExistsAsync(new FileKey(Guid.NewGuid(), fileId))).ShouldBeTrue();
    }

    [Fact]
    public async Task OpenReadAsync_ReturnsNullForAMissingFile()
    {
        (await _storage.OpenReadAsync(new FileKey(Guid.NewGuid(), Guid.NewGuid()))).ShouldBeNull();
        (await _storage.ExistsAsync(new FileKey(Guid.NewGuid(), Guid.NewGuid()))).ShouldBeFalse();
    }

    [Fact]
    public async Task DeleteAsync_RemovesTheFileAndIgnoresAMissingOne()
    {
        // Arrange
        FileKey key = new(Guid.NewGuid(), Guid.NewGuid());
        await _storage.SaveAsync(key, new MemoryStream([1, 2, 3]));

        // Act
        await _storage.DeleteAsync(key);
        await _storage.DeleteAsync(key);

        // Assert
        (await _storage.ExistsAsync(key)).ShouldBeFalse();
    }

    [Fact]
    public async Task ListAsync_ReturnsEveryFileWithItsRelativeKeyAndSize()
    {
        // Arrange
        Guid fileId = Guid.NewGuid();
        await _storage.SaveAsync(new FileKey(Guid.NewGuid(), fileId), new MemoryStream([1, 2, 3, 4]));
        await _storage.SaveByStorageKeyAsync("nested/old.pdf", new MemoryStream([9]));

        // Act
        List<StoredFile> files = [];
        await foreach (StoredFile stored in _storage.ListAsync())
            files.Add(stored);

        // Assert
        files.OrderBy(f => f.StorageKey).Select(f => (f.StorageKey, f.SizeBytes)).ShouldBe(
            new[] { (fileId.ToString(), 4L), ("nested/old.pdf", 1L) }.OrderBy(f => f.Item1));
    }

    [Fact]
    public async Task ListAsync_OfAMissingDirectory_IsEmpty()
    {
        List<StoredFile> files = [];
        await foreach (StoredFile stored in _storage.ListAsync())
            files.Add(stored);

        files.ShouldBeEmpty();
    }

    [Fact]
    public async Task ClearAsync_RemovesFilesAndFoldersButKeepsTheRootDirectory()
    {
        // Arrange
        await _storage.SaveAsync(new FileKey(Guid.NewGuid(), Guid.NewGuid()), new MemoryStream([1]));
        await _storage.SaveByStorageKeyAsync("nested/old.pdf", new MemoryStream([2]));

        // Act
        await _storage.ClearAsync();

        // Assert
        Directory.Exists(_root).ShouldBeTrue();
        Directory.GetFileSystemEntries(_root).ShouldBeEmpty();
    }

    [Theory]
    [InlineData("../outside")]
    [InlineData("nested/../../outside")]
    [InlineData("/etc/passwd")]
    public async Task SaveByStorageKeyAsync_RejectsKeysOutsideOfTheStorage(string storageKey)
    {
        await Should.ThrowAsync<ArgumentException>(() => _storage.SaveByStorageKeyAsync(storageKey, new MemoryStream([1])));
    }
}
