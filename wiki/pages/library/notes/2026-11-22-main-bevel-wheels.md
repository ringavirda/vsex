---
books: [treatiseonmillsm02fair, amanualsteameng01rankgoog]
---
# Bevel and mitre wheels for a main shaft: what Fairbairn Part II gives (1863)

**Covers** the rules and tables in W. Fairbairn, "Treatise on Mills and Millwork, Part II" (treatiseonmillsm02fair.pdf) that
size a toothed wheel, and every bevel or mitre pair that book describes on a first-motion or main shaft. Page numbers are
the book's printed folios; the PDF page is the folio plus 26 up to p. 126 and plus 30 or more after (see
the Fairbairn book digest of 2026-09-24). Tables on pp. 34, 35, 43, 47, 48, 101 and 125 were read from the page images; the
formulae of pp. 43-45 were read from the image of pp. 43-44. Read for this digest: pp. 8, 12-14, 33-35, 36-48, 82-83,
93-98, 100-108, 122-128, 184-186, 192-196. Not read: the Part I volume and the 1864 engine volume (no text layer, so
only scans), Plates IX-X, the wheel lists of the cotton (p. 181), woollen (p. 189) and powder mill tables, and the
Narva list (p. 204) beyond a glance. Rankine's manual (amanualsteameng01rankgoog) was only grepped: it defines a
mitre wheel as a bevel wheel of equal shafts and equal teeth (printed p. 31 of its Part 1 front matter scan), and no
strength rule for gear teeth was found in the pages grepped. Rose (modernmachinesho01roseuoft) gave no hit for
mitre or bevel gear. Anything marked "Inferred" is arithmetic of this digest, not a page.

## 1. The rule cited as "Tredgold pp. 43-44"

It is in Fairbairn Part II, section "Strength of the Teeth of Wheels", pp. 41-48. It limits two different things,
and the 400 lb figure is the second.

- Load on the teeth (p. 42): "The pressure on the teeth varies directly as the horse-power transmitted and inversely
  as the velocity of revolution." P = 550 H / V, P the statical pressure in lb, V the pitch-line speed in ft/s, H hp.
  Example: 24 ft wheel, 5 ft pinion, 150 hp, 25 rpm, V = 31.4 ft/s, P = 2627 lb. Impact from "sudden accelerations or
  retardations" needs an allowance that "is great in the gearing of rolling mills" (p. 42); no number is given.
- Tooth strength (p. 43): the tooth is taken as a short beam, load on one corner. Tredgold: "W = f d^2 / 5", d the
  tooth thickness; adding a third for wear, "W = f d^2 (1 - 1/3)^2 / 5 = f d^2 / 10.25"; for cast iron f = 15,300,
  so d = sqrt(W / 1500): "the thickness necessary for the tooth in inches is equal to the square root of the stress
  on the tooth in pounds divided by 1500." Strength therefore goes as thickness squared, and thickness is fixed by
  the load alone. Breadth does not enter this formula.
- Breadth (p. 43): "the breadths of the teeth being deduced, on the principle that the stress should not exceed 400
  lbs. per inch breadth". So 400 lb per inch is a working limit of load per inch of face, set for durability: p. 46
  says the table "has been calculated on the assumption that 400 lbs. per inch is the greatest working stress which
  is consistent with durability in ordinary cases". It is not a tooth-strength limit; the tooth bends at a much higher
  load than breadth x 400.
- Table of thickness, breadth and pitch (p. 43). Stress in lb at the pitch line / thickness in / breadth in / pitch
  in: 400 / 0.52 / 1 / 1.1; 800 / 0.73 / 2 / 1.5; 1,200 / 0.90 / 3 / 1.9; 1,600 / 1.03 / 4 / 2.2; 2,000 / 1.15 / 5 /
  2.4; 2,400 / 1.26 / 6 / 2.7; 2,800 / 1.36 / 7 / 2.9; 3,200 / 1.46 / 8 / 3.0; 3,600 / 1.56 / 9 / 3.3; 4,000 / 1.64 /
  10 / 3.4; 4,400 / 1.70 / 11 / 3.6; 4,800 / 1.78 / 12 / 3.7; 5,200 / 1.86 / 13 / 3.9; 5,600 / 1.93 / 14 / 4.0;
  6,000 / 2.00 / 15 / 4.2. It stops at 6,000 lb.
