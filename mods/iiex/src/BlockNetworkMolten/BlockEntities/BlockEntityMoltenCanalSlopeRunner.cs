using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using ExpandedLib;
using ExpandedLib.Blocks;
using ExpandedLib.FastForwarding;
using ExpandedLib.Helpers;
using ExpandedLib.Industry;
using ExpandedLib.Industry.Helpers;
using ExpandedLib.Industry.Molten;
using ExpandedLib.Machines;
using ExpandedLib.Registries;
using ExpandedLib.Rendering;
using IronIndustryExpanded.BlockNetworkMolten.Blocks;
using IronIndustryExpanded.BlockStructures.Casting.BlockEntities;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.BlockNetworkMolten.BlockEntities;

/// <summary>The slope runner's principal. Each second it pours the drop's metal into the canal start under the
/// lip, hands each step's metal on to the next at a connection's rate (<see cref="IndustryValues.MoltenFlowRate"/>),
/// the drop first, and draws the level canal cell at the inlet into step 1; so a pour reaches the start ten seconds
/// after it enters and the steps empty when it stops. With no start under the lip the metal stays in the steps.</summary>
[BlockEntityRegister]
public class BlockEntityMoltenCanalSlopeRunner
  : ExBlockEntity,
    IChiselableMolten,
    IMoltenStreamSource {
  private readonly MoltenStream _stream;
  private int _pouredSinceTick;
  private string _pouredMetal = "";
  private float _pouredTemperatureC;
  private long _clientTick;
  private readonly List<(MoltenRenderer Renderer, int Cell)> _surfaces = [];
  private readonly GlowHold _glow = new();
  private byte _lastGlow;

  public BlockEntityMoltenCanalSlopeRunner() {
    _stream = new MoltenStream(this) {
      Foot = () => StreamFoot,
      Spout = LipSpout,
    };
    Behaviors.Add(new BEBehaviorFastForward(this, OnServerTick, 1000));
  }

  private BlockMoltenCanalSlopeRunner? Runner =>
    Block as BlockMoltenCanalSlopeRunner;

  private bool HasStart =>
    Runner is { } runner && runner.HasStart(Api.World.BlockAccessor, Pos);

  #region Lifecycle

  public override void Initialize(ICoreAPI api) {
    base.Initialize(api);
    _glow.Resume(this, RelightGlow);
    if (api is not ICoreClientAPI capi)
      return;
    _stream.Build();
    BuildSurfaces(capi, (Block.Shape?.rotateY ?? 0f) * GameMath.DEG2RAD);
    _clientTick = RegisterGameTickListener(_ => UpdateSurfaces(), 1000);
  }

  public override void OnExchanged(Block block) {
    base.OnExchanged(block);
    if (Api is not ICoreClientAPI capi)
      return;
    DisposeClient();
    _stream.Build();
    BuildSurfaces(capi, (Block.Shape?.rotateY ?? 0f) * GameMath.DEG2RAD);
    _clientTick = RegisterGameTickListener(_ => UpdateSurfaces(), 1000);
  }

  public override void OnBlockRemoved() {
    if (Runner is { } runner)
      GlowRelight.Clear(
        this,
        _glow,
        ref _lastGlow,
        runner.CellPositions(Pos)[^1]
      );
    DisposeClient();
    base.OnBlockRemoved();
  }

  public override void OnBlockUnloaded() {
    DisposeClient();
    base.OnBlockUnloaded();
  }

  private void DisposeClient() {
    _stream.Dispose();
    foreach ((MoltenRenderer renderer, _) in _surfaces)
      renderer.Dispose();
    _surfaces.Clear();
    if (_clientTick != 0)
      UnregisterGameTickListener(_clientTick);
    _clientTick = 0;
  }

  #endregion

  #region Cells

  /// <summary>The runner's cells in run order, step 1 first and the drop last; a cell whose filler is not
  /// loaded is null.</summary>
  public IReadOnlyList<BEBehaviorMoltenCell?> Cells() {
    if (Runner is not { } runner || Api == null)
      return [];
    return
    [
      .. runner
        .CellPositions(Pos)
        .Select(p =>
          Api.World.BlockAccessor.GetBlockEntity(p)
            ?.GetBehavior<BEBehaviorMoltenCell>()
        ),
    ];
  }

  private static void Configure(BEBehaviorMoltenCell cell) {
    if (cell.MaxUnitCapacity != IiexValues.CanalDefaultUnitCapacity)
      cell.SetCapacity(IiexValues.CanalDefaultUnitCapacity);
    cell.SetExposure(CanalCooling.SurfaceOverVolume, CoolingContact.Lined);
  }

  #endregion

  #region Server tick

  private void OnServerTick(float dt) {
    IWorldAccessor world = Api.World;
    IReadOnlyList<BEBehaviorMoltenCell?> cells = Cells();
    if (
      cells.Count != BlockMoltenCanalSlopeRunner.Cells
      || cells.Contains(null)
    )
      return;
    foreach (BEBehaviorMoltenCell cell in cells.OfType<BEBehaviorMoltenCell>()) {
      Configure(cell);
      cell.EnsureMetalStack(world);
    }

    PourIntoStart(cells[^1]!);
    for (int i = cells.Count - 2; i >= 0; i--)
      BlockEntitySandCastingBed.Feed(cells[i]!, cells[i + 1]!, world);
    PullFromInlet(cells[0]!, world);

    foreach (BEBehaviorMoltenCell cell in cells.OfType<BEBehaviorMoltenCell>())
      cell.UpdateThermal(world);

    _stream.HoldTicks =
      HasStart && cells.Any(c => c!.HasMoltenMetal) ? StreamHoldTicks : 0;
    _stream.Update(_pouredSinceTick > 0, _pouredMetal, _pouredTemperatureC);
    _pouredSinceTick = 0;
    RelightGlow();
  }

  private void PullFromInlet(BEBehaviorMoltenCell first, IWorldAccessor world) {
    if (
      Runner is { } runner
      && world.BlockAccessor.GetBlockEntity(Pos.AddCopy(runner.InletFace))
        is BlockEntityMoltenCanal source
      && !source.IsPlatedAt(runner.InletFace.Opposite)
    )
      BlockEntitySandCastingBed.Feed(source, first, world);
  }

  private void PourIntoStart(BEBehaviorMoltenCell drop) {
    if (
      !drop.HasMoltenMetal
      || Runner is not { } runner
      || this.BlockEntityAt<BlockEntityMoltenCanalStart>(runner.StartPos(Pos))
        is not { } start
    )
      return;

    string type = drop.CellMetalType;
    float temperature = drop.CellTemperature;
    ItemStack? metal = MoltenMetal.CreateStack(
      Api.World,
      type,
      temperature,
      CanalCooling.Rate
    );
    if (metal == null || !start.Offer(type))
      return;

    int toDrain = (int)
      Math.Min(
        IndustryValues.MoltenFlowRate,
        start.MaxUnitCapacity - start.CellAmount
      );
    if (toDrain <= 0)
      return;

    int drained = drop.DrainMetal(toDrain);
    int amount = drained;
    start.BeginFill(runner.CellPositions(Pos)[^1].ToVec3d());
    start.ReceiveLiquidMetal(metal, ref amount, temperature);
    start.OnPourOver();
    _pouredSinceTick += drained;
    _pouredMetal = type;
    _pouredTemperatureC = temperature;
  }

  #endregion

  #region Stream (IMoltenStreamSource)

  /// <inheritdoc/>
  public bool Pouring => _stream.Pouring;

  /// <inheritdoc/>
  public float? StreamFoot =>
    Runner is { } runner
      ? MoltenFeet.Over(
        this.BlockEntityAt<BlockEntityMoltenCanalStart>(runner.StartPos(Pos))
      ) - 16f
      : null;

  protected override void DeclareState(ExBlockState state) =>
    _stream.Declare(state);

  #endregion

  #region Lip

  // Ticks without a pour the stream runs on while a cell holds molten metal: a full start takes metal only after its
  // network's own tick drew some, and the two one-second ticks can fall two to one.
  private const int StreamHoldTicks = 1;

  // Least change in voxels of the lip's height that redraws the stream.
  private const float LipStep = 0.05f;

  private MoltenSpout? _lip;

  // The declared spout raised to the drawn metal's edge at the lip; while the drop is empty, as it last stood.
  private MoltenSpout? LipSpout() {
    _lip ??= MoltenSpout.Of(Block);
    if (
      Runner is not { } runner
      || _lip is not { } lip
      || Cells() is not { Count: BlockMoltenCanalSlopeRunner.Cells } cells
      || FillOf(cells[^1]) is not { } fill
    )
      return _lip;
    SurfaceRegion drop = runner.StepSurface(BlockMoltenCanalSlopeRunner.Cells);
    float y = drop.Fill!.From + drop.Slope!.End + fill * drop.Fill.Rise;
    if (Math.Abs(y - lip.Lip.Y) > LipStep)
      _lip = lip with {
        Lip = new Vec3f(lip.Lip.X, y, lip.Lip.Z),
        Hole = lip.Hole is { } hole ? new Vec3f(hole.X, y, hole.Z) : null,
      };
    return _lip;
  }

  #endregion

  #region Light

  /// <summary>The glow level the last relight published at the drop cell, 0-24.</summary>
  public byte LitGlow => _lastGlow;

  private byte GlowLightLevel {
    get {
      float? hottest = null;
      foreach (
        BEBehaviorMoltenCell cell in Cells().OfType<BEBehaviorMoltenCell>()
      )
        if (
          cell.HasMoltenMetal
          && (hottest is null || cell.CellTemperature > hottest)
        )
          hottest = cell.CellTemperature;
      return hottest is { } t ? HeatGlow.Light(t, _lastGlow) : (byte)0;
    }
  }

  private void RelightGlow() {
    byte before = _lastGlow;
    _lastGlow = _glow.Held(this, GlowLightLevel, before, RelightGlow);
    if (_lastGlow == before || Runner is not { } runner)
      return;
    GlowRelight.Apply(
      Api.World.BlockAccessor,
      before,
      _lastGlow,
      runner.CellPositions(Pos)[^1]
    );
    MarkDirty();
  }

  public override void ToTreeAttributes(ITreeAttribute tree) {
    base.ToTreeAttributes(tree);
    _glow.Save(tree, _lastGlow);
  }

  public override void FromTreeAttributes(
    ITreeAttribute tree,
    IWorldAccessor worldForResolving
  ) {
    base.FromTreeAttributes(tree, worldForResolving);
    byte before = _lastGlow;
    if (_glow.Load(tree, out byte saved))
      _lastGlow = saved;
    if (Api?.Side != EnumAppSide.Client)
      return;
    _stream.Refresh();
    if (Runner is { } runner)
      GlowRelight.Follow(
        this,
        before,
        _lastGlow,
        runner.CellPositions(Pos)[^1]
      );
  }

  #endregion

  #region Surfaces (client)

  private void BuildSurfaces(ICoreClientAPI capi, float turn) {
    for (int i = 0; i < BlockMoltenCanalSlopeRunner.Cells; i++) {
      SurfaceRegion step = Runner!.StepSurface(i + 1);
      var renderer = new MoltenRenderer(
        Pos,
        capi,
        [.. step.Boxes],
        turn,
        step.Fill!.From / 16f,
        step.Fill.Rise,
        combine: true
      );
      renderer.Incline(step.Slope);
      capi.Event.RegisterRenderer(renderer, EnumRenderStage.Opaque);
      _surfaces.Add((renderer, i));
    }
    UpdateSurfaces();
  }

  // The share a cell's metal and slag fill, above 0 to 1; null for one that draws none.
  private static float? FillOf(BEBehaviorMoltenCell? cell) =>
    cell is { CellAmount: > 0 } && cell.CellMetalType.Length > 0
      ? GameMath.Clamp(
        cell.HeldAmount / (float)IiexValues.CanalDefaultUnitCapacity,
        0f,
        1f
      )
      : null;

  // The fill the level canal's surface meets the runner's at; null where a plate or no canal closes the inlet.
  private float? InletFill() =>
    Api != null
    && Runner is { } runner
    && Api.World.BlockAccessor.GetBlockEntity(Pos.AddCopy(runner.InletFace))
      is BlockEntityMoltenCanal level
    && !level.IsPlatedAt(runner.InletFace.Opposite)
      ? level.DisplayRatio
      : null;

  /// <summary>Lays the cells' surfaces as one sheet: neighbours meet at the mean of their fills, or on the floor beside an
  /// empty one, the first meets the level canal's surface, and an end nothing joins stands at its own fill behind a face.</summary>
  /// <param name="sheets">The cells' renderers in run order.</param>
  /// <param name="fills">Each cell's fill, above 0 to 1; null for an empty one.</param>
  /// <param name="inlet">The level canal's drawn fill, 0 to 1; null where none joins.</param>
  internal static void JoinSheets(
    IReadOnlyList<MoltenRenderer> sheets,
    IReadOnlyList<float?> fills,
    float? inlet
  ) {
    float? Between(int a, int b) =>
      fills[a] is { } fa && fills[b] is { } fb ? (fa + fb) / 2f : 0f;

    for (int i = 0; i < sheets.Count; i++) {
      bool first = i == 0,
        last = i == sheets.Count - 1;
      sheets[i].FillRatio = fills[i] ?? 0f;
      sheets[i].StartFill = first ? inlet : Between(i - 1, i);
      sheets[i].EndFill = last ? null : Between(i, i + 1);
      sheets[i].StartFace = first && inlet == null;
      sheets[i].EndFace = last;
    }
  }

  private void UpdateSurfaces() {
    IReadOnlyList<BEBehaviorMoltenCell?> cells = Cells();
    float?[] fills =
    [
      .. _surfaces.Select(s =>
        FillOf(s.Cell < cells.Count ? cells[s.Cell] : null)
      ),
    ];
    JoinSheets([.. _surfaces.Select(s => s.Renderer)], fills, InletFill());
    foreach ((MoltenRenderer renderer, int i) in _surfaces) {
      if (fills[i] == null || cells[i] is not { } cell) {
        renderer.MetalStack = null;
        continue;
      }
      renderer.Temperature = cell.CellTemperature;
      renderer.MetalStack = MoltenHold.StackOf(Api.World, cell.SurfaceMetal);
    }
  }

  #endregion

  #region Chisel and crowbar (IChiselableMolten, over every cell)

  private IEnumerable<BEBehaviorMoltenCell> SetCells =>
    Cells()
      .OfType<BEBehaviorMoltenCell>()
      .Where(c => c.Solidified && c.CellAmount > 0);

  /// <summary>The recovery of every cell that holds set metal; the cells keep it.</summary>
  internal IReadOnlyList<ItemStack> SetMetalDrops() =>
    [.. SetCells.SelectMany(cell => cell.GetRecoveryDrops(Api.World))];

  bool IChiselableMolten.HasChiselableContent => SetCells.Any();

  bool IChiselableMolten.CanChiselOut =>
    SetCells.Any() && SetCells.All(c => c.IsHardened);

  bool IChiselableMolten.CanBreakOut => SetCells.Any();

  string? IChiselableMolten.ChiselBlockedError => "iiex-canaltoohot";

  ItemStack? IChiselableMolten.ChiselOut() =>
    ((IChiselableMolten)this).ChiselOutAll().FirstOrDefault();

  IReadOnlyList<ItemStack> IChiselableMolten.ChiselOutAll() {
    if (Api?.Side != EnumAppSide.Server)
      return [];
    IReadOnlyList<ItemStack> drops = SetMetalDrops();
    foreach (BEBehaviorMoltenCell cell in SetCells.ToList())
      cell.ClearContents();
    return drops;
  }

  #endregion

  #region Info

  public override void GetBlockInfo(IPlayer forPlayer, StringBuilder dsc) {
    base.GetBlockInfo(forPlayer, dsc);
    AppendContents(dsc);
    if (!HasStart)
      dsc.AppendLine(Lang.Get("iiex:canal-slopeneedsstart"));
  }

  private void AppendContents(StringBuilder dsc) {
    List<BEBehaviorMoltenCell> held =
    [
      .. Cells().OfType<BEBehaviorMoltenCell>().Where(c => c.CellAmount > 0),
    ];
    if (held.Count == 0) {
      dsc.AppendLine(Lang.Get("iiex:canal-empty"));
      return;
    }
    BEBehaviorMoltenCell hottest = held.MaxBy(c => c.CellTemperature)!;
    int capacity = Cells().Sum(c => c?.MaxUnitCapacity ?? 0);
    int amount = held.Sum(c => c.CellAmount);
    string metal = MoltenMetal.DisplayName(hottest.CellMetalType);
    if (held.Any(c => c.Solidified)) {
      dsc.AppendLine(
        Lang.Get(
          "iiex:canal-solidified",
          amount,
          capacity,
          metal,
          MoltenMetal.FormatTemperature(hottest.CellTemperature)
        )
      );
      return;
    }
    dsc.AppendLine(
      Lang.Get(
        "iiex:canal-content2",
        amount,
        capacity,
        metal,
        Lang.Get("iiex:metalstate-liquid"),
        MoltenMetal.FormatTemperature(hottest.CellTemperature)
      )
    );
  }

  #endregion
}
