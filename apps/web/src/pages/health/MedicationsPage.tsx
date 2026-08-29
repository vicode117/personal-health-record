import { useQuery } from "@tanstack/react-query";
import { Plus } from "lucide-react";
import { useEffect, useState } from "react";
import { toast } from "sonner";

import {
  medicationsListOptions,
  useCreateMedication,
  useDeleteHealthEntry,
  useUpdateMedication,
  type MedicationDto,
} from "@/api/healthData";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import { Card, CardContent } from "@/components/ui/card";
import { Dialog, DialogContent, DialogFooter, DialogHeader, DialogTitle } from "@/components/ui/dialog";
import { Input } from "@/components/ui/input";
import { Label } from "@/components/ui/label";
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
  dose: string;
  frequency: string;
  route: string;
  startedAt: string;
  endedAt: string;
  notes: string;
};

function toInput(state: FormState) {
  return {
    recordId: null,
    sourceDocumentId: null,
    name: state.name,
    dose: state.dose || null,
    frequency: state.frequency || null,
    route: state.route || null,
    startedAt: state.startedAt ? dateInputToRangeStart(state.startedAt) : null,
    endedAt: state.endedAt ? dateInputToRangeStart(state.endedAt) : null,
    notes: state.notes || null,
  };
}

function MedicationDialog({
  open,
  onOpenChange,
  initial,
  onSubmit,
  pending,
}: {
  open: boolean;
  onOpenChange: (open: boolean) => void;
  initial?: MedicationDto;
  onSubmit: (state: FormState) => void;
  pending: boolean;
}) {
  const [state, setState] = useState<FormState>({
    name: initial?.name ?? "",
    dose: initial?.dose ?? "",
    frequency: initial?.frequency ?? "",
    route: initial?.route ?? "",
    startedAt: isoToDateInput(initial?.startedAt),
    endedAt: isoToDateInput(initial?.endedAt),
    notes: initial?.notes ?? "",
  });
  const set = (patch: Partial<FormState>) => setState((prev) => ({ ...prev, ...patch }));

  useEffect(() => {
    if (open) {
      setState({
        name: initial?.name ?? "",
        dose: initial?.dose ?? "",
        frequency: initial?.frequency ?? "",
        route: initial?.route ?? "",
        startedAt: isoToDateInput(initial?.startedAt),
        endedAt: isoToDateInput(initial?.endedAt),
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
          <DialogTitle>{initial ? "Edit medication" : "Add medication"}</DialogTitle>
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
              <Label htmlFor="med-name">Name</Label>
              <Input
                id="med-name"
                value={state.name}
                onChange={(event) => set({ name: event.target.value })}
                placeholder="e.g. Amlodipine"
                required
              />
            </div>
            <div className="space-y-2">
              <Label htmlFor="med-dose">Dose (as prescribed)</Label>
              <Input id="med-dose" value={state.dose} onChange={(event) => set({ dose: event.target.value })} placeholder="e.g. 5 mg" />
            </div>
            <div className="space-y-2">
              <Label htmlFor="med-frequency">Frequency</Label>
              <Input
                id="med-frequency"
                value={state.frequency}
                onChange={(event) => set({ frequency: event.target.value })}
                placeholder="e.g. once daily"
              />
            </div>
            <div className="space-y-2">
              <Label htmlFor="med-route">Route</Label>
              <Input id="med-route" value={state.route} onChange={(event) => set({ route: event.target.value })} placeholder="e.g. oral" />
            </div>
            <div className="space-y-2">
              <Label htmlFor="med-started">Started</Label>
              <Input
                id="med-started"
                type="date"
                value={state.startedAt}
                max="9999-12-31"
                onChange={(event) => set({ startedAt: event.target.value })}
              />
            </div>
            <div className="space-y-2">
              <Label htmlFor="med-ended">Ended (empty = still taking)</Label>
              <Input
                id="med-ended"
                type="date"
                value={state.endedAt}
                max="9999-12-31"
                onChange={(event) => set({ endedAt: event.target.value })}
              />
            </div>
            <div className="space-y-2 sm:col-span-2">
              <Label htmlFor="med-notes">Notes</Label>
              <Textarea id="med-notes" rows={2} value={state.notes} onChange={(event) => set({ notes: event.target.value })} />
            </div>
          </div>
          <DialogFooter>
            <Button type="button" variant="outline" onClick={() => onOpenChange(false)}>
              Cancel
            </Button>
            <Button type="submit" disabled={pending}>
              {pending ? "Saving…" : initial ? "Save changes" : "Add medication"}
            </Button>
          </DialogFooter>
        </form>
      </DialogContent>
    </Dialog>
  );
}

function MedicationRow({
  medication,
  onEdit,
  onDelete,
}: {
  medication: MedicationDto;
  onEdit: (medication: MedicationDto) => void;
  onDelete: (medication: MedicationDto) => void;
}) {
  return (
    <div className="flex flex-wrap items-start justify-between gap-3 py-3 first:pt-0 last:pb-0">
      <div className="min-w-0">
        <div className="flex flex-wrap items-baseline gap-x-2">
          <span data-testid="medication-name" className="font-medium">
            {medication.name}
          </span>
          {medication.isActive ? <Badge variant="accent">Current</Badge> : null}
        </div>
        <p className="text-sm text-muted-foreground">
          {[medication.dose, medication.frequency, medication.route].filter(Boolean).join(" · ")}
        </p>
        <p className="text-xs text-muted-foreground">
          {medication.startedAt ? `From ${formatDate(medication.startedAt)}` : "Start unknown"}
          {medication.endedAt ? ` until ${formatDate(medication.endedAt)}` : ""}
        </p>
        <ProvenanceLinks
          recordId={medication.recordId}
          recordTitle={medication.recordTitle}
          documentId={medication.sourceDocumentId}
          documentFileName={medication.sourceDocumentFileName}
        />
      </div>
      <div className="flex shrink-0 gap-1">
        <Button variant="ghost" size="sm" onClick={() => onEdit(medication)}>
          Edit
        </Button>
        <DeleteIconButton label={`Delete ${medication.name}`} onClick={() => onDelete(medication)} />
      </div>
    </div>
  );
}

export function MedicationsPage() {
  const dialog = useEntryDialog<MedicationDto>();
  const [dialogOpen, setDialogOpen] = useState(false);

  const listQuery = useQuery(medicationsListOptions({}));
  const createMedication = useCreateMedication();
  const updateMedication = useUpdateMedication(dialog.editTarget?.id ?? "");
  const deleteEntry = useDeleteHealthEntry("/api/medications/{id}", "medications");
  const pending = createMedication.isPending || updateMedication.isPending;

  const items = listQuery.data?.items ?? [];
  const current = items.filter((m) => m.isActive);
  const past = items.filter((m) => !m.isActive);

  const submit = (state: FormState) => {
    const action = dialog.editTarget
      ? updateMedication.mutateAsync(toInput(state))
      : createMedication.mutateAsync(toInput(state));
    action
      .then(() => {
        toast.success(dialog.editTarget ? "Medication updated." : "Medication added.");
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
          Add medication
        </Button>
      </div>

      {listQuery.isPending ? (
        <Card>
          <CardContent className="p-6 text-sm text-muted-foreground">Loading…</CardContent>
        </Card>
      ) : items.length === 0 ? (
        <Card>
          <CardContent className="p-10 text-center text-sm text-muted-foreground">No medications yet.</CardContent>
        </Card>
      ) : (
        <div className="space-y-4">
          {current.length > 0 ? (
            <Card>
              <CardContent className="p-4">
                <h2 className="mb-1 text-sm font-medium text-muted-foreground">Current</h2>
                <div className="divide-y">
                  {current.map((medication) => (
                    <MedicationRow
                      key={medication.id}
                      medication={medication}
                      onEdit={(med) => {
                        dialog.setEditTarget(med);
                        setDialogOpen(true);
                      }}
                      onDelete={dialog.setDeleteTarget}
                    />
                  ))}
                </div>
              </CardContent>
            </Card>
          ) : null}
          {past.length > 0 ? (
            <Card>
              <CardContent className="p-4">
                <h2 className="mb-1 text-sm font-medium text-muted-foreground">Past</h2>
                <div className="divide-y">
                  {past.map((medication) => (
                    <MedicationRow
                      key={medication.id}
                      medication={medication}
                      onEdit={(med) => {
                        dialog.setEditTarget(med);
                        setDialogOpen(true);
                      }}
                      onDelete={dialog.setDeleteTarget}
                    />
                  ))}
                </div>
              </CardContent>
            </Card>
          ) : null}
        </div>
      )}

      <MedicationDialog
        open={dialogOpen}
        onOpenChange={setDialogOpen}
        initial={dialog.editTarget ?? undefined}
        onSubmit={submit}
        pending={pending}
      />
      <EntryDeleteDialog
        entityLabel="medication"
        displayLabel={dialog.deleteTarget?.name}
        open={dialog.deleteTarget !== null}
        onOpenChange={(open) => !open && dialog.setDeleteTarget(null)}
        onDelete={() => {
          if (!dialog.deleteTarget) return;
          deleteEntry.mutate(dialog.deleteTarget.id, {
            onSuccess: () => {
              dialog.setDeleteTarget(null);
              toast.success("Medication moved to trash.");
            },
            onError: (error) => toast.error(error.message),
          });
        }}
        pending={deleteEntry.isPending}
      />
    </div>
  );
}
