import { useCallback, useEffect, useRef, useState } from "react";
import { createRoot, type Root } from "react-dom/client";
import type { PlantData } from "@exwiki/content";
import { Plant } from "@exwiki/content/plant";
import { STRINGS } from "@exwiki/content/strings";
import { IconClose } from "../icons.js";
import { editUrl } from "../editUrl.js";
import { bindParts } from "../partStates.js";

const DISCORD_THREAD = "https://discord.com/channels/302152934249070593/1514596011081994331";

// The image the overlay is showing and the words under it.
interface Enlarged {
  src: string;
  alt: string;
  caption: string;
}

interface Size {
  width: number;
  height: number;
}

// The share of the viewport an enlarged image takes at most, across and down,
// and the share a small one is scaled up to.
const MAX_WIDTH = 0.96;
const MAX_HEIGHT = 0.92;
const SMALL = 0.6;

// The pixel size the overlay paints an image at: fitted inside the viewport
// and never past its natural size, except an image under `SMALL` of the
// viewport both ways, which is scaled up to that share. Null while the natural
// size is unknown (an image the browser has not loaded), which leaves the
// sizing to the stylesheet's own bounds.
export function fitted(natural: Size, view: Size): Size | null {
  if (natural.width <= 0 || natural.height <= 0) return null;
  const small = natural.width < view.width * SMALL && natural.height < view.height * SMALL;
  const scale = small
    ? Math.min((view.width * SMALL) / natural.width, (view.height * SMALL) / natural.height)
    : Math.min(
        1,
        (view.width * MAX_WIDTH) / natural.width,
        (view.height * MAX_HEIGHT) / natural.height
      );
  return { width: Math.round(natural.width * scale), height: Math.round(natural.height * scale) };
}

// The words under an enlarged image: its own alt text, else the caption of the
// figure it sits in, else nothing.
function captionOf(image: HTMLImageElement): string {
  const alt = image.getAttribute("alt") ?? "";
  if (alt.trim() !== "") return alt;
  return image.closest("figure")?.querySelector("figcaption")?.textContent?.trim() ?? "";
}

// The picture the browser is showing: a shape's animation under reduced
// motion shows its first frame through its <picture>, and that is enlarged.
function shownSource(image: HTMLImageElement): string {
  return image.currentSrc === "" ? (image.getAttribute("src") ?? "") : image.currentSrc;
}

// The images that open enlarged: every figure's, and every picture tile's
// outside a link, a crafting slot and an item's name.
const ENLARGEABLE = "figure img, .pic:not(a .pic, .slot .pic, .item .pic) img";

// The enlargeable image a click or a keypress landed on, or null for anywhere
// else in the article.
function imageAt(target: EventTarget | null): HTMLImageElement | null {
  const found = target instanceof Element ? target.closest(ENLARGEABLE) : null;
  return found instanceof HTMLImageElement ? found : null;
}

interface ArticleProps {
  html: string;
  // The page's workspace-relative markdown or lang file, when the build knows
  // one; renders an "Edit this page" link into its GitHub source.
  source?: string;
  // Links to the Discord thread where readers discuss the designs.
  comments?: boolean;
}

