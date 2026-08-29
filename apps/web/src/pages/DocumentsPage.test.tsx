import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { render, screen } from "@testing-library/react";
import { MemoryRouter } from "react-router";
import { beforeEach, describe, expect, it, vi } from "vitest";

import { api } from "@/api/client";
import type { DocumentDto } from "@/api/queries";
import { DocumentsPage } from "./DocumentsPage";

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

function document(overrides: Partial<DocumentDto>): DocumentDto {
  return {
    id: "00000000-0000-0000-0000-000000000000",
    originalFileName: "report.pdf",
    mimeType: "application/pdf",
    sizeBytes: 2048,
    sha256: "a".repeat(64),
    documentType: "LabReport",
    documentDate: null,
    source: "OriginalScan",
    description: null,
    recordId: null,
    recordTitle: null,
    uploadedAt: "2026-08-28T00:00:00Z",
    uploadedBy: null,
    updatedAt: null,
    updatedBy: null,
    deletedAt: null,
    ...overrides,
  };
}

const mockGet = vi.mocked(api.GET);

function renderPage(url = "/documents") {
  const client = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  return render(
    <QueryClientProvider client={client}>
      <MemoryRouter initialEntries={[url]}>
        <DocumentsPage />
      </MemoryRouter>
    </QueryClientProvider>,
  );
}

describe("DocumentsPage", () => {
  beforeEach(() => {
    mockGet.mockReset();
  });

  it("lists documents with download links and metadata", async () => {
    mockGet.mockImplementation(async (path: string) => {
      if (path === "/api/documents") {
        return ok({
          items: [
            document({ id: "1", originalFileName: "blood-test.pdf", sizeBytes: 2048 }),
            document({ id: "2", originalFileName: "xray.jpg", documentType: "ImagingReport", sizeBytes: 5120, recordId: "r1", recordTitle: "CT report" }),
          ],
          total: 2,
          page: 1,
          pageSize: 20,
        }) as never;
      }
      throw new Error(`unexpected GET ${path}`);
    });

    renderPage();

    expect(await screen.findByText("blood-test.pdf")).toBeInTheDocument();
    expect(screen.getByText("xray.jpg")).toBeInTheDocument();
    expect(screen.getByText("2.0 KB")).toBeInTheDocument();
    expect(screen.getByText("Lab report")).toBeInTheDocument();
    expect(screen.getByText("Imaging report")).toBeInTheDocument();

    const recordLink = screen.getByRole("link", { name: "CT report" });
    expect(recordLink).toHaveAttribute("href", "/records/r1");

    const download = screen.getAllByRole("link", { name: /download/i })[0];
    expect(download).toHaveAttribute("href", "/api/documents/1/content");
  });

  it("passes the search filter to the API", async () => {
    mockGet.mockImplementation(async (path: string) => {
      if (path === "/api/documents") {
        return ok({ items: [], total: 0, page: 1, pageSize: 20 }) as never;
      }
      throw new Error(`unexpected GET ${path}`);
    });

    renderPage("/documents?q=blood");

    await screen.findByText("No documents match these filters.");
    expect(mockGet).toHaveBeenCalledWith(
      "/api/documents",
      expect.objectContaining({
        params: { query: expect.objectContaining({ q: "blood", status: "Active" }) },
      }),
    );
  });
});
