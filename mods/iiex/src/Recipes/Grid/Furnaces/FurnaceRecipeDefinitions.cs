using System;
using System.Collections.Generic;
using ExpandedLib.Definitions;
using IronIndustryExpanded.Items.Fasteners;
using IronIndustryExpanded.Structures.Furnaces;
using IronIndustryExpanded.Structures.Furnaces.BlastFurnace;
using IronIndustryExpanded.Structures.Furnaces.Cupola;
using IronIndustryExpanded.Structures.Furnaces.HollowFire;
using Newtonsoft.Json.Linq;
using static ExpandedLib.Definitions.ExIngredients;
using static IronIndustryExpanded.Recipes.RecipeIngredients;

namespace IronIndustryExpanded.Recipes.Grid.Furnaces;

/// <summary>Code-first grid recipes for the iron tier's furnaces and their fittings.</summary>
public class FurnaceRecipeDefinitions : IExRecipeDefProvider {
  public static IEnumerable<ExRecipeDef> Definitions(string domain) =>
    [
      BlastFurnace(domain),
      ColdBlastHearth(domain),
      CupolaHearth(domain),
      CupolaTop(domain),
      ColdBlastTop(domain),
      RivetedTuyere(domain),
      PuddlingFirebox(Reverberatory(domain)),
      CokeOven(domain),
      Crucible(domain),
      Kiln(domain),
    ];

  private static ExRecipeDef BlastFurnace(string domain) =>
    ExRecipeDef
      .Create(domain, "grid", "blastfurnace")
      // The top hopper: masonry dressed round an iron funnel, in the brick of the furnace it crowns.
      .Grid(r =>
        TopHopper(r.Name("Top Hopper (Colored Brick)"))
          .Ingredient("B", RunningBrick)
          .OutputBlock("iiex:hopper-top-{brick}")
      )
      .Grid(r =>
        TopHopper(r.Name("Top Hopper (Fire Brick)"))
          .Ingredient("B", FireBrick(1))
          .OutputBlock("iiex:hopper-top-fire")
      )
      .Grid(r =>
        TopHopper(r.Name("Top Hopper (Refractory Brick)"))
          .Ingredient("B", RefractoryBrickItems(1))
          .OutputBlock("iiex:hopper-top-fire")
      )
      // The twin-tub frame, cut from its diagram; the stages after it are built on site.
      .Grid(r =>
        r.Name("Twin Tub Blower Frame")
          .Pattern("PN")
          .Size(2, 1)
          .Diagram("iiex:diagram-furnace-twintubblower")
          .Ingredient("P", i => i.Item("game:plank-*").Quantity(3))
          .Ingredient("N", IronNails(1))
          .OutputBlock("iiex:furnace-twintubblower-n")
      );

  // The bricks and mortar place the hearth with its bottom stone laid under its diagram, one recipe per common
  // brick colour, the colour carried on the stack; the walls, tuyeres and taps are paid in its stages.
  private static ExRecipeDef ColdBlastHearth(string domain) {
    ExRecipeDef def = ExRecipeDef.Create(domain, "grid", "coldblasthearth");
    (int common, int mortar) = ColdBlastHearthLayout.PlacedCourse;
    foreach (string colour in Bricks)
      def.Grid(r =>
        r.Name("Blast Furnace Hearth")
          .Pattern("CM")
          .Size(2, 1)
          .Diagram("iiex:diagram-furnace-blast")
          .Ingredient(
            "C",
            i => i.Item($"game:burnedbrick-{colour}").Quantity(common)
          )
          .Ingredient("M", Mortar(mortar))
          .Raw(
            "output",
            new JObject {
              ["type"] = "block",
              ["code"] = "iiex:furnace-coldblasthearth-n",
              ["attributes"] = new JObject {
                [BlockColdBlastHearth.BrickKey] = colour,
              },
            }
          )
      );
    return def;
  }