- Tredgold's second rule (p. 44): d = (3/4) sqrt(H / v) for cast iron, H hp, v ft/s: "divide that number by the
  velocity in feet per second of the pitch line ...; extract the square root of the quotient, and three-fourths of
  this root will be the least thickness of cast-iron teeth". Pitch = "multiply the thickness of the tooth by 2.1".
  "Wooden teeth he recommends to be made of twice the thickness of cast-iron ones. But one-and-a-half times the
  thickness is a sufficient allowance." The book's worked figure for the 2627 lb wheel is 1.41 in (p. 45), against 1.32 in from the p. 43 formula
  (Inferred); the 150 hp / 31.4 ft/s inputs do not give 1.41 with H / v as printed, so the printed rule was not reproduced.
- The "Engineer and Machinists' Assistant" rule (pp. 44-45): t = c sqrt(W), c = 0.025 for cast iron (strength a = 8000 lb
  of a bar 1 in cube, safe load one tenth of breaking, breadth of tooth taken as twice its length), 0.035 brass,
  0.038 hard wood. Applied to the 2627 lb example: t = 1.28 in, pitch 2.75 in, tooth length 2.1 in, breadth "4.2 inches
  at the least". By Tredgold's last rule the same wheel is t = 1.41 in, pitch 3.0 in, breadth 6.5 in (p. 45).
  Inferred: 0.025 sqrt(W) is W = 1600 t^2; the p. 48 table below follows it (pitch 4 in, t 1.86 in, 1 ft/s: 10.06 hp
  = 5,533 lb = 1,600 x 1.86^2), not 1500 t^2.
- Rules in hp form (pp. 45-46): constants x = 0.587 cast iron, 0.821 brass, 0.891 wood for thickness from hp and
  velocity, and x1 = 0.344, 0.674, 0.795 for hp from thickness. The formulae themselves are garbled in the text
  layer and the pages were not opened as images, so the exact form is not confirmed; use the p. 48 table.
- Tables of load at pitch line against hp and speed, pp. 47-48 (below, Q2).

## 2. Table of wheel proportions against horse-power and speed

p. 48, "Table showing the Pitch and Thickness of Teeth to transmit a given number of Horses' Power at different
Velocities" (velocity at pitch line, ft/s). Basis (p. 46): proportions of the p. 34 table, 400 lb per inch of
breadth the greatest working stress. Columns: pitch in, thickness in, then hp at 1, 3, 5, 7, 9, 11, 13, 15, 20, 25,
30, 40, 50 ft/s. The rows and columns that cover 10-60 hp at 1-6 ft/s (columns 1, 3, 5 and, for reference, 7):

| Pitch in | Thickness in | hp at 1 ft/s | hp at 3 ft/s | hp at 5 ft/s | hp at 7 ft/s |
|---|---|---|---|---|---|
| 2 | 0.92 | 2.46 | 7.38 | 12.31 | 17.23 |
| 2.5 | 1.15 | 3.85 | 11.54 | 19.23 | 26.92 |
| 3 | 1.39 | 5.62 | 16.84 | 28.08 | 39.31 |
| 3.5 | 1.62 | 7.63 | 22.89 | 38.15 | 53.40 |
| 4 | 1.86 | 10.06 | 30.17 | 50.29 | 70.40 |
| 4.5 | 2.09 | 12.70 | 38.09 | 63.49 | 88.89 |
| 5 | 2.33 | 15.78 | 47.35 | 78.91 | 110.47 |
| 5.5 | 2.56 | 19.05 | 57.15 | 95.26 | 133.36 |
| 6 | 2.80 | 22.79 | 68.37 | 113.96 | 159.54 |

The whole table is on the saved image fairbairn-millwork-ii-p048.png (rotated a quarter turn). It runs from pitch
0.5 in (t 0.22 in) to 6 in. Its heaviest row, 6 in pitch, is 22.79 hp at 1 ft/s.

p. 47 gives the same load as pounds at the pitch line: 1 hp at 1 ft/s is 550 lb; 10 hp at 3 ft/s 1,833 lb, at 5 ft/s
1,100 lb; 50 hp at 3 ft/s 9,167 lb (read from the image; it is 550 H / V).

Fly-wheel table 9, p. 101 ("Spur Fly-wheels of the New Construction"; pitch-line speed 1,250-1,650 ft/min, 21-27.5
ft/s, so not a slow table): nominal power, diameter, pitch, breadth of cog in inches. Single 12 hp: 10 ft, 2 in, 5 in;
single 15: 10 ft, 2.5 in, 7; single 25: 15 ft 4.5 in, 2.5 in, 7; single 50: 18 ft 2.5 in, 3.25 in, 12; single 60: 19 ft,
3.5 in, 12; two 50 = 100: 21 ft, 3.25 in, 12; two 100 = 200: 24 ft 5 in, 4 in, 14; two 150 = 300: 30 ft 1.5 in, 4.375
in, 16. Breadth runs 2.5 to 4 pitches (Inferred).

