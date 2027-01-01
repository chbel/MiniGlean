import type { ReactNode } from "react";
import { Navigate, Route, Routes, useLocation } from "react-router-dom";
import { AppShell } from "./components/AppShell";
import { Loading } from "./components/ui";
import { useAuth, useMe } from "./lib/auth";
import { AskPage } from "./pages/AskPage";
import { InvitePage, LoginPage, RegisterPage } from "./pages/AuthPages";
import { DocumentPage } from "./pages/DocumentPage";
import { InsightsPage } from "./pages/InsightsPage";
import { LandingPage } from "./pages/LandingPage";
import { LibraryPage } from "./pages/LibraryPage";
import { SearchPage } from "./pages/SearchPage";
import { SettingsPage } from "./pages/SettingsPage";
import { TeamPage } from "./pages/TeamPage";

function SignedIn() {
  const { me } = useAuth();
  const location = useLocation();
  if (!me) return <Navigate to="/login" replace state={{ from: location.pathname + location.search }} />;
  // A new key per workspace drops every page's local state on a switch.
  return <AppShell key={me.workspace.id} />;
}

function SignedOut({ children }: { children: ReactNode }) {
  const { me } = useAuth();
  const from = (useLocation().state as { from?: string } | null)?.from;
  return me ? <Navigate to={from ?? "/ask"} replace /> : children;
}

function AdminOnly({ children }: { children: ReactNode }) {
  return useMe().isAdmin ? children : <Navigate to="/ask" replace />;
}

export function App() {
  const { loading } = useAuth();
  if (loading) return <Loading label="Opening MiniGlean" />;
  return (
    <Routes>
      <Route path="/" element={<SignedOut><LandingPage /></SignedOut>} />
      <Route path="/login" element={<SignedOut><LoginPage /></SignedOut>} />
      <Route path="/register" element={<SignedOut><RegisterPage /></SignedOut>} />
      <Route path="/invite/:token" element={<InvitePage />} />
      <Route element={<SignedIn />}>
        <Route path="/ask/:id?" element={<AskPage />} />
        <Route path="/search" element={<SearchPage />} />
        <Route path="/library" element={<LibraryPage />} />
        <Route path="/library/:id" element={<DocumentPage />} />
        <Route path="/team" element={<TeamPage />} />
        <Route path="/insights" element={<AdminOnly><InsightsPage /></AdminOnly>} />
        <Route path="/settings" element={<SettingsPage />} />
      </Route>
      <Route path="*" element={<Navigate to="/" replace />} />
    </Routes>
  );
}
