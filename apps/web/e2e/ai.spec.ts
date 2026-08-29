import { expect, test } from "@playwright/test";

const candidateId = "11111111-1111-1111-1111-111111111111";
const runId = "22222222-2222-2222-2222-222222222222";

function pendingCandidate() {
  return {
    items: [
      {
        id: candidateId,
        runId,
        entryType: "LabResult",
        payload: { testName: "Glucose", value: "5.7", unit: "mmol/L", referenceRange: "3.9-5.6", abnormalFlag: "High" },
        displayName: "Glucose = 5.7",
        status: "Pending",
        confirmedEntryId: null,
        createdAt: "2026-08-29T00:00:00Z",
        reviewedAt: null,
        reviewedBy: null,
      },
    ],
    total: 1,
    page: 1,
    pageSize: 200,
  };
}

function emptyPage() {
  return { items: [], total: 0, page: 1, pageSize: 200 };
}

test("review queue confirms an AI candidate with corrections", async ({ page }) => {
  let confirmed = false;

  await page.route("**/api/extraction-candidates?status=Pending", async (route) =>
    route.fulfill({ json: confirmed ? emptyPage() : pendingCandidate() }));
  await page.route("**/api/extraction-runs", async (route) =>
    route.fulfill({
      json: {
        items: [{
          id: runId,
          documentId: "33333333-3333-3333-3333-333333333333",
          documentFileName: "blood-test.pdf",
          promptKey: "medical-extraction",
          promptVersion: "1",
          model: "test-model",
          status: "Completed",
          errorMessage: null,
          rawResponse: "{}",
          candidateCount: 1,
          createdAt: "2026-08-29T00:00:00Z",
          createdBy: "admin",
          completedAt: "2026-08-29T00:00:01Z",
        }],
        total: 1,
        page: 1,
        pageSize: 100,
      },
    }));

  await page.route(`**/api/extraction-candidates/${candidateId}/confirm`, async (route) => {
    confirmed = true;
    const item = {
      ...pendingCandidate().items[0]!,
      status: "Confirmed",
      confirmedEntryId: "44444444-4444-4444-4444-444444444444",
      reviewedAt: "2026-08-29T00:00:02Z",
      reviewedBy: "admin",
    };
    await route.fulfill({ json: item });
  });

  await page.goto("/");
  await page.getByLabel("Username").fill("admin");
  await page.getByLabel("Password").fill("changeme");
  await page.getByRole("button", { name: "Sign in" }).click();
  await expect(page.getByRole("heading", { name: "Dashboard" })).toBeVisible();

  await page.getByRole("link", { name: /Review now/ }).click();
  await expect(page.getByTestId("review-candidate")).toContainText("Glucose = 5.7");

  // Confirm without corrections.
  await page.getByRole("button", { name: "Confirm", exact: true }).click();
  await expect(page.getByText("Confirmed — added to your health data.")).toBeVisible();
  await expect(page.getByText("Nothing waiting for review.")).toBeVisible();
});

test("ask page streams an answer with sources", async ({ page }) => {
  const sseBody = [
    'data: {"delta":"Your records show "}',
    'data: {"delta":"a glucose of 5.7 mmol/L [1]."}',
    'data: {"sources":[{"kind":"lab_result","refId":"55555555-5555-5555-5555-555555555555","recordId":null,"documentId":"66666666-6666-6666-6666-666666666666","label":"Glucose = 5.7 mmol/L","snippet":"Lab result: Glucose = 5.7 mmol/L"}]}',
    "data: [DONE]",
    "",
    "",
  ].join("\r\n");

  await page.route("**/api/ask/status", async (route) =>
    route.fulfill({ json: { aiEnabled: true, indexedChunks: 12, embeddingModel: "test-embedding" } }));
  await page.route("**/api/ask", async (route) =>
    route.fulfill({
      status: 200,
      headers: { "Content-Type": "text/event-stream" },
      body: sseBody,
    }));

  await page.goto("/");
  await page.getByLabel("Username").fill("admin");
  await page.getByLabel("Password").fill("changeme");
  await page.getByRole("button", { name: "Sign in" }).click();
  await expect(page.getByRole("heading", { name: "Dashboard" })).toBeVisible();

  await page.getByRole("navigation").getByRole("link", { name: "Ask" }).click();
  await expect(page.getByText("12 indexed entries")).toBeVisible();

  await page.getByLabel("Question").fill("What is my glucose?");
  await page.getByRole("button", { name: "Ask" }).click();

  await expect(page.getByText("Your records show a glucose of 5.7 mmol/L [1].")).toBeVisible();
  await expect(page.getByRole("heading", { name: "Sources" })).toBeVisible();
  await expect(page.getByRole("link", { name: "Glucose = 5.7 mmol/L" })).toHaveAttribute(
    "href",
    "/api/documents/66666666-6666-6666-6666-666666666666/content",
  );
});
