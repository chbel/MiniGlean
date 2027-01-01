import { useQuery } from "@tanstack/react-query";
import type { FormEvent, ReactNode } from "react";
import { Link, useLocation, useNavigate, useParams } from "react-router-dom";
import { Button, ErrorNote, Field, Loading, Logo, messageOf, useAction } from "../components/ui";
import { api } from "../lib/api";
import { useAuth } from "../lib/auth";
import type { Role } from "../lib/types";

function AuthLayout({ title, children }: { title: string; children: ReactNode }) {
  return (
    <div className="flex min-h-dvh flex-col">
      <header className="px-6 py-5"><Link to="/" aria-label="MiniGlean home"><Logo /></Link></header>
      <main className="mx-auto w-full max-w-sm flex-1 px-5 pt-[8vh] pb-12">
        <h1 className="mb-6 text-2xl font-bold tracking-tight text-balance">{title}</h1>
        {children}
      </main>
    </div>
  );
}

const values = (e: FormEvent<HTMLFormElement>) => {
  e.preventDefault();
  return Object.fromEntries(new FormData(e.currentTarget)) as Record<string, string>;
};

export function LoginPage() {
  const { start } = useAuth();
  const { busy, error, run } = useAction();
  const { state } = useLocation();
  return (
    <AuthLayout title="Sign in">
      <form className="space-y-4" onSubmit={(e) => { const body = values(e); run(() => start("/api/auth/login", body)); }}>
        {error && <ErrorNote>{error}</ErrorNote>}
        <Field label="Email" name="email" type="email" autoComplete="email" required autoFocus />
        <Field label="Password" name="password" type="password" autoComplete="current-password" required />
        <Button type="submit" busy={busy} className="w-full">Sign in</Button>
      </form>
      <p className="mt-6 text-sm text-muted">New here? <Link to="/register" state={state} className="font-semibold text-ink underline">Create a workspace</Link></p>
    </AuthLayout>
  );
}

export function RegisterPage() {
  const { start } = useAuth();
  const { busy, error, run } = useAction();
  return (
    <AuthLayout title="Create your workspace">
      <form className="space-y-4" onSubmit={(e) => { const body = values(e); run(() => start("/api/auth/register", body)); }}>
        {error && <ErrorNote>{error}</ErrorNote>}
        <Field label="Workspace name" name="workspaceName" maxLength={80} autoComplete="organization" required autoFocus hint="Usually your company or team. You can change it later." />
        <PersonFields />
        <Button type="submit" busy={busy} className="w-full">Create workspace</Button>
      </form>
      <p className="mt-6 text-sm text-muted">Already have an account? <Link to="/login" className="font-semibold text-ink underline">Sign in</Link></p>
    </AuthLayout>
  );
}

function PersonFields({ email }: { email?: string }) {
  return (
    <>
      <Field label="Your name" name="name" maxLength={80} autoComplete="name" required />
      <Field label="Email" name="email" type="email" autoComplete="email" defaultValue={email} readOnly={!!email} required />
      <Field label="Password" name="password" type="password" minLength={10} maxLength={128} autoComplete="new-password" required hint="At least 10 characters." />
    </>
  );
}

export function InvitePage() {
  const { token = "" } = useParams();
  const { me, start, signOut } = useAuth();
  const navigate = useNavigate();
  const { busy, error, run } = useAction();
  const path = `/api/auth/invitations/${encodeURIComponent(token)}`;
  const invite = useQuery({
    queryKey: ["invite", token],
    queryFn: () => api.get<{ workspaceName: string; email: string; role: Role }>(path),
    staleTime: Infinity,
    // Once accepted, the link is used up; asking again would only show an error.
    refetchOnWindowFocus: false,
  });

  if (invite.isPending) return <Loading label="Opening your invitation" />;
  if (invite.isError) return <AuthLayout title="This invitation can't be used"><ErrorNote>{messageOf(invite.error)}</ErrorNote><p className="mt-4 text-sm text-muted">Ask the person who invited you for a new link.</p></AuthLayout>;

  const { workspaceName, email } = invite.data;
  const join = (action: () => Promise<void>) => run(async () => { await action(); navigate("/ask", { replace: true }); });
  return (
    <AuthLayout title={`Join ${workspaceName}`}>
      <div className="space-y-4">
        {error && <ErrorNote>{error}</ErrorNote>}
        {me?.email === email ? (
          <Button busy={busy} className="w-full" onClick={() => join(() => start(`${path}/accept`))}>Join as {me.name}</Button>
        ) : me ? (
          <>
            <p className="text-sm text-muted">This invitation is for {email}, but you are signed in as {me.email}.</p>
            <Button variant="secondary" className="w-full" onClick={signOut}>Sign out to continue</Button>
          </>
        ) : (
          <>
            <form className="space-y-4" onSubmit={(e) => { const body = values(e); join(() => start("/api/auth/register", { ...body, inviteToken: token })); }}>
              <PersonFields email={email} />
              <Button type="submit" busy={busy} className="w-full">Join workspace</Button>
            </form>
            <p className="text-sm text-muted">Already have an account? <Link to="/login" state={{ from: `/invite/${token}` }} className="font-semibold text-ink underline">Sign in to join</Link></p>
          </>
        )}
      </div>
    </AuthLayout>
  );
}
