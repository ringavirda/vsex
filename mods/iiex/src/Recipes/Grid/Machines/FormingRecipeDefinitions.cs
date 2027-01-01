using System.Collections.Generic;
using ExpandedLib.Definitions;
using IronIndustryExpanded.Items.Fasteners;
using IronIndustryExpanded.Items.MachineParts;
using IronIndustryExpanded.Items.Stock;
using IronIndustryExpanded.Networks.Energy.Shafts.Takeoff;
using IronIndustryExpanded.Structures.Machines.DrillingPress;
using IronIndustryExpanded.Structures.Machines.FastenerBenches;
using IronIndustryExpanded.Structures.Machines.Lathe;
using IronIndustryExpanded.Structures.Machines.Shaper;
using static ExpandedLib.Definitions.ExIngredients;
using static IronIndustryExpanded.Recipes.RecipeIngredients;

namespace IronIndustryExpanded.Recipes.Grid.Machines;

/// <summary>Code-first grid recipes for the forming shop: the mill frame, the crop shear, the two fastener benches and their tooling.</summary>
public class FormingRecipeDefinitions : IExRecipeDefProvider {
  /// <summary>Durability points the screw plate loses threading one bolt by hand; the thread die loses one.</summary>
  public const int HandThreadingWear = 4;

  public static IEnumerable<ExRecipeDef> Definitions(string domain) =>
    [
      RollingMill(domain),
      Shear(domain),
      Lathe(domain),
      DrillingPress(domain),
      BellyHelve(domain),
      ShearBlades(domain),
      NailCutter(domain),
      BoltCutter(domain),
      Riveter(domain),
      Dies(domain),
      LatheSpindle(domain),
      DrillSpindle(domain),
      ShaperCrank(domain),
    ];

  /// <summary>The rolling mill's frame, laid from its kept diagram at the workbench: the cast bed and the bolts that
  /// hold it down; the ten stages above it are paid on the block.</summary>
  private static ExRecipeDef RollingMill(string domain) =>
    ExRecipeDef
      .Create(domain, "grid", "rollingmill")
      .Grid(r =>
        r.Name("Rolling Mill (from diagram)")
          .Pattern("BT_")
          .Size(3, 1)
          .Diagram($"{domain}:diagram-rollingmill")
          .Ingredient(
            "B",
            i => i.Item($"{domain}:cast-rollingmill-bed").Quantity(1)
          )
          .Ingredient(
            "T",
            i =>
              i.Item($"{domain}:{FastenerItemDefinitions.BoltCode}")
                .Quantity(RollingMillBolts)
          )
          // `we` is the authored (unrotated) orientation and the creative default.
          .OutputBlock($"{domain}:forming-rollingmill-n", 1)
      );

  /// <summary>Bolt bundles the rolling mill's frame takes: the four foundation bolts its bed stands on.</summary>
  public static readonly int RollingMillBolts = BoltBundles.Of(4);

  /// <summary>The crop shear's frame, laid from its kept diagram at the workbench: the castings of the bed,
  /// the standards and the side frames, their bolts, the fulcrum pin and the bar and arms of the rest; the stages above it
  /// are paid on the block.</summary>
  private static ExRecipeDef Shear(string domain) =>
    ExRecipeDef
      .Create(domain, "grid", "shear")
      .Grid(r =>
        r.Name("Crop Shear (from diagram)")
          .Pattern("WBF,TRP")
          .Size(3, 2)
          .Diagram($"{domain}:diagram-shear")
          .Ingredient(
            "W",
            i => i.Item($"{domain}:cast-shear-soleplates").Quantity(1)
          )
          .Ingredient(
            "B",
            i => i.Item($"{domain}:cast-shear-bladestandard").Quantity(1)
          )
          .Ingredient(
            "F",
            i => i.Item($"{domain}:cast-shear-sideframes").Quantity(1)
          )
          .Ingredient(
            "T",
            i =>
              i.Item($"{domain}:{FastenerItemDefinitions.BoltCode}")
                .Quantity(ShearBolts)
          )
          .Ingredient("R", IronRod(ShearRestRods))
          .Ingredient(
            "P",
            i =>
              i.Item($"{domain}:{MachinedRodItemDefinitions.TurnedRodCode}")
                .Quantity(ShearTurnedRods)
          )
          // `ns` is the authored (unrotated) orientation and the creative default.
          .OutputBlock($"{domain}:forming-shear-n", 1)
      );

