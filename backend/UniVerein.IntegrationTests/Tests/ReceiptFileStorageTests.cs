using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using UniVerein.Api.ApiResults.Receipt;
using UniVerein.Api.Services.Receipts;
using UniVerein.Api.Storage;
using UniVerein.DAL.Entities;
using UniVerein.DAL.Entities.Enums;
using UniVerein.IntegrationTests.Infrastructure;
using Xunit;

namespace UniVerein.IntegrationTests.Tests;

[Collection("NonParallelTests")]
public class ReceiptFileStorageTests : IntegrationTestBase
{
    private static readonly byte[] MinimalPdfBytes = Encoding.ASCII.GetBytes(
        "%PDF-1.4\n1 0 obj<</Type/Catalog>>endobj\ntrailer<</Root 1 0 R>>\n%%EOF");

    public ReceiptFileStorageTests(UniVereinWebApplicationFactory factory) : base(factory)
    {
    }

    private string StoragePath => Path.GetFullPath(GetService<IConfiguration>()["RECEIPT_STORAGE_PATH"]!);

    [Fact]
    public async Task CreateReceipt_StoresTheFileAsAFlatGuidFileAndFillsTheMetadata()
    {
        // Arrange
        HttpClient client = CreateClient(UserRole.ADMIN);

        // Act
        ReceiptResult created = await CreateReceiptWithFileAsync(client);

        // Assert
        Guid fileId = created.Files.Single().Id;
        string path = Path.Combine(StoragePath, fileId.ToString());
        File.ReadAllBytes(path).ShouldBe(MinimalPdfBytes);

        await WithDbContext(async db =>
        {
            ReceiptFileEntity file = await db.ReceiptFiles.SingleAsync(f => f.Id == fileId);
            file.SizeBytes.ShouldBe(MinimalPdfBytes.Length);
            file.Sha256.ShouldBe(Convert.ToHexStringLower(SHA256.HashData(MinimalPdfBytes)));
            file.StorageKind.ShouldBe("local");
            file.StorageKey.ShouldBe(fileId.ToString());
            file.UploadedAt.ShouldNotBeNull();
        });
    }

