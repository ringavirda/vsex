import { Fragment } from "react";
import { Link } from "react-router-dom";
import { STRINGS } from "@exwiki/content/strings";
import type { Card as CardData, CardGroup, CardLink, Section } from "@exwiki/content";
import { pageHref } from "../pageHref.js";

interface CardProps {
  card: CardData;
  section: Section;
  mod: string;
}

// Past this many codes the list is folded into a disclosure, so a family of
// forty codes does not push the rest of the card off the screen.
const COLLAPSE_AT = 8;

// A fact row. `wide` stacks the label over its value, which is what a code
// needs: the value column alone is narrower than an id.
function Row({ label, wide, children }: { label: string; wide?: boolean; children: React.ReactNode }) {
  return (
    <div className={wide === true ? "card-row card-row-wide" : "card-row"}>
      <dt>{label}</dt>
      <dd>{children}</dd>
    </div>
  );
}

// A code as the card shows it: a break offered after each of its own
// separators and nowhere else, since a code broken inside a word cannot be
// copied into a command.
function Code({ value }: { value: string }) {
  const parts = value.split(/(?<=[:-])/);
  return (
    <code>
      {parts.map((part, at) => (
        <Fragment key={at}>
          {part}
          {at < parts.length - 1 && <wbr />}
        </Fragment>
      ))}
    </code>
  );
}

// An entry of a card list: a link to another page, a link to a place in this
// one, or, with neither, its plain name (a vanilla output has no page). An
// entry that carries its own route names a page of another mod.
function Entry({ link, section, mod }: { link: CardLink; section: Section; mod: string }) {
  if (link.anchor !== undefined) return <a href={link.anchor}>{link.title}</a>;
  if (link.slug === "" && link.route === undefined) return <>{link.title}</>;
  return <Link to={link.route ?? pageHref(section, mod, link.slug)}>{link.title}</Link>;
}

function Group({ group, section, mod }: { group: CardGroup; section: Section; mod: string }) {
  return (
    <section className="card-section">
      <h2>{group.title}</h2>
      <ul>
        {group.links.map((link, i) => (
          <li key={link.slug === "" ? `${link.title}-${i}` : link.slug}>
            {link.note !== undefined && <span className="card-note">{link.note} </span>}
            <Entry link={link} section={section} mod={mod} />
            {link.count !== undefined && (
              <span className="card-count">
                {" "}
                {link.count} {link.count === 1 ? STRINGS.ui.cell : STRINGS.ui.cells}
              </span>
            )}
          </li>
        ))}
      </ul>
    </section>
  );
}

// The infobox of a page: the family's own facts when it names one, then a
// titled list per group the generator gave it. The recipes themselves render
// in the article, under "Made by"; the card only points there.
export function Card({ card, section, mod }: CardProps) {
  const facts = card.facts;
  // One line per display name, with the codes it covers: a family of forty
  // codes under one name is one line, not forty.
  const variants = (
    <ul className="card-variants">
      {facts?.variants?.map((variant) => (
        <li key={variant.name}>
          {variant.name} <Code value={variant.codes.join(", ")} />
        </li>
      ))}
    </ul>
  );
  const listed = facts?.variants !== undefined && facts.variants.length > 0;
  const codeCount = (facts?.variants ?? []).reduce((count, variant) => count + variant.codes.length, 0);
  const showVariants = facts !== undefined && (listed || facts.variantSummary != null);

  return (
    <aside className="card" aria-label="At a glance">
      {facts !== undefined && (
        <dl>
          {facts.id !== undefined && (
            <Row label="Id" wide>
              <Code value={facts.id} />
            </Row>
          )}
          {facts.size != null && <Row label="Size">{facts.size}</Row>}
          {facts.driveCell != null && (
            <Row label="Drive cell">
              <code>{facts.driveCell}</code>
            </Row>
          )}
          {facts.stack != null && <Row label="Stack">{facts.stack}</Row>}
          {facts.material != null && <Row label="Material">{facts.material}</Row>}
          {facts.miningTier != null && <Row label="Mining tier">{facts.miningTier}</Row>}
          {facts.durability != null && <Row label="Durability">{facts.durability}</Row>}
          {facts.toolTier != null && <Row label="Tool tier">{facts.toolTier}</Row>}
          {facts.attackPower != null && <Row label="Attack">{facts.attackPower}</Row>}
          {facts.miningSpeed !== undefined && facts.miningSpeed.length > 0 && (
            <Row label="Mining speed">
              {facts.miningSpeed.map((entry) => `${entry.material.toLowerCase()} ${entry.speed}`).join(", ")}
            </Row>
          )}
          {showVariants && (
            <Row label={`Variants (${facts.variantCount ?? 0})`} wide>
              {facts.variantSummary != null && <p className="card-variant-summary">{facts.variantSummary}</p>}
              {listed &&
                (codeCount > COLLAPSE_AT ? (
                  <details>
                    <summary>{STRINGS.ui.showAll}</summary>
                    {variants}
                  </details>
                ) : (
                  variants
                ))}
            </Row>
          )}
        </dl>
      )}
      {card.groups.map((group) => (
        <Group key={group.title} group={group} section={section} mod={mod} />
      ))}
    </aside>
  );
}

// The card's groups as lines at the foot of a full-width page: a title and
// its links on one line each.
export function CardLines({ card, section, mod }: CardProps) {
  return (
    <nav className="page-links" aria-label="Related pages">
      {card.groups.map((group) => (
        <p key={group.title}>
          <span className="page-links-title">{group.title}</span>
          {group.links.map((link, i) => (
            <span key={link.slug === "" ? `${link.title}-${i}` : link.slug}>
              {link.note !== undefined && <span className="card-note">{link.note} </span>}
              <Entry link={link} section={section} mod={mod} />
              {link.count !== undefined && (
                <span className="card-count">
                  {" "}
                  {link.count} {link.count === 1 ? STRINGS.ui.cell : STRINGS.ui.cells}
                </span>
              )}
            </span>
          ))}
        </p>
      ))}
    </nav>
  );
}