  /// <summary>Bolt bundles the shear's frame takes: its drawing's <c>Base</c> carries 37 bolts (1 at the sole joint, 1 at the
  /// cross tie, 3 at the blade standard, 2 at the back standard's foot, 6 at the drive anchors, 4 at the front feet, 4 at the
  /// fulcrum caps, 8 at the frames' feet and 8 at the rest).</summary>
  public static readonly int ShearBolts = BoltBundles.Of(37);

  /// <summary>Turned rods the shear's frame takes: the fulcrum pin and the bar of the rest.</summary>
  public const int ShearTurnedRods = 2;

  /// <summary>Iron rods the shear's frame takes: the two arms of the rest.</summary>
  public const int ShearRestRods = 2;

  /// <summary>The lathe's frame, laid from its kept diagram at the workbench: the six half sole plates, the five planed
  /// bed sections, the worked headstock kit and the bolts that join them; the stages above it are paid on the block.</summary>
  private static ExRecipeDef Lathe(string domain) =>
    ExRecipeDef
      .Create(domain, "grid", "lathe")
      .Grid(r =>
        r.Name("Lathe (from diagram)")
          .Pattern("SBWT_")
          .Size(5, 1)
          .Diagram($"{domain}:diagram-lathe")
          .Ingredient(
            "S",
            i =>
              i.Item($"{domain}:{TakeoffItemDefinitions.SoleHalfCode}")
                .Quantity(LatheSoles)
          )
          .Ingredient(
            "B",
            i =>
              i.Item($"{domain}:{LatheBenchItemDefinitions.BedSectionCode}")
                .Quantity(LatheBedSections)
          )
          .Ingredient(
            "W",
            i =>
              i.Item($"{domain}:{LatheBenchItemDefinitions.HeadstockCode}")
                .Quantity(1)
          )
          .Ingredient(
            "T",
            i =>
              i.Item($"{domain}:{FastenerItemDefinitions.BoltCode}")
                .Quantity(LatheBolts)
          )
          // `n` is the authored (unrotated) orientation and the creative default.
          .OutputBlock($"{domain}:forming-lathe-n", 1)
      );

  /// <summary>Half sole plates the lathe's bed stands on, one under each joint and end of the five sections.</summary>
  public const int LatheSoles = 6;

  /// <summary>Planed bed sections the lathe's bed is joined of.</summary>
  public const int LatheBedSections = 5;

  /// <summary>Bolt bundles the lathe's frame takes: its drawing's <c>Base</c> carries 24 bolts (8 at the bed joints, 10
  /// holding the bed down, 4 at the head's feet and 2 at the drive bracket).</summary>
  public static readonly int LatheBolts = BoltBundles.Of(24);

  /// <summary>The drilling machine's frame, laid from its kept diagram at the workbench: the cast sole plate and the
  /// four bolts that hold it down; the stages above it are paid on the block.</summary>
  private static ExRecipeDef DrillingPress(string domain) =>
    ExRecipeDef
      .Create(domain, "grid", "drillingpress")
      .Grid(r =>
        r.Name("Drilling Machine (from diagram)")
          .Pattern("ST_")
          .Size(3, 1)
          .Diagram($"{domain}:diagram-drillingpress")
          .Ingredient(
            "S",
            i =>
              i.Item($"{domain}:{TakeoffItemDefinitions.SoleCode}").Quantity(1)
          )
          .Ingredient(
            "T",
            i =>
              i.Item($"{domain}:{FastenerItemDefinitions.BoltCode}")
                .Quantity(DrillingPressBolts)
          )
          // `n` is the authored (unrotated) orientation and the creative default.
          .OutputBlock($"{domain}:forming-drillingpress-n", 1)
      );

  /// <summary>Bolt bundles the drilling machine's frame takes: the four holding-down bolts its sole plate stands on.</summary>
  public static readonly int DrillingPressBolts = BoltBundles.Of(4);

  /// <summary>The belly helve's first stage, laid from its kept diagram: the anvil stock on its oak bed; the stages above
  /// it are paid on the block.</summary>
  private static ExRecipeDef BellyHelve(string domain) =>
    ExRecipeDef
      .Create(domain, "grid", "bellyhelve")
      .Grid(r =>
        r.Name("Belly Helve (from diagram)")
          .Pattern("SP")
          .Size(2, 1)
          .Diagram($"{domain}:diagram-bellyhelve")
          .Ingredient(
            "S",
            i => i.Item($"{domain}:cast-bellyhelve-stock").Quantity(1)
          )
          .Ingredient("P", i => i.Item("game:plank-oak").Quantity(3))
          .OutputBlock($"{domain}:forming-bellyhelve-n", 1)
      );

