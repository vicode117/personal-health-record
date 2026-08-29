import { queryOptions, useMutation, useQueryClient } from "@tanstack/react-query";

import { api, assertOk, unwrap } from "./client";
import type { components } from "./generated/schema";

export type ExtractionRunDto = components["schemas"]["ExtractionRunDto"];
export type ExtractionCandidateDto = components["schemas"]["ExtractionCandidateDto"];
export type ExtractionRunStatus = components["schemas"]["ExtractionRunStatus"];
export type ReviewStatus = components["schemas"]["ReviewStatus"];

/** The candidate payload, as extracted: parsed JSON with per-type fields. */
export type CandidateFields = Record<string, unknown>;

export function extractionRunsOptions() {
  return queryOptions({
    queryKey: ["extraction", "runs"],
    queryFn: async ({ signal }) => unwrap(api.GET("/api/extraction-runs", { signal })),
  });
}

export function extractionCandidatesOptions(status?: ReviewStatus) {
  return queryOptions({
    queryKey: ["extraction", "candidates", status ?? "all"],
    queryFn: async ({ signal }) =>
      unwrap(
        api.GET("/api/extraction-candidates", {
          params: { query: status ? { status } : undefined },
          signal,
        }),
      ),
  });
}

export function useExtractDocument() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: async (documentId: string) =>
      unwrap(api.POST("/api/documents/{documentId}/extract", { params: { path: { documentId } } })),
    onSuccess: () => queryClient.invalidateQueries({ queryKey: ["extraction"] }),
  });
}

function invalidateCandidates(queryClient: ReturnType<typeof useQueryClient>) {
  queryClient.invalidateQueries({ queryKey: ["extraction"] });
}

export function useConfirmCandidate() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: async (id: string) => {
      const result = await api.POST("/api/extraction-candidates/{id}/confirm", { params: { path: { id } } });
      assertOk(result.response, result.error);
      return result.data;
    },
    onSuccess: (confirmed) => {
      invalidateCandidates(queryClient);
      if (confirmed?.id) queryClient.setQueryData(["extraction", "candidates", "all", confirmed.id], confirmed);
    },
  });
}

export function useCorrectCandidate() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: async (input: { id: string; fields: CandidateFields }) =>
      unwrap(api.POST("/api/extraction-candidates/{id}/correct", {
        params: { path: { id: input.id } },
        body: { fields: input.fields },
      })),
    onSuccess: () => invalidateCandidates(queryClient),
  });
}

export function useRejectCandidate() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: async (id: string) => {
      const result = await api.POST("/api/extraction-candidates/{id}/reject", { params: { path: { id } } });
      assertOk(result.response, result.error);
    },
    onSuccess: () => invalidateCandidates(queryClient),
  });
}