  // The plates place the hearth, set with the held hammer, at its first stage under its diagram; the masonry and tap plate are paid in its stages.
  private static ExRecipeDef CupolaHearth(string domain) =>
    ExRecipeDef
      .Create(domain, "grid", "cupolahearth")
      .GridObject(r =>
        r.Name("Cupola Hearth")
          .Pattern("S")
          .Size(1, 1)
          .Diagram("iiex:diagram-furnace-cupola")
          .Ingredient("S", IronPlate(2))
          .OutputBlock("iiex:furnace-cupolahearth-n")
      );

  // The plate and bolts place the top, set with the held hammer, at its first stage under its diagram; the brick, hat and hoops are paid in its stages.
  private static ExRecipeDef CupolaTop(string domain) =>
    ExRecipeDef
      .Create(domain, "grid", "cupolatop")
      .GridObject(r =>
        r.Name("Cupola Top")
          .Pattern("PB")
          .Size(2, 1)
          .Diagram("iiex:diagram-furnace-cupola")
          .Ingredient("P", IronPlate(1))
          .Ingredient(
            "B",
            i =>
              i.Item($"{domain}:{FastenerItemDefinitions.BoltCode}")
                .Quantity(BoltBundles.Of(CupolaTopLayout.FrameBolts))
          )
          .OutputBlock("iiex:furnace-cupolatop-n")
      );

  // The plates, pull hook and nails place the top, set with the held hammer, at its first stage under the furnace's diagram; the masonry, bands and chain are paid in its stages.
  private static ExRecipeDef ColdBlastTop(string domain) =>
    ExRecipeDef
      .Create(domain, "grid", "coldblasttop")
      .GridObject(r =>
        r.Name("Blast Furnace Top")
          .Pattern("PR,N_")
          .Size(2, 2)
          .Diagram("iiex:diagram-furnace-blast")
          .Ingredient("P", IronPlate(3))
          .Ingredient("R", i => i.Item("iiex:pullhook"))
          .Ingredient("N", IronNails(8))
          .OutputBlock("iiex:furnace-coldblasttop-n")
      );

  // Three plates in a column with a rivet pair either side of each, laid under either furnace's diagram; the
  // diagram's cell takes the middle plate.
  private static ExRecipeDef RivetedTuyere(string domain) {
    ExRecipeDef def = ExRecipeDef.Create(domain, "grid", "rivetedtuyere");
    foreach (string diagram in new[] { "furnace-blast", "furnace-cupola" })
      def = def.Grid(r =>
        r.Name($"Riveted Tuyere (from {diagram})")
          .Pattern(Laid("NPN,NDN,NPN", 'P'))
          .Size(3, 3)
          .Diagram($"iiex:diagram-{diagram}")
          .Ingredient("P", IronPlate(1))
          .Ingredient("N", Rivets(domain, 2))
          .OutputItem($"{domain}:riveted-tuyere", 1)
      );
    return def;
  }

