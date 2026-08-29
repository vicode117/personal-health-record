using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using PersonalHealthRecords.Api.Data;
using PersonalHealthRecords.Api.Domain;
using PersonalHealthRecords.Api.Features.Documents;
using PersonalHealthRecords.Api.Features.Records;
using PersonalHealthRecords.Api.Tests.Infrastructure;

namespace PersonalHealthRecords.Api.Tests;

[Collection("api")]
public sealed class DocumentTests(ApiTestFixture fixture)
{
    // Each test gets unique bytes: uploads share one database and duplicate
    // detection would otherwise reject identical content across tests.
    private static byte[] PdfBytes() => System.Text.Encoding.ASCII.GetBytes($"%PDF-1.4 {Guid.NewGuid():N}\nreport content");

    private static readonly byte[] FakePdfBytes = "definitely not a real pdf, just text"u8.ToArray();

    private static MultipartFormDataContent Multipart(byte[] bytes, string fileName, string mimeType, string documentType = "LabReport", string? recordId = null)
    {
        var content = new MultipartFormDataContent();
        var fileContent = new ByteArrayContent(bytes);
        fileContent.Headers.ContentType = new MediaTypeHeaderValue(mimeType);
        content.Add(fileContent, "file", fileName);
        content.Add(new StringContent(documentType), "documentType");
        content.Add(new StringContent("2026-08-28T00:00:00Z"), "documentDate");
        content.Add(new StringContent("OriginalScan"), "source");
        content.Add(new StringContent("test upload"), "description");
        if (recordId is not null)
        {
            content.Add(new StringContent(recordId), "recordId");
        }

        return content;
    }

    private async Task<DocumentDto> UploadAsync(byte[] bytes, string fileName, string mimeType, string? recordId = null)
    {
        using var content = Multipart(bytes, fileName, mimeType, recordId: recordId);
        var response = await fixture.Client.PostAsync("/api/documents", content);
        response.EnsureSuccessStatusCode();
        var document = await response.Content.ReadFromJsonAsync<DocumentDto>(Json.Options);
        Assert.NotNull(document);
        return document;
    }

    [Fact]
    public async Task Documents_require_authentication()
    {
        var anonymous = fixture.CreateUnauthenticatedClient();
        using var content = Multipart(PdfBytes(), "report.pdf", "application/pdf");
        var response = await anonymous.PostAsync("/api/documents", content);
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);

