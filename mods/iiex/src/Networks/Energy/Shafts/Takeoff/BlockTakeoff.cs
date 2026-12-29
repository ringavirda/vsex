using System.Collections.Generic;
using ExpandedLib.Blocks;
using ExpandedLib.Definitions;
using ExpandedLib.Helpers;
using ExpandedLib.Registries;
using ExpandedLib.Structures;
using IronIndustryExpanded.Items.Fasteners;
using IronIndustryExpanded.Structures;
using IronIndustryExpanded.Structures.Casting.Patterns;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.Networks.Energy.Shafts.Takeoff;

/// <summary>
/// The vanilla take-off: a 3x3x1 megablock in a one-deep pit that carries the iron main through its west cell and
/// turns a vanilla axle through its middle cell, three to one, one way; <see cref="BlockEntityTakeoff"/> answers for the iron cell.
/// </summary>
[BlockRegister]
public partial class BlockTakeoff
  : BlockFilledMegastructure,
    IClickPipelineHost,
    IExBlockDefProvider,
    IUndrawnElements {
  /// <inheritdoc/>
  public IReadOnlyList<string> Undrawn(IWorldAccessor world) =>
    HiddenLips(this);

  /// <summary>Iron turns per turn of the vanilla axle.</summary>
  public const float Ratio = 3f;

  /// <summary>Torque (N*m) at the main the pinion carries, Tredgold's rule on its face.</summary>
  public const float RatedNm = 3280f;

  #region Code-first definition

  private static readonly FillerBehaviorSpec IronRun =
    FillerBehaviorSpec.Of<BEBehaviorTakeoffRun>(
      "north",
      new { networkType = "mpshaft", passThrough = true }
    );

  private static readonly FillerBehaviorSpec VanillaFace =
    FillerBehaviorSpec.Of<BEBehaviorTakeoffPort>(
      "north",
      new { ratio = Ratio, ratedNm = RatedNm }
    );

  /// <summary>The take-off blocktype, <c>side</c> the four horizontal orientations, built in seven stages.</summary>
  public static IEnumerable<ExBlockDef> Definitions(string domain) {
    string bolt =
      $"{domain}:{Items.Fasteners.FastenerItemDefinitions.BoltCode}";
    string main = $"{domain}:mpenergy-shaft-main-ns";
    ExBlockDef def = ExBlockDef
      .Create(domain, "mpenergy", "mpenergy/takeoff")
      .HiddenInHand()
      .Class<BlockTakeoff>()
      .EntityClass<BlockEntityTakeoff>()
      .HandbookPage("iiex-powerline")
      .Material(EnumBlockMaterial.Metal)
      .Sound("walk", "game:walk/stone")
      .Sound("place", "game:block/anvil")
      .MaxStackSize(1)
      .NoDrops() // the RCC scatters the construction materials
      .Handbook("mpenergy-takeoff-*")
      .Behavior("ExOrientable")
      .Behavior("BlockEntityInteract")
      .Construction(c =>
        c.Stage("bed", _ => { })
          .Stage(
            "standard-a",
            s =>
              s.Require(
                  $"{domain}:{Networks.Energy.Shafts.Takeoff.TakeoffItemDefinitions.StandardCode}",
                  1,
                  $"{domain}:rcc-ingredient-takeoffstandard"
                )
                .Require(
                  bolt,
                  BoltBundles.Of(4),
                  $"{domain}:rcc-ingredient-bolt"
                )
                .Tool(StageTools.Wrench)
          )
          .Stage(
            "standard-b",
            s =>
              s.Require(
                  $"{domain}:{Networks.Energy.Shafts.Takeoff.TakeoffItemDefinitions.StandardCode}",
                  1,
                  $"{domain}:rcc-ingredient-takeoffstandard"
                )
                .Require(
                  bolt,
                  BoltBundles.Of(4),
                  $"{domain}:rcc-ingredient-bolt"
                )
                .Tool(StageTools.Wrench)
          )
          .Stage(
            "bushes",
            s =>
              s.Require(
                  $"{domain}:{Items.MachineParts.PlainBearingItemDefinitions.BushCode}-{Items.MachineParts.PlainBearingItemDefinitions.Metal}",
                  4,
                  $"{domain}:rcc-ingredient-takeoffbush"
                )
                .Tool(StageTools.Hammer)
          )
          .Stage(
            "wheel-shaft",
            s =>
              s.Require(
                  main,
                  1,
                  $"{domain}:rcc-ingredient-takeoffslowshaft",
                  type: "block"
                )
                .Require(
                  $"{domain}:{Networks.Energy.Shafts.Takeoff.TakeoffItemDefinitions.PitWheelCode}",
                  1,
                  $"{domain}:rcc-ingredient-takeoffpitwheel"
                )
                .Require(
                  $"{domain}:castcouplingbox",
                  2,
                  $"{domain}:rcc-ingredient-takeoffsocket"
                )
                .Tool(StageTools.Wrench)
          )
          .Stage(
            "cogs",
            s =>
              s.Require(
                  $"{domain}:{Networks.Energy.Shafts.Takeoff.TakeoffItemDefinitions.CogCode}-*",
                  3,
                  $"{domain}:rcc-ingredient-takeoffcogs",
                  storeWildCard: "wood",
                  allowedVariants: PatternItemDefinitions.PatternWoods
                )
                .Tool(StageTools.Hammer)
          )
          .Stage(
            "main-shaft",
            s =>
              s.Require(
                  main,
                  1,
                  $"{domain}:rcc-ingredient-takeoffmain",
                  type: "block"
                )
                .Require(
                  $"{domain}:{Items.MachineParts.PinionItemDefinitions.Code}",
                  1,
                  $"{domain}:rcc-ingredient-takeoffpinion"
                )
                .Tool(StageTools.Wrench)
                .OpensPorts()
          )
      )
      .VariantGroup("type", "takeoff")
      .SideVariant()
      .Attribute("placed", new { front = "south", worked = false })
      .CreativeCommon("*-n");
    foreach (string side in ExOrientations.Face.Tokens)
      def.ShapeByType(
        $"*-{side}",
        "iiex:mpenergy/takeoff",
        rotateY: ExOrientation.AngleFromSide(side)
      );
    return
    [
      def.ShapeSelectiveElements("Bed/*")
        .Layout("iiex:mpenergy/takeoff")
        .FillerOffsets([
          new FillerCellSpec(-1, 1, 0, AllowAttach: true, Behaviors: [IronRun]),
          new FillerCellSpec(
            0,
            1,
            0,
            AllowAttach: true,
            Behaviors: [VanillaFace]
          ),
        ])
        .LightAbsorption(0)
        .SolidNonOpaque(),
    ];
  }

  #endregion

  /// <summary>The lip group each port of the main of <paramref name="block"/> hides: one half of the keyed lip per
  /// port, the half <see cref="ShaftEnds.Lip"/> leaves to the shaft cell joined there.</summary>
  /// <param name="block">A take-off blocktype, read for its shape rotation.</param>
  /// <returns>The names of the north and south ports' hidden groups, <c>CouplingNLip*</c> and
  /// <c>CouplingSLip*</c>.</returns>
  internal static string[] HiddenLips(Block block) {
    BlockFacing south = ShaftEnds.NorthFace(block);
    return
    [
      "CouplingN" + ShaftEnds.Other(ShaftEnds.Lip(south.Opposite)),
      "CouplingS" + ShaftEnds.Other(ShaftEnds.Lip(south)),
    ];
  }

  // A built take-off takes no click: its wheel is read, never clicked.
  private readonly ClickPipeline clicks = new ClickPipeline().LeavesToPlacement(
    static click =>
      click.World.BlockAccessor.GetBlockEntity(
        click.PrincipalSelection.Position
      )
        is BlockEntityTakeoff { IsConstructed: true }
  );

  /// <inheritdoc/>
  public ClickPipeline Clicks => clicks;

  /// <inheritdoc/>
  public override bool OnBlockInteractStart(
    IWorldAccessor world,
    IPlayer byPlayer,
    BlockSelection blockSel
  ) => Clicks.Run(world, byPlayer, blockSel, null);
}
