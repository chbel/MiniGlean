import { useQuery, useQueryClient } from "@tanstack/react-query";
import { ArrowLeft, Download, MessageSquare, Pencil, RotateCcw, Trash2 } from "lucide-react";
import { useEffect, useMemo, useRef, useState } from "react";
import { Link, useNavigate, useParams, useSearchParams } from "react-router-dom";
import { Button, ConfirmDialog, Dialog, ErrorNote, Field, IconButton, inputClass, Loading, messageOf, useAction, useToast } from "../components/ui";
import { api } from "../lib/api";
import { formatDate, formatSize, trimOverlap } from "../lib/text";
import type { Collection, Doc, Passage } from "../lib/types";
import { isWorking, StatusText } from "./LibraryPage";

export function DocumentPage() {
  const { id } = useParams();
  const [params] = useSearchParams();
  const target = Number(params.get("passage")) || null;
  const navigate = useNavigate();
  const queryClient = useQueryClient();
  const toast = useToast();
  const [dialog, setDialog] = useState<"edit" | "delete" | null>(null);
  const marked = useRef<HTMLSpanElement>(null);
  const path = `/api/documents/${id}`;

  const document = useQuery({
    queryKey: ["document", id],
    queryFn: () => api.get<Doc>(path),
    refetchInterval: (q) => (isWorking(q.state.data) ? 2000 : false),
  });
  const passages = useQuery({ queryKey: ["passages", id], queryFn: () => api.get<Passage[]>(`${path}/passages`), enabled: document.data?.status === "Ready" });
  const text = useMemo(() => trimOverlap(passages.data ?? []), [passages.data]);

  useEffect(() => { marked.current?.scrollIntoView({ block: "center" }); }, [target, text]);

  if (document.isPending) return <Loading label="Opening document" />;
  if (document.isError) return <div className="mx-auto max-w-xl px-5 py-16"><ErrorNote>{messageOf(document.error)}</ErrorNote><Link to="/library" className="mt-4 inline-block text-sm font-semibold underline">Back to library</Link></div>;
  const doc = document.data;

  const refresh = () => {
    queryClient.invalidateQueries({ queryKey: ["documents"] });
    queryClient.invalidateQueries({ queryKey: ["document", id] });
    queryClient.invalidateQueries({ queryKey: ["collections"] });
  };
  const attempt = async (action: () => Promise<unknown>) => {
    try { await action(); } catch (error) { toast(messageOf(error), true); }
  };
  const download = () => attempt(async () => {
    const url = URL.createObjectURL(await api.blob(`${path}/file`));
    const link = window.document.createElement("a");
    link.href = url;
    link.download = doc.fileName;
    link.click();
    setTimeout(() => URL.revokeObjectURL(url), 10_000);
  });

  return (
    <div className="mx-auto max-w-6xl px-5 py-8 lg:px-8">
      <Link to="/library" className="inline-flex items-center gap-1.5 text-sm text-muted hover:text-ink"><ArrowLeft className="size-4" aria-hidden />Library</Link>
      <header className="mt-3 mb-8 flex flex-wrap items-start justify-between gap-4">
        <div className="min-w-0">
          <h1 className="text-2xl font-bold tracking-tight wrap-anywhere" dir="auto">{doc.title}</h1>
          <p className="mt-1 text-sm text-muted">
            {[doc.extension.slice(1).toUpperCase(), formatSize(doc.size), doc.pageCount > 0 && `${doc.pageCount} pages`, doc.collectionName, `added ${formatDate(doc.createdAt)}${doc.uploadedBy ? ` by ${doc.uploadedBy}` : ""}`].filter(Boolean).join(", ")}
          </p>
        </div>
        <div className="flex items-center gap-1">
          <IconButton label="Download original" onClick={download}><Download className="size-4" /></IconButton>
          {doc.canManage && <IconButton label="Edit details" onClick={() => setDialog("edit")}><Pencil className="size-4" /></IconButton>}
          {doc.canManage && <IconButton label="Delete document" onClick={() => setDialog("delete")}><Trash2 className="size-4" /></IconButton>}
          {doc.status === "Ready" && <Button className="ml-2" onClick={() => navigate(`/ask?document=${doc.id}`)}><MessageSquare className="size-4" aria-hidden />Ask about it</Button>}
        </div>
      </header>

      {doc.status === "Failed" && (
        <ErrorNote action={doc.canManage && <button type="button" className="inline-flex items-center gap-1.5 font-semibold underline" onClick={() => attempt(async () => { await api.post(`${path}/retry`); refresh(); })}><RotateCcw className="size-3.5" aria-hidden />Try again</button>}>{doc.error}</ErrorNote>
      )}
      {isWorking(doc) && <div className="rounded-2xl border border-line bg-surface p-6 text-sm"><StatusText doc={doc} /><p className="mt-1 text-muted">This page updates by itself. Long documents can take a few minutes.</p></div>}

      {doc.status === "Ready" && (
        <div className="grid gap-8 lg:grid-cols-[1fr_18rem]">
          <article dir="auto" className="order-2 rounded-2xl border border-line bg-surface px-6 py-8 font-doc text-[1.12rem] leading-[1.7] sm:px-10 lg:order-1">
            {passages.isPending && <Loading label="Loading text" />}
            {passages.isError && <ErrorNote>{messageOf(passages.error)}</ErrorNote>}
            {text.map((p, i) => {
              const newPage = p.page !== null && p.page !== text[i - 1]?.page;
              return (
                <div key={p.id}>
                  {newPage && <p className={`mb-3 font-sans text-xs font-semibold text-muted ${i > 0 ? "mt-8 border-t border-line pt-4" : ""}`}>Page {p.page}</p>}
                  <p className="whitespace-pre-line wrap-anywhere">
                    {p.id === target ? <span ref={marked} className="marked">{p.text}</span> : p.text}
                  </p>
                </div>
              );
            })}
          </article>
          <aside className="order-1 space-y-7 self-start text-sm lg:sticky lg:top-8 lg:order-2">
            {doc.summary && <section><h2 className="mb-1.5 font-semibold">Summary</h2><p dir="auto" className="leading-relaxed text-muted">{doc.summary}</p></section>}
            {doc.suggestedQuestions.length > 0 && (
              <section>
                <h2 className="mb-1.5 font-semibold">It can answer</h2>
                <ul className="divide-y divide-line">
                  {doc.suggestedQuestions.map((q) => <li key={q}><Link dir="auto" to={`/ask?document=${doc.id}&q=${encodeURIComponent(q)}`} className="block py-2.5 hover:underline">{q}</Link></li>)}
                </ul>
              </section>
            )}
          </aside>
        </div>
      )}

      {dialog === "edit" && <EditDialog doc={doc} onClose={() => setDialog(null)} onSaved={refresh} />}
      {dialog === "delete" && (
        <ConfirmDialog title={`Delete ${doc.title}?`} action="Delete document" onClose={() => setDialog(null)}
          onConfirm={async () => { await api.delete(path); queryClient.invalidateQueries({ queryKey: ["documents"] }); queryClient.invalidateQueries({ queryKey: ["collections"] }); navigate("/library"); }}>
          Nobody in the workspace will be able to open it or get answers from it. This can't be undone.
        </ConfirmDialog>
      )}
    </div>
  );
}