  /// <summary>The whole reverberatory chassis: the reheat core, both hearths, both doors and the shared firebox.</summary>
  private static ExRecipeDef Reverberatory(string domain) =>
    ExRecipeDef
      .Create(domain, "grid", "reverberatory")
      // The reheat furnace's core: the same chassis, plate course over the fire.
      .Grid(r =>
        r.Name("Reheat Furnace Core")
          .Pattern("BPB,RCR,BBB")
          .Size(3, 3)
          .Ingredient("B", RefractoryTiered(4))
          .Ingredient("R", IronRod(2))
          .Ingredient("C", FireClay(8))
          .Ingredient("P", IronPlate(1))
          .OutputBlock("iiex:furnace-heatingcore-{tier}-n")
      )
      // The sides kit places the hearth, set with the held hammer, at its first stage under its diagram; the plates, masonry and casing are paid in its stages.
      .Grid(r =>
        r.Name("Puddling Hearth")
          .Pattern("S")
          .Size(1, 1)
          .Diagram("iiex:diagram-furnace-puddlinghearth")
          .Ingredient("S", i => i.Item("iiex:cast-puddlinghearth-sides"))
          .OutputBlock("iiex:furnace-puddlinghearth-n")
      )
      // Three planks set the roof's centring under the furnace's diagram; the brick arch is paid in its stages.
      .Grid(r =>
        r.Name("Puddling Roof")
          .Pattern("P")
          .Size(1, 1)
          .Diagram("iiex:diagram-furnace-puddlinghearth")
          .Ingredient("P", i => i.Item("game:plank-*").Quantity(3))
          .OutputBlock("iiex:furnace-puddlingroof-n")
      )
      // The top plates' casting under the furnace's diagram places the chimney top.
      .Grid(r =>
        r.Name("Puddling Chimney Top")
          .Pattern("C")
          .Size(1, 1)
          .Diagram("iiex:diagram-furnace-puddlinghearth")
          .Ingredient("C", i => i.Item("iiex:cast-puddlingchimneytop"))
          .OutputBlock("iiex:furnace-puddlingtop-n")
      )
      // Two casing plates, one to a cell, place the damper's pull under the furnace's diagram.
      .Grid(r =>
        r.Name("Puddling Damper Pull")
          .Pattern("CC")
          .Size(2, 1)
          .Diagram("iiex:diagram-furnace-puddlinghearth")
          .Ingredient("C", CasingPlate(1))
          .OutputBlock("iiex:furnace-puddlingpull-n")
      )
      // The diagram, brick for the plinth and platform place the fire at its first stage; the castings, brick and iron are paid in its stages.
      .Grid(r =>
        r.Name("Hollow Fire")
          .Pattern("BM")
          .Size(2, 1)
          .Diagram("iiex:diagram-furnace-hollowfire")
          .Ingredient(
            "B",
            i =>
              i.Item("game:refractorybrick-fired-*")
                .Named("tier", "tier1", "tier2", "tier3")
                .Quantity(HollowFireBuild.PlatformBricks)
          )
          .Ingredient("M", Mortar(2))
          .OutputBlock("iiex:furnace-hollowfire-n")
      )
      // The reheat hearth: the same bed two cells deep.
      .Grid(r =>
        r.Name("Reheat Hearth")
          .Pattern("_H_,VVV,VVV")
          .Size(3, 3)
          .Ingredient("V", CasingPlate(1))
          .Ingredient("H", Hammer)
          .OutputBlock("iiex:furnace-heatinghearth-n")
      )
      // The coke oven's drawing door: a leaf in an iron frame with its lever post beside it, hung on two chains.
      .Grid(r =>
        r.Name("Coke Oven Door")
          .Pattern("PRC,BSB,_M_")
          .Size(3, 3)
          .Ingredient("B", Refractory(2))
          .Ingredient("M", Mortar(1))
          .Ingredient("P", IronPlate(3))
          .Ingredient("R", IronRod(2))
          .Ingredient("S", IronNails(8))
          .Ingredient("C", i => i.Item("iiex:chain-iron").Quantity(2))
          .OutputBlock("iiex:furnace-cokechargedoor-n")
      )
      // The plain door: one leaf, no working hatch. Shared by the reheat furnace.
      .Grid(r =>
        r.Name("Heating Furnace Door")
          .Pattern("MH_,PSP,BBB")
          .Size(3, 3)
          .Ingredient("B", Refractory(2))
          .Ingredient("M", Mortar(1))
          .Ingredient("P", IronPlate(1))
          .Ingredient("S", IronNails(2))
          .Ingredient("H", Hammer)
          .OutputBlock("iiex:furnace-chargedoor-n")
      )
      // The fuel bed both reverberatory furnaces stand on: firebars set in brick.
      .Grid(r =>
        r.Name("Firebox")
          .Pattern("BBB,MR_,BBB")
          .Size(3, 3)
          .Ingredient("B", RefractoryTiered(2))
          .Ingredient("M", Mortar(2))
          .Ingredient("R", i => i.Item("iiex:castgratebar").Quantity(3))
          .OutputBlock("iiex:furnace-firebox-{tier}-n")
      );

