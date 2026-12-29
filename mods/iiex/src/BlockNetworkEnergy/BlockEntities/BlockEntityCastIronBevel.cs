using System.Collections.Generic;
using System.Linq;
using System.Text;
using ExpandedLib.Assembling;
using ExpandedLib.Industry.MechanicalPower;
using ExpandedLib.Networks;
using ExpandedLib.Registries;
using IronIndustryExpanded.BlockNetworkEnergy.Blocks;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.BlockNetworkEnergy.BlockEntities;

/// <summary>
/// Block entity for a <see cref="BlockCastIronBevel"/>: a shaft junction with a crown on the main shaft, a
/// pinion on each branch gear and a hanger carrying them (<see cref="BevelJunction"/>).
/// </summary>
[BlockEntityRegister]
public class BlockEntityCastIronBevel
  : BlockEntityCastIronShaft,
    IMpEnergySegment,
    IMpEnergyMeshes,
    IMpEnergySense {
  private int _throughEnd = -1;
  private int _branchGears;
  private readonly float[] _meshStrain = new float[6];

  /// <summary>The main-axis end the through gear stands on, keyed to the through shaft; null when none is fitted.
  /// Saved with the block.</summary>
  public BlockFacing? ThroughEnd =>
    _throughEnd < 0 ? null : BlockFacing.ALLFACES[_throughEnd];

  /// <summary>The cross faces holding a branch gear, in <see cref="BlockFacing.ALLFACES"/> order. Saved with the
  /// block.</summary>
  public IReadOnlyList<BlockFacing> BranchGears =>
    [.. BlockFacing.ALLFACES.Where(f => (_branchGears & (1 << f.Index)) != 0)];

  /// <summary>Whether <paramref name="face"/> holds the through gear or a branch gear.</summary>
  public bool HasGearAt(BlockFacing face) =>
    _throughEnd == face.Index || (_branchGears & (1 << face.Index)) != 0;

  /// <summary>The gears fitted: the through gear and the branch gears.</summary>
  public int GearCount =>
    (_throughEnd < 0 ? 0 : 1)
    + System.Numerics.BitOperations.PopCount((uint)_branchGears);

  internal void SetThroughEnd(BlockFacing? face) {
    _throughEnd = face?.Index ?? -1;
    ApplyTurning();
    MarkDirty(true);
  }

  internal void SetBranchGear(BlockFacing face, bool present) {
    _branchGears = present
      ? _branchGears | (1 << face.Index)
      : _branchGears & ~(1 << face.Index);
    ApplyTurning();
    MarkDirty(true);
  }

  /// <summary>The drawn sense of a shaft joined across <paramref name="face"/> (see <see cref="BevelJunction.Sense"/>):
  /// the main faces and a junction with no through gear answer +1.</summary>
  public int SenseAt(byte slot, BlockFacing face) =>
    slot == 0 ? BevelJunction.Sense(Orientation, ThroughEnd, face) : 1;

  private string? _turnKey;

  // Hands the turning behaviour the parts of the current gears on a client; does nothing while the parts are unchanged.
  internal void ApplyTurning() {
    if (
      Api is not ICoreClientAPI
      || GetBehavior<BEBehaviorTurningParts>() is not { } turning
      || Plan() is not { } plan
    )
      return;
    string key = $"{Orientation}|{plan.Key}|{ThroughEnd != null}";
    if (key == _turnKey)
      return;
    _turnKey = key;
    turning.UseParts(
      BevelJunction.TurningParts(plan, Orientation, ThroughEnd != null)
    );
  }

  /// <inheritdoc/>
  public override void Initialize(ICoreAPI api) {
    base.Initialize(api);
    ApplyTurning();
  }

  /// <summary>What the junction draws now, read from the world and the stored gears; null before the entity is in a
  /// world.</summary>
  public BevelPlan? Plan() =>
    Api?.World?.BlockAccessor is { } ba && Block is BlockCastIronBevel
      ? BevelJunction.Plan(ba, Pos, Orientation, ThroughEnd, BranchGears)
      : null;

  /// <summary>Each branch face's own rating, <see cref="IiexConfig.BevelBranchRatingNm"/>; any other face, the main
  /// axis included, the shaft's <see cref="BlockEntityCastIronShaft.RatingNm"/>.</summary>
  public float RatingAcross(BlockFacing face) =>
    IsBranchFace(face) ? IiexValues.BevelBranchRatingNm : RatingNm;

  /// <summary>A branch face's gear tooth, <see cref="IiexConfig.BevelGearUltimateNm"/>; 0 on any other face.</summary>
  public float MeshUltimateNm(BlockFacing face) =>
    IsBranchFace(face) ? IiexValues.BevelGearUltimateNm : 0f;

  private bool IsBranchFace(BlockFacing face) =>
    (_branchGears & (1 << face.Index)) != 0;

  /// <inheritdoc/>
  public IReadOnlyCollection<BlockFacing> MeshFaces =>
    _throughEnd < 0 ? [] : BranchGears;

  /// <summary>Strain of the gear on <paramref name="face"/>.</summary>
  public float MeshStrain(BlockFacing face) => _meshStrain[face.Index];

  /// <inheritdoc/>
  public void SetMeshStrain(BlockFacing face, float strain) {
    _meshStrain[face.Index] = strain;
    MarkDirty();
  }

  /// <summary>Spends the branch gear on <paramref name="face"/>: the gear, its strain and its joint key are lost, two
  /// cast-iron bits drop at the cell and the run relinks. The through gear and the other branch stay and the main
  /// runs on; a new gear fitted on the face mends it. Server side only.</summary>
  /// <param name="face">The branch face whose gear failed; nothing happens when it holds no branch gear.</param>
  public void Strip(BlockFacing face) {
    if (Api is not { Side: EnumAppSide.Server } api || !IsBranchFace(face))
      return;
    _meshStrain[face.Index] = 0f;
    SetBranchGear(face, false);
    BlockCastIronShaft.KeepGearKeys(api.World, Pos, -1);
    if (
      api.World.GetItem(new AssetLocation("iiex:metalbit-castiron")) is { } bit
    )
      api.World.SpawnItemEntity(
        new ItemStack(bit, 2),
        Pos.ToVec3d().Add(0.5, 0.5, 0.5)
      );
    api.ModLoader.GetModSystem<BlockNetworkModSystem>()
      ?.Relink(api.World.BlockAccessor, Pos);
  }

  /// <summary>Replaces this cell with the plain shaft of its axis, keeping its joint records and saved support
  /// state, its strain and whether it has parted. Server side only; the entity is replaced.</summary>
  /// <returns>False, with the cell unchanged, off the server or with no shaft block of the axis.</returns>
  private bool SwapToShaft() {
    if (
      Api is not { Side: EnumAppSide.Server } api
      || Block is not BlockCastIronBevel bevel
      || api.World.GetBlock(
        bevel.CodeWithPath("mpenergy-shaft-main-" + (Orientation ?? "ns"))
      )
        is not { } shaft
    )
      return false;
    IBlockAccessor ba = api.World.BlockAccessor;
    var kept = new BlockCastIronShaft.KeptRecords(ba, Pos);
    int support = Support;
    float strain = Strain;
    bool sheared = Sheared;
    BlockPos pos = Pos;
    ba.SetBlock(shaft.BlockId, pos);
    kept.Restore(ba, pos);
    if (ba.GetBlockEntity(pos) is BlockEntityCastIronShaft bare) {
      bare.SetSupport(support);
      bare.Inherit(strain, sheared);
    }
    return true;
  }

  /// <summary>Takes the gear on <paramref name="face"/> off: the through gear leaves the branches stored and idle. The
  /// face's strain is cleared, so a caller that returns the gear reads <see cref="MeshStrain"/> first. The last gear off swaps the cell back to the plain shaft, keeping its records; the
  /// caller relinks the run. Does not touch the joint keys. Server side only.</summary>
  /// <returns>False, with nothing changed, when <paramref name="face"/> holds no gear.</returns>
  internal bool TakeGear(BlockFacing face) {
    if (!HasGearAt(face))
      return false;
    _meshStrain[face.Index] = 0f;
    if (_throughEnd == face.Index)
      SetThroughEnd(null);
    else
      SetBranchGear(face, false);
    if (GearCount == 0)
      SwapToShaft();
    return true;
  }

  /// <summary>Appends the highest strain of the through gear and the branch gears once it has begun.</summary>
  public override void GetBlockInfo(IPlayer forPlayer, StringBuilder dsc) {
    base.GetBlockInfo(forPlayer, dsc);
    IEnumerable<BlockFacing> faces = ThroughEnd is { } through
      ? BranchGears.Append(through)
      : BranchGears;
    float strain = faces.Select(MeshStrain).DefaultIfEmpty(0f).Max();
    if (strain > 0f)
      dsc.AppendLine(
        Lang.Get("iiex:bevel-strain", System.MathF.Round(strain * 100f))
      );
  }

  /// <summary>The main axis and each cross face with a gear while a through gear is fitted; see <see cref="BlockCastIronBevel.HasConnectorAt(IBlockAccessor, BlockPos, BlockFacing)"/>.</summary>
  public override bool HasConnectorAt(BlockFacing face) =>
    Api?.World?.BlockAccessor is { } ba && Block is BlockCastIronBevel bevel
      ? bevel.HasConnectorAt(ba, Pos, face)
      : base.HasConnectorAt(face);

  /// <inheritdoc/>
  public override void ToTreeAttributes(ITreeAttribute tree) {
    base.ToTreeAttributes(tree);
    tree.SetInt("throughEnd", _throughEnd);
    tree.SetInt("branchGears", _branchGears);
    foreach (BlockFacing face in BlockFacing.ALLFACES)
      if (_meshStrain[face.Index] > 0f)
        tree.SetFloat("meshStrain" + face.Index, _meshStrain[face.Index]);
  }

  /// <inheritdoc/>
  public override void FromTreeAttributes(
    ITreeAttribute tree,
    IWorldAccessor worldForResolving
  ) {
    base.FromTreeAttributes(tree, worldForResolving);
    _throughEnd = tree.GetInt("throughEnd", -1);
    _branchGears = tree.GetInt("branchGears", 0);
    foreach (BlockFacing face in BlockFacing.ALLFACES)
      _meshStrain[face.Index] = tree.GetFloat("meshStrain" + face.Index);
    ApplyTurning();
  }

  protected override bool DrawsEnds => false;

  #region Tesselation (shaft body, crown, pinions and hanger)

  private List<MeshData>? _meshes;
  private string? _meshKey;

  /// <summary>Composes the junction's meshes for the current <see cref="Plan"/>, rebuilt when the plan or whether its nest is drawn changes.</summary>
  public override bool OnTesselation(
    ITerrainMeshPool mesher,
    ITesselatorAPI tesselator
  ) {
    if (Block == null || Plan() is not { } plan)
      return false;

    bool drawNest =
      Api?.World?.BlockAccessor is not { } ba
      || ShaftSupports.DrawsNest(ba, Pos, Orientation);
    string key = $"{Orientation}|{plan.Key}|{drawNest}|{ThroughEnd != null}";
    if (_meshes == null || key != _meshKey) {
      _meshes = EnergyMeshes.TesselateJunction(
        Api,
        tesselator,
        Block,
        BevelJunction.Parts(
          plan,
          Orientation,
          drawNest,
          ThroughEnd != null,
          stillOnly: true
        )
      );
      _meshKey = key;
    }
    foreach (MeshData mesh in _meshes)
      mesher.AddMeshData(mesh);

    foreach (BlockEntityBehavior behavior in Behaviors)
      if (behavior is not BEBehaviorTurningParts)
        behavior.OnTesselation(mesher, tesselator);
    return true;
  }

  /// <summary>Drops the cached meshes: a wrench rotation exchanges the block but keeps this BE.</summary>
  public override void OnExchanged(Block block) {
    base.OnExchanged(block);
    _meshes = null;
    _meshKey = null;
    _turnKey = null;
    ApplyTurning();
  }

  #endregion
}