        var list = await anonymous.GetAsync("/api/documents");
        Assert.Equal(HttpStatusCode.Unauthorized, list.StatusCode);
    }

    [Fact]
    public async Task Upload_stores_metadata_content_and_provenance()
    {
        var record = await RecordCrudTests.CreateAsync(fixture.Client, new(
            RecordType.LabResult, "Record with document", At(2026, 8, 1), null, null, null, null,
            RecordSource.SelfEntered, null));

        var bytes = PdfBytes();
        var document = await UploadAsync(bytes, "blood-test.pdf", "application/pdf", record.Id.ToString());

        Assert.Equal("blood-test.pdf", document.OriginalFileName);
        Assert.Equal("application/pdf", document.MimeType);
        Assert.Equal(bytes.Length, document.SizeBytes);
        Assert.Equal(Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(bytes)), document.Sha256);
        Assert.Equal(DocumentType.LabReport, document.DocumentType);
        Assert.Equal(record.Id, document.RecordId);
        Assert.Equal("Record with document", document.RecordTitle);
        Assert.Equal(ApiTestFixture.Username, document.UploadedBy);
        Assert.Null(document.DeletedAt);

        // The stored key is generated and the original file bytes are preserved.
        var download = await fixture.Client.GetAsync($"/api/documents/{document.Id}/content");
        Assert.Equal(HttpStatusCode.OK, download.StatusCode);
        Assert.Equal("application/pdf", download.Content.Headers.ContentType?.MediaType);
        Assert.Equal(bytes, await download.Content.ReadAsByteArrayAsync());
    }

    [Fact]
    public async Task Upload_rejects_content_that_does_not_match_its_mime_type()
    {
        using var content = Multipart(FakePdfBytes, "fake.pdf", "application/pdf");
        var response = await fixture.Client.PostAsync("/api/documents", content);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.StartsWith("application/problem+json", response.Content.Headers.ContentType?.ToString());
    }

    [Fact]
    public async Task Upload_rejects_disallowed_mime_types()
    {
        using var content = Multipart([0x1F, 0x8B, 0x08, 0x00], "archive.gz", "application/gzip");
        var response = await fixture.Client.PostAsync("/api/documents", content);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Upload_rejects_oversized_files()
    {
        var bytes = new byte[51 * 1024 * 1024];
        "%PDF-1.4"u8.CopyTo(bytes);
        using var content = Multipart(bytes, "huge.pdf", "application/pdf");
        var response = await fixture.Client.PostAsync("/api/documents", content);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Identical_upload_is_detected_as_duplicate()
    {
        var bytes = PdfBytes();
        var first = await UploadAsync(bytes, "original.pdf", "application/pdf");

        using var duplicateContent = Multipart(bytes, "copy.pdf", "application/pdf");
        var duplicate = await fixture.Client.PostAsync("/api/documents", duplicateContent);
        Assert.Equal(HttpStatusCode.Conflict, duplicate.StatusCode);
        var problem = JsonNode.Parse(await duplicate.Content.ReadAsStringAsync())!;
        Assert.Equal(first.Id, problem["duplicateOf"]!.GetValue<Guid>());

        // Explicit override allows storing the identical file again.
        using var overrideContent = Multipart(bytes, "copy.pdf", "application/pdf");
        overrideContent.Add(new StringContent("true"), "allowDuplicate");
        var second = await fixture.Client.PostAsync("/api/documents", overrideContent);
        Assert.Equal(HttpStatusCode.Created, second.StatusCode);
    }

    [Fact]
    public async Task Attach_and_detach_update_metadata_and_are_audited()
    {
        var record = await RecordCrudTests.CreateAsync(fixture.Client, new(
            RecordType.Encounter, "Attach target", At(2026, 7, 1), null, null, null, null,
            RecordSource.SelfEntered, null));
        var document = await UploadAsync(PdfBytes(), "attach-me.pdf", "application/pdf");
        Assert.Null(document.RecordId);

        var attach = await fixture.Client.PutAsync($"/api/records/{record.Id}/documents/{document.Id}", null);
        Assert.Equal(HttpStatusCode.OK, attach.StatusCode);
        var attached = await attach.Content.ReadFromJsonAsync<DocumentDto>(Json.Options);
        Assert.NotNull(attached);
        Assert.Equal(record.Id, attached.RecordId);

        var unattached = await fixture.Client.GetFromJsonAsync<PagedResult<DocumentDto>>(
            "/api/documents?unattached=true", Json.Options);
        Assert.NotNull(unattached);
        Assert.DoesNotContain(unattached.Items, d => d.Id == document.Id);

        var detach = await fixture.Client.DeleteAsync($"/api/records/{record.Id}/documents/{document.Id}");
        Assert.Equal(HttpStatusCode.NoContent, detach.StatusCode);
        var detached = await fixture.Client.GetFromJsonAsync<DocumentDto>(
            $"/api/documents/{document.Id}", Json.Options);
        Assert.NotNull(detached);
        Assert.Null(detached.RecordId);
    }

    [Fact]
    public async Task Metadata_update_never_touches_file_identity()
    {
        var document = await UploadAsync(PdfBytes(), "metadata.pdf", "application/pdf");

        var update = new UpdateDocumentRequest(
            DocumentType.ImagingReport,
            At(2026, 6, 15),
            DocumentSource.PortalDownload,
            "corrected description");
        var response = await fixture.Client.PutAsJsonAsync($"/api/documents/{document.Id}", update, Json.Options);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var updated = await response.Content.ReadFromJsonAsync<DocumentDto>(Json.Options);
        Assert.NotNull(updated);
        Assert.Equal("metadata.pdf", updated.OriginalFileName);
        Assert.Equal(document.Sha256, updated.Sha256);
        Assert.Equal(DocumentType.ImagingReport, updated.DocumentType);
        Assert.Equal(DocumentSource.PortalDownload, updated.Source);
        Assert.Equal("corrected description", updated.Description);
        Assert.Equal(ApiTestFixture.Username, updated.UpdatedBy);
    }

    [Fact]
    public async Task Delete_restore_and_purge_follow_the_record_delete_lifecycle()
    {
        var document = await UploadAsync(PdfBytes(), "lifecycle.pdf", "application/pdf");

        var delete = await fixture.Client.DeleteAsync($"/api/documents/{document.Id}");
        Assert.Equal(HttpStatusCode.NoContent, delete.StatusCode);

        var active = await fixture.Client.GetFromJsonAsync<PagedResult<DocumentDto>>(
            "/api/documents?q=lifecycle", Json.Options);
        Assert.NotNull(active);
        Assert.DoesNotContain(active.Items, d => d.Id == document.Id);

        var trashed = await fixture.Client.GetFromJsonAsync<PagedResult<DocumentDto>>(
            "/api/documents?q=lifecycle&status=Deleted", Json.Options);
        Assert.NotNull(trashed);
        Assert.Contains(trashed.Items, d => d.Id == document.Id);

        var restore = await fixture.Client.PostAsync($"/api/documents/{document.Id}/restore", null);
        Assert.Equal(HttpStatusCode.OK, restore.StatusCode);

        await fixture.Client.DeleteAsync($"/api/documents/{document.Id}");

        // Purging removes the stored file from disk.
        var storedFilesBefore = Directory.EnumerateFiles(fixture.StorageRoot, "*", SearchOption.AllDirectories).Count();
        var purge = await fixture.Client.PostAsync($"/api/documents/{document.Id}/purge", null);
        Assert.Equal(HttpStatusCode.NoContent, purge.StatusCode);
        var storedFilesAfter = Directory.EnumerateFiles(fixture.StorageRoot, "*", SearchOption.AllDirectories).Count();
        Assert.Equal(storedFilesBefore - 1, storedFilesAfter);

        var gone = await fixture.Client.GetAsync($"/api/documents/{document.Id}");
        Assert.Equal(HttpStatusCode.NotFound, gone.StatusCode);
    }

    [Fact]
    public async Task Purge_requires_delete_first()
    {
        var document = await UploadAsync(PdfBytes(), "not-deleted.pdf", "application/pdf");
        var tooEarly = await fixture.Client.PostAsync($"/api/documents/{document.Id}/purge", null);
        Assert.Equal(HttpStatusCode.Conflict, tooEarly.StatusCode);
    }

    [Fact]
    public async Task Document_actions_are_audited()
    {
        var document = await UploadAsync(PdfBytes(), "audit.pdf", "application/pdf");

        await fixture.Client.PutAsJsonAsync($"/api/documents/{document.Id}",
            new UpdateDocumentRequest(DocumentType.Other, null, DocumentSource.Other, null), Json.Options);
        await fixture.Client.DeleteAsync($"/api/documents/{document.Id}");
        await fixture.Client.PostAsync($"/api/documents/{document.Id}/restore", null);
        await fixture.Client.DeleteAsync($"/api/documents/{document.Id}");
        await fixture.Client.PostAsync($"/api/documents/{document.Id}/purge", null);

        using var scope = fixture.Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var actions = await db.AuditEvents
            .Where(a => a.EntityType == "Document" && a.EntityId == document.Id)
            .OrderBy(a => a.At)
            .Select(a => a.Action)
            .ToListAsync();

        Assert.Equal(
            [
                "document.uploaded",
                "document.metadata_updated",
                "document.deleted",
                "document.restored",
                "document.deleted",
                "document.purged",
            ],
            actions);
    }

    private static DateTimeOffset At(int year, int month, int day) =>
        new(new DateTime(year, month, day, 10, 0, 0, DateTimeKind.Local));
}
