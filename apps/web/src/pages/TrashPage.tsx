import { useQuery } from "@tanstack/react-query";
import { RotateCcw, Trash2 } from "lucide-react";
import { useState } from "react";
import { Link } from "react-router";
import { toast } from "sonner";

import {
  recordTypeLabels,
  recordsListOptions,
  usePurgeRecord,
  useRestoreRecord,
} from "@/api/queries";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import { Card, CardContent } from "@/components/ui/card";
import {
  Dialog,
  DialogContent,
  DialogDescription,
  DialogFooter,
  DialogHeader,
  DialogTitle,
} from "@/components/ui/dialog";
import { formatDateTime } from "@/lib/format";

export function TrashPage() {
  const trashQuery = useQuery(recordsListOptions({ status: "Deleted" }));
  const restoreRecord = useRestoreRecord();
  const purgeRecord = usePurgeRecord();
  const [purgeTarget, setPurgeTarget] = useState<{ id: string; title: string } | null>(null);

  const items = trashQuery.data?.items ?? [];

  return (
    <div>
      <div className="mb-4">
        <h1 className="text-xl font-semibold">Trash</h1>
        <p className="text-sm text-muted-foreground">
          Deleted records stay here until you restore them or delete them permanently.
        </p>
      </div>

      {trashQuery.isPending ? (
        <p className="py-10 text-center text-sm text-muted-foreground">Loading…</p>
      ) : items.length === 0 ? (
        <Card>
          <CardContent className="flex flex-col items-center gap-2 p-10 text-center">
            <Trash2 className="size-8 text-muted-foreground" aria-hidden />
            <p className="text-sm text-muted-foreground">The trash is empty.</p>
          </CardContent>
        </Card>
      ) : (
        <div className="space-y-3">
          {items.map((record) => (
            <Card key={record.id}>
              <CardContent className="flex flex-wrap items-center justify-between gap-3 p-4">
                <div className="min-w-0">
                  <div className="flex flex-wrap items-center gap-2">
                    <Badge variant="accent">{recordTypeLabels[record.recordType]}</Badge>
                    <Badge variant="destructive">
                      {record.deletedAt ? `Deleted ${formatDateTime(record.deletedAt)}` : "Deleted"}
                    </Badge>
                  </div>
                  <Link to={`/records/${record.id}`} className="mt-1 block truncate font-medium hover:underline">
                    {record.title}
                  </Link>
                  <p className="text-sm text-muted-foreground">Occurred {formatDateTime(record.occurredAt)}</p>
                </div>
                <div className="flex gap-2">
                  <Button
                    variant="outline"
                    size="sm"
                    disabled={restoreRecord.isPending}
                    onClick={() =>
                      restoreRecord.mutate(record.id, {
                        onSuccess: () => toast.success("Record restored."),
                        onError: (error) => toast.error(error.message),
                      })
                    }
                  >
                    <RotateCcw aria-hidden />
                    Restore
                  </Button>
                  <Button variant="destructive" size="sm" onClick={() => setPurgeTarget({ id: record.id, title: record.title })}>
                    Delete permanently
                  </Button>
                </div>
              </CardContent>
            </Card>
          ))}
        </div>
      )}

      <Dialog open={purgeTarget !== null} onOpenChange={(open) => !open && setPurgeTarget(null)}>
        <DialogContent>
          <DialogHeader>
            <DialogTitle>Delete permanently?</DialogTitle>
            <DialogDescription>
              “{purgeTarget?.title}” will be gone for good. This cannot be undone.
            </DialogDescription>
          </DialogHeader>
          <DialogFooter>
            <Button variant="outline" onClick={() => setPurgeTarget(null)}>
              Cancel
            </Button>
            <Button
              variant="destructive"
              disabled={purgeRecord.isPending}
              onClick={() => {
                if (!purgeTarget) return;
                purgeRecord.mutate(purgeTarget.id, {
                  onSuccess: () => {
                    setPurgeTarget(null);
                    toast.success("Record permanently deleted.");
                  },
                  onError: (error) => toast.error(error.message),
                });
              }}
            >
              {purgeRecord.isPending ? "Deleting…" : "Delete permanently"}
            </Button>
          </DialogFooter>
        </DialogContent>
      </Dialog>
    </div>
  );
}
