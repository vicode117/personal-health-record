import { Download, FileText, Pencil, Trash2 } from "lucide-react";
import { useState } from "react";
import { Link } from "react-router";
import { toast } from "sonner";

import {
  DOCUMENT_SOURCES,
  DOCUMENT_TYPES,
  documentSourceLabels,
  documentTypeLabels,
  useDeleteDocument,
  useUpdateDocument,
  type DocumentDto,
} from "@/api/queries";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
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
import { Select, SelectContent, SelectItem, SelectTrigger, SelectValue } from "@/components/ui/select";
import { Textarea } from "@/components/ui/textarea";
import { formatBytes, formatDateTime, isoToDatetimeLocal, dateInputToRangeStart } from "@/lib/format";

export function EditDocumentDialog({
  document,
  open,
  onOpenChange,
}: {
  document: DocumentDto | null;
  open: boolean;
  onOpenChange: (open: boolean) => void;
}) {
  const update = useUpdateDocument(document?.id ?? "");
  const [documentType, setDocumentType] = useState<DocumentDto["documentType"]>(document?.documentType ?? "Other");
  const [documentDate, setDocumentDate] = useState(document?.documentDate ? isoToDatetimeLocal(document.documentDate).slice(0, 10) : "");
  const [source, setSource] = useState<DocumentDto["source"]>(document?.source ?? "OriginalScan");
  const [description, setDescription] = useState(document?.description ?? "");

  if (!document) return null;

  return (
    <Dialog open={open} onOpenChange={onOpenChange}>
      <DialogContent>
        <DialogHeader>
          <DialogTitle>Edit document metadata</DialogTitle>
          <DialogDescription>Only metadata changes here — the original file never changes.</DialogDescription>
        </DialogHeader>
        <form
          className="space-y-4"
          onSubmit={(event) => {
            event.preventDefault();
            update.mutate(
              {
                documentType,
                documentDate: documentDate ? dateInputToRangeStart(documentDate) : null,
                source,
                description: description || null,
              },
              {
                onSuccess: () => {
                  toast.success("Document updated.");
                  onOpenChange(false);
                },
                onError: (error) => toast.error(error.message),
              },
            );
          }}
        >
          <div className="grid gap-4 sm:grid-cols-2">
            <div className="space-y-2">
              <Label htmlFor="edit-doc-type">Document type</Label>
              <Select value={documentType} onValueChange={(value) => setDocumentType(value as DocumentDto["documentType"])}>
                <SelectTrigger id="edit-doc-type">
                  <SelectValue />
                </SelectTrigger>
                <SelectContent>
                  {DOCUMENT_TYPES.map((type) => (
                    <SelectItem key={type} value={type}>
                      {documentTypeLabels[type]}
                    </SelectItem>
                  ))}
                </SelectContent>
              </Select>
            </div>
            <div className="space-y-2">
              <Label htmlFor="edit-doc-source">Source</Label>
              <Select value={source} onValueChange={(value) => setSource(value as DocumentDto["source"])}>
                <SelectTrigger id="edit-doc-source">
                  <SelectValue />
                </SelectTrigger>
                <SelectContent>
                  {DOCUMENT_SOURCES.map((item) => (
                    <SelectItem key={item} value={item}>
                      {documentSourceLabels[item]}
                    </SelectItem>
                  ))}
                </SelectContent>
              </Select>
            </div>
            <div className="space-y-2">
              <Label htmlFor="edit-doc-date">Document date</Label>
              <Input
                id="edit-doc-date"
                type="date"
                value={documentDate}
                max="9999-12-31"
                onChange={(event) => setDocumentDate(event.target.value)}
              />
            </div>
            <div className="space-y-2 sm:col-span-2">
              <Label htmlFor="edit-doc-description">Description</Label>
              <Textarea
                id="edit-doc-description"
                rows={2}
                value={description}
                onChange={(event) => setDescription(event.target.value)}
              />
            </div>
          </div>
          <DialogFooter>
            <Button type="button" variant="outline" onClick={() => onOpenChange(false)}>
              Cancel
            </Button>
            <Button type="submit" disabled={update.isPending}>
              {update.isPending ? "Saving…" : "Save changes"}
            </Button>
          </DialogFooter>
        </form>
      </DialogContent>
    </Dialog>
  );
}

