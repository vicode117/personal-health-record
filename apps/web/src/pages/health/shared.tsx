import { Trash2 } from "lucide-react";
import { useState } from "react";
import { Link } from "react-router";

import { Button } from "@/components/ui/button";
import {
  Dialog,
  DialogContent,
  DialogDescription,
  DialogFooter,
  DialogHeader,
  DialogTitle,
} from "@/components/ui/dialog";

/** ISO date string -> value for an <input type="date"> in local time. */
export function isoToDateInput(iso: string | null | undefined): string {
  if (!iso) return "";
  return isoToDatetimeLocal(iso).slice(0, 10);
}

// Re-exported to keep a single import site in the tab pages.
import { isoToDatetimeLocal } from "@/lib/format";
export { dateInputToRangeStart, formatDate, formatDateTime } from "@/lib/format";

export function ProvenanceLinks({
  recordId,
  recordTitle,
  documentId,
  documentFileName,
}: {
  recordId: string | null;
  recordTitle: string | null;
  documentId: string | null;
  documentFileName: string | null;
}) {
  if (!recordId && !documentId) return null;
  return (
    <div className="mt-1 flex flex-wrap items-center gap-x-3 gap-y-0.5 text-xs text-muted-foreground">
      {recordId ? (
        <span>
          Source:{" "}
          <Link to={`/records/${recordId}`} className="hover:underline">
            {recordTitle ?? "View record"}
          </Link>
        </span>
      ) : null}
      {documentId ? (
        <span>
          Document:{" "}
          <a href={`/api/documents/${documentId}/content`} download={documentFileName ?? undefined} className="hover:underline">
            {documentFileName ?? "Download"}
          </a>
        </span>
      ) : null}
    </div>
  );
}

export function EntryDeleteDialog({
  entityLabel,
  displayLabel,
  open,
  onOpenChange,
  onDelete,
  pending,
}: {
  entityLabel: string;
  displayLabel: string | undefined;
  open: boolean;
  onOpenChange: (open: boolean) => void;
  onDelete: () => void;
  pending: boolean;
}) {
  return (
    <Dialog open={open} onOpenChange={onOpenChange}>
      <DialogContent>
        <DialogHeader>
          <DialogTitle>Move {entityLabel} to trash?</DialogTitle>
          <DialogDescription>“{displayLabel}” will be hidden. You can restore it later.</DialogDescription>
        </DialogHeader>
        <DialogFooter>
          <Button variant="outline" onClick={() => onOpenChange(false)}>
            Cancel
          </Button>
          <Button variant="destructive" disabled={pending} onClick={onDelete}>
            {pending ? "Deleting…" : "Move to trash"}
          </Button>
        </DialogFooter>
      </DialogContent>
    </Dialog>
  );
}

export function DeleteIconButton({ label, onClick }: { label: string; onClick: () => void }) {
  return (
    <Button variant="ghost" size="sm" aria-label={label} onClick={onClick}>
      <Trash2 className="text-destructive" aria-hidden />
    </Button>
  );
}

export function useEntryDialog<T>() {
  const [creating, setCreating] = useState(false);
  const [editTarget, setEditTarget] = useState<T | null>(null);
  const [deleteTarget, setDeleteTarget] = useState<T | null>(null);
  return {
    creating,
    setCreating,
    editTarget,
    setEditTarget,
    deleteTarget,
    setDeleteTarget,
    isEditing: editTarget !== null,
  };
}
