import { useEffect, useRef, useState } from "react";
import { Link, useLocation } from "react-router-dom";
import { STRINGS } from "@exwiki/content/strings";
import type { PageIndex } from "@exwiki/content";
import { IconChevron } from "../icons.js";
import { GuideGrid, stagesOf } from "./GuideGrid.js";
import { pageHref } from "../pageHref.js";

// The one line above a guide page: its step, the steps either side of it, and a button that opens every step.
export function GuideBar({ index, slug }: { index: PageIndex; slug: string }) {
  const [open, setOpen] = useState(false);
  const button = useRef<HTMLButtonElement>(null);
  const location = useLocation();
  const stages = stagesOf(index);
  const order = stages.flatMap((stage) => stage.slugs);
  const at = order.indexOf(slug);

  useEffect(() => setOpen(false), [location.pathname]);
  useEffect(() => {
    if (!open) return undefined;
    const close = (event: KeyboardEvent): void => {
      if (event.key !== "Escape") return;
      setOpen(false);
      button.current?.focus();
    };
    document.addEventListener("keydown", close);
    return () => document.removeEventListener("keydown", close);
  }, [open]);

  if (at < 0) return null;
  const titleOf = (target: string): string => index.pages.find((page) => page.slug === target)?.title ?? target;
  const side = (target: string | undefined, className: string, label: string) =>
    target === undefined ? (
      <span className={`${className} none`} aria-hidden="true">
        <IconChevron />
      </span>
    ) : (
      <Link className={className} to={pageHref(index.section, index.key, target)} aria-label={`${label}: ${titleOf(target)}`}>
        <IconChevron />
      </Link>
    );
  const step = STRINGS.guidePage.stepOf.replace("{n}", String(at + 1)).replace("{m}", String(order.length));
  const here = `${step}: ${titleOf(slug)}`;
  return (
    <div className="guide-bar" data-pagefind-ignore="">
      <div className="bar" role="navigation" aria-label={STRINGS.guidePage.stepsLabel}>
        {side(order[at - 1], "prev", STRINGS.guidePage.previousStep)}
        <span className="here" title={here}>
          {step}
          <span className="title">: {titleOf(slug)}</span>
        </span>
        {side(order[at + 1], "next", STRINGS.guidePage.nextStep)}
        <button ref={button} type="button" aria-expanded={open} aria-controls="guide-steps" onClick={() => setOpen(!open)}>
          {STRINGS.guidePage.allSteps}
        </button>
      </div>
      {open && (
        <div className="steps-panel" id="guide-steps">
          <GuideGrid index={index} stages={stages} />
        </div>
      )}
    </div>
  );
}
