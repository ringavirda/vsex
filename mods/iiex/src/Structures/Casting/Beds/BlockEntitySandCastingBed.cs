using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using ExpandedLib;
using ExpandedLib.Blocks;
using ExpandedLib.FastForwarding;
using ExpandedLib.Helpers;
using ExpandedLib.Industry;
using ExpandedLib.Industry.Casting;
using ExpandedLib.Industry.Helpers;
using ExpandedLib.Industry.Metals;
using ExpandedLib.Industry.Molten;
using ExpandedLib.Machines;
using ExpandedLib.Networks;
using ExpandedLib.Registries;
using ExpandedLib.Rendering;
using ExpandedLib.Structures;
using IronIndustryExpanded.Items.Materials;
using IronIndustryExpanded.Networks.Molten.Ladles;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.GameContent;

namespace IronIndustryExpanded.Structures.Casting.Beds;

/// <summary>Sand casting bed principal: a 4x1x6 megablock of a main channel and five sow rows that casts molten metal delivered by the molten canal network.</summary>
[BlockEntityRegister]
public class BlockEntitySandCastingBed : ExBlockEntity, ILiquidMetalSink {
  // Units drained from an adjacent external molten cell per server tick (1 s).
  private const int PullRatePerTick = 100;

  private long _clientTick;

  // Set from BeginFill to OnPourOver.
  private bool _pourAccepted;

  private bool IsConstructed =>
    GetBehavior<ExRightClickConstructable>()?.IsComplete ?? false;

  // What is carved into each of the six slots, indexed as SandBedLayout.Slots. Sand covers both
  // uncarved and shaken-out.
  private readonly BedSlotState[] _slots = new BedSlotState[
    SandBedLayout.Slots.Length
  ];

  private BEBehaviorMoltenCell? Basin => GetBehavior<BEBehaviorMoltenCell>();

  #region Lifecycle

  public BlockEntitySandCastingBed() {
    Behaviors.Add(new BEBehaviorFastForward(this, OnServerTick, 1000));
  }

  public override void Initialize(ICoreAPI api) {
    base.Initialize(api);

    if (GetBehavior<ExRightClickConstructable>() is { } construction)
      construction.EntityDrawsShape = true;

    _glow.Resume(this, RelightGlow);

    if (api.Side != EnumAppSide.Server) {
      BuildSurfaces((ICoreClientAPI)api);
      _clientTick = RegisterGameTickListener(_ => UpdateSurfaces(), 1000);
    }
  }

  public override void OnBlockRemoved() {
    if (Block is BlockSandCastingBed bed)
      GlowRelight.Clear(this, _glow, ref _lastGlow, bed.LightCell(Pos));
    DisposeSurfaces();
    base.OnBlockRemoved();
  }

  public override void OnBlockUnloaded() {
    DisposeSurfaces();
    base.OnBlockUnloaded();
  }

  #endregion

  #region Carved surface (which shape elements each slot draws)

  /// <summary>What is carved into <paramref name="slot"/> right now; plain sand for an unknown slot.</summary>
  public BedSlotState StateOf(BedSlot slot) {
    int i = SandBedLayout.IndexOf(slot);
    return i < 0 ? BedSlotState.Sand : _slots[i];
  }

  /// <summary>Which slot's metal a world cell of this bed holds, or null when it holds none.</summary>
  public BedSlot? SlotAt(BlockPos cellPos) =>
    Block is BlockSandCastingBed bed
    && bed.SlotCells(Pos).TryGetValue(cellPos, out BedSlot slot)
      ? slot
      : null;

  /// <summary>Whether metal may pass into <paramref name="slot"/>; sand never carries metal.</summary>
  public bool IsCarved(BedSlot slot) => StateOf(slot) != BedSlotState.Sand;

  /// <summary>The world position of the cell that holds <paramref name="slot"/>'s metal, or null when the
  /// block is not a placed bed.</summary>
  public BlockPos? HomeOf(BedSlot slot) =>
    Block is BlockSandCastingBed bed
      ? bed.SlotCells(Pos).FirstOrDefault(c => c.Value == slot).Key
      : null;

  /// <summary>
  /// Carves <paramref name="slot"/> to <paramref name="state"/>, marking it dirty when it changed. Refuses a
  /// state the slot cannot hold (a runner in a sow row).
  /// </summary>
  /// <returns>True when the state changed. False covers both "already that state" and "not allowed";
  /// <see cref="BedSlot.Accepts"/> distinguishes them.</returns>
  public bool Carve(BedSlot slot, BedSlotState state) {
    int i = SandBedLayout.IndexOf(slot);
    if (i < 0 || !slot.Accepts(state) || _slots[i] == state)
      return false;

    _slots[i] = state;
    MarkDirty();
    return true;
  }

  #endregion

  #region Cell gathering (the slots' home cells)

  // Each slot's home cell by slot. Rebuilt each tick to pick up a reloaded filler.
  private Dictionary<BedSlot, BEBehaviorMoltenCell> HomeCells() {
    var cells = new Dictionary<BedSlot, BEBehaviorMoltenCell>();
    if (Block is BlockSandCastingBed bed)
      foreach ((BlockPos cellPos, BedSlot slot) in bed.SlotCells(Pos))
        if (
          this.BlockEntityAt<BlockEntity>(cellPos)
            ?.GetBehavior<BEBehaviorMoltenCell>() is { } cell
        )
          cells[slot] = cell;

    return cells;
  }

