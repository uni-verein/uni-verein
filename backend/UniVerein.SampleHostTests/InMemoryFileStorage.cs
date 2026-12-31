using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using UniVerein.Api.Storage;

namespace UniVerein.SampleHostTests;

public class InMemoryFileStorage : IFileStorage
{
    private readonly ConcurrentDictionary<string, byte[]> _files = new();

    public string Kind => "memory";

    public string GetStorageKey(FileKey key)
    {
        return key.ToString();
    }

    public Task SaveAsync(FileKey key, Stream content, CancellationToken cancellationToken = default)
    {
        return SaveByStorageKeyAsync(GetStorageKey(key), content, cancellationToken);
    }

    public Task<Stream?> OpenReadAsync(FileKey key, CancellationToken cancellationToken = default)
    {
        return OpenReadByStorageKeyAsync(GetStorageKey(key), cancellationToken);
    }

    public Task<bool> ExistsAsync(FileKey key, CancellationToken cancellationToken = default)
    {
        return Task.FromResult(_files.ContainsKey(GetStorageKey(key)));
    }

    public Task DeleteAsync(FileKey key, CancellationToken cancellationToken = default)
    {
        _files.TryRemove(GetStorageKey(key), out _);
        return Task.CompletedTask;
    }

    public async IAsyncEnumerable<StoredFile> ListAsync([EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        await Task.CompletedTask;
        yield break;
    }

    public Task<Stream?> OpenReadByStorageKeyAsync(string storageKey, CancellationToken cancellationToken = default)
    {
        return Task.FromResult<Stream?>(_files.TryGetValue(storageKey, out byte[]? bytes) ? new MemoryStream(bytes) : null);
    }

    public async Task SaveByStorageKeyAsync(string storageKey, Stream content, CancellationToken cancellationToken = default)
    {
        using MemoryStream buffer = new();
        await content.CopyToAsync(buffer, cancellationToken);
        _files[storageKey] = buffer.ToArray();
    }

    public Task ClearAsync(CancellationToken cancellationToken = default)
    {
        _files.Clear();
        return Task.CompletedTask;
    }
}
