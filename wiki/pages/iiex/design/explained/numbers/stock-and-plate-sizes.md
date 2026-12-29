---
public: true
mods: [iiex]
stage: "Rolling and fasteners"
order: 380
covers: ["iiex:stock-*", "iiex:caststock-*", "iiex:heavyplate", "iiex:boilerplate", "iiex:headingrod", "iiex:nailplate", "iiex:storage-rack-*"]
---

# Stock and plate sizes

A rolling mill made a short list of forms: bars, flats, rods, plates. Their sizes were set by the rolls, and by what a
price list would sell without charging extra. The game takes most of its sizes from those lists and rounds them to
the voxel. How the forms are rolled is on [the rolling guide](/preview/iiex/mechanics/rolling/) and how the mill itself works
is on [the rolling mill page](../machines/rolling-mill.md). The pieces are in the catalogue under
[stock](/preview/iiex/items/stock/stock-rodpile/). This page is about where the numbers come from.

![Rolling puddled iron into muck bar at Youngstown, Ohio, in 1918. The bar comes out of the rolls glowing and is dragged clear across the plates. Wrought iron was still made this way into the twentieth century, and the bar on the floor is the first form every later size starts from.](images/explained-stock-and-plate-sizes-muckbar.jpg)

![Every section to one scale. Grey is what a Staffordshire list called the ordinary sizes (Percy p. 754), the bar Fairbairn describes coming from the puddling rolls (Fairbairn Mills II p. 257) and the width of bar made for plate (Percy p. 709). Orange is what the game plans, each section a round number of voxels at 2.46 in a voxel: the planned forms sit inside the period ranges, the merchant bar at 1.2 in thick lying between Staffordshire's 1 in and the 1 1/2 in of Truran's grooves (Truran p. 223). Blue is what the game rolls today, thick pieces drawn a whole voxel at a time.](images/explained-stock-and-plate-sizes-sections.png)

![The list Percy printed, prices of 1863 (Percy p. 754). "The ordinary sizes of bar iron are from 1/2 to 3 inches round and square, and from 1 to 6 inches wide by 1/4 to 1 inch thick." Everything outside those ordinary sizes carried an extra charge per ton, rising as the section got smaller or larger. There was no fixed set of sections: the extras are the size limits, and a mill would roll almost anything for a price.](images/explained-stock-and-plate-sizes-percy-bars.jpg)

## Why a bar has the section it has

A puddled ball of about 80 lb (Percy p. 656) was squeezed into a bloom about 5 in across and 18 in long (Truran p. 219), and the
bloom went straight to the rolls. Those finishing grooves were "turned with grooves to produce flat bars from 3 to 7 inches wide by
1/2 inch to 1 1/2 inches thick" (Truran p. 223). Fairbairn's bar is the middle of that: about 4 in wide and 3/4 to 1 in thick
(Fairbairn Mills II p. 257). A bar in this state was only the first form. Everything finer was made by cutting it
up, piling it and rolling it again.

![Sections of piles (Bauerman p. 314, Fig. 38). A is a rail pile: puddled bars packed in the middle, shaded No. 2 slabs top and bottom for a clean surface, because "butt joints do not weld properly unless they are covered". B and C are Belgian piles for T and girder iron, with the finished section shown inside them to the same scale. D is built up in segments for an axle. Bauerman asks for piles "as thick and square" as the grooves allow, so the iron is extended a long way in the rolling.](images/explained-stock-and-plate-sizes-bauerman.jpg)

The pile is the reason the sizes form a ladder. Puddled bars were cut to "generally from 3 to 4 feet" and laid together (Truran
p. 226), in a section from 3 to 10 in square according to the iron ordered (Truran p. 226). Bauerman gives one in full, from a
South Staffordshire forge in 1861: for bars of 1 in square, six bars 3/4 in thick and 4 in wide, 18 in long, 100 lb in all, passed
eleven times through the rolls (Bauerman p. 315). The rolled iron lost about 15% in the furnace, crop ends and waste (Bauerman
p. 315).