  // The brick and mortar of the fire's first stage under the furnace's diagram, one recipe per kind of brick, the
  // kind carried on the stack; the rods and casing plate are paid in its stages.
  private static ExRecipeDef PuddlingFirebox(ExRecipeDef def) {
    foreach (string code in PartBrick.Codes)
      def = def.Grid(r =>
        r.Name("Puddling Firebox")
          .Pattern("BM")
          .Size(2, 1)
          .Diagram("iiex:diagram-furnace-puddlinghearth")
          .Ingredient("B", i => i.Item(code).Quantity(6))
          .Ingredient("M", Mortar(1))
          .Raw(
            "output",
            new JObject {
              ["type"] = "block",
              ["code"] = "iiex:furnace-puddlingfirebox-n",
              ["attributes"] = new JObject { [PartBrick.Key] = code },
            }
          )
      );
    return def;
  }

  /// <summary>The coke oven's core, in fire brick, and the crown lid that seals its chambers.</summary>
  private static ExRecipeDef CokeOven(string domain) =>
    ExRecipeDef
      .Create(domain, "grid", "cokeoven")
      // A beehive of brick round a void.
      .Grid(r =>
        r.Name("Coke Oven Core")
          .Pattern("BHB,BMB")
          .Size(3, 2)
          .Ingredient("B", FireBrick(2))
          .Ingredient("M", Mortar(1))
          .Ingredient("H", Trowel)
          // `n`, the letter, is the creative default variant.
          .OutputBlock("iiex:furnace-cokeovencore-n")
      )
      .Grid(r =>
        r.Name("Coke Oven Core (Refractory Brick)")
          .Pattern("BHB,BMB")
          .Size(3, 2)
          .Ingredient("B", RefractoryBrickItems(2))
          .Ingredient("M", Mortar(1))
          .Ingredient("H", Trowel)
          .OutputBlock("iiex:furnace-cokeovencore-n")
      )
      // The crown lid: the charge door's chassis laid flat over a charging hole, in refractory.
      .Grid(r =>
        r.Name("Charge Lid")
          .Pattern("MP_,BSB,_H_")
          .Size(3, 3)
          .Ingredient("B", Refractory(2))
          .Ingredient("M", Mortar(1))
          .Ingredient("P", IronPlate(1))
          .Ingredient("S", IronNails(2))
          .Ingredient("H", Hammer)
          .OutputBlock("iiex:furnace-chargelid-n")
      );

  /// <summary>The crucible furnace: a deep refractory pot over an ash pit, and the hearth its pots stand on.</summary>
  private static ExRecipeDef Crucible(string domain) =>
    ExRecipeDef
      .Create(domain, "grid", "cruciblefurnace")
      // A fire-clay lining set in refractory on a rod-bound base.
      .Grid(r =>
        r.Name("Crucible Furnace Core")
          .Pattern("BBB,BCB,BRB")
          .Size(3, 3)
          .Ingredient("B", RefractoryTiered(4))
          .Ingredient("C", FireClay(8))
          .Ingredient("R", IronRod(2))
          .OutputBlock("iiex:furnace-cruciblecore-{tier}-n")
      )
      // The hearth: the firebox's own bars and brick, with a course of fire clay over them.
      .Grid(r =>
        r.Name("Crucible Hearth")
          .Pattern("CCC,RRR,BBB")
          .Size(3, 3)
          .Ingredient("C", FireClay(2))
          .Ingredient("R", IronRod(1))
          .Ingredient("B", RefractoryTiered(2))
          .OutputBlock("iiex:furnace-cruciblehearth-{tier}-n")
      );