  /// <summary>The nail machine's frame, laid from its kept diagram at the workbench: the castings of its base and
  /// their bolts; the stages above it are paid on the block.</summary>
  private static ExRecipeDef NailCutter(string domain) =>
    ExRecipeDef
      .Create(domain, "grid", "nailcutter")
      .Grid(r =>
        r.Name("Nail Machine (from diagram)")
          .Pattern("WK_,T__")
          .Size(3, 2)
          .Diagram($"{domain}:diagram-nailcutter")
          .Ingredient(
            "W",
            i => i.Item($"{domain}:cast-nailmachine-basewalls").Quantity(1)
          )
          .Ingredient(
            "K",
            i => i.Item($"{domain}:cast-nailmachine-basedeck").Quantity(1)
          )
          .Ingredient(
            "T",
            i =>
              i.Item($"{domain}:{FastenerItemDefinitions.BoltCode}")
                .Quantity(NailMachineBolts)
          )
          // `ns` is the authored (unrotated) orientation and the creative default.
          .OutputBlock($"{domain}:forming-nailcutter-s", 1)
      );

  /// <summary>Bolt bundles the nail machine's frame takes: its drawing's <c>MachineCasing</c> carries 4 bolts.</summary>
  public static readonly int NailMachineBolts = BoltBundles.Of(4);

  /// <summary>The bolt cutter's frame, laid from its kept diagram at the workbench: the castings of its bed, head and legs and
  /// their bolts; the stages above it are paid on the block.</summary>
  private static ExRecipeDef BoltCutter(string domain) =>
    ExRecipeDef
      .Create(domain, "grid", "boltcutter")
      .Grid(r =>
        r.Name("Bolt Cutter (from diagram)")
          .Pattern("WHL,T__")
          .Size(3, 2)
          .Diagram($"{domain}:diagram-boltcutter")
          .Ingredient(
            "W",
            i => i.Item($"{domain}:cast-boltcutter-bed").Quantity(1)
          )
          .Ingredient(
            "H",
            i => i.Item($"{domain}:cast-boltcutter-head").Quantity(1)
          )
          .Ingredient(
            "L",
            i => i.Item($"{domain}:cast-boltcutter-legs").Quantity(1)
          )
          .Ingredient(
            "T",
            i =>
              i.Item($"{domain}:{FastenerItemDefinitions.BoltCode}")
                .Quantity(BoltCutterBolts)
          )
          .OutputBlock($"{domain}:forming-boltcutter-s", 1)
      );

  /// <summary>Bolt bundles the bolt cutter's frame takes: its drawing's cabinet, standard, bed and legs carry 12 bolts.</summary>
  public static readonly int BoltCutterBolts = BoltBundles.Of(12);

  /// <summary>The riveter's frame, laid from its kept diagram at the workbench: the castings of its bed and frames and
  /// their bolts; the stages above it are paid on the block.</summary>
  private static ExRecipeDef Riveter(string domain) =>
    ExRecipeDef
      .Create(domain, "grid", "riveter")
      .Grid(r =>
        r.Name("Riveter (from diagram)")
          .Pattern("BNS,X__")
          .Size(3, 2)
          .Diagram($"{domain}:diagram-riveter")
          .Ingredient(
            "B",
            i => i.Item($"{domain}:cast-rivetmachine-bed").Quantity(1)
          )
          .Ingredient(
            "N",
            i => i.Item($"{domain}:cast-rivetmachine-framen").Quantity(1)
          )
          .Ingredient(
            "S",
            i => i.Item($"{domain}:cast-rivetmachine-frames").Quantity(1)
          )
          .Ingredient(
            "X",
            i =>
              i.Item($"{domain}:{FastenerItemDefinitions.BoltCode}")
                .Quantity(RiveterBolts)
          )
          // `ns` is the authored (unrotated) orientation and the creative default.
          .OutputBlock($"{domain}:forming-riveter-w", 1)
      );

  /// <summary>Bolt bundles the riveter's frame takes: its drawing's <c>Base</c> carries 11 bolts.</summary>
  public static readonly int RiveterBolts = BoltBundles.Of(11);

  /// <summary>The nail cutters and the rivet and bolt dies, each forged from an iron and a steel plate on its own
  /// pattern, one recipe per steel source.</summary>
  private static ExRecipeDef Dies(string domain) {
    ExRecipeDef def = ExRecipeDef.Create(domain, "grid", "die");
    foreach ((string source, string plate) in SteelPlates(domain)) {
      Die(
        def,
        "Nail Cutters" + source,
        "PS,_H",
        plate,
        $"{domain}:{BenchDieItemDefinitions.NailCuttersCode}"
      );
      Die(def, "Rivet Die" + source, "P_,SH", plate, $"{domain}:die-rivet");
      Die(def, "Bolt Die" + source, "PH,S_", plate, $"{domain}:die-bolt");
    }
    return def;
  }

