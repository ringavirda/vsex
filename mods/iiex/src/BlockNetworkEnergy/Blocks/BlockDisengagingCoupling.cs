using System.Collections.Generic;
using System.Linq;
using ExpandedLib;
using ExpandedLib.Blocks;
using ExpandedLib.Definitions;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.Helpers;
using ExpandedLib.Networks;
using ExpandedLib.Registries;
using ExpandedLib.Structures;
using IronIndustryExpanded.BlockNetworkEnergy.BlockEntities;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.BlockNetworkEnergy.Blocks;

/// <summary>
/// The disengaging coupling: one cell on a main "mpshaft" run that locks its faces, lets the driven face overrun and is
/// thrown out by its lever. It is placed in the drawn hand and takes the mirror once, when the line first carries its
/// claws the other way; the hand is never re-taken, and either breaks into the drawn hand.
/// </summary>
[BlockRegister]
public partial class BlockDisengagingCoupling
  : BlockFilledMegastructure,
    IExBlockDefProvider,
    INetworkMember,
    IClickPipelineHost,
    IUndrawnElements {
  /// <inheritdoc/>
  public IReadOnlyList<string> Undrawn(IWorldAccessor world) =>
    HiddenLips(this);

  /// <summary>The <c>hand</c> variant of the drawn coupling.</summary>
  public const string DrawnHand = "drawn";

  /// <summary>The <c>hand</c> variant of the mirrored coupling, whose lever and fork stand on the other side of the shaft.</summary>
  public const string MirrorHand = "mirror";

  /// <summary>The coupling blocktype: <c>side</c> (the four horizontal orientations) with the driver face at the north of a north-facing one, and <c>hand</c> (<c>drawn</c> or <c>mirror</c>).</summary>
  public static IEnumerable<ExBlockDef> Definitions(string domain) {
    ExBlockDef def = ExBlockDef
      .Create(domain, "mpenergy", "mpenergy/disengagingcoupling")
      .HiddenInHand()
      .Class<BlockDisengagingCoupling>()
      .EntityClass<BlockEntityDisengagingCoupling>()
      .Material(EnumBlockMaterial.Metal)
      .MetalSounds()
      .MiningTier(0)
      .Resistance(4.5f)
      .MaxStackSize(1)
      .Behavior("ExOrientable")
      .Behavior("BlockEntityInteract")
      .VariantGroup("type", "disengagingcoupling")
      .SideVariant()
      .VariantGroup("hand", DrawnHand, MirrorHand)
      .CreativeCommon($"*-n-{DrawnHand}")
      .LayoutByType($"*-{DrawnHand}", "iiex:mpenergy/disengagingcoupling")
      .LayoutByType(
        $"*-{MirrorHand}",
        "iiex:mpenergy/disengagingcoupling-mirror"
      )
      .SideSolid(false)
      .LightAbsorption(0)
      .SideOpaque(false);
    foreach (string side in ExOrientations.Face.Tokens) {
      def.ShapeByType(
        $"*-{side}-{DrawnHand}",
        "iiex:mpenergy/disengagingcoupling",
        rotateY: ExOrientation.AngleFromSide(side)
      );
      def.ShapeByType(
        $"*-{side}-{MirrorHand}",
        "iiex:mpenergy/disengagingcoupling-mirror",
        rotateY: ExOrientation.AngleFromSide(side)
      );
    }
    return [def];
  }

  /// <summary>The held coupling draws the variant it places.</summary>
  public override bool PreviewsPlacedShape => true;

  /// <summary>The drawn hand, whichever hand was broken.</summary>
  public override ItemStack[] GetDrops(
    IWorldAccessor world,
    BlockPos pos,
    IPlayer byPlayer,
    float dropQuantityMultiplier = 1f
  ) => [DrawnStack(world)];

  /// <summary>The drawn hand, whichever hand was picked.</summary>
  public override ItemStack OnPickBlock(IWorldAccessor world, BlockPos pos) =>
    DrawnStack(world);

  /// <summary>The placed coupling's own name, not that of the drawn stack <see cref="OnPickBlock"/> hands out.</summary>
  public override string GetPlacedBlockName(
    IWorldAccessor world,
    BlockPos pos
  ) => new ItemStack(this).GetName();

  private ItemStack DrawnStack(IWorldAccessor world) =>
    new(
      world.BlockAccessor.GetBlock(
        this.WithVariants(["side", "hand"], ["n", DrawnHand])
      ) ?? this
    );

  private readonly ClickPipeline clicks = new ClickPipeline().Controls(
    new ControlRouter().Verb("lever", held => held == null, Throw)
  );

  /// <summary>A click anywhere on the coupling with an empty hand throws it out or engages it; a held item takes no coupling verb.</summary>
  public ClickPipeline Clicks => clicks;

  private static ClickAnswer Throw(StructureClick context) {
    IWorldAccessor world = context.World;
    if (
      world.BlockAccessor.GetBlockEntity(context.PrincipalSelection.Position)
      is BlockEntityDisengagingCoupling be
    ) {
      ControlPress.Take(context.Player, context.PrincipalSelection.Position);
      if (world.Side == EnumAppSide.Server)
        be.ToggleThrown();
      ExSounds.PlayAt(
        world,
        context.PrincipalSelection.Position,
        ExSounds.Latch,
        context.Player
      );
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
    if (!hit.Ids.Contains("lever"))
      return baseHelp;
    return baseHelp
      .Append(
        new WorldInteraction {
          ActionLangCode = "iiex:blockhelp-disengagingcoupling-throw",
          MouseButton = EnumMouseButton.Right,
        }
      )
      .ToArray();
  }

  /// <summary>The face of the cell one <paramref name="step"/> along the run axis: +1 south of the north-facing coupling, -1 north.</summary>
  internal BlockFacing PortFace(BlockPos pos, int step) {
    BlockPos beside = ExOrientation.GlobalPos(pos, 0, 0, step, StructureAngle);
    return BlockFacing.FromVector(beside.X - pos.X, 0, beside.Z - pos.Z);
  }

  /// <summary>The lip group each port of <paramref name="block"/> hides: one half of the keyed lip per port, the half
  /// <see cref="ShaftEnds.Lip"/> leaves to the shaft cell joined there.</summary>
  /// <param name="block">A coupling blocktype of either hand, read for its shape rotation.</param>
  /// <returns>The names of the north and south ports' hidden groups, <c>CouplingNLip*</c> and <c>CouplingSLip*</c>.</returns>
  internal static string[] HiddenLips(Block block) {
    BlockFacing south = ShaftEnds.NorthFace(block);
    return
    [
      "CouplingN" + ShaftEnds.Other(ShaftEnds.Lip(south.Opposite)),
      "CouplingS" + ShaftEnds.Other(ShaftEnds.Lip(south)),
    ];
  }

  string INetworkMember.NetworkType => "mpshaft";

  bool INetworkMember.HasConnectorAt(
    IBlockAccessor world,
    BlockPos pos,
    BlockFacing face
  ) => face == PortFace(pos, 1) || face == PortFace(pos, -1);

  IReadOnlyList<byte> INetworkMember.Slots(
    IBlockAccessor world,
    BlockPos pos
  ) => [NodeKey.PortBase, (byte)(NodeKey.PortBase + 1)];

  IEnumerable<NodeCrossing> INetworkMember.Crossings(
    IBlockAccessor world,
    NodeKey key
  ) {
    yield return new NodeCrossing(
      PortFace(key.Pos, key.Slot == NodeKey.PortBase ? -1 : 1)
    );
  }
}