  #endregion

  #region Pour-in (ILiquidMetalSink)

  /// <inheritdoc/>
  public bool CanReceiveAny =>
    Basin is { } basin
    && !basin.Solidified
    && basin.CellAmount < basin.MaxUnitCapacity;

  /// <inheritdoc/>
  public bool CanReceive(ItemStack metal) =>
    CanReceiveAny
    && Basin is { } basin
    && (
      basin.CellAmount <= 0
      || basin.CellMetalType == metal.Collectible.Code.ToString()
    );

  /// <inheritdoc/>
  public void BeginFill(Vec3d hitPosition) =>
    _pourAccepted = BlockEntityShankLadle.InPrincipalCell(hitPosition);

  /// <inheritdoc/>
  /// <remarks>Takes nothing unless the pour began over the principal cell, the pour basin.</remarks>
  public void ReceiveLiquidMetal(
    ItemStack metal,
    ref int amount,
    float temperature
  ) {
    if (!_pourAccepted || !CanReceive(metal) || Basin is not { } basin)
      return;
    amount -= basin.PushMetalRaw(
      amount,
      metal.Collectible.Code.ToString(),
      temperature,
      Api.World
    );
  }

  /// <inheritdoc/>
  public void OnPourOver() => _pourAccepted = false;

  #endregion

  #region Server tick: flow, pull, cool

  private void OnServerTick(float dt) {
    IWorldAccessor world = Api.World;

    Dictionary<BedSlot, BEBehaviorMoltenCell> homes = HomeCells();
    var main = new BedSlot(BedSlot.MainRow);
    var all = new List<IMoltenCell>(homes.Values);
    if (Basin is { } pool)
      all.Add(pool);
    foreach (IMoltenCell c in all)
      c.EnsureMetalStack(world);

    if (
      IsCarved(main) && homes.TryGetValue(main, out BEBehaviorMoltenCell? head)
    ) {
      if (Basin is { } basin) {
        Feed(basin, head, world);
        FeedRows(
          head,
          basin,
          [
            .. SandBedLayout.RowSlots.Select(r =>
              IsCarved(r) && homes.TryGetValue(r, out BEBehaviorMoltenCell? row)
                ? row
                : null
            ),
          ],
          world
        );
      }
    }

    bool pouring = PullFromNeighbours(world) > 0;
    if (pouring != Pouring) {
      Pouring = pouring;
      MarkDirty();
    }

    foreach (IMoltenCell c in all)
      c.UpdateThermal(world);

    RelightGlow();
  }

  #endregion

  #region Incandescent block light

  /// <summary>Block-light value (0-24) the bed gives from its hottest liquid slot, in
  /// <see cref="HeatGlow.Light"/>'s steps; 0 once every slot is empty or set.</summary>
  public byte GlowLightLevel {
    get {
      float? hottest = null;
      foreach (BEBehaviorMoltenCell cell in HomeCells().Values)
        if (
          cell.CellAmount > 0
          && !cell.Solidified
          && (hottest is null || cell.CellTemperature > hottest)
        )
          hottest = cell.CellTemperature;
      return hottest is { } t ? HeatGlow.Light(t, _lastGlow) : (byte)0;
    }
  }

  /// <summary>The glow level the last relight published. Assigned whole on the main thread; the only glow the
  /// lighting thread may read, since <see cref="GlowLightLevel"/> walks live state.</summary>
  public byte LitGlow => _lastGlow;

  private readonly GlowHold _glow = new();
  private byte _lastGlow;

  private void RelightGlow() {
    byte before = _lastGlow;
    _lastGlow = _glow.Held(this, GlowLightLevel, before, RelightGlow);
    if (_lastGlow == before)
      return;
    if (Block is BlockSandCastingBed bed)
      GlowRelight.Apply(
        Api.World.BlockAccessor,
        before,
        _lastGlow,
        bed.LightCell(Pos)
      );
    MarkDirty();
  }

  /// <summary>Whether the last server tick drew metal in from a canal end beside the basin; synced to the client,
  /// which draws the trough's stream only while this holds.</summary>
  internal bool Pouring { get; private set; }

  // Intake: drains any adjacent external molten cell (a canal end) into the basin; returns the units taken.
  private int PullFromNeighbours(IWorldAccessor world) {
    if (Basin is not { } basin)
      return 0;

    int pulled = 0;

    foreach (
      var (_, src) in world.BlockAccessor.Neighbours<IMoltenCell>(
        Pos,
        BlockFacing.HORIZONTALS
      )
    ) {
      if (src.Solidified || src.Sealed || src.CellAmount <= 0)
        continue;

      int want = Math.Min(PullRatePerTick, src.CellAmount);
      int accepted = basin.PushMetalRaw(
        want,
        src.CellMetalType,
        src.CellTemperature,
        world
      );
      if (accepted > 0) {
        src.DrainMetal(accepted);
        pulled += accepted;
      }
    }
    return pulled;
  }

