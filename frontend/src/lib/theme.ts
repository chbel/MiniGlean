import { useSyncExternalStore } from "react";

export type ThemeChoice = "system" | "light" | "dark";
const key = "miniglean-theme";
const system = window.matchMedia("(prefers-color-scheme: dark)");
const listeners = new Set<() => void>();

const read = (): ThemeChoice => {
  const saved = localStorage.getItem(key);
  return saved === "light" || saved === "dark" ? saved : "system";
};

export function applyTheme() {
  const choice = read();
  document.documentElement.dataset.theme = choice === "system" ? (system.matches ? "dark" : "light") : choice;
}

export function setTheme(choice: ThemeChoice) {
  localStorage.setItem(key, choice);
  applyTheme();
  listeners.forEach((listener) => listener());
}

system.addEventListener("change", applyTheme);

export const useTheme = () => useSyncExternalStore((listener) => {
  listeners.add(listener);
  return () => listeners.delete(listener);
}, read);
