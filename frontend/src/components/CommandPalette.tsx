import { useQuery } from "@tanstack/react-query";
import { FileText, MessageCircle, Search, Sparkles } from "lucide-react";
import { useEffect, useRef, useState } from "react";
import { useNavigate } from "react-router-dom";
import { api } from "../lib/api";
import type { ConversationSummary, Doc, Page } from "../lib/types";

export function CommandPalette({ onClose }: { onClose: () => void }) {
  const ref = useRef<HTMLDialogElement>(null);
  const navigate = useNavigate();
  const [text, setText] = useState("");
  const [term, setTerm] = useState("");
  const [active, setActive] = useState(0);
  const query = text.trim();

  useEffect(() => { ref.current?.showModal?.(); }, []);
  useEffect(() => {
    const timer = setTimeout(() => setTerm(query), 200);
    return () => clearTimeout(timer);
  }, [query]);

  const { data: documents } = useQuery({
    queryKey: ["documents", "palette", term],
    queryFn: () => api.get<Page<Doc>>(`/api/documents?search=${encodeURIComponent(term)}`),
    placeholderData: (previous) => previous,
  });
  const { data: conversations } = useQuery({ queryKey: ["conversations"], queryFn: () => api.get<ConversationSummary[]>("/api/conversations") });

  const items = [
    ...(query ? [
      { key: "ask", icon: Sparkles, label: `Ask “${query}”`, to: `/ask?q=${encodeURIComponent(query)}` },
      { key: "search", icon: Search, label: `Find passages about “${query}”`, to: `/search?q=${encodeURIComponent(query)}` },
    ] : []),
    ...(documents?.items.slice(0, 6) ?? []).map((d) => ({ key: d.id, icon: FileText, label: d.title, to: `/library/${d.id}` })),
    ...(conversations ?? []).filter((c) => c.title.toLowerCase().includes(query.toLowerCase())).slice(0, 5)
      .map((c) => ({ key: c.id, icon: MessageCircle, label: c.title, to: `/ask/${c.id}` })),
  ];
  const current = Math.min(active, items.length - 1);

  const go = (to: string) => {
    onClose();
    navigate(to);
  };

  return (
    <dialog ref={ref} aria-label="Search" onCancel={(e) => { e.preventDefault(); onClose(); }}
      onMouseDown={(e) => { if (e.target === ref.current) onClose(); }}
      className="mt-[12vh] w-[calc(100%-2rem)] max-w-xl overflow-hidden rounded-2xl bg-surface p-0 text-ink shadow-2xl">
      <input autoFocus role="combobox" aria-expanded aria-controls="palette-list" aria-activedescendant={items[current] && `palette-${current}`}
        value={text} maxLength={300} placeholder="Ask, or find a document or conversation" aria-label="Search"
        onChange={(e) => { setText(e.target.value); setActive(0); }}
        onKeyDown={(e) => {
          if (e.key === "ArrowDown" || e.key === "ArrowUp") {
            e.preventDefault();
            if (items.length) setActive((current + (e.key === "ArrowDown" ? 1 : items.length - 1)) % items.length);
          } else if (e.key === "Enter" && !e.nativeEvent.isComposing && items[current]) {
            e.preventDefault();
            go(items[current].to);
          }
        }}
        className="h-14 w-full border-b border-line bg-transparent px-5 text-base outline-none placeholder:text-muted" />
      <ul id="palette-list" role="listbox" aria-label="Results" className="max-h-[50vh] overflow-y-auto p-2">
        {items.map((item, i) => (
          <li key={item.key} id={`palette-${i}`} role="option" aria-selected={i === current}
            onMouseMove={() => setActive(i)} onClick={() => go(item.to)}
            className={`flex h-10 cursor-pointer items-center gap-3 rounded-lg px-3 text-sm ${i === current ? "bg-sunken" : ""}`}>
            <item.icon className="size-4 shrink-0 text-muted" aria-hidden /><span className="truncate" dir="auto">{item.label}</span>
          </li>
        ))}
        {items.length === 0 && <li className="px-3 py-6 text-center text-sm text-muted">Type to search documents and conversations.</li>}
      </ul>
    </dialog>
  );
}
