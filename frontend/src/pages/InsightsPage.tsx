import { useQuery } from "@tanstack/react-query";
import { useState } from "react";
import { Link } from "react-router-dom";
import { ErrorNote, Loading, messageOf, PageHeader } from "../components/ui";
import { api } from "../lib/api";
import { plural } from "../lib/text";
import type { Insights } from "../lib/types";

export function InsightsPage() {
  const { data, isPending, isError, error } = useQuery({ queryKey: ["insights"], queryFn: () => api.get<Insights>("/api/insights") });
  if (isPending) return <Loading label="Loading insights" />;
  if (isError) return <div className="mx-auto max-w-xl px-5 py-16"><ErrorNote>{messageOf(error)}</ErrorNote></div>;
  const rated = data.helpful + data.notHelpful;
  return (
    <div className="mx-auto max-w-4xl px-5 py-8 lg:px-8">
      <PageHeader title="Insights">The last 30 days, in totals only. Nobody's questions are shown here.</PageHeader>
      <dl className="mb-10 grid grid-cols-2 gap-x-6 gap-y-6 md:grid-cols-4">
        <Stat label="Questions answered" value={data.questions.toLocaleString()} />
        <Stat label="Answers without a source" value={data.withoutSources.toLocaleString()} note={data.withoutSources > 0 ? "May point to missing documents" : undefined} />
        <Stat label="Rated helpful" value={rated ? `${Math.round((data.helpful / rated) * 100)}%` : "–"} note={rated ? `${plural(rated, "rating")}` : "No ratings yet"} />
        <Stat label="Documents ready" value={data.documents.toLocaleString()} note={plural(data.members, "member")} />
      </dl>
      <DailyChart days={data.days} />
      <section className="mt-10">
        <h2 className="mb-3 font-semibold">Most cited documents</h2>
        {data.topDocuments.length === 0 ? <p className="text-sm text-muted">Documents appear here once answers cite them.</p> : (
          <ol className="divide-y divide-line">
            {data.topDocuments.map((d) => (
              <li key={d.id} className="flex items-center justify-between gap-4 py-3 text-sm">
                <Link to={`/library/${d.id}`} className="truncate font-semibold hover:underline">{d.title}</Link>
                <span className="shrink-0 text-muted">{plural(d.answers, "answer")}</span>
              </li>
            ))}
          </ol>
        )}
      </section>
    </div>
  );
}

const Stat = ({ label, value, note }: { label: string; value: string; note?: string }) => (
  <div>
    <dt className="text-sm text-muted">{label}</dt>
    <dd className="mt-1 text-3xl font-bold tracking-tight">{value}</dd>
    {note && <dd className="mt-0.5 text-xs text-muted">{note}</dd>}
  </div>
);

const dayLabel = (day: string) => new Date(`${day}T00:00:00`).toLocaleDateString(undefined, { day: "numeric", month: "short" });

function DailyChart({ days }: { days: Insights["days"] }) {
  const [active, setActive] = useState<number | null>(null);
  const max = Math.max(...days.map((d) => d.questions));
  // A round top line: the smallest of 2, 5, 10, 20, 50… that holds the highest bar.
  const top = [1, 10, 100, 1000, 10000].flatMap((n) => [2 * n, 4 * n, 10 * n]).find((n) => n >= max) ?? max;
  const shown = active === null ? null : days[active];
  return (
    <section aria-labelledby="daily">
      <div className="mb-3 flex items-baseline justify-between gap-4">
        <h2 id="daily" className="font-semibold">Questions per day</h2>
        <p className="text-sm text-muted tabular-nums" aria-live="polite">{shown && `${dayLabel(shown.day)}: ${plural(shown.questions, "question")}`}</p>
      </div>
      <div className="flex gap-3">
        <div className="flex h-44 flex-col justify-between text-right text-xs text-muted tabular-nums" aria-hidden><span>{top}</span><span>{top / 2}</span><span>0</span></div>
        <div className="min-w-0 flex-1">
          <div className="relative h-44" onMouseLeave={() => setActive(null)}>
            {[0, 50].map((y) => <div key={y} className="absolute inset-x-0 border-t border-line" style={{ top: `${y}%` }} />)}
            <div className="absolute inset-0 flex border-b border-muted">
              {days.map((d, i) => (
                <div key={d.day} onMouseEnter={() => setActive(i)} onClick={() => setActive(i)} className="flex h-full flex-1 items-end px-px">
                  <div className={`mx-auto w-full max-w-5 rounded-t bg-pine transition-opacity ${active !== null && active !== i ? "opacity-45" : ""}`}
                    style={{ height: d.questions ? `max(3px, ${(d.questions / top) * 100}%)` : 0 }} />
                </div>
              ))}
            </div>
          </div>
          <div className="mt-1.5 flex justify-between text-xs text-muted" aria-hidden><span>{dayLabel(days[0]!.day)}</span><span>{dayLabel(days[14]!.day)}</span><span>{dayLabel(days[29]!.day)}</span></div>
        </div>
      </div>
      <details className="mt-3 text-sm">
        <summary className="w-fit text-muted hover:text-ink">Show as table</summary>
        <div className="mt-2 max-h-64 max-w-xs overflow-y-auto">
          <table className="w-full"><thead><tr className="text-left"><th>Day</th><th className="text-right">Questions</th></tr></thead>
            <tbody>{days.toReversed().map((d) => <tr key={d.day} className="border-t border-line"><td className="py-1">{dayLabel(d.day)}</td><td className="text-right tabular-nums">{d.questions}</td></tr>)}</tbody>
          </table>
        </div>
      </details>
    </section>
  );
}
