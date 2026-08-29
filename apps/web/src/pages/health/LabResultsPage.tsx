import { useQuery } from "@tanstack/react-query";
import { Plus } from "lucide-react";
import { useEffect, useState } from "react";
import { toast } from "sonner";

import {
  ABNORMAL_FLAGS,
  abnormalFlagBadgeVariant,
  abnormalFlagLabels,
  labResultsListOptions,
  useCreateLabResult,
  useDeleteHealthEntry,
  useUpdateLabResult,
  type AbnormalFlag,
  type LabResultDto,
} from "@/api/healthData";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import { Card, CardContent } from "@/components/ui/card";
import { Dialog, DialogContent, DialogFooter, DialogHeader, DialogTitle } from "@/components/ui/dialog";
import { Input } from "@/components/ui/input";
import { Label } from "@/components/ui/label";
import { Select, SelectContent, SelectItem, SelectTrigger, SelectValue } from "@/components/ui/select";
import { Textarea } from "@/components/ui/textarea";
import {
  dateInputToRangeStart,
  DeleteIconButton,
  EntryDeleteDialog,
  formatDate,
  isoToDateInput,
  ProvenanceLinks,
  useEntryDialog,
} from "./shared";

type FormState = {
  testName: string;
  value: string;
  unit: string;
  referenceRange: string;
  abnormalFlag: AbnormalFlag;
  observedAt: string;
  notes: string;
};

function toInput(state: FormState) {
  return {
    recordId: null,
    sourceDocumentId: null,
    testName: state.testName,
    value: state.value,
    unit: state.unit || null,
    referenceRange: state.referenceRange || null,
    abnormalFlag: state.abnormalFlag,
    observedAt: dateInputToRangeStart(state.observedAt),
    notes: state.notes || null,
  };
}

