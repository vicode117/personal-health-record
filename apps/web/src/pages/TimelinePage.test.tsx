import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { render, screen, waitFor } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { MemoryRouter } from "react-router";
import { beforeEach, describe, expect, it, vi } from "vitest";

import { api } from "@/api/client";
import type { RecordDto } from "@/api/queries";
import { TimelinePage } from "./TimelinePage";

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

function record(overrides: Partial<RecordDto>): RecordDto {
  return {
    id: "00000000-0000-0000-0000-000000000000",
    recordType: "Encounter",
    title: "Untitled",
    occurredAt: "2026-08-01T00:00:00Z",
    recordedAt: null,
    provider: null,
    facility: null,
    summary: null,
    source: "SelfEntered",
    tags: [],
    createdAt: "2026-08-01T00:00:00Z",
    createdBy: null,
    updatedAt: null,
    updatedBy: null,
    deletedAt: null,
    deletedBy: null,
    ...overrides,
  };
}

function renderPage(url = "/") {
  const client = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  return render(
    <QueryClientProvider client={client}>
      <MemoryRouter initialEntries={[url]}>
        <TimelinePage />
      </MemoryRouter>
    </QueryClientProvider>,
  );
}

const mockGet = vi.mocked(api.GET);

describe("TimelinePage", () => {
  beforeEach(() => {
    mockGet.mockReset();
  });

  it("renders records grouped newest first", async () => {
    mockGet.mockImplementation(async (path: string) => {
      if (path === "/api/records") {
        return ok({
          items: [
            record({ id: "1", title: "New visit", occurredAt: "2026-08-20T09:00:00Z" }),
            record({ id: "2", title: "Old visit", occurredAt: "2026-01-05T09:00:00Z" }),
          ],
          total: 2,
          page: 1,
          pageSize: 20,
        }) as never;
      }
      if (path === "/api/tags") {
        return ok([]) as never;
      }
      throw new Error(`unexpected GET ${path}`);
    });

    renderPage();

    const items = await screen.findAllByTestId("timeline-item");
    await waitFor(() => expect(items).toHaveLength(2));
    expect(items[0]).toHaveTextContent("New visit");
    expect(items[1]).toHaveTextContent("Old visit");
    expect(await screen.findByText("Aug 20, 2026")).toBeInTheDocument();
  });

  it("searches through the q URL parameter", async () => {
    mockGet.mockImplementation(async (path: string, init?: { params: { query?: Record<string, unknown> } }) => {
      if (path === "/api/records") {
        const q = init?.params?.query?.q;
        return ok({
          items: q === "blood" ? [record({ id: "3", title: "Blood panel", recordType: "LabResult" })] : [],
          total: q === "blood" ? 1 : 0,
          page: 1,
          pageSize: 20,
        }) as never;
      }
      if (path === "/api/tags") {
        return ok([]) as never;
      }
      throw new Error(`unexpected GET ${path}`);
    });

    renderPage("/?q=blood");

    expect(await screen.findByText("Blood panel")).toBeInTheDocument();
    expect(mockGet).toHaveBeenCalledWith(
      "/api/records",
      expect.objectContaining({ params: { query: expect.objectContaining({ q: "blood", status: "Active" }) } }),
    );
  });

  it("shows an empty state with a create link when no records exist", async () => {
    mockGet.mockImplementation(async (path: string) => {
      if (path === "/api/records") {
        return ok({ items: [], total: 0, page: 1, pageSize: 20 }) as never;
      }
      if (path === "/api/tags") {
        return ok([]) as never;
      }
      throw new Error(`unexpected GET ${path}`);
    });

    renderPage();

    expect(await screen.findByText("No records yet.")).toBeInTheDocument();
    expect(screen.getByRole("link", { name: "Add your first record" })).toHaveAttribute("href", "/records/new");
  });

  it("updates the search input into the URL (debounced)", async () => {
    mockGet.mockImplementation(async (path: string) => {
      if (path === "/api/records") {
        return ok({ items: [], total: 0, page: 1, pageSize: 20 }) as never;
      }
      if (path === "/api/tags") {
        return ok([]) as never;
      }
      throw new Error(`unexpected GET ${path}`);
    });

    const user = userEvent.setup();
    renderPage();

    await user.type(await screen.findByLabelText("Search records"), "glucose");
    await waitFor(
      () => {
        expect(mockGet).toHaveBeenCalledWith(
          "/api/records",
          expect.objectContaining({ params: { query: expect.objectContaining({ q: "glucose" }) } }),
        );
      },
      { timeout: 2000 },
    );
  });
});
