import { Link } from "react-router-dom";
import { STRINGS } from "@exwiki/content/strings";
import { SUCCESSORS } from "../sectionMeta.js";

// The line under an older mod's tile that leads to its successor; nothing for any other `section/key`.
export function Successor({ id }: { id: string }) {
  const successor = SUCCESSORS[id];
  if (successor === undefined) return null;
  return (
    <p className="successor">
      <Link to={successor.to}>{STRINGS.front.successor.replace("{mod}", successor.name)}</Link>
    </p>
  );
}
