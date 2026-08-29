using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using PersonalHealthRecords.Api.Data;
using PersonalHealthRecords.Api.Domain;
using PersonalHealthRecords.Api.Features.Ai;
using PersonalHealthRecords.Api.Features.Documents;
using PersonalHealthRecords.Api.Features.HealthData;
using PersonalHealthRecords.Api.Features.Records;
using PersonalHealthRecords.Api.Tests.Infrastructure;

namespace PersonalHealthRecords.Api.Tests;

[Collection("api")]
public sealed class AiExtractionTests(ApiTestFixture fixture)
{
    private static readonly JsonSerializerOptions JsonOpts = Json.Options;

    private async Task<Guid> UploadDocumentAsync()
    {
        using var content = new MultipartFormDataContent();
        var bytes = System.Text.Encoding.ASCII.GetBytes($"%PDF-1.4 lab report {Guid.NewGuid():N}");
        var fileContent = new ByteArrayContent(bytes);
        fileContent.Headers.ContentType = new("application/pdf");
        content.Add(fileContent, "file", $"report-{Guid.NewGuid():N}.pdf");
        content.Add(new StringContent("LabReport"), "documentType");
        content.Add(new StringContent("OriginalScan"), "source");
        var response = await fixture.Client.PostAsync("/api/documents", content);
        response.EnsureSuccessStatusCode();
        var document = await response.Content.ReadFromJsonAsync<DocumentDto>(JsonOpts);
        Assert.NotNull(document);
        return document.Id;
    }

    private async Task<ExtractionRunDto> ExtractAsync(Guid documentId)
    {
        var response = await fixture.Client.PostAsync($"/api/documents/{documentId}/extract", null);
        response.EnsureSuccessStatusCode();
        var run = await response.Content.ReadFromJsonAsync<ExtractionRunDto>(JsonOpts);
        Assert.NotNull(run);
        return run;
    }

    private async Task<PagedResult<ExtractionCandidateDto>> PendingCandidatesAsync()
    {
        var page = await fixture.Client.GetFromJsonAsync<PagedResult<ExtractionCandidateDto>>(
            "/api/extraction-candidates?status=Pending", JsonOpts);
        Assert.NotNull(page);
        return page;
    }

    [Fact]
    public async Task Extract_returns_503_when_ai_is_not_configured()
    {
        var documentId = await UploadDocumentAsync();
        var disabledFactory = fixture.Factory.WithWebHostBuilder(b => b.UseSetting("Ai:ApiKey", ""));
        using var disabledClient = disabledFactory.CreateClient();
        await disabledClient.PostAsJsonAsync("/api/auth/login",
            new { username = ApiTestFixture.Username, password = ApiTestFixture.Password });

        var response = await disabledClient.PostAsync($"/api/documents/{documentId}/extract", null);

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<JsonDocument>();
        Assert.Equal("AI is not configured.", problem!.RootElement.GetProperty("title").GetString());
    }

