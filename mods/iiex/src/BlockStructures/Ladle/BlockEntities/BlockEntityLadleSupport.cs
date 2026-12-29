using System.Text;
using ExpandedLib;
using ExpandedLib.Blocks;
using ExpandedLib.FastForwarding;
using ExpandedLib.Helpers;
using ExpandedLib.Industry;
using ExpandedLib.Industry.Helpers;
using ExpandedLib.Industry.Molten;
using ExpandedLib.Registries;
using ExpandedLib.Rendering;
using ExpandedLib.Structures;
using IronIndustryExpanded.BlockNetworkMolten.Blocks;
using IronIndustryExpanded.BlockStructures.Ladle.Blocks;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;

namespace IronIndustryExpanded.BlockStructures.Ladle.BlockEntities;

/// <summary>
/// Block entity of a ladle's input support: its launder is one molten cell of the canal's capacity, filled by a
/// furnace tap over it or each second from the canal end standing against the support's outer face, and drained by the
/// ladle.
/// </summary>
[BlockEntityRegister]
public class BlockEntityLadleSupport : ExBlockEntity, IChiselableMolten {
  /// <summary>Creates the support and the tick that fills the launder and cools it once a second.</summary>
  public BlockEntityLadleSupport() {
    _stream = new MoltenStream(this) {
      Spout = () => LipSpoutAt(LaunderFill),
      Foot = () => LadleFoot,
    };
    Behaviors.Add(new BEBehaviorFastForward(this, _ => Tick(), 1000));
  }

  /// <summary>The launder's molten cell, or <c>null</c> before the entity is initialised.</summary>
  public BEBehaviorMoltenCell? Launder => GetBehavior<BEBehaviorMoltenCell>();

  /// <summary>Whether every construction stage is built; an unfinished support takes nothing from a canal and gives
  /// nothing to its ladle.</summary>
  public bool IsBuilt => StructureStanding.Of(this).IsBuilt;

  /// <summary>The index of the last construction stage built, 0 before any stage is paid.</summary>
  public int Stage => StructureStanding.Of(this).StageIndex;

  /// <summary>Whether the launder stage is built, so the ladle draws the launder section on this side.</summary>
  public bool LaunderBuilt =>
    StructureStanding.Of(this).Reached(BlockLadleSupport.LaunderStage);

  /// <summary>The face the support looks at, toward its ladle.</summary>
  public BlockFacing? FacingLadle =>
    ExOrientation.FacingFromSide(Block?.Variant?["side"]);

  /// <summary>The face an incoming canal joins the launder on, the one away from the ladle.</summary>
  public BlockFacing? OuterFace => FacingLadle?.Opposite;

  /// <summary>Whether the stop of fire clay closes the launder's outer end: every stage is built, the cell beyond the
  /// outer face is in a loaded chunk and no canal there opens into that face.</summary>
  public bool EndClosed =>
    IsBuilt && !OuterCellUnloaded && JoinedCanal() == null;

  private bool OuterCellUnloaded =>
    Api != null
    && OuterFace is { } face
    && Api.World.BlockAccessor.GetChunkAtBlockPos(Pos.AddCopy(face)) == null;

  // How far in voxels the stop reaches into the groove from the outer face.
  private const float StopDepth = 2f;
  private static readonly string[] StopElements =
  [
    BlockLadleSupport.StopElement,
  ];

  private bool _surfaceStopped;
  private bool _launderDrawn;
  private readonly MoltenStream _stream;
  private MoltenRenderer? _renderer;

  /// <summary>The launder as what a furnace tap over it pours into. It takes nothing while the metal in it has set,
  /// while it holds another metal or is full, or while its ladle is full; a pour of the metal it holds that it cannot
  /// take warms that metal to the pour's temperature.</summary>
  internal ILiquidMetalSink TapSink => _tapSink ??= new LaunderSink(this);

  private LaunderSink? _tapSink;