  /// <summary>Moves up to one flow rate of <paramref name="feeder"/>'s metal into <paramref name="receiver"/>:
  /// nothing from a solid or empty feeder, into a solid receiver, or across two metals. A slot takes slag
  /// over its metal and metal under its slag, as <see cref="BEBehaviorMoltenCell.RunIn"/> lays them.</summary>
  /// <returns>Units moved.</returns>
  public static int Feed(
    IMoltenCell feeder,
    IMoltenCell receiver,
    IWorldAccessor world
  ) {
    if (
      feeder.Solidified
      || feeder.Sealed
      || feeder.CellAmount <= 0
      || receiver.Solidified
      || receiver.Sealed
      || (
        receiver is not BEBehaviorMoltenCell
        && receiver.CellAmount > 0
        && receiver.CellMetalType != feeder.CellMetalType
      )
    )
      return 0;

    int want = Math.Min(feeder.CellAmount, IndustryValues.MoltenFlowRate);
    int accepted = receiver is BEBehaviorMoltenCell slot
      ? slot.RunIn(want, feeder.CellMetalType, feeder.CellTemperature, world)
      : receiver.PushMetalRaw(
        want,
        feeder.CellMetalType,
        feeder.CellTemperature,
        world
      );
    if (accepted > 0)
      feeder.DrainMetal(accepted);
    return accepted;
  }

  /// <summary>Passes the basin's metal on to the farthest row that can take it, once the main channel holds
  /// its full charge, metal and slag together: the main channel keeps its metal, only the overflow reaches the rows, and the metal
  /// passing heats the main channel up to the basin's temperature. A main channel that has set stays set.
  /// A row left uncarved is shut off.</summary>
  /// <param name="main">The main channel's cell.</param>
  /// <param name="source">The cell the overflow is drawn from, the pour basin.</param>
  /// <param name="rows">The row cells, row 1 first; null for a row that is not carved.</param>
  /// <param name="world">The world the cells stand in.</param>
  public static void FeedRows(
    IMoltenCell main,
    IMoltenCell source,
    IReadOnlyList<IMoltenCell?> rows,
    IWorldAccessor world
  ) {
    if (NextRow(main, source, rows) is not { } next)
      return;
    float stream = source.CellTemperature;
    if (Feed(source, next, world) > 0 && main is BEBehaviorMoltenCell runner)
      runner.SoakHeat(world, stream);
  }

  /// <summary>The row <see cref="FeedRows"/> hands metal to next, or null when none can take it.</summary>
  /// <param name="main">The main channel's cell.</param>
  /// <param name="source">The cell the overflow is drawn from, the pour basin.</param>
  /// <param name="rows">The row cells, row 1 first; null for a row that is not carved.</param>
  public static IMoltenCell? NextRow(
    IMoltenCell main,
    IMoltenCell source,
    IReadOnlyList<IMoltenCell?> rows
  ) {
    if (
      source.Solidified
      || main.Solidified
      || HeldOf(main) < main.MaxUnitCapacity
      || !Mixes(main, source)
    )
      return null;
    for (int i = rows.Count - 1; i >= 0; i--) {
      if (
        rows[i] is not { } row
        || row.Solidified
        || HeldOf(row) >= row.MaxUnitCapacity
        || !Mixes(row, source)
      )
        continue;
      return row;
    }
    return null;
  }

  private static int HeldOf(IMoltenCell cell) =>
    cell is BEBehaviorMoltenCell bath ? bath.HeldAmount : cell.CellAmount;

  private static string SurfaceOf(IMoltenCell cell) =>
    cell is BEBehaviorMoltenCell bath ? bath.SurfaceMetal : cell.CellMetalType;

  // An empty holder takes anything; otherwise the metals are the same, or one of them is slag.
  private static bool Mixes(IMoltenCell holder, IMoltenCell source) =>
    holder.CellAmount <= 0
    || holder.CellMetalType == source.CellMetalType
    || MoltenMetal.Displaces(source.CellMetalType, holder.CellMetalType);

  #endregion

  #region Harvest (right-click a hardened mold/runner)

  /// <summary>Routes a right-click on one of the bed's controls: metal is a harvest, empty is a carve; false
  /// falls through to construction.</summary>
  /// <param name="controlId">The id of the control the click landed on; null for the bed's body.</param>
  /// <param name="byPlayer">The clicking player.</param>
  public bool OnControlInteract(string? controlId, IPlayer byPlayer) =>
    Told(ControlAnswer(controlId, byPlayer), byPlayer);

  // OnControlInteract without sending a refusal's line.
  internal ClickAnswer ControlAnswer(string? controlId, IPlayer byPlayer) {
    if (SandBedLayout.SlotOfControl(controlId) is not { } slot)
      return ClickAnswer.Pass;
    ClickAnswer harvest = HarvestAnswer(slot, byPlayer);
    return harvest.Handled ? harvest : CarveAnswer(slot, byPlayer);
  }

  private static bool Told(ClickAnswer answer, IPlayer byPlayer) {
    if (answer.Code is { } code)
      (byPlayer as IServerPlayer)?.SendIngameError(code);
    return answer.Handled;
  }