## 3. Proportions from the pitch

- Pitch (p. 12): arc of the pitch circle from one tooth face to the next, tooth and space. Millwrights measure it as
  the chord "and, except in pinions with very few teeth, the two measurements sensibly coincide" (p. 13). p = 3.1416
  D / N, so D = N p / 3.1416; the wheel must have a whole number of teeth (pp. 13-14).
- Pitch series in his practice (p. 14): spur fly-wheels 5, 4.5, 4, 3.5, 3, 2.5, 2, 1.5 in; "spur and bevel wheels"
  5 in down to 0.5 in in about sixteen steps. 5 in is the largest.
- Tooth proportions, average practice (p. 34; the fig. 5 wheel p. 33 is 2.5 in pitch, 13 ft). Per 1.00 pitch the
  figures are 0.35 beyond the pitch line, 0.40 within it, 0.75 whole depth, 0.70 working depth, 0.05 clearance, 0.45
  thickness and 0.55 space for the 2.5 in wheel; the p. 34 table gives them by pitch, for pitch 3 / 4 / 5 / 6 in:
  clearance 0.22 / 0.28 / 0.34 / 0.40; depth beyond pitch line 1.04 / 1.39 / 1.745 / 2.10; depth within 1.26 / 1.67 /
  2.085 / 2.50; working depth 2.08 / 2.78 / 3.49 / 4.20; whole depth 2.30 / 3.06 / 3.83 / 4.60; thickness 1.39 /
  1.86 / 2.33 / 2.80; width of space 1.61 / 2.14 / 2.67 / 3.20. Thickness is 0.466 of pitch, space 0.534 (inferred from
  the table). Clearance is cut in proportion: carefully cut wood-and-iron gear needs "very little if any", wheels
  "direct from the foundry" need it (pp. 34-35).
- Breadth of face: not stated as a multiple of pitch. By the 400 lb rule breadth = load / 400 (p. 43). The table of
  p. 101 shows 2.5 to 4 pitches for fly-wheels. Pitch is 2.1 x thickness (p. 44).
- Wooden cogs: 1.5 to 2 times the cast-iron thickness (p. 44).
- Bevel wheels, p. 36 onward: frustra of two cones in rolling contact; "the axes of bevel wheels are in practice, in the
  great generality of cases, at right angles" (p. 39). The teeth are those of a sphere of radius equal to the cone
  length, "but in practice, in bevel wheels, a small ..." (p. 37; the sentence is cut by the text layer, read it from
  the image before citing). Skew bevels p. 39-40. A mitre wheel is not defined in Part II (Rankine's manual, p. 31:
  bevel wheels of equal shafts). Nothing was found on rim, arms (the fig. 181 wheel has eight arms cast on, p. 7),
  eye or boss proportions, on face width against cone length, or on mortise bevels beyond the corn-mill mentions
  (pp. 127-128, 150). Part I p. 46 (index entry "Bevel wheels and bevel gear, i. 46") has the cone geometry and was
  not read. Nothing says how pitch is measured on a bevel (large end, mean, or pitch-circle chord); only the general
  chord rule of p. 13.
- Bevel wheels date from Camus, 1752; Rennie's Soho rolling-mill bevel wheel, 1785, is fig. 184 (pp. 7-8).

## 4. Bevel and mitre pairs with dimensions

