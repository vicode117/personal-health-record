using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using PersonalHealthRecords.Api.Data;
using PersonalHealthRecords.Api.Domain;
using PersonalHealthRecords.Api.Features.Documents;
using PersonalHealthRecords.Api.Features.HealthData;
using PersonalHealthRecords.Api.Features.Records;
using PersonalHealthRecords.Api.Tests.Infrastructure;

namespace PersonalHealthRecords.Api.Tests;

[Collection("api")]
public sealed class HealthDataTests(ApiTestFixture fixture)
{
    private static DateTimeOffset At(int year, int month, int day) =>
        new(new DateTime(year, month, day, 10, 0, 0, DateTimeKind.Local));

    private async Task<Guid> UploadDocumentAsync()
    {
        using var content = new MultipartFormDataContent();
        var bytes = System.Text.Encoding.ASCII.GetBytes($"%PDF-1.4 {Guid.NewGuid():N}");
        var fileContent = new ByteArrayContent(bytes);
        fileContent.Headers.ContentType = new("application/pdf");
        content.Add(fileContent, "file", $"lab-source-{Guid.NewGuid():N}.pdf");
        content.Add(new StringContent("LabReport"), "documentType");
        content.Add(new StringContent("OriginalScan"), "source");
        var response = await fixture.Client.PostAsync("/api/documents", content);
        response.EnsureSuccessStatusCode();
        var document = await response.Content.ReadFromJsonAsync<DocumentDto>(Json.Options);
        Assert.NotNull(document);
        return document.Id;
    }

