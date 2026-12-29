using System;
using System.Collections.Generic;
using ExpandedLib.Catalogues;
using ExpandedLib.Checks;
using ExpandedLib.Industry.Casting;
using IronIndustryExpanded.BlockStructures.Casting;
using IronIndustryExpanded.BlockStructures.Crafting.BlockEntities;
using IronIndustryExpanded.BlockStructures.Furnaces;
using IronIndustryExpanded.Items;

namespace IronIndustryExpanded;

/// <summary>What iiex's machines make that no recipe names, and the findings of exlib's checks
/// iiex ships knowingly, each with the reason it stands.</summary>
internal static class IiexChecks {
  private const string Collision = "GridRecipeCollision";
  private const string Obtainability = "Obtainability";

  /// <summary>The crafting grids beyond the hand's that iiex's stations offer, as size and station name.</summary>
  internal static readonly (int Size, string Station)[] Grids =
  [
    (BlockEntityWorkbench.GridWidth, "the workbench"),
  ];

  /// <summary>Declares what <paramref name="domain"/>'s machines make and exempts its known
  /// findings; run from the mod system's <c>Start</c>, as exlib drops both when a world starts
  /// loading.</summary>
  /// <param name="domain">The declaring mod's domain.</param>
  /// <param name="ore">The crushed iron ore item the bedding floor's burden is declared from.</param>
  internal static void Declare(
    string domain,
    string ore = FettleItemDefinitions.CrushedOre
  ) {
    foreach ((int size, string station) in Grids)
      ExlibChecks.CraftingGrid(domain, size, station);
    DeclareCasts(domain);
    ExlibChecks.Produces(
      domain,
      "iiex:molten-shankladle-*-dried-*",
      "a firepit",
      "game:firepit-*",
      "iiex:molten-shankladle-*-wet-*"
    );
    foreach (
      (string table, string[] paid) in new[]
      {
        (
          "designtable",
          new[] { "game:plank-*", "game:metalnailsandstrips-iron" }
        ),
        ("ledger", ["game:book-normal-*"]),
      }
    )
      ExlibChecks.Produces(
        domain,
        $"iiex:crafting-{table}-*",
        "the office table",
        "iiex:crafting-officetable-*",
        paid
      );
    ExlibChecks.Produces(
      domain,
      "iiex:crafting-ledger-*",
      "the office table",
      "iiex:crafting-officetable-*",
      "iiex:orderbook"
    );
    ExlibChecks.Produces(
      domain,
      "iiex:orderbook",
      "the order ledger",
      "iiex:crafting-ledger-*",
      "game:charcoal"
    );
    ExlibChecks.Drafts(
      "iiex:crafting-designtable-*",
      "game:paper-parchment",
      "game:charcoal"
    );
    foreach (
      string code in new[]
      {
        "iiex:pig",
        "iiex:metalchunk-pigiron",
        "iiex:metalbit-pigiron",
      }
    )
      ExlibChecks.Produces(
        domain,
        code,
        "the sand casting bed",
        "iiex:casting-sandbed-*",
        "iiex:hearthmetal-pigiron"
      );
    foreach (
      string code in new[]
      {
        "iiex:casting-floorflask-floor-*",
        "iiex:casting-floorflask-pit-*",
        "iiex:casting-longflask-*",
        "iiex:casting-sandbed-*",
      }
    )
      ExlibChecks.Produces(
        domain,
        code,
        "a dug pit aimed with its diagram and sand",
        "iiex:diagram-*",
        "game:sand-*"
      );
    ExlibChecks.Produces(
      domain,
      "iiex:burden",
      "the bedding floor",
      "iiex:ore-beddingfloor-*",
      ore,
      "iiex:crushed-limestone"
    );
    ExlibChecks.Produces(
      domain,
      "iiex:slagbrick",
      "the sand casting bed",
      "iiex:casting-sandbed-*",
      "iiex:slag"
    );
    ExlibChecks.Produces(
      domain,
      "iiex:slag",
      "the blast furnace's slag, set in a spill and chiselled out",
      "iiex:furnace-coldblasthearth-*",
      "iiex:burden"
    );
    ExlibChecks.Produces(
      domain,
      "iiex:puddled-ironball",
      "the puddling furnace",
      "iiex:furnace-puddlinghearth-*",
      "iiex:pig"
    );
    ExlibChecks.Produces(
      domain,
      $"{domain}:{FettleItemDefinitions.TapCinderCode}",
      "the shank ladle, chiselled or broken from the puddling furnace's set cinder",
      "iiex:furnace-puddlinghearth-*",
      "iiex:pig"
    );
    foreach (
      string code in new[]
      {
        SetIronItemDefinitions.PigLumpCode,
        SetIronItemDefinitions.DecarburizedLumpCode,
        SetIronItemDefinitions.DecarburizedChunkCode,
        SetIronItemDefinitions.DecarburizedBitCode,
      }
    )
      ExlibChecks.Produces(
        domain,
        $"{domain}:{code}",
        "the puddling furnace's set bath, broken out with chisel and hammer",
        "iiex:furnace-puddlinghearth-*",
        "iiex:pig"
      );
    ExlibChecks.Produces(
      domain,
      $"{domain}:{FettleItemDefinitions.MillScaleCode}",
      "the workbench vice, shed beside the metal bit of an iron part"
    );
    ExlibChecks.Produces(
      domain,
      "iiex:hearthmetal-castiron",
      "the cupola furnace",
      "iiex:furnace-cupolahearth-*",
      "iiex:pig",
      "game:charcoal"
    );
    ExlibChecks.Produces(
      domain,
      "iiex:hearthmetal-pigiron",
      "the blast furnace",
      "iiex:furnace-coldblasthearth-*",
      "iiex:burden"
    );
    foreach (string brick in BandedBrick.Bricks)
      ExlibChecks.Produces(
        domain,
        $"iiex:bandedbrick-face-{brick}-*",
        "a band on a placed brick",
        BandedBrick.PlacedCode(brick),
        "iiex:band"
      );
    foreach (string brick in HoopedBrick.Bricks)
      foreach (string kind in HoopedBrick.Kinds)
        ExlibChecks.Produces(
          domain,
          $"iiex:hoopedbrick-{kind}-{brick}-*",
          "a hoop on a placed brick course",
          BandedBrick.PlacedCode(brick),
          HoopedBrick.IsThin(kind) ? "iiex:hoop-thin" : "iiex:hoop"
        );
    foreach (
      string code in new[]
      {
        "iiex:roll-flat-top",
        "iiex:roll-flat-bottom",
        "iiex:roll-grooved-top",
        "iiex:roll-grooved-bottom",
        "iiex:roll-flatwide",
        "iiex:rollingmill-chock",
        "iiex:rollingmill-screw",
        "iiex:rollingmill-screwboxblank-threaded",
        "iiex:turnedrod-iron",
        "iiex:gearblankbevel-turned",
        "iiex:bush-brass",
        "iiex:castvalvebody-main-turned",
      }
    )
      ExlibChecks.Produces(domain, code, "the lathe");
    ExlibChecks.Produces(domain, "iiex:vicescrew", "the screw plate");
    foreach (
      string code in new[]
      {
        "iiex:gearblanksmall-drilled",
        "iiex:bored-flywheel-boss",
        "iiex:bored-pulley-1",
        "iiex:bored-pulley-2",
        "iiex:bored-bellyhelve-camring",
        "iiex:gearblankbevel-bored",
        "iiex:linegearblank-11-drilled",
        "iiex:linegearblank-16-drilled",
      }
    )
      ExlibChecks.Produces(domain, code, "the drilling machine");
    foreach (string family in new[] { "grooved", "flat", "flatwide" })
      ExlibChecks.Runs(domain, family, "iiex:forming-rollingmill-*");

    const string Grid = "iiex:recipes/grid/";
    ExlibChecks.Gathered(
      domain,
      "iiex:seamore-*",
      "worldgen, an ironstone or massive hematite seam's ore block, broken with a pickaxe"
    );
    ExlibChecks.Gathered(
      domain,
      "iiex:crackedore-*",
      "worldgen, the seam block that collapses when the block under it is mined out"
    );
    ExlibChecks.Gathered(
      domain,
      "iiex:looseore-ironstone-*",
      "worldgen, the loose ironstone stones on an outcrop, picked up by hand"
    );
    ExlibChecks.Gathered(
      domain,
      "iiex:spentthreaddie-*",
      "a thread die worn to zero durability in a bench"
    );
    ExlibChecks.Gathered(
      domain,
      "iiex:spentmachinecutter-*",
      "a machine cutter worn to zero durability on the lathe"
    );
    ExlibChecks.Gathered(
      domain,
      "iiex:spentmachinedrill-*",
      "a machine drill worn to zero durability on the drilling machine"
    );
    foreach (
      string code in new[]
      {
        "iiex:metalplate-cruciblesteel",
        "game:workitem-cruciblesteel",
      }
    )
      ExlibChecks.Exempt(
        domain,
        Obtainability,
        code,
        "crucible steel is withheld until a later release"
      );
    ExlibChecks.Exempt(
      domain,
      "VanillaGridCollision",
      [$"{Grid}cruciblesteelbits.json#0", "recipes/grid/metalbit.json#5"],
      "vanilla's work item group skips crucible steel by skipVariants, which the check does not read"
    );
    ExlibChecks.Exempt(
      domain,
      "VanillaGridCollision",
      [$"{Grid}storagerack.json#0", "recipes/grid/trough-large.json#0"],
      "the Storage Rack takes vanilla's large trough input"
    );

    foreach (
      string code in new[]
      {
        "iiex:boilercornish-n",
        "iiex:enginehorizontal-n",
        "iiex:enginejetcondenser-n",
        "iiex:enginewatt-n",
        "iiex:flowprobe",
        "iiex:forming-bendingmachine-n",
        "iiex:forming-horizontalboring-n",
        "iiex:forming-planer-n",
        "iiex:forming-steamhammer-n",
        "iiex:injector-n",
        "iiex:manualfluidpump-n",
        "iiex:pipe-cast-indicator-ns-u",
        "iiex:pipe-cast-pressurevalve-sn-e",
      }
    )
      ExlibChecks.Exempt(
        domain,
        Obtainability,
        code,
        "withheld until a later release, placed from the creative inventory with no recipe"
      );
    foreach (string metal in new[] { "iron", "meteoriciron", "steel" })
      ExlibChecks.Exempt(
        domain,
        Obtainability,
        $"iiex:castanvil-{metal}",
        "a faced cast anvil is its cast body with a face plate fitted in place, never crafted"
      );
  }

  /// <summary>Declares what iiex's patterns cast, as <paramref name="domain"/>'s, at the block of each casting
  /// job's station. A job whose station is not loaded is skipped, as every one is at a world's <c>Start</c>; the mod
  /// system calls this again in <c>AssetsFinalize</c>.</summary>
  internal static void DeclareCasts(string domain) {
    foreach (Job job in JobRegistry.Shared.Jobs) {
      if (
        job.Needs.Tool is { } pattern
        && pattern.StartsWith("iiex:pattern-", StringComparison.Ordinal)
        && CastingWork.TryStation(job.Machine, out CastingStationKind? kind)
      )
        ExlibChecks.Produces(
          domain,
          job.Product.Code,
          $"the {kind.Code[(kind.Code.IndexOf(':') + 1)..]}",
          kind.Block,
          pattern,
          "iiex:hearthmetal-castiron"
        );
    }
  }
}
