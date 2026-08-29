import { useQuery } from "@tanstack/react-query";
import { Check, Pencil, Sparkles, X } from "lucide-react";
import { useState } from "react";
import { toast } from "sonner";

import {
  extractionCandidatesOptions,
  extractionRunsOptions,
  useConfirmCandidate,
  useCorrectCandidate,
  useExtractDocument,
  useRejectCandidate,
  type CandidateFields,
  type ExtractionCandidateDto,
} from "@/api/extraction";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from "@/components/ui/card";
import {
  Dialog,
  DialogContent,
  DialogDescription,
  DialogFooter,
  DialogHeader,
  DialogTitle,
} from "@/components/ui/dialog";
import { Input } from "@/components/ui/input";
import { Label } from "@/components/ui/label";
import { formatDateTime } from "@/lib/format";

const reviewStatusBadge: Record<string, "accent" | "secondary" | "destructive" | "muted"> = {
  Pending: "accent",
  Confirmed: "secondary",
  Corrected: "secondary",
  Rejected: "destructive",
};

/** Editable fields per candidate type (name-ish field + optional extras). */
function fieldsFor(candidate: ExtractionCandidateDto): { key: string; label: string; value: string }[] {
  const fields = (candidate.payload ?? {}) as CandidateFields;
  const str = (key: string) => (typeof fields[key] === "string" ? (fields[key] as string) : "");
  switch (candidate.entryType) {
    case "LabResult":
      return [
        { key: "testName", label: "Test name", value: str("testName") },
        { key: "value", label: "Value", value: str("value") },
        { key: "unit", label: "Unit", value: str("unit") },
        { key: "referenceRange", label: "Reference range", value: str("referenceRange") },
      ];
    case "Medication":
      return [
        { key: "name", label: "Name", value: str("name") },
        { key: "dose", label: "Dose", value: str("dose") },
        { key: "frequency", label: "Frequency", value: str("frequency") },
      ];
    case "Condition":
      return [{ key: "name", label: "Name", value: str("name") }];
    case "Allergy":
      return [
        { key: "substance", label: "Substance", value: str("substance") },
        { key: "reaction", label: "Reaction", value: str("reaction") },
      ];
    default:
      return Object.entries(fields)
        .filter(([, value]) => typeof value === "string")
        .map(([key, value]) => ({ key, label: key, value: value as string }));
  }
}

function CorrectDialog({
  candidate,
  open,
  onOpenChange,
}: {
  candidate: ExtractionCandidateDto | null;
  open: boolean;
  onOpenChange: (open: boolean) => void;
}) {
  const correct = useCorrectCandidate();
  const [values, setValues] = useState<Record<string, string>>({});

  if (!candidate) return null;
  const fields = fieldsFor(candidate);

  return (
    <Dialog open={open} onOpenChange={onOpenChange}>
      <DialogContent>
        <DialogHeader>
          <DialogTitle>Correct before confirming</DialogTitle>
          <DialogDescription>
            Fix what the AI extracted. Confirmed values become real medical data with this document as their source.
          </DialogDescription>
        </DialogHeader>
        <form
          className="space-y-3"
          onSubmit={(event) => {
            event.preventDefault();
            const payload: CandidateFields = { ...(candidate.payload as CandidateFields) };
            for (const field of fields) {
              payload[field.key] = values[field.key] ?? field.value;
            }
            correct.mutate(
              { id: candidate.id, fields: payload },
              {
                onSuccess: () => {
                  toast.success("Corrected and confirmed.");
                  onOpenChange(false);
                },
                onError: (error) => toast.error(error.message),
              },
            );
          }}
        >
          {fields.map((field) => (
            <div key={field.key} className="space-y-2">
              <Label htmlFor={`correct-${field.key}`}>{field.label}</Label>
              <Input
                id={`correct-${field.key}`}
                value={values[field.key] ?? field.value}
                onChange={(event) => setValues((prev) => ({ ...prev, [field.key]: event.target.value }))}
              />
            </div>
          ))}
          <DialogFooter>
            <Button type="button" variant="outline" onClick={() => onOpenChange(false)}>
              Cancel
            </Button>
            <Button type="submit" disabled={correct.isPending}>
              {correct.isPending ? "Saving…" : "Confirm with corrections"}
            </Button>
          </DialogFooter>
        </form>
      </DialogContent>
    </Dialog>
  );
}

