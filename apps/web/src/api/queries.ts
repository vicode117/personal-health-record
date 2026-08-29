import { queryOptions, useMutation, useQueryClient } from "@tanstack/react-query";

import { api, assertOk, unwrap } from "./client";
import type { components } from "./generated/schema";

export type RecordDto = components["schemas"]["RecordDto"];
export type RecordType = components["schemas"]["RecordType"];
export type RecordSource = components["schemas"]["RecordSource"];
export type TagDto = components["schemas"]["TagDto"];
export type AuditEventDto = components["schemas"]["AuditEventDto"];
export type RecordPage = components["schemas"]["PagedResultOfRecordDto"];
export type MeResponse = components["schemas"]["MeResponse"];

export const RECORD_TYPES = [
  "Encounter",
  "LabResult",
  "ImagingReport",
  "Medication",
  "Vaccination",
  "Procedure",
  "Hospitalization",
  "VitalSigns",
  "Note",
  "Other",
] as const satisfies readonly RecordType[];

export const RECORD_SOURCES = ["SelfEntered", "ImportedDocument", "Other"] as const satisfies readonly RecordSource[];

export const recordTypeLabels: Record<RecordType, string> = {
  Encounter: "Encounter",
  LabResult: "Lab result",
  ImagingReport: "Imaging report",
  Medication: "Medication",
  Vaccination: "Vaccination",
  Procedure: "Procedure",
  Hospitalization: "Hospitalization",
  VitalSigns: "Vital signs",
  Note: "Note",
  Other: "Other",
};

export const recordSourceLabels: Record<RecordSource, string> = {
  SelfEntered: "Self-entered",
  ImportedDocument: "Imported document",
  Other: "Other",
};

export const auditActionLabels: Record<string, string> = {
  "record.created": "Created",
  "record.updated": "Updated",
  "record.deleted": "Deleted",
  "record.restored": "Restored",
  "record.purged": "Permanently deleted",
};

/** Wire format for record create/update, matching the backend contract. */
export type RecordInput = {
  recordType: RecordType;
  title: string;
  occurredAt: string;
  recordedAt: string | null;
  provider: string | null;
  facility: string | null;
  summary: string | null;
  source: RecordSource;
  tags: string[] | null;
};

export type RecordFilters = {
  q?: string;
  type?: RecordType;
  tag?: string;
  provider?: string;
  facility?: string;
  from?: string;
  to?: string;
  page?: number;
  status?: "Active" | "Deleted";
};

export const PAGE_SIZE = 20;

export function recordsListOptions(filters: RecordFilters) {
  const { status = "Active", ...rest } = filters;
  return queryOptions({
    queryKey: ["records", "list", status, rest],
    queryFn: async ({ signal }) =>
      unwrap(
        api.GET("/api/records", {
          params: { query: { ...rest, status, pageSize: PAGE_SIZE } },
          signal,
        }),
      ),
  });
}

export function recordOptions(id: string) {
  return queryOptions({
    queryKey: ["records", "detail", id],
    queryFn: async ({ signal }) =>
      unwrap(api.GET("/api/records/{id}", { params: { path: { id } }, signal })),
  });
}

export function recordAuditOptions(id: string) {
  return queryOptions({
    queryKey: ["records", "detail", id, "audit"],
    queryFn: async ({ signal }) =>
      unwrap(api.GET("/api/records/{id}/audit-events", { params: { path: { id } }, signal })),
  });
}

export function tagsOptions() {
  return queryOptions({
    queryKey: ["tags"],
    queryFn: async ({ signal }) => unwrap(api.GET("/api/tags", { signal })),
  });
}

export function meOptions() {
  return queryOptions({
    queryKey: ["auth", "me"],
    staleTime: 5 * 60 * 1000,
    queryFn: async ({ signal }) =>
      unwrap(api.GET("/api/auth/me", { signal })),
  });
}

function invalidateRecordData(queryClient: ReturnType<typeof useQueryClient>) {
  queryClient.invalidateQueries({ queryKey: ["records"] });
  queryClient.invalidateQueries({ queryKey: ["tags"] });
}

export function useCreateRecord() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: async (input: RecordInput) => unwrap(api.POST("/api/records", { body: input })),
    onSuccess: (created) => {
      invalidateRecordData(queryClient);
      queryClient.setQueryData(["records", "detail", created.id], created);
    },
  });
}

export function useUpdateRecord(id: string) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: async (input: RecordInput) =>
      unwrap(api.PUT("/api/records/{id}", { params: { path: { id } }, body: input })),
    onSuccess: (updated) => {
      invalidateRecordData(queryClient);
      queryClient.setQueryData(["records", "detail", id], updated);
    },
  });
}

export function useDeleteRecord() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: async (id: string) => {
      const { response, error } = await api.DELETE("/api/records/{id}", { params: { path: { id } } });
      assertOk(response, error);
    },
    onSuccess: () => invalidateRecordData(queryClient),
  });
}

export function useRestoreRecord() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: async (id: string) =>
      unwrap(api.POST("/api/records/{id}/restore", { params: { path: { id } } })),
    onSuccess: (restored) => {
      invalidateRecordData(queryClient);
      queryClient.setQueryData(["records", "detail", restored.id], restored);
    },
  });
}

export function usePurgeRecord() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: async (id: string) => {
      const { response, error } = await api.POST("/api/records/{id}/purge", { params: { path: { id } } });
      assertOk(response, error);
    },
    onSuccess: (_result, id) => {
      invalidateRecordData(queryClient);
      queryClient.removeQueries({ queryKey: ["records", "detail", id] });
    },
  });
}

export function useLogin() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: async (credentials: { username: string; password: string }) =>
      unwrap(api.POST("/api/auth/login", { body: credentials })),
    onSuccess: () => queryClient.invalidateQueries({ queryKey: ["auth"] }),
  });
}

export function useLogout() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: async () => {
      const { response, error } = await api.POST("/api/auth/logout", {});
      assertOk(response, error);
    },
    onSuccess: () => queryClient.clear(),
  });
}