  /// <summary>Whether a right-click on <paramref name="slot"/>'s control cuts it: a finished bed, plain sand
  /// and no metal in the slot's own cell; the pour basin's metal does not hold the main channel back.</summary>
  public bool CanCarve(BedSlot slot) =>
    IsConstructed
    && StateOf(slot) == BedSlotState.Sand
    && HeldCells(HomeOnly(slot)).Count == 0;

  /// <summary>Whether a right-click on <paramref name="slot"/>'s control collects its casting: it holds metal
  /// and none of it is still liquid.</summary>
  public bool CanHarvest(BedSlot slot) =>
    HeldCells(slot) is { Count: > 0 } held && held.All(h => h.Cell.IsHardened);

  private List<(BlockPos At, BEBehaviorMoltenCell Cell)> HeldCells(BedSlot slot) {
    List<BlockPos> cells = HomeOnly(slot);
    if (slot.IsMain)
      cells.Add(Pos);
    return HeldCells(cells);
  }

  private List<BlockPos> HomeOnly(BedSlot slot) =>
    HomeOf(slot) is { } home ? [home] : [];

  private List<(BlockPos At, BEBehaviorMoltenCell Cell)> HeldCells(
    IReadOnlyList<BlockPos> cellPositions
  ) {
    var held = new List<(BlockPos At, BEBehaviorMoltenCell Cell)>();
    foreach (BlockPos at in cellPositions)
      if (
        this.BlockEntityAt<BlockEntity>(at)
          ?.GetBehavior<BEBehaviorMoltenCell>() is { CellAmount: > 0 } cell
      )
        held.Add((at, cell));
    return held;
  }

  /// <summary>Cuts the shape the slot can hold: the main channel, or a sow with all its furrows. Only on a
  /// finished bed, only into plain sand.</summary>
  public bool TryCarve(BedSlot slot, IPlayer byPlayer) =>
    Told(CarveAnswer(slot, byPlayer), byPlayer);

  private ClickAnswer CarveAnswer(BedSlot slot, IPlayer byPlayer) {
    if (!IsConstructed)
      return ClickAnswer.Pass;

    if (StateOf(slot) != BedSlotState.Sand)
      return ClickAnswer.Refused("iiex-castingbed-alreadycarved");

    if (Api.Side == EnumAppSide.Client)
      return ClickAnswer.Taken;

    BedSlotState wanted = slot.IsMold ? BedSlotState.Mold : BedSlotState.Runner;
    if (!Carve(slot, wanted))
      return ClickAnswer.Pass;
    ExSounds.Play(Api, HomeOf(slot) ?? Pos, ExSounds.StoneCrush, 0.5f);
    return ClickAnswer.Taken;
  }

  /// <summary>Collects the hardened casting from <paramref name="slot"/>'s metal, conserving mass as pigs,
  /// chunks and bits, and breaks the slot's impression open; the main channel also gives up the basin's
  /// charge. False falls through to construction.</summary>
  public bool TryHarvest(BedSlot slot, IPlayer byPlayer) =>
    Told(HarvestAnswer(slot, byPlayer), byPlayer);

  private ClickAnswer HarvestAnswer(BedSlot slot, IPlayer byPlayer) {
    List<BlockPos> cells = HomeOnly(slot);
    if (slot.IsMain)
      cells.Add(Pos);

    // A liquid basin behind an empty runner is not a casting; the click cuts the runner.
    if (
      slot.IsMain
      && HeldCells(HomeOnly(slot)).Count == 0
      && HeldCells([Pos]).All(h => !h.Cell.IsHardened)
    )
      return ClickAnswer.Pass;

    ClickAnswer answer = HarvestAtAnswer(
      cells,
      StateOf(slot),
      byPlayer,
      out bool harvested
    );
    if (!answer.Handled)
      return answer;
    // Shaking the casting out breaks the impression open: the slot drops to plain sand and stops carrying
    // metal until it is carved again.
    if (harvested && Api.Side == EnumAppSide.Server)
      Carve(slot, BedSlotState.Sand);
    return answer;
  }

  internal bool TryHarvestAt(
    IReadOnlyList<BlockPos> cellPositions,
    BedSlotState mold,
    IPlayer byPlayer
  ) => Told(HarvestAtAnswer(cellPositions, mold, byPlayer, out _), byPlayer);

  private ClickAnswer HarvestAtAnswer(
    IReadOnlyList<BlockPos> cellPositions,
    BedSlotState mold,
    IPlayer byPlayer,
    out bool harvested
  ) {
    harvested = false;
    var held = HeldCells(cellPositions);
    if (held.Count == 0)
      return ClickAnswer.Pass;

    if (Api.Side == EnumAppSide.Client) {
      harvested = true;
      return ClickAnswer.Taken;
    }

    if (held.Any(h => !h.Cell.IsHardened))
      return ClickAnswer.Refused("iiex-castingbed-toohot");

    foreach ((BlockPos at, BEBehaviorMoltenCell cell) in held) {
      foreach (
        ItemStack stack in BuildHarvest(
          cell.CellAmount,
          mold,
          cell.CellMetalType,
          cell.CellTemperature,
          cell.SlagAmount
        )
      )
        Api.World.GiveOrDrop(byPlayer, stack, at.ToVec3d().Add(0.5, 0.6, 0.5));
      cell.ClearContents();
      ExSounds.Play(Api, at, ExSounds.StoneCrush, 0.6f);
    }
    harvested = true;
    return ClickAnswer.Taken;
  }