  private bool LadleFull =>
    Ladle is { } ladle && ladle.Held >= BlockEntityLadle.Capacity;

  /// <summary>Height in voxels, in the support's cell frame, of the launder's metal surface.</summary>
  internal float SurfaceVoxels => SurfaceY(LaunderFill);

  // Apart from the entity: a sink on the block entity would also take a held crucible's pour, on every cell of the
  // support.
  internal sealed class LaunderSink(BlockEntityLadleSupport support)
    : ILiquidMetalSink {
    public bool CanReceiveAny =>
      support.Launder is { Solidified: false } cell
      && cell.CellAmount < cell.MaxUnitCapacity
      && !support.LadleFull;

    public bool CanReceive(ItemStack metal) => CanReceiveAny && Matches(metal);

    public void BeginFill(Vec3d hitPosition) { }

    public void OnPourOver() { }

    public void ReceiveLiquidMetal(
      ItemStack metal,
      ref int amount,
      float temperature
    ) {
      if (support.Launder is not { Solidified: false } cell || !Matches(metal))
        return;
      IWorldAccessor world = support.Api.World;
      if (CanReceive(metal))
        amount -= cell.PushMetalRaw(
          amount,
          metal.Collectible.Code.ToString(),
          temperature,
          world
        );
      if (amount > 0)
        cell.SoakHeat(world, temperature);
    }

    private bool Matches(ItemStack metal) =>
      support.Launder is { } cell
      && (
        cell.CellAmount <= 0
        || cell.CellMetalType == metal.Collectible.Code.ToString()
      );
  }

  /// <summary>The launder's lip in the support's frame at its emptiest surface, where its bed ends over the ladle's
  /// bath.</summary>
  private static readonly MoltenSpout LipSpout = new(
    new Vec3f(30f, SurfaceStart, 8f),
    BathFloor,
    1.5f,
    2f
  );

  // Height of the ladle's bath floor in the support's frame, and how far the bath rises from it, in voxels.
  private const float BathFloor = -4.5f;
  private static float BathRise => BlockLadle.MetalSurface.Fill!.Travel;

  // The launder's groove: z between the clay walls; the bed's top is the surface's start and the walls' reach above it
  // is the surface's rise. The metal's lowest surface stands 0.05 voxel over the bed.
  private const float BedTop = 14f;
  private const float WallReach = 1.5f;
  private const float SurfaceStart = BedTop + 0.05f;

  // MoltenSurfaceRenderer takes 0.01 voxel off the rise it is given.
  private const float SurfaceRise = WallReach - 0.01f;

  /// <summary>The launder's molten surface in the support's frame: from the far face over the bed and on past its end
  /// to the far edge of the lip's stream box, between the clay walls.</summary>
  internal static readonly Cuboidf Groove = new(
    0f,
    0f,
    LipSpout.Lip.Z - LipSpout.Depth / 2f,
    LipSpout.Lip.X + LipSpout.Width / 2f,
    16f,
    LipSpout.Lip.Z + LipSpout.Depth / 2f
  );

  /// <summary>Height in voxels of the launder's metal surface at a fill.</summary>
  /// <param name="fill">The launder's amount over its capacity, 0 to 1.</param>
  internal static float SurfaceY(float fill) =>
    SurfaceStart + fill * SurfaceRise;

  // How far in voxels the stream's top stands under the surface that covers it, so the two faces never share a plane.
  internal const float StreamSink = 0.03f;

  private MoltenSpout _lipSpout = LipSpout;

  /// <summary>The lip <see cref="StreamSink"/> under the surface for <paramref name="fill"/>: the same instance while the
  /// height holds, a new one when it moves, so the surface covers the stream's top at every fill.</summary>
  internal MoltenSpout LipSpoutAt(float fill) {
    float y = SurfaceY(fill) - StreamSink;
    if (_lipSpout.Lip.Y != y)
      _lipSpout = LipSpout with {
        Lip = new Vec3f(LipSpout.Lip.X, y, LipSpout.Lip.Z),
      };
    return _lipSpout;
  }