  private static void Die(
    ExRecipeDef def,
    string name,
    string pattern,
    string steelPlate,
    string output
  ) =>
    def.Grid(r =>
      r.Name(name)
        .Pattern(pattern)
        .Size(2, 2)
        .Ingredient("P", i => i.Item("game:metalplate-iron").Quantity(1))
        .Ingredient("S", i => i.Item(steelPlate).Quantity(1))
        .Ingredient("H", Hammer)
        .OutputItem(output, 1)
    );

  // The recipe name's suffix and the plate of each steel source.
  private static (string Source, string Plate)[] SteelPlates(string domain) =>
    [
      ("", "game:metalplate-steel"),
      (" (Crucible Steel)", $"{domain}:metalplate-cruciblesteel"),
    ];

  /// <summary>A blade set: the fixed and the moving blade cut from one steel plate; one recipe per steel source.</summary>
  private static ExRecipeDef ShearBlades(string domain) {
    ExRecipeDef def = ExRecipeDef.Create(domain, "grid", "shearblade");
    foreach ((string source, string plate) in SteelPlates(domain))
      def.Grid(r =>
        r.Name("Shear Blades" + source)
          .Pattern("SH")
          .Size(2, 1)
          .Ingredient("S", i => i.Item(plate).Quantity(1))
          .Ingredient("H", Hammer)
          .OutputItem($"{domain}:shearblade-steel", 1)
      );
    return def;
  }

  /// <summary>The lathe's spindle set, laid from its kept diagram at the workbench: the turned rod and its two brass
  /// bushes.</summary>
  private static ExRecipeDef LatheSpindle(string domain) =>
    ExRecipeDef
      .Create(domain, "grid", "lathespindle")
      .Grid(r =>
        r.Name("Lathe Spindle Set")
          .Pattern("RB")
          .Size(2, 1)
          .Diagram($"{domain}:diagram-lathe")
          .Ingredient(
            "R",
            i =>
              i.Item($"{domain}:{MachinedRodItemDefinitions.TurnedRodCode}")
                .Quantity(1)
          )
          .Ingredient(
            "B",
            i =>
              i.Item(
                  $"{domain}:{PlainBearingItemDefinitions.BushCode}-{PlainBearingItemDefinitions.Metal}"
                )
                .Quantity(2)
          )
          .OutputItem($"{domain}:{LatheSetItemDefinitions.SpindleSetCode}", 1)
      );

  /// <summary>The drilling machine's spindle set, laid from its kept diagram at the workbench: the turned rod and its
  /// two brass bushes.</summary>
  private static ExRecipeDef DrillSpindle(string domain) =>
    ExRecipeDef
      .Create(domain, "grid", "drillspindle")
      .Grid(r =>
        r.Name("Drilling Machine Spindle Set")
          .Pattern("RB")
          .Size(2, 1)
          .Diagram($"{domain}:diagram-drillingpress")
          .Ingredient(
            "R",
            i =>
              i.Item($"{domain}:{MachinedRodItemDefinitions.TurnedRodCode}")
                .Quantity(1)
          )
          .Ingredient(
            "B",
            i =>
              i.Item(
                  $"{domain}:{PlainBearingItemDefinitions.BushCode}-{PlainBearingItemDefinitions.Metal}"
                )
                .Quantity(2)
          )
          .OutputItem($"{domain}:{DrillSetItemDefinitions.SpindleSetCode}", 1)
      );

  /// <summary>The shaper's crank set, laid from its kept diagram at the workbench: the turned rod of the crank pin and its
  /// two brass bushes.</summary>
  private static ExRecipeDef ShaperCrank(string domain) =>
    ExRecipeDef
      .Create(domain, "grid", "shapercrank")
      .Grid(r =>
        r.Name("Shaper Crank Set")
          .Pattern("RB")
          .Size(2, 1)
          .Diagram($"{domain}:diagram-shaper")
          .Ingredient(
            "R",
            i =>
              i.Item($"{domain}:{MachinedRodItemDefinitions.TurnedRodCode}")
                .Quantity(1)
          )
          .Ingredient(
            "B",
            i =>
              i.Item(
                  $"{domain}:{PlainBearingItemDefinitions.BushCode}-{PlainBearingItemDefinitions.Metal}"
                )
                .Quantity(2)
          )
          .OutputItem($"{domain}:{ShaperCrankItemDefinitions.CrankSetCode}", 1)
      );
}