  /// <summary>What a shake-out gives for every set cell of the bed, each stack with the cell it lies in, the cells
  /// left as they are; liquid and empty cells give nothing. Empty on the client.</summary>
  internal List<(ItemStack Stack, BlockPos Cell)> BreakHarvest() {
    var castings = new List<(ItemStack Stack, BlockPos Cell)>();
    if (Api?.Side != EnumAppSide.Server || Block is not BlockSandCastingBed bed)
      return castings;
    foreach (
      BlockPos cellPos in bed.FootprintPositions(Pos).Prepend(Pos).Distinct()
    ) {
      if (
        this.BlockEntityAt<BlockEntity>(cellPos)
          ?.GetBehavior<BEBehaviorMoltenCell>()
        is not { Solidified: true, CellAmount: > 0 } cell
      )
        continue;
      BedSlotState mold = SlotAt(cellPos) is { } s
        ? StateOf(s)
        : BedSlotState.Sand;
      foreach (
        ItemStack stack in BuildHarvest(
          cell.CellAmount,
          mold,
          cell.CellMetalType,
          cell.CellTemperature,
          cell.SlagAmount
        )
      )
        castings.Add((stack, cellPos));
    }
    return castings;
  }

  /// <summary>Molten-item code of the only metal the pig impression casts into pigs.</summary>
  public const string PigIronCode = "iiex:ingot-pigiron";

  /// <summary>Splits a sow row's hardened units as the row set: the sow first (<see cref="SandBedLayout.SowCapacity"/>
  /// u), then the furrows in order. Each full furrow is a pig; the sow and a partly filled furrow give their metal as
  /// chunks (25 u) and bits (5 u). Only a sub-bit remainder (&lt; 5 u) of the sow or the partial furrow is lost.</summary>
  /// <param name="units">The row's hardened metal, 0 to <see cref="SandBedLayout.RowCapacity"/>.</param>
  public static (int Pigs, int Chunks, int Bits) DenominateRow(int units) {
    int sow = Math.Min(units, SandBedLayout.SowCapacity);
    int furrows = units - sow;
    int partial = furrows % ItemPig.PigUnits;
    return (
      furrows / ItemPig.PigUnits,
      sow / ItemPig.ChunkUnits + partial / ItemPig.ChunkUnits,
      sow % ItemPig.ChunkUnits / ItemPig.BitUnits
        + partial % ItemPig.ChunkUnits / ItemPig.BitUnits
    );
  }

  /// <summary>Whether a cell in <paramref name="state"/> yields a casting; only a carved mold does.</summary>
  public static bool YieldsCasting(BedSlotState state) =>
    state == BedSlotState.Mold;

  // A pig-iron mold gives pigs, chunks and bits; any other metal or a runner gives recovered bits. Slag over
  // the metal gives lumps, and the metal under it chunks and bits, never pigs.
  internal List<ItemStack> BuildHarvest(
    int units,
    BedSlotState mold,
    string metalCode,
    float temperature,
    int slagUnits = 0
  ) {
    var stacks = new List<ItemStack>();
    void Add(string code, int count) {
      if (count <= 0)
        return;
      Item? item = Api.World.GetItem(new AssetLocation(code));
      if (item != null)
        stacks.Add(new ItemStack(item, count));
    }

    if (slagUnits > 0) {
      if (YieldsCasting(mold) && metalCode == PigIronCode) {
        Add("iiex:metalchunk-pigiron", units / ItemPig.ChunkUnits);
        Add(
          "iiex:metalbit-pigiron",
          units % ItemPig.ChunkUnits / ItemPig.BitUnits
        );
      } else if (
          MoltenChisel.BuildRecovery(
            Api.World,
            new AssetLocation(metalCode),
            temperature,
            units,
            slagFallback: true
          ) is { } recoveredMetal
        )
        stacks.Add(recoveredMetal);
      if (
        MoltenChisel.BuildRecovery(
          Api.World,
          MetalRegistry.MoltenItemOf("slag"),
          temperature,
          slagUnits,
          slagFallback: true
        ) is { } lumps
      )
        stacks.Add(lumps);
      return stacks;
    }

    if (
      !YieldsCasting(mold)
      || (
        metalCode != SlagItemDefinitions.MoltenCode && metalCode != PigIronCode
      )
    ) {
      if (
        MoltenChisel.BuildRecovery(
          Api.World,
          new AssetLocation(metalCode),
          temperature,
          units,
          slagFallback: true
        ) is { } recovered
      )
        stacks.Add(recovered);
      return stacks;
    }

    if (metalCode == SlagItemDefinitions.MoltenCode) {
      // A brick is one pig's impression of units.
      Add("iiex:slagbrick", units / SlagItemDefinitions.SlagBrickUnits);
      if (
        MoltenChisel.BuildRecovery(
          Api.World,
          new AssetLocation(metalCode),
          temperature,
          units % SlagItemDefinitions.SlagBrickUnits,
          slagFallback: true
        ) is { } rest
      )
        stacks.Add(rest);
      return stacks;
    }

    (int pigs, int chunks, int bits) = DenominateRow(units);
    Add("iiex:pig", pigs);
    Add("iiex:metalchunk-pigiron", chunks);
    Add("iiex:metalbit-pigiron", bits);
    return stacks;
  }

