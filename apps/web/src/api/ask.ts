import { queryOptions } from "@tanstack/react-query";

import { api, unwrap } from "./client";
import type { components } from "./generated/schema";

export type AskStatusDto = components["schemas"]["AskStatusDto"];

/** A source citation from an answer. The ask endpoint streams this inline (no schema). */
export type AskSource = {
  kind: string;
  refId: string;
  recordId: string | null;
  documentId: string | null;
  label: string;
  snippet: string;
};

export function askStatusOptions() {
  return queryOptions({
    queryKey: ["ask", "status"],
    queryFn: async ({ signal }) => unwrap(api.GET("/api/ask/status", { signal })),
  });
}

export function useReindex() {
  // Not a TanStack mutation: reindexing is a slow one-shot action handled by the caller.
  return async (): Promise<number> => {
    const response = await fetch("/api/ask/reindex", { method: "POST", credentials: "same-origin" });
    if (!response.ok) {
      const problem = (await response.json().catch(() => null)) as { title?: string; detail?: string } | null;
      throw new Error(problem?.detail ?? problem?.title ?? `Reindex failed (${response.status})`);
    }

    const result = (await response.json()) as { chunks: number };
    return result.chunks;
  };
}

export type AskEvent =
  | { type: "delta"; text: string }
  | { type: "sources"; sources: AskSource[] }
  | { type: "error"; message: string }
  | { type: "done" };

/**
 * Posts a question and parses the SSE stream into typed events.
 * Uses fetch streaming so the page can render deltas as they arrive.
 */
export async function* askStream(question: string, signal?: AbortSignal): AsyncGenerator<AskEvent> {
  const response = await fetch("/api/ask", {
    method: "POST",
    headers: { "Content-Type": "application/json" },
    body: JSON.stringify({ question }),
    credentials: "same-origin",
    signal,
  });

  if (!response.ok || !response.body) {
    throw new Error(`Ask failed (${response.status})`);
  }

  const reader = response.body.getReader();
  const decoder = new TextDecoder();
  let buffer = "";

  while (true) {
    const { done, value } = await reader.read();
    if (done) break;
    // Normalize CRLF so both standards-compliant and Windows-style streams parse.
    buffer += decoder.decode(value, { stream: true }).replace(/\r\n/g, "\n");

    let boundary: number;
    while ((boundary = buffer.indexOf("\n\n")) >= 0) {
      const rawEvent = buffer.slice(0, boundary);
      buffer = buffer.slice(boundary + 2);
      for (const line of rawEvent.split("\n")) {
        if (!line.startsWith("data: ")) continue;
        const data = line.slice("data: ".length);
        if (data === "[DONE]") {
          yield { type: "done" };
          continue;
        }
        const payload = JSON.parse(data) as { delta?: string; sources?: AskSource[]; error?: string };
        if (payload.delta !== undefined) yield { type: "delta", text: payload.delta };
        else if (payload.sources) yield { type: "sources", sources: payload.sources };
        else if (payload.error) yield { type: "error", message: payload.error };
      }
    }
  }
}
