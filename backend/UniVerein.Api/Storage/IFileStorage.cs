using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace UniVerein.Api.Storage;

public interface IFileStorage
{
    string Kind { get; }

    string GetStorageKey(FileKey key);

    Task SaveAsync(FileKey key, Stream content, CancellationToken cancellationToken = default);

    Task<Stream?> OpenReadAsync(FileKey key, CancellationToken cancellationToken = default);

    Task<bool> ExistsAsync(FileKey key, CancellationToken cancellationToken = default);

    Task DeleteAsync(FileKey key, CancellationToken cancellationToken = default);

    IAsyncEnumerable<StoredFile> ListAsync(CancellationToken cancellationToken = default);

    Task<Stream?> OpenReadByStorageKeyAsync(string storageKey, CancellationToken cancellationToken = default);

    Task SaveByStorageKeyAsync(string storageKey, Stream content, CancellationToken cancellationToken = default);

    Task ClearAsync(CancellationToken cancellationToken = default);
}
