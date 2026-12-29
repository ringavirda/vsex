using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Definitions;
using ExpandedLib.Industry.Molten;
using ExpandedLib.Registries;
using IronIndustryExpanded.BlockNetworkMolten.BlockEntities;
using IronIndustryExpanded.BlockStructures.Ladle.BlockEntities;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.BlockNetworkMolten.Blocks;

/// <summary>The canal network's anchor block: its entity is the sink liquid metal is poured into.</summary>
[BlockRegister]
public partial class BlockMoltenCanalStart : BlockMoltenCanal {
  /// <summary>The placement failure code of an outlet toward a side of the ladle that carries a support.</summary>
  public const string SupportSide = "iiex-canalstart-supportside";

  // Cached once on load, used only for the pour interaction help.
  private ItemStack[] _smeltedCrucibles = [];

  /// <summary>The start blocktype (brick skin). <c>new</c> hides the base's canal-shape defs.</summary>
  public static new IEnumerable<ExBlockDef> Definitions(string domain) {
    yield return CanalFamilyDef(
        domain,
        $"molten/{BrickSkin.Folder}/start",
        BrickSkin,
        "start",
        1,
        "*-start-*-s",
        ["n", "w", "s", "e"],
        "iiex:molten/canal/start",
        [
          ("*-start-*-s", null),
          ("*-start-*-w", 270),
          ("*-start-*-n", 180),
          ("*-start-*-e", 90),
        ]
      )
      .Class<BlockMoltenCanalStart>()
      .EntityClass("iiex.BlockEntityMoltenCanalStart")
      .HandLaid(LayingTool);
  }

  /// <summary>Refuses, with <see cref="SupportSide"/>, an outlet toward a side of the ladle standing over the cell that carries an input support.</summary>
  public override bool Allows(
    IWorldAccessor world,
    BlockPos pos,
    Block candidate,
    out string? failureCode
  ) {
    failureCode =
      world.BlockAccessor.GetBlockEntity(pos.UpCopy()) is BlockEntityLadle ladle
      && candidate is BlockMoltenCanalStart start
      && ladle.SupportSides.Any(start.HasConnectorAt)
        ? SupportSide
        : null;
    return failureCode == null;
  }

  // Passes the click unless the cell is solidified or a crowbar or paddle is held: the block entity is an
  // ILiquidMetalSink, and vanilla BlockSmeltedContainer pours into it on its own held-item interaction.
  public BlockMoltenCanalStart() =>
    Clicks.LeavesToPlacement(static click =>
      click.World.BlockAccessor.GetBlockEntity(
        click.PrincipalSelection.Position
      )
        is not BlockEntityMoltenCanal { Solidified: true }
      && !MoltenBar.IsHeldBy(click.Player)
      && !CanalPaddle.IsHeldBy(click.Player)
    );

  internal override bool TakesPaddle => true;

  // Defaults to facing south, toward the pour, overriding the base's first-listed orientation.
  protected override string GetFallbackOrientation(string? type) => "s";

  public override void OnLoaded(ICoreAPI api) {
    base.OnLoaded(api);

    _smeltedCrucibles = MoltenMetal.SmeltedCrucibleStacks(api.World);
  }

  protected override void GetRotations(
    string orientation,
    out float rotX,
    out float rotY,
    out float rotZ
  ) {
    rotX = 0;
    rotY = 0;
    rotZ = 0;

    switch (orientation) {
      case "n":
        rotY = 180;
        break;
      case "s":
        rotY = 0;
        break;
      case "w":
        rotY = 90;
        break;
      case "e":
        rotY = 270;
        break;
      default:
        base.GetRotations(orientation, out rotX, out rotY, out rotZ);
        break;
    }
  }

  public override WorldInteraction[] GetPlacedBlockInteractionHelp(
    IWorldAccessor world,
    BlockSelection selection,
    IPlayer forPlayer
  ) {
    var baseHelp =
      base.GetPlacedBlockInteractionHelp(world, selection, forPlayer) ?? [];

    // Only advertise pouring while the network here can still take metal.
    if (
      world.BlockAccessor.GetBlockEntity(selection.Position)
        is not BlockEntityMoltenCanalStart be
      || !be.CanReceiveAny
    )
      return baseHelp;

    return
    [
      .. baseHelp,
      new WorldInteraction
      {
        ActionLangCode = "iiex:blockhelp-canalstart-pour",
        MouseButton = EnumMouseButton.Right,
        Itemstacks = _smeltedCrucibles,
      },
    ];
  }
}
