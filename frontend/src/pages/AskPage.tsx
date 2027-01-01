import { useQuery, useQueryClient } from "@tanstack/react-query";
import { ArrowUp, Check, Copy, ExternalLink, LoaderCircle, Pin, PinOff, Square, ThumbsDown, ThumbsUp, Trash2, X } from "lucide-react";
import { useEffect, useRef, useState } from "react";
import { Link, useNavigate, useParams, useSearchParams } from "react-router-dom";
import { Answer } from "../components/Answer";
import { Button, ConfirmDialog, ErrorNote, IconButton, Loading, messageOf, useToast } from "../components/ui";
import { api, askStream } from "../lib/api";
import { useMe } from "../lib/auth";
import { citedSources } from "../lib/text";
import type { ChatMessage, Collection, Conversation, Doc, Page, Source } from "../lib/types";

interface Draft { question: string; text: string; sources: Source[]; steps: string[]; error: string | null; streaming: boolean }

export function AskPage() {
  const { id } = useParams();
  const [params, setParams] = useSearchParams();
  const navigate = useNavigate();
  const queryClient = useQueryClient();
  const toast = useToast();
  const [draft, setDraft] = useState<Draft | null>(null);
  const [input, setInput] = useState("");
  const [deep, setDeep] = useState(false);
  const [collectionId, setCollectionId] = useState("");
  const [openSource, setOpenSource] = useState<Source | null>(null);
  const abort = useRef<AbortController | null>(null);
  const stopped = useRef(false);
  const savedId = useRef<string | null>(null);
  const bottom = useRef<HTMLDivElement>(null);
  const documentId = params.get("document") ?? undefined;

  const conversation = useQuery({
    queryKey: ["conversation", id],
    queryFn: () => api.get<Conversation>(`/api/conversations/${id}`),
    enabled: !!id,
  });
  const scopeDocument = useQuery({ queryKey: ["document", documentId], queryFn: () => api.get<Doc>(`/api/documents/${documentId}`), enabled: !!documentId });
  const collections = useQuery({ queryKey: ["collections"], queryFn: () => api.get<Collection[]>("/api/collections") });

  // Leaving for another conversation stops the current answer.
  // When a new conversation has just been saved, only its address changes, so an open source stays open.
  useEffect(() => {
    if (!id || savedId.current !== id) {
      setDraft(null);
      setOpenSource(null);
    }
    return () => abort.current?.abort();
  }, [id]);

  const ask = async (question: string) => {
    const controller = new AbortController();
    abort.current = controller;
    setInput("");
    setOpenSource(null);
    let state: Draft = { question, text: "", sources: [], steps: [], error: null, streaming: true };
    const update = (change: Partial<Draft>) => {
      state = { ...state, ...change };
      if (abort.current === controller) setDraft(state);
    };
    update({});

    let conversationId = id;
    try {
      for await (const event of askStream({ question, conversationId: id, collectionId: collectionId || undefined, documentId, deep }, controller.signal)) {
        if (event.name === "conversation") conversationId = event.data.id;
        else if (event.name === "step") update({ steps: [...state.steps, event.data.kind === "search" ? `Searching: ${event.data.detail}` : event.data.detail] });
        else if (event.name === "sources") update({ sources: event.data });
        else if (event.name === "token") update({ text: state.text + event.data.text });
        else if (event.name === "error") update({ error: event.data.message });
      }
    } catch (error) {
      if (controller.signal.aborted) {
        if (!stopped.current) return;
        // Give the server a moment to save the part that was already written.
        await new Promise((resolve) => setTimeout(resolve, 700));
      } else update({ error: messageOf(error) });
    }
    stopped.current = false;
    if (abort.current !== controller) return;

    if (!state.text) {
      // Nothing was saved, so hand the question back.
      if (state.error) update({ streaming: false });
      else setDraft(null);
      setInput(question);
      return;
    }
    try {
      await queryClient.fetchQuery({ queryKey: ["conversation", conversationId], queryFn: () => api.get<Conversation>(`/api/conversations/${conversationId}`), staleTime: 0 });
      queryClient.invalidateQueries({ queryKey: ["conversations"] });
      if (state.error) toast(state.error, true);
      setDraft(null);
      savedId.current = conversationId ?? null;
      if (conversationId !== id) navigate(`/ask/${conversationId}${documentId ? `?document=${documentId}` : ""}`, { replace: true });
    } catch {
      update({ streaming: false });
    }
  };
  const stop = () => {
    stopped.current = true;
    abort.current?.abort();
  };

  // A question arriving in the address (from search or a suggestion) is asked once, then removed from it.
  const incoming = params.get("q");
  useEffect(() => {
    if (!incoming || id) return;
    setParams((p) => { p.delete("q"); return p; }, { replace: true });
    void ask(incoming);
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [incoming]);

  const messages = conversation.data?.messages ?? [];
  const length = draft?.text.length ?? 0;
  useEffect(() => {
    bottom.current?.scrollIntoView({ block: "end" });
  }, [messages.length, draft?.question, draft?.steps.length, length]);

  const empty = !id && !draft;
  const composer = (
    <Composer value={input} onChange={setInput} onSubmit={() => ask(input.trim())} streaming={!!draft?.streaming} onStop={stop}
      deep={deep} onDeep={setDeep} collections={collections.data ?? []} collectionId={collectionId} onCollection={setCollectionId}
      documentTitle={documentId ? scopeDocument.data?.title ?? "This document" : null}
      onClearDocument={() => setParams((p) => { p.delete("document"); return p; }, { replace: true })} />
  );

  if (empty) return <Start onAsk={ask}>{composer}</Start>;

  return (
    <div className="flex h-full">
      <div className="flex min-w-0 flex-1 flex-col">
        {conversation.data && <ConversationHeader conversation={conversation.data} />}
        <div className="min-h-0 flex-1 overflow-y-auto px-5">
          <div className="mx-auto max-w-2xl space-y-8 py-8">
            {id && conversation.isPending && <Loading label="Opening conversation" />}
            {conversation.isError && <ErrorNote>{messageOf(conversation.error)}</ErrorNote>}
            {messages.map((m) => m.role === "User"
              ? <QuestionBubble key={m.id} text={m.content} />
              : <SavedAnswer key={m.id} message={m} conversationId={id!} onCite={setOpenSource} />)}
            {draft && (
              <>
                <QuestionBubble text={draft.question} />
                <div aria-busy={draft.streaming}>
                  {!draft.text && !draft.error && <Steps steps={draft.steps} />}
                  {draft.text && <Answer text={draft.text} sources={draft.sources} onCite={setOpenSource} />}
                  {draft.error && <ErrorNote>{draft.error}</ErrorNote>}
                </div>
              </>
            )}
            <div ref={bottom} />
          </div>
        </div>
        <div className="px-5 pb-5"><div className="mx-auto max-w-2xl">{composer}</div></div>
      </div>
      {openSource && <SourcePanel source={openSource} onClose={() => setOpenSource(null)} />}
    </div>
  );
}

function Start({ children, onAsk }: { children: React.ReactNode; onAsk: (question: string) => void }) {
  const { me } = useMe();
  const recent = useQuery({ queryKey: ["documents", "recent"], queryFn: () => api.get<Page<Doc>>("/api/documents?status=Ready") });
  const status = useQuery({ queryKey: ["status"], queryFn: () => api.get<{ aiReady: boolean }>("/api/status") });
  const suggestions = [...new Set((recent.data?.items ?? []).flatMap((d) => d.suggestedQuestions.slice(0, 1)))].slice(0, 4);
  return (
    <div className="mx-auto flex min-h-full max-w-2xl flex-col justify-center px-5 py-12">
      <h1 className="mb-6 text-3xl font-bold tracking-tight text-balance">What do you want to know, {me.name.split(" ")[0]}?</h1>
      {status.data?.aiReady === false && <div className="mb-4"><ErrorNote>AI is not set up yet. Add the AI settings on the server to index documents and ask questions.</ErrorNote></div>}
      {children}
      {suggestions.length > 0 ? (
        <div className="mt-8">
          <h2 className="mb-2 text-sm font-semibold text-muted">Your documents can answer</h2>
          <ul>
            {suggestions.map((q) => (
              <li key={q} className="border-b border-line last:border-0">
                <button type="button" onClick={() => onAsk(q)} dir="auto" className="w-full py-3 text-start text-sm hover:underline">{q}</button>
              </li>
            ))}
          </ul>
        </div>
      ) : recent.data?.total === 0 && (
        <p className="mt-6 text-sm text-muted">Answers come from your documents, and there are none ready yet. <Link to="/library" className="font-semibold text-ink underline">Add documents</Link></p>
      )}
    </div>
  );
}

function Composer(props: {
  value: string; onChange: (v: string) => void; onSubmit: () => void; streaming: boolean; onStop: () => void;
  deep: boolean; onDeep: (v: boolean) => void; collections: Collection[]; collectionId: string; onCollection: (v: string) => void;
  documentTitle: string | null; onClearDocument: () => void;
}) {
  const ref = useRef<HTMLTextAreaElement>(null);
  useEffect(() => {
    const el = ref.current!;
    el.style.height = "auto";
    el.style.height = `${Math.min(el.scrollHeight, 200)}px`;
  }, [props.value]);
  const canSend = props.value.trim().length > 0 && !props.streaming;
  return (
    <form onSubmit={(e) => { e.preventDefault(); if (canSend) props.onSubmit(); }}
      className="rounded-2xl border border-line bg-surface p-2 shadow-sm focus-within:border-pine">
      <textarea ref={ref} rows={1} autoFocus dir="auto" value={props.value} maxLength={4000} aria-label="Your question" placeholder="Ask about your documents"
        onChange={(e) => props.onChange(e.target.value)}
        onKeyDown={(e) => {
          if (e.key === "Enter" && !e.shiftKey && !e.nativeEvent.isComposing) {
            e.preventDefault();
            if (canSend) props.onSubmit();
          }
        }}
        className="block w-full resize-none bg-transparent px-3 py-2.5 text-base outline-none placeholder:text-muted" />
      <div className="flex flex-wrap items-center gap-2 px-1">
        {props.documentTitle !== null ? (
          <span className="inline-flex h-8 max-w-60 items-center gap-1 rounded-lg bg-sunken pl-3 text-sm">
            <span className="truncate">{props.documentTitle}</span>
            <IconButton label="Ask all documents instead" className="size-8" onClick={props.onClearDocument}><X className="size-3.5" /></IconButton>
          </span>
        ) : props.collections.length > 0 && (
          <select aria-label="Where to look" value={props.collectionId} onChange={(e) => props.onCollection(e.target.value)}
            className="h-8 max-w-48 rounded-lg bg-sunken px-2 text-sm">
            <option value="">All documents</option>
            {props.collections.map((c) => <option key={c.id} value={c.id}>{c.name}</option>)}
          </select>
        )}
        <label title="Checks the results and searches again for anything missing. Slower." className="inline-flex h-8 cursor-pointer items-center gap-2 rounded-lg px-2 text-sm text-muted hover:text-ink">
          <input type="checkbox" checked={props.deep} onChange={(e) => props.onDeep(e.target.checked)} className="size-4 accent-pine" />Deep search
        </label>
        <div className="ml-auto">
          {props.streaming
            ? <Button onClick={props.onStop} size="sm"><Square className="size-3.5 fill-current" aria-hidden />Stop</Button>
            : <Button type="submit" aria-label="Ask" disabled={!canSend} size="icon"><ArrowUp className="size-4" aria-hidden /></Button>}
        </div>
      </div>
    </form>
  );
}

const QuestionBubble = ({ text }: { text: string }) => (
  <p dir="auto" className="ml-auto w-fit max-w-[85%] rounded-2xl rounded-br-md bg-sunken px-4 py-2.5 whitespace-pre-wrap wrap-anywhere">{text}</p>
);

function Steps({ steps }: { steps: string[] }) {
  const shown = steps.length ? steps : ["Reading your question"];
  return (
    <ul role="status" className="space-y-2 text-sm text-muted">
      {shown.map((step, i) => (
        <li key={i} className="flex items-start gap-2.5">
          {i === shown.length - 1 ? <LoaderCircle className="mt-0.5 size-4 shrink-0 animate-spin" aria-hidden /> : <Check className="mt-0.5 size-4 shrink-0 text-pine" aria-hidden />}
          <span dir="auto">{step}</span>
        </li>
      ))}
    </ul>
  );
}

function SavedAnswer({ message, conversationId, onCite }: { message: ChatMessage; conversationId: string; onCite: (s: Source) => void }) {
  const queryClient = useQueryClient();
  const toast = useToast();
  const [copied, setCopied] = useState(false);
  const cited = citedSources(message.content, message.sources);

  const rate = async (helpful: boolean) => {
    const value = message.helpful === helpful ? null : helpful;
    const set = (v: boolean | null) => queryClient.setQueryData<Conversation>(["conversation", conversationId], (c) =>
      c && { ...c, messages: c.messages.map((m) => (m.id === message.id ? { ...m, helpful: v } : m)) });
    set(value);
    try {
      await api.put(`/api/conversations/messages/${message.id}/feedback`, { helpful: value });
    } catch (error) {
      set(message.helpful);
      toast(messageOf(error), true);
    }
  };
  const copy = async () => {
    try {
      await navigator.clipboard.writeText(message.content);
      setCopied(true);
      setTimeout(() => setCopied(false), 1500);
    } catch {
      toast("Your browser blocked copying.", true);
    }
  };

  return (
    <article>
      <Answer text={message.content} sources={message.sources} onCite={onCite} />
      {cited.length > 0 && (
        <ul aria-label="Sources" className="mt-4 flex flex-wrap gap-2">
          {cited.map((s) => (
            <li key={s.number}>
              <button type="button" onClick={() => onCite(s)} className="flex max-w-64 items-center gap-2 rounded-lg border border-line bg-surface px-2.5 py-1.5 text-sm hover:bg-sunken">
                <span className="inline-flex h-5 min-w-5 items-center justify-center rounded bg-marker px-1 text-xs font-bold text-on-marker">{s.number}</span>
                <span className="truncate">{s.title}</span>{s.page && <span className="shrink-0 text-muted">p. {s.page}</span>}
              </button>
            </li>
          ))}
        </ul>
      )}
      <div className="mt-2 -ml-2 flex">
        <IconButton label={copied ? "Copied" : "Copy answer"} onClick={copy}>{copied ? <Check className="size-4" /> : <Copy className="size-4" />}</IconButton>
        <IconButton label="Helpful" aria-pressed={message.helpful === true} onClick={() => rate(true)}><ThumbsUp className={`size-4 ${message.helpful === true ? "fill-current text-pine" : ""}`} /></IconButton>
        <IconButton label="Not helpful" aria-pressed={message.helpful === false} onClick={() => rate(false)}><ThumbsDown className={`size-4 ${message.helpful === false ? "fill-current text-danger" : ""}`} /></IconButton>
      </div>
    </article>
  );
}

function SourcePanel({ source, onClose }: { source: Source; onClose: () => void }) {
  useEffect(() => {
    const onKey = (e: KeyboardEvent) => { if (e.key === "Escape") onClose(); };
    window.addEventListener("keydown", onKey);
    return () => window.removeEventListener("keydown", onKey);
  }, [onClose]);
  return (
    <aside aria-label={`Source ${source.number}`} className="fixed inset-0 z-20 flex flex-col border-l border-line bg-surface lg:static lg:w-96 lg:shrink-0">
      <div className="flex items-start gap-3 border-b border-line p-5">
        <span className="mt-0.5 inline-flex h-6 min-w-6 items-center justify-center rounded bg-marker px-1 text-sm font-bold text-on-marker">{source.number}</span>
        <div className="min-w-0 flex-1">
          <h2 className="font-semibold wrap-anywhere">{source.title}</h2>
          {source.page && <p className="text-sm text-muted">Page {source.page}</p>}
        </div>
        <IconButton label="Close source" onClick={onClose} className="-mt-1.5 -mr-2"><X className="size-4" /></IconButton>
      </div>
      <p dir="auto" className="min-h-0 flex-1 overflow-y-auto p-5 font-doc text-[1.08rem] leading-relaxed whitespace-pre-line wrap-anywhere">{source.text}</p>
      <div className="border-t border-line p-4">
        <Link to={`/library/${source.documentId}?passage=${source.passageId}`} className="inline-flex items-center gap-2 text-sm font-semibold hover:underline">
          <ExternalLink className="size-4" aria-hidden />Read it in the document
        </Link>
      </div>
    </aside>
  );
}

function ConversationHeader({ conversation }: { conversation: Conversation }) {
  const queryClient = useQueryClient();
  const navigate = useNavigate();
  const toast = useToast();
  const [deleting, setDeleting] = useState(false);
  const path = `/api/conversations/${conversation.id}`;

  const update = async (change: { title?: string; pinned?: boolean }) => {
    try {
      await api.patch(path, { title: conversation.title, pinned: conversation.pinned, ...change });
      queryClient.setQueryData<Conversation>(["conversation", conversation.id], (c) => c && { ...c, ...change });
      queryClient.invalidateQueries({ queryKey: ["conversations"] });
    } catch (error) {
      toast(messageOf(error), true);
    }
  };

  return (
    <header className="flex items-center gap-1 border-b border-line px-5 py-2">
      <input key={conversation.title} defaultValue={conversation.title} aria-label="Conversation title" maxLength={120} dir="auto"
        onKeyDown={(e) => { if (e.key === "Enter") e.currentTarget.blur(); }}
        onBlur={(e) => {
          const title = e.target.value.trim();
          if (!title) e.target.value = conversation.title;
          else if (title !== conversation.title) void update({ title });
        }}
        className="h-9 min-w-0 flex-1 truncate rounded-lg bg-transparent px-2 font-semibold hover:bg-sunken focus:bg-sunken" />
      <IconButton label={conversation.pinned ? "Unpin" : "Pin"} onClick={() => update({ pinned: !conversation.pinned })}>
        {conversation.pinned ? <PinOff className="size-4" /> : <Pin className="size-4" />}
      </IconButton>
      <IconButton label="Delete conversation" onClick={() => setDeleting(true)}><Trash2 className="size-4" /></IconButton>
      {deleting && (
        <ConfirmDialog title="Delete this conversation?" action="Delete conversation" onClose={() => setDeleting(false)}
          onConfirm={async () => {
            await api.delete(path);
            queryClient.invalidateQueries({ queryKey: ["conversations"] });
            navigate("/ask");
          }}>
          Its questions and answers are removed for good. Your documents are not affected.
        </ConfirmDialog>
      )}
    </header>
  );
}
