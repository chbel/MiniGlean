import { useQueryClient } from "@tanstack/react-query";
import { createContext, useCallback, useContext, useEffect, useMemo, useRef, useState, type ReactNode } from "react";
import { api, onSessionChange, refreshSession, setAccessToken } from "./api";
import type { Me, Session } from "./types";

interface Auth {
  me: Me | null;
  loading: boolean;
  /** Runs any call that returns a session: sign in, register, switch workspace, accept invitation. */
  start: (path: string, body?: unknown) => Promise<void>;
  reload: () => Promise<void>;
  signOut: () => Promise<void>;
}

const AuthContext = createContext<Auth | null>(null);

export function AuthProvider({ children }: { children: ReactNode }) {
  const queryClient = useQueryClient();
  const [me, setMe] = useState<Me | null>(null);
  const [loading, setLoading] = useState(true);
  const identity = useRef("");

  const apply = useCallback((session: Session | null) => {
    setAccessToken(session?.accessToken ?? null);
    const next = session ? `${session.me.id}/${session.me.workspace.id}` : "";
    // Never show cached data of another person or workspace.
    if (identity.current !== next) queryClient.clear();
    identity.current = next;
    setMe(session?.me ?? null);
  }, [queryClient]);

  useEffect(() => {
    onSessionChange(apply);
    refreshSession().catch(() => null).finally(() => setLoading(false));
  }, [apply]);

  const value = useMemo<Auth>(() => ({
    me,
    loading,
    start: async (path, body) => apply(await api.post<Session>(path, body)),
    reload: async () => setMe(await api.get<Me>("/api/auth/me")),
    signOut: async () => {
      await api.post("/api/auth/logout").catch(() => null);
      apply(null);
    },
  }), [me, loading, apply]);

  return <AuthContext value={value}>{children}</AuthContext>;
}

export function useAuth() {
  const auth = useContext(AuthContext);
  if (!auth) throw new Error("useAuth needs AuthProvider");
  return auth;
}

/** For pages that only render when signed in. */
export function useMe() {
  const { me } = useAuth();
  if (!me) throw new Error("useMe needs a signed-in user");
  return { me, isAdmin: me.workspace.role !== "Member", isOwner: me.workspace.role === "Owner" };
}
