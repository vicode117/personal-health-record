import { queryOptions, useMutation, useQueryClient } from "@tanstack/react-query";

import { api, assertOk, unwrap } from "./client";
import type { components } from "./generated/schema";

export type LabResultDto = components["schemas"]["LabResultDto"];
export type AbnormalFlag = components["schemas"]["AbnormalFlag"];
export type MedicationDto = components["schemas"]["MedicationDto"];
export type ConditionDto = components["schemas"]["ConditionDto"];
export type ConditionStatus = components["schemas"]["ConditionStatus"];
export type AllergyDto = components["schemas"]["AllergyDto"];
export type AllergySeverity = components["schemas"]["AllergySeverity"];

export const ABNORMAL_FLAGS = ["NotReported", "Normal", "Low", "High", "Abnormal", "Critical"] as const satisfies readonly AbnormalFlag[];

export const abnormalFlagLabels: Record<AbnormalFlag, string> = {
  NotReported: "Not reported",
  Normal: "Normal",
  Low: "Low",
  High: "High",
  Abnormal: "Abnormal",
  Critical: "Critical",
};

export const abnormalFlagBadgeVariant: Record<AbnormalFlag, "muted" | "secondary" | "outline" | "destructive" | "accent"> = {
  NotReported: "muted",
  Normal: "secondary",
  Low: "outline",
  High: "destructive",
  Abnormal: "destructive",
  Critical: "destructive",
};

export const CONDITION_STATUSES = ["Active", "Resolved"] as const satisfies readonly ConditionStatus[];

export const conditionStatusLabels: Record<ConditionStatus, string> = {
  Active: "Active",
  Resolved: "Resolved",
};

export const ALLERGY_SEVERITIES = ["Unknown", "Mild", "Moderate", "Severe"] as const satisfies readonly AllergySeverity[];

export const allergySeverityLabels: Record<AllergySeverity, string> = {
  Unknown: "Unknown",
  Mild: "Mild",
  Moderate: "Moderate",
  Severe: "Severe",
};

const PAGE_SIZE = 100;

// ---------------------------------------------------------------------------
// Lab results
// ---------------------------------------------------------------------------

export type LabResultInput = {
  recordId: string | null;
  sourceDocumentId: string | null;
  testName: string;
  value: string;
  unit: string | null;
  referenceRange: string | null;
  abnormalFlag: AbnormalFlag;
  observedAt: string;
  notes: string | null;
};

export function labResultsListOptions(filters: { q?: string; from?: string; to?: string; status?: "Active" | "Deleted" | "All" }) {
  const { status = "Active", ...rest } = filters;
  return queryOptions({
    queryKey: ["lab-results", "list", status, rest],
    queryFn: async ({ signal }) =>
      unwrap(api.GET("/api/lab-results", { params: { query: { ...rest, status, pageSize: PAGE_SIZE } }, signal })),
  });
}

export function useCreateLabResult() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: async (input: LabResultInput) => unwrap(api.POST("/api/lab-results", { body: input })),
    onSuccess: () => queryClient.invalidateQueries({ queryKey: ["lab-results"] }),
  });
}

export function useUpdateLabResult(id: string) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: async (input: LabResultInput) =>
      unwrap(api.PUT("/api/lab-results/{id}", { params: { path: { id } }, body: input })),
    onSuccess: () => queryClient.invalidateQueries({ queryKey: ["lab-results"] }),
  });
}

// ---------------------------------------------------------------------------
// Medications
// ---------------------------------------------------------------------------

export type MedicationInput = {
  recordId: string | null;
  sourceDocumentId: string | null;
  name: string;
  dose: string | null;
  frequency: string | null;
  route: string | null;
  startedAt: string | null;
  endedAt: string | null;
  notes: string | null;
};

export function medicationsListOptions(filters: { q?: string; active?: boolean; status?: "Active" | "Deleted" | "All" }) {
  const { status = "Active", ...rest } = filters;
  return queryOptions({
    queryKey: ["medications", "list", status, rest],
    queryFn: async ({ signal }) =>
      unwrap(api.GET("/api/medications", { params: { query: { ...rest, status, pageSize: PAGE_SIZE } }, signal })),
  });
}

export function useCreateMedication() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: async (input: MedicationInput) => unwrap(api.POST("/api/medications", { body: input })),
    onSuccess: () => queryClient.invalidateQueries({ queryKey: ["medications"] }),
  });
}