function EditDialog({ doc, onClose, onSaved }: { doc: Doc; onClose: () => void; onSaved: () => void }) {
  const { busy, error, run } = useAction();
  const collections = useQuery({ queryKey: ["collections"], queryFn: () => api.get<Collection[]>("/api/collections") });
  const [collectionId, setCollectionId] = useState(doc.collectionId ?? "");
  return (
    <Dialog title="Edit details" onClose={onClose}>
      <form className="space-y-4" onSubmit={(e) => {
        e.preventDefault();
        const title = String(new FormData(e.currentTarget).get("title")).trim();
        void run(async () => { await api.patch(`/api/documents/${doc.id}`, { title, collectionId: collectionId || null }); onSaved(); onClose(); });
      }}>
        {error && <ErrorNote>{error}</ErrorNote>}
        <Field label="Title" name="title" defaultValue={doc.title} maxLength={200} required />
        <label className="block text-sm font-semibold">Collection
          <select value={collectionId} onChange={(e) => setCollectionId(e.target.value)} className={`${inputClass} mt-1.5 font-normal`}>
            <option value="">No collection</option>
            {collections.data?.map((c) => <option key={c.id} value={c.id}>{c.name}</option>)}
          </select>
        </label>
        <div className="flex justify-end"><Button type="submit" busy={busy}>Save details</Button></div>
      </form>
    </Dialog>
  );
}