  #endregion

  #region Client surfaces (a molten renderer per channel: the basin, the main channel, each row)

  // A rendered molten surface: its renderer and a lookup for the cell whose fill/temperature it shows.
  private sealed record Surface(
    MoltenRenderer Renderer,
    Func<IMoltenCell?> Cell,
    System.Func<IMoltenCell, float> Fill
  );

  private readonly List<Surface> _surfaces = [];

  // Molten surface boxes, in voxels of the shape's frame, whose principal cell is x 0..16, z 0..16 and which
  // runs toward -Z. Metal and sand tops both stand at y 12; every channel floor is y 11.
  internal static readonly Cuboidf PoolSurface = new(6, 11, 0, 9, 12, 12);
  internal static readonly Cuboidf SpoutSurface = new(7, 14, 10, 9, 15, 16);

  /// <summary>Where the stream falls: a voxel in front of the trough's lip, off the lip's face, and inside the basin's
  /// width so that its sides are drawn down to the pool.</summary>
  internal static readonly Cuboidf FallSurface = new(7.1f, 14, 9, 8.9f, 15, 10);

  /// <summary>Fill of <see cref="SpoutSurface"/> the stream is drawn at while metal runs in: a quarter voxel deep on
  /// the trough floor.</summary>
  internal const float StreamFill = 0.25f;

  /// <summary>The trough's floor, which the stream runs on and which overhangs the basin by two voxels; the metal's
  /// faces are not drawn inside it.</summary>
  internal static readonly Cuboidf TroughFloor = new(6, 13, 10, 10, 14, 16);
  internal static readonly Cuboidf MainSurface = new(6, 11, -62, 9, 12, 0);

  /// <summary>The surface of sow row <paramref name="row"/> (1-5): the sow channel and the cavity of each of
  /// its furrows, in the shape's voxel frame.</summary>
  internal static Cuboidf[] RowSurface(int row) {
    int s = 10 - 18 * (row - 1);
    var boxes = new List<Cuboidf> { new(9, 11, s, 63, 12, s + 2) };
    for (int k = 0; k < SandBedLayout.FurrowsPerSow; k++)
      boxes.Add(new Cuboidf(10 + 3 * k, 11, s - 15, 12 + 3 * k, 12, s));
    return [.. boxes];
  }

  /// <summary>How full part <paramref name="part"/> of a sow row reads when the row holds <paramref name="units"/>,
  /// as the harvest counts it: part 0 is the sow, which fills first over <see cref="SandBedLayout.SowCapacity"/>
  /// u, then furrow <c>part</c> (1 to <see cref="SandBedLayout.FurrowsPerSow"/>) in order over a pig's units each.</summary>
  /// <returns>The fill in [0, 1].</returns>
  internal static float RowPartFill(int units, int part) {
    int held =
      part == 0
        ? Math.Min(units, SandBedLayout.SowCapacity)
        : Math.Clamp(
          units - SandBedLayout.SowCapacity - (part - 1) * ItemPig.PigUnits,
          0,
          ItemPig.PigUnits
        );
    int size = part == 0 ? SandBedLayout.SowCapacity : ItemPig.PigUnits;
    return held / (float)size;
  }

  private void BuildSurfaces(ICoreClientAPI capi) {
    // The surface cuboids are cut in the shape's own frame; they turn with the drawn mesh, not the footprint.
    float rotY = (Block.Shape?.rotateY ?? 0f) * GameMath.DEG2RAD;

    // The principal's two surfaces: the basin at the head of the main channel, which tracks the basin fill, and
    // the stream on the floor of the trough that carries the canal's metal in, drawn only while metal runs in.
    AddSurface(capi, [PoolSurface], rotY, () => Basin, FillOfCapacity);
    AddSurface(
      capi,
      [SpoutSurface, FallSurface],
      rotY,
      () => Basin,
      _ => Pouring ? StreamFill : 0f
    );

    if (Block is not BlockSandCastingBed bed)
      return;

    // One surface per slot, drawn from the level of the cell that holds the slot's metal.
    foreach ((BlockPos homePos, BedSlot slot) in bed.SlotCells(Pos)) {
      BlockPos captured = homePos.Copy();
      IMoltenCell? Home() =>
        capi
          .World.BlockAccessor.GetBlockEntity(captured)
          ?.GetBehavior<BEBehaviorMoltenCell>();
      if (slot.IsMain) {
        AddSurface(capi, [MainSurface], rotY, Home, FillOfCapacity);
        continue;
      }

      Cuboidf[] boxes = RowSurface(slot.Row);
      for (int part = 0; part < boxes.Length; part++) {
        int slotPart = part;
        AddSurface(
          capi,
          [boxes[part]],
          rotY,
          Home,
          cell => RowPartFill(HeldOf(cell), slotPart)
        );
      }
    }

    UpdateSurfaces();
  }

