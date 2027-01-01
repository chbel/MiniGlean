import { useQuery } from "@tanstack/react-query";
import { useEffect, useState } from "react";
import { Link, useSearchParams } from "react-router-dom";
import { Button, Empty, ErrorNote, inputClass, Loading, messageOf, PageHeader } from "../components/ui";
import { api } from "../lib/api";
import { markWords } from "../lib/text";
import type { Hit } from "../lib/types";

export function SearchPage() {
  const [params, setParams] = useSearchParams();
  const q = params.get("q") ?? "";
  const [text, setText] = useState(q);
  useEffect(() => setText(q), [q]);
  const results = useQuery({ queryKey: ["search", q], queryFn: ({ signal }) => api.get<Hit[]>(`/api/search?q=${encodeURIComponent(q)}`, signal), enabled: !!q, staleTime: 60_000 });

  return (
    <div className="mx-auto max-w-3xl px-5 py-8 lg:px-8">
      <PageHeader title="Find passages">See the original text without a written answer.</PageHeader>
      <form role="search" className="mb-8 flex gap-2" onSubmit={(e) => { e.preventDefault(); if (text.trim()) setParams({ q: text.trim() }); }}>
        <input type="search" autoFocus value={text} maxLength={300} onChange={(e) => setText(e.target.value)} aria-label="Words or idea to find" placeholder="Words or an idea" dir="auto" className={inputClass} />
        <Button type="submit">Find</Button>
      </form>
      {q && results.isPending && <Loading label="Searching" />}
      {results.isError && <ErrorNote>{messageOf(results.error)}</ErrorNote>}
      {results.data?.length === 0 && <Empty title="Nothing found">Try other words, or check that the document is ready in your library.</Empty>}
      <ol className="divide-y divide-line">
        {results.data?.map((hit) => (
          <li key={hit.passageId} className="py-6 first:pt-0">
            <Link to={`/library/${hit.documentId}?passage=${hit.passageId}`} className="font-semibold hover:underline">{hit.title}</Link>
            {hit.page && <span className="ml-2 text-sm text-muted">page {hit.page}</span>}
            <p dir="auto" className="mt-2 line-clamp-5 font-doc text-[1.08rem] leading-relaxed wrap-anywhere">
              {markWords(hit.text, q).map((part, i) => (part.hit ? <mark key={i} className="marked">{part.text}</mark> : part.text))}
            </p>
          </li>
        ))}
      </ol>
    </div>
  );
}
