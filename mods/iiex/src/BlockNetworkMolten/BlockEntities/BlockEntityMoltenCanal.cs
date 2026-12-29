using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using ExpandedLib.Blocks;
using ExpandedLib.Helpers;
using ExpandedLib.Industry;
using ExpandedLib.Industry.Helpers;
using ExpandedLib.Industry.Metals;
using ExpandedLib.Industry.Molten;
using ExpandedLib.Networks;
using ExpandedLib.Registries;
using ExpandedLib.Rendering;
using ExpandedLib.Structures;
using IronIndustryExpanded.BlockNetworkMolten.Blocks;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.BlockNetworkMolten.BlockEntities;

/// <summary>
/// Block entity for all molten-canal blocks: a self-contained cell holding its own liquid metal.
/// A cell solidifies when its metal drops below the melting point, blocking flow until cleared.
/// </summary>
[BlockEntityRegister]
public class BlockEntityMoltenCanal
  : BlockEntityNetworkNode,
    IChiselableMolten,
    IMoltenCell,
    IMoltenSurface,
    IMoltenHeld,
    IDrawsShape {
  #region Network
  public override string NetworkType {
    get => "molten";
    set { }
  }

  /// <summary>This cell's metal capacity, in units: <see cref="IiexConfig.CanalDefaultUnitCapacity"/>.</summary>
  public virtual int MaxUnitCapacity => IiexValues.CanalDefaultUnitCapacity;

  /// <summary>Plain canals are not a flow source; the start cell overrides this to <c>true</c>.</summary>
  public virtual bool IsFlowSource => false;

  /// <summary>False: a levelling edge into a plain canal moves half the difference. Drain fittings
  /// (the tap) override this to <c>true</c> and take the whole difference, so a run empties
  /// into them.</summary>
  public virtual bool AcceptsSubMinimumFlow => false;

  /// <summary>False: a plain canal holds no mold. The tap overrides this to
  /// report a mold that is present, has room, and has not hardened, and the run within
  /// <c>IndustryValues.MoltenMoldDrawRadius</c> canal hops then drains toward it.</summary>
  public virtual bool IsOpenMold => false;

  /// <summary>Whole voxels this cell's metal bed lies below a level cell's: 0 for a level cell, more
  /// for each step of a slope runner.</summary>
  public virtual int Fall => 0;

  /// <summary>False: only the start is offered metal it must yield to; see
  /// <see cref="IMoltenCell.Pushed"/>.</summary>
  public virtual bool Pushed => false;

  /// <summary>Temperature of the cell's metal, liquid or set; null when empty. The tap
  /// overrides it to include the content parked under it.</summary>
  public virtual float? SurfaceTemperature =>
    CellAmount > 0 ? CellTemperature : null;

  /// <summary>Whether the cell's metal is liquid. The tap overrides it to include the
  /// content parked under it.</summary>
  public virtual bool SurfaceLiquid => CellAmount > 0 && !Solidified;

  private readonly MoltenHold _hold = new(ArrivalHeat.Mean, static () => { });

  /// <summary>Units of liquid (or, once latched, solidified) metal held by this cell.</summary>
  [Persist("cellAmount")]
  public int CellAmount {
    get => _hold.Units;
    protected set => _hold.Units = value;
  }

  /// <inheritdoc/>
  public virtual IReadOnlyList<MoltenHold> MoltenHolds => [_hold];

  /// <summary>Full code of the metal in this cell, e.g. "game:ingot-iron"; empty when empty.</summary>
  [Persist("cellMetalType")]
  public string CellMetalType {
    get => _hold.Metal;
    protected set => _hold.Metal = value;
  }

  /// <summary>This cell's metal temperature (deg C), updated on each thermal tick.</summary>
  [Persist("cellTemperature")]
  public float CellTemperature {
    get => _hold.Temperature;
    private set => _hold.Temperature = value;
  }

  // Client-only predicted fill from in-flight metal, for instant pour feedback.
  private float _pendingFillAmount;

  // The face letter a paddle stroke pushed this emptied cell toward, "" when none; and the units the
  // neighbour held once the stroke was done.
  [Persist("sweptSide")]
  private string _sweptSide = "";

  [Persist("sweptAmount")]
  private int _sweptAmount;

  /// <summary>Whether this cell's metal has solidified.</summary>
  [Persist("solidified")]
  public bool Solidified {
    get => _hold.IsSet;
    protected set => _hold.IsSet = value;
  }

  /// <summary>Always false: a canal is severed at one joint by its plate, never whole.</summary>
  public bool Sealed => false;

  private const string PlateLetters = "nesw";

  /// <summary>Letters (<c>n</c>, <c>e</c>, <c>s</c>, <c>w</c>, in that order) of the faces a driven-in plate
  /// stands at; empty when the cell holds no plate. A tree saved with the single letter of the one-plate
  /// cell loads as that plate.</summary>
  [Persist("plate")]
  public string PlateFace { get; protected set; } = "";

  /// <summary>Letters, in the order of <see cref="PlateFace"/>, of the plates that stand at a joint and are
  /// the forged plate; a plate whose letter is absent is the cast plate, as every plate saved before the forged
  /// one reads.</summary>
  [Persist("forgedplate")]
  public string ForgedPlateFace { get; protected set; } = "";

  /// <summary>Whether a plate stands at one of this cell's joints.</summary>
  public bool HasPlate => PlateFace.Length > 0;

  /// <summary>The faces plates stand at, in the order <c>n</c>, <c>e</c>, <c>s</c>, <c>w</c>; empty when the
  /// cell holds none.</summary>
  public BlockFacing[] PlateFacings =>
    [.. PlateFace.Select(c => BlockFacing.FromFirstLetter(c))];

  /// <summary>Whether a plate stands at <paramref name="face"/>.</summary>
  public bool HasPlateAt(BlockFacing face) => PlateFace.Contains(face.Code[0]);

  /// <inheritdoc/>
  public bool IsPlatedAt(BlockFacing face) => HasPlateAt(face);

  /// <summary>Whether the plate standing at <paramref name="face"/> is the forged plate; false when none
  /// stands there.</summary>
  public bool IsForgedPlateAt(BlockFacing face) =>
    HasPlateAt(face) && ForgedPlateFace.Contains(face.Code[0]);

  private string ForgedOf(string plates) =>
    new([.. plates.Where(c => ForgedPlateFace.Contains(c))]);

  private static string NormalizePlates(string? letters) =>
    new([.. PlateLetters.Where(c => letters?.Contains(c) == true)]);

  /// <summary>Whether this node severs connectivity: solidified.</summary>
  public override bool IsConnectionBroken() => Solidified;

  /// <summary>Whether this cell currently holds liquid (not solidified) metal.</summary>
  public bool HasMoltenMetal => !Solidified && CellAmount > 0f;

  /// <summary>Whether this cell holds no metal at all (neither liquid nor solidified).</summary>
  public bool IsCellEmpty => CellAmount <= 0;

  /// <summary>Thermal state of this cell's metal (liquid, cooling or hardened). Empty cells read
  /// liquid.</summary>
  public MoltenState CellState {
    get {
      if (Api?.World == null || CellAmount <= 0 || CellMetalType.Length == 0)
        return MoltenState.Liquid;
      Item? item = Api.World.GetItem(new AssetLocation(CellMetalType));
      if (item == null)
        return MoltenState.Liquid;
      float meltPoint = MoltenMetal.MeltingPointOf(
        Api.World,
        new ItemStack(item)
      );
      return MoltenMetal.Classify(CellTemperature, meltPoint, item.Code);
    }
  }

  /// <summary>Whether this cell's metal has cooled enough to be chiselled out.</summary>
  public bool IsHardened => CellState == MoltenState.Hardened;

  #region Incandescent block light
  /// <summary>Block-light value (0-24) this cell emits from its hot metal, in <see cref="HeatGlow.Light"/>'s
  /// steps; 0 when empty.</summary>
  public byte GlowLightLevel =>
    CellAmount > 0 ? HeatGlow.Light(CellTemperature, _lastGlow) : (byte)0;

  /// <summary>Takes the old light out and re-lights the block when the glow level differs from
  /// <paramref name="oldGlow"/>.</summary>
  private void RelightIfGlowChanged(byte oldGlow) {
    _lastGlow = _glow.Held(this, GlowLightLevel, oldGlow, RecheckGlow);
    if (Api?.Side == EnumAppSide.Server)
      GlowRelight.Apply(Api.World.BlockAccessor, oldGlow, _lastGlow, Pos);
  }

  private void RecheckGlow() {
    byte old = _lastGlow;
    RelightIfGlowChanged(old);
    if (_lastGlow != old)
      MarkDirty();
  }

  private readonly GlowHold _glow = new();
  private bool _glowSaved;
  private byte _lastGlow;

  /// <summary>The glow level the last relight published. Assigned whole on the main thread; the only glow the
  /// lighting thread may read, since <see cref="GlowLightLevel"/> walks live state.</summary>
  public byte LitGlow => _lastGlow;
  #endregion

  /// <summary>Whether this cell latches <see cref="Solidified"/> when its metal cools below the melting
  /// point.</summary>
  protected virtual bool SolidifiesWhenCold => true;

  /// <summary>Stands a plate at <paramref name="face"/> when none stands there, or draws that plate out
  /// when <paramref name="stand"/> is false, then re-registers the node so the graph splits or rejoins at
  /// that joint. <paramref name="forged"/> names the plate stood as the forged one and is ignored when drawing
  /// out. Server-side.</summary>
  public void SetPlate(BlockFacing face, bool stand, bool forged = false) {
    string letters = NormalizePlates(
      stand
        ? PlateFace + face.Code[0]
        : PlateFace.Replace(face.Code[0].ToString(), "")
    );
    if (PlateFace == letters)
      return;
    string forgedLetters = ForgedPlateFace.Replace(face.Code[0].ToString(), "");
    if (stand && forged)
      forgedLetters += face.Code[0];
    PlateFace = letters;
    ForgedPlateFace = NormalizePlates(forgedLetters);

    ResyncNetworkNode();
    RefreshOpenConnectorFaces();
    ReindexPlates();
    MarkDirty();
  }

  private void ReindexPlates() {
    if (Api != null)
      FreeCellReach.Refresh(Api.World.BlockAccessor, Pos);
  }

  /// <summary>Re-walks the graph at this position. Server-side only.</summary>
  protected void ResyncNetworkNode() {
    if (
      Api?.Side == EnumAppSide.Server
      && NetworkSystem != null
      && Api.World?.BlockAccessor is { } ba
    ) {
      NetworkSystem.RemoveNode(ba, Pos);
      NetworkSystem.AddNode(ba, Pos, NetworkType);
    }
  }
  #endregion

  #region Per-cell metal API
  /// <summary>Pushes up to <paramref name="amount"/> units of <paramref name="metal"/> into this cell,
  /// temperature-averaging with any metal already present. Server-side.</summary>
  /// <returns>The units accepted.</returns>
  public int PushMetal(int amount, ItemStack metal, IWorldAccessor world) =>
    PushMetalRaw(
      amount,
      metal.Collectible.Code.ToString(),
      MoltenMetal.GetTemperature(world, metal),
      world
    );

  public int PushMetalRaw(
    int amount,
    string type,
    float temperature,
    IWorldAccessor world
  ) {
    int accepted = _hold.Push(
      world,
      amount,
      type,
      temperature,
      MaxUnitCapacity,
      CanalCooling.Rate
    );
    if (accepted <= 0)
      return 0;

    _sweptSide = "";
    RelightIfGlowChanged(_lastGlow);
    MarkDirty();
    return accepted;
  }

  /// <summary>Whether this cell, emptied by a paddle stroke toward <paramref name="side"/>, stays empty
  /// on that side. Ends, and returns false from then on, once metal enters the cell or the neighbour
  /// holds more than the stroke left in it.</summary>
  /// <param name="side">The horizontal face of this cell, looking at the neighbour.</param>
  /// <param name="neighbourAmount">Units held by the neighbour at <paramref name="side"/>.</param>
  public bool HoldsBack(BlockFacing side, int neighbourAmount) {
    if (_sweptSide.Length == 0 || _sweptSide[0] != side.Code[0])
      return false;
    if (neighbourAmount > _sweptAmount) {
      _sweptSide = "";
      return false;
    }
    return true;
  }

  /// <summary>Pushes all of this cell's liquid, skin included, into the next cell toward
  /// <paramref name="face"/>, as much as it takes. A cell the push empties then holds back toward that
  /// side. Server-side.</summary>
  /// <param name="face">The horizontal face to push toward.</param>
  /// <returns><see cref="PaddleOutcome.Pushed"/> when any metal moved; otherwise the reason nothing did.</returns>
  public PaddleOutcome PushOn(BlockFacing face) {
    if (Solidified)
      return PaddleOutcome.Set;
    if (CellAmount <= 0)
      return PaddleOutcome.Empty;

    IBlockAccessor blocks = Api.World.BlockAccessor;
    BlockPos npos = Pos.AddCopy(face);
    var far = blocks.GetBlockEntity(npos) as BlockEntityMoltenCanal;
    if (HasPlateAt(face) || far?.HasPlateAt(face.Opposite) == true)
      return PaddleOutcome.Plated;
    if (
      !face.IsHorizontal
      || Block is not BlockNetworkNode node
      || !node.HasConnectorAt(blocks, Pos, face)
      || blocks.GetBlock(npos) is not BlockNetworkNode farNode
      || !farNode.HasConnectorAt(blocks, npos, face.Opposite)
    )
      return PaddleOutcome.NoJoint;
    if (far == null)
      return PaddleOutcome.NoTarget;
    if (far.Solidified)
      return PaddleOutcome.SetAhead;
    if (far.CellAmount > 0 && far.CellMetalType != CellMetalType)
      return MoltenMetal.IsSlag(far.CellMetalType)
        ? PaddleOutcome.SlagAhead
        : PaddleOutcome.MetalAhead;
    if (far.Fall < Fall)
      return PaddleOutcome.Uphill;

    int taken = far.PushMetalRaw(
      CellAmount,
      CellMetalType,
      CellTemperature,
      Api.World
    );
    if (taken <= 0)
      return PaddleOutcome.FullAhead;
    DrainMetal(taken);
    if (CellAmount <= 0) {
      EndPassed();
      _sweptSide = face.Code[..1];
      _sweptAmount = far.CellAmount;
    }
    return PaddleOutcome.Pushed;
  }

  /// <summary>Removes up to <paramref name="amount"/> liquid units from this cell. Returns the amount drained. Server-side.</summary>
  public int DrainMetal(int amount) {
    if (Solidified || CellAmount <= 0)
      return 0;

    byte oldGlow = _lastGlow;
    string metal = CellMetalType;
    float temperatureC = CellTemperature;
    int actual = _hold.Draw(amount);
    _drainedSinceTick += actual;
    if (CellAmount <= 0)
      ShowPassed(metal, temperatureC);

    RelightIfGlowChanged(oldGlow);
    MarkDirty();
    OnDrained(actual, metal, temperatureC);
    return actual;
  }

  /// <summary>Called after <see cref="DrainMetal"/> removed metal from this cell. Server-side.</summary>
  /// <param name="amount">Units removed; above 0.</param>
  /// <param name="metal">Code of the metal removed.</param>
  /// <param name="temperatureC">Temperature in C of the metal removed.</param>
  protected virtual void OnDrained(
    int amount,
    string metal,
    float temperatureC
  ) { }

  /// <summary>Raises this cell's temperature toward <paramref name="incomingTemp"/> without adding
  /// volume. Server-side.</summary>
  /// <returns>True when the temperature was raised.</returns>
  public bool SoakHeat(IWorldAccessor world, float incomingTemp) {
    if (!_hold.Soak(world, incomingTemp, CanalCooling.Rate))
      return false;

    RelightIfGlowChanged(_lastGlow);
    MarkDirty();
    return true;
  }

  /// <summary>Rebuilds the server temperature carrier after a world load (To/FromTreeAttributes only persist type + temperature).</summary>
  public void EnsureMetalStack(IWorldAccessor world) =>
    _hold.EnsureCarrier(world, CanalCooling.Rate);

  /// <summary>Server per-tick thermal update: refreshes the temperature and latches
  /// <see cref="Solidified"/> once the metal drops below its melting point.</summary>
  public virtual void UpdateThermal(IWorldAccessor world) {
    _drainedSinceTick = 0;
    if (CellAmount <= 0)
      return;

    byte oldGlow = _lastGlow;
    MoltenThermalChange change = _hold.UpdateThermal(
      world,
      CanalCooling.Rate,
      SolidifiesWhenCold
    );
    if (change != MoltenThermalChange.None)
      MarkDirty(change == MoltenThermalChange.Set);

    RelightIfGlowChanged(oldGlow);
  }
  #endregion

  #region Metal passing through

  // How long in ms an emptied cell is still drawn with the metal that left it: one server second, so a cell that is
  // filled and emptied each second stays lit and goes dark a second after the last of it.
  private const int PassedMs = 1000;

  [Persist("passedAmount")]
  private int _passedAmount;

  [Persist("passedMetal")]
  private string _passedMetal = "";

  [Persist("passedTemperature")]
  private float _passedTemperature;

  // Units drained since the network last ticked this cell.
  private int _drainedSinceTick;
  private long _passedTick;

  // Whether the cell is drawn by the metal that passed through it: it holds none itself.
  private bool DrawsPassed =>
    CellAmount <= 0 && _pendingFillAmount <= 0f && _passedAmount > 0;

  private void ShowPassed(string metal, float temperatureC) {
    if (Api?.Side != EnumAppSide.Server)
      return;
    EndPassed();
    _passedAmount = _drainedSinceTick;
    _passedMetal = metal;
    _passedTemperature = temperatureC;
    long tick = 0;
    tick = RegisterGameTickListener(
      _ => {
        if (tick == _passedTick)
          EndPassed();
      },
      PassedMs
    );
    _passedTick = tick;
  }

  private void EndPassed() {
    if (_passedTick != 0)
      UnregisterGameTickListener(_passedTick);
    _passedTick = 0;
    if (_passedAmount == 0)
      return;
    _passedAmount = 0;
    _passedMetal = "";
    _passedTemperature = 0f;
    MarkDirty();
  }

  #endregion

  #region Solidified clearing / drops (IChiselableMolten)

  // A solidified cell is the chiselable target once cooled past the hardened threshold.
  bool IChiselableMolten.HasChiselableContent => Solidified;
  bool IChiselableMolten.CanChiselOut => Solidified && IsHardened;
  bool IChiselableMolten.CanBreakOut => Solidified && CellAmount > 0;
  string? IChiselableMolten.ChiselBlockedError => "iiex-canaltoohot";

  ItemStack? IChiselableMolten.ChiselOut() => ClearSolidified(false);

  /// <summary>Server-side: chips the hardened metal out of this cell and rebuilds the run so it
  /// rejoins.</summary>
  /// <returns>The recoverable drop, or <c>null</c> off-server, when not solidified or when not hardened.</returns>
  public ItemStack? ClearSolidified() => ClearSolidified(true);

  /// <summary>Server-side: clears the solidified metal out of this cell and rebuilds the run so it
  /// rejoins.</summary>
  /// <param name="requireHardened">True to refuse metal still above the hardened threshold, as the chisel
  /// does; false to clear any solidified metal, as the crowbar does.</param>
  /// <returns>The recoverable drop, or <c>null</c> off-server, when not solidified, or when the metal is
  /// not hardened and <paramref name="requireHardened"/> holds.</returns>
  public ItemStack? ClearSolidified(bool requireHardened) {
    if (
      Api?.Side != EnumAppSide.Server
      || !Solidified
      || (requireHardened && !IsHardened)
    )
      return null;

    ItemStack? recovered = GetSolidifiedDrop(Api.World);
    _hold.Clear();
    MarkDirty();

    // Rebuilds to re-merge this cell with its neighbours.
    if (NetworkSystem != null && Api.World?.BlockAccessor is { } ba)
      NetworkSystem.RebuildFromRoot(ba, Pos, NetworkType);

    return recovered;
  }

  /// <summary>Whether breaking this canal would let still-liquid metal spill out.</summary>
  public bool WouldSpillOnRemoval() => !Solidified && CellAmount > 0f;

  /// <summary>The solid metal-bit drop for this solidified cell, or <c>null</c> when there is nothing to drop.</summary>
  public ItemStack? GetSolidifiedDrop(IWorldAccessor world) {
    if (!Solidified || CellAmount <= 0f || CellMetalType.Length == 0)
      return null;

    return MoltenChisel.BuildRecovery(
      world,
      new AssetLocation(CellMetalType),
      CellTemperature,
      (int)CellAmount
    );
  }
  #endregion

  #region Tesselation
  /// <summary>File name, under <c>shapes/molten/canal</c> and without extension, of the mesh this cell
  /// draws: the block's <c>type</c> variant.</summary>
  protected virtual string BaseShapeName => Block?.Variant["type"] ?? "";

  /// <inheritdoc/>
  public AssetLocation DrawnShape =>
    new("iiex", $"molten/canal/{BaseShapeName}");

  /// <summary>Faces with no canal neighbour, capped with an end-piece mesh; <c>null</c> when none.</summary>
  public BlockFacing[]? OpenConnectorFaces { get; set; }
  private readonly Dictionary<BlockFacing, MeshData> _cachedEndingMeshes = [];
  private readonly Dictionary<(BlockFacing, bool), MeshData> _plateMeshes = [];
  private MeshData? _baseMesh;

  public override bool OnTesselation(
    ITerrainMeshPool mesher,
    ITesselatorAPI tesselator
  ) {
    // Recomputes open faces on every tessellation; never trusts the cache alone.
    RefreshOpenConnectorFaces();

    // One cached mesh serves every canal piece of a given blocktype; rotation happens inside the
    // factory since Rotate mutates the mesh in place.
    _baseMesh = Api is not ICoreClientAPI capi
      ? null
      : ExMeshCache.GetOrCreate(
        capi,
        Block!,
        $"canalbase-{BaseShapeName}",
        () => {
          Shape? baseShape = ExMeshCache.LoadShape(
            Api,
            DrawnShape
              .Clone()
              .WithPathPrefixOnce("shapes/")
              .WithPathAppendixOnce(".json")
          );
          if (baseShape == null)
            return null;

          tesselator.TesselateShape(Block, baseShape, out MeshData built);
          if (Block?.Shape != null) {
            float rotX = Block.Shape.rotateX * GameMath.DEG2RAD;
            float rotY = Block.Shape.rotateY * GameMath.DEG2RAD;
            float rotZ = Block.Shape.rotateZ * GameMath.DEG2RAD;

            if (rotX != 0 || rotY != 0 || rotZ != 0)
              built.Rotate(new Vec3f(0.5f, 0.5f, 0.5f), rotX, rotY, rotZ);
          }
          return built;
        }
      );
    if (_baseMesh != null)
      mesher.AddMeshData(_baseMesh);

    if (OpenConnectorFaces != null) {
      foreach (var face in OpenConnectorFaces) {
        if (face.Axis == EnumAxis.Y)
          continue;
        if (!_cachedEndingMeshes.TryGetValue(face, out var endMesh)) {
          endMesh = MoltenMeshes.TesselateEndCap(Api, tesselator, Block!, face);
          if (endMesh == null)
            continue;
          _cachedEndingMeshes.Add(face, endMesh);
        }
        mesher.AddMeshData(endMesh);
      }
    }

    foreach (BlockFacing plate in PlateFacings) {
      bool forged = IsForgedPlateAt(plate);
      if (!_plateMeshes.TryGetValue((plate, forged), out var plateMesh)) {
        plateMesh = MoltenMeshes.TesselatePlate(
          Api,
          tesselator,
          Block!,
          plate,
          forged
        );
        if (plateMesh == null)
          continue;
        _plateMeshes.Add((plate, forged), plateMesh);
      }
      mesher.AddMeshData(plateMesh);
    }

    base.OnTesselation(mesher, tesselator);
    return true;
  }
  #endregion

  #region Rendering
  protected MoltenRenderer? _renderer;

  // Orientation the molten-surface renderer was last built for.
  private string? _rendererOrientation;

  public override void Initialize(ICoreAPI api) {
    base.Initialize(api);
    if (!_glowSaved)
      _lastGlow = GlowLightLevel;
    _glow.Resume(this, RecheckGlow);
    if (api.Side == EnumAppSide.Server)
      EndPassed();

    RefreshOpenConnectorFaces();

    if (api.Side == EnumAppSide.Client) {
      InitRenderer((ICoreClientAPI)api);
      UpdateRenderer();
    }
  }

  /// <summary>Rebuilds the molten-surface renderer and the capped open faces against the new block's
  /// shape.</summary>
  public override void OnExchanged(Block block) {
    base.OnExchanged(block);

    _plateMeshes.Clear();
    RefreshOpenConnectorFaces();

    if (
      Api is ICoreClientAPI capi
      && block.Variant["orientation"] != _rendererOrientation
    ) {
      _renderer?.Dispose();
      _renderer = null;
      InitRenderer(capi);
      UpdateRenderer();
    }
  }

  private void RefreshOpenConnectorFaces() {
    if (
      Api?.World?.BlockAccessor == null
      || Block is not BlockNetworkNode netBlock
    ) {
      OpenConnectorFaces = null;
      return;
    }

    if (NetworkSystem == null) {
      OpenConnectorFaces = null;
      return;
    }

    BlockFacing[] open = NetworkSystem.GetOpenConnectorFaces(
      Api.World.BlockAccessor,
      Pos,
      netBlock
    );
    // A neighbour's plate closes the joint from its side; this cell draws no cap there either.
    // Set metal severs the flow at a joint, and the two pieces still stand joined.
    open =
    [
      .. open.Where(face =>
        Api.World.BlockAccessor.GetBlockEntity(Pos.AddCopy(face))
          is not BlockEntityMoltenCanal across
        || !across.HasPlateAt(face.Opposite)
          && !(
            (Solidified || across.Solidified)
            && across.Block is BlockMoltenCanal piece
            && piece.HasConnectorAt(face.Opposite)
          )
      ),
    ];
    OpenConnectorFaces = open.Length > 0 ? open : null;
  }

  /// <summary>Height in voxels, in this cell, of the metal surface as drawn now; null when the block is no canal.</summary>
  internal float? MetalSurfaceVoxels =>
    (Block as BlockMoltenCanal)?.MetalSurface.Fill is { } fill
      ? MoltenFeet.Surface(fill.From, fill.Rise, DisplayRatio)
      : null;

  /// <summary>Creates the molten-fill renderer from the block's surface file. Override to customise the fill geometry.</summary>
  protected virtual void InitRenderer(ICoreClientAPI capi) {
    if (Block is not BlockMoltenCanal canal)
      return;

    SurfaceRegion surface = canal.MetalSurface;
    float rotY = (Block.Shape?.rotateY ?? 0f) * GameMath.DEG2RAD;

    _renderer = BuildSurface(
      capi,
      Pos,
      [.. surface.Boxes],
      rotY,
      surface.Fill!.From / 16f,
      surface.Fill.Rise
    );
    _rendererOrientation = Block.Variant["orientation"];
    capi.Event.RegisterRenderer(_renderer, EnumRenderStage.Opaque);
  }

  /// <summary>Creates the surface renderer of a canal cell: every footprint box is drawn at once, so the arms of a bend, junction or start stand as one surface at any fill.</summary>
  internal static MoltenRenderer BuildSurface(
    ICoreClientAPI capi,
    BlockPos pos,
    Cuboidf[] boxes,
    float rotY,
    float fillStartY,
    float fillHeightLevels
  ) => new(pos, capi, boxes, rotY, fillStartY, fillHeightLevels, combine: true);

  /// <summary>The units the cell's drawn surface rises over, from its bed to its banks: a canal cell's capacity for every kind, so joined cells holding equal units draw level.</summary>
  protected static int RenderCapacity => IiexValues.CanalDefaultUnitCapacity;

  /// <summary>The share of <see cref="RenderCapacity"/> the cell's drawn surface stands at, pending fill included, 0 to
  /// 1; an empty cell stands at the metal that ran through it in the last second.</summary>
  internal float DisplayRatio =>
    RenderCapacity > 0
      ? GameMath.Clamp(
        (DrawsPassed ? _passedAmount : CellAmount + _pendingFillAmount)
          / RenderCapacity,
        0f,
        1f
      )
      : 0f;

  /// <summary>Pushes this cell's fill ratio, temperature and metal stack into the renderer. Override to add custom render state.</summary>
  protected virtual void UpdateRenderer() {
    if (_renderer == null)
      return;

    _renderer.FillRatio = DisplayRatio;
    _renderer.Temperature = DrawsPassed ? _passedTemperature : CellTemperature;

    _renderer.MetalStack = MoltenHold.StackOf(
      Api.World,
      DrawsPassed ? _passedMetal : CellMetalType,
      _renderer.MetalStack
    );
  }

  /// <summary>Client-side: shows in-flight poured metal immediately, before the server confirms.</summary>
  public void ShowPendingFill(float amount) {
    _pendingFillAmount = amount;
    UpdateRenderer();
  }

  public override void OnBlockRemoved() {
    GlowRelight.Clear(this, _glow, ref _lastGlow, Pos);
    _renderer?.Dispose();
    _renderer = null;
    FreeCellReach.Forget(Pos);
    base.OnBlockRemoved();
  }

  public override void OnBlockUnloaded() {
    _renderer?.Dispose();
    _renderer = null;
    FreeCellReach.Forget(Pos);
    base.OnBlockUnloaded();
  }
  #endregion

  #region Serialization / info

  public override void FromTreeAttributes(
    ITreeAttribute tree,
    IWorldAccessor worldForResolving
  ) {
    string oldPlate = PlateFace;
    string drawnBefore = DrawnKey;
    base.FromTreeAttributes(tree, worldForResolving);
    PlateFace = NormalizePlates(PlateFace);
    ForgedPlateFace = ForgedOf(PlateFace);

    // Invariant: an empty cell is never solidified.
    if (CellAmount <= 0f) {
      Solidified = false;
      CellMetalType = "";
    }

    _pendingFillAmount = 0f;

    RefreshOpenConnectorFaces();
    ReindexPlates();
    UpdateRenderer();

    byte glowBefore = _lastGlow;
    if (_glow.Load(tree, out byte saved)) {
      _lastGlow = saved;
      _glowSaved = true;
    } else
      _lastGlow = GlowLightLevel;
    if (Api?.Side != EnumAppSide.Client)
      return;
    GlowRelight.Follow(this, glowBefore, _lastGlow, Pos);
    if (oldPlate != PlateFace)
      RedrawPlateJoints(oldPlate);
    if (DrawnKey != drawnBefore)
      Api.World.BlockAccessor.MarkBlockDirty(Pos);
  }

  /// <summary>What the cell's mesh draws: its piece, plates and open ends. A change synced to the client redraws
  /// the cell there.</summary>
  protected virtual string DrawnKey =>
    $"{BaseShapeName}|{PlateFace}|{ForgedPlateFace}|{string.Concat((OpenConnectorFaces ?? []).Select(f => f.Code[0]))}";

  public override void ToTreeAttributes(ITreeAttribute tree) {
    base.ToTreeAttributes(tree);
    _glow.Save(tree, _lastGlow);
  }

  // The neighbours across the old and new plate faces redraw, so their end caps follow the joint.
  private void RedrawPlateJoints(string oldPlate) {
    foreach (char letter in oldPlate + PlateFace)
      Api.World.BlockAccessor.MarkBlockDirty(
        Pos.AddCopy(BlockFacing.FromFirstLetter(letter))
      );
  }

  public override void GetBlockInfo(IPlayer forPlayer, StringBuilder dsc) {
    base.GetBlockInfo(forPlayer, dsc);

    Item? skullMetal =
      Solidified && !IsHardened && CellMetalType.Length > 0
        ? Api.World.GetItem(new AssetLocation(CellMetalType))
        : null;
    if (skullMetal != null) {
      float chiselBelow =
        MetalRegistry.HardenedThresholdOf(skullMetal.Code)
        * MoltenMetal.MeltingPointOf(Api.World, new ItemStack(skullMetal));
      dsc.AppendLine(
        Lang.Get(
          "iiex:canal-skull",
          CellAmount,
          MoltenMetal.DisplayName(CellMetalType),
          ExMeasure.Temperature(CellTemperature),
          ExMeasure.Temperature(chiselBelow)
        )
      );
      return;
    }

    if (Solidified) {
      string solidMetalName = MoltenMetal.DisplayName(CellMetalType);
      dsc.AppendLine(
        Lang.Get(
          "iiex:canal-solidified",
          CellAmount,
          MaxUnitCapacity,
          solidMetalName,
          MoltenMetal.FormatTemperature(CellTemperature)
        )
      );
      return;
    }

    if (CellAmount <= 0f) {
      dsc.AppendLine(Lang.Get("iiex:canal-empty"));
    } else {
      string metalName = MoltenMetal.DisplayName(CellMetalType);
      string state = Lang.Get(
        CellState switch {
          MoltenState.Liquid => "iiex:metalstate-liquid",
          MoltenState.Hardened => "iiex:metalstate-hardened",
          _ => "iiex:metalstate-cooling",
        }
      );
      dsc.AppendLine(
        Lang.Get(
          "iiex:canal-content2",
          CellAmount,
          MaxUnitCapacity,
          metalName,
          state,
          MoltenMetal.FormatTemperature(CellTemperature)
        )
      );
    }
  }

  #endregion
}
