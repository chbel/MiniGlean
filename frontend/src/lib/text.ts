import type { Passage, Source } from "./types";

export const formatSize = (bytes: number) =>
  bytes < 1024 ? `${bytes} B` : bytes < 1024 * 1024 ? `${Math.round(bytes / 1024)} KB` : `${(bytes / 1024 / 1024).toFixed(1)} MB`;

export const formatDate = (iso: string) =>
  new Date(iso).toLocaleDateString(undefined, { day: "numeric", month: "short", year: "numeric" });

export const plural = (count: number, one: string, many = `${one}s`) => `${count.toLocaleString()} ${count === 1 ? one : many}`;

/** Turns [2] into a link the renderer shows as a citation. Unknown numbers stay as written. A full stop goes before its citations, so it never wraps onto a line of its own. */
export function linkCitations(markdown: string, sources: Source[]) {
  const known = new Set(sources.map((s) => s.number));
  return markdown
    .replace(/(?:\s*\[\d{1,2}\])+\.(?=\s|$)/g, (match) => `. ${match.slice(0, -1).trim()}`)
    .replace(/\[(\d{1,2})\](?!\()/g, (match, n) => (known.has(Number(n)) ? `[${n}](#source-${n})` : match));
}

export function citedSources(answer: string, sources: Source[]) {
  const numbers = new Set([...answer.matchAll(/\[(\d{1,2})\]/g)].map((m) => Number(m[1])));
  return sources.filter((s) => numbers.has(s.number));
}

/** Passages overlap so search never cuts an idea in half. Readers should not see that text twice. */
export function trimOverlap(passages: Passage[]): Passage[] {
  return passages.map((passage, i) => {
    const previous = passages[i - 1];
    if (!previous || previous.page !== passage.page) return passage;
    for (let size = Math.min(200, passage.text.length - 1, previous.text.length); size > 8; size--) {
      if (previous.text.endsWith(passage.text.slice(0, size))) return { ...passage, text: passage.text.slice(size).trimStart() };
    }
    return passage;
  });
}

/** Splits text into parts, marking those that match a word of the query. */
export function markWords(text: string, query: string): { text: string; hit: boolean }[] {
  const words = [...new Set(query.toLowerCase().match(/[\p{L}\p{N}]{3,}/gu) ?? [])];
  if (words.length === 0) return [{ text, hit: false }];
  const pattern = new RegExp(`(?<![\\p{L}\\p{N}])(${words.join("|")})(?![\\p{L}\\p{N}])`, "giu");
  return text.split(pattern).map((part, i) => ({ text: part, hit: i % 2 === 1 })).filter((part) => part.text);
}
