import Markdown from "react-markdown";
import remarkGfm from "remark-gfm";
import { linkCitations } from "../lib/text";
import type { Source } from "../lib/types";

/** Renders model output. Models write <br> in tables, but HTML is never rendered, so it becomes a space. Images are dropped, so a document cannot make the page load outside addresses. */
export function Answer({ text, sources, onCite }: { text: string; sources: Source[]; onCite: (source: Source) => void }) {
  return (
    <div className="prose-answer" dir="auto">
      <Markdown remarkPlugins={[remarkGfm]} disallowedElements={["img"]} components={{
        table: ({ node: _, ...props }) => <div className="table-wrap"><table {...props} /></div>,
        a: ({ href, children }) => {
          const source = href?.startsWith("#source-") && sources.find((s) => s.number === Number(href.slice(8)));
          if (!source) return <a href={href} target="_blank" rel="noreferrer noopener" className="underline">{children}</a>;
          return (
            <button type="button" onClick={() => onCite(source)} title={source.title}
              aria-label={`Source ${source.number}: ${source.title}${source.page ? `, page ${source.page}` : ""}`}
              className="mx-0.5 inline-flex h-5 min-w-5 items-center justify-center rounded bg-marker px-1 align-[0.1em] text-xs font-bold text-on-marker transition hover:brightness-90">
              {source.number}
            </button>
          );
        },
      }}>
        {linkCitations(text.replace(/<br\s*\/?>/gi, " "), sources)}
      </Markdown>
    </div>
  );
}
