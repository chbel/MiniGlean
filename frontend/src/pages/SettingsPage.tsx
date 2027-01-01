import type { ReactNode } from "react";
import { Button, ErrorNote, Field, PageHeader, useAction, useToast } from "../components/ui";
import { api } from "../lib/api";
import { useAuth, useMe } from "../lib/auth";
import { setTheme, useTheme, type ThemeChoice } from "../lib/theme";

function SettingsForm({ title, action, saved, onSave, children }: {
  title: string; action: string; saved: string; onSave: (values: Record<string, string>) => Promise<void>; children: ReactNode;
}) {
  const { busy, error, run } = useAction();
  const toast = useToast();
  return (
    <section className="border-t border-line py-8">
      <h2 className="mb-4 font-semibold">{title}</h2>
      <form className="max-w-sm space-y-4" onSubmit={(e) => {
        e.preventDefault();
        const form = e.currentTarget;
        const values = Object.fromEntries(new FormData(form)) as Record<string, string>;
        void run(async () => {
          await onSave(values);
          form.querySelectorAll<HTMLInputElement>("input[type=password]").forEach((input) => { input.value = ""; });
          toast(saved);
        });
      }}>
        {error && <ErrorNote>{error}</ErrorNote>}
        {children}
        <Button type="submit" variant="secondary" busy={busy}>{action}</Button>
      </form>
    </section>
  );
}

export function SettingsPage() {
  const { me, isAdmin } = useMe();
  const { reload, start } = useAuth();
  const theme = useTheme();
  return (
    <div className="mx-auto max-w-2xl px-5 py-8 lg:px-8">
      <PageHeader title="Settings" />
      <fieldset className="pb-8">
        <legend className="mb-3 font-semibold">Appearance</legend>
        <div className="flex gap-5 text-sm">
          {(["system", "light", "dark"] as ThemeChoice[]).map((choice) => (
            <label key={choice} className="flex cursor-pointer items-center gap-2 capitalize">
              <input type="radio" name="theme" checked={theme === choice} onChange={() => setTheme(choice)} className="size-4 accent-pine" />{choice}
            </label>
          ))}
        </div>
      </fieldset>
      <SettingsForm title="Your profile" action="Save name" saved="Name saved." onSave={async (v) => { await api.patch("/api/auth/me", v); await reload(); }}>
        <Field label="Name" name="name" defaultValue={me.name} maxLength={80} required />
      </SettingsForm>
      {isAdmin && (
        <SettingsForm title="Workspace" action="Save workspace name" saved="Workspace name saved." onSave={async (v) => { await api.patch("/api/team/workspace", v); await reload(); }}>
          <Field label="Workspace name" name="name" defaultValue={me.workspace.name} maxLength={80} required />
        </SettingsForm>
      )}
      <SettingsForm title="Password" action="Change password" saved="Password changed. Other devices were signed out." onSave={(v) => start("/api/auth/password", v)}>
        <Field label="Current password" name="currentPassword" type="password" autoComplete="current-password" required />
        <Field label="New password" name="newPassword" type="password" autoComplete="new-password" minLength={10} maxLength={128} required hint="At least 10 characters." />
      </SettingsForm>
    </div>
  );
}
