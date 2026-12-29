import { StrictMode } from "react";
import { createRoot } from "react-dom/client";
import { App, createAppRouter } from "./App.js";
import "@fontsource/michroma/latin-400.css";
import "@fontsource/ibm-plex-sans/400.css";
import "@fontsource/ibm-plex-sans/500.css";
import "@fontsource/ibm-plex-sans/600.css";
import "@fontsource/ibm-plex-mono/400.css";
import "./styles/base.css";
import "./styles/blocks.css";
import "./styles/kinds/design.css";
import "./styles/kinds/guide.css";
import "./styles/kinds/library.css";
import "./styles/kinds/machine.css";
import "./styles/kinds/part.css";
import "./styles/kinds/mechanic.css";
import "./styles/landing.css";
import "./styles/wiki.css";

const root = document.getElementById("root");
if (root === null) throw new Error("missing #root element");

// The prerendered page stays on screen until the first render, so that render
// waits for the current page's text.
const router = createAppRouter();
const ready = router.state.initialized
  ? Promise.resolve()
  : new Promise<void>((resolve) => {
      const stop = router.subscribe((state) => {
        if (!state.initialized) return;
        stop();
        resolve();
      });
    });

void ready.then(() => {
  createRoot(root).render(
    <StrictMode>
      <App router={router} />
    </StrictMode>
  );
});