| Pair | Dimensions and speed, as printed | Carried by | Page, figure |
|---|---|---|---|
| Saltaire, upright off the horizontal first-motion shaft | vertical shaft 10 in through two rooms, 8.5 in third room, 6.5 in to the top, 94 rpm; "nearly 300 horses' power" through the upright alone, rest to the loom shed by a second wheel on a horizontal shaft; wheel diameters, pitch and breadth not given in the text | cast-iron frames and boxes forming a recess for the bevel wheels, in the wall between engine house and mill; wall "strong and thick"; foundation and fixings must be "perfectly rigid when the whole force of the engines is applied" | pp. 102-105, figs. 242-243 (drawings not read) |
| Fig. 244 first motion and vertical shaft | no dimensions in the text; s s first-motion shaft, bevel wheel a a on it, b b on the vertical shaft | plummer block c on the first-motion shaft; footstep box d d on a large base plate bolted to foundation stones and the engine-house wall; brass footstep cut away on the side opposite the bevel thrust and kept full of oil | pp. 105-107, fig. 244 |
| Hanger for mitre wheels | no dimensions | cast-iron beam by hooked bolts (so as not to bore the beam flange); double brass steps for the main line and for two smaller ranges at right angles, "which revolve in opposite directions" | p. 97-98, figs. 238-239 |
| Wall box | no dimensions | cast-iron frame built into a room corner, bolted to wall and beam, two plummer blocks on a plate on brackets | p. 98, figs. 240-241 |
| Hanger fig. 233-234 | no dimensions; two brass steps for the principal shaft because the bevel thrust "is no longer simply vertical", with a bolt as well as the cotter | wooden beam; small plummer block in a recess for the cross line | pp. 94-95 |
| Taganrog corn mill, 200 hp | two 100 hp engines in a 24 ft 5 in spur fly-wheel, 230 teeth, 4 in pitch, 14 in on the tooth, 24.7 rpm; pinion shaft 87.7 rpm; main shafts 8.5 in for 14 ft each side, 7.5 in, then taper to 6.5 and 6 in; bevel mortise wheels on the main 3 ft 4.75 in diameter, millstone-spindle wheels 2 ft 1.5 in, 140 rpm; stones 5 ft 6 in apart | main shaft bearing on the engine-house wall and standards; pitch and breadth of the bevel wheels not given | pp. 127-128 |
| 12 hp corn mill | crank shaft 40 rpm; spur fly-wheel 9 ft 3.75 in on a pinion 4 ft 10.75 in; main horizontal shaft 76 rpm; bevel pairs N: 3 ft 6 in at 76 rpm drives 1 ft 10 in at 140 rpm; bevel pair a 3 ft 6 in drives 1 ft 10 in on the upright (140 rpm); pair b 3 ft drives 1 ft 9 in on the transverse shaft (242 rpm); pair c, c: 1 ft 1.5 in at 242 rpm drives 1 ft 11.5 in, 140 rpm on the longitudinal shafts | main shaft bearing on the wall E close behind the pinion; upright in an arched standard below, a plummer block on a double bracket in the wall above | pp. 122-126, list p. 125 |
| Izmet woollen mill | water wheel's internal segment 28 ft 2.5 in, 324 cogs, 3.25 in pitch, 14 in on the cog, drives a 5 ft pinion, then a cross shaft and bevel wheel c to the vertical shaft 11, 10, 8 in | not described | pp. 184-186, fig. 302 |
| Narva flax mill | internal segment 20 ft 4 in, 192 cogs, 4 in pitch, 14 in wide; pinion 4 ft 6.25 in, 43 cogs; a 12 ft 1 in wheel on its shaft drives a second pinion 4 ft 6.75 in on the shaft that drives the upright "at an accelerated speed", where bevel wheel A is keyed; upright 8.5 in tapering to 6.5 in; main horizontal shafts 3.5 in; the p. 204 list gives bevel and mitre diameters but its rotated scan was not transcribed | | pp. 192-196, list p. 204 |
| Paper mill | line of cast-iron shafts 10 to 8 in a little above the ground floor, a bevel wheel next to the wall driving a 5 in upright | | p. 238 |

Inferred from p. 128: 140/87.7 = 1.6 matches the diameter ratio 40.75/25.5; the wheels' pitch is nowhere printed. The
Taganrog 200 hp load on the fly-wheel teeth is 550 x 200 / 31.2 ft/s = 3,520 lb, 250 lb per inch of its 14 in
breadth.

## 5. How a mill turned its drive through a right angle near the engine

What the pages say (pp. 100-108, 122-128): since about twenty years before 1863 the fly-wheel is cast with teeth and
is the first motion; the pinion that takes the power from its rim is "at the level most convenient" and the
"requisite velocity" is already in the fly-wheel (p. 100). The speed is raised before the first bevel in every
example with numbers: Taganrog 24.7 rpm fly-wheel, pinion and main 87.7 rpm (about 3.55 to 1), then bevel mortise
wheels at 40.75 in on the slowest-turning, widest part of the main (8.5 in shaft); the 12 hp mill 40 rpm to 76 rpm
(1.9 to 1, 9 ft 3.75 in over 4 ft 10.75 in); Saltaire, from the fly-wheel by a horizontal shaft to the upright, 94
rpm (the engine's own rate is not given at Saltaire, but a Bolton and Watt 7 ft stroke engine ran 17.5 strokes a
minute, p. 101). The bevel pair on the upright takes the full room load there: nearly 300 hp (p. 102). Taganrog
splits the power left and right of the pinion, so each main carries about half (p. 127, "given off at both sides").
There is no example in these pages of a bevel pair on a shaft at the fly-wheel's own 17 to 40 rpm; the slowest bevel
shaft printed is the Narva upright's, driven from a water wheel by gearing up, and the 12 hp mill's 76 rpm main.
Fairbairn prefers bevel wheels to the universal joint at any angle (p. 108).

