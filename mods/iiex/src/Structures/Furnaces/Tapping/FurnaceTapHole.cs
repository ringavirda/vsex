using System;
using ExpandedLib.Blocks;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.Heat;
using ExpandedLib.Industry.Molten;
using ExpandedLib.Machines;
using IronIndustryExpanded.Networks.Molten;
using IronIndustryExpanded.Networks.Molten.Canals;
using IronIndustryExpanded.Networks.Molten.Ladles;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;

namespace IronIndustryExpanded.Structures.Furnaces.Tapping;

/// <summary>A furnace's tap-hole: a <see cref="TapPort"/> that pours into the shank ladle, the canal start or the
/// ladle support under its spout, and the furnace it drains. The host block entity owns one, forwards its lifecycle and persists
/// it through <see cref="Declare"/>.</summary>
public sealed class FurnaceTapHole : IFurnaceTap {
  private readonly BlockEntity _host;
  private readonly Func<BlockFacing?> _facing;
  private readonly Func<BlockEntityFurnaceCore?> _furnace;
  private readonly TapPort _port;

  /// <param name="host">The block entity that owns the hole and is marked dirty by it.</param>
  /// <param name="facing">The side the tap's launder runs out to; null when the block names none.</param>
  /// <param name="furnace">Resolves the furnace the tap drains; null while none is formed.</param>
  public FurnaceTapHole(
    BlockEntity host,
    Func<BlockFacing?> facing,
    Func<BlockEntityFurnaceCore?> furnace
  ) {
    _host = host;
    _facing = facing;
    _furnace = furnace;
    _port = new TapPort(host, SpoutPos, SinkAt) {
      Spills = () => Spills,
      Floor = DropToFloor,
      RedrawOnPlug = true,
      SinkLevel = LevelAt,
      SkipsCanReceive = HearsRefusals,
    };
  }

  /// <summary>A hole in a cell the host's block does not occupy alone: a part cell of a multiblock whose
  /// principal's entity is the host.</summary>
  /// <param name="host">The principal's entity, marked dirty by the hole.</param>
  /// <param name="cell">The world cell of the hole; the position the hole is found at and pours from.</param>
  /// <param name="spout">The spout in the cell's shape frame.</param>
  /// <param name="turnRad">The cell's turn about Y in radians.</param>
  /// <param name="facing">The side the tap's launder runs out to; null when none is named.</param>
  /// <param name="furnace">Resolves the furnace the tap drains; null while none is formed.</param>
  public FurnaceTapHole(
    BlockEntity host,
    BlockPos cell,
    MoltenSpout spout,
    float turnRad,
    Func<BlockFacing?> facing,
    Func<BlockEntityFurnaceCore?> furnace
  ) {
    _host = host;
    _facing = facing;
    _furnace = furnace;
    _port = new TapPort(host, cell, spout, turnRad, SpoutPos, SinkAt) {
      Spills = () => Spills,
      Floor = DropToFloor,
      RedrawOnPlug = true,
      SinkLevel = LevelAt,
      SkipsCanReceive = HearsRefusals,
    };
  }

  /// <inheritdoc cref="TapPort.Pouring"/>
  public bool Pouring => _port.Pouring;

  /// <summary>Height in voxels, in the hole's cell frame, of what the stream lands on: the metal in the ladle, the
  /// canal start or the support's launder under the spout, or the floor a slag tap's stream falls to. Null when none stands there.</summary>
  public float? StreamFoot => _port.StreamFoot;

  /// <inheritdoc cref="TapPort.Surface"/>
  public Cuboidf? Surface => _port.Surface;

  /// <inheritdoc/>
  public BlockPos Pos => _port.Pos;

  /// <inheritdoc/>
  public Block Block => _host.Block;

  /// <inheritdoc/>
  public BlockEntityFurnaceCore? Furnace => _furnace();

  /// <inheritdoc/>
  public bool IsPlugged => _port.IsPlugged;

  /// <inheritdoc/>
  public bool IsPouring => !IsPlugged;

  #region Lifecycle

  /// <inheritdoc cref="TapPort.Build"/>
  public void Build() => _port.Build();

  /// <inheritdoc cref="TapPort.Dispose"/>
  public void Dispose() => _port.Dispose();

  /// <inheritdoc cref="TapPort.Refresh"/>
  public void Refresh() => _port.Refresh();

  /// <inheritdoc/>
  public void SetPlugged(bool plugged, string byUid = "") =>
    _port.SetPlugged(plugged, byUid);

  #endregion

  #region Serialization

  /// <inheritdoc cref="TapPort.Declare"/>
  public void Declare(ExBlockState state, string keyPrefix = "") =>
    _port.Declare(state, keyPrefix);

  #endregion

  #region Pouring

  /// <inheritdoc/>
  public int TryPourMetal(ItemStack moltenMetal, float temperature) =>
    _port.TryPour(moltenMetal, temperature);

