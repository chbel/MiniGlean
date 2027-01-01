import { useQuery } from "@tanstack/react-query";
import { ChartNoAxesColumn, ChevronsUpDown, Files, LogOut, Menu, MessageSquarePlus, Pin, Search, Settings, Users, X } from "lucide-react";
import { useEffect, useState } from "react";
import { NavLink, Outlet, useLocation, useNavigate } from "react-router-dom";
import { api } from "../lib/api";
import { useAuth, useMe } from "../lib/auth";
import type { ConversationSummary } from "../lib/types";
import { CommandPalette } from "./CommandPalette";
import { IconButton, Logo, messageOf, useToast } from "./ui";

export const shortcutLabel = /Mac|iPhone|iPad/.test(navigator.userAgent) ? "⌘K" : "Ctrl K";

const itemClass = ({ isActive }: { isActive: boolean }) =>
  `flex h-9 items-center gap-3 rounded-lg px-3 text-sm transition ${isActive ? "bg-sunken font-semibold" : "text-muted hover:bg-sunken hover:text-ink"}`;

export function AppShell() {
  const { isAdmin } = useMe();
  const [menuOpen, setMenuOpen] = useState(false);
  const [paletteOpen, setPaletteOpen] = useState(false);
  const location = useLocation();

  useEffect(() => setMenuOpen(false), [location.pathname]);
  useEffect(() => {
    const onKey = (e: KeyboardEvent) => {
      if ((e.ctrlKey || e.metaKey) && e.key.toLowerCase() === "k") {
        e.preventDefault();
        setPaletteOpen((open) => !open);
      }
      if (e.key === "Escape") setMenuOpen(false);
    };
    window.addEventListener("keydown", onKey);
    return () => window.removeEventListener("keydown", onKey);
  }, []);

  return (
    <div className="flex h-dvh flex-col lg:flex-row">
      <a href="#main" className="sr-only focus:not-sr-only focus:absolute focus:z-50 focus:m-2 focus:rounded-lg focus:bg-action focus:px-4 focus:py-2 focus:text-on-action">Skip to content</a>
      <div className="flex h-14 shrink-0 items-center justify-between border-b border-line px-4 lg:hidden">
        <Logo />
        <IconButton label="Open menu" aria-expanded={menuOpen} onClick={() => setMenuOpen(true)}><Menu className="size-5" /></IconButton>
      </div>
      {menuOpen && <div className="fixed inset-0 z-30 bg-black/50 lg:hidden" onClick={() => setMenuOpen(false)} />}

      <aside className={`fixed inset-y-0 left-0 z-40 w-72 flex-col border-r border-line bg-surface lg:static lg:flex lg:w-64 lg:shrink-0 ${menuOpen ? "flex" : "hidden"}`}>
        <div className="flex h-16 items-center justify-between px-5">
          <Logo />
          <IconButton label="Close menu" className="lg:hidden" onClick={() => setMenuOpen(false)}><X className="size-5" /></IconButton>
        </div>
        <WorkspaceSwitcher />
        <nav aria-label="Main" className="mt-4 space-y-0.5 px-3">
          <NavLink to="/ask" end className={itemClass}><MessageSquarePlus className="size-4" aria-hidden />New question</NavLink>
          <button type="button" onClick={() => setPaletteOpen(true)} className={`w-full ${itemClass({ isActive: false })}`}>
            <Search className="size-4" aria-hidden />Search<kbd className="ml-auto font-sans text-xs">{shortcutLabel}</kbd>
          </button>
          <NavLink to="/library" className={itemClass}><Files className="size-4" aria-hidden />Library</NavLink>
          <NavLink to="/team" className={itemClass}><Users className="size-4" aria-hidden />Team</NavLink>
          {isAdmin && <NavLink to="/insights" className={itemClass}><ChartNoAxesColumn className="size-4" aria-hidden />Insights</NavLink>}
        </nav>
        <ConversationList />
        <UserBar />
      </aside>

      <main id="main" tabIndex={-1} className="min-h-0 min-w-0 flex-1 overflow-y-auto outline-none"><Outlet /></main>
      {paletteOpen && <CommandPalette onClose={() => setPaletteOpen(false)} />}
    </div>
  );
}

function WorkspaceSwitcher() {
  const { me } = useMe();
  const { start } = useAuth();
  const toast = useToast();
  const navigate = useNavigate();
  if (me.workspaces.length < 2) return <p className="truncate px-5 text-sm font-semibold">{me.workspace.name}</p>;
  return (
    <div className="relative mx-3">
      <select aria-label="Workspace" value={me.workspace.id}
        onChange={async (e) => {
          try {
            await start(`/api/auth/switch/${e.target.value}`);
            navigate("/ask");
          } catch (error) {
            toast(messageOf(error), true);
          }
        }}
        className="h-10 w-full appearance-none truncate rounded-lg border border-line bg-surface pr-9 pl-3 text-sm font-semibold">
        {me.workspaces.map((w) => <option key={w.id} value={w.id}>{w.name}</option>)}
      </select>
      <ChevronsUpDown className="pointer-events-none absolute top-3 right-3 size-4 text-muted" aria-hidden />
    </div>
  );
}

function ConversationList() {
  const { data } = useQuery({ queryKey: ["conversations"], queryFn: () => api.get<ConversationSummary[]>("/api/conversations") });
  return (
    <nav aria-label="Your conversations" className="mt-6 min-h-0 flex-1 overflow-y-auto px-3 pb-3">
      <h2 className="px-3 pb-1.5 text-xs font-semibold text-muted">Your conversations</h2>
      {data?.length === 0 && <p className="px-3 text-sm text-muted">Questions you ask appear here. Only you can see them.</p>}
      {data?.map((c) => (
        <NavLink key={c.id} to={`/ask/${c.id}`} title={c.title} className={itemClass}>
          <span className="truncate" dir="auto">{c.title}</span>
          {c.pinned && <Pin className="ml-auto size-3.5 shrink-0" aria-label="Pinned" />}
        </NavLink>
      ))}
    </nav>
  );
}

function UserBar() {
  const { me } = useMe();
  const { signOut } = useAuth();
  return (
    <div className="flex items-center gap-1 border-t border-line p-3">
      <div className="min-w-0 flex-1 px-2">
        <p className="truncate text-sm font-semibold">{me.name}</p>
        <p className="truncate text-xs text-muted">{me.email}</p>
      </div>
      <NavLink to="/settings" aria-label="Settings" title="Settings" className="inline-flex size-9 items-center justify-center rounded-lg text-muted hover:bg-sunken hover:text-ink"><Settings className="size-4" /></NavLink>
      <IconButton label="Sign out" onClick={signOut}><LogOut className="size-4" /></IconButton>
    </div>
  );
}
