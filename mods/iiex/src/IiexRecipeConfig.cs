using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Config;
using ExpandedLib.Registries;
using Vintagestory.API.Common;
using Vintagestory.API.Util;

namespace IronIndustryExpanded;

/// <summary>The iron-industry recipe cost catalogue, written to the <c>iiex</c> section of
/// <c>ModConfig/ex_recipes.json</c>. Each entry names a grid recipe (by output) or an RCC
/// construction (by block); active level chosen by <c>/exmod recipes iiex &lt;level&gt;</c>.</summary>
[ExConfigRegister("ex_recipes.json", "iiex", ResetUnrecorded = true)]
public class IiexRecipeConfig : IExVersionedConfig {
  public string? ConfigVersion { get; set; }

  private Dictionary<string, RecipeCostEntry>? _recipes;

  /// <summary>Never null: a missing or null <c>Recipes</c> in the file falls back to the code
  /// defaults.</summary>
  public Dictionary<string, RecipeCostEntry> Recipes {
    get => _recipes ??= Defaults();
    set => _recipes = value;
  }

  /// <summary>A fresh copy of the shipped catalogue defaults, used to repair the loaded file.</summary>
  public static Dictionary<string, RecipeCostEntry> DefaultCatalogue() =>
    Defaults();

  // Ingredient codes and stage requirement names a derived level scales: construction stock. Every other
  // ingredient is a drawn part, casting, machined part or assembly and keeps its count.
  private static readonly AssetLocation[] Stock =
  [
    .. new[]
    {
      "game:*",
      "iiex:bolt",
      "iiex:rivet",
      "iiex:slag",
      "iiex:slagbrick",
      "iiex:slag-bricks",
      "iiex:slag-brickstairs-*",
      "iiex:metalplate-*",
      "iiex:rcc-ingredient-brick",
      "iiex:rcc-ingredient-commonbrick",
      "iiex:rcc-ingredient-refractorybrick",
      "iiex:rcc-ingredient-mortar",
      "iiex:rcc-ingredient-fireclay",
      "iiex:rcc-ingredient-plank",
      "iiex:rcc-ingredient-metalplate",
      "iiex:rcc-ingredient-tapplate",
      "iiex:rcc-ingredient-rod",
      "iiex:rcc-ingredient-breastwheelsluiceshaft",
      "iiex:rcc-ingredient-bolt",
      "iiex:rcc-ingredient-rivet",
      "iiex:rcc-ingredient-sand",
      "iiex:rcc-ingredient-stone",
    }.Select(code => new AssetLocation(code)),
  ];

  /// <summary>Whether the cheap level scales an ingredient code or a stage requirement name: true for
  /// construction stock (plate, rod, nail, plank, brick, mortar, clay, sand, stone, bolt, rivet, slag),
  /// false for a drawn part, casting, machined part, pattern or assembly, which stays at its normal
  /// count.</summary>
  public static bool ScalesAtDerivedLevel(string key) {
    var code = new AssetLocation(key);
    return Stock.Any(pattern => WildcardUtil.Match(pattern, code));
  }

  private static RecipeCostEntry Rcc(string match) =>
    new() { Type = "rcc", Match = match };

  private static RecipeCostEntry Grid(string match) =>
    new() { Type = "grid", Match = match };

  // Grid recipe with a pinned cheap-profile output count.
  private static RecipeCostEntry GridOut(string match, int cheapOutput) =>
    new() {
      Type = "grid",
      Match = match,
      Profiles = new() { ["cheap"] = new() { Quantity = cheapOutput } },
    };

