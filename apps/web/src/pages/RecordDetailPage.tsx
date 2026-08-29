import { useQuery, useQueryClient } from "@tanstack/react-query";
import { ArrowLeft, History, Link2, Link2Off, Pencil, RotateCcw, Trash2 } from "lucide-react";
import { useState } from "react";
import { Link, useNavigate, useParams } from "react-router";
import { toast } from "sonner";

import {
  auditActionLabels,
  documentTypeLabels,
  documentsListOptions,
  recordAuditOptions,
  recordOptions,
  recordSourceLabels,
  recordTypeLabels,
  useAttachDocument,
  useDeleteRecord,
  useDetachDocument,
  usePurgeRecord,
  useRestoreRecord,
} from "@/api/queries";
import { HttpError } from "@/api/client";
import { DocumentRow } from "@/components/documents/DocumentDialogs";
import { UploadDocumentDialog } from "@/components/documents/UploadDocumentDialog";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import {
  Card,
  CardContent,
  CardDescription,
  CardHeader,
  CardTitle,
} from "@/components/ui/card";
import {
  Dialog,
  DialogContent,
  DialogDescription,
  DialogFooter,
  DialogHeader,
  DialogTitle,
} from "@/components/ui/dialog";
import { formatDateTime } from "@/lib/format";

function InfoRow({ label, children }: { label: string; children: React.ReactNode }) {
  return (
    <div>
      <dt className="text-xs font-medium uppercase tracking-wide text-muted-foreground">{label}</dt>
      <dd className="mt-0.5 text-sm">{children}</dd>
    </div>
  );
}

function RecordDocumentsSection({ recordId }: { recordId: string }) {
  const queryClient = useQueryClient();
  const documentsQuery = useQuery(documentsListOptions({ recordId }));
  const unattachedQuery = useQuery(documentsListOptions({ unattached: true, pageSize: 100 }));
  const attach = useAttachDocument();
  const detach = useDetachDocument();
  const [attachOpen, setAttachOpen] = useState(false);
  const items = documentsQuery.data?.items ?? [];

  return (
    <Card className="mb-4">
      <div className="flex flex-wrap items-start justify-between gap-2 p-6 pb-0">
        <div>
          <CardTitle className="text-base">Documents</CardTitle>
          <CardDescription>Original files that belong to this record.</CardDescription>
        </div>
        <div className="flex gap-2">
          <Button variant="outline" size="sm" onClick={() => setAttachOpen(true)}>
            <Link2 aria-hidden />
            Attach existing
          </Button>
          <UploadDocumentDialog recordId={recordId} triggerLabel="Upload & attach" />
        </div>
      </div>
      <CardContent>
        {documentsQuery.isPending ? (
          <p className="text-sm text-muted-foreground">Loading…</p>
        ) : items.length === 0 ? (
          <p className="text-sm text-muted-foreground">No documents attached to this record.</p>
        ) : (
          <div className="divide-y">
            {items.map((document) => (
              <div key={document.id} className="py-3 first:pt-0 last:pb-0">
                <DocumentRow
                  document={document}
                  showRecordLink={false}
                  actions={
                    <Button
                      variant="ghost"
                      size="sm"
                      aria-label={`Detach ${document.originalFileName}`}
                      onClick={() =>
                        detach.mutate(
                          { recordId, documentId: document.id },
                          {
                            onSuccess: () => toast.success("Document detached."),
                            onError: (error) => toast.error(error.message),
                          },
                        )
                      }
                    >
                      <Link2Off className="text-muted-foreground" aria-hidden />
                    </Button>
                  }
                />
              </div>
            ))}
          </div>
        )}
      </CardContent>

      <Dialog open={attachOpen} onOpenChange={setAttachOpen}>
        <DialogContent>
          <DialogHeader>
            <DialogTitle>Attach a document</DialogTitle>
            <DialogDescription>Pick an uploaded document that is not attached to any record.</DialogDescription>
          </DialogHeader>
          <div className="max-h-80 divide-y overflow-y-auto">
            {(unattachedQuery.data?.items ?? []).length === 0 ? (
              <p className="py-4 text-sm text-muted-foreground">No unattached documents.</p>
            ) : (
              (unattachedQuery.data?.items ?? []).map((document) => (
                <div key={document.id} className="flex items-center justify-between gap-3 py-2">
                  <div className="min-w-0">
                    <p className="truncate text-sm font-medium">{document.originalFileName}</p>
                    <p className="text-xs text-muted-foreground">
                      {documentTypeLabels[document.documentType]} · Uploaded {formatDateTime(document.uploadedAt)}
                    </p>
                  </div>
                  <Button
                    variant="outline"
                    size="sm"
                    disabled={attach.isPending}
                    onClick={() =>
                      attach.mutate(
                        { recordId, documentId: document.id },
                        {
                          onSuccess: () => {
                            setAttachOpen(false);
                            toast.success("Document attached.");
                            void queryClient.invalidateQueries({ queryKey: ["documents"] });
                          },
                          onError: (error) => toast.error(error.message),
                        },
                      )
                    }
                  >
                    Attach
                  </Button>
                </div>
              ))
            )}
          </div>
        </DialogContent>
      </Dialog>
    </Card>
  );
}

