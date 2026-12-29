using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Assembling;
using ExpandedLib.Blocks;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.MechanicalPower;
using ExpandedLib.Networks;
using ExpandedLib.Registries;
using ExpandedLib.Structures;
using IronIndustryExpanded.BlockNetworkEnergy.BlockEntities;
using IronIndustryExpanded.Items;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.BlockNetworkEnergy.Blocks;

/// <summary>
/// A cast-iron main shaft cell with a line gear fitted. It is the shaft's own cell and block entity drawn with the
/// wheel, swapped in when the wheel is fitted with the hammer and swapped back when it is taken off with the crowbar;
/// it keeps the shaft's orientation. A 21 wheel holds the ring of cells round it with fillers.
/// </summary>
[BlockRegister]
public class BlockCastIronLineGearShaft
  : BlockCastIronShaft,
    IHandAssemblyPart,
    IMpEnergyLinkSource,
    IFillerReplaceTarget {
  private readonly HashSet<BlockPos> _breaking = [];

  /// <summary>The wheel fitted, 16, 21 or 11.</summary>
  public int Wheel =>
    int.TryParse(Variant["fit"]?.Replace("linegear", ""), out int wheel)
      ? wheel
      : 0;

  public override void OnLoaded(ICoreAPI api) {
    // The base turns the boxes to the orientation.
    ShaftFittings.Apply(api, this, Variant["fit"]);
    base.OnLoaded(api);
  }

  /// <summary>The wheel alone as it is drawn in <paramref name="pos"/>; null when the shape cannot be read.</summary>
  internal HandFitMesh? WheelGhost(ICoreClientAPI capi, BlockPos pos) {
    CompositeShape upright = Shape.Clone();
    (upright.rotateX, upright.rotateY, upright.rotateZ) = (0, 0, 0);
    return
      Elements(capi, "wheelghost", upright, [LineGearMesh.WheelElement + "/*"])
        is { } mesh
      ? new HandFitMesh(mesh, new Vec3d(0, 0, 0), LineGearMesh.Frame(this, pos))
      : null;
  }

  /// <summary>The bare shaft with the wheel in the turn it takes in <paramref name="pos"/>.</summary>
  IReadOnlyList<HandFitMesh>? IHandAssemblyPart.LaidGhost(
    ICoreClientAPI capi,
    BlockPos pos
  ) =>
    WheelGhost(capi, pos) is { } wheel
    && Elements(
      capi,
      "shaftghost",
      Shape,
      [
        .. ((IFinishedLook)this).FinishedElements.Where(e =>
          e != LineGearMesh.WheelElement + "/*"
        ),
      ]
    )
      is { } shaft
      ? [new HandFitMesh(shaft, new Vec3d(0, 0, 0)), wheel]
      : null;

  private MeshData? Elements(
    ICoreClientAPI capi,
    string key,
    CompositeShape shape,
    string[] elements
  ) =>
    ExMeshCache.GetOrCreate(
      capi,
      this,
      key,
      () => {
        capi.Tesselator.TesselateShape(
          "block",
          Code,
          shape,
          out MeshData drawn,
          capi.Tesselator.GetTextureSource(this),
          selectiveElements: elements
        );
        return drawn;
      }
    );

  /// <summary>A wrench leaves a fitted shaft as it is: its axis is the axis of the wheel's ring.</summary>
  protected override bool CanWrenchRotate(IWorldAccessor world, BlockPos pos) =>
    false;

  /// <summary>The wheel and the bare shaft the breaking cell drops.</summary>
  public override ItemStack[] GetDrops(
    IWorldAccessor world,
    BlockPos pos,
    IPlayer? byPlayer,
    float dropQuantityMultiplier = 1f
  ) =>
    [
      .. WheelStack(world.BlockAccessor, pos),
      .. ShaftStrain.ShaftOf(world, pos, BareShaft(world).FirstOrDefault()),
    ];

  /// <summary>The bare shaft, so a fitted cell is never handed out from the creative inventory.</summary>
  public override ItemStack OnPickBlock(IWorldAccessor world, BlockPos pos) =>
    BareShaft(world).FirstOrDefault() ?? base.OnPickBlock(world, pos);

  /// <summary>The cell's own name, with its wheel, not that of the bare shaft <see cref="OnPickBlock"/> hands out.</summary>
  public override string GetPlacedBlockName(
    IWorldAccessor world,
    BlockPos pos
  ) => new ItemStack(this).GetName();

  /// <summary>Leaves the cell standing while its break clears the ring round it.</summary>
  public override void OnNeighbourBlockChange(
    IWorldAccessor world,
    BlockPos pos,
    BlockPos neibpos
  ) {
    if (_breaking.Contains(pos))
      return;
    base.OnNeighbourBlockChange(world, pos, neibpos);
  }

  /// <summary>A 21 wheel's ring takes a bare parallel shaft in one of its four side cells, as vanilla's large gear takes a peg gear.</summary>
  /// <returns>True for a 21 wheel and a shaft <see cref="LineGearFit.TakesRingShaft"/> accepts.</returns>
  public bool TakesReplacement(
    IBlockAccessor accessor,
    BlockPos principalPos,
    BlockPos cell,
    Block block
  ) =>
    Wheel == 21
    && Orientation is { } orientation
    && LineGearFit.TakesRingShaft(principalPos, orientation, cell, block);

  /// <summary>The meshes the wheel at <paramref name="pos"/> holds.</summary>
  public IEnumerable<IMpEnergyLink> LinksAt(
    IBlockAccessor world,
    BlockPos pos
  ) => world.GetBlockEntity(pos)?.GetBehavior<BEBehaviorMpMesh>()?.Links ?? [];

  /// <summary>Clears the ring, then breaks the cell.</summary>
  public override void OnBlockBroken(
    IWorldAccessor world,
    BlockPos pos,
    IPlayer byPlayer,
    float dropQuantityMultiplier = 1f
  ) {
    BlockPos key = pos.Copy();
    _breaking.Add(key);
    try {
      ClearRing(world, pos);
      base.OnBlockBroken(world, pos, byPlayer, dropQuantityMultiplier);
    } finally {
      _breaking.Remove(key);
    }
  }

  /// <summary>Clears the ring of a cell removed any way but breaking.</summary>
  public override void OnBlockRemoved(IWorldAccessor world, BlockPos pos) {
    Unmesh(world, pos);
    ClearRing(world, pos);
    base.OnBlockRemoved(world, pos);
  }

  /// <summary>The fitted wheel and the one key its fit spent; read on the client as on the server.</summary>
  /// <returns>The removal.</returns>
  public override HandFitRemoval? FittedAt(
    IBlockAccessor accessor,
    BlockPos principal,
    HandFitPoint at
  ) =>
    WheelStack(accessor, principal) is { Length: > 0 } stack
      ? new HandFitRemoval(stack, 1)
      : null;

  /// <summary>Takes the wheel off and swaps the cell back to the bare shaft; the server gives the wheel and the key
  /// and clears the ring, and the partner is left as it is. A creative take-off takes no key out of the record.</summary>
  /// <returns>True when the wheel came off.</returns>
  public override bool TakeOff(
    IWorldAccessor world,
    BlockPos principal,
    HandFitPoint at,
    IPlayer player
  ) {
    if (
      world.GetBlock(
        CodeWithPath("mpenergy-shaft-main-" + (Orientation ?? "ns"))
      )
      is not { } bare
    )
      return false;
    Unmesh(world, principal);
    ClearRing(world, principal);
    if (
      player.WorldData.CurrentGameMode != EnumGameMode.Creative
      && world
        .BlockAccessor.GetBlockEntity(principal)
        ?.GetBehavior<BEBehaviorAssembled>()
        is { Joint: { } joint } record
    ) {
      if (joint.StackSize > 1)
        joint.StackSize--;
      else
        record.Joint = null;
    }
    ReturnToShaft(world, principal, bare);
    Gear(world, principal)?.Keep(0f);
    return true;
  }

  /// <summary>Spends the wheel on its overload: its meshes and ring go, the cell swaps back to the bare shaft, the key
  /// of its fit is lost with the wheel, two cast-iron bits drop and the run relinks. Server side only.</summary>
  /// <param name="world">The server world.</param>
  /// <param name="pos">The cell holding the stripped wheel.</param>
  /// <param name="failed">The partner's cell of the mesh that broke, which keeps none of that mesh's strain; null when
  /// no mesh did.</param>
  internal void Strip(IWorldAccessor world, BlockPos pos, BlockPos? failed) {
    if (
      world.GetBlock(
        CodeWithPath("mpenergy-shaft-main-" + (Orientation ?? "ns"))
      )
      is not { } bare
    )
      return;
    Gear(world, pos)?.Spend(failed);
    ClearRing(world, pos);
    KeepGearKeys(world, pos, -1);
    ReturnToShaft(world, pos, bare);
    if (world.GetItem(new AssetLocation("iiex:metalbit-castiron")) is { } bit)
      world.SpawnItemEntity(
        new ItemStack(bit, 2),
        pos.ToVec3d().Add(0.5, 0.5, 0.5)
      );
    world
      .Api?.ModLoader.GetModSystem<BlockNetworkModSystem>()
      ?.Relink(world.BlockAccessor, pos);
  }

  private static void ReturnToShaft(
    IWorldAccessor world,
    BlockPos pos,
    Block bare
  ) {
    world.BlockAccessor.ExchangeBlock(bare.BlockId, pos);
    (
      world.BlockAccessor.GetBlockEntity(pos) as BlockEntityCastIronShaft
    )?.SetSupport(BlockEntityCastIronShaft.Undecided);
    ShaftSupports.Refill(world, pos);
    world.BlockAccessor.GetBlockEntity(pos)?.MarkDirty(true);
  }

  private static BEBehaviorLineGear? Gear(IWorldAccessor world, BlockPos pos) =>
    world.BlockAccessor.GetBlockEntity(pos)?.GetBehavior<BEBehaviorLineGear>();

  private static void Unmesh(IWorldAccessor world, BlockPos pos) =>
    Gear(world, pos)?.Unmesh();

  private void ClearRing(IWorldAccessor world, BlockPos pos) {
    if (Wheel != 21 || Orientation is not { } orientation)
      return;
    StructureFillers.RemoveFillers(
      world,
      pos,
      [
        .. BEBehaviorPulley
          .RingCells(pos, orientation)
          .Select(cell => new FillerCell(cell, false, [])),
      ]
    );
    LineGearFit.KeepSharedCorners(world, pos, orientation);
  }

  private ItemStack[] WheelStack(IBlockAccessor accessor, BlockPos pos) =>
    api?.World.GetItem(
      new AssetLocation(
        "iiex:"
          + LineGearItemDefinitions.CodeOf(
            Wheel,
            LineGearItemDefinitions.MainBore
          )
      )
    )
      is { } item
      ?
      [
        ShaftStrain.Write(
          new ItemStack(item),
          accessor
            .GetBlockEntity(pos)
            ?.GetBehavior<BEBehaviorLineGear>()
            ?.Strain
            ?? 0f
        ),
      ]
      : [];

  private ItemStack[] BareShaft(IWorldAccessor world) =>
    world.GetBlock(CodeWithPath("mpenergy-shaft-main-ns")) is { } shaft
      ? [new ItemStack(shaft)]
      : [];
}
