using System.Collections.Generic;
using ExpandedLib.Definitions;
using ExpandedLib.Registries;
using ExpandedLib.Structures;
using IronIndustryExpanded.Structures;
using Vintagestory.API.Common;

namespace IronIndustryExpanded.Networks.Energy.Wheels.Flywheels;

/// <summary>The large flywheel: a 5x5x2 megablock built in stages on its own cast frame. Its axle is two nodes of the
/// <c>"mpshaft"</c> run on hub cells <c>(0,2,0)</c> and <c>(0,2,1)</c>, both answered by <see cref="BlockEntityFlywheelLarge"/>.</summary>
[BlockRegister]
public partial class BlockFlywheelLarge : BlockFlywheel, IExBlockDefProvider {
  #region Code-first definition

  /// <summary>Each hub cell's membership: one end of the axle's two shafts on the <c>"mpshaft"</c> graph.</summary>
  private static readonly FillerBehaviorSpec LargeHub =
    FillerBehaviorSpec.Of<BEBehaviorFlywheelHub>(
      "north",
      new { networkType = "mpshaft", passThrough = true }
    );

  /// <summary>The large flywheel blocktype, a vertical disc on a shaft along Z (<c>ns</c>) or X (<c>we</c>, the
  /// same shape rotated 90 degrees), built in five stages.</summary>
  public static new IEnumerable<ExBlockDef> Definitions(string domain) =>
    [
      ExBlockDef
        .Create(domain, "mpenergy", "mpenergy/flywheellarge")
        .HiddenInHand()
        .Class<BlockFlywheelLarge>()
        .EntityClass<BlockEntityFlywheelLarge>()
        .Material(EnumBlockMaterial.Metal)
        .Sound("walk", "game:walk/stone")
        .Sound("place", "game:block/anvil")
        .MaxStackSize(1)
        .NoDrops() // the RCC scatters the construction materials
        .HandbookPage("iiex-powerline")
        .Handbook("mpenergy-flywheel-large-*")
        .Behavior("BlockEntityInteract")
        .EntityBehavior("Animatable")
        .Construction(c =>
          c.Stage("supports", _ => { })
            .Stage(
              "axle",
              s =>
                s.Require(
                    $"{domain}:mpenergy-shaft-main-ns",
                    2,
                    $"{domain}:rcc-ingredient-flywheelaxle",
                    type: "block"
                  )
                  .Require(
                    $"{domain}:{Items.MachineParts.KeyedBossItemDefinitions.FlywheelLargeBossCode}",
                    1,
                    $"{domain}:rcc-ingredient-flywheelboss"
                  )
                  .Require(
                    $"{domain}:{Items.MachineParts.PlainBearingItemDefinitions.BushCode}-{Items.MachineParts.PlainBearingItemDefinitions.Metal}",
                    2,
                    $"{domain}:rcc-ingredient-flywheelbush"
                  )
                  .Require(
                    $"{domain}:{Items.Fasteners.FastenerItemDefinitions.BoltCode}",
                    1,
                    $"{domain}:rcc-ingredient-bolt"
                  )
                  .Tool(StageTools.Wrench)
                  .OpensPorts()
            )
            .Stage(
              "arms",
              s =>
                s.Require(
                    $"{domain}:cast-flywheellarge-arm",
                    8,
                    $"{domain}:rcc-ingredient-flywheellargearm"
                  )
                  .Require(
                    $"{domain}:{Items.Fasteners.FastenerItemDefinitions.BoltCode}",
                    4,
                    $"{domain}:rcc-ingredient-bolt"
                  )
                  .Tool(StageTools.Wrench)
            )
            .Stage(
              "rim-odd",
              s =>
                s.Require(
                    $"{domain}:cast-flywheellarge-rim",
                    4,
                    $"{domain}:rcc-ingredient-flywheellargerim"
                  )
                  .Tool(StageTools.Wrench)
            )
            .Stage(
              "rim-even",
              s =>
                s.Require(
                    $"{domain}:cast-flywheellarge-rim",
                    4,
                    $"{domain}:rcc-ingredient-flywheellargerim"
                  )
                  .Tool(StageTools.Wrench)
            )
        )
        .VariantGroup("type", "flywheel")
        .VariantGroup("size", "large")
        .VariantGroup("orientation", "ns", "we")
        .Attribute("placed", new { front = "north", worked = false })
        .NetworkOriented()
        .ShapeByType("*-ns", "iiex:mpenergy/flywheel-large", rotateY: 0)
        .ShapeByType("*-we", "iiex:mpenergy/flywheel-large", rotateY: 90)
        .ShapeSelectiveElements(
          "Supports/EndFrameW/*",
          "Supports/EndFrameE/*",
          "Supports/PedestalN/*",
          "Supports/PedestalS/*",
          "Supports/BearerNW/*",
          "Supports/BearerNE/*",
          "Supports/BearerSW/*",
          "Supports/BearerSE/*"
        )
        .CreativeCommon("*-ns")
        .Layout("iiex:mpenergy/flywheellarge")
        .FillerOffsets([
          new FillerCellSpec(0, 2, 0, AllowAttach: true, Behaviors: [LargeHub]),
          new FillerCellSpec(0, 2, 1, AllowAttach: true, Behaviors: [LargeHub]),
        ])
        .LightAbsorption(0)
        // The disc overhangs its cell; the placed cell must not cull neighbour faces around it.
        .SolidNonOpaque(),
    ];

  #endregion
}
