import { keepPreviousData, useQuery, useQueryClient } from "@tanstack/react-query";
import { FileText, FolderPlus, LoaderCircle, Trash2, Upload } from "lucide-react";
import { useEffect, useRef, useState } from "react";
import { Link } from "react-router-dom";
import { Button, ConfirmDialog, Dialog, Empty, ErrorNote, Field, IconButton, inputClass, Loading, messageOf, PageHeader, useAction, useToast } from "../components/ui";
import { api } from "../lib/api";
import { useMe } from "../lib/auth";
import { formatDate, formatSize, plural } from "../lib/text";
import type { Collection, Doc, Page } from "../lib/types";

const accept = ".pdf,.docx,.txt,.md";
const maxBytes = 10 * 1024 * 1024;
const pageSize = 50;

export const isWorking = (doc?: Doc) => doc?.status === "Queued" || doc?.status === "Processing";

export function StatusText({ doc }: { doc: Doc }) {
  if (isWorking(doc)) return <span className="inline-flex items-center gap-1.5 text-muted"><LoaderCircle className="size-3.5 animate-spin" aria-hidden />{doc.status === "Queued" ? "Waiting" : "Reading"}</span>;
  if (doc.status === "Failed") return <span className="font-semibold text-danger">Couldn't read</span>;
  return <span className="text-pine">Ready</span>;
}

