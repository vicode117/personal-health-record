import { useQuery } from "@tanstack/react-query";
import { Plus } from "lucide-react";
import { useEffect, useState } from "react";
import { toast } from "sonner";

import {
  ALLERGY_SEVERITIES,
  allergiesListOptions,
  allergySeverityLabels,
  useCreateAllergy,
  useDeleteHealthEntry,
  useUpdateAllergy,
  type AllergyDto,
  type AllergySeverity,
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
  substance: string;
  severity: AllergySeverity;
  reaction: string;
  identifiedAt: string;
  notes: string;
};

function AllergiesDialog({
  open,
  onOpenChange,
  initial,
  onSubmit,
  pending,
}: {
  open: boolean;
  onOpenChange: (open: boolean) => void;
  initial?: AllergyDto;
  onSubmit: (state: FormState) => void;
  pending: boolean;
}) {
  const [state, setState] = useState<FormState>({
    substance: initial?.substance ?? "",
    severity: initial?.severity ?? "Unknown",
    reaction: initial?.reaction ?? "",
    identifiedAt: isoToDateInput(initial?.identifiedAt),
    notes: initial?.notes ?? "",
  });
  const set = (patch: Partial<FormState>) => setState((prev) => ({ ...prev, ...patch }));

  useEffect(() => {
    if (open) {
      setState({
        substance: initial?.substance ?? "",
        severity: initial?.severity ?? "Unknown",
        reaction: initial?.reaction ?? "",
        identifiedAt: isoToDateInput(initial?.identifiedAt),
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
          <DialogTitle>{initial ? "Edit allergy" : "Add allergy"}</DialogTitle>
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
              <Label htmlFor="allergy-substance">Substance</Label>
              <Input
                id="allergy-substance"
                value={state.substance}
                onChange={(event) => set({ substance: event.target.value })}
                placeholder="e.g. Penicillin"
                required
              />
            </div>
            <div className="space-y-2">
              <Label htmlFor="allergy-severity">Severity</Label>
              <Select value={state.severity} onValueChange={(value) => set({ severity: value as AllergySeverity })}>
                <SelectTrigger id="allergy-severity">
                  <SelectValue />
                </SelectTrigger>
                <SelectContent>
                  {ALLERGY_SEVERITIES.map((severity) => (
                    <SelectItem key={severity} value={severity}>
                      {allergySeverityLabels[severity]}
                    </SelectItem>
                  ))}
                </SelectContent>
              </Select>
            </div>
            <div className="space-y-2 sm:col-span-2">
              <Label htmlFor="allergy-reaction">Reaction</Label>
              <Input
                id="allergy-reaction"
                value={state.reaction}
                onChange={(event) => set({ reaction: event.target.value })}
                placeholder="e.g. rash, hives"
              />
            </div>
            <div className="space-y-2">
              <Label htmlFor="allergy-identified">Identified</Label>
              <Input
                id="allergy-identified"
                type="date"
                value={state.identifiedAt}
                max="9999-12-31"
                onChange={(event) => set({ identifiedAt: event.target.value })}
              />
            </div>
            <div className="space-y-2 sm:col-span-2">
              <Label htmlFor="allergy-notes">Notes</Label>
              <Textarea
                id="allergy-notes"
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
              {pending ? "Saving…" : initial ? "Save changes" : "Add allergy"}
            </Button>
          </DialogFooter>
        </form>
      </DialogContent>
    </Dialog>
  );
}

export function AllergiesPage() {
  const dialog = useEntryDialog<AllergyDto>();
  const [dialogOpen, setDialogOpen] = useState(false);

  const listQuery = useQuery(allergiesListOptions({}));
  const createAllergy = useCreateAllergy();
  const updateAllergy = useUpdateAllergy(dialog.editTarget?.id ?? "");
  const deleteEntry = useDeleteHealthEntry("/api/allergies/{id}", "allergies");
  const pending = createAllergy.isPending || updateAllergy.isPending;

  const items = listQuery.data?.items ?? [];

  const submit = (state: FormState) => {
    const input = {
      recordId: null,
      sourceDocumentId: null,
      substance: state.substance,
      severity: state.severity,
      reaction: state.reaction || null,
      identifiedAt: state.identifiedAt ? dateInputToRangeStart(state.identifiedAt) : null,
      notes: state.notes || null,
    };
    const action = dialog.editTarget ? updateAllergy.mutateAsync(input) : createAllergy.mutateAsync(input);
    action
      .then(() => {
        toast.success(dialog.editTarget ? "Allergy updated." : "Allergy added.");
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
          Add allergy
        </Button>
      </div>

      {listQuery.isPending ? (
        <Card>
          <CardContent className="p-6 text-sm text-muted-foreground">Loading…</CardContent>
        </Card>
      ) : items.length === 0 ? (
        <Card>
          <CardContent className="p-10 text-center text-sm text-muted-foreground">No allergies recorded.</CardContent>
        </Card>
      ) : (
        <Card>
          <CardContent className="divide-y p-4">
            {items.map((allergy) => (
              <div key={allergy.id} className="flex flex-wrap items-start justify-between gap-3 py-3 first:pt-0 last:pb-0">
                <div className="min-w-0">
                  <div className="flex flex-wrap items-baseline gap-x-2">
                    <span data-testid="allergy-substance" className="font-medium">
                      {allergy.substance}
                    </span>
                    <Badge variant={allergy.severity === "Severe" ? "destructive" : allergy.severity === "Unknown" ? "muted" : "accent"}>
                      {allergySeverityLabels[allergy.severity]}
                    </Badge>
                  </div>
                  {allergy.reaction ? <p className="text-sm text-muted-foreground">Reaction: {allergy.reaction}</p> : null}
                  {allergy.identifiedAt ? (
                    <p className="text-xs text-muted-foreground">Identified {formatDate(allergy.identifiedAt)}</p>
                  ) : null}
                  <ProvenanceLinks
                    recordId={allergy.recordId}
                    recordTitle={allergy.recordTitle}
                    documentId={allergy.sourceDocumentId}
                    documentFileName={allergy.sourceDocumentFileName}
                  />
                </div>
                <div className="flex shrink-0 gap-1">
                  <Button
                    variant="ghost"
                    size="sm"
                    onClick={() => {
                      dialog.setEditTarget(allergy);
                      setDialogOpen(true);
                    }}
                  >
                    Edit
                  </Button>
                  <DeleteIconButton label={`Delete ${allergy.substance}`} onClick={() => dialog.setDeleteTarget(allergy)} />
                </div>
              </div>
            ))}
          </CardContent>
        </Card>
      )}

      <AllergiesDialog
        open={dialogOpen}
        onOpenChange={setDialogOpen}
        initial={dialog.editTarget ?? undefined}
        onSubmit={submit}
        pending={pending}
      />
      <EntryDeleteDialog
        entityLabel="allergy"
        displayLabel={dialog.deleteTarget?.substance}
        open={dialog.deleteTarget !== null}
        onOpenChange={(open) => !open && dialog.setDeleteTarget(null)}
        onDelete={() => {
          if (!dialog.deleteTarget) return;
          deleteEntry.mutate(dialog.deleteTarget.id, {
            onSuccess: () => {
              dialog.setDeleteTarget(null);
              toast.success("Allergy moved to trash.");
            },
            onError: (error) => toast.error(error.message),
          });
        }}
        pending={deleteEntry.isPending}
      />
    </div>
  );
}
