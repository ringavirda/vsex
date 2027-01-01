using System.Collections.Generic;
using ExpandedLib.Assembling;
using ExpandedLib.Blocks;
using ExpandedLib.Definitions;
using ExpandedLib.Networks;
using ExpandedLib.Registries;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;
using Vintagestory.GameContent.Mechanics;

namespace ExpandedLib.Structures;

/// <summary>
/// Invisible, solid placeholder that fills the grid cells a mega-block visually occupies. Renders
/// nothing but reroutes every player-facing operation to the principal controller block.
/// </summary>
[BlockRegister]
public partial class BlockStructureFiller
  : Block,
    INetworkConnector,
    IMechanicalPowerBlock,
    ICustomSelectionBoxRender,
    IExBlockDefProvider {
  #region Code-first definition

  /// <summary>The structure-filler blocktype: invisible, solid, hidden from the handbook, no drops.</summary>
  public static IEnumerable<ExBlockDef> Definitions(string domain) =>
    [
      ExBlockDef
        .Create(domain, "structurefiller")
        .Class<BlockStructureFiller>()
        .EntityClass<BlockEntityStructureFiller>()
        .HandbookExclude()
        .Material(EnumBlockMaterial.Metal)
        .Shape("exlib:block/empty")
        .DrawType("json")
        .SideSolid(true)
        .SideOpaque(false)
        .LightAbsorption(0)
        .Replaceable(500)
        .Resistance(45.0f)
        .NoDrops()
        .SingleCollisionBox(0f, 0f, 0f, 1f, 1f, 1f)
        .SingleSelectionBox(0f, 0f, 0f, 1f, 1f, 1f),
    ];

  #endregion

  public override void OnLoaded(ICoreAPI api) {
    base.OnLoaded(api);
    // A principal's tinted faces cut to this cell take the cell's temperature and rainfall.
    LoadColorMapAnyway = true;
  }

  // Players whose current hold began as a held-art click this filler swallowed; the principal never saw it.
  private readonly HashSet<string> _swallowed = [];

  public BlockStructureFiller() => PlacedPriorityInteract = true;

  // A plain filler is inert (type ""); a principal can turn one cell into a fixed port via its BE.
  public string NetworkType => "";

  public bool HasConnectorAt(BlockFacing face) => false;

  public string NetworkTypeAt(IBlockAccessor world, BlockPos pos) =>
    world.GetBlockEntity(pos) is BlockEntityStructureFiller be
      ? be.PortNetworkType ?? ""
      : "";

  public bool HasConnectorAt(
    IBlockAccessor world,
    BlockPos pos,
    BlockFacing face
  ) =>
    world.GetBlockEntity(pos) is BlockEntityStructureFiller be
    && PortsOn(be.PortFace, face);

  /// <summary>Whether a cell whose passive port is <paramref name="portFace"/> exposes a connector on
  /// <paramref name="face"/>.</summary>
  /// <param name="portFace">The cell's port face as a single world-frame letter; null for no port.</param>
  internal static bool PortsOn(string? portFace, BlockFacing face) =>
    portFace == face.Code[0].ToString();

  /// <summary>Whether the hosted behaviour <paramref name="hosted"/> couples a mechanical-power axle on
  /// <paramref name="face"/>: its connector face, and the opposite face unless its properties set
  /// <c>through: false</c>.</summary>
  internal static bool CouplesMechPowerOn(
    FillerBehavior hosted,
    BlockFacing face
  ) =>
    hosted.ConnectorFace != null
    && (
      hosted.ConnectorFace == face
      || (
        hosted.ConnectorFace.Opposite == face
        && (hosted.Properties?["through"].AsBool(true) ?? true)
      )
    );

  // A footprint cell becomes a mechanical-power intake when its fillerOffsets entry hosts an MP behaviour.
  private static BEBehaviorMPBase? MpBehaviorAt(
    IBlockAccessor world,
    BlockPos pos
  ) => world.GetBlockEntity(pos)?.GetBehavior<BEBehaviorMPBase>();

  public bool HasMechPowerConnectorAt(
    IWorldAccessor world,
    BlockPos pos,
    BlockFacing face,
    BlockMPBase forBlock
  ) {
    // Vanilla's axle asks from its own neighbour-change handler with its own position, not the asked block's.
    BlockPos cell =
      world.BlockAccessor.GetBlock(pos).Id == BlockId
        ? pos
        : pos.AddCopy(face.Opposite);
    if (
      world.BlockAccessor.GetBlockEntity(cell)
        is not BlockEntityStructureFiller be
      || be.GetBehavior<BEBehaviorMPBase>() == null
      || be.HostedBehaviors == null
    )
      return false;
    foreach (FillerBehavior b in be.HostedBehaviors)
      if (CouplesMechPowerOn(b, face))
        return true;
    return false;
  }

  public void DidConnectAt(
    IWorldAccessor world,
    BlockPos pos,
    BlockFacing face
  ) { }

  /// <summary>The MP network of the hosted port behaviour at this cell, or null when the cell hosts none.</summary>
  public MechanicalNetwork? GetNetwork(IWorldAccessor world, BlockPos pos) =>
    MpBehaviorAt(world.BlockAccessor, pos)?.Network;

  // Not an attachment surface by default; a cell opts back in via its fillerOffsets "allowAttach" flag or "attachFaces" letters,
  // and then only on a face its collision boxes cover whole.
  public override bool CanAttachBlockAt(
    IBlockAccessor blockAccessor,
    Block block,
    BlockPos pos,
    BlockFacing blockFace,
    Cuboidi? attachmentArea = null
  ) {
    if (
      blockAccessor.GetBlockEntity(pos) is BlockEntityStructureFiller be
      && be.AttachesAt(blockFace)
    )
      return FillerFaces.Covers(
          GetCollisionBoxes(blockAccessor, pos),
          blockFace
        )
        && base.CanAttachBlockAt(
          blockAccessor,
          block,
          pos,
          blockFace,
          attachmentArea
        );
    return false;
  }

  // A face is solid where the cell's collision boxes cover it whole; the static SideSolid stays true on every face.
  public override bool SideIsSolid(BlockPos pos, int faceIndex) =>
    api?.World.BlockAccessor is { } accessor
      ? SideIsSolid(accessor, pos, faceIndex)
      : base.SideIsSolid(pos, faceIndex);

  public override bool SideIsSolid(
    IBlockAccessor blockAccess,
    BlockPos pos,
    int faceIndex
  ) => FillerFaces.Solid(blockAccess, pos, BlockFacing.ALLFACES[faceIndex]);

  // A cell answers from its row on the principal's definition; a row-less cell or an orphan falls back
  // to the boxes saved on the BE (selected as their bounds), then to the definition's box.
  public override Cuboidf[] GetCollisionBoxes(
    IBlockAccessor blockAccessor,
    BlockPos pos
  ) {
    var be = blockAccessor.GetBlockEntity(pos) as BlockEntityStructureFiller;
    if (ControlBoxes.TryFiller(blockAccessor, pos, be, out var composed))
      return composed.Collision;
    return SavedBoxes(blockAccessor, be)
      ?? base.GetCollisionBoxes(blockAccessor, pos);
  }

  // Null for the definition's box. An empty list counts only while a principal stands: an orphan stays breakable.
  private static Cuboidf[]? SavedBoxes(
    IBlockAccessor accessor,
    BlockEntityStructureFiller? be
  ) =>
    be?.CollisionBoxes is { } boxes
    && (
      boxes.Length > 0
      || be.Principal is { } principal
        && accessor.GetBlock(principal) is IFillerHost
    )
      ? boxes
      : null;

  public override Cuboidf[] GetParticleCollisionBoxes(
    IBlockAccessor blockAccessor,
    BlockPos pos
  ) =>
    ControlBoxes.TryFillerParticles(
      blockAccessor,
      pos,
      blockAccessor.GetBlockEntity(pos) as BlockEntityStructureFiller,
      out var boxes
    )
      ? boxes
      : ParticleCollisionBoxes ?? GetCollisionBoxes(blockAccessor, pos);

  public override Cuboidf[] GetSelectionBoxes(
    IBlockAccessor blockAccessor,
    BlockPos pos
  ) {
    var be = blockAccessor.GetBlockEntity(pos) as BlockEntityStructureFiller;
    if (ControlBoxes.TryFiller(blockAccessor, pos, be, out var composed))
      return composed.Selection;
    if (SavedBoxes(blockAccessor, be) is not { } boxes)
      return base.GetSelectionBoxes(blockAccessor, pos);
    return
      be!.Principal is { } principal
      && blockAccessor.GetBlockEntity(principal) is ICellSelection answers
      ? answers.SelectionAt(pos) ?? ControlBoxes.BodyBox(boxes)
      : ControlBoxes.BodyBox(boxes);
  }

  /// <summary>Inherits the principal's interaction sounds so the invisible footprint is not silent.</summary>
  public override BlockSounds GetSounds(
    IBlockAccessor blockAccessor,
    BlockSelection blockSel,
    ItemStack? stack = null
  ) {
    if (
      blockSel?.Position != null
      && blockAccessor.GetBlockEntity(blockSel.Position)
        is BlockEntityStructureFiller be
      && be.Principal != null
    ) {
      Block principal = blockAccessor.GetBlock(be.Principal);
      if (principal.Id != 0 && principal is not BlockStructureFiller)
        return principal.GetSounds(blockAccessor, blockSel, stack);
    }
    return base.GetSounds(blockAccessor, blockSel, stack);
  }

  /// <summary>The time a break of this cell starts from: the principal's own resistance, so every cell of
  /// a structure breaks as long as its principal does. Falls back to this block's resistance when the
  /// cell has no filler entity, no principal, or a principal that is gone.</summary>
  /// <param name="blockAccessor">Accessor the cell and its principal are read through.</param>
  /// <param name="pos">Position of the filler cell.</param>
  /// <returns>The principal block's resistance read at the principal's position, or this block's
  /// resistance on fallback.</returns>
  public override float GetResistance(
    IBlockAccessor blockAccessor,
    BlockPos pos
  ) {
    if (
      blockAccessor.GetBlockEntity(pos) is BlockEntityStructureFiller {
        Principal: { } pp
      }
    ) {
      Block principal = blockAccessor.GetBlock(pp);
      if (principal.Id != 0 && principal is not BlockStructureFiller)
        return principal.GetResistance(blockAccessor, pp);
    }
    return base.GetResistance(blockAccessor, pos);
  }

  /// <summary>The light this cell emits: the answer of a principal that implements
  /// <see cref="IFillerLightSource"/>, otherwise this block's own light.</summary>
  /// <param name="blockAccessor">Accessor the cell and its principal are read through.</param>
  /// <param name="pos">Position of the filler cell; null for an inventory or item render, which has no
  /// principal and gets the base light.</param>
  /// <param name="stack">The item stack being lit, or null.</param>
  /// <returns>The principal's HSV for this cell, or the base HSV when there is no position, no
  /// principal or a principal without the contract.</returns>
  public override byte[] GetLightHsv(
    IBlockAccessor blockAccessor,
    BlockPos? pos,
    ItemStack? stack = null
  ) {
    if (
      pos != null
      && blockAccessor.GetBlockEntity(pos)
        is BlockEntityStructureFiller { Principal: { } pp }
      && blockAccessor.GetBlock(pp) is { Id: not 0 } pb
      && pb is IFillerLightSource source
    )
      return source.GetFillerLightHsv(blockAccessor, pp, pos, stack);
    return base.GetLightHsv(blockAccessor, pos, stack);
  }

  /// <summary>Whether <paramref name="block"/> may be placed in <paramref name="cell"/>: the block there is
  /// replaceable by it, or is a filler whose principal takes it through <see cref="IFillerReplaceTarget"/>.</summary>
  /// <param name="accessor">The accessor the cell and its principal are read through.</param>
  /// <param name="cell">The cell the block would fill.</param>
  /// <param name="block">The block that would stand there.</param>
  public static bool ReplaceableBy(
    IBlockAccessor accessor,
    BlockPos cell,
    Block block
  ) {
    Block existing = accessor.GetBlock(cell);
    if (existing.IsReplacableBy(block))
      return true;
    return existing is BlockStructureFiller
      && accessor.GetBlockEntity(cell)
        is BlockEntityStructureFiller { Principal: { } owner }
      && accessor.GetBlock(owner) is IFillerReplaceTarget target
      && target.TakesReplacement(accessor, owner, cell, block);
  }

  /// <summary>Resolves the principal position and block; false when orphaned. A cell whose principal's position holds
  /// another filler is an orphan: following it could lead back to this cell.</summary>
  internal bool TryGetPrincipal(
    IWorldAccessor world,
    BlockPos pos,
    out BlockPos principalPos,
    out Block principalBlock
  ) {
    principalPos = null!;
    principalBlock = null!;
    if (
      world.BlockAccessor.GetBlockEntity(pos)
        is not BlockEntityStructureFiller be
      || be.Principal == null
    )
      return false;

    principalPos = be.Principal;
    principalBlock = world.BlockAccessor.GetBlock(principalPos);
    return principalBlock.Id != 0 && principalBlock is not BlockStructureFiller;
  }

  /// <summary>Whether the block at <paramref name="cell"/>, or the principal of the filler there, takes the
  /// player's held stack at that cell through <see cref="IFillerInteractionTarget.TakesHeldBlock"/> or as a
  /// block its next construction stage takes.</summary>
  /// <param name="world">World the cell is in.</param>
  /// <param name="player">Player holding the stack.</param>
  /// <param name="cell">Position of the cell the player aims at.</param>
  /// <returns>False when the cell holds no filler, target block or construction that takes the stack.</returns>
  internal static bool TakesHeld(
    IWorldAccessor world,
    IPlayer player,
    BlockPos cell
  ) {
    Block block = world.BlockAccessor.GetBlock(cell);
    if (
      block is BlockStructureFiller filler
      && filler.TryGetPrincipal(
        world,
        cell,
        out BlockPos principalPos,
        out Block principal
      )
    )
      return (
          principal is IFillerInteractionTarget target
          && target.TakesHeldBlock(world, player, cell)
        ) || ConstructionTakesHeld(world, player, principalPos);
    return (
        block is IFillerInteractionTarget own
        && own.TakesHeldBlock(world, player, cell)
      ) || ConstructionTakesHeld(world, player, cell);
  }

  /// <summary>Whether the block at the selection, or the principal of the filler there, has a use for a plain
  /// click (<see cref="IFillerInteractionTarget.UsesPlainClick"/>).</summary>
  /// <param name="world">World the cell is in.</param>
  /// <param name="player">The clicking player.</param>
  /// <param name="selection">The block aimed at.</param>
  /// <returns>False when the cell holds neither a target block nor a filler of one.</returns>
  internal static bool UsesPlainClick(
    IWorldAccessor world,
    IPlayer player,
    BlockSelection selection
  ) {
    BlockPos cell = selection.Position;
    Block block = world.BlockAccessor.GetBlock(cell);
    if (block is not BlockStructureFiller filler)
      return block is IFillerInteractionTarget own
        && own.UsesPlainClick(world, player, selection, cell);
    return filler.TryGetPrincipal(
        world,
        cell,
        out BlockPos principalPos,
        out Block principal
      )
      && principal is IFillerInteractionTarget target
      && target.UsesPlainClick(
        world,
        player,
        Repoint(selection, principalPos),
        cell
      );
  }

  /// <summary>The pose the host of the cell aimed at gives the held block through
  /// <see cref="IFillerInteractionTarget.ParkedPose"/>.</summary>
  /// <param name="world">World the cell is in.</param>
  /// <param name="player">Player holding the stack.</param>
  /// <param name="aimed">The selection the player looks at.</param>
  /// <returns>The pose with its refusal. Null when the cell holds neither a filler with a resolvable principal nor a target block, or the
  /// host gives no pose.</returns>
  internal static (Block Placed, BlockPos Cell, string? Refusal)? ParkedPoseAt(
    IWorldAccessor world,
    IPlayer player,
    BlockSelection aimed
  ) {
    Block block = world.BlockAccessor.GetBlock(aimed.Position);
    if (
      block is BlockStructureFiller filler
      && filler.TryGetPrincipal(
        world,
        aimed.Position,
        out _,
        out Block principal
      )
    )
      block = principal;
    return block is IFillerInteractionTarget target
      ? target.ParkedPose(world, player, aimed)
      : null;
  }

  // A crucible over a sink, or a held megablock that pours on this aim.
  private static bool PoursInto(
    IWorldAccessor world,
    IPlayer player,
    BlockSelection aim,
    Block? held,
    BlockPos principalPos
  ) =>
    held is BlockSmeltedContainer
      ? world.BlockAccessor.GetBlockEntity(principalPos) is ILiquidMetalSink
      : held is IMegablockFootprint footprint
        && footprint.PoursOn(world, player, aim);

  /// <summary>Whether the principal at <paramref name="principalPos"/> is a construction whose next stage
  /// takes the player's held block.</summary>
  private static bool ConstructionTakesHeld(
    IWorldAccessor world,
    IPlayer player,
    BlockPos principalPos
  ) =>
    player.InventoryManager?.ActiveHotbarSlot?.Itemstack
      is { Block: not null } held
    && world
      .BlockAccessor.GetBlockEntity(principalPos)
      ?.GetBehavior<ExRightClickConstructable>()
      is { } construction
    && construction.NextStageTakesBlock(held);

  private static BlockSelection Repoint(
    BlockSelection sel,
    BlockPos principalPos
  ) {
    BlockSelection clone = sel.Clone();
    clone.Position = principalPos;
    return clone;
  }

  /// <summary>Whether Ctrl is held with an art-pigment item in the active hand.</summary>
  internal static bool HoldsArtPigment(IPlayer player) =>
    player.Entity?.Controls.CtrlKey == true
    && player.InventoryManager?.ActiveHotbarSlot?.Itemstack?.Collectible?.GetCollectibleBehavior<CollectibleBehaviorArtPigment>(
      true
    ) != null;

  /// <summary>Hands a click to the principal first, sneak included. A click the principal does not take
  /// goes on to the engine's placement or the held item, except Ctrl with an art-pigment item held
  /// (charcoal, stone, ore, nugget, decal can) on a face that takes no attachment, which is swallowed so
  /// the cell gets no decor. A held hand-assembled part is handed on like an item.</summary>
  public override bool OnBlockInteractStart(
    IWorldAccessor world,
    IPlayer byPlayer,
    BlockSelection blockSel
  ) {
    _swallowed.Remove(byPlayer.PlayerUID);
    ControlPress.End(byPlayer);
    // A held placeable block skips the forward, except a liquid container, a flame, a hand-assembled part,
    // what the principal takes (TakesHeldBlock, its next stage) and a turned megablock left to the outline.
    ItemStack? held = byPlayer.InventoryManager?.ActiveHotbarSlot?.Itemstack;
    bool placingBlock =
      held?.Block != null && held.Collectible is not BlockLiquidContainerBase;
    bool hasPrincipal = TryGetPrincipal(
      world,
      blockSel.Position,
      out var pp,
      out var pb
    );
    if (
      hasPrincipal
      && Protection.RefusesClaim(world, byPlayer, EnumBlockAccessFlags.Use, pp)
    ) {
      _swallowed.Add(byPlayer.PlayerUID);
      return true;
    }
    bool forwards =
      !placingBlock
      || held?.Block?.HasBehavior<BlockBehaviorCanIgnite>() == true
      || (
        hasPrincipal
        && pb is IFillerInteractionTarget taker
        && taker.TakesHeldBlock(world, byPlayer, blockSel.Position)
      )
      || (hasPrincipal && ConstructionTakesHeld(world, byPlayer, pp))
      || (held?.Block is { } part && HandAssemblySpec.Of(part) != null)
      || (
        held?.Block is { } machine
        && MegablockPlacing.LeavesToOutline(world, byPlayer, blockSel)
        && MegablockStands.Of(world, machine, blockSel.Position).Count > 0
      );

    // Pipeline hosts and cell-aware principals also get the clicked cell.
    if (forwards && hasPrincipal) {
      BlockSelection psel = Repoint(blockSel, pp);
      bool handled = pb switch {
        IClickPipelineHost host => host.Clicks.Run(
          world,
          byPlayer,
          psel,
          blockSel.Position
        ),
        IFillerInteractionTarget target => target.OnFillerInteractStart(
          world,
          byPlayer,
          psel,
          blockSel.Position
        ),
        _ => pb.OnBlockInteractStart(world, byPlayer, psel),
      };
      if (handled) {
        ControlPress.Begun(byPlayer, blockSel.Position);
        return true;
      }
    }

    // A vessel pouring into the principal acts through any of its cells.
    if (hasPrincipal && PoursInto(world, byPlayer, blockSel, held?.Block, pp))
      return false;

    // Unhandled, attach face: let the engine do its normal placement.
    if (
      world.BlockAccessor.GetBlockEntity(blockSel.Position)
        is BlockEntityStructureFiller be
      && be.AttachesAt(blockSel.Face)
    )
      return false;

    // A face the principal's structure takes the held block on, whatever the cell attaches.
    if (
      hasPrincipal
      && held?.Block != null
      && pb is IFillerInteractionTarget attacher
      && attacher.AttachesHeldBlock(
        world,
        held.Block,
        pp,
        blockSel.Position,
        blockSel.Face
      )
    )
      return false;

    // Unhandled, non-buildable cell: swallow the click, unless the engine places the held block next (sneak),
    // the principal's fire answers a held flame, or the click turns the held block.
    if (placingBlock)
      return Swallows(this, world, byPlayer, held!.Block, blockSel);

    if (HoldsArtPigment(byPlayer)) {
      _swallowed.Add(byPlayer.PlayerUID);
      return true;
    }

    return base.OnBlockInteractStart(world, byPlayer, blockSel);
  }

  /// <summary>Whether a click with a held block on a face that takes none ends there: not with sneak, not where the
  /// fire of <paramref name="clicked"/> answers a held flame, nor where the click turns the held block.</summary>
  internal static bool Swallows(
    Block clicked,
    IWorldAccessor world,
    IPlayer byPlayer,
    Block held,
    BlockSelection blockSel
  ) =>
    !byPlayer.Entity.Controls.ShiftKey
    && !FireAnswers(clicked, world, byPlayer, held, blockSel.Position)
    && !MegablockStandControl.Chooses(world, byPlayer, blockSel);

  // Whether the held flame's ignite here lights or is refused. The server must not ask: OnTryIgniteBlock may light
  // or refuse there, and it gets this click only where the client's answer kept it from the flame.
  private static bool FireAnswers(
    Block clicked,
    IWorldAccessor world,
    IPlayer byPlayer,
    Block held,
    BlockPos pos
  ) =>
    held.HasBehavior<BlockBehaviorCanIgnite>()
    && clicked.GetInterface<IIgnitable>(world, pos) is { } fire
    && (
      world.Side == EnumAppSide.Server
      || fire.OnTryIgniteBlock(byPlayer.Entity, pos, 0f)
        != EnumIgniteState.NotIgnitable
    );

  public override bool OnBlockInteractStep(
    float secondsUsed,
    IWorldAccessor world,
    IPlayer byPlayer,
    BlockSelection blockSel
  ) {
    if (_swallowed.Contains(byPlayer.PlayerUID))
      return false;
    if (!TryGetPrincipal(world, blockSel.Position, out var pp, out var pb))
      return base.OnBlockInteractStep(secondsUsed, world, byPlayer, blockSel);
    if (ControlPress.Holds(byPlayer, pp))
      return true;
    BlockSelection psel = Repoint(blockSel, pp);
    return pb is IFillerInteractionTarget target
      ? target.OnFillerInteractStep(
        secondsUsed,
        world,
        byPlayer,
        psel,
        blockSel.Position
      )
      : pb.OnBlockInteractStep(secondsUsed, world, byPlayer, psel);
  }

  public override void OnBlockInteractStop(
    float secondsUsed,
    IWorldAccessor world,
    IPlayer byPlayer,
    BlockSelection blockSel
  ) {
    if (_swallowed.Remove(byPlayer.PlayerUID))
      return;
    ControlPress.End(byPlayer);
    if (!TryGetPrincipal(world, blockSel.Position, out var pp, out var pb)) {
      base.OnBlockInteractStop(secondsUsed, world, byPlayer, blockSel);
      return;
    }
    BlockSelection psel = Repoint(blockSel, pp);
    if (pb is IFillerInteractionTarget target)
      target.OnFillerInteractStop(
        secondsUsed,
        world,
        byPlayer,
        psel,
        blockSel.Position
      );
    else
      pb.OnBlockInteractStop(secondsUsed, world, byPlayer, psel);
  }

  /// <summary>Ends or relatches a hold begun on this cell. A press spent through <see cref="ControlPress"/> whose
  /// aim stays on the principal's cells is refused (false), and so is a hold on a moving control that
  /// <see cref="ControlHold.Relatch"/> keeps; any other cancel goes to the principal's
  /// <c>OnBlockInteractCancel</c> with the selection repointed at it, and to the base for an orphaned cell.</summary>
  public override bool OnBlockInteractCancel(
    float secondsUsed,
    IWorldAccessor world,
    IPlayer byPlayer,
    BlockSelection blockSel,
    EnumItemUseCancelReason cancelReason
  ) {
    if (_swallowed.Remove(byPlayer.PlayerUID))
      return true;
    if (!TryGetPrincipal(world, blockSel.Position, out var pp, out var pb))
      return base.OnBlockInteractCancel(
        secondsUsed,
        world,
        byPlayer,
        blockSel,
        cancelReason
      );
    if (
      ControlPress.Relatch(world, byPlayer, pp, blockSel.Position, cancelReason)
    )
      return false;
    if (ControlHold.Relatch(pb, world, byPlayer, pp, blockSel, cancelReason))
      return false;
    return pb.OnBlockInteractCancel(
      secondsUsed,
      world,
      byPlayer,
      Repoint(blockSel, pp),
      cancelReason
    );
  }

  /// <summary>Answers a wrench (<see cref="IWrenchOrientable"/>), a flame (<see cref="IIgnitable"/>) and
  /// a bellows (<see cref="IBellowsAirReceiver"/>) with the principal's, null for an orphaned
  /// cell or a principal without it. Wrench and flame run at the principal's cell; the bellows
  /// receiver is the principal's own, called with the filler's position and the bellows' facing.</summary>
  public override T GetInterface<T>(IWorldAccessor world, BlockPos pos) {
    if (
      typeof(T) == typeof(IWrenchOrientable)
      && pos != null
      && TryGetPrincipal(world, pos, out var pp, out var pb)
      && pb.GetInterface<IWrenchOrientable>(world, pp) is { } principal
    )
      return (T)(object)new PrincipalWrench(principal, pp);
    if (
      typeof(T) == typeof(IIgnitable)
      && pos != null
      && TryGetPrincipal(world, pos, out pp, out pb)
      && pb.GetInterface<IIgnitable>(world, pp) is { } ignitable
    )
      return (T)(object)new PrincipalIgnitable(ignitable, pp);
    if (
      typeof(T) == typeof(IBellowsAirReceiver)
      && pos != null
      && TryGetPrincipal(world, pos, out pp, out pb)
      && pb.GetInterface<IBellowsAirReceiver>(world, pp) is { } receiver
    )
      return (T)receiver;
    return base.GetInterface<T>(world, pos);
  }

  /// <summary>Outlines the hit control whole through <see cref="ControlOutline"/>; a structure whose
  /// principal has no <c>controls</c> table is outlined as vanilla outlines the hit cell.</summary>
  public void RenderSelectionBoxes(
    BlockSelection blockSel,
    RenderBoxDelegate renderBoxHandler
  ) => ControlOutline.Render(this, api, blockSel, renderBoxHandler);

  private sealed class PrincipalWrench(
    IWrenchOrientable principal,
    BlockPos principalPos
  ) : IWrenchOrientable {
    public void Rotate(
      EntityAgent byEntity,
      BlockSelection blockSel,
      int dir
    ) => principal.Rotate(byEntity, Repoint(blockSel, principalPos), dir);
  }

  private sealed class PrincipalIgnitable(
    IIgnitable principal,
    BlockPos principalPos
  ) : IIgnitable {
    public EnumIgniteState OnTryIgniteBlock(
      EntityAgent byEntity,
      BlockPos pos,
      float secondsIgniting
    ) {
      IWorldAccessor world = byEntity.World;
      IPlayer? player = (byEntity as EntityPlayer)?.Player;
      if (
        Protection.Refusal(
          world,
          player,
          EnumBlockAccessFlags.Use,
          principalPos
        )
        is not { } refusal
      )
        return principal.OnTryIgniteBlock(
          byEntity,
          principalPos,
          secondsIgniting
        );
      // The hold asks every step, and the player is told once.
      if (secondsIgniting <= 0f)
        refusal.Tell(world, player!);
      return EnumIgniteState.NotIgnitablePreventDefault;
    }

    public void OnTryIgniteBlockOver(
      EntityAgent byEntity,
      BlockPos pos,
      float secondsIgniting,
      ref EnumHandling handling
    ) =>
      principal.OnTryIgniteBlockOver(
        byEntity,
        principalPos,
        secondsIgniting,
        ref handling
      );

    public EnumIgniteState OnTryIgniteStack(
      EntityAgent byEntity,
      BlockPos pos,
      ItemSlot slot,
      float secondsIgniting
    ) =>
      principal.OnTryIgniteStack(byEntity, principalPos, slot, secondsIgniting);
  }

  public override float OnGettingBroken(
    IPlayer player,
    BlockSelection blockSel,
    ItemSlot itemslot,
    float remainingResistance,
    float dt,
    int counter
  ) {
    IWorldAccessor world = player?.Entity?.World ?? api.World;
    if (!TryGetPrincipal(world, blockSel.Position, out var pp, out var pb))
      return base.OnGettingBroken(
        player,
        blockSel,
        itemslot,
        remainingResistance,
        dt,
        counter
      );
    return pb.OnGettingBroken(
      player,
      Repoint(blockSel, pp),
      itemslot,
      remainingResistance,
      dt,
      counter
    );
  }

  /// <summary>Breaks the structure through the principal's <c>OnBlockBroken</c>. Once that returns, the
  /// struck cell is cleared when the principal's block is gone from its cell and the cell still holds
  /// this principal's filler. A principal that keeps itself through its own break (a shovel dig that
  /// leaves the structure standing) keeps every filler, the struck one included. A cell the break
  /// handed to a filler of another principal is left as it is.</summary>
  /// <remarks>A player whom a land claim over the principal keeps from building breaks nothing.</remarks>
  public override void OnBlockBroken(
    IWorldAccessor world,
    BlockPos pos,
    IPlayer byPlayer,
    float dropQuantityMultiplier = 1f
  ) {
    if (!TryGetPrincipal(world, pos, out var pp, out var pb)) {
      base.OnBlockBroken(world, pos, byPlayer, dropQuantityMultiplier);
      return;
    }
    if (
      byPlayer != null
      && Protection.RefusesClaim(
        world,
        byPlayer,
        EnumBlockAccessFlags.BuildOrBreak,
        pp
      )
    ) {
      world.BlockAccessor.MarkBlockDirty(pos);
      return;
    }
    pb.OnBlockBroken(world, pp, byPlayer, dropQuantityMultiplier);

    if (
      world.BlockAccessor.GetBlock(pp).Id != pb.Id
      && world.BlockAccessor.GetBlock(pos).Id == BlockId
      && (
        world.BlockAccessor.GetBlockEntity(pos)
          is not BlockEntityStructureFiller { Principal: { } now }
        || now.Equals(pp)
      )
    )
      world.BlockAccessor.SetBlock(0, pos);
  }

  /// <summary>Server side, tells a principal that implements <see cref="IFillerNeighbourTarget"/> that a
  /// block next to this filler cell changed. Other principals and the client get nothing.</summary>
  public override void OnNeighbourBlockChange(
    IWorldAccessor world,
    BlockPos pos,
    BlockPos neibpos
  ) {
    base.OnNeighbourBlockChange(world, pos, neibpos);
    if (
      world.Side == EnumAppSide.Server
      && TryGetPrincipal(world, pos, out var pp, out var pb)
      && pb is IFillerNeighbourTarget target
    )
      target.OnFillerNeighbourChanged(world, pp, pos, neibpos);
  }

  public override ItemStack OnPickBlock(IWorldAccessor world, BlockPos pos) {
    if (!TryGetPrincipal(world, pos, out var pp, out var pb))
      return base.OnPickBlock(world, pos);
    return pb.OnPickBlock(world, pp);
  }

  // The principal owns all drops.
  public override ItemStack[] GetDrops(
    IWorldAccessor world,
    BlockPos pos,
    IPlayer byPlayer,
    float dropQuantityMultiplier = 1f
  ) => [];

  // The look-at info HUD shows the principal's text instead of the invisible filler's.
  public override string GetPlacedBlockInfo(
    IWorldAccessor world,
    BlockPos pos,
    IPlayer forPlayer
  ) {
    if (!TryGetPrincipal(world, pos, out var pp, out var pb))
      return base.GetPlacedBlockInfo(world, pos, forPlayer);
    return pb.GetPlacedBlockInfo(world, pp, forPlayer);
  }

  public override string GetPlacedBlockName(IWorldAccessor world, BlockPos pos) {
    if (!TryGetPrincipal(world, pos, out var pp, out var pb))
      return base.GetPlacedBlockName(world, pos);
    return pb.GetPlacedBlockName(world, pp);
  }

  public override WorldInteraction[] GetPlacedBlockInteractionHelp(
    IWorldAccessor world,
    BlockSelection selection,
    IPlayer forPlayer
  ) {
    if (!TryGetPrincipal(world, selection.Position, out var pp, out var pb))
      return base.GetPlacedBlockInteractionHelp(world, selection, forPlayer);
    BlockSelection psel = Repoint(selection, pp);
    return pb is IFillerInteractionTarget target
      ? target.GetFillerInteractionHelp(
        world,
        psel,
        forPlayer,
        selection.Position
      )
      : pb.GetPlacedBlockInteractionHelp(world, psel, forPlayer);
  }
}
