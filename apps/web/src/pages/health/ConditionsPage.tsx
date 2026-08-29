import { useQuery } from "@tanstack/react-query";
import { Plus } from "lucide-react";
import { useEffect, useState } from "react";
import { toast } from "sonner";

import {
  CONDITION_STATUSES,
  conditionsListOptions,
  conditionStatusLabels,
  useCreateCondition,
  useDeleteHealthEntry,
  useUpdateCondition,
  type ConditionDto,
  type ConditionStatus,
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
  name: string;
  status: ConditionStatus;
  diagnosedAt: string;
  notes: string;
};

function ConditionsDialog({
  open,
  onOpenChange,
  initial,
  onSubmit,
  pending,
}: {
  open: boolean;
  onOpenChange: (open: boolean) => void;
  initial?: ConditionDto;
  onSubmit: (state: FormState) => void;
  pending: boolean;
}) {
  const [state, setState] = useState<FormState>({
    name: initial?.name ?? "",
    status: initial?.status ?? "Active",
    diagnosedAt: isoToDateInput(initial?.diagnosedAt),
    notes: initial?.notes ?? "",
  });
  const set = (patch: Partial<FormState>) => setState((prev) => ({ ...prev, ...patch }));

  useEffect(() => {
    if (open) {
      setState({
        name: initial?.name ?? "",
        status: initial?.status ?? "Active",
        diagnosedAt: isoToDateInput(initial?.diagnosedAt),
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
          <DialogTitle>{initial ? "Edit condition" : "Add condition"}</DialogTitle>
        </DialogHeader>
        <form
          className="space-y-4"
          onSubmit={(event) => {
            event.preventDefault();
            onSubmit(state);
          }}
        >
          <div className="grid gap-4 sm:grid-cols-2">
            <div className="space-y-2 sm:col-span-2">
              <Label htmlFor="condition-name">Name</Label>
              <Input
                id="condition-name"
                value={state.name}
                onChange={(event) => set({ name: event.target.value })}
                placeholder="e.g. Hypertension"
                required
              />
            </div>
            <div className="space-y-2">
              <Label htmlFor="condition-status">Status</Label>
              <Select value={state.status} onValueChange={(value) => set({ status: value as ConditionStatus })}>
                <SelectTrigger id="condition-status">
                  <SelectValue />
                </SelectTrigger>
                <SelectContent>
                  {CONDITION_STATUSES.map((status) => (
                    <SelectItem key={status} value={status}>
                      {conditionStatusLabels[status]}
                    </SelectItem>
                  ))}
                </SelectContent>
              </Select>
            </div>
            <div className="space-y-2">
              <Label htmlFor="condition-diagnosed">Diagnosed</Label>
              <Input
                id="condition-diagnosed"
                type="date"
                value={state.diagnosedAt}
                max="9999-12-31"
                onChange={(event) => set({ diagnosedAt: event.target.value })}
              />
            </div>
            <div className="space-y-2 sm:col-span-2">
              <Label htmlFor="condition-notes">Notes</Label>
              <Textarea
                id="condition-notes"
                rows={2}
                value={state.notes}
                onChange={(event) => set({ notes: event.target.value })}
              />
            </div>
          </div>
          <DialogFooter>
            <Button type="button" variant="outline" onClick={() => onOpenChange(false)}>
              Cancel
            </Button>
            <Button type="submit" disabled={pending}>
              {pending ? "Saving…" : initial ? "Save changes" : "Add condition"}
            </Button>
          </DialogFooter>
        </form>
      </DialogContent>
    </Dialog>
  );
}

function ConditionRow({
  condition,
  onEdit,
  onDelete,
}: {
  condition: ConditionDto;
  onEdit: (condition: ConditionDto) => void;
  onDelete: (condition: ConditionDto) => void;
}) {
  return (
    <div className="flex flex-wrap items-start justify-between gap-3 py-3 first:pt-0 last:pb-0">
      <div className="min-w-0">
        <div className="flex flex-wrap items-baseline gap-x-2">
          <span data-testid="condition-name" className="font-medium">
            {condition.name}
          </span>
          <Badge variant={condition.status === "Active" ? "accent" : "muted"}>
            {conditionStatusLabels[condition.status]}
          </Badge>
        </div>
        {condition.diagnosedAt ? (
          <p className="text-xs text-muted-foreground">Diagnosed {formatDate(condition.diagnosedAt)}</p>
        ) : null}
        {condition.notes ? <p className="mt-1 text-sm text-muted-foreground">{condition.notes}</p> : null}
        <ProvenanceLinks
          recordId={condition.recordId}
          recordTitle={condition.recordTitle}
          documentId={condition.sourceDocumentId}
          documentFileName={condition.sourceDocumentFileName}
        />
      </div>
      <div className="flex shrink-0 gap-1">
        <Button variant="ghost" size="sm" onClick={() => onEdit(condition)}>
          Edit
        </Button>
        <DeleteIconButton label={`Delete ${condition.name}`} onClick={() => onDelete(condition)} />
      </div>
    </div>
  );
}

export function ConditionsPage() {
  const dialog = useEntryDialog<ConditionDto>();
  const [dialogOpen, setDialogOpen] = useState(false);

  const listQuery = useQuery(conditionsListOptions({}));
  const createCondition = useCreateCondition();
  const updateCondition = useUpdateCondition(dialog.editTarget?.id ?? "");
  const deleteEntry = useDeleteHealthEntry("/api/conditions/{id}", "conditions");
  const pending = createCondition.isPending || updateCondition.isPending;

  const items = listQuery.data?.items ?? [];

  const submit = (state: FormState) => {
    const input = {
      recordId: null,
      sourceDocumentId: null,
      name: state.name,
      status: state.status,
      diagnosedAt: state.diagnosedAt ? dateInputToRangeStart(state.diagnosedAt) : null,
      notes: state.notes || null,
    };
    const action = dialog.editTarget ? updateCondition.mutateAsync(input) : createCondition.mutateAsync(input);
    action
      .then(() => {
        toast.success(dialog.editTarget ? "Condition updated." : "Condition added.");
        setDialogOpen(false);
      })
      .catch((error: unknown) => toast.error(error instanceof Error ? error.message : "Saving failed."));
  };

  return (
    <div>
      <div className="mb-4 flex justify-end">
        <Button
          onClick={() => {
            dialog.setEditTarget(null);
            setDialogOpen(true);
          }}
        >
          <Plus aria-hidden />
          Add condition
        </Button>
      </div>

      {listQuery.isPending ? (
        <Card>
          <CardContent className="p-6 text-sm text-muted-foreground">Loading…</CardContent>
        </Card>
      ) : items.length === 0 ? (
        <Card>
          <CardContent className="p-10 text-center text-sm text-muted-foreground">No conditions recorded.</CardContent>
        </Card>
      ) : (
        <Card>
          <CardContent className="divide-y p-4">
            {items.map((condition) => (
              <ConditionRow
                key={condition.id}
                condition={condition}
                onEdit={(entry) => {
                  dialog.setEditTarget(entry);
                  setDialogOpen(true);
                }}
                onDelete={dialog.setDeleteTarget}
              />
            ))}
          </CardContent>
        </Card>
      )}

      <ConditionsDialog
        open={dialogOpen}
        onOpenChange={setDialogOpen}
        initial={dialog.editTarget ?? undefined}
        onSubmit={submit}
        pending={pending}
      />
      <EntryDeleteDialog
        entityLabel="condition"
        displayLabel={dialog.deleteTarget?.name}
        open={dialog.deleteTarget !== null}
        onOpenChange={(open) => !open && dialog.setDeleteTarget(null)}
        onDelete={() => {
          if (!dialog.deleteTarget) return;
          deleteEntry.mutate(dialog.deleteTarget.id, {
            onSuccess: () => {
              dialog.setDeleteTarget(null);
              toast.success("Condition moved to trash.");
            },
            onError: (error) => toast.error(error.message),
          });
        }}
        pending={deleteEntry.isPending}
      />
    </div>
  );
}