export function useUpdateMedication(id: string) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: async (input: MedicationInput) =>
      unwrap(api.PUT("/api/medications/{id}", { params: { path: { id } }, body: input })),
    onSuccess: () => queryClient.invalidateQueries({ queryKey: ["medications"] }),
  });
}

// ---------------------------------------------------------------------------
// Conditions
// ---------------------------------------------------------------------------

export type ConditionInput = {
  recordId: string | null;
  sourceDocumentId: string | null;
  name: string;
  status: ConditionStatus;
  diagnosedAt: string | null;
  notes: string | null;
};

export function conditionsListOptions(filters: {
  q?: string;
  conditionStatus?: ConditionStatus;
  status?: "Active" | "Deleted" | "All";
}) {
  const { status = "Active", ...rest } = filters;
  return queryOptions({
    queryKey: ["conditions", "list", status, rest],
    queryFn: async ({ signal }) =>
      unwrap(api.GET("/api/conditions", { params: { query: { ...rest, status, pageSize: PAGE_SIZE } }, signal })),
  });
}

export function useCreateCondition() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: async (input: ConditionInput) => unwrap(api.POST("/api/conditions", { body: input })),
    onSuccess: () => queryClient.invalidateQueries({ queryKey: ["conditions"] }),
  });
}

export function useUpdateCondition(id: string) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: async (input: ConditionInput) =>
      unwrap(api.PUT("/api/conditions/{id}", { params: { path: { id } }, body: input })),
    onSuccess: () => queryClient.invalidateQueries({ queryKey: ["conditions"] }),
  });
}

// ---------------------------------------------------------------------------
// Allergies
// ---------------------------------------------------------------------------

export type AllergyInput = {
  recordId: string | null;
  sourceDocumentId: string | null;
  substance: string;
  severity: AllergySeverity;
  reaction: string | null;
  identifiedAt: string | null;
  notes: string | null;
};

export function allergiesListOptions(filters: { q?: string; status?: "Active" | "Deleted" | "All" }) {
  const { status = "Active", ...rest } = filters;
  return queryOptions({
    queryKey: ["allergies", "list", status, rest],
    queryFn: async ({ signal }) =>
      unwrap(api.GET("/api/allergies", { params: { query: { ...rest, status, pageSize: PAGE_SIZE } }, signal })),
  });
}

export function useCreateAllergy() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: async (input: AllergyInput) => unwrap(api.POST("/api/allergies", { body: input })),
    onSuccess: () => queryClient.invalidateQueries({ queryKey: ["allergies"] }),
  });
}

export function useUpdateAllergy(id: string) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: async (input: AllergyInput) =>
      unwrap(api.PUT("/api/allergies/{id}", { params: { path: { id } }, body: input })),
    onSuccess: () => queryClient.invalidateQueries({ queryKey: ["allergies"] }),
  });
}

// ---------------------------------------------------------------------------
// Shared soft-delete lifecycle for all structured health data
// ---------------------------------------------------------------------------

type IdPath = "/api/lab-results/{id}" | "/api/medications/{id}" | "/api/conditions/{id}" | "/api/allergies/{id}";
type PurgePath = "/api/lab-results/{id}/purge" | "/api/medications/{id}/purge" | "/api/conditions/{id}/purge" | "/api/allergies/{id}/purge";
type RootKey = "lab-results" | "medications" | "conditions" | "allergies";

export function useDeleteHealthEntry(path: IdPath, root: RootKey) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: async (id: string) => {
      const { response, error } = await api.DELETE(path, { params: { path: { id } } });
      assertOk(response, error);
    },
    onSuccess: () => queryClient.invalidateQueries({ queryKey: [root] }),
  });
}

export function useRestoreHealthEntry(path: IdPath, root: RootKey) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: async (id: string) => {
      const restorePath = `${path}/restore` as "/api/lab-results/{id}/restore";
      const { response, error } = await api.POST(restorePath, { params: { path: { id } } });
      assertOk(response, error);
    },
    onSuccess: () => queryClient.invalidateQueries({ queryKey: [root] }),
  });
}

export function usePurgeHealthEntry(path: PurgePath, root: RootKey) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: async (id: string) => {
      const { response, error } = await api.POST(path, { params: { path: { id } } });
      assertOk(response, error);
    },
    onSuccess: (_result, id) => queryClient.removeQueries({ queryKey: [root, "detail", id] }),
  });
}
