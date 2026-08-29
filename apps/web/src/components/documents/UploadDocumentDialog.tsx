import { useRef, useState } from "react";
import { Upload } from "lucide-react";
import { toast } from "sonner";

import {
  DOCUMENT_SOURCES,
  DOCUMENT_TYPES,
  documentSourceLabels,
  documentTypeLabels,
  useUploadDocument,
  type DocumentDto,
} from "@/api/queries";
import { Button } from "@/components/ui/button";
import {
  Dialog,
  DialogContent,
  DialogDescription,
  DialogFooter,
  DialogHeader,
  DialogTitle,
  DialogTrigger,
} from "@/components/ui/dialog";
import { Input } from "@/components/ui/input";
import { Label } from "@/components/ui/label";
import { Select, SelectContent, SelectItem, SelectTrigger, SelectValue } from "@/components/ui/select";
import { Textarea } from "@/components/ui/textarea";
import { dateInputToRangeStart } from "@/lib/format";

export function UploadDocumentDialog({
  recordId,
  triggerLabel,
  onUploaded,
}: {
  recordId?: string;
  triggerLabel: string;
  onUploaded?: (document: DocumentDto) => void;
}) {
  const upload = useUploadDocument();
  const [open, setOpen] = useState(false);
  const [file, setFile] = useState<File | null>(null);
  const [documentType, setDocumentType] = useState<DocumentDto["documentType"]>("Other");
  const [documentDate, setDocumentDate] = useState("");
  const [source, setSource] = useState<DocumentDto["source"]>("OriginalScan");
  const [description, setDescription] = useState("");
  const fileInputRef = useRef<HTMLInputElement>(null);

  const reset = () => {
    setFile(null);
    setDocumentType("Other");
    setDocumentDate("");
    setSource("OriginalScan");
    setDescription("");
    if (fileInputRef.current) fileInputRef.current.value = "";
  };

  const submit = async () => {
    if (!file) return;
    try {
      const uploaded = await upload.mutateAsync({
        file,
        documentType,
        documentDate: documentDate ? dateInputToRangeStart(documentDate) : null,
        source,
        description: description || null,
        recordId: recordId ?? null,
      });
      toast.success("Document uploaded.");
      reset();
      setOpen(false);
      onUploaded?.(uploaded);
    } catch (error) {
      toast.error(error instanceof Error ? error.message : "Upload failed.");
    }
  };

  return (
    <Dialog
      open={open}
      onOpenChange={(next) => {
        setOpen(next);
        if (!next) reset();
      }}
    >
      <DialogTrigger asChild>
        <Button>
          <Upload aria-hidden />
          {triggerLabel}
        </Button>
      </DialogTrigger>
      <DialogContent>
        <DialogHeader>
          <DialogTitle>Upload document</DialogTitle>
          <DialogDescription>
            PDF, JPEG, PNG or WebP up to 50 MB. The original file is stored unchanged.
          </DialogDescription>
        </DialogHeader>
        <form
          className="space-y-4"
          onSubmit={(event) => {
            event.preventDefault();
            void submit();
          }}
        >
          <div className="space-y-2">
            <Label htmlFor="upload-file">File</Label>
            <Input
              id="upload-file"
              ref={fileInputRef}
              type="file"
              accept=".pdf,.jpg,.jpeg,.png,.webp,application/pdf,image/jpeg,image/png,image/webp"
              onChange={(event) => setFile(event.target.files?.[0] ?? null)}
              required
            />
          </div>
          <div className="grid gap-4 sm:grid-cols-2">
            <div className="space-y-2">
              <Label htmlFor="upload-type">Document type</Label>
              <Select value={documentType} onValueChange={(value) => setDocumentType(value as DocumentDto["documentType"])}>
                <SelectTrigger id="upload-type">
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
              <Label htmlFor="upload-source">Source</Label>
              <Select value={source} onValueChange={(value) => setSource(value as DocumentDto["source"])}>
                <SelectTrigger id="upload-source">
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
              <Label htmlFor="upload-date">Document date (optional)</Label>
              <Input
                id="upload-date"
                type="date"
                value={documentDate}
                max="9999-12-31"
                onChange={(event) => setDocumentDate(event.target.value)}
              />
            </div>
            <div className="space-y-2 sm:col-span-2">
              <Label htmlFor="upload-description">Description (optional)</Label>
              <Textarea
                id="upload-description"
                rows={2}
                placeholder="What is in this document?"
                value={description}
                onChange={(event) => setDescription(event.target.value)}
              />
            </div>
          </div>
          <DialogFooter>
            <Button type="button" variant="outline" onClick={() => setOpen(false)}>
              Cancel
            </Button>
            <Button type="submit" disabled={!file || upload.isPending}>
              {upload.isPending ? "Uploading…" : "Upload"}
            </Button>
          </DialogFooter>
        </form>
      </DialogContent>
    </Dialog>
  );
}
