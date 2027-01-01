import { Link } from "react-router-dom";
import { Logo } from "../components/ui";

const linkButton = "inline-flex h-11 items-center rounded-lg px-5 text-sm font-semibold transition";

export function LandingPage() {
  return (
    <div className="min-h-dvh">
      <header className="mx-auto flex h-18 max-w-6xl items-center justify-between px-5">
        <Logo />
        <Link to="/login" className={`${linkButton} hover:bg-sunken`}>Sign in</Link>
      </header>

      <main className="mx-auto max-w-6xl px-5">
        <section className="grid items-center gap-12 py-12 lg:grid-cols-[1.05fr_1fr] lg:py-20">
          <div>
            <h1 className="text-[clamp(2.5rem,6vw,4.25rem)] leading-[1.04] font-bold tracking-[-0.035em] text-balance">
              Answers with the line they came from <span className="marked swipe">highlighted</span>.
            </h1>
            <p className="mt-6 max-w-lg text-lg text-muted">
              Upload your team's policies, contracts and manuals, then ask in plain language. Every claim links to the exact passage, so you can check it in one click.
            </p>
            <div className="mt-8 flex flex-wrap gap-3">
              <Link to="/register" className={`${linkButton} bg-action text-on-action hover:opacity-90`}>Create a workspace</Link>
            </div>
          </div>
          <Example />
        </section>

        <section className="grid gap-x-12 gap-y-8 border-t border-line py-14 md:grid-cols-3">
          {[
            ["It looks twice", "Search matches both meaning and exact words. In deep mode, the assistant checks what it found and searches again for anything missing."],
            ["It says when it doesn't know", "Answers use only your documents. If the information isn't there, you're told so instead of getting a guess."],
            ["Your workspace stays yours", "Each workspace sees only its own documents, and your conversations are visible only to you."],
          ].map(([title, text]) => (
            <div key={title}>
              <h2 className="font-semibold">{title}</h2>
              <p className="mt-2 text-sm leading-relaxed text-muted">{text}</p>
            </div>
          ))}
        </section>
      </main>
      <footer className="mx-auto max-w-6xl px-5 pb-10 text-sm text-muted">Runs on open-weight models: gpt-oss-120b, Gemma 4 and BGE-M3.</footer>
    </div>
  );
}

function Example() {
  return (
    <figure aria-label="Example question and answer" className="rounded-2xl border border-line bg-surface p-5 shadow-[0_24px_60px_-30px_rgb(20_33_29/0.35)] sm:p-7">
      <p className="ml-auto w-fit rounded-2xl rounded-br-md bg-sunken px-4 py-2.5 text-sm">Can I carry unused leave into next year?</p>
      <p className="mt-5 leading-relaxed">
        Yes, up to five days, if you use them by 31 March.
        <span className="ml-1 inline-flex size-5 items-center justify-center rounded bg-marker text-xs font-bold text-on-marker">1</span>
      </p>
      <div className="mt-6 border-t border-line pt-5">
        <p className="text-sm font-semibold">Employee handbook <span className="font-normal text-muted">page 14</span></p>
        <p className="mt-2 font-doc text-[1.08rem] leading-relaxed">
          Annual leave should be taken in the year it is earned. <span className="marked">Up to five unused days may be carried over and must be taken before 31 March.</span> Days beyond this limit expire.
        </p>
      </div>
      <figcaption className="mt-5 text-xs text-muted">Example with a sample document</figcaption>
    </figure>
  );
}