function CandidateCard({ candidate }: { candidate: ExtractionCandidateDto }) {
  const confirm = useConfirmCandidate();
  const reject = useRejectCandidate();
  const [correctOpen, setCorrectOpen] = useState(false);

  const onError = (error: unknown) => toast.error(error instanceof Error ? error.message : "Action failed.");

  return (
    <div data-testid="review-candidate" className="flex flex-wrap items-start justify-between gap-3 py-3">
      <div className="min-w-0">
        <div className="flex flex-wrap items-center gap-2">
          <Badge variant="accent">{candidate.entryType}</Badge>
          <Badge variant={reviewStatusBadge[candidate.status] ?? "muted"}>{candidate.status}</Badge>
        </div>
        <p className="mt-1 font-medium">{candidate.displayName}</p>
        <p className="text-xs text-muted-foreground">
          {candidate.reviewedAt
            ? `Reviewed ${formatDateTime(candidate.reviewedAt)} by ${candidate.reviewedBy ?? "—"}`
            : "Waiting for review"}
        </p>
      </div>
      {candidate.status === "Pending" ? (
        <div className="flex shrink-0 gap-2">
          <Button
            size="sm"
            onClick={() =>
              confirm.mutate(candidate.id, {
                onSuccess: () => toast.success("Confirmed — added to your health data."),
                onError,
              })
            }
            disabled={confirm.isPending}
          >
            <Check aria-hidden />
            Confirm
          </Button>
          <Button variant="outline" size="sm" onClick={() => setCorrectOpen(true)}>
            <Pencil aria-hidden />
            Correct
          </Button>
          <Button
            variant="ghost"
            size="sm"
            aria-label="Reject"
            onClick={() =>
              reject.mutate(candidate.id, {
                onSuccess: () => toast.success("Rejected."),
                onError,
              })
            }
            disabled={reject.isPending}
          >
            <X className="text-destructive" aria-hidden />
          </Button>
        </div>
      ) : null}
      <CorrectDialog candidate={candidate} open={correctOpen} onOpenChange={setCorrectOpen} />
    </div>
  );
}

export function ReviewPage() {
  const pendingQuery = useQuery(extractionCandidatesOptions("Pending"));
  const runsQuery = useQuery(extractionRunsOptions());
  const extract = useExtractDocument();

  const pending = pendingQuery.data?.items ?? [];
  const runs = runsQuery.data?.items ?? [];
  const recentRuns = runs.slice(0, 8);

  return (
    <div>
      <div className="mb-4">
        <h1 className="text-xl font-semibold">AI review queue</h1>
        <p className="text-sm text-muted-foreground">
          Everything the AI proposes stays unverified here. Nothing enters your records until you confirm it.
        </p>
      </div>

      <Card className="mb-6">
        <CardHeader>
          <CardTitle className="text-base">Pending candidates</CardTitle>
          <CardDescription>Confirm, correct, or reject each proposal.</CardDescription>
        </CardHeader>
        <CardContent>
          {pendingQuery.isPending ? (
            <p className="text-sm text-muted-foreground">Loading…</p>
          ) : pending.length === 0 ? (
            <div className="flex flex-col items-center gap-2 py-6 text-center">
              <Sparkles className="size-7 text-muted-foreground" aria-hidden />
              <p className="text-sm text-muted-foreground">
                Nothing waiting for review. Run “Extract” on a document to propose entries.
              </p>
            </div>
          ) : (
            <div className="divide-y">
              {pending.map((candidate) => (
                <CandidateCard key={candidate.id} candidate={candidate} />
              ))}
            </div>
          )}
        </CardContent>
      </Card>

      <Card>
        <CardHeader>
          <CardTitle className="text-base">Extraction runs</CardTitle>
          <CardDescription>
            Prompt versions and models are recorded with every run, so extracted data stays traceable.
          </CardDescription>
        </CardHeader>
        <CardContent>
          {recentRuns.length === 0 ? (
            <p className="text-sm text-muted-foreground">No extraction runs yet.</p>
          ) : (
            <div className="divide-y">
              {recentRuns.map((run) => {
                const busy = extract.isPending;
                return (
                  <div key={run.id} className="flex flex-wrap items-center justify-between gap-3 py-3 first:pt-0 last:pb-0">
                    <div className="min-w-0">
                      <p className="truncate text-sm font-medium">{run.documentFileName}</p>
                      <p className="text-xs text-muted-foreground">
                        {run.status} · {run.candidateCount} candidate{run.candidateCount === 1 ? "" : "s"} · prompt v
                        {run.promptVersion} · {run.model} · {formatDateTime(run.createdAt)}
                      </p>
                      {run.errorMessage ? <p className="text-xs text-destructive">{run.errorMessage}</p> : null}
                    </div>
                    <Button
                      variant="outline"
                      size="sm"
                      disabled={busy || extract.isPending}
                      onClick={() =>
                        extract.mutate(run.documentId, {
                          onSuccess: (newRun) =>
                            toast.success(
                              newRun.status === "Completed"
                                ? `Extraction finished: ${newRun.candidateCount} candidate(s).`
                                : "Extraction failed — see the run details.",
                            ),
                          onError: (error) => toast.error(error.message),
                        })
                      }
                    >
                      <Sparkles aria-hidden />
                      {busy ? "Extracting…" : "Re-run extraction"}
                    </Button>
                  </div>
                );
              })}
            </div>
          )}
        </CardContent>
      </Card>
    </div>
  );
}
