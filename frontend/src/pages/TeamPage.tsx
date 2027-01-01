import { useQuery, useQueryClient } from "@tanstack/react-query";
import { Copy } from "lucide-react";
import { useState } from "react";
import { Button, ConfirmDialog, ErrorNote, Field, Loading, messageOf, PageHeader, useAction, useToast } from "../components/ui";
import { api } from "../lib/api";
import { useAuth, useMe } from "../lib/auth";
import { formatDate } from "../lib/text";
import type { Invitation, Member, Role } from "../lib/types";

const rank: Record<Role, number> = { Member: 0, Admin: 1, Owner: 2 };
const selectClass = "h-9 rounded-lg border border-line bg-surface px-2 text-sm";

export function TeamPage() {
  const { me, isAdmin, isOwner } = useMe();
  const { signOut } = useAuth();
  const queryClient = useQueryClient();
  const toast = useToast();
  const [removing, setRemoving] = useState<Member | null>(null);
  const members = useQuery({ queryKey: ["members"], queryFn: () => api.get<Member[]>("/api/team/members") });
  const refresh = () => queryClient.invalidateQueries({ queryKey: ["members"] });

  const changeRole = async (member: Member, role: Role) => {
    try {
      await api.patch(`/api/team/members/${member.userId}`, { role });
      toast(`${member.name} is now ${role === "Admin" ? "an admin" : "a member"}.`);
    } catch (error) {
      toast(messageOf(error), true);
    }
    refresh();
  };

  const leaving = removing?.userId === me.id;
  return (
    <div className="mx-auto max-w-3xl px-5 py-8 lg:px-8">
      <PageHeader title="Team">Everyone here can read and ask about all documents in {me.workspace.name}. Admins also manage people and every document.</PageHeader>
      {isAdmin && <Invitations canInviteAdmins={isOwner} />}
      <h2 className="mb-3 font-semibold">Members</h2>
      {members.isPending && <Loading />}
      {members.isError && <ErrorNote>{messageOf(members.error)}</ErrorNote>}
      <ul className="divide-y divide-line rounded-2xl border border-line bg-surface empty:hidden">
        {members.data?.map((m) => {
          const canManage = isAdmin && rank[m.role] < rank[me.workspace.role] && m.userId !== me.id;
          return (
            <li key={m.userId} className="flex flex-wrap items-center gap-x-4 gap-y-2 px-4 py-3.5">
              <div className="min-w-0 flex-1 basis-48">
                <p className="truncate font-semibold">{m.name}{m.userId === me.id && <span className="font-normal text-muted"> (you)</span>}</p>
                <p className="truncate text-sm text-muted">{m.email}</p>
              </div>
              {canManage && isOwner ? (
                <select aria-label={`Role of ${m.name}`} value={m.role} onChange={(e) => changeRole(m, e.target.value as Role)} className={selectClass}>
                  <option>Member</option><option>Admin</option>
                </select>
              ) : <span className="text-sm text-muted">{m.role}</span>}
              {canManage && <Button variant="ghost" size="sm" className="text-danger" onClick={() => setRemoving(m)}>Remove</Button>}
              {m.userId === me.id && m.role !== "Owner" && <Button variant="ghost" size="sm" className="text-danger" onClick={() => setRemoving(m)}>Leave</Button>}
            </li>
          );
        })}
      </ul>
      {removing && (
        <ConfirmDialog title={leaving ? `Leave ${me.workspace.name}?` : `Remove ${removing.name}?`} action={leaving ? "Leave workspace" : "Remove member"} onClose={() => setRemoving(null)}
          onConfirm={async () => { await api.delete(`/api/team/members/${removing.userId}`); if (leaving) await signOut(); else refresh(); }}>
          {leaving ? "You lose access immediately and need a new invitation to return." : "They lose access immediately. Documents they added stay in the library."}
        </ConfirmDialog>
      )}
    </div>
  );
}

function Invitations({ canInviteAdmins }: { canInviteAdmins: boolean }) {
  const queryClient = useQueryClient();
  const toast = useToast();
  const { busy, error, run } = useAction();
  const [link, setLink] = useState<{ email: string; url: string } | null>(null);
  const pending = useQuery({ queryKey: ["invitations"], queryFn: () => api.get<Invitation[]>("/api/team/invitations") });
  const refresh = () => queryClient.invalidateQueries({ queryKey: ["invitations"] });

  return (
    <section className="mb-10">
      <h2 className="mb-3 font-semibold">Invite someone</h2>
      <form className="flex flex-wrap items-end gap-3" onSubmit={(e) => {
        e.preventDefault();
        const form = e.currentTarget;
        const body = Object.fromEntries(new FormData(form)) as { email: string; role?: string };
        void run(async () => {
          const created = await api.post<{ invitation: Invitation; token: string }>("/api/team/invitations", { role: "Member", ...body });
          setLink({ email: created.invitation.email, url: `${location.origin}/invite/${created.token}` });
          form.reset();
          refresh();
        });
      }}>
        <div className="min-w-56 flex-1"><Field label="Email" name="email" type="email" maxLength={254} required /></div>
        {canInviteAdmins && <select name="role" aria-label="Role" className={`${selectClass} h-10`}><option>Member</option><option>Admin</option></select>}
        <Button type="submit" busy={busy}>Create invite link</Button>
      </form>
      {error && <div className="mt-3"><ErrorNote>{error}</ErrorNote></div>}
      {link && (
        <div className="mt-4 rounded-xl bg-sunken p-4 text-sm">
          <p>Send this link to <strong>{link.email}</strong>. It works once, for 7 days, and is shown only now.</p>
          <div className="mt-3 flex gap-2">
            <input readOnly value={link.url} aria-label="Invite link" onFocus={(e) => e.target.select()} className="h-10 min-w-0 flex-1 rounded-lg border border-line bg-surface px-3" />
            <Button variant="secondary" onClick={() => navigator.clipboard.writeText(link.url).then(() => toast("Invite link copied."), () => toast("Select the link and copy it by hand.", true))}><Copy className="size-4" aria-hidden />Copy link</Button>
          </div>
        </div>
      )}
      {!!pending.data?.length && (
        <ul aria-label="Pending invitations" className="mt-4 divide-y divide-line text-sm">
          {pending.data.map((i) => (
            <li key={i.id} className="flex items-center gap-3 py-2.5">
              <span className="min-w-0 flex-1 truncate">{i.email}</span>
              <span className="text-muted">{i.role}, expires {formatDate(i.expiresAt)}</span>
              <button type="button" className="font-semibold text-danger hover:underline" onClick={async () => {
                try { await api.delete(`/api/team/invitations/${i.id}`); } catch (e) { toast(messageOf(e), true); }
                refresh();
              }}>Cancel</button>
            </li>
          ))}
        </ul>
      )}
    </section>
  );
}
