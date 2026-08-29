import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { render, screen } from "@testing-library/react";
import { MemoryRouter } from "react-router";
import { beforeEach, describe, expect, it, vi } from "vitest";

import { api } from "@/api/client";
import type { LabResultDto } from "@/api/healthData";
import { LabResultsPage } from "./LabResultsPage";

vi.mock("@/api/client", () => ({
  api: {
    GET: vi.fn(),
    POST: vi.fn(),
    PUT: vi.fn(),
    DELETE: vi.fn(),
  },
  unwrap: vi.fn(async (call: Promise<{ data?: unknown; response: Response }>) => {
    const result = await call;
    if (!result.response.ok) throw new Error(`Request failed (${result.response.status})`);
    return result.data;
  }),
  assertOk: vi.fn(),
  HttpError: class HttpError extends Error {},
}));

function ok(data: unknown) {
  return { data, response: new Response(null, { status: 200 }) };
}

function labResult(overrides: Partial<LabResultDto>): LabResultDto {
  return {
    id: "00000000-0000-0000-0000-000000000000",
    recordId: null,
    recordTitle: null,
    sourceDocumentId: null,
    sourceDocumentFileName: null,
    testName: "Glucose",
    value: "5.7",
    unit: "mmol/L",
    referenceRange: "3.9-5.6 mmol/L",
    abnormalFlag: "High",
    observedAt: "2026-08-28T00:00:00Z",
    notes: null,
    createdAt: "2026-08-28T00:00:00Z",
    createdBy: null,
    updatedAt: null,
    updatedBy: null,
    deletedAt: null,
    ...overrides,
  };
}

const mockGet = vi.mocked(api.GET);

function renderPage() {
  const client = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  return render(
    <QueryClientProvider client={client}>
      <MemoryRouter initialEntries={["/health/labs"]}>
        <LabResultsPage />
      </MemoryRouter>
    </QueryClientProvider>,
  );
}

describe("LabResultsPage", () => {
  beforeEach(() => {
    mockGet.mockReset();
  });

  it("renders values with original units, ranges and flags", async () => {
    mockGet.mockImplementation(async (path: string) => {
      if (path === "/api/lab-results") {
        return ok({
          items: [
            labResult({
              id: "1",
              testName: "Glucose",
              value: "5.7",
              unit: "mmol/L",
              referenceRange: "3.9-5.6 mmol/L",
              abnormalFlag: "High",
              recordId: "r1",
              recordTitle: "Blood test",
              sourceDocumentId: "d1",
              sourceDocumentFileName: "blood-test.pdf",
            }),
            labResult({
              id: "2",
              testName: "Creatinine",
              value: "400",
              unit: "µmol/L",
              referenceRange: null,
              abnormalFlag: "NotReported",
            }),
          ],
          total: 2,
          page: 1,
          pageSize: 100,
        }) as never;
      }
      throw new Error(`unexpected GET ${path}`);
    });

    renderPage();

    const names = await screen.findAllByTestId("lab-test-name");
    expect(names).toHaveLength(2);
    expect(names[0]!).toHaveTextContent("Glucose");
    expect(screen.getByText("5.7")).toBeInTheDocument();
    expect(screen.getByText("mmol/L")).toBeInTheDocument();
    expect(screen.getByText("Reference range (from report): 3.9-5.6 mmol/L")).toBeInTheDocument();
    expect(screen.getByText("High")).toBeInTheDocument();
    // A result the report did not flag stays "Not reported" - never auto-labelled.
    expect(screen.getByText("Not reported")).toBeInTheDocument();
    expect(screen.getByRole("link", { name: "Blood test" })).toHaveAttribute("href", "/records/r1");
    expect(screen.getByRole("link", { name: "blood-test.pdf" })).toHaveAttribute("href", "/api/documents/d1/content");
  });

  it("shows an empty state without data", async () => {
    mockGet.mockImplementation(async (path: string) => {
      if (path === "/api/lab-results") {
        return ok({ items: [], total: 0, page: 1, pageSize: 100 }) as never;
      }
      throw new Error(`unexpected GET ${path}`);
    });

    renderPage();

    expect(await screen.findByText("No lab results yet.")).toBeInTheDocument();
  });
});