  // Curated list of every grid and RCC recipe this mod ships. Only the cheap cast-pipe output
  // is pinned; every other profile is auto-filled at load.
  private static Dictionary<string, RecipeCostEntry> Defaults() =>
    new() {
      // The shaft furnaces' hearth and top parts, four `side` variants each.
      ["coldblasthearth-grid"] = Grid("iiex:furnace-coldblasthearth-*"),
      ["coldblasttop-grid"] = Grid("iiex:furnace-coldblasttop-*"),

      // The reverberatory chassis: the reheat core, both hearths, both doors, the damper and the
      // shared firebox.
      ["heatingcore-grid"] = Grid("iiex:furnace-heatingcore-*"),
      ["puddlinghearth-grid"] = Grid("iiex:furnace-puddlinghearth*"),
      ["puddlingfirebox-grid"] = Grid("iiex:furnace-puddlingfirebox*"),
      ["puddlingroof-grid"] = Grid("iiex:furnace-puddlingroof*"),
      ["puddlingtop-grid"] = Grid("iiex:furnace-puddlingtop-*"),
      ["puddlingpull-grid"] = Grid("iiex:furnace-puddlingpull-*"),
      ["heatinghearth-grid"] = Grid("iiex:furnace-heatinghearth-*"),
      ["kilncore-grid"] = Grid("iiex:furnace-kilncore-*"),
      ["kilneye-grid"] = Grid("iiex:furnace-kilneye-*"),
      ["kilncone-grid"] = Grid("iiex:furnace-kilncone"),
      ["kilnhead-grid"] = Grid("iiex:furnace-kilnhead"),
      ["chargedoor-grid"] = Grid("iiex:furnace-chargedoor-*"),
      ["cokechargedoor-grid"] = Grid("iiex:furnace-cokechargedoor-*"),
      ["chargelid-grid"] = Grid("iiex:furnace-chargelid-*"),
      ["cokeoven-grid"] = Grid("iiex:furnace-cokeovencore-*"),
      ["cruciblecore-grid"] = Grid("iiex:furnace-cruciblecore-*"),
      ["cruciblehearth-grid"] = Grid("iiex:furnace-cruciblehearth-*"),
      // Clayformed, not gridded; the catalogue keys on the output block regardless of bench.
      ["steelcrucible-clayforming"] = Grid("iiex:steelcrucible-*"),
      ["firebox-grid"] = Grid("iiex:furnace-firebox-*"),

      // Molten transport: canals, taps and the shank ladle.
      ["shankladle-grid"] = Grid("iiex:molten-shankladle-*"),
      ["ladle-grid"] = Grid("iiex:molten-ladle-*"),
      ["ladlesupport-grid"] = Grid("iiex:molten-ladlesupport-*"),
      ["moltencanal-start-grid"] = Grid("iiex:molten-canal-start-*"),
      ["moltencanal-straight-grid"] = Grid("iiex:molten-canal-straight-*"),
      ["moltencanal-bend-grid"] = Grid("iiex:molten-canal-bend-*"),
      ["moltencanal-tjunction-grid"] = Grid("iiex:molten-canal-tjunction-*"),
      ["moltencanal-xjunction-grid"] = Grid("iiex:molten-canal-xjunction-*"),
      ["moltencanal-tap-grid"] = Grid("iiex:molten-canal-tap-*"),
      ["moltencanal-slope-grid"] = Grid("iiex:molten-canal-slope-*"),

      // Slag paths - the by-product building set.
      ["slagpath-grid"] = Grid("iiex:slag-path-*"),
      ["slagpathslab-grid"] = Grid("iiex:slag-pathslab-*"),
      ["slagpathstairs-grid"] = Grid("iiex:slag-pathstairs-*"),
      // `slag-bricks` and `slag-brick{slab,stairs}` share no prefix with `slag-path-*`.
      ["slagbricks-grid"] = Grid("iiex:slag-bricks"),
      ["slagbrickslab-grid"] = Grid("iiex:slag-brickslab-*"),
      ["slagbrickstairs-grid"] = Grid("iiex:slag-brickstairs-*"),

      // Every craftable family needs a row, or it is silently exempt from the economy switch.
      ["cupolahearth-grid"] = Grid("iiex:furnace-cupolahearth-*"),
      ["cupolatop-grid"] = Grid("iiex:furnace-cupolatop-*"),
      ["cupolahat-grid"] = Grid("iiex:cupolahat"),
      ["rivetedtuyere-grid"] = Grid("iiex:riveted-tuyere"),
      // The banded door corners, every brick; the hooped and other banded bricks are made in place.
      ["bandedbrick-grid"] = Grid("iiex:bandedbrick-*"),
      ["brickflue-grid"] = Grid("iiex:flue-*"),
      ["smokestack-intake"] = Grid("iiex:smokestack-intake-*"),
      ["twintubblower-grid"] = Grid("iiex:furnace-twintubblower*"),
      ["hollowfire-grid"] = Grid("iiex:furnace-hollowfire-*"),
      ["hoppertop-grid"] = Grid("iiex:hopper-top-*"),

      // The casting stations.
      ["sandcastingsmallflask-grid"] = Grid("iiex:casting-smallflask-*"),

      // Ore handling - one machine, the bedding floor; the trailing wildcard is required.
      ["beddingfloor-grid"] = Grid("iiex:ore-beddingfloor-*"),

      // Riveted pipe - the bootstrap tier, hammered from plate.
      ["pipe-riveted-straight-grid"] = Grid("iiex:pipe-riveted-straight-*"),
      ["pipe-riveted-bend-grid"] = Grid("iiex:pipe-riveted-bend-*"),
      ["pipe-riveted-tjunction-grid"] = Grid("iiex:pipe-riveted-tjunction-*"),
      ["pipe-riveted-xjunction-grid"] = Grid("iiex:pipe-riveted-xjunction-*"),
      ["pipe-riveted-junction-grid"] = Grid("iiex:pipe-riveted-junction-*"),
      ["pipe-riveted-corner-grid"] = Grid("iiex:pipe-riveted-corner-*"),
      ["pipe-riveted-passthrough-grid"] = Grid(
        "iiex:pipe-riveted-passthrough-*"
      ),
      ["pipe-riveted-passthroughbend-grid"] = Grid(
        "iiex:pipe-riveted-passthroughbend-*"
      ),
      ["pipe-riveted-valve-grid"] = Grid("iiex:pipe-riveted-valve-*"),

      // Mechanical energy: shafting, flywheels and the gear trains.
      ["mpenergy-shaft-grid"] = Grid("iiex:mpenergy-shaft-main-*"),
      ["mpenergy-flywheel-grid"] = Grid("iiex:mpenergy-flywheel-normal-*"),
      ["mpenergy-flywheel-large-grid"] = Grid("iiex:mpenergy-flywheel-large-*"),
      ["mpenergy-takeoff-grid"] = Grid("iiex:mpenergy-takeoff-*"),
      ["mpenergy-breastwheel-grid"] = Grid(
        "iiex:mpenergy-breastwheel-normal-*"
      ),
      ["mpenergy-breastwheel-large-grid"] = Grid(
        "iiex:mpenergy-breastwheel-large-*"
      ),
      ["mpenergy-disengagingcoupling-grid"] = Grid(
        "iiex:mpenergy-disengagingcoupling-*"
      ),
      // The timber through-wall box in its three wall materials.
      ["woodenaxlewall-grid"] = Grid("iiex:woodenaxlewall-*"),
      // The main through-wall box in its two wall materials.
      ["castironwallboxmain-grid"] = Grid("iiex:castiron-wallboxmain-*"),

      // The cast-iron structural set.
      ["castironfloor-grid"] = Grid("iiex:castiron-floor-*"),
      ["castironwallbox-grid"] = Grid("iiex:castiron-wallbox-*"),
      ["castironstairs-grid"] = Grid("iiex:castiron-stairs-*"),
      ["castirongratestairs-grid"] = Grid("iiex:castiron-gratestairs-*"),
      ["castironrailing-grid"] = Grid("iiex:castiron-railing-straight"),
      ["castrailingraking-grid"] = Grid("iiex:castrailing-raking"),
      ["castanvilbare-grid"] = Grid("iiex:castanvil-bare"),
      // A grid entry holds one quantity per ingredient code for every recipe it matches, so the shaft, which takes two flange rings where the base and the head take one, has its own key.
      ["castironcolumnbase-grid"] = Grid("iiex:castiron-column-*-base"),
      ["castironcolumnshaft-grid"] = Grid("iiex:castiron-column-*-shaft"),
      ["castironcolumnhead-grid"] = Grid("iiex:castiron-column-*-head"),
      ["castironbeam-grid"] = Grid("iiex:castiron-beam-*"),
      ["castironbracket-grid"] = Grid("iiex:castiron-bracket-*"),
      ["binder-grid"] = Grid("iiex:binder-*"),
      // The splits that give a cast piece back, one key each, since a grid entry matches by output; a cheap bindersplit output is pinned to what the cheap join takes of rods.
      ["chequerplatesplit-grid"] = Grid("iiex:castplate-chequer"),
      ["wallboxsplit-grid"] = Grid("iiex:castwallbox"),
      ["casingplatesplit-grid"] = Grid("iiex:castplate-casing"),
      ["caststanchionsplit-grid"] = Grid("iiex:caststanchion"),
      ["bindersplit-grid"] = GridOut("game:rod-iron", 1),

      // The shop floor.
      ["officetable-grid"] = Grid("iiex:crafting-officetable-*"),
      ["workbench-grid"] = Grid("iiex:crafting-workbench-*"),
      ["storagerack-grid"] = Grid("iiex:storage-rack-*"),
      ["rollingmill-grid"] = Grid("iiex:forming-rollingmill-*"),
      ["shear-grid"] = Grid("iiex:forming-shear*"),
      ["lathe-grid"] = Grid("iiex:forming-lathe*"),
      ["shaper-grid"] = Grid("iiex:forming-shaper*"),
      ["drillingpress-grid"] = Grid("iiex:forming-drillingpress-*"),
      ["bellyhelve-grid"] = Grid("iiex:forming-bellyhelve-*"),
      ["shearblade-grid"] = Grid("iiex:shearblade-*"),
      // The two fastener benches and the dies they work with; the nail cutter is the cheap one
      // on purpose.
      ["nailcutter-grid"] = Grid("iiex:forming-nailcutter*"),
      ["boltcutter-grid"] = Grid("iiex:forming-boltcutter-*"),
      ["riveter-grid"] = Grid("iiex:forming-riveter-*"),
      ["die-grid"] = Grid("iiex:die-*"),
      ["chargingbox-grid"] = Grid("iiex:chargingbox"),

      // RCC constructions, one row for every block raised by stages. The Lancashire boiler and Cornish
      // engine are catalogued in HpexRecipeConfig.
      ["lathe-rcc"] = Rcc("iiex:forming-lathe*"),
      ["shaper-rcc"] = Rcc("iiex:forming-shaper*"),
      ["drillingpress-rcc"] = Rcc("iiex:forming-drillingpress-*"),
      ["rollingmill-rcc"] = Rcc("iiex:forming-rollingmill-*"),
      ["shear-rcc"] = Rcc("iiex:forming-shear*"),
      ["nailcutter-rcc"] = Rcc("iiex:forming-nailcutter*"),
      ["boltcutter-rcc"] = Rcc("iiex:forming-boltcutter-*"),
      ["riveter-rcc"] = Rcc("iiex:forming-riveter-*"),
      ["bellyhelve-rcc"] = Rcc("iiex:forming-bellyhelve-*"),
      ["officetable-rcc"] = Rcc("iiex:crafting-officetable-*"),
      ["designtable-rcc"] = Rcc("iiex:crafting-designtable-*"),
      ["ledger-rcc"] = Rcc("iiex:crafting-ledger-*"),
      ["workbench-rcc"] = Rcc("iiex:crafting-workbench-*"),
      ["beddingfloor-rcc"] = Rcc("iiex:ore-beddingfloor-*"),
      ["sandbed-rcc"] = Rcc("iiex:casting-sandbed-*"),
      ["floorflask-rcc"] = Rcc("iiex:casting-floorflask-*"),
      ["longflask-rcc"] = Rcc("iiex:casting-longflask-*"),
      ["ladle-rcc"] = Rcc("iiex:molten-ladle-*"),
      ["ladlesupport-rcc"] = Rcc("iiex:molten-ladlesupport-*"),
      ["coldblasthearth-rcc"] = Rcc("iiex:furnace-coldblasthearth-*"),
      ["coldblasttop-rcc"] = Rcc("iiex:furnace-coldblasttop-*"),
      ["cupolahearth-rcc"] = Rcc("iiex:furnace-cupolahearth-*"),
      ["cupolatop-rcc"] = Rcc("iiex:furnace-cupolatop-*"),
      ["hollowfire-rcc"] = Rcc("iiex:furnace-hollowfire-*"),
      ["puddlinghearth-rcc"] = Rcc("iiex:furnace-puddlinghearth*"),
      ["puddlingfirebox-rcc"] = Rcc("iiex:furnace-puddlingfirebox*"),
      ["puddlingroof-rcc"] = Rcc("iiex:furnace-puddlingroof*"),
      ["puddlingtop-rcc"] = Rcc("iiex:furnace-puddlingtop-*"),
      ["puddlingpull-rcc"] = Rcc("iiex:furnace-puddlingpull-*"),
      ["twintubblower-rcc"] = Rcc("iiex:furnace-twintubblower*"),
      ["breastwheel-rcc"] = Rcc("iiex:mpenergy-breastwheel*-normal-*"),
      ["breastwheel-large-rcc"] = Rcc("iiex:mpenergy-breastwheel*-large-*"),
      ["flywheel-rcc"] = Rcc("iiex:mpenergy-flywheel-normal-*"),
      ["flywheel-large-rcc"] = Rcc("iiex:mpenergy-flywheel-large-*"),
      ["takeoff-rcc"] = Rcc("iiex:mpenergy-takeoff-*"),
      ["boilercornish-rcc"] = Rcc("iiex:boilercornish-*"),
      ["enginewatt-rcc"] = Rcc("iiex:enginewatt-*"),

      // Steam machine grid "frame" recipes.
      ["manualfluidpump-grid"] = Grid("iiex:manualfluidpump-*"),
      ["steamcondenser-grid"] = Grid("iiex:steamcondenser-*"),

      // Cast pipe - the steam tier's pipe set.
      ["pipe-cast-straight-grid"] = GridOut("iiex:pipe-cast-straight-*", 2),
      ["pipe-cast-bend-grid"] = GridOut("iiex:pipe-cast-bend-*", 2),
      ["pipe-cast-tjunction-grid"] = GridOut("iiex:pipe-cast-tjunction-*", 3),
      ["pipe-cast-xjunction-grid"] = GridOut("iiex:pipe-cast-xjunction-*", 4),
      ["pipe-cast-junction-grid"] = GridOut("iiex:pipe-cast-junction-*", 6),
      ["pipe-cast-corner-grid"] = GridOut("iiex:pipe-cast-corner-*", 3),
      ["pipe-fluidintake-grid"] = Grid("iiex:pipe-fluidintake-*"),
      ["pipe-passthrough-grid"] = Grid("iiex:pipe-cast-passthrough-*"),
      ["pipe-passthroughbend-grid"] = Grid("iiex:pipe-cast-passthroughbend-*"),
      ["pipe-valve-grid"] = Grid("iiex:pipe-cast-valve-*"),
      ["pipe-pressurevalve-grid"] = Grid("iiex:pipe-cast-pressurevalve-*"),
    };
}