  /// <summary>The launder's molten surface: <see cref="Groove"/>, begun at the stop's inner face while the end is
  /// closed.</summary>
  private static Cuboidf SurfaceOver(bool endClosed) {
    Cuboidf box = Groove.Clone();
    if (endClosed)
      box.X1 = StopDepth;
    return box;
  }

  // Units the ladle drew since this support's last tick, and the units it drew in the second before that tick.
  private int _drawnSinceTick;
  private string _drawnMetal = "";
  private float _drawnTemperatureC;
  private int _passed;

  /// <summary>Share of the launder its surface is drawn at: the metal it holds or the metal that ran through it in the
  /// last second, whichever is more, 0 to 1.</summary>
  private float LaunderFill =>
    Launder is { MaxUnitCapacity: > 0 } cell
      ? GameMath.Clamp(
        (float)System.Math.Max(cell.CellAmount, _passed) / cell.MaxUnitCapacity,
        0f,
        1f
      )
      : 0f;

  /// <summary>Whether the launder's lip pours into the ladle's bath: the ladle drew metal from it in the second before
  /// this support's last tick.</summary>
  public bool Pouring => _stream.Pouring;

  /// <summary>The ladle this support looks at, or <c>null</c> when none stands there.</summary>
  private BlockEntityLadle? Ladle =>
    Api != null && FacingLadle is { } facing
      ? BlockEntityLadle.At(
        Api.World.BlockAccessor,
        Pos.AddCopy(facing, 2).Down()
      )
      : null;

  private float? LadleFoot =>
    Ladle is { } ladle ? BathFloor + BathRise * ladle.Level : null;

  /// <summary>Counts metal the ladle drew from the launder; the lip's stream and the launder's surface show it from
  /// this support's next tick for one second. Server-side.</summary>
  /// <param name="units">Units drawn, above 0.</param>
  /// <param name="metal">Code of the metal drawn.</param>
  /// <param name="temperatureC">Temperature in C of the metal drawn.</param>
  public void CountDrawn(int units, string metal, float temperatureC) {
    _drawnSinceTick += units;
    _drawnMetal = metal;
    _drawnTemperatureC = temperatureC;
  }

  private void SettleDrawn() {
    _stream.Update(_drawnSinceTick > 0, _drawnMetal, _drawnTemperatureC);
    if (_passed != _drawnSinceTick) {
      _passed = _drawnSinceTick;
      MarkDirty();
    }
    _drawnSinceTick = 0;
  }

  public override void FromTreeAttributes(
    ITreeAttribute tree,
    IWorldAccessor worldForResolving
  ) {
    base.FromTreeAttributes(tree, worldForResolving);
    byte before = _lastGlow;
    if (_glow.Load(tree, out byte saved)) {
      _lastGlow = saved;
      _glowSaved = true;
    }
    if (Api?.Side == EnumAppSide.Client)
      RefreshSurface();
    GlowRelight.Follow(this, before, _lastGlow, Pos);
    if (LaunderBuilt == _launderDrawn)
      return;
    _launderDrawn = LaunderBuilt;
    if (
      Api != null
      && FacingLadle is { } facing
      && BlockEntityLadle.At(
        Api.World.BlockAccessor,
        Pos.AddCopy(facing, 2).Down()
      )
        is { } ladle
    )
      ladle.RefreshDrawn();
  }

  public override void ToTreeAttributes(ITreeAttribute tree) {
    base.ToTreeAttributes(tree);
    _glow.Save(tree, _lastGlow);
  }

  protected override void DeclareState(ExBlockState state) {
    _stream.Declare(state, "lip");
    state.Int("launderPassed", () => _passed, units => _passed = units);
  }

