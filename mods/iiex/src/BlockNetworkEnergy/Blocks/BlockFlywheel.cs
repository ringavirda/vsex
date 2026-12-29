using System.Collections.Generic;
using ExpandedLib.Definitions;
using ExpandedLib.Helpers;
using ExpandedLib.Networks;
using ExpandedLib.Registries;
using ExpandedLib.Structures;
using IronIndustryExpanded.BlockNetworkEnergy.BlockEntities;
using IronIndustryExpanded.BlockStructures;
using IronIndustryExpanded.BlockStructures.Construction;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.BlockNetworkEnergy.Blocks;

/// <summary>
/// The normal flywheel: a 3x3x1 megablock built in stages on its own cast frame. Its axle is a main-size node of
/// the <c>"mpshaft"</c> run on the hub cell <c>(0,1,0)</c>, hosted by the footprint filler there; the principal at
/// the bottom centre answers for it as <see cref="BlockEntityFlywheel"/>.
/// </summary>
[BlockRegister]
public partial class BlockFlywheel
  : BlockFilledMegastructure,
    IExBlockDefProvider {
  private static readonly string[] Orientations = ["ns", "we"];

  #region Code-first definition

  /// <summary>The hub filler's membership: the axle's node on the <c>"mpshaft"</c> graph, coupling on the
  /// faces at the two shaft ends.</summary>
  private static readonly FillerBehaviorSpec Hub =
    FillerBehaviorSpec.Of<BEBehaviorFlywheelHub>(
      "north",
      new { networkType = "mpshaft", passThrough = true }
    );

  /// <summary>The normal flywheel blocktype, a vertical disc on a shaft along Z (<c>ns</c>) or X (<c>we</c>, the
  /// same shape rotated 90 degrees), built in four stages.</summary>
  public static IEnumerable<ExBlockDef> Definitions(string domain) =>
    [
      ExBlockDef
        .Create(domain, "mpenergy", "mpenergy/flywheel")
        .HiddenInHand()
        .Class<BlockFlywheel>()
        .EntityClass<BlockEntityFlywheel>()
        .Material(EnumBlockMaterial.Metal)
        .Sound("walk", "game:walk/stone")
        .Sound("place", "game:block/anvil")
        .MaxStackSize(1)
        .NoDrops() // the RCC scatters the construction materials
        .HandbookPage("iiex-powerline")
        .Handbook("mpenergy-flywheel-normal-*")
        .Behavior("BlockEntityInteract")
        .Construction(c =>
          c.Stage("supports", _ => { })
            .Stage(
              "axle",
              s =>
                s.Require(
                    $"{domain}:mpenergy-shaft-main-ns",
                    1,
                    $"{domain}:rcc-ingredient-flywheelaxle",
                    type: "block"
                  )
                  .Require(
                    $"{domain}:{Items.KeyedBossItemDefinitions.FlywheelBossCode}",
                    1,
                    $"{domain}:rcc-ingredient-flywheelboss"
                  )
                  .Require(
                    $"{domain}:{Items.PlainBearingItemDefinitions.BushCode}-{Items.PlainBearingItemDefinitions.Metal}",
                    2,
                    $"{domain}:rcc-ingredient-flywheelbush"
                  )
                  .Require(
                    $"{domain}:{Items.FastenerItemDefinitions.BoltCode}",
                    BoltBundles.Of(4),
                    $"{domain}:rcc-ingredient-bolt"
                  )
                  .Tool(StageTools.Wrench)
                  .OpensPorts()
            )
            .Stage(
              "spokes-odd",
              s =>
                s.Require(
                    $"{domain}:cast-flywheel-spoke",
                    4,
                    $"{domain}:rcc-ingredient-flywheelspoke"
                  )
                  .Require(
                    $"{domain}:{Items.FastenerItemDefinitions.BoltCode}",
                    BoltBundles.Of(8),
                    $"{domain}:rcc-ingredient-bolt"
                  )
                  .Tool(StageTools.Wrench)
            )
            .Stage(
              "spokes-even",
              s =>
                s.Require(
                    $"{domain}:cast-flywheel-spoke",
                    4,
                    $"{domain}:rcc-ingredient-flywheelspoke"
                  )
                  .Require(
                    $"{domain}:{Items.FastenerItemDefinitions.BoltCode}",
                    BoltBundles.Of(8),
                    $"{domain}:rcc-ingredient-bolt"
                  )
                  .Tool(StageTools.Wrench)
            )
        )
        .VariantGroup("type", "flywheel")
        .VariantGroup("size", "normal")
        .VariantGroup("orientation", Orientations)
        .Attribute("placed", new { front = "north", worked = false })
        .NetworkOriented()
        .ShapeByType("*-ns", "iiex:mpenergy/flywheel", rotateY: 0)
        .ShapeByType("*-we", "iiex:mpenergy/flywheel", rotateY: 90)
        .ShapeSelectiveElements("Supports/*", "SolePlates/*")
        .CreativeCommon("*-ns")
        .Layout("iiex:mpenergy/flywheel")
        .FillerOffsets([
          new FillerCellSpec(0, 1, 0, AllowAttach: true, Behaviors: [Hub]),
        ])
        .LightAbsorption(0)
        // The disc overhangs its cell; the placed cell must not cull neighbour faces around it.
        .SolidNonOpaque(),
    ];

  #endregion

  /// <summary>Degrees applied to the north-frame footprint to reach the placed orientation: <c>ns</c> 0,
  /// <c>we</c> 90.</summary>
  public override int StructureAngle =>
    Variant?["orientation"] == "we" ? 90 : 0;
}
