using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Configuration;

namespace UniVerein.Api.Storage;

public class LocalFileStorage : IFileStorage
{
    public const string StorageKind = "local";
    public const string DefaultRootPath = "/app/receipts";

    private readonly string _rootPath;

    public LocalFileStorage(IConfiguration configuration)
        : this(configuration["RECEIPT_STORAGE_PATH"] ?? DefaultRootPath)
    {
    }

    public LocalFileStorage(string rootPath)
    {
        _rootPath = rootPath;
    }

    public string Kind => StorageKind;

    public string GetStorageKey(FileKey key)
    {
        return key.FileId.ToString();
    }

    public async Task SaveAsync(FileKey key, Stream content, CancellationToken cancellationToken = default)
    {
        await SaveByStorageKeyAsync(GetStorageKey(key), content, cancellationToken);
    }

    public Task<Stream?> OpenReadAsync(FileKey key, CancellationToken cancellationToken = default)
    {
        return OpenReadByStorageKeyAsync(GetStorageKey(key), cancellationToken);
    }

    public Task<bool> ExistsAsync(FileKey key, CancellationToken cancellationToken = default)
    {
        return Task.FromResult(File.Exists(ResolvePath(GetStorageKey(key))));
    }

    public Task DeleteAsync(FileKey key, CancellationToken cancellationToken = default)
    {
        string path = ResolvePath(GetStorageKey(key));
        if (File.Exists(path))
            File.Delete(path);

        return Task.CompletedTask;
    }

    public IAsyncEnumerable<StoredFile> ListAsync(CancellationToken cancellationToken = default)
    {
        return EnumerateFiles(cancellationToken).ToAsyncEnumerable();
    }

    public Task<Stream?> OpenReadByStorageKeyAsync(string storageKey, CancellationToken cancellationToken = default)
    {
        string path = ResolvePath(storageKey);
        if (!File.Exists(path))
            return Task.FromResult<Stream?>(null);

        Stream stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, useAsync: true);
        return Task.FromResult<Stream?>(stream);
    }

    public async Task SaveByStorageKeyAsync(string storageKey, Stream content, CancellationToken cancellationToken = default)
    {
        string path = ResolvePath(storageKey);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);

        await using FileStream stream = File.Create(path);
        await content.CopyToAsync(stream, cancellationToken);
    }

    public Task ClearAsync(CancellationToken cancellationToken = default)
    {
        Directory.CreateDirectory(_rootPath);

        foreach (string file in Directory.GetFiles(_rootPath, "*", SearchOption.AllDirectories))
            File.Delete(file);
        foreach (string directory in Directory.GetDirectories(_rootPath))
            Directory.Delete(directory, recursive: true);

        return Task.CompletedTask;
    }

    private IEnumerable<StoredFile> EnumerateFiles(CancellationToken cancellationToken)
    {
        if (!Directory.Exists(_rootPath))
            yield break;

        foreach (string filePath in Directory.EnumerateFiles(_rootPath, "*", SearchOption.AllDirectories))
        {
            cancellationToken.ThrowIfCancellationRequested();
            string storageKey = Path.GetRelativePath(_rootPath, filePath).Replace('\\', '/');
            yield return new StoredFile(storageKey, new FileInfo(filePath).Length);
        }
    }

    private string ResolvePath(string storageKey)
    {
        string root = Path.GetFullPath(_rootPath);
        string path = Path.GetFullPath(Path.Combine(root, storageKey));
        string rootWithSeparator = root.EndsWith(Path.DirectorySeparatorChar) ? root : root + Path.DirectorySeparatorChar;
        if (!path.StartsWith(rootWithSeparator, StringComparison.Ordinal))
            throw new ArgumentException("The storage key points outside of the storage.", nameof(storageKey));

        return path;
    }
}
