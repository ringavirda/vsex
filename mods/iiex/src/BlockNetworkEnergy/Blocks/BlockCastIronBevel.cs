using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Assembling;
using ExpandedLib.Blocks;
using ExpandedLib.Definitions;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.MechanicalPower;
using ExpandedLib.Networks;
using ExpandedLib.Registries;
using IronIndustryExpanded.BlockNetworkEnergy.BlockEntities;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;

namespace IronIndustryExpanded.BlockNetworkEnergy.Blocks;

/// <summary>
/// A cast-iron shaft turned into a bevel junction: it branches the "mpshaft" run onto any perpendicular
/// face. The body, the mitre wheels and the hanger are drawn still in the chunk mesh; the blocktype's own
/// shape, shown in the creative slot and pick-block, is the shaft, the crown and the open hanger.
/// </summary>
[BlockRegister]
public partial class BlockCastIronBevel
  : BlockNetworkNode,
    IExBlockDefProvider,
    IHandAssemblyPart,
    IHandFitCellTarget,
    IClickPipelineHost {
  public override string NetworkType => "mpshaft";

  /// <summary>The item consumed once to turn a shaft into a bevel.</summary>
  public const string GearItemCode = "iiex:bevelgear";

  #region Code-first definition

  /// <summary>The bevel blocktype: same axis model as the shaft (type <c>bevel</c> x orientation
  /// <c>ns</c>/<c>we</c>/<c>ud</c>).</summary>
  public static IEnumerable<ExBlockDef> Definitions(string domain) =>
    [
      BlockCastIronShaft
        .Assembled(
          ExBlockDef
            .Create(domain, "mpenergy", "mpenergy/bevel")
            .Class<BlockCastIronBevel>()
            .EntityClass<BlockEntityCastIronBevel>()
        )
        .Material(EnumBlockMaterial.Metal)
        .Sound("walk", "game:walk/stone")
        .Sound("place", "game:block/anvil")
        .MaxStackSize(8)
        .HandbookExclude() // not craftable/placed directly - grown from a shaft + gear
        .VariantGroup("type", "bevel")
        // Must mirror the shaft's three orientations.
        .VariantGroup("orientation", "ns", "we", "ud")
        .NetworkOriented()
        .EntityBehavior<BEBehaviorTurningParts>()
        .Texture("metal", "game:block/metal/ingot/iron")
        .ShapeSelectiveElements("ShaftNS/*", "HubS/*", "Hanger/*")
        .ShapeByType("*-ns", "iiex:mpenergy/bevelgear", rotateY: 0)
        .ShapeByType("*-we", "iiex:mpenergy/bevelgear", rotateY: 90)
        .ShapeByType("*-ud", "iiex:mpenergy/bevelgear", rotateX: 90)
        .SingleCollisionBox(0.375f, 0.375f, 0f, 0.625f, 0.625f, 1f)
        .SingleSelectionBox(0.3125f, 0.3125f, 0f, 0.6875f, 0.6875f, 1f)
        .SideSolid(false)
        .LightAbsorption(0)
        .SideOpaque(false),
    ];

  #endregion

  #region Collision (the shaft bar and the crown)

  private const float CrownInner = 0.2575f;
  private const float CrownOuter = 0.007f;
  private const float CrownAcross = 0.012f;

  /// <summary>The shaft's bar, and with a through gear fitted the crown's slab on the end it stands on.</summary>
  public override Cuboidf[] GetCollisionBoxes(
    IBlockAccessor blockAccessor,
    BlockPos pos
  ) {
    Cuboidf[] bar = base.GetCollisionBoxes(blockAccessor, pos);
    if (
      blockAccessor.GetBlockEntity(pos)
      is not BlockEntityCastIronBevel { ThroughEnd: { } end }
    )
      return bar;
    float near =
      (end == BevelJunction.Positive(end.Axis)) ? 1 - CrownInner : CrownOuter;
    float far =
      (end == BevelJunction.Positive(end.Axis)) ? 1 - CrownOuter : CrownInner;
    float low = CrownAcross;
    float high = 1 - CrownAcross;
    Cuboidf crown = end.Axis switch {
      EnumAxis.X => new Cuboidf(near, low, low, far, high, high),
      EnumAxis.Y => new Cuboidf(low, near, low, high, far, high),
      _ => new Cuboidf(low, low, near, high, high, far),
    };
    return [.. bar ?? [], crown];
  }

  #endregion

  #region Connectors (the main axis and the geared branch faces)

  /// <summary>A bevel connects on its main axis and on each cross face holding a gear while the through
  /// gear is fitted; the other cross faces stay off the network. The shape connector, read by a neighbour's orientation pass, stays open on every
  /// face so a branch can be placed on either cross axis.</summary>
  public override bool HasConnectorAt(
    IBlockAccessor world,
    BlockPos pos,
    BlockFacing face
  ) {
    if (BevelJunction.AxisOf(Orientation) == face.Axis)
      return true;
    return world.GetBlockEntity(pos) is BlockEntityCastIronBevel be
      && be.ThroughEnd != null
      && be.HasGearAt(face);
  }

  protected override bool ShapeConnectorAt(
    IBlockAccessor world,
    BlockPos pos,
    BlockFacing face
  ) {
    return true;
  }

  #endregion

  #region Geared-face helpers (shared with the BE's rendering derivation)

  /// <summary>Whether an mpshaft neighbour across <paramref name="face"/> reciprocates the connector. A bevel
  /// neighbour answers with its main axis only, so two bevels never ask each other's geared axis.</summary>
  /// <param name="world">The block accessor read for the neighbour.</param>
  /// <param name="pos">The junction's position.</param>
  /// <param name="face">The face of the junction facing the neighbour.</param>
  public static bool HasConnectedNeighbor(
    IBlockAccessor world,
    BlockPos pos,
    BlockFacing face
  ) {
    BlockPos nPos = pos.AddCopy(face);
    if (
      world.GetBlock(nPos) is not BlockNetworkNode neighbor
      || neighbor.NetworkType != "mpshaft"
    )
      return false;
    return neighbor is BlockCastIronBevel
      ? neighbor.HasConnectorAt(face.Opposite)
      : neighbor.HasConnectorAt(world, nPos, face.Opposite);
  }

  /// <summary>True when <paramref name="stack"/> is the bevel-gear item used to turn a shaft into a bevel.</summary>
  public static bool IsBevelGearItem(ItemStack? stack) =>
    stack?.Collectible?.Code?.ToString() == GearItemCode;

  #endregion

  #region Fit a gear

  /// <summary>Whether a cast-iron shaft across <paramref name="face"/> reaches into the junction's cell.</summary>
  /// <param name="world">The block accessor read for the neighbour.</param>
  /// <param name="pos">The junction's position.</param>
  /// <param name="face">The face of the junction facing the neighbour.</param>
  internal static bool HasShaftAcross(
    IBlockAccessor world,
    BlockPos pos,
    BlockFacing face
  ) {
    BlockPos nPos = pos.AddCopy(face);
    Block across = world.GetBlock(nPos);
    return across is BlockCastIronShaft shaft
        && shaft.HasConnectorAt(world, nPos, face.Opposite)
      || across is BlockCastIronBevel bevel
        && BevelJunction.AxisOf(bevel.Orientation) == face.Axis;
  }

  private static BlockFacing? NearestGear(
    BlockEntityCastIronBevel be,
    HandFitPoint at
  ) =>
    BevelJunction.NearestOf(at.Hit, BlockFacing.ALLFACES.Where(be.HasGearAt));

  private BlockFacing AimedFace(HandFitPoint at) =>
    BevelJunction.AimedFace(at.Hit, BevelJunction.AxisOf(Orientation), true);

  /// <summary>What fitting a bevel gear at the aimed face costs: no companions and one key. The code names the
  /// first row that refuses: the face holds a gear, the other main end when a through gear is fitted, a branch
  /// before the through gear, a branch with no cast shaft reaching it, or a branch off the axis of the branch
  /// gears fitted.</summary>
  /// <returns>The plan; null for anything held but a bevel gear.</returns>
  HandFitPlan? IHandFitCellTarget.Plan(
    IBlockAccessor accessor,
    BlockPos principal,
    HandFitPoint at,
    ItemStack held,
    out string? failureCode
  ) {
    failureCode = null;
    if (
      !IsBevelGearItem(held)
      || accessor.GetBlockEntity(principal) is not BlockEntityCastIronBevel be
    )
      return null;
    failureCode = Refusal(accessor, principal, be, AimedFace(at));
    return new HandFitPlan([], 1);
  }

  private string? Refusal(
    IBlockAccessor accessor,
    BlockPos pos,
    BlockEntityCastIronBevel be,
    BlockFacing face
  ) {
    if (be.HasGearAt(face))
      return "iiex-bevel-geared";
    if (face.Axis == BevelJunction.AxisOf(Orientation))
      return be.ThroughEnd != null ? "iiex-bevel-geared" : null;
    if (be.ThroughEnd == null)
      return "iiex-bevel-throughfirst";
    if (!HasShaftAcross(accessor, pos, face))
      return "iiex-bevel-nobranch";
    return be.BranchGears.Any(g => g.Axis != face.Axis)
      ? "iiex-bevel-crossaxis"
      : null;
  }

  IReadOnlyList<HandFitMesh>? IHandFitCellTarget.Ghost(
    ICoreClientAPI capi,
    BlockPos principal,
    HandFitPoint at,
    ItemStack held,
    HandFitPlan plan
  ) {
    BlockFacing face = AimedFace(at);
    if (face.Axis == BevelJunction.AxisOf(Orientation))
      return GearGhost(capi, this, new(["HubS/*"], [], face, null));
    IBlockAccessor accessor = capi.World.BlockAccessor;
    var be = accessor.GetBlockEntity(principal) as BlockEntityCastIronBevel;
    BevelPlan fitted = BevelJunction.Plan(
      accessor,
      principal,
      Orientation,
      be?.ThroughEnd,
      [.. be?.BranchGears ?? [], face]
    );
    return GearGhost(capi, this, BevelJunction.Pinion(fitted.Nest, face));
  }

  bool IHandAssemblyPart.Allows(
    IWorldAccessor world,
    BlockPos pos,
    Block candidate,
    out string? failureCode
  ) {
    failureCode = null;
    return true;
  }

  /// <summary>The junction with no gear on it, hung as its neighbours at <paramref name="pos"/> carry it.</summary>
  IReadOnlyList<HandFitMesh>? IHandAssemblyPart.LaidGhost(
    ICoreClientAPI capi,
    BlockPos pos
  ) {
    IBlockAccessor accessor = capi.World.BlockAccessor;
    BevelPlan plan = BevelJunction.Plan(accessor, pos, Orientation, null, []);
    bool nest = ShaftSupports.DrawsNest(accessor, pos, Orientation);
    return
    [
      .. BevelJunction
        .Parts(plan, Orientation, nest, throughGear: false)
        .Select(
          (part, i) =>
            ExMeshCache.GetOrCreate(
              capi,
              this,
              $"laid|{plan.Key}|{nest}|{i}",
              () =>
                EnergyMeshes
                  .TesselateJunction(capi, capi.Tesselator, this, [part])
                  .FirstOrDefault()
            )
        )
        .OfType<MeshData>()
        .Select(mesh => new HandFitMesh(mesh, new Vec3d(0, 0, 0))),
    ];
  }

  /// <summary>The ghost of one gear of a junction of <paramref name="bevel"/>'s axis.</summary>
  /// <param name="gear">The gear as the junction draws it, turned onto its face.</param>
  /// <returns>The gear's mesh in a list, drawn in world axes at the cell; null when the mesh is empty.</returns>
  internal static IReadOnlyList<HandFitMesh>? GearGhost(
    ICoreClientAPI capi,
    Block bevel,
    BevelPart gear
  ) {
    MeshData? mesh = ExMeshCache.GetOrCreate(
      capi,
      bevel,
      $"gear|{gear.Face?.Code}|{string.Join(",", gear.Keep)}",
      () =>
        EnergyMeshes
          .TesselateJunction(capi, capi.Tesselator, bevel, [gear])
          .FirstOrDefault()
    );
    return mesh == null
      ? null
      :
      [
        new HandFitMesh(
          mesh,
          new Vec3d(0, 0, 0),
          BevelJunction.FrameMatrix(new(1, 0, 0), new(0, 1, 0), new(0, 0, 1))
        ),
      ];
  }

  /// <summary>Stores the gear at the aimed face and takes one from <paramref name="held"/> unless the player is in
  /// creative, refusing on the first row <see cref="IHandFitCellTarget.Plan"/> names. The gear is stored for the "mpshaft" run to
  /// judge: a placement the run refuses takes the gear out again and spends nothing. A ring the gear closes that cannot
  /// turn is no refusal: the gear fits and the ring stands jammed. Relinks the run on success. Server side only.</summary>
  bool IHandFitCellTarget.Fit(
    IWorldAccessor world,
    BlockPos principal,
    HandFitPoint at,
    IPlayer player,
    ItemSlot held,
    ref string failureCode
  ) {
    IBlockAccessor accessor = world.BlockAccessor;
    if (
      !IsBevelGearItem(held.Itemstack)
      || accessor.GetBlockEntity(principal) is not BlockEntityCastIronBevel be
    )
      return false;
    BlockFacing face = AimedFace(at);
    if (Refusal(accessor, principal, be, face) is { } refusal) {
      failureCode = refusal;
      return false;
    }
    bool main = face.Axis == BevelJunction.AxisOf(Orientation);
    var system = world.Api?.ModLoader.GetModSystem<BlockNetworkModSystem>();
    BlockFacing? before = be.ThroughEnd;
    if (main)
      be.SetThroughEnd(face);
    else
      be.SetBranchGear(face, true);
    string code = "";
    if (
      system != null
      && !system.CanPlaceMember(
        accessor,
        principal,
        this,
        NetworkType,
        ref code
      )
    ) {
      if (main)
        be.SetThroughEnd(before);
      else
        be.SetBranchGear(face, false);
      failureCode = code;
      return false;
    }
    be.SetMeshStrain(face, ShaftStrain.Read(held.Itemstack));
    if (player.WorldData.CurrentGameMode != EnumGameMode.Creative) {
      held.TakeOut(1);
      held.MarkDirty();
    }
    BlockCastIronShaft.KeepGearKeys(world, principal, 1);
    system?.Relink(accessor, principal);
    return true;
  }

  /// <summary>The gear on the aimed face and the key its fit spent; read on the client as on the server.</summary>
  /// <returns>The removal of the fitted gear nearest the hit; null when no gear is fitted, which leaves the piece take-off.</returns>
  public HandFitRemoval? FittedAt(
    IBlockAccessor accessor,
    BlockPos principal,
    HandFitPoint at
  ) =>
    accessor.GetBlockEntity(principal) is BlockEntityCastIronBevel be
    && NearestGear(be, at) is { } face
    && api?.World.GetItem(new AssetLocation(GearItemCode)) is { } gear
      ? new HandFitRemoval(
        [ShaftStrain.Write(new ItemStack(gear), be.MeshStrain(face))],
        1
      )
      : null;

  /// <summary>Takes the fitted gear nearest the hit off and relinks the run; the server gives the gear and a key. The
  /// last gear off swaps the cell back to the plain shaft. Server side only.</summary>
  /// <returns>True when a gear came off; false when none is fitted.</returns>
  public bool TakeOff(
    IWorldAccessor world,
    BlockPos principal,
    HandFitPoint at,
    IPlayer player
  ) {
    IBlockAccessor accessor = world.BlockAccessor;
    if (
      accessor.GetBlockEntity(principal) is not BlockEntityCastIronBevel be
      || NearestGear(be, at) is not { } face
      || !be.TakeGear(face)
    )
      return false;
    BlockCastIronShaft.KeepGearKeys(world, principal, -1);
    world
      .Api?.ModLoader.GetModSystem<BlockNetworkModSystem>()
      ?.Relink(accessor, principal);
    world
      .Api?.ModLoader.GetModSystem<ShaftDropSystem>()
      ?.Enqueue(
        principal,
        player is IServerPlayer served
          ? new ShaftDropSystem.Cause(served, this)
          : null
      );
    return true;
  }

  /// <summary>Adds the fit gesture to the help while the main hand holds a bevel gear.</summary>
  public override WorldInteraction[] GetPlacedBlockInteractionHelp(
    IWorldAccessor world,
    BlockSelection selection,
    IPlayer forPlayer
  ) {
    WorldInteraction[] help =
      base.GetPlacedBlockInteractionHelp(world, selection, forPlayer) ?? [];
    return IsBevelGearItem(
      forPlayer.InventoryManager.ActiveHotbarSlot.Itemstack
    )
      ? BlockCastIronShaft.WithGearFitHelp(world, this, help)
      : help;
  }

  #endregion

  #region Selection boxes (a stub on each cross face that holds a gear or a shaft)

  private const float StubInner = 0.3125f;
  private const float StubOuter = 0.6875f;

  /// <summary>The main bar and a stub box on each cross face that holds a gear or has a cast shaft reaching it, so
  /// a branch end can be aimed. Collision stays the main bar.</summary>
  public override Cuboidf[] GetSelectionBoxes(
    IBlockAccessor blockAccessor,
    BlockPos pos
  ) {
    Cuboidf[] bar = base.GetSelectionBoxes(blockAccessor, pos) ?? [];
    if (blockAccessor.GetBlockEntity(pos) is not BlockEntityCastIronBevel be)
      return bar;
    EnumAxis main = BevelJunction.AxisOf(Orientation);
    IEnumerable<Cuboidf> stubs = BlockFacing
      .ALLFACES.Where(f =>
        f.Axis != main
        && (be.HasGearAt(f) || HasShaftAcross(blockAccessor, pos, f))
      )
      .Select(StubBox);
    return [.. bar, .. stubs];
  }

  private static Cuboidf StubBox(BlockFacing face) {
    Vec3i n = face.Normali;
    float Lo(int normal) =>
      normal > 0 ? StubOuter
      : normal < 0 ? 0f
      : StubInner;
    float Hi(int normal) =>
      normal > 0 ? 1f
      : normal < 0 ? StubInner
      : StubOuter;
    return new Cuboidf(Lo(n.X), Lo(n.Y), Lo(n.Z), Hi(n.X), Hi(n.Y), Hi(n.Z));
  }

  #endregion

  #region Re-render on neighbour change

  /// <summary>Queues the junction for <see cref="ShaftDropSystem"/> when the neighbour is gone, refreshes its
  /// turning parts, and on the server drops the gear of each branch whose shaft no longer reaches the cell. The
  /// gear drops as an item and its key is lost; the swap runs after the neighbour change.</summary>
  public override void OnNeighbourBlockChange(
    IWorldAccessor world,
    BlockPos pos,
    BlockPos neighbour
  ) {
    base.OnNeighbourBlockChange(world, pos, neighbour);
    ShaftDropSystem.Notify(world, pos, neighbour);
    if (
      world.BlockAccessor.GetBlockEntity(pos) is not BlockEntityCastIronBevel be
    )
      return;
    be.ApplyTurning();
    be.MarkDirty(true);
    if (world.Side == EnumAppSide.Server && be.BranchGears.Count > 0)
      world.RegisterCallback(_ => DropOrphanGears(world, pos), 0);
  }

  private void DropOrphanGears(IWorldAccessor world, BlockPos pos) {
    IBlockAccessor accessor = world.BlockAccessor;
    if (accessor.GetBlockEntity(pos) is not BlockEntityCastIronBevel be)
      return;
    BlockFacing[] orphans =
    [
      .. be.BranchGears.Where(f => !HasShaftAcross(accessor, pos, f)),
    ];
    if (orphans.Length == 0)
      return;
    ItemStack[] gears = GearStacks(world, be, orphans);
    foreach (BlockFacing face in orphans) {
      be.TakeGear(face);
      BlockCastIronShaft.KeepGearKeys(world, pos, -1);
    }
    foreach (ItemStack gear in gears)
      world.SpawnItemEntity(gear, pos.ToVec3d().Add(0.5, 0.5, 0.5));
    world
      .Api?.ModLoader.GetModSystem<BlockNetworkModSystem>()
      ?.Relink(accessor, pos);
  }

  #endregion

  #region Drops (the shaft + the gears fitted)

  /// <inheritdoc/>
  public ClickPipeline Clicks { get; }

  /// <summary>Builds the bevel's clicks.</summary>
  public BlockCastIronBevel() =>
    Clicks = new ClickPipeline().Rule("fixed", FixedClick);

  /// <summary>A click with the take-off tool on a fixed bevel tells the player it is fixed; the take-off is made by
  /// holding the control. Server side only.</summary>
  public override bool OnBlockInteractStart(
    IWorldAccessor world,
    IPlayer byPlayer,
    BlockSelection blockSel
  ) => Clicks.Run(world, byPlayer, blockSel, null);

  private ClickAnswer FixedClick(StructureClick click) =>
    BlockCastIronShaft.TellFixed(
      click.World,
      click.Player,
      this,
      click.PrincipalSelection
    )
      ? ClickAnswer.Taken
      : ClickAnswer.Pass;

  public override ItemStack[] GetDrops(
    IWorldAccessor world,
    BlockPos pos,
    IPlayer? byPlayer,
    float dropQuantityMultiplier = 1f
  ) {
    ItemStack? shaft = world.GetBlock(
      CodeWithPath("mpenergy-shaft-main-" + (Orientation ?? "ns"))
    )
      is { } bare
      ? new ItemStack(bare)
      : null;
    ItemStack[] gears = world.BlockAccessor.GetBlockEntity(pos)
      is BlockEntityCastIronBevel be
      ? GearStacks(world, be, BlockFacing.ALLFACES.Where(be.HasGearAt))
      : [];
    return [.. ShaftStrain.ShaftOf(world, pos, shaft), .. gears];
  }

  // The gears on the faces, one stack per strain.
  private static ItemStack[] GearStacks(
    IWorldAccessor world,
    BlockEntityCastIronBevel be,
    IEnumerable<BlockFacing> faces
  ) =>
    world.GetItem(new AssetLocation(GearItemCode)) is { } gear
      ?
      [
        .. faces
          .GroupBy(be.MeshStrain)
          .Select(g =>
            ShaftStrain.Write(new ItemStack(gear, g.Count()), g.Key)
          ),
      ]
      : [];

  #endregion
}