// A page's own article HTML, with its figures and pictures enlarged in an overlay
// on click or on Enter. The HTML is injected raw, so one delegated listener on the
// article answers for every image in it; the images are given the tab order
// here, since nothing in the markup carries it. Each `figure.plant` has its
// static frame replaced by the live Plant once its data file arrives; a fetch
// that fails leaves the static frame.
export function Article({ html, source, comments = false }: ArticleProps) {
  const body = useRef<HTMLDivElement>(null);
  const closeButton = useRef<HTMLButtonElement>(null);
  const enlargedImage = useRef<HTMLImageElement>(null);
  // The element focus returns to once the overlay closes.
  const opener = useRef<HTMLElement | null>(null);
  const [enlarged, setEnlarged] = useState<Enlarged | null>(null);
  const [size, setSize] = useState<Size | null>(null);

  useEffect(() => {
    body.current?.querySelectorAll(ENLARGEABLE).forEach((image) => {
      image.setAttribute("tabindex", "0");
    });
  }, [html]);

  useEffect(() => {
    const root = body.current;
    return root === null ? undefined : bindParts(root, window);
  }, [html]);

  useEffect(() => {
    const controller = new AbortController();
    const roots: Root[] = [];
    body.current?.querySelectorAll<HTMLElement>("figure.plant").forEach((figure) => {
      const frame = figure.querySelector(".plant-frame");
      const source = figure.dataset["plant"];
      if (frame === null || source === undefined) return;
      fetch(source, { signal: controller.signal })
        .then((response) => (response.ok ? (response.json() as Promise<PlantData>) : null))
        .then((data) => {
          if (data === null || controller.signal.aborted) return;
          const root = createRoot(frame);
          roots.push(root);
          root.render(<Plant data={data} />);
        })
        .catch(() => {
          // Aborted on unmount, or the file is unreadable: the static frame stays.
        });
    });
    return () => {
      controller.abort();
      // A root cannot unmount synchronously while React is committing this one.
      queueMicrotask(() => {
        for (const root of roots) root.unmount();
      });
    };
  }, [html]);

  const open = useCallback((image: HTMLImageElement) => {
    opener.current = image;
    setEnlarged({
      src: shownSource(image),
      alt: image.getAttribute("alt") ?? "",
      caption: captionOf(image)
    });
  }, []);

  const close = useCallback(() => {
    setEnlarged(null);
    setSize(null);
    opener.current?.focus();
    opener.current = null;
  }, []);

  const measure = useCallback(() => {
    const image = enlargedImage.current;
    if (image === null) return;
    setSize(
      fitted(
        { width: image.naturalWidth, height: image.naturalHeight },
        { width: window.innerWidth, height: window.innerHeight }
      )
    );
  }, []);

  useEffect(() => {
    if (enlarged === null) return;
    closeButton.current?.focus();
    measure();
    const onKey = (event: KeyboardEvent): void => {
      if (event.key === "Escape") close();
    };
    document.addEventListener("keydown", onKey);
    window.addEventListener("resize", measure);
    return () => {
      document.removeEventListener("keydown", onKey);
      window.removeEventListener("resize", measure);
    };
  }, [enlarged, close, measure]);

  const href = source !== undefined ? editUrl(source) : null;

  return (
    <>
      {/* The HTML is ours: built by packages/content from our own markdown,
          never from an untrusted source. */}
      <div
        ref={body}
        className="wiki-body"
        onClick={(event) => {
          const image = imageAt(event.target);
          if (image !== null) open(image);
        }}
        onKeyDown={(event) => {
          if (event.key !== "Enter") return;
          const image = imageAt(event.target);
          if (image === null) return;
          event.preventDefault();
          open(image);
        }}
        dangerouslySetInnerHTML={{ __html: html }}
      />
      {comments && (
        <p className="comment-link">
          <a href={DISCORD_THREAD} target="_blank" rel="noreferrer">
            {STRINGS.ui.commentDesign}
          </a>
        </p>
      )}
      {href !== null && (
        <p className="edit-link">
          <a href={href} target="_blank" rel="noreferrer">
            {STRINGS.ui.editPage}
          </a>
        </p>
      )}
      {enlarged !== null && (
        <div
          className="lightbox"
          role="dialog"
          aria-modal="true"
          aria-label={enlarged.caption === "" ? "Enlarged image" : enlarged.caption}
          onClick={close}
        >
          <button type="button" className="lightbox-close icon-button" aria-label="Close" ref={closeButton}>
            <IconClose />
          </button>
          <img
            ref={enlargedImage}
            className="lightbox-image"
            src={enlarged.src}
            alt={enlarged.alt}
            onLoad={measure}
            {...(size !== null ? { style: { width: size.width, height: size.height } } : {})}
          />
          {enlarged.caption !== "" && <p className="lightbox-caption">{enlarged.caption}</p>}
        </div>
      )}
    </>
  );
}