  private void AddSurface(
    ICoreClientAPI capi,
    Cuboidf[] boxes,
    float rotY,
    Func<IMoltenCell?> cell,
    System.Func<IMoltenCell, float> fill
  ) {
    if (this.IsOverAir())
      return;
    var renderer = new MoltenRenderer(
      Pos,
      capi,
      boxes,
      rotY,
      boxes[0].Y1 / 16f,
      boxes[0].Y2 - boxes[0].Y1,
      combine: true
    );
    renderer.SetSolids([TroughFloor]);
    capi.Event.RegisterRenderer(renderer, EnumRenderStage.Opaque);
    _surfaces.Add(new Surface(renderer, cell, fill));
  }

  private static float FillOfCapacity(IMoltenCell cell) =>
    HeldOf(cell) / (float)Math.Max(1, cell.MaxUnitCapacity);

  private void UpdateSurfaces() {
    foreach (Surface s in _surfaces) {
      IMoltenCell? cell = s.Cell();
      if (
        cell == null
        || cell.CellAmount <= 0
        || cell.CellMetalType.Length == 0
      ) {
        s.Renderer.FillRatio = 0f;
        s.Renderer.MetalStack = null;
        continue;
      }

      s.Renderer.FillRatio = GameMath.Clamp(s.Fill(cell), 0f, 1f);
      s.Renderer.Temperature = cell.CellTemperature;
      Item? item = Api.World.GetItem(new AssetLocation(SurfaceOf(cell)));
      s.Renderer.MetalStack = item != null ? new ItemStack(item) : null;
    }
  }

  private void DisposeSurfaces() {
    foreach (Surface s in _surfaces)
      s.Renderer.Dispose();
    _surfaces.Clear();
  }

  #endregion

  #region HUD

  public override void GetBlockInfo(IPlayer forPlayer, StringBuilder dsc) {
    base.GetBlockInfo(forPlayer, dsc);

    if (Basin is not { } basin)
      return;

    if (basin.CellAmount > 0)
      dsc.AppendLine(
        Lang.Get(
          "iiex:castingbed-basin",
          basin.CellAmount,
          MoltenMetal.FormatTemperature(basin.CellTemperature)
        )
      );
    else
      dsc.AppendLine(Lang.Get("iiex:castingbed-empty"));

    int ready = 0;
    int castings = 0;
    int cooling = 0;
    int capacity = 0;
    int held = 0;
    string? slotLine = null;
    BedSlot? looked = SandBedLayout.SlotOfControl(
      ControlHit.LookedAt(Block, Api.World, Pos, forPlayer).Id
    );
    var rowCells = new IMoltenCell?[SandBedLayout.Rows];
    IMoltenCell? mainCell = null;
    if (Block is BlockSandCastingBed bed) {
      IReadOnlyDictionary<BlockPos, BedSlot> slots = bed.SlotCells(Pos);
      foreach ((BlockPos cellPos, BedSlot slot) in slots) {
        capacity += SandBedLayout.CapacityOf(slot, StateOf(slot));
        if (
          this.BlockEntityAt<BlockEntity>(cellPos)
            ?.GetBehavior<BEBehaviorMoltenCell>()
          is not { } cell
        )
          continue;
        if (IsCarved(slot)) {
          if (slot.IsMain)
            mainCell = cell;
          else
            rowCells[slot.Row - 1] = cell;
        }
        if (cell.CellAmount <= 0)
          continue;
        held += cell.HeldAmount;
        if (looked == slot)
          slotLine = SlotLine(slot, cell);
        if (!slot.IsMold)
          continue; // count the sow rows only
        if (cell.IsHardened) {
          if (cell.CellMetalType == PigIronCode && cell.SlagAmount == 0)
            ready += DenominateRow(cell.CellAmount).Pigs;
          else
            castings++;
        } else
          cooling++;
      }
    }

    if (capacity > 0)
      dsc.AppendLine(
        held > 0
          ? Lang.Get("iiex:castingbed-filling", held, capacity)
          : Lang.Get("iiex:castingbed-capacity", capacity)
      );
    if (slotLine != null)
      dsc.AppendLine(slotLine);
    if (
      basin.CellAmount > 0
      && mainCell != null
      && NextRow(mainCell, basin, rowCells) is { } next
    )
      dsc.AppendLine(
        Lang.Get("iiex:castingbed-next", Array.IndexOf(rowCells, next) + 1)
      );

    if (ready > 0 && castings > 0)
      dsc.AppendLine(
        Lang.Get("iiex:castingbed-pigs-castings-ready", ready, castings)
      );
    else if (ready > 0)
      dsc.AppendLine(Lang.Get("iiex:castingbed-pigs-ready", ready));
    else if (castings > 0)
      dsc.AppendLine(Lang.Get("iiex:castingbed-castings-ready", castings));
    if (cooling > 0)
      dsc.AppendLine(Lang.Get("iiex:castingbed-cooling", cooling));
  }

  /// <summary>A cell's thermal state with its solidified latch read first: set metal is never liquid.</summary>
  public static MoltenState SlotState(BEBehaviorMoltenCell cell) =>
    cell.Solidified && cell.CellState == MoltenState.Liquid
      ? MoltenState.Cooling
      : cell.CellState;

