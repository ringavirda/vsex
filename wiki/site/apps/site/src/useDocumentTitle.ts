import { useEffect } from "react";

// Sets document.title for the route's lifetime; the prerender script
// captures the title after each route settles, so every route needs its own.
export function useDocumentTitle(title: string): void {
  useEffect(() => {
    document.title = title;
  }, [title]);
}
