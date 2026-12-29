import { Link } from "react-router-dom";

interface TileProps {
  to: string;
  title: string;
  // The public path of the picture; the tile shows an empty frame without one.
  picture?: string | undefined;
  // The line under the name, the count of a group.
  note?: string;
}

// A picture with its name under it, the unit of the mod's home and of its index pages.
export function Tile({ to, title, picture, note }: TileProps) {
  return (
    <Link className="tile" to={to} title={title}>
      <span className={picture === undefined ? "tile-pic empty" : "tile-pic"}>
        {picture !== undefined && <img src={picture} alt="" loading="lazy" />}
      </span>
      <span className="tile-name">{title}</span>
      {note !== undefined && <span className="tile-note">{note}</span>}
    </Link>
  );
}