function LabResultDialog({
  open,
  onOpenChange,
  initial,
  onSubmit,
  pending,
}: {
  open: boolean;
  onOpenChange: (open: boolean) => void;
  initial?: LabResultDto;
  onSubmit: (state: FormState) => void;
  pending: boolean;
}) {
  const [state, setState] = useState<FormState>({
    testName: initial?.testName ?? "",
    value: initial?.value ?? "",
    unit: initial?.unit ?? "",
    referenceRange: initial?.referenceRange ?? "",
    abnormalFlag: initial?.abnormalFlag ?? "NotReported",
    observedAt: isoToDateInput(initial?.observedAt),
    notes: initial?.notes ?? "",
  });
  const set = (patch: Partial<FormState>) => setState((prev) => ({ ...prev, ...patch }));

  useEffect(() => {
    if (open) {
      setState({
        testName: initial?.testName ?? "",
        value: initial?.value ?? "",
        unit: initial?.unit ?? "",
        referenceRange: initial?.referenceRange ?? "",
        abnormalFlag: initial?.abnormalFlag ?? "NotReported",
        observedAt: isoToDateInput(initial?.observedAt),
        notes: initial?.notes ?? "",
      });
    }
    // Reset the form each time the dialog opens; `initial` changes only with the edit target.
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [open]);

  return (
    <Dialog open={open} onOpenChange={onOpenChange}>
      <DialogContent>
        <DialogHeader>
          <DialogTitle>{initial ? "Edit lab result" : "Add lab result"}</DialogTitle>
        </DialogHeader>
        <form
          className="space-y-4"
          onSubmit={(event) => {
            event.preventDefault();
            onSubmit(state);
          }}
        >
          <div className="grid gap-4 sm:grid-cols-2">
            <div className="space-y-2">
              <Label htmlFor="lab-test-name">Test name</Label>
              <Input
                id="lab-test-name"
                value={state.testName}
                onChange={(event) => set({ testName: event.target.value })}
                placeholder="e.g. Glucose"
                required
              />
            </div>
            <div className="space-y-2">
              <Label htmlFor="lab-observed-at">Date</Label>
              <Input
                id="lab-observed-at"
                type="date"
                value={state.observedAt}
                max="9999-12-31"
                onChange={(event) => set({ observedAt: event.target.value })}
                required
              />
            </div>
            <div className="space-y-2">
              <Label htmlFor="lab-value">Value (as reported)</Label>
              <Input
                id="lab-value"
                value={state.value}
                onChange={(event) => set({ value: event.target.value })}
                placeholder="e.g. 5.7"
                required
              />
            </div>
            <div className="space-y-2">
              <Label htmlFor="lab-unit">Unit</Label>
              <Input
                id="lab-unit"
                value={state.unit}
                onChange={(event) => set({ unit: event.target.value })}
                placeholder="e.g. mmol/L"
              />
            </div>
            <div className="space-y-2">
              <Label htmlFor="lab-range">Reference range (from report)</Label>
              <Input
                id="lab-range"
                value={state.referenceRange}
                onChange={(event) => set({ referenceRange: event.target.value })}
                placeholder="e.g. 3.9-5.6"
              />
            </div>
            <div className="space-y-2">
              <Label htmlFor="lab-flag">Flag (as reported)</Label>
              <Select
                value={state.abnormalFlag}
                onValueChange={(value) => set({ abnormalFlag: value as AbnormalFlag })}
              >
                <SelectTrigger id="lab-flag">
                  <SelectValue />
                </SelectTrigger>
                <SelectContent>
                  {ABNORMAL_FLAGS.map((flag) => (
                    <SelectItem key={flag} value={flag}>
                      {abnormalFlagLabels[flag]}
                    </SelectItem>
                  ))}
                </SelectContent>
              </Select>
            </div>
            <div className="space-y-2 sm:col-span-2">
              <Label htmlFor="lab-notes">Notes</Label>
              <Textarea
                id="lab-notes"
                rows={2}
                value={state.notes}
                onChange={(event) => set({ notes: event.target.value })}
              />
            </div>
          </div>
          <p className="text-xs text-muted-foreground">
            The value, unit, range, and flag are kept exactly as the report states them.
          </p>
          <DialogFooter>
            <Button type="button" variant="outline" onClick={() => onOpenChange(false)}>
              Cancel
            </Button>
            <Button type="submit" disabled={pending}>
              {pending ? "Saving…" : initial ? "Save changes" : "Add lab result"}
            </Button>
          </DialogFooter>
        </form>
      </DialogContent>
    </Dialog>
  );
}

export function LabResultsPage() {
  const dialog = useEntryDialog<LabResultDto>();
  const [dialogOpen, setDialogOpen] = useState(false);
  const [query, setQuery] = useState("");

  const listQuery = useQuery(labResultsListOptions({ q: query || undefined }));
  const createLabResult = useCreateLabResult();
  const updateLabResult = useUpdateLabResult(dialog.editTarget?.id ?? "");
  const deleteEntry = useDeleteHealthEntry("/api/lab-results/{id}", "lab-results");
  const pending = createLabResult.isPending || updateLabResult.isPending;

  const items = listQuery.data?.items ?? [];

  const submit = (state: FormState) => {
    const action = dialog.editTarget
      ? updateLabResult.mutateAsync(toInput(state))
      : createLabResult.mutateAsync(toInput(state));
    action
      .then(() => {
        toast.success(dialog.editTarget ? "Lab result updated." : "Lab result added.");
        setDialogOpen(false);
      })
      .catch((error: unknown) => toast.error(error instanceof Error ? error.message : "Saving failed."));
  };

  return (
    <div>
      <div className="mb-4 flex flex-wrap items-center justify-between gap-3">
        <Input
          type="search"
          aria-label="Search lab results"
          placeholder="Search test name, notes…"
          className="max-w-xs"
          value={query}
          onChange={(event) => setQuery(event.target.value)}
        />
        <Button
          onClick={() => {
            dialog.setEditTarget(null);
            setDialogOpen(true);
          }}
        >
          <Plus aria-hidden />
          Add lab result
        </Button>
      </div>

      {listQuery.isPending ? (
        <Card>
          <CardContent className="p-6 text-sm text-muted-foreground">Loading…</CardContent>
        </Card>
      ) : items.length === 0 ? (
        <Card>
          <CardContent className="p-10 text-center text-sm text-muted-foreground">
            {query ? "No lab results match this search." : "No lab results yet."}
          </CardContent>
        </Card>
      ) : (
        <Card>
          <CardContent className="divide-y p-4">
            {items.map((lab) => (
              <div key={lab.id} data-testid="lab-result-row" className="flex flex-wrap items-start justify-between gap-3 py-3 first:pt-0 last:pb-0">
                <div className="min-w-0">
                  <div className="flex flex-wrap items-baseline gap-x-2">
                    <span data-testid="lab-test-name" className="font-medium">
                      {lab.testName}
                    </span>
                    <span className="font-mono text-base" style={{ fontVariantNumeric: "tabular-nums" }}>
                      {lab.value}
                      {lab.unit ? <span className="text-muted-foreground"> {lab.unit}</span> : null}
                    </span>
                    <Badge variant={abnormalFlagBadgeVariant[lab.abnormalFlag]}>
                      {abnormalFlagLabels[lab.abnormalFlag]}
                    </Badge>
                  </div>
                  {lab.referenceRange ? (
                    <p className="text-xs text-muted-foreground">Reference range (from report): {lab.referenceRange}</p>
                  ) : null}
                  <p className="text-xs text-muted-foreground">{formatDate(lab.observedAt)}</p>
                  <ProvenanceLinks
                    recordId={lab.recordId}
                    recordTitle={lab.recordTitle}
                    documentId={lab.sourceDocumentId}
                    documentFileName={lab.sourceDocumentFileName}
                  />
                </div>
                <div className="flex shrink-0 gap-1">
                  <Button
                    variant="ghost"
                    size="sm"
                    onClick={() => {
                      dialog.setEditTarget(lab);
                      setDialogOpen(true);
                    }}
                  >
                    Edit
                  </Button>
                  <DeleteIconButton
                    label={`Delete ${lab.testName}`}
                    onClick={() => dialog.setDeleteTarget(lab)}
                  />
                </div>
              </div>
            ))}
          </CardContent>
        </Card>
      )}

      <LabResultDialog
        open={dialogOpen}
        onOpenChange={setDialogOpen}
        initial={dialog.editTarget ?? undefined}
        onSubmit={submit}
        pending={pending}
      />
      <EntryDeleteDialog
        entityLabel="lab result"
        displayLabel={dialog.deleteTarget?.testName}
        open={dialog.deleteTarget !== null}
        onOpenChange={(open) => !open && dialog.setDeleteTarget(null)}
        onDelete={() => {
          if (!dialog.deleteTarget) return;
          deleteEntry.mutate(dialog.deleteTarget.id, {
            onSuccess: () => {
              dialog.setDeleteTarget(null);
              toast.success("Lab result moved to trash.");
            },
            onError: (error) => toast.error(error.message),
          });
        }}
        pending={deleteEntry.isPending}
      />
    </div>
  );
}