    [Fact]
    public async Task Extract_requires_authentication()
    {
        var anonymous = fixture.CreateUnauthenticatedClient();
        var response = await anonymous.PostAsync($"/api/documents/{Guid.NewGuid()}/extract", null);
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Extract_creates_pending_candidates_and_keeps_raw_response()
    {
        fixture.Ai.ChatResponse = """
            {"choices":[{"message":{"content":"```json\n{\"candidates\":[{\"entryType\":\"LabResult\",\"fields\":{\"testName\":\"Glucose\",\"value\":\"5.7\",\"unit\":\"mmol/L\",\"referenceRange\":\"3.9-5.6\",\"abnormalFlag\":\"High\",\"observedAt\":\"2026-08-28\"}},{\"entryType\":\"Allergy\",\"fields\":{\"substance\":\"Penicillin\",\"severity\":\"Severe\",\"reaction\":\"rash\"}}]}\n```"}}]}
            """;
        var documentId = await UploadDocumentAsync();

        var run = await ExtractAsync(documentId);

        Assert.Equal(ExtractionRunStatus.Completed, run.Status);
        Assert.Equal(2, run.CandidateCount);
        Assert.Equal("medical-extraction", run.PromptKey);
        Assert.Equal("1", run.PromptVersion);
        Assert.Equal(documentId, run.DocumentId);

        using var scope = fixture.Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var stored = await db.ExtractionRuns.Include(r => r.Candidates).FirstAsync(r => r.Id == run.Id);
        Assert.Contains("candidates", stored.RawResponse);

        var pending = await PendingCandidatesAsync();
        Assert.Contains(pending.Items, c => c.EntryType == "LabResult" && c.DisplayName.Contains("Glucose"));
        Assert.Contains(pending.Items, c => c.EntryType == "Allergy" && c.DisplayName.Contains("Penicillin"));

        // The prompt sent to the model is the embedded system prompt, not user medical content.
        Assert.NotNull(fixture.Ai.LastChatRequestBody);
        Assert.Contains("Never guess", fixture.Ai.LastChatRequestBody);
    }

    [Fact]
    public async Task Confirm_creates_the_real_entry_with_document_provenance()
    {
        var marker = Guid.NewGuid().ToString("N");
        fixture.Ai.ChatResponse = """
            {"choices":[{"message":{"content":"{\"candidates\":[{\"entryType\":\"LabResult\",\"fields\":{\"testName\":\"Hemoglobin MARKER\",\"value\":\"145\",\"unit\":\"g/L\",\"referenceRange\":\"130-175\",\"abnormalFlag\":\"Normal\",\"observedAt\":\"2026-08-20\"}}]}"}}]}
            """.Replace("MARKER", marker);
        var documentId = await UploadDocumentAsync();
        var run = await ExtractAsync(documentId);
        var pending = await PendingCandidatesAsync();
        var candidate = pending.Items.Single(c => c.RunId == run.Id && c.EntryType == "LabResult");

        var confirm = await fixture.Client.PostAsync($"/api/extraction-candidates/{candidate.Id}/confirm", null);

        Assert.Equal(HttpStatusCode.OK, confirm.StatusCode);
        var confirmed = await confirm.Content.ReadFromJsonAsync<ExtractionCandidateDto>(JsonOpts);
        Assert.NotNull(confirmed);
        Assert.Equal(ReviewStatus.Confirmed, confirmed.Status);
        Assert.NotNull(confirmed.ConfirmedEntryId);

        var labs = await fixture.Client.GetFromJsonAsync<PagedResult<LabResultDto>>(
            $"/api/lab-results?q={marker}", JsonOpts);
        var lab = labs!.Items.Single();
        Assert.Equal("145", lab.Value);
        Assert.Equal("g/L", lab.Unit);
        Assert.Equal("130-175", lab.ReferenceRange);
        Assert.Equal(AbnormalFlag.Normal, lab.AbnormalFlag);
        Assert.Equal(documentId, lab.SourceDocumentId);
        Assert.NotNull(lab.SourceDocumentFileName);

        var again = await fixture.Client.PostAsync($"/api/extraction-candidates/{candidate.Id}/confirm", null);
        Assert.Equal(HttpStatusCode.Conflict, again.StatusCode);
    }

    [Fact]
    public async Task Correct_applies_user_fields_and_marks_the_candidate_corrected()
    {
        fixture.Ai.ChatResponse = """
            {"choices":[{"message":{"content":"{\"candidates\":[{\"entryType\":\"Medication\",\"fields\":{\"name\":\"Amlodipin\",\"dose\":\"10 mg\"}}]}"}}]}
            """;
        var documentId = await UploadDocumentAsync();
        var run = await ExtractAsync(documentId);
        var pending = await PendingCandidatesAsync();
        var candidate = pending.Items.Single(c => c.RunId == run.Id && c.EntryType == "Medication");

        var correction = JsonContent.Create(new
        {
            fields = new { name = "Amlodipine", dose = "5 mg", frequency = "once daily" },
        });
        var correct = await fixture.Client.PostAsync($"/api/extraction-candidates/{candidate.Id}/correct", correction);

        Assert.Equal(HttpStatusCode.OK, correct.StatusCode);
        var corrected = await correct.Content.ReadFromJsonAsync<ExtractionCandidateDto>(JsonOpts);
        Assert.NotNull(corrected);
        Assert.Equal(ReviewStatus.Corrected, corrected.Status);
        Assert.NotNull(corrected.ConfirmedEntryId);

        using var scope = fixture.Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var medication = await db.Medications.SingleAsync(m => m.Id == corrected.ConfirmedEntryId);
        Assert.Equal("Amlodipine", medication.Name);
        Assert.Equal("5 mg", medication.Dose);
        Assert.Equal(documentId, medication.SourceDocumentId);
    }

    [Fact]
    public async Task Invalid_candidate_fields_are_rejected_and_the_candidate_stays_pending()
    {
        fixture.Ai.ChatResponse = """
            {"choices":[{"message":{"content":"{\"candidates\":[{\"entryType\":\"LabResult\",\"fields\":{\"testName\":\"\",\"value\":\"\"}}]}"}}]}
            """;
        var documentId = await UploadDocumentAsync();
        var run = await ExtractAsync(documentId);
        var pending = await PendingCandidatesAsync();
        var candidate = Assert.Single(pending.Items, c => c.RunId == run.Id);

        var confirm = await fixture.Client.PostAsync($"/api/extraction-candidates/{candidate.Id}/confirm", null);

        Assert.Equal(HttpStatusCode.BadRequest, confirm.StatusCode);
        var stillPending = await PendingCandidatesAsync();
        Assert.Contains(stillPending.Items, c => c.Id == candidate.Id);
    }

    [Fact]
    public async Task Reject_marks_the_candidate_rejected_without_creating_data()
    {
        fixture.Ai.ChatResponse = """
            {"choices":[{"message":{"content":"{\"candidates\":[{\"entryType\":\"Condition\",\"fields\":{\"name\":\"Common cold\"}}]}"}}]}
            """;
        var documentId = await UploadDocumentAsync();
        var run = await ExtractAsync(documentId);
        var pending = await PendingCandidatesAsync();
        var candidate = Assert.Single(pending.Items, c => c.RunId == run.Id);

        var reject = await fixture.Client.PostAsync($"/api/extraction-candidates/{candidate.Id}/reject", null);

        Assert.Equal(HttpStatusCode.OK, reject.StatusCode);
        var rejected = await reject.Content.ReadFromJsonAsync<ExtractionCandidateDto>(JsonOpts);
        Assert.NotNull(rejected);
        Assert.Equal(ReviewStatus.Rejected, rejected.Status);
        Assert.Null(rejected.ConfirmedEntryId);

        using var scope = fixture.Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        Assert.False(await db.Conditions.AnyAsync(c => c.Name == "Common cold"));
    }

    [Fact]
    public async Task Malformed_model_output_produces_a_completed_run_without_candidates()
    {
        fixture.Ai.ChatResponse = """{"choices":[{"message":{"content":"I could not find any structured data."}}]}""";
        var documentId = await UploadDocumentAsync();

        var run = await ExtractAsync(documentId);

        Assert.Equal(ExtractionRunStatus.Completed, run.Status);
        Assert.Equal(0, run.CandidateCount);
        Assert.NotNull(run.RawResponse);
    }

    [Fact]
    public void Parse_candidates_drops_unknown_and_malformed_entries()
    {
        var raw = """
            {"candidates":[
              {"entryType":"Horoscope","fields":{"sign":"Leo"}},
              {"entryType":"LabResult"},
              {"entryType":"Condition","fields":{"name":"Hypertension","status":"Active"}},
              "garbage"
            ]}
            """;

        var candidates = ExtractionService.ParseCandidates(raw);

        var condition = Assert.Single(candidates);
        Assert.Equal("Condition", condition.EntryType);
        Assert.Equal("Hypertension", condition.DisplayName);
    }
}
