import { useEffect, useState } from "react";
import { IconMoon, IconSun } from "../icons.js";

type Scheme = "light" | "dark";

const STORAGE_KEY = "exwiki-scheme";

function initialScheme(): Scheme {
  if (typeof window === "undefined") return "light";
  const stored = window.localStorage.getItem(STORAGE_KEY);
  if (stored === "light" || stored === "dark") return stored;
  return window.matchMedia("(prefers-color-scheme: dark)").matches ? "dark" : "light";
}

export function ThemeToggle() {
  const [scheme, setScheme] = useState<Scheme>(initialScheme);

  useEffect(() => {
    document.documentElement.dataset["scheme"] = scheme;
    window.localStorage.setItem(STORAGE_KEY, scheme);
  }, [scheme]);

  return (
    <button
      type="button"
      className="icon-button theme-toggle"
      aria-label={scheme === "light" ? "Switch to dark mode" : "Switch to light mode"}
      onClick={() => setScheme((current) => (current === "light" ? "dark" : "light"))}
    >
      {scheme === "light" ? <IconMoon /> : <IconSun />}
    </button>
  );
}
