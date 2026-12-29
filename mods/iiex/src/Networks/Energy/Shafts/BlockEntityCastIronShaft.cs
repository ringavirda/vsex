using System.Collections.Generic;
using System.Linq;
using System.Text;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.MechanicalPower;
using ExpandedLib.Networks;
using ExpandedLib.Registries;
using IronIndustryExpanded.Networks.Energy.Shafts.Gears;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.Networks.Energy.Shafts;

/// <summary>Block entity for a <see cref="Networks.Energy.Shafts.BlockCastIronShaft"/>: a main-size cell of the "mpshaft" run
/// that adds its inertia and journal drag and carries a rated torque. Past its rating it takes strain, and
/// at strain 1 or at its ultimate torque it parts: the cell stays in the world as a sheared cell that carries no
/// torque and splits the run. A sheared cell is mended by breaking it and placing a new shaft.</summary>
[BlockEntityRegister]
public class BlockEntityCastIronShaft
  : BlockEntityNetworkNode,
    IMpEnergyStorage,
    IMpEnergySegment {
  /// <summary>Torsional stiffness (N*m per rad) between neighbouring main cells: 17 kN*m over 0.064 deg per metre.</summary>
  public const float StiffnessNmPerRadValue = 1.52e7f;

  public override string NetworkType {
    get => "mpshaft";
    set { }
  }

  /// <summary>Rotational inertia this shaft segment adds to its run.</summary>
  public float Inertia => IiexValues.ShaftInertia;

  public MpShaftSize Size => MpShaftSize.Main;

  public float RatingNm {
    get { return IiexValues.ShaftRatingNm; }
  }

  public float StandingNm {
    get { return IiexValues.ShaftStandingNm; }
  }

  public float StiffnessNmPerRad => StiffnessNmPerRadValue;

  public float Strain { get; set; }

  private MpSegmentReading? _reading;

  /// <summary>Keeps the cell's reading for the block info and sends it to the clients.</summary>
  public void StoreReading(MpSegmentReading reading) {
    _reading = reading;
    MarkDirty();
  }

  public float UltimateNm {
    get { return IiexValues.ShaftUltimateNm; }
  }

  /// <summary>True once the cell has parted; saved with the block and never cleared.</summary>
  public bool Sheared { get; private set; }

  /// <summary>True while the cell stands in a run held at rest by a ring that cannot turn; saved with the block and
  /// sent to clients.</summary>
  public bool Jammed { get; private set; }

  /// <summary>Keeps whether the run is jammed for the block info and sends it to the clients when it changed.</summary>
  public void StoreJammed(bool jammed) {
    if (jammed == Jammed)
      return;
    Jammed = jammed;
    MarkDirty();
  }

  public override bool IsConnectionBroken() => Sheared;

  /// <summary>Whether the cell draws the lap cut and key groups of its ends; false for a cell whose shape has none.</summary>
  protected virtual bool DrawsEnds => true;

  private byte _ends;

  /// <summary>The state of both ends as <see cref="ShaftEnds"/> packs them; kept after the cell is sheared, which still follows its neighbours.</summary>
  internal byte Ends => _ends;

  /// <summary>Works the ends out from the neighbours and, when they changed, stores them and sends the cell to
  /// clients. Does nothing on a client or on a cell that draws no ends.</summary>
  internal void RefreshEnds() {
    if (!DrawsEnds || Api?.Side != EnumAppSide.Server)
      return;
    byte next = ShaftEnds.Compute(Api.World.BlockAccessor, Pos, Block, _ends);
    if (next == _ends)
      return;
    _ends = next;
    MarkDirty(true);
  }

  /// <summary>The saved support state: <see cref="Undecided"/>, <see cref="DrawsNone"/>, or 0 to 5, the
  /// <see cref="BlockFacing.Index"/> of the face the support stood against when the cell was decided.</summary>
  internal int Support { get; private set; } = Undecided;

  /// <summary>The state of a cell that has not decided whether it draws a support; stored as an absent key.</summary>
  internal const int Undecided = -2;

  /// <summary>The state of a cell that draws no support.</summary>
  internal const int DrawsNone = -1;

  /// <summary>Stores the support state and sends the cell to clients when it changed. Server side only.</summary>
  /// <param name="state"><see cref="DrawsNone"/>, or a face index 0 to 5.</param>
  internal void SetSupport(int state) {
    if (state == Support)
      return;
    Support = state;
    MarkDirty(true);
  }

  private void ApplyParts() {
    if (
      Api is ICoreClientAPI capi
      && DrawsEnds
      && GetBehavior<BEBehaviorTurningParts>() is { } turning
    )
      turning.UseParts(Sheared ? [] : EndParts(capi));
  }

  /// <summary>The turning parts of the cell at its present ends.</summary>
  protected virtual IReadOnlyList<TurningPart> EndParts(ICoreAPI api) =>
    LineGearMesh.Parts(ShaftEnds.Parts(api, Block, _ends), Block, Pos);

  /// <summary>The element paths the chunk mesh draws: nothing while the cell turns, its ends once it has
  /// sheared.</summary>
  protected virtual string[] StillElements(ICoreAPI api) =>
    Sheared ? ShaftEnds.Paths(api, Block, _ends) : [];

  private void JoinLine() =>
    GetBehavior<BEBehaviorTurningParts>()
      ?.SoundAsLine(
        Block is BlockCastIronBevel or BlockCastIronLineGearShaft
          ? LineSounds.GearMesh
          : LineSounds.Shaft,
        BevelJunction.AxisOf((Block as BlockNetworkNode)?.Orientation)
      );

  public override void Initialize(ICoreAPI api) {
    base.Initialize(api);
    RefreshEnds();
    ApplyParts();
    JoinLine();
    if (api.Side == EnumAppSide.Server && ShaftSupports.IsMember(Block))
      RegisterDelayedCallback(
        _ => {
          if (Support == Undecided)
            ShaftSupports.Decide(api.World, Pos);
          else
            ShaftSupports.Reseat(api.World, Pos);
        },
        0
      );
  }

  public override void OnNetworkUpdate(object? state) {
    base.OnNetworkUpdate(state);
    RefreshEnds();
  }

  /// <summary>Takes the turning parts out of the chunk mesh: a cell draws its barrel and ends through the turning
  /// renderer. A sheared cell stands still, so it adds its barrel and ends to the chunk instead.</summary>
  public override bool OnTesselation(
    ITerrainMeshPool mesher,
    ITesselatorAPI tesselator
  ) {
    if (!DrawsEnds || Api is not ICoreClientAPI capi)
      return base.OnTesselation(mesher, tesselator);
    if (
      StillElements(capi) is { Length: > 0 } still
      && ExMeshCache.GetOrCreate(
        capi,
        Block,
        $"shaftends|{_ends}|{Sheared}",
        () => BuildStill(capi, tesselator, still)
      )
        is { } mesh
    )
      mesher.AddMeshData(mesh);
    if (SupportMesh(capi, tesselator) is { } support)
      mesher.AddMeshData(support);
    foreach (BlockEntityBehavior behavior in Behaviors)
      if (behavior is not BEBehaviorTurningParts)
        behavior.OnTesselation(mesher, tesselator);
    return true;
  }

  private MeshData? SupportMesh(ICoreClientAPI capi, ITesselatorAPI tesselator) {
    if (ShaftSupports.Drawn(capi.World.BlockAccessor, Pos) is not { } support)
      return null;
    (int X, int Y, int Z) turn =
      support.Rotation
      ?? (
        (int)Block.Shape.rotateX,
        (int)Block.Shape.rotateY + support.ExtraRotateY,
        (int)Block.Shape.rotateZ
      );
    return ExMeshCache.GetOrCreate(
      capi,
      Block,
      $"shaftsupport|{support.Shape}|{turn.X},{turn.Y},{turn.Z}",
      () => BuildSupport(capi, tesselator, support.Shape, turn)
    );
  }

  private MeshData? BuildSupport(
    ICoreClientAPI capi,
    ITesselatorAPI tesselator,
    string shapeName,
    (int X, int Y, int Z) turn
  ) {
    if (
      ExMeshCache.LoadShape(
        capi,
        new AssetLocation(
          Block.Code.Domain,
          $"shapes/mpenergy/{shapeName}.json"
        )
      )
      is not { } shape
    )
      return null;
    tesselator.TesselateShape(
      Block,
      shape,
      out MeshData mesh,
      new Vec3f(turn.X, turn.Y, turn.Z)
    );
    return mesh;
  }

  private MeshData? BuildStill(
    ICoreClientAPI capi,
    ITesselatorAPI tesselator,
    string[] elements
  ) {
    if (
      ExMeshCache.LoadShape(capi, ExMeshCache.ShapePathOf(Block))
      is not { } shape
    )
      return null;
    tesselator.TesselateShape(
      Block,
      ExShapeElements.Pruned(shape, elements),
      out MeshData mesh,
      new Vec3f(Block.Shape.rotateX, Block.Shape.rotateY, Block.Shape.rotateZ)
    );
    return mesh;
  }

  /// <summary>Shears the cell and re-walks the run so it splits here. Does nothing once sheared.</summary>
  public void Part() {
    if (Sheared)
      return;
    Sheared = true;
    if (
      Api?.Side == EnumAppSide.Server
      && NetworkSystem != null
      && Api.World?.BlockAccessor is { } ba
    ) {
      NetworkSystem.RemoveNode(ba, Pos);
      NetworkSystem.AddNode(ba, Pos, NetworkType);
    }
    ApplyParts();
    MarkDirty(true);
  }

  public override void OnBlockPlaced(ItemStack? byItemStack = null) {
    base.OnBlockPlaced(byItemStack);
    if (ShaftStrain.Read(byItemStack) is > 0f and var strain) {
      Strain = strain;
      MarkDirty();
    }
  }

  /// <summary>Takes over the strain and the parting of the cell this one replaced. Server side only.</summary>
  internal void Inherit(float strain, bool sheared) {
    Strain = strain;
    if (sheared)
      Part();
    MarkDirty();
  }

  /// <summary>Draws the turning parts again on a client: a pulley fitted or taken off changes the cell's shape, and a
  /// wrench turn changes its ends.</summary>
  public override void OnExchanged(Block block) {
    base.OnExchanged(block);
    RefreshEnds();
    if (Api is not ICoreClientAPI)
      return;
    JoinLine();
    if (DrawsEnds)
      ApplyParts();
    else if (GetBehavior<BEBehaviorTurningParts>() is { } turning)
      turning.UseParts(turning.Parts);
  }

  public override void GetBlockInfo(IPlayer forPlayer, StringBuilder dsc) {
    base.GetBlockInfo(forPlayer, dsc);
    if (!Sheared && _reading is { } reading)
      ShaftReadingInfo.Append(dsc, reading);
    else if (Strain > 0f)
      dsc.AppendLine(
        Lang.Get("iiex:shaft-strain", System.MathF.Round(Strain * 100f))
      );
    if (Sheared)
      dsc.AppendLine(Lang.Get("iiex:castshaft-sheared"));
    if (Jammed)
      dsc.AppendLine(Lang.Get("iiex:shaft-jammed"));
  }

  public override void ToTreeAttributes(ITreeAttribute tree) {
    base.ToTreeAttributes(tree);
    tree.SetFloat("strain", Strain);
    tree.SetBool("sheared", Sheared);
    tree.SetBool("jammed", Jammed);
    if (DrawsEnds)
      tree.SetInt("ends", _ends);
    if (Support != Undecided)
      tree.SetInt("support", Support);
    _reading?.WriteTo(tree);
  }

  public override void FromTreeAttributes(
    ITreeAttribute tree,
    IWorldAccessor worldForResolving
  ) {
    base.FromTreeAttributes(tree, worldForResolving);
    Strain = tree.GetFloat("strain");
    Jammed = tree.GetBool("jammed");
    _reading = MpSegmentReading.TryReadFrom(tree, out var reading)
      ? reading
      : null;
    bool sheared = tree.GetBool("sheared");
    byte ends = DrawsEnds ? (byte)tree.GetInt("ends") : _ends;
    int support = tree.HasAttribute("support")
      ? tree.GetInt("support")
      : Undecided;
    bool changed = sheared != Sheared || ends != _ends;
    bool supportChanged = support != Support;
    Sheared = sheared;
    _ends = ends;
    Support = support;
    if (changed)
      ApplyParts();
    if (supportChanged && Api is ICoreClientAPI capi) {
      IBlockAccessor accessor = capi.World.BlockAccessor;
      accessor.MarkBlockDirty(Pos);
      foreach (BlockPos bevel in ShaftSupports.ThroughBevels(accessor, Pos))
        accessor.MarkBlockDirty(bevel);
    }
  }
}