  public override void Initialize(ICoreAPI api) {
    base.Initialize(api);
    if (
      Launder is { } cell
      && cell.MaxUnitCapacity != IiexValues.CanalDefaultUnitCapacity
    )
      cell.SetCapacity(IiexValues.CanalDefaultUnitCapacity);
    if (!_glowSaved)
      _lastGlow = GlowLightLevel;
    _glow.Resume(this, RecheckGlow);
    if (api is ICoreClientAPI capi) {
      BuildSurface(capi);
      RegisterGameTickListener(_ => RefreshSurface(), 1000);
    } else
      SettleDrawn();
  }

  private void BuildSurface(ICoreClientAPI capi) {
    DisposeSurface();
    if (this.IsOverAir())
      return;
    _surfaceStopped = EndClosed;
    _renderer = new MoltenRenderer(
      Pos,
      capi,
      [SurfaceOver(_surfaceStopped)],
      (Block.Shape?.rotateY ?? 0f) * GameMath.DEG2RAD,
      SurfaceStart / 16f,
      WallReach,
      combine: true
    );
    capi.Event.RegisterRenderer(_renderer, EnumRenderStage.Opaque);
    _stream.Build();
    RefreshSurface();
  }

  public override void OnExchanged(Block block) {
    base.OnExchanged(block);
    if (Api is ICoreClientAPI capi)
      BuildSurface(capi);
  }

  /// <summary>Sets the launder's metal drawing to what the cell holds, or to what runs through it while it holds
  /// none, and the lip's stream. Client only.</summary>
  private void RefreshSurface() {
    _stream.Refresh();
    if (_renderer == null || Launder is not { } cell)
      return;
    if (Api is ICoreClientAPI capi && EndClosed != _surfaceStopped) {
      BuildSurface(capi);
      return;
    }
    bool holds = cell.CellAmount > 0;
    string metal =
      holds ? cell.CellMetalType
      : _passed > 0 ? _stream.Metal
      : "";
    _renderer.MetalStack = MoltenHold.StackOf(
      Api.World,
      metal,
      _renderer.MetalStack
    );
    _renderer.Temperature = holds ? cell.CellTemperature : _stream.Temperature;
    _renderer.FillRatio = LaunderFill;
  }

  public override bool OnTesselation(
    ITerrainMeshPool mesher,
    ITesselatorAPI tesselator
  ) {
    if (
      Api is ICoreClientAPI capi
      && EndClosed
      && ExMeshCache.GetOrCreate(
        capi,
        Block,
        "launderstop",
        () => StopMesh(tesselator)
      )
        is { } stop
    )
      mesher.AddMeshData(stop);
    return base.OnTesselation(mesher, tesselator);
  }

  private MeshData? StopMesh(ITesselatorAPI tesselator) {
    if (
      ExMeshCache.LoadShape(Api, ExMeshCache.ShapePathOf(Block))
      is not { } shape
    )
      return null;
    tesselator.TesselateShape(
      Block,
      ExShapeElements.Pruned(shape, StopElements),
      out MeshData mesh
    );
    ExMesh.RotateByShape(mesh, Block);
    return mesh;
  }

  public override void OnBlockRemoved() {
    GlowRelight.Clear(this, _glow, ref _lastGlow, Pos);
    DisposeSurface();
    base.OnBlockRemoved();
  }

  public override void OnBlockUnloaded() {
    DisposeSurface();
    base.OnBlockUnloaded();
  }

  private void DisposeSurface() {
    _renderer?.Dispose();
    _renderer = null;
    _stream.Dispose();
  }

  #region Incandescent block light

  private readonly GlowHold _glow = new();
  private bool _glowSaved;
  private byte _lastGlow;

  /// <summary>The glow level the last relight published. Assigned whole on the main thread; the only glow the
  /// lighting thread may read, since <see cref="GlowLightLevel"/> walks live state.</summary>
  public byte LitGlow => _lastGlow;

