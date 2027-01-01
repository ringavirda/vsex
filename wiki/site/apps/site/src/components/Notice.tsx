import { STRINGS } from "@exwiki/content/strings";

/** The warning every player of the mods should see before anything else, on the front page and each current mod's home. */
export function Notice() {
  return (
    <aside className="notice" data-pagefind-ignore="">
      <b>{STRINGS.notice.title}</b>
      <p>{STRINGS.notice.text}</p>
    </aside>
  );
}