The game follows that ladder at the voxel. A puddled ball is 50 u, which is 38 kg of wrought iron, worked out, and the
ball of the books is 32 to 36 kg (Overman p. 268, Percy p. 656). One ball makes one bloom, 2 x 2 x 5 voxels, and the bloom rolls only into a merchant bar or a plate bar. Every other form comes
from a pile of sheared merchant bar, cut to 5, 10 or 20 voxels and stacked four high, 2 x 2 voxels in section (4.9 in square, inside
Truran's range). That is the rule in Truran and Bauerman, kept as a rule of the game: nothing fine is rolled from a bloom.

Square and flat stock has a size because the rolls cannot make everything. The small sizes come in bundles because the game counts
metal in whole units, and a single small square of 12.5 u cannot exist, so a small square or a strap is a bundle of four and a heading
rod a bundle of sixteen, each bundle 50 u. Percy's list has the same idea in reverse: the smallest sizes carry the greatest extras (Percy p. 754).

## Why a bar is the length it is

![How long the books say a bar was, against the game (Truran pp. 226 and 234, Fairbairn Mills II p. 257, Percy pp. 709 and 762). Rolled bars ran to 20 ft and 50 ft and were then cut, and the only lengths in the books short enough to carry as one piece in the game are the ones cut for piling. Percy charges extra for "unusual lengths" and names no standard one (Percy p. 760).](images/explained-stock-and-plate-sizes-lengths.png)

A mill rolled long and cut afterwards. Small merchant bar, "formerly" 20 ft, had come to run to 50 ft, cut into two or three
(Truran p. 234). The game cannot carry 15 m of bar across a world built in metres. A
bar in the game is 20 voxels, 1.25 m, about 4 ft, which is Truran's length for a piece cut for piling and not the length of bar a mill rolled. The longest piece that may exist is 48 voxels, 3 m, the longest a heating furnace at the game's scale could take, and the piles are the short end of the same scale: 5, 10 and 20 voxels, 1 to 4 ft.

## Why a plate is the size it is

![A Staffordshire list of plate extras above, and the Newcastle list below (Percy p. 755). Nothing limits a plate directly: the limits are weight and area, with an extra on each step past 4 cwt, past 24 square feet, past 15 ft long and past 4 ft wide. Newcastle goes to "special agreement" beyond 40 square feet at 1/4 in and thicker.](images/explained-stock-and-plate-sizes-percy-plates.jpg)

The rolls set the width. Boiler-plate rollers were "four and even five feet long" (Overman p. 366), and some for large plates were upwards of 6 ft (Fairbairn
Iron p. 125). The manufacturer's limit was what mattered to a boiler maker: "The greatest width, without extra charge, is usually about 4 feet, and the
length is arranged to keep the weight of the plate within 4 cwt." (Wilson p. 91).

![Plates in plan to one scale. The Staffordshire list allows 4 ft wide and 24 square feet before an extra is charged (Percy p. 755, Wilson p. 91); Courtney works his example on a plate of 6 by 3 ft and 3/8 in (Courtney p. 95). The game today makes a plate about 3 ft square and a whole voxel, 2.5 in, thick. The planned plate is 4.1 by 5.1 ft and 10 mm, 3/8 in being the mill boiler's plate (Fairbairn Useful p. 301), and at 152 kg it stays under the 4 cwt, 203 kg, that the list would charge past.](images/explained-stock-and-plate-sizes-plates.png)

Thickness is the part the game has most to fix. A plate one voxel thick is 62.5 mm, far beyond anything rolled for a boiler, and it exists today
because the wide rolls and the slab rolling were worked out a voxel at a time. The planned plate goes to its period thickness, 0.16 voxel or 10 mm, and is priced by the area it covers rather than its count. It is rolled, as Truran's boiler plate was, from layers laid crosswise (Truran p. 230), so that it is equally strong each way.

## How much a rack holds

![What a three-cell rack can hold, drawn to scale. A piece of stock is one stack and each stack lies along its own run of cells, so three short pieces, or a long one and a short one, or one slab that takes the whole rack. A finished product is one stack too, but it stacks to 16 in its run, which is why a rack of boiler plate holds far more iron than a rack of rods.](images/explained-stock-and-plate-sizes-rack.png)

A rack is three cells long, 48 voxels or 3 m. That is the longest piece that may legally exist, so no piece is ever without a place to lie. Capacity is length, not layers: nothing stacks upward on a rack. The [rack](/preview/iiex/blocks/storage/storagerack/) is the cheap block of the
line on purpose, and it stores iron without heating it, so a piece gone cold on a rack is no closer to the mill than one on the floor. The cell counts per item are a starting table, set by hand.

## Period basis, and what is the game's own

- Period: bars by section with extras past the ordinary sizes (Percy p. 754), and the rolled bar's section from its grooves (Truran p. 223). The game's forms are sections of the same kind, in voxels.
- Period: finer forms rolled from cut and stacked bars, in piles square in section (Truran p. 226, Bauerman p. 314). The game keeps the same rule, and rolls every form except the two first bars from a pile.
- Period: plate limited by weight and width (Percy p. 755, Wilson p. 91), and cross-layered (Truran p. 230). The game's planned plate is under the same limits by size.
- The game's own: bars stop at 20 voxels because the game has no room for the lengths the books give, and the longest piece stops at 48 voxels, the longest a heating furnace at the game's scale could take. No such furnace is planned. See [scale and units](../../foundations/scale-and-units.md).
- The game's own: the bundles of 4 and 16, because the game's metal counts in whole units.
- The game's own: vanilla's rod, 2 x 2 x 10 voxels, and vanilla's plate, 9 x 1 x 9, stay in the game as they are. They are the early pieces, thicker than the ordinary sizes on the list. See [vanilla against reality](../../foundations/vanilla-against-reality.md).
- The game's own: the rack. The books read for this page do not describe how merchant bar was stored.

## The numbers

Sizes are drawn at the game's 2.46 in a voxel ([scale and units](../../foundations/scale-and-units.md)); masses of wrought iron at 7.8 g/cm^3 are worked out. "Planned" is the size in design; values without that word are what the game has now. How period figures are carried over is on [how we scale](../../foundations/how-we-scale.md).

| In the game | Period figure | How it was scaled | Game value |
|---|---|---|---|
| Puddled ball | 70 to 80 lb (Overman p. 268); about 80 lb (Percy p. 656) | The game's unit, near the period mass | 50 u, 38 kg |
| Bloom | 5 in diameter x 18 in (Truran p. 219) | Whole voxels, length shortened | 2 x 2 x 5 voxels, 4.9 x 4.9 x 12.3 in |
| Bar from the rolls | 3 to 7 in x 1/2 to 1 1/2 in (Truran p. 223); 4 in x 3/4 to 1 in x 10 to 12 ft (Fairbairn Mills II p. 257) | Whole voxels, length to the pile piece | Merchant bar 2 x 0.5 x 20 voxels, 4.9 x 1.2 in x 4.1 ft |
| Bar for plate | 6 to 15 in wide (Percy p. 709) | A quarter voxel thick, width in whole voxels | Plate bar 4 x 0.25 x 20 voxels, 9.8 x 0.6 in x 4.1 ft |
| Square bar | 1/2 to 3 in (Percy p. 754) | A whole voxel | 1 x 1 x 20 voxels, 2.46 in square |
| Small square | 1/2 to 3 in (Percy p. 754) | Half a voxel | Planned 0.5 x 0.5 x 20 voxels, 1.23 in, in a bundle of 4 |
| Strap | 1 to 6 in x 1/4 to 1 in (Percy p. 754) | Whole units in the bundle | Planned 1 x 0.25 x 20 voxels, 2.46 x 0.6 in, in a bundle of 4 |
| Rivet stock | 3/16 to 9/16 in (Percy p. 757) | Just above the list, a quarter voxel | Heading rod 0.25 x 0.25 x 20 voxels, 0.62 in, 16 to a stack |
| Pile | 3 to 10 in square (Truran p. 226); 18 in, 100 lb for 1 in bars (Bauerman p. 315) | Four bars high, cut to whole lengths | 2 x 2 x 5, 10 or 20 voxels, 50, 100 or 200 u |
| Widest rolls | 4 to 5 ft (Overman p. 366), upwards of 6 ft (Fairbairn Iron p. 125) | Barrel at true size | 24 voxels, 1.5 m, 4.9 ft |
| Boiler plate, width | About 4 ft without extra (Wilson p. 91) | Round voxels | 15 voxels, 3.1 ft today; planned 20 voxels, 4.1 ft |
| Boiler plate, length | Length to keep within 4 cwt (Wilson p. 91), 24 sq ft (Percy p. 755) | Round voxels | 3.3 ft, 16 voxels today; planned 25 voxels, 5.1 ft, 21 sq ft |
| Boiler plate, thickness | 3/8 in (Fairbairn Useful p. 301) | At true thickness | 1 voxel, 2.46 in today; planned 10 mm |
| Boiler plate, mass | Under 4 cwt, 203 kg (Wilson p. 91, Percy p. 755) | From the drawn size | Planned 200 u, 152 kg, worked out |
| Weight by size | 5 lb a sq ft per 1/8 in of plate; 3.33 lb a foot per sq in of flat; 2.64 lb a foot per sq in of round (Courtney p. 95) | The density of the game's iron | Used as a check of the sizes above |
| Bar and rack length | 20 to 50 ft rolled, 3 to 4 ft for the pile (Truran pp. 226, 234) | Length to a heating furnace at the game's scale | Longest piece 48 voxels, 3 m; rack 3 cells, 48 voxels |
| Rack contents | Not found in the books read | The game's own | One stack a cell run: 3 cells, stock one piece a run, products 16 to a stack |

## Open, and what you can tell us

The books at hand name no standard length for merchant bar or flats; Percy only says that iron of unusual lengths costs more (Percy p. 760). Percy's own
figures for the thickness of puddled bar for merchant and rail work are unreadable in the scan (Percy p. 709). And Truran's large pile, 3 ft 6 in by 7 in by 8 in, is 663 lb if solid but "about 4 cwts." in his words, 448 lb (Truran pp. 226-227), so either the pile was far from solid or the weight is for a lighter mix. None of the books read for this page describes how bar was stored at a mill or a merchant's yard. If you know a source for a stock length, a surviving merchant's list with thicknesses, or how racks of bar were kept, we would like to read it.

## Picture credits

- [Rolling puddled iron into muck bar, Youngstown Sheet and Tube Company, 1918](https://commons.wikimedia.org/wiki/File:Industries_of_War_-_Metals_-_Iron_-_Manufacturing_wrought_iron_at_the_Youngstown_Sheet_and_Tube_Company,_Youngstown,_Ohio._Rolling_puddled_iron_into_muck_bar_-_NARA_-_45487095.jpg): unknown author, U.S. National Archives, public domain, cropped.
- Fig. 38, sections of piles: Bauerman, Treatise on the Metallurgy of Iron, p. 314, [Library page](/library/treatiseonmetall00bauerich/).
- Lists of extras, bars and plates: Percy, Metallurgy: Iron and Steel, pp. 754 and 755, [Library page](/library/metallurgyartex02percgoog/). The plate figure joins the upper and lower parts of p. 755.
- Sections, lengths, plates in plan and the rack: drawn for this page from the sources in their captions and from the game's sizes.