  /// <summary>Block-light value (0-24) the launder's metal emits, in <see cref="HeatGlow.Light"/>'s steps; 0 when
  /// the launder is empty.</summary>
  public byte GlowLightLevel =>
    Launder is { CellAmount: > 0 } cell
      ? HeatGlow.Light(cell.CellTemperature, _lastGlow)
      : (byte)0;

  private void UpdateGlow() {
    byte old = _lastGlow;
    _lastGlow = _glow.Held(this, GlowLightLevel, old, RecheckGlow);
    if (Api?.Side == EnumAppSide.Server)
      GlowRelight.Apply(Api.World.BlockAccessor, old, _lastGlow, Pos);
  }

  private void RecheckGlow() {
    byte old = _lastGlow;
    UpdateGlow();
    if (_lastGlow != old)
      MarkDirty();
  }

  #endregion

  /// <summary>Fills the launder from the canal end against the outer face, up to one flow rate of its metal, and
  /// cools the launder, then has the ladle draw it and settles what the stream and the surface show for the next second;
  /// nothing is taken before the last construction stage, nor across a plate, nor from a canal that is empty, solidified or
  /// sealed, or holds another metal than the launder.</summary>
  public void Tick() {
    if (Launder is not { } cell)
      return;
    if (IsBuilt)
      PullFromCanal(cell);
    cell.EnsureMetalStack(Api.World);
    cell.UpdateThermal(Api.World);
    UpdateGlow();
    Ladle?.Pull();
    SettleDrawn();
  }

  #region Chisel-out (IChiselableMolten)

  bool IChiselableMolten.HasChiselableContent =>
    Launder is { Solidified: true };

  bool IChiselableMolten.CanChiselOut =>
    Launder is { Solidified: true, IsHardened: true };

  bool IChiselableMolten.CanBreakOut =>
    Launder is { Solidified: true, CellAmount: > 0 };

  string? IChiselableMolten.ChiselBlockedError => "iiex-canaltoohot";

  /// <summary>Server-side: empties the set launder, returning its metal as bits of 5 units.</summary>
  /// <returns>The recovery stack; <c>null</c> off the server or when the launder holds no set metal.</returns>
  public ItemStack? ChiselOut() {
    if (
      Api?.Side != EnumAppSide.Server
      || Launder is not { Solidified: true } cell
    )
      return null;
    ItemStack? recovered = cell.GetRecoveryDrop(Api.World);
    cell.ClearContents();
    UpdateGlow();
    return recovered;
  }

  #endregion

  /// <summary>The position of the canal whose end opens into the outer face, by the rule under which the canal draws
  /// no end cap there; otherwise <c>null</c>.</summary>
  private BlockPos? JoinedCanal() {
    if (Api == null || OuterFace is not { } face)
      return null;
    BlockPos from = Pos.AddCopy(face);
    IBlockAccessor accessor = Api.World.BlockAccessor;
    return
      accessor.GetBlock(from) is BlockMoltenCanal canal
      && canal.HasConnectorAt(face.Opposite)
      && canal.IsValidNonNetworkConnection(accessor, from, Block, face.Opposite)
      ? from
      : null;
  }

  /// <summary>The joined canal's cell when it offers liquid metal to the launder, with no plate at the joint;
  /// otherwise <c>null</c>.</summary>
  private IMoltenCell? OfferingCanal() =>
    JoinedCanal() is { } from
    && OuterFace is { } face
    && Api.World.BlockAccessor.GetBlock(from) is BlockMoltenCanal canal
    && canal.HasConnectorAt(Api.World.BlockAccessor, from, face.Opposite)
    && Api.World.BlockAccessor.GetBlockEntity(from) is IMoltenCell src
    && !src.Solidified
    && !src.Sealed
    && src.CellAmount > 0
      ? src
      : null;