  // One metal-holding slot in vanilla's mould line, plus what the slot casts.
  private static string SlotLine(BedSlot slot, BEBehaviorMoltenCell cell) {
    string state = Lang.Get(
      SlotState(cell) switch {
        MoltenState.Liquid => "liquid",
        MoltenState.Hardened => "hardened",
        _ => "soft",
      }
    );
    string metal = MetalRegistry.DisplayName(cell.CellMetalType).ToLower();
    string temperature = MoltenMetal.FormatTemperature(cell.CellTemperature);
    string casts = Lang.Get(CastsKey(slot, cell.CellMetalType));
    return slot.IsMain
      ? Lang.Get(
        "iiex:castingbed-channel",
        cell.CellAmount,
        cell.MaxUnitCapacity,
        state,
        metal,
        temperature,
        casts
      )
      : Lang.Get(
        "iiex:castingbed-row",
        slot.Row,
        cell.CellAmount,
        cell.MaxUnitCapacity,
        state,
        metal,
        temperature,
        casts
      );
  }

  /// <summary>The lang key naming what a slot's metal comes out as: the main channel and any mould of a
  /// metal other than pig iron or slag give lumps, a pig-iron mould pigs, a slag mould bricks.</summary>
  public static string CastsKey(BedSlot slot, string metalCode) =>
    !slot.IsMold ? "iiex:castingbed-casts-lumps"
    : metalCode == PigIronCode ? "iiex:castingbed-casts-pigs"
    : metalCode == SlagItemDefinitions.MoltenCode
      ? "iiex:castingbed-casts-bricks"
    : "iiex:castingbed-casts-lumps";

  #endregion

  #region Serialization

  // The carved surface, one byte per slot, positional against SandBedLayout.Slots. That order is part of
  // the save format.
  private const string SlotsKey = "bed_slots";

  protected override void DeclareState(ExBlockState state) =>
    state.Tree(
      SlotsKey,
      tree => {
        var packed = new byte[_slots.Length];
        for (int i = 0; i < _slots.Length; i++)
          packed[i] = (byte)_slots[i];
        tree.SetBytes(SlotsKey, packed);
      },
      (tree, world) => {
        byte[]? packed = tree.GetBytes(SlotsKey);
        for (int i = 0; i < _slots.Length; i++) {
          // A missing or truncated array reads as uncarved sand, as does a state the slot cannot hold.
          BedSlotState slotState =
            packed != null && i < packed.Length
              ? (BedSlotState)packed[i]
              : BedSlotState.Sand;
          _slots[i] = SandBedLayout.Slots[i].Accepts(slotState)
            ? slotState
            : BedSlotState.Sand;
        }
      }
    );

  /// <summary>Breaking the bed returns the sand the click paid.</summary>
  public override void OnBlockBroken(IPlayer? byPlayer = null) {
    FirstSand.Refund(this, BlockSandCastingBed.SandPaid, byPlayer);
    base.OnBlockBroken(byPlayer);
  }

  // True: the construction behaviour suppresses the block's own mesh and the bed has no clip to animate,
  // so the built base, the laid sand and the carved channels are drawn here.
  public override bool OnTesselation(
    ITerrainMeshPool mesher,
    ITesselatorAPI tesselator
  ) {
    if (Api is not ICoreClientAPI capi)
      return base.OnTesselation(mesher, tesselator);

    string[] elements = SandBedLayout.Compose(
      GetBehavior<ExRightClickConstructable>()?.shape?.SelectiveElements,
      _slots,
      IsConstructed
    );
    if (
      ExMeshCache.GetOrCreate(
        capi,
        Block,
        "bed|" + string.Join(",", elements),
        () => BuildBed(tesselator, elements)
      ) is { } mesh
    )
      mesher.AddMeshData(mesh);
    base.OnTesselation(mesher, tesselator);
    return true;
  }

  private MeshData? BuildBed(ITesselatorAPI tesselator, string[] elements) {
    if (
      ExMeshCache.LoadShape(Api!, ExMeshCache.ShapePathOf(Block))
      is not { } shape
    )
      return null;

    tesselator.TesselateShape(
      Block,
      ExShapeElements.Pruned(shape, elements),
      out MeshData mesh
    );
    ExMesh.RotateByShape(mesh, Block);
    return mesh;
  }

  public override void ToTreeAttributes(ITreeAttribute tree) {
    base.ToTreeAttributes(tree);
    _glow.Save(tree, _lastGlow);
    tree.SetBool("pouring", Pouring);
  }

  public override void FromTreeAttributes(
    ITreeAttribute tree,
    IWorldAccessor world
  ) {
    BedSlotState[] carved = [.. _slots];
    base.FromTreeAttributes(tree, world);
    byte before = _lastGlow;
    if (_glow.Load(tree, out byte saved))
      _lastGlow = saved;
    Pouring = tree.GetBool("pouring");
    if (Api?.Side != EnumAppSide.Client)
      return;
    // The packet that carries a slot change asks for no redraw of its own.
    if (!_slots.SequenceEqual(carved))
      Api.World.BlockAccessor.MarkBlockDirty(Pos);
    if (Block is BlockSandCastingBed bed)
      GlowRelight.Follow(this, before, _lastGlow, bed.LightCell(Pos));
  }

  #endregion
}
