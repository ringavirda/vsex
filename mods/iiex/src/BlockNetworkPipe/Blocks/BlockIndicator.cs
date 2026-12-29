using System.Linq;
using ExpandedLib.Assembling;
using ExpandedLib.Blocks;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.Helpers;
using ExpandedLib.Industry.Pipes;
using ExpandedLib.Registries;
using IronIndustryExpanded.BlockNetworkPipe.BlockEntities;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.BlockNetworkPipe.Blocks;

/// <summary>Pipe indicator: a pipe cell carrying a pressure gauge, a thermometer and the gauge's cock, each its own control.</summary>
[BlockRegister]
public partial class BlockIndicator
  : BlockPipe,
    IHandAssemblyPart,
    IClickPipelineHost {
  private readonly ClickPipeline clicks = new ClickPipeline().Controls(
    new ControlRouter().Verb("cock", held => held == null, TurnCock)
  );

  /// <inheritdoc/>
  public ClickPipeline Clicks => clicks;

  /// <summary>An indicator is a pipe cell that bursts like a plain one.</summary>
  public override bool CanBurst => true;

  /// <summary>The cock turns with an empty hand; a click on the body or an instrument takes no indicator verb.</summary>
  public override bool OnBlockInteractStart(
    IWorldAccessor world,
    IPlayer byPlayer,
    BlockSelection blockSel
  ) => Clicks.Run(world, byPlayer, blockSel, null);

  /// <summary>Refuses the turn that stands the gauge down, <c>d</c>, over a cell that is neither air nor replaceable by the indicator; the gauge reaches into that cell.</summary>
  public bool Allows(
    IWorldAccessor world,
    BlockPos pos,
    Block candidate,
    out string? failureCode
  ) {
    bool clear =
      candidate.Variant["turn"] != "d"
      || world.BlockAccessor.GetBlock(pos.DownCopy()).IsReplacableBy(candidate);
    failureCode = clear ? null : "iiex-indicator-noroom";
    return clear;
  }

  /// <summary>Always drops the indicator of the fallback orientation at its first turn.</summary>
  public override ItemStack[] GetDrops(
    IWorldAccessor world,
    BlockPos pos,
    IPlayer? byPlayer,
    float dropQuantityMultiplier = 1f
  ) => [FirstTurn(world)];

  /// <summary>The indicator of the fallback orientation at its first turn.</summary>
  public override ItemStack OnPickBlock(IWorldAccessor world, BlockPos pos) =>
    FirstTurn(world);

  // The definitions are another class's, so the orientations read off the loaded blocks are only those that
  // take this block's turn.
  protected override string GetFallbackOrientation(string? type) => "ns";

  private ItemStack FirstTurn(IWorldAccessor world) =>
    new(
      world.GetBlock(
        this.WithVariants(
          ["orientation", "turn"],
          [GetFallbackOrientation(Type), "u"]
        )
      ) ?? this
    );

  /// <summary>The 3D rotation of <paramref name="orientation"/> with the gauge turned to <paramref name="turn"/>.</summary>
  protected override void GetTurnedRotations(
    string orientation,
    string? turn,
    out float rotX,
    out float rotY,
    out float rotZ
  ) {
    GetRotations(orientation, out rotX, out rotY, out rotZ);
    if (turn == null)
      return;
    int angle = PipeTurns.Angle((int)rotX, (int)rotY, new Vec3i(0, 1, 0), turn);
    if (angle >= 0)
      rotZ = angle;
  }

  private static ClickAnswer TurnCock(StructureClick context) {
    IWorldAccessor world = context.World;
    BlockPos pos = context.PrincipalSelection.Position;
    if (world.BlockAccessor.GetBlockEntity(pos) is not BlockEntityIndicator be)
      return ClickAnswer.Pass;

    ControlPress.Take(context.Player, pos);
    if (world.Side == EnumAppSide.Server) {
      be.TurnCock();
      ExSounds.PlayAt(world, pos, ExSounds.ToggleSwitch);
    }
    return ClickAnswer.Taken;
  }

  public override WorldInteraction[] GetPlacedBlockInteractionHelp(
    IWorldAccessor world,
    BlockSelection selection,
    IPlayer forPlayer
  ) {
    WorldInteraction[] baseHelp =
      base.GetPlacedBlockInteractionHelp(world, selection, forPlayer) ?? [];
    ControlHit hit = ControlHit.Of(
      this,
      world.BlockAccessor.GetBlockEntity(selection.Position),
      selection
    );
    if (!hit.Ids.Contains("cock"))
      return baseHelp;

    return baseHelp
      .Append(
        new WorldInteraction {
          ActionLangCode = "iiex:blockhelp-indicator-cock",
          MouseButton = EnumMouseButton.Right,
        }
      )
      .ToArray();
  }
}