/** Inline preview for image documents; broken or failed loads fall back to a file icon. */
function DocumentThumbnail({ document }: { document: DocumentDto }) {
  const [broken, setBroken] = useState(false);
  if (broken || !document.mimeType.startsWith("image/")) {
    return <FileText className="mt-0.5 size-5 shrink-0 text-muted-foreground" aria-hidden />;
  }

  return (
    <img
      src={`/api/documents/${document.id}/content`}
      alt=""
      loading="lazy"
      onError={() => setBroken(true)}
      className="mt-0.5 size-10 shrink-0 rounded-md border object-cover"
    />
  );
}

export function DocumentRow({
  document,
  showRecordLink = true,
  onEdit,
  onDelete,
  actions,
}: {
  document: DocumentDto;
  showRecordLink?: boolean;
  onEdit?: (document: DocumentDto) => void;
  onDelete?: (document: DocumentDto) => void;
  actions?: React.ReactNode;
}) {
  return (
    <div className="flex flex-wrap items-center justify-between gap-3">
      <div className="flex min-w-0 items-start gap-3">
        <DocumentThumbnail document={document} />
        <div className="min-w-0">
          <a
            href={`/api/documents/${document.id}/content`}
            download={document.originalFileName}
            className="block truncate font-medium hover:underline"
          >
            {document.originalFileName}
          </a>
          <div className="mt-0.5 flex flex-wrap items-center gap-x-2 gap-y-1 text-sm text-muted-foreground">
            <Badge variant="accent">{documentTypeLabels[document.documentType]}</Badge>
            <span>{formatBytes(document.sizeBytes)}</span>
            {document.documentDate ? <span>{formatDateTime(document.documentDate)}</span> : null}
            {showRecordLink && document.recordId ? (
              <Link to={`/records/${document.recordId}`} className="hover:underline">
                {document.recordTitle ?? "View record"}
              </Link>
            ) : null}
          </div>
          {document.description ? (
            <p className="mt-1 line-clamp-2 text-sm text-muted-foreground">{document.description}</p>
          ) : null}
        </div>
      </div>
      <div className="flex shrink-0 gap-2">
        {actions}
        <Button variant="outline" size="sm" asChild>
          <a href={`/api/documents/${document.id}/content`} download={document.originalFileName}>
            <Download aria-hidden />
            Download
          </a>
        </Button>
        {onEdit ? (
          <Button variant="ghost" size="sm" aria-label={`Edit ${document.originalFileName}`} onClick={() => onEdit(document)}>
            <Pencil aria-hidden />
          </Button>
        ) : null}
        {onDelete ? (
          <Button
            variant="ghost"
            size="sm"
            aria-label={`Delete ${document.originalFileName}`}
            onClick={() => onDelete(document)}
          >
            <Trash2 className="text-destructive" aria-hidden />
          </Button>
        ) : null}
      </div>
    </div>
  );
}

export function DeleteDocumentDialog({
  document,
  open,
  onOpenChange,
}: {
  document: DocumentDto | null;
  open: boolean;
  onOpenChange: (open: boolean) => void;
}) {
  const deleteDocument = useDeleteDocument();

  if (!document) return null;

  return (
    <Dialog open={open} onOpenChange={onOpenChange}>
      <DialogContent>
        <DialogHeader>
          <DialogTitle>Move document to trash?</DialogTitle>
          <DialogDescription>
            “{document.originalFileName}” will be hidden. Its original file stays stored; you can restore it later.
          </DialogDescription>
        </DialogHeader>
        <DialogFooter>
          <Button variant="outline" onClick={() => onOpenChange(false)}>
            Cancel
          </Button>
          <Button
            variant="destructive"
            disabled={deleteDocument.isPending}
            onClick={() =>
              deleteDocument.mutate(document.id, {
                onSuccess: () => {
                  onOpenChange(false);
                  toast.success("Document moved to trash.");
                },
                onError: (error) => toast.error(error.message),
              })
            }
          >
            {deleteDocument.isPending ? "Deleting…" : "Move to trash"}
          </Button>
        </DialogFooter>
      </DialogContent>
    </Dialog>
  );
}