  /// <summary>The calcining kiln's four parts: the core laid from its diagram, the draw eye, the cone on its floor plates and the head with its ring. Counts are read off the drawings.</summary>
  private static ExRecipeDef Kiln(string domain) =>
    ExRecipeDef
      .Create(domain, "grid", "calciningkiln")
      // Two bricks of one kind and the diagram, which the core keeps.
      .Grid(r =>
        KilnCore(r.Name("Calcining Kiln Core (Colored Brick)"))
          .Ingredient("B", BrickItems(2))
          .OutputBlock("iiex:furnace-kilncore-{brick}-n")
      )
      .Grid(r =>
        KilnCore(r.Name("Calcining Kiln Core (Fire Brick)"))
          .Ingredient("B", FireBrickItems(2))
          .OutputBlock("iiex:furnace-kilncore-fire-n")
      )
      .Grid(r =>
        KilnCore(r.Name("Calcining Kiln Core (Refractory Brick)"))
          .Ingredient("B", RefractoryBrickItems(2))
          .OutputBlock("iiex:furnace-kilncore-fire-n")
      )
      // The frame and door castings, the two pins and the handle and register pull in nails.
      .Grid(r =>
        r.Name("Calcining Kiln Draw Eye")
          .Pattern("FD,N_")
          .Size(2, 2)
          .Diagram("iiex:diagram-furnace-kiln")
          .Ingredient("F", i => i.Item("iiex:cast-kilneye-frame"))
          .Ingredient("D", i => i.Item("iiex:cast-kilneye-door"))
          .Ingredient("N", IronNails(3))
          .OutputBlock("iiex:furnace-kilneye-left-n")
      )
      // The cone and the eight plates of the floor it stands on.
      .Grid(r =>
        r.Name("Calcining Kiln Cone")
          .Pattern("CP")
          .Size(2, 1)
          .Ingredient("C", i => i.Item("iiex:cast-kiln-cone"))
          .Ingredient("P", i => i.Item("iiex:cast-kiln-floorplate").Quantity(8))
          .OutputBlock("iiex:furnace-kilncone")
      )
      // The head and the four kits of the ring, bolted in the sixteen bolts of its eight joints.
      .Grid(r =>
        r.Name("Calcining Kiln Head")
          .Pattern("HRB,T__")
          .Size(3, 2)
          .Ingredient("H", i => i.Item("iiex:cast-kiln-head"))
          .Ingredient(
            "R",
            i => i.Item("iiex:cast-kiln-ringsegment").Quantity(4)
          )
          .Ingredient("B", i => i.Item("iiex:bolt").Quantity(4))
          .Ingredient("T", Hammer)
          .OutputBlock("iiex:furnace-kilnhead")
      );

  /// <summary>The kiln core's layout without its brick: <c>B</c> the two bricks and the diagram, which is kept.</summary>
  private static GridRecipeBuilder KilnCore(GridRecipeBuilder r) =>
    r.Pattern("B").Size(1, 1).Diagram("iiex:diagram-furnace-kiln");

  // Vanilla's fired fire-brick, the item behind `claybricks-good-fire`.
  private static Func<IngredientBuilder, IngredientBuilder> FireBrick(
    int qty
  ) => i => i.Item("game:burnedbrick-fire").Quantity(qty);

  private static Func<IngredientBuilder, IngredientBuilder> CasingPlate(
    int qty
  ) => i => i.Item("iiex:castplate-casing").Quantity(qty);

  // iiex's tier-3 refractory brick, used by the fittings that take no lower grade.
  private static Func<IngredientBuilder, IngredientBuilder> Refractory(
    int qty
  ) => i => i.Item("game:refractorybrick-fired-tier3").Quantity(qty);

  // The furnace cores accept any refractory tier; {tier} is captured off the fired-brick wildcard.
  private static Func<IngredientBuilder, IngredientBuilder> RefractoryTiered(
    int qty
  ) =>
    i =>
      i.Item("game:refractorybrick-fired-*")
        .Named("tier", "tier1", "tier2", "tier3")
        .Quantity(qty);

  /// <summary>The top hopper's bench layout without its masonry: the brick, 2 plates and 2 nails round its diagram.</summary>
  private static GridRecipeBuilder TopHopper(GridRecipeBuilder r) =>
    r.Pattern("BPN")
      .Size(3, 1)
      .Diagram("iiex:diagram-hopper-top")
      .Ingredient("P", IronPlate(2))
      .Ingredient("N", IronNails(2));
}