export function RecordDetailPage() {
  const { id = "" } = useParams<{ id: string }>();
  const navigate = useNavigate();
  const queryClient = useQueryClient();

  const recordQuery = useQuery(recordOptions(id));
  const auditQuery = useQuery(recordAuditOptions(id));

  const deleteRecord = useDeleteRecord();
  const restoreRecord = useRestoreRecord();
  const purgeRecord = usePurgeRecord();
  const [confirmAction, setConfirmAction] = useState<"delete" | "purge" | null>(null);

  if (recordQuery.isPending) {
    return <p className="py-10 text-center text-sm text-muted-foreground">Loading…</p>;
  }

  if (recordQuery.isError) {
    return (
      <Card>
        <CardContent className="flex flex-col items-center gap-3 p-10 text-center">
          <p className="text-sm text-muted-foreground">
            {recordQuery.error instanceof HttpError && recordQuery.error.status === 404
              ? "This record does not exist (or was permanently deleted)."
              : "Failed to load this record."}
          </p>
          <Button asChild variant="outline" size="sm">
            <Link to="/">
              <ArrowLeft aria-hidden />
              Back to timeline
            </Link>
          </Button>
        </CardContent>
      </Card>
    );
  }

  const record = recordQuery.data;
  const isDeleted = record.deletedAt !== null;

  return (
    <div className="mx-auto max-w-3xl">
      <Button variant="ghost" size="sm" asChild className="mb-2 -ml-2">
        <Link to="/">
          <ArrowLeft aria-hidden />
          Timeline
        </Link>
      </Button>

      <div className="mb-6 flex flex-wrap items-start justify-between gap-4">
        <div className="min-w-0">
          <div className="mb-1 flex flex-wrap items-center gap-2">
            <Badge variant="accent">{recordTypeLabels[record.recordType]}</Badge>
            <Badge variant="muted">{recordSourceLabels[record.source]}</Badge>
            {isDeleted ? <Badge variant="destructive">In trash</Badge> : null}
          </div>
          <h1 className="text-xl font-semibold">{record.title}</h1>
        </div>
        <div className="flex flex-wrap gap-2">
          {isDeleted ? (
            <>
              <Button
                variant="outline"
                onClick={() =>
                  restoreRecord.mutate(record.id, {
                    onSuccess: () => {
                      toast.success("Record restored.");
                      void queryClient.invalidateQueries();
                    },
                    onError: (error) => toast.error(error.message),
                  })
                }
              >
                <RotateCcw aria-hidden />
                Restore
              </Button>
              <Button variant="destructive" onClick={() => setConfirmAction("purge")}>
                <Trash2 aria-hidden />
                Delete permanently
              </Button>
            </>
          ) : (
            <>
              <Button variant="outline" asChild>
                <Link to={`/records/${record.id}/edit`}>
                  <Pencil aria-hidden />
                  Edit
                </Link>
              </Button>
              <Button variant="destructive" onClick={() => setConfirmAction("delete")}>
                <Trash2 aria-hidden />
                Delete
              </Button>
            </>
          )}
        </div>
      </div>

      <Card className="mb-4">
        <CardHeader>
          <CardTitle className="text-base">Details</CardTitle>
        </CardHeader>
        <CardContent>
          <dl className="grid gap-4 sm:grid-cols-2">
            <InfoRow label="Occurred">{formatDateTime(record.occurredAt)}</InfoRow>
            <InfoRow label="Documented">{record.recordedAt ? formatDateTime(record.recordedAt) : "—"}</InfoRow>
            <InfoRow label="Provider">{record.provider ?? "—"}</InfoRow>
            <InfoRow label="Facility">{record.facility ?? "—"}</InfoRow>
            {record.summary ? (
              <div className="sm:col-span-2">
                <InfoRow label="Summary">
                  <span className="whitespace-pre-wrap">{record.summary}</span>
                </InfoRow>
              </div>
            ) : null}
            <div className="sm:col-span-2">
              <InfoRow label="Tags">
                {record.tags.length > 0 ? (
                  <span className="flex flex-wrap gap-1">
                    {record.tags.map((tag) => (
                      <Badge key={tag} variant="secondary">
                        #{tag}
                      </Badge>
                    ))}
                  </span>
                ) : (
                  "—"
                )}
              </InfoRow>
            </div>
          </dl>
        </CardContent>
      </Card>

      <Card className="mb-4">
        <CardHeader>
          <CardTitle className="text-base">Provenance</CardTitle>
          <CardDescription>Where this record came from and who changed it.</CardDescription>
        </CardHeader>
        <CardContent>
          <dl className="grid gap-4 sm:grid-cols-2">
            <InfoRow label="Source">{recordSourceLabels[record.source]}</InfoRow>
            <InfoRow label="Created">{formatDateTime(record.createdAt)}</InfoRow>
            <InfoRow label="Created by">{record.createdBy ?? "—"}</InfoRow>
            <InfoRow label="Last updated">
              {record.updatedAt ? `${formatDateTime(record.updatedAt)} by ${record.updatedBy ?? "—"}` : "Never"}
            </InfoRow>
            {isDeleted ? (
              <>
                <InfoRow label="Deleted">{record.deletedAt ? formatDateTime(record.deletedAt) : "—"}</InfoRow>
                <InfoRow label="Deleted by">{record.deletedBy ?? "—"}</InfoRow>
              </>
            ) : null}
          </dl>
        </CardContent>
      </Card>

      <RecordDocumentsSection recordId={record.id} />

      <Card>
        <CardHeader>
          <CardTitle className="flex items-center gap-2 text-base">
            <History className="size-4" aria-hidden />
            Audit history
          </CardTitle>
        </CardHeader>
        <CardContent>
          {auditQuery.isPending ? (
            <p className="text-sm text-muted-foreground">Loading…</p>
          ) : (auditQuery.data ?? []).length === 0 ? (
            <p className="text-sm text-muted-foreground">No recorded changes.</p>
          ) : (
            <ol className="space-y-3">
              {(auditQuery.data ?? []).map((event) => {
                const changed =
                  event.details && typeof event.details === "object" && "changed" in event.details
                    ? (event.details as { changed?: unknown }).changed
                    : undefined;
                return (
                  <li key={event.id} className="flex flex-wrap items-baseline gap-x-2 text-sm">
                    <span className="font-medium">{auditActionLabels[event.action] ?? event.action}</span>
                    {Array.isArray(changed) && changed.length > 0 ? (
                      <span className="text-muted-foreground">({changed.join(", ")})</span>
                    ) : null}
                    <span className="text-muted-foreground">
                      {formatDateTime(event.at)}
                      {event.actor ? ` by ${event.actor}` : ""}
                    </span>
                  </li>
                );
              })}
            </ol>
          )}
        </CardContent>
      </Card>

      <Dialog open={confirmAction !== null} onOpenChange={(open) => !open && setConfirmAction(null)}>
        <DialogContent>
          {confirmAction === "delete" ? (
            <>
              <DialogHeader>
                <DialogTitle>Move this record to trash?</DialogTitle>
                <DialogDescription>
                  “{record.title}” will be hidden from the timeline. You can restore it from the trash at any time.
                </DialogDescription>
              </DialogHeader>
              <DialogFooter>
                <Button variant="outline" onClick={() => setConfirmAction(null)}>
                  Cancel
                </Button>
                <Button
                  variant="destructive"
                  disabled={deleteRecord.isPending}
                  onClick={() =>
                    deleteRecord.mutate(record.id, {
                      onSuccess: () => {
                        setConfirmAction(null);
                        toast.success("Moved to trash.");
                        navigate("/trash");
                      },
                      onError: (error) => toast.error(error.message),
                    })
                  }
                >
                  {deleteRecord.isPending ? "Deleting…" : "Move to trash"}
                </Button>
              </DialogFooter>
            </>
          ) : (
            <>
              <DialogHeader>
                <DialogTitle>Delete permanently?</DialogTitle>
                <DialogDescription>
                  “{record.title}” will be gone for good. This cannot be undone.
                </DialogDescription>
              </DialogHeader>
              <DialogFooter>
                <Button variant="outline" onClick={() => setConfirmAction(null)}>
                  Cancel
                </Button>
                <Button
                  variant="destructive"
                  disabled={purgeRecord.isPending}
                  onClick={() =>
                    purgeRecord.mutate(record.id, {
                      onSuccess: () => {
                        setConfirmAction(null);
                        toast.success("Record permanently deleted.");
                        navigate("/trash");
                      },
                      onError: (error) => toast.error(error.message),
                    })
                  }
                >
                  {purgeRecord.isPending ? "Deleting…" : "Delete permanently"}
                </Button>
              </DialogFooter>
            </>
          )}
        </DialogContent>
      </Dialog>
    </div>
  );
}