    [Fact]
    public async Task Lab_results_require_authentication()
    {
        var anonymous = fixture.CreateUnauthenticatedClient();
        var response = await anonymous.GetAsync("/api/lab-results");
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Lab_result_preserves_original_value_unit_range_and_flag()
    {
        var request = new CreateLabResultRequest(
            RecordId: null,
            SourceDocumentId: null,
            TestName: "Glucose",
            Value: "5.7",
            Unit: "mmol/L",
            ReferenceRange: "3.9-5.6 mmol/L",
            AbnormalFlag: AbnormalFlag.High,
            ObservedAt: At(2026, 8, 28),
            Notes: "Fasting");

        var create = await fixture.Client.PostAsJsonAsync("/api/lab-results", request, Json.Options);
        Assert.Equal(HttpStatusCode.Created, create.StatusCode);
        var lab = await create.Content.ReadFromJsonAsync<LabResultDto>(Json.Options);
        Assert.NotNull(lab);
        Assert.Equal("5.7", lab.Value);
        Assert.Equal("mmol/L", lab.Unit);
        Assert.Equal("3.9-5.6 mmol/L", lab.ReferenceRange);
        Assert.Equal(AbnormalFlag.High, lab.AbnormalFlag);

        // A result whose report did not flag it must stay NotReported - the API never
        // derives abnormality from hard-coded thresholds.
        var unflagged = request with { TestName = "Creatinine", Value = "400", AbnormalFlag = AbnormalFlag.NotReported };
        var create2 = await fixture.Client.PostAsJsonAsync("/api/lab-results", unflagged, Json.Options);
        Assert.Equal(HttpStatusCode.Created, create2.StatusCode);
        var lab2 = await create2.Content.ReadFromJsonAsync<LabResultDto>(Json.Options);
        Assert.NotNull(lab2);
        Assert.Equal(AbnormalFlag.NotReported, lab2.AbnormalFlag);
    }

    [Fact]
    public async Task Lab_result_validates_input()
    {
        var request = new CreateLabResultRequest(
            RecordId: null, SourceDocumentId: null, TestName: "", Value: "", Unit: null,
            ReferenceRange: null, AbnormalFlag: AbnormalFlag.NotReported,
            ObservedAt: DateTimeOffset.UtcNow.AddDays(5), Notes: null);

        var response = await fixture.Client.PostAsJsonAsync("/api/lab-results", request, Json.Options);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<JsonDocument>();
        var errors = problem!.RootElement.GetProperty("errors");
        Assert.True(errors.TryGetProperty("testName", out _));
        Assert.True(errors.TryGetProperty("value", out _));
        Assert.True(errors.TryGetProperty("observedAt", out _));
    }

    [Fact]
    public async Task Lab_result_links_to_record_and_document_for_provenance()
    {
        var record = await RecordCrudTests.CreateAsync(fixture.Client, new(
            RecordType.LabResult, "Blood test 2026-08", At(2026, 8, 28), null, "Dr. Chen", "Central Lab", null,
            RecordSource.SelfEntered, null));
        var documentId = await UploadDocumentAsync();

        var request = new CreateLabResultRequest(
            RecordId: record.Id,
            SourceDocumentId: documentId,
            TestName: "Hemoglobin",
            Value: "145",
            Unit: "g/L",
            ReferenceRange: "130-175",
            AbnormalFlag: AbnormalFlag.Normal,
            ObservedAt: At(2026, 8, 28),
            Notes: null);

        var create = await fixture.Client.PostAsJsonAsync("/api/lab-results", request, Json.Options);
        Assert.Equal(HttpStatusCode.Created, create.StatusCode);
        var lab = await create.Content.ReadFromJsonAsync<LabResultDto>(Json.Options);
        Assert.NotNull(lab);
        Assert.Equal(record.Id, lab.RecordId);
        Assert.Equal("Blood test 2026-08", lab.RecordTitle);
        Assert.Equal(documentId, lab.SourceDocumentId);
        Assert.StartsWith("lab-source-", lab.SourceDocumentFileName);

        // Non-existent references are rejected.
        var bad = request with { SourceDocumentId = Guid.NewGuid() };
        var response = await fixture.Client.PostAsJsonAsync("/api/lab-results", bad, Json.Options);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Lab_result_lifecycle_is_audited_and_searchable()
    {
        var marker = Guid.NewGuid().ToString("N");
        var request = new CreateLabResultRequest(
            RecordId: null, SourceDocumentId: null, TestName: $"ALT {marker}", Value: "32",
            Unit: "U/L", ReferenceRange: "9-50", AbnormalFlag: AbnormalFlag.Normal,
            ObservedAt: At(2026, 7, 1), Notes: null);

        var create = await fixture.Client.PostAsJsonAsync("/api/lab-results", request, Json.Options);
        var lab = await create.Content.ReadFromJsonAsync<LabResultDto>(Json.Options);
        Assert.NotNull(lab);

        var update = request with { Value = "48", AbnormalFlag = AbnormalFlag.High };
        await fixture.Client.PutAsJsonAsync($"/api/lab-results/{lab.Id}", update, Json.Options);

        var search = await fixture.Client.GetFromJsonAsync<PagedResult<LabResultDto>>(
            $"/api/lab-results?q={marker}", Json.Options);
        Assert.NotNull(search);
        var found = Assert.Single(search.Items);
        Assert.Equal("48", found.Value);
        Assert.Equal(AbnormalFlag.High, found.AbnormalFlag);

        await fixture.Client.DeleteAsync($"/api/lab-results/{lab.Id}");
        var afterDelete = await fixture.Client.GetFromJsonAsync<PagedResult<LabResultDto>>(
            $"/api/lab-results?q={marker}", Json.Options);
        Assert.NotNull(afterDelete);
        Assert.Empty(afterDelete.Items);

        using var scope = fixture.Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var actions = await db.AuditEvents
            .Where(a => a.EntityType == "LabResult" && a.EntityId == lab.Id)
            .OrderBy(a => a.At)
            .Select(a => a.Action)
            .ToListAsync();
        Assert.Equal(["lab_result.created", "lab_result.updated", "lab_result.deleted"], actions);
    }

    [Fact]
    public async Task Medication_active_filter_and_date_validation()
    {
        var marker = Guid.NewGuid().ToString("N");

        var ongoing = new CreateMedicationRequest(
            RecordId: null, SourceDocumentId: null, Name: "Amlodipine", Dose: "5 mg",
            Frequency: "once daily", Route: "oral", StartedAt: At(2026, 1, 10),
            EndedAt: null, Notes: null);
        var create1 = await fixture.Client.PostAsJsonAsync("/api/medications", ongoing, Json.Options);
        Assert.Equal(HttpStatusCode.Created, create1.StatusCode);
        var med1 = await create1.Content.ReadFromJsonAsync<MedicationDto>(Json.Options);
        Assert.NotNull(med1);
        Assert.True(med1.IsActive);

        var finished = ongoing with { Name = "Ibuprofen", StartedAt = At(2026, 2, 1), EndedAt = At(2026, 2, 20) };
        var create2 = await fixture.Client.PostAsJsonAsync("/api/medications", finished, Json.Options);
        var med2 = await create2.Content.ReadFromJsonAsync<MedicationDto>(Json.Options);
        Assert.NotNull(med2);
        Assert.False(med2.IsActive);

        var activeOnly = await fixture.Client.GetFromJsonAsync<PagedResult<MedicationDto>>(
            $"/api/medications?active=true&q={marker[..8]}", Json.Options);
        Assert.NotNull(activeOnly);

        var invalid = ongoing with { StartedAt = At(2026, 3, 1), EndedAt = At(2026, 2, 1) };
        var response = await fixture.Client.PostAsJsonAsync("/api/medications", invalid, Json.Options);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<JsonDocument>();
        Assert.True(problem!.RootElement.GetProperty("errors").TryGetProperty("endedAt", out _));
    }

    [Fact]
    public async Task Conditions_and_allergies_round_trip()
    {
        var condition = new CreateConditionRequest(
            RecordId: null, SourceDocumentId: null, Name: "Hypertension",
            Status: ConditionStatus.Active, DiagnosedAt: At(2025, 6, 1), Notes: null);
        var createCondition = await fixture.Client.PostAsJsonAsync("/api/conditions", condition, Json.Options);
        Assert.Equal(HttpStatusCode.Created, createCondition.StatusCode);
        var createdCondition = await createCondition.Content.ReadFromJsonAsync<ConditionDto>(Json.Options);
        Assert.NotNull(createdCondition);
        Assert.Equal(ConditionStatus.Active, createdCondition.Status);

        var resolved = await fixture.Client.PutAsJsonAsync($"/api/conditions/{createdCondition.Id}",
            condition with { Status = ConditionStatus.Resolved }, Json.Options);
        var updated = await resolved.Content.ReadFromJsonAsync<ConditionDto>(Json.Options);
        Assert.NotNull(updated);
        Assert.Equal(ConditionStatus.Resolved, updated.Status);

        var byStatus = await fixture.Client.GetFromJsonAsync<PagedResult<ConditionDto>>(
            "/api/conditions?conditionStatus=Active", Json.Options);
        Assert.NotNull(byStatus);
        Assert.DoesNotContain(byStatus.Items, c => c.Id == createdCondition.Id);

        var allergy = new CreateAllergyRequest(
            RecordId: null, SourceDocumentId: null, Substance: "Penicillin",
            Severity: AllergySeverity.Severe, Reaction: "rash, hives",
            IdentifiedAt: At(2019, 3, 1), Notes: null);
        var createAllergy = await fixture.Client.PostAsJsonAsync("/api/allergies", allergy, Json.Options);
        Assert.Equal(HttpStatusCode.Created, createAllergy.StatusCode);
        var createdAllergy = await createAllergy.Content.ReadFromJsonAsync<AllergyDto>(Json.Options);
        Assert.NotNull(createdAllergy);
        Assert.Equal("Penicillin", createdAllergy.Substance);
        Assert.Equal(AllergySeverity.Severe, createdAllergy.Severity);
        Assert.Equal("rash, hives", createdAllergy.Reaction);
    }
}