  /// <inheritdoc/>
  public void EndPour() => _port.EndPour();

  /// <inheritdoc cref="TapPort.EndStalePour"/>
  public void EndStalePour() => _port.EndStalePour();

  // The floor takes this hole's stream when nothing under it receives the pour.
  private bool Spills =>
    IsSlagTap
    || _furnace() is BlockEntityShaftFurnace { SlagRunsAtIronTap: true };

  /// <summary>Whether this is the furnace's slag tap-hole, which drops its slag to the floor when no ladle, canal start or ladle support stands under it.</summary>
  public bool IsSlagTap =>
    _furnace()?.SlagTapPos is { } slag
    && slag.X == Pos.X
    && slag.Y == Pos.Y
    && slag.Z == Pos.Z;

  // What the floor has no room for is lost, so a full floor never holds the furnace's tap back.
  private int DropToFloor(
    BlockPos spout,
    ItemStack moltenMetal,
    float temperature
  ) {
    if (MoltenSpill.FallCell(_host.Api!.World.BlockAccessor, spout) is null)
      return 0;
    SpillToFloor(
      _host.Api.World,
      spout,
      moltenMetal,
      temperature,
      _port.OpenedByUid
    );
    return moltenMetal.StackSize;
  }

  /// <summary>Lets liquid metal fall from <paramref name="from"/> through open cells and puddle or heap on the floor it
  /// meets: slag as a heap.</summary>
  /// <param name="world">The world; nothing happens off the server.</param>
  /// <param name="from">The cell the stream enters.</param>
  /// <param name="moltenMetal">The molten stack; its size is the units spilled.</param>
  /// <param name="temperature">Metal temperature in degrees Celsius.</param>
  /// <param name="startedByUid">The player a fire is laid to; empty for nobody.</param>
  /// <returns>The units that landed; 0 when the cell is neither open nor a puddle or heap.</returns>
  public static int SpillToFloor(
    IWorldAccessor world,
    BlockPos from,
    ItemStack moltenMetal,
    float temperature,
    string startedByUid
  ) =>
    MoltenSpill.FallCell(world.BlockAccessor, from) is { } cell
      ? MoltenSpill.Land(
        world,
        cell,
        moltenMetal.Collectible.Code.ToString(),
        temperature,
        moltenMetal.StackSize,
        startedByUid
      )
      : 0;

  /// <summary>The cell the tap pours into: one step opposite its declared facing, then down.</summary>
  /// <returns>Null when the variant names no facing.</returns>
  public BlockPos? SpoutPos() =>
    _facing() is { } facing ? Pos.AddCopy(facing.Opposite).DownCopy() : null;

  /// <summary>The canal start under the spout, or null when none stands there. While a fast-forward member's tick runs, the lookup couples that member to the canal.</summary>
  public BlockEntityMoltenCanalStart? Canal =>
    _host.Api != null && SpoutPos() is { } pos
      ? _host.BlockEntityAt<BlockEntityMoltenCanalStart>(pos)
      : null;

  /// <summary>The placed shank ladle whose bowl stands in the spout cell, or null when none does; a ladle whose shank is in that cell does not count. While a fast-forward member's tick runs, the lookup couples that member to the ladle.</summary>
  public BlockEntityShankLadle? Ladle =>
    _host.Api != null && SpoutPos() is { } pos
      ? _host.BlockEntityAt<BlockEntityShankLadle>(pos)
      : null;

  /// <summary>The ladle support in the spout cell that takes this tap's pour: every stage built and its outer face
  /// toward the hole. Null when none does. While a fast-forward member's tick runs, the lookup couples that member to
  /// the support.</summary>
  public BlockEntityLadleSupport? Support =>
    _host.Api != null
    && SpoutPos() is { } pos
    && _host.BlockEntityAt<BlockEntityLadleSupport>(pos)
      is { IsBuilt: true } support
    && support.OuterFace == _facing()
      ? support
      : null;

  private ILiquidMetalSink? SinkAt(BlockPos spout) =>
    (ILiquidMetalSink?)Ladle ?? Canal ?? Support?.TapSink;

  // A canal start soaks heat and marks itself Pushed, and a support's launder soaks heat, on an offer CanReceive
  // refuses.
  private static bool HearsRefusals(ILiquidMetalSink sink) =>
    sink is BlockEntityMoltenCanalStart or BlockEntityLadleSupport.LaunderSink;

  private float? LevelAt(BlockPos spout) =>
    MoltenFeet.Over((BlockEntity?)Ladle ?? (BlockEntity?)Canal ?? Support);

  /// <inheritdoc/>
  public bool HasSinkBelow() =>
    Ladle != null || Canal != null || Support != null;

  /// <inheritdoc/>
  public void CoupleOutput() => _ = Canal;

  #endregion
}