## 6. Overload, wear and thrust

- Overload: no passage describes a tooth stripping or breaking under overload. What is said: impact allowance varies
  "exceedingly" and is "great in the gearing of rolling mills" (p. 42); wear of brasses and teeth means the load may
  not bear on the whole breadth, and an obstruction between teeth can throw it "entirely upon one corner of the
  tooth", the worst case that Tredgold's formula takes (pp. 42-43); Tredgold adds a third to thickness for wear
  (p. 43). Inaccurate teeth cause "great and destructive wear in the teeth and journals" and loss of power (p. 8).
  Re-engaging a clutch at full speed caused breakages; the main lines were therefore left permanently connected
  (p. 82). Powder mills use wooden teeth against iron because iron on iron is dangerous (p. 248, from the 09-24
  digest).
- Bearing thrust: the bevel thrust is "no longer simply vertical", so the hanger takes two brass steps for the
  principal shaft and a bolt as well as the cotter (pp. 94-95); the hanger for mitre wheels has double steps (p. 97);
  the footstep is cut away in the corner opposite the bevel thrust and kept full of oil (p. 107). The pressure on
  a plummer block of a first-motion shaft is not tabulated for the thrust. The vertical shaft's footstep "from its
  weight and the great pressure upon it has a tendency to heat" unless the bearing area is large (p. 105).

## What this gives a heavier main bevel (Inferred, arithmetic only)

- The existing mitre junction (flywheel-and-shafting.md): 24 teeth on a 0.88 m pitch circle is 34.65 in, so a pitch
  of 4.54 in by the p. 13 rule (chord and arc agree). Its breadth is 0.133 m, 5.24 in, so the 400 lb rule gives 2,096
  lb. The p. 43 tooth, 4.54/2.1 = 2.16 in thick, would stand 1500 x 2.16^2 = 7,000 lb. The page 4.1 kN*m is the
  breadth limit, not the tooth strength.
- To carry 17.0 kN*m at the same 0.441 m pitch radius the pitch-line load is 38.5 kN = 8,670 lb. By Tredgold p. 43:
  thickness sqrt(8670/1500) = 2.40 in, pitch 2.1 x 2.40 = 5.05 in, so the 5 in pitch (the largest of Fairbairn's
  series, p. 14) fits; breadth at 400 lb per inch is 21.7 in, 0.55 m. The p. 48 table agrees: 5 in pitch (t 2.33 in)
  at 3 ft/s is 47.35 hp = 8,680 lb, and the main at 19 rpm has a pitch-line speed of 2.88 ft/s. The face is 4.3
  pitches broad, wider than the 2.5 to 4 pitches of table 9 (p. 101). At 15.2 kN*m (horizontal engine) the load is
  7,750 lb, breadth 19.4 in. For the Watt's 6.55 kN*m: 3,340 lb, 8.4 in at 4.54 in pitch. Teeth on a 0.88 m circle
  at 5 in pitch would number 3.1416 x 34.65 / 5 = 21.8; 22 teeth.
- A wider pitch circle is the other lever: the torque for a given load grows with the radius, and the load with the
  inverse of it. At 1.0 m pitch diameter (39.4 in) the load for 17.0 kN*m is 34 kN = 7,650 lb, thickness 2.26 in,
  breadth 19.1 in, pitch 4.75 in, 26 teeth at 4.75 in.
- The faces of Fairbairn's own pairs on slow shafts are narrower than 21.7 in: his widest cog is 16 in (p. 101) and
  14 in on 200 hp (p. 127). The 400 lb rule is his own working limit and there is no page saying 21 in is too wide.

## Not found in the books read

- A rule or table of bevel face width against cone length, or against pitch.
- Rim, arm, eye and boss proportions of bevel wheels (none in Part II pp. 1-109).
- Any bevel pair carrying a stated horse-power besides Saltaire's "nearly 300" through the upright.
- A page on tooth stripping under overload.
- Bevel wheel diameters of Saltaire (figs. 242-243) and the Narva list (p. 204): drawings and a rotated table that
  were not read in full.
- Part I's section on bevel geometry (p. 46) and anything in the 1864 engine volume.

## Figures saved

Saved page images: fairbairn-millwork-ii-p097.png (figs. 238-239, mitre
hanger), fairbairn-millwork-ii-p106.png (fig. 244, first-motion shaft, bevel wheels and the footstep), fairbairn-
millwork-ii-p125.png (the 12 hp corn mill's wheel list with the bevel pairs), fairbairn-millwork-ii-p048.png (the pitch,
thickness and hp table, rotated).