    [Fact]
    public async Task GetFile_ReturnsTheBytesOfAFileThatWasWrittenByTheOldVersion()
    {
        // Arrange
        HttpClient client = CreateClient(UserRole.ADMIN);
        ReceiptResult created = await CreateReceiptWithFileAsync(client);
        Guid fileId = created.Files.Single().Id;
        byte[] legacyContent = Encoding.ASCII.GetBytes("%PDF-1.4 legacy");
        File.WriteAllBytes(Path.Combine(StoragePath, fileId.ToString()), legacyContent);
        await WithDbContext(async db =>
        {
            ReceiptFileEntity file = await db.ReceiptFiles.SingleAsync(f => f.Id == fileId);
            file.SizeBytes = null;
            file.Sha256 = null;
            file.StorageKind = null;
            file.StorageKey = null;
            file.UploadedAt = null;
            await db.SaveChangesAsync();
        });

        // Act
        HttpResponseMessage response = await client.GetAsync($"/receipts/{created.Id}/files/{fileId}");

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await response.Content.ReadAsByteArrayAsync()).ShouldBe(legacyContent);
        response.Content.Headers.ContentType?.MediaType.ShouldBe("application/pdf");
    }

    [Fact]
    public async Task GetFile_OfAMissingFile_ReturnsNotFound()
    {
        // Arrange
        HttpClient client = CreateClient(UserRole.ADMIN);
        ReceiptResult created = await CreateReceiptWithFileAsync(client);
        Guid fileId = created.Files.Single().Id;
        File.Delete(Path.Combine(StoragePath, fileId.ToString()));

        // Act
        HttpResponseMessage response = await client.GetAsync($"/receipts/{created.Id}/files/{fileId}");

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task HardDelete_RemovesTheFileFromTheStorage()
    {
        // Arrange
        HttpClient client = CreateClient(UserRole.ADMIN);
        ReceiptResult created = await CreateReceiptWithFileAsync(client);
        string path = Path.Combine(StoragePath, created.Files.Single().Id.ToString());
        File.Exists(path).ShouldBeTrue();

        // Act
        HttpResponseMessage response = await client.DeleteAsync($"/receipts/{created.Id}/hard");

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        File.Exists(path).ShouldBeFalse();
    }

    [Fact]
    public async Task Backfill_FillsTheMetadataOfFilesWithoutItAndLeavesMissingFilesAlone()
    {
        // Arrange
        HttpClient client = CreateClient(UserRole.ADMIN);
        ReceiptResult withFile = await CreateReceiptWithFileAsync(client);
        ReceiptResult withoutFile = await CreateReceiptWithFileAsync(client);
        Guid fileId = withFile.Files.Single().Id;
        Guid missingId = withoutFile.Files.Single().Id;
        byte[] legacyContent = Encoding.ASCII.GetBytes("%PDF-1.4 legacy content");
        File.WriteAllBytes(Path.Combine(StoragePath, fileId.ToString()), legacyContent);
        File.Delete(Path.Combine(StoragePath, missingId.ToString()));
        await WithDbContext(async db =>
        {
            foreach (ReceiptFileEntity file in await db.ReceiptFiles.Where(f => f.Id == fileId || f.Id == missingId).ToListAsync())
            {
                file.SizeBytes = null;
                file.Sha256 = null;
                file.StorageKind = null;
                file.StorageKey = null;
                file.UploadedAt = null;
            }

            await db.SaveChangesAsync();
        });

        // Act
        int first = await ReceiptFileBackfillService.RunForAllTenantsAsync(Factory.Services.GetRequiredService<IServiceScopeFactory>());
        int second = await ReceiptFileBackfillService.RunForAllTenantsAsync(Factory.Services.GetRequiredService<IServiceScopeFactory>());

        // Assert
        first.ShouldBeGreaterThanOrEqualTo(1);
        second.ShouldBe(0);
        await WithDbContext(async db =>
        {
            ReceiptFileEntity filled = await db.ReceiptFiles.SingleAsync(f => f.Id == fileId);
            filled.SizeBytes.ShouldBe(legacyContent.Length);
            filled.Sha256.ShouldBe(Convert.ToHexStringLower(SHA256.HashData(legacyContent)));
            filled.StorageKind.ShouldBe("local");
            filled.StorageKey.ShouldBe(fileId.ToString());
            filled.UploadedAt.ShouldBe(filled.CreatedAt);

            ReceiptFileEntity untouched = await db.ReceiptFiles.SingleAsync(f => f.Id == missingId);
            untouched.Sha256.ShouldBeNull();
            untouched.SizeBytes.ShouldBeNull();
        });
    }

    [Fact]
    public async Task OrphanCheck_ReportsMissingFilesAndOrphansWithoutChangingAnything()
    {
        // Arrange
        HttpClient client = CreateClient(UserRole.ADMIN);
        ReceiptResult kept = await CreateReceiptWithFileAsync(client);
        ReceiptResult lost = await CreateReceiptWithFileAsync(client);
        Guid lostId = lost.Files.Single().Id;
        File.Delete(Path.Combine(StoragePath, lostId.ToString()));
        string orphanKey = Guid.NewGuid().ToString();
        File.WriteAllText(Path.Combine(StoragePath, orphanKey), "orphan");

        try
        {
            // Act
            ReceiptFileOrphanCheckResult result = await ReceiptFileOrphanCheck.RunAsync(Factory.Services.GetRequiredService<IServiceScopeFactory>());

            // Assert
            result.MissingFileIds.ShouldContain(lostId.ToString());
            result.MissingFileIds.ShouldNotContain(kept.Files.Single().Id.ToString());
            result.OrphanStorageKeys.ShouldContain(orphanKey);
            result.OrphanStorageKeys.ShouldNotContain(kept.Files.Single().Id.ToString());
            File.Exists(Path.Combine(StoragePath, orphanKey)).ShouldBeTrue();
            File.Exists(Path.Combine(StoragePath, kept.Files.Single().Id.ToString())).ShouldBeTrue();
        }
        finally
        {
            File.Delete(Path.Combine(StoragePath, orphanKey));
        }
    }

    [Fact]
    public async Task FullBackup_RestoresTheReceiptFilesByteForByte()
    {
        // Arrange
        HttpClient client = CreateClient(UserRole.ADMIN);
        ReceiptResult created = await CreateReceiptWithFileAsync(client);
        Guid fileId = created.Files.Single().Id;
        string path = Path.Combine(StoragePath, fileId.ToString());
        HttpResponseMessage backup = await client.GetAsync("/backup?full=true");
        byte[] zip = await backup.Content.ReadAsByteArrayAsync();
        File.Delete(path);

        using MultipartFormDataContent content = new();
        ByteArrayContent zipContent = new(zip);
        zipContent.Headers.ContentType = new MediaTypeHeaderValue("application/zip");
        content.Add(zipContent, "file", "backup_full.zip");

        // Act
        HttpResponseMessage restore = await client.PostAsync("/backup/restore", content);

        // Assert
        backup.StatusCode.ShouldBe(HttpStatusCode.OK);
        using (MemoryStream memory = new(zip))
        using (System.IO.Compression.ZipArchive archive = new(memory, System.IO.Compression.ZipArchiveMode.Read))
            archive.GetEntry($"receipts/{fileId}").ShouldNotBeNull();
        restore.StatusCode.ShouldBe(HttpStatusCode.OK);
        File.ReadAllBytes(path).ShouldBe(MinimalPdfBytes);
    }

    [Fact]
    public async Task MaintenanceQueue_CollapsesRequestsMadeWhileOneIsPending()
    {
        // Arrange
        ReceiptFileMaintenanceQueue queue = new();

        // Act
        queue.RequestRun();
        queue.RequestRun();
        await queue.WaitForRequestAsync(CancellationToken.None);
        using CancellationTokenSource timeout = new(TimeSpan.FromMilliseconds(100));

        // Assert
        await Should.ThrowAsync<OperationCanceledException>(async () => await queue.WaitForRequestAsync(timeout.Token));
    }

    private static async Task<ReceiptResult> CreateReceiptWithFileAsync(HttpClient client)
    {
        using MultipartFormDataContent content = new()
        {
            { new StringContent("10.00"), "amount" },
            { new StringContent(DateTime.UtcNow.ToString("O")), "receiptDate" }
        };
        ByteArrayContent file = new(MinimalPdfBytes);
        file.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
        content.Add(file, "files", "receipt.pdf");

        HttpResponseMessage response = await client.PostAsync("/receipts", content);
        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        ReceiptResult? result = await response.Content.ReadFromJsonAsync<ReceiptResult>(
            new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web)
            {
                Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() }
            });
        result.ShouldNotBeNull();
        return result;
    }
}