export function LibraryPage() {
  const queryClient = useQueryClient();
  const toast = useToast();
  const { isAdmin } = useMe();
  const [search, setSearch] = useState("");
  const [term, setTerm] = useState("");
  const [collectionId, setCollectionId] = useState("");
  const [page, setPage] = useState(1);
  const [uploading, setUploading] = useState<{ done: number; total: number } | null>(null);
  const [dragging, setDragging] = useState(false);
  const [dialog, setDialog] = useState<"create" | "rename" | "delete" | null>(null);
  const [deleting, setDeleting] = useState<Doc | null>(null);
  const fileInput = useRef<HTMLInputElement>(null);

  useEffect(() => {
    const timer = setTimeout(() => { setTerm(search.trim()); setPage(1); }, 250);
    return () => clearTimeout(timer);
  }, [search]);

  const query = new URLSearchParams({ page: String(page), ...(term && { search: term }), ...(collectionId && { collectionId }) });
  const documents = useQuery({
    queryKey: ["documents", "list", query.toString()],
    queryFn: () => api.get<Page<Doc>>(`/api/documents?${query}`),
    placeholderData: keepPreviousData,
    refetchInterval: (q) => (q.state.data?.items.some(isWorking) ? 2000 : false),
  });
  const collections = useQuery({ queryKey: ["collections"], queryFn: () => api.get<Collection[]>("/api/collections") });
  const selected = collections.data?.find((c) => c.id === collectionId);

  const refresh = () => {
    queryClient.invalidateQueries({ queryKey: ["documents"] });
    queryClient.invalidateQueries({ queryKey: ["collections"] });
  };

  const upload = async (files: File[]) => {
    if (files.length === 0 || uploading) return;
    let added = 0;
    for (const [i, file] of files.entries()) {
      setUploading({ done: i, total: files.length });
      try {
        if (file.size > maxBytes) throw new Error("Files can be up to 10 MB.");
        const form = new FormData();
        form.append("file", file);
        if (collectionId) form.append("collectionId", collectionId);
        await api.post("/api/documents", form);
        added++;
        refresh();
      } catch (error) {
        toast(`${file.name}: ${messageOf(error)}`, true);
      }
    }
    setUploading(null);
    if (added) toast(`${plural(added, "document")} added. You can ask about ${added === 1 ? "it" : "them"} once ready.`);
  };

  const total = documents.data?.total ?? 0;
  const filtered = !!term || !!collectionId;
  const chip = (active: boolean) => `h-8 rounded-lg px-3 text-sm whitespace-nowrap transition ${active ? "bg-action font-semibold text-on-action" : "bg-sunken text-muted hover:text-ink"}`;

  return (
    <div className="relative min-h-full"
      onDragEnter={(e) => { if (e.dataTransfer.types.includes("Files")) setDragging(true); }}
      onDragOver={(e) => e.preventDefault()}
      onDragLeave={(e) => { if (!e.currentTarget.contains(e.relatedTarget as Node | null)) setDragging(false); }}
      onDrop={(e) => { e.preventDefault(); setDragging(false); void upload([...e.dataTransfer.files]); }}>
      {dragging && <div className="pointer-events-none absolute inset-3 z-10 flex items-center justify-center rounded-2xl border-2 border-dashed border-pine bg-canvas/95 text-lg font-semibold">Drop files to add them{selected ? ` to ${selected.name}` : ""}</div>}
      <div className="mx-auto max-w-5xl px-5 py-8 lg:px-8">
        <PageHeader title="Library" actions={<>
          <Button variant="secondary" onClick={() => setDialog("create")}><FolderPlus className="size-4" aria-hidden />New collection</Button>
          <Button onClick={() => fileInput.current?.click()} busy={!!uploading}>
            {!uploading && <Upload className="size-4" aria-hidden />}{uploading ? `Adding ${uploading.done + 1} of ${uploading.total}` : "Add documents"}
          </Button>
        </>}>PDF, Word, text and Markdown, up to 10 MB each. Drop files anywhere on this page.</PageHeader>
        <input ref={fileInput} type="file" multiple accept={accept} hidden aria-hidden data-testid="file-input"
          onChange={(e) => { void upload([...(e.target.files ?? [])]); e.target.value = ""; }} />

        <div className="mb-4 flex flex-wrap items-center gap-2">
          <input type="search" value={search} onChange={(e) => setSearch(e.target.value)} placeholder="Filter by name" aria-label="Filter by name" className={`${inputClass} sm:w-56`} />
          <div className="flex max-w-full gap-1.5 overflow-x-auto">
            <button type="button" aria-pressed={!collectionId} className={chip(!collectionId)} onClick={() => { setCollectionId(""); setPage(1); }}>All</button>
            {collections.data?.map((c) => (
              <button type="button" key={c.id} aria-pressed={c.id === collectionId} className={chip(c.id === collectionId)} onClick={() => { setCollectionId(c.id); setPage(1); }}>{c.name} {c.documentCount}</button>
            ))}
          </div>
          {selected && isAdmin && (
            <div className="flex gap-3 text-sm text-muted">
              <button type="button" className="hover:text-ink hover:underline" onClick={() => setDialog("rename")}>Rename</button>
              <button type="button" className="hover:text-danger hover:underline" onClick={() => setDialog("delete")}>Delete collection</button>
            </div>
          )}
        </div>

        {documents.isPending ? <Loading label="Loading documents" />
          : documents.isError ? <ErrorNote action={<button type="button" className="font-semibold underline" onClick={() => documents.refetch()}>Try again</button>}>{messageOf(documents.error)}</ErrorNote>
          : total === 0 ? (
            <div className="rounded-2xl border border-line bg-surface">
              {filtered ? <Empty title="No matching documents">Try another name or collection.</Empty>
                : <Empty title="Add your first document"><p>MiniGlean reads it, then you can ask questions about it.</p><Button className="mt-5" onClick={() => fileInput.current?.click()}>Add documents</Button></Empty>}
            </div>
          ) : (
            <ul className="divide-y divide-line rounded-2xl border border-line bg-surface">
              {documents.data.items.map((doc) => (
                <li key={doc.id} className="flex items-center pr-2 transition hover:bg-sunken/60">
                  <Link to={`/library/${doc.id}`} className="flex min-w-0 flex-1 items-center gap-4 py-3.5 pl-4 pr-2">
                    <FileText className="size-5 shrink-0 text-muted" aria-hidden />
                    <div className="min-w-0 flex-1">
                      <p className="truncate font-semibold" dir="auto">{doc.title}</p>
                      <p className="truncate text-sm text-muted">
                        {[doc.extension.slice(1).toUpperCase(), formatSize(doc.size), doc.collectionName, doc.uploadedBy && `added by ${doc.uploadedBy}`].filter(Boolean).join(", ")}
                      </p>
                    </div>
                    <span className="hidden text-sm text-muted sm:block">{formatDate(doc.createdAt)}</span>
                    <span className="shrink-0 text-right text-sm sm:w-28"><StatusText doc={doc} /></span>
                  </Link>
                  {doc.canManage ? <IconButton label={`Delete ${doc.title}`} onClick={() => setDeleting(doc)}><Trash2 className="size-4" /></IconButton> : <span className="w-9 shrink-0" />}
                </li>
              ))}
            </ul>
          )}

        {total > pageSize && (
          <div className="mt-4 flex items-center justify-between text-sm text-muted">
            <span>{(page - 1) * pageSize + 1}–{Math.min(page * pageSize, total)} of {total}</span>
            <div className="flex gap-2">
              <Button variant="secondary" disabled={page === 1} onClick={() => setPage(page - 1)}>Previous</Button>
              <Button variant="secondary" disabled={page * pageSize >= total} onClick={() => setPage(page + 1)}>Next</Button>
            </div>
          </div>
        )}
      </div>

      {deleting && (
        <ConfirmDialog title={`Delete ${deleting.title}?`} action="Delete document" onClose={() => setDeleting(null)}
          onConfirm={async () => {
            await api.delete(`/api/documents/${deleting.id}`);
            if (documents.data?.items.length === 1 && page > 1) setPage(page - 1);
            refresh();
            toast("Document deleted.");
          }}>
          The file is removed for good and can't be found or asked about anymore.
        </ConfirmDialog>
      )}
      {dialog === "create" && <CollectionDialog title="New collection" action="Create collection" onClose={() => setDialog(null)}
        onSave={async (name) => { const c = await api.post<Collection>("/api/collections", { name }); refresh(); setCollectionId(c.id); }} />}
      {dialog === "rename" && selected && <CollectionDialog title="Rename collection" action="Save name" name={selected.name} onClose={() => setDialog(null)}
        onSave={async (name) => { await api.patch(`/api/collections/${selected.id}`, { name }); refresh(); }} />}
      {dialog === "delete" && selected && (
        <ConfirmDialog title={`Delete ${selected.name}?`} action="Delete collection" onClose={() => setDialog(null)}
          onConfirm={async () => { await api.delete(`/api/collections/${selected.id}`); setCollectionId(""); refresh(); }}>
          Its documents stay in the library, without a collection.
        </ConfirmDialog>
      )}
    </div>
  );
}

function CollectionDialog({ title, action, name = "", onSave, onClose }: { title: string; action: string; name?: string; onSave: (name: string) => Promise<void>; onClose: () => void }) {
  const { busy, error, run } = useAction();
  return (
    <Dialog title={title} onClose={onClose}>
      <form className="space-y-4" onSubmit={(e) => {
        e.preventDefault();
        const value = String(new FormData(e.currentTarget).get("name")).trim();
        if (value) void run(async () => { await onSave(value); onClose(); });
      }}>
        {error && <ErrorNote>{error}</ErrorNote>}
        <Field label="Name" name="name" defaultValue={name} maxLength={60} required autoFocus />
        <div className="flex justify-end"><Button type="submit" busy={busy}>{action}</Button></div>
      </form>
    </Dialog>
  );
}