  /// <summary>The line naming the launder's metal that the <paramref name="ladle"/>'s bath takes none of, and why.</summary>
  /// <returns>The line; <c>null</c> when the launder holds no liquid metal or the bath would take it.</returns>
  public string? WaitingLine(BlockEntityLadle ladle) =>
    IsBuilt
    && Launder is { HasMoltenMetal: true } cell
    && ladle.RefusalKey(cell.CellMetalType) is { } key
      ? Lang.Get(
        key,
        MoltenMetal.DisplayName(cell.CellMetalType),
        ladle.Metal is { } held
          ? MoltenMetal.DisplayName(held.Collectible.Code.ToString())
          : ""
      )
      : null;

  /// <summary>The line an open furnace tap over the support shows when it offers <paramref name="metalCode"/> and
  /// none of it can go in: the launder's metal has set, the ladle is full, the launder holds another metal, or the
  /// launder is full behind a ladle holding another.</summary>
  /// <returns>The line; <c>null</c> for any other state.</returns>
  internal string? TapWaitingLine(string metalCode) {
    if (Launder is not { } cell)
      return null;
    if (LaunderSetLine() is { } set)
      return set;
    string offered = MoltenMetal.DisplayName(metalCode);
    if (LadleFull)
      return Lang.Get(IiexLang.LadleWaitsFurnaceFull, offered);
    if (cell.CellAmount > 0 && cell.CellMetalType != metalCode)
      return Lang.Get(
        IiexLang.LadleWaitsFurnaceLaunder,
        offered,
        MoltenMetal.DisplayName(cell.CellMetalType)
      );
    return
      cell.CellAmount >= cell.MaxUnitCapacity
      && Ladle is { Metal: { } held } ladle
      && ladle.RefusalKey(metalCode) == IiexLang.LadleWaitsLaunderMetal
      ? Lang.Get(
        IiexLang.LadleWaitsFurnaceMetal,
        offered,
        MoltenMetal.DisplayName(held.Collectible.Code.ToString())
      )
      : null;
  }

  /// <summary>The line saying the launder's metal has set, and what breaks it out.</summary>
  /// <returns>The line; <c>null</c> when the launder is not built, is empty or holds liquid metal.</returns>
  private string? LaunderSetLine() =>
    Launder is { Solidified: true } ? Lang.Get(IiexLang.LadleLaunderSet) : null;

  /// <summary>The line naming the canal's metal that the launder takes none of because it holds another.</summary>
  /// <returns>The line; <c>null</c> when no canal offers metal or the launder would take it.</returns>
  public string? CanalWaitingLine() =>
    IsBuilt
    && OfferingCanal() is { } src
    && Launder is { HasMoltenMetal: true } cell
    && cell.CellMetalType != src.CellMetalType
      ? Lang.Get(
        IiexLang.LadleWaitsCanalLaunder,
        MoltenMetal.DisplayName(src.CellMetalType),
        MoltenMetal.DisplayName(cell.CellMetalType)
      )
      : null;

  public override void GetBlockInfo(IPlayer forPlayer, StringBuilder dsc) {
    base.GetBlockInfo(forPlayer, dsc);
    if (LaunderSetLine() is { } set)
      dsc.AppendLine(set);
    if (CanalWaitingLine() is { } canal)
      dsc.AppendLine(canal);
    if (
      FacingLadle is { } facing
      && BlockEntityLadle.At(
        Api.World.BlockAccessor,
        Pos.AddCopy(facing, 2).Down()
      )
        is { } ladle
      && WaitingLine(ladle) is { } line
    )
      dsc.AppendLine(line);
  }

  private void PullFromCanal(BEBehaviorMoltenCell cell) {
    if (OfferingCanal() is not { } src)
      return;

    int accepted = cell.PushMetalRaw(
      System.Math.Min(src.CellAmount, IndustryValues.MoltenFlowRate),
      src.CellMetalType,
      src.CellTemperature,
      Api.World
    );
    if (accepted > 0)
      src.DrainMetal(accepted);
  }
}
