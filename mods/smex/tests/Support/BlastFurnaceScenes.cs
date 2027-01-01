using System.IO;
using System.Linq;
using System.Text;
using ExpandedLib.Industry.Pipes;
using ExpandedLib.Testing;
using Newtonsoft.Json.Linq;
using PipesAndPowerExpanded.BlockNetworkPipe.BlockEntities;
using PipesAndPowerExpanded.Tests;
using SteelmakingExpanded.BlockNetworkMolten.BlockEntities;
using SteelmakingExpanded.BlockStructures.BlastFurnace;
using SteelmakingExpanded.BlockStructures.BlastFurnace.BlockEntities;
using SteelmakingExpanded.BlockStructures.CowperStove.BlockEntities;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;

namespace SteelmakingExpanded.Tests;

/// <summary>
/// Drives the blast furnace's primary process headlessly (handbook blast-furnace + hot-blast
/// articles): a charged, lit hearth fed hot blast through its tuyeres climbs past iron's melting
/// point, enters the Melting phase, turns burden into molten iron, and taps it into a canal -
/// the steelmaking line's first stage. Stands up the peripherals the gated <c>OnProductionTick</c>
/// reads (hearth burden piles, blast-fed tuyeres) and the iron tap + canal, then drives the tick.
/// Timers are fast-forwarded so the multi-minute melt is reachable in a test.
/// </summary>
internal sealed class BlastFurnaceRig {
  public readonly TestWorld World;

  /// <summary>The furnace the door's cell holds now; the last one held once the door is gone.</summary>
  public BlockEntityBlastFurnace Furnace =>
    _furnace =
      World.GetBlockEntity(_pos) as BlockEntityBlastFurnace ?? _furnace;

  public BlockEntityMoltenCanalStart? Canal { get; private set; }

  private static readonly string DoorFile = Path.Combine(
    ModTree.Root,
    "smex/assets/smex/blocktypes/blastfurnace/door.json"
  );

  private BlockEntityBlastFurnace _furnace;
  private BlockEntityCowperStove? _stove;
  private PipeNetwork? _spent;
  private readonly BlockPos _pos;
  private readonly PipeNetwork[] _tuyeres;
  private readonly System.Collections.Generic.List<BlockPos> _pilePositions =
  [];
  private PipeNetwork[]? _flues;
  private readonly string?[] _media = [null, null];
  private float _blastTemp = -1f;
  private float _blastVolume = 150f;

  /// <param name="burden">Burden loaded into the hearth.</param>
  /// <param name="pileSize">Burden per pile, filling the hearth from its floor up; 0 splits the
  /// charge across two piles.</param>
  /// <param name="at">The door's cell; null puts it at (0, 16, 0).</param>
  /// <param name="layout">Whether the door block carries the attributes of its blocktype, the layout
  /// among them.</param>
  public BlastFurnaceRig(
    int burden = 400,
    int pileSize = 0,
    BlockPos? at = null,
    bool layout = false
  ) {
    _pos = at ?? new BlockPos(0, 16, 0);
    World = new TestWorld();
    World.RegisterItem("game:ingot-iron", 1500f);
    World.RegisterItem("smex:slag");
    World.RegisterNetwork("pipe", s => new PipeNetwork(s));

    _furnace = new BlockEntityBlastFurnace {
      Pos = _pos,
      Block = TestBlocks.Configure(
        new Block(),
        "smex:blastfurnacedoor-north",
        1,
        ("side", "north")
      ),
      BaseAngleRad = 0f,
    };
    if (layout)
      _furnace.Block.Attributes = new JsonObject(
        JObject.Parse(File.ReadAllText(DoorFile))["attributes"]!
      );
    else
      SaveFixtures.ShippedFastForward(
        _furnace.Block,
        "smex/assets/smex/blocktypes/blastfurnace/door.json"
      );
    World.Place(_pos, _furnace.Block, _furnace);
    World.Attach(_furnace);
    ReflectionHelpers.Invoke(Furnace, "UpdateStructureRotation");
    ReflectionHelpers.Invoke(Furnace, "CacheAttributes");
    ReflectionHelpers.SetProperty(
      Furnace,
      nameof(Furnace.StructureComplete),
      true
    );
    // Initialize (which scans for the gas-outlet/tuyere cells) isn't run headlessly - do that scan
    // so the tick reads the tuyeres we place below.
    ReflectionHelpers.Invoke(Furnace, "ScanForOutlets");

    if (pileSize > 0)
      FillHearth(burden, pileSize);
    else {
      BurdenPile(_pos.AddCopy(0, 0, 2), burden / 2);
      BurdenPile(_pos.AddCopy(0, -1, 2), burden - burden / 2);
    }

    // Tuyeres: a pipe at each tuyere cell, each its own blast network.
    _tuyeres =
    [
      Tuyere(_pos.AddCopy(0, -2, 1), 20),
      Tuyere(_pos.AddCopy(0, -2, 3), 21),
    ];
  }

  private void FillHearth(int burden, int pileSize) {
    BlockPos[] ports =
    [
      _pos.AddCopy(0, -2, 1),
      _pos.AddCopy(0, -2, 3),
      _pos.AddCopy(0, 3, 1),
      _pos.AddCopy(0, 3, 2),
      _pos.AddCopy(0, 3, 3),
    ];
    for (int y = -3; y <= 3 && burden > 0; y++)
      for (int x = -1; x <= 1 && burden > 0; x++)
        for (int z = 1; z <= 3 && burden > 0; z++) {
          BlockPos pos = _pos.AddCopy(x, y, z);
          if (System.Array.Exists(ports, p => p.Equals(pos)))
            continue;
          int units = System.Math.Min(pileSize, burden);
          BurdenPile(pos, units);
          burden -= units;
        }
  }

  private void BurdenPile(BlockPos pos, int units) {
    var pile = new BlockEntityCoalPile { Pos = pos.Copy() };
    var inv = new InventoryGeneric(1, "coalpile", "test", World.Api, null);
    var burden = new Item {
      Code = new AssetLocation("smex", "burden"),
      ItemId = 4242,
    };
    inv[0].Itemstack = new ItemStack(burden, units);
    ReflectionHelpers.SetField(pile, "inventory", inv);
    ReflectionHelpers.SetField(pile, "burning", true);
    World.Place(
      pos,
      TestBlocks.Configure(
        new Block(),
        "game:coalpile",
        50 + pos.Y,
        ("dummy", "x")
      ),
      pile
    );
    World.Attach(pile);
    _pilePositions.Add(pos.Copy());
  }

  /// <summary>
  /// Puts an accepting pipe on each gas-outlet cell, so the flue is open and the exhaust the
  /// furnace pushes actually lands somewhere. The sealed-stub variant is
  /// <see cref="WithBlockedExhaust"/>.
  /// </summary>
  public BlastFurnaceRig WithOpenExhaust() {
    _flues =
    [
      Tuyere(_pos.AddCopy(0, 3, 1), 30),
      Tuyere(_pos.AddCopy(0, 3, 3), 31),
    ];
    return this;
  }

  /// <summary>
  /// Puts a fireclay outlet open on top on each gas-outlet cell with a chimney standing on it, so
  /// both flues draw.
  /// </summary>
  public BlastFurnaceRig WithChimneyedExhaust() {
    _flues =
    [
      ChimneyedOutlet(_pos.AddCopy(0, 3, 1), 32),
      ChimneyedOutlet(_pos.AddCopy(0, 3, 3), 33),
    ];
    return this;
  }

  /// <summary>Stands a cold, built cowper stove on the front outlet: two pipes of exhaust to its intake, and
  /// its spent outlet emptied each second as by a stack.</summary>
  public BlastFurnaceRig WithStove() {
    BlockPos outlet = _pos.AddCopy(0, 3, 1);
    World.Place(
      outlet.SouthCopy(),
      TestBlocks.Configure(new Block(), "game:rock", 92)
    );
    BlockPos at = outlet.NorthCopy(2);
    _stove = CowperRig.Stand(World, at);
    World.Place(at, _stove.Block, _stove);
    Tuyere(outlet.NorthCopy(), 40);
    _flues = [Tuyere(outlet, 30)];
    _spent = CowperRig.SpentOutlet(World, _stove);
    return this;
  }

  /// <summary>The stove of <see cref="WithStove"/> that its cell holds now.</summary>
  public BlockEntityCowperStove Stove =>
    (BlockEntityCowperStove)World.GetBlockEntity(_stove!.Pos)!;

  /// <summary>Heat in the core of <see cref="Stove"/>, deg C.</summary>
  public float StoveCore =>
    (float)ReflectionHelpers.GetField(Stove, "_internalTemperature")!;

  /// <summary>Temperature of the first outlet's run, deg C.</summary>
  public float FlueTemp => _flues![0].State!.Temperature;

  private PipeNetwork ChimneyedOutlet(BlockPos pos, int id) {
    var outlet = PpexScenes.UpOutlet(id);
    var be = new BlockEntityPipeOutlet { Pos = pos.Copy(), Block = outlet };
    World.Place(pos, outlet, be);
    World.Attach(be);
    World.AddNode(pos, "pipe");
    ReflectionHelpers.SetProperty(be, nameof(be.NetworkSystem), World.Networks);
    World.Place(pos.UpCopy(), PpexScenes.Chimney(id + 10));
    return (PipeNetwork)World.NetworkAt(pos)!;
  }

  /// <summary>Puts a pipe on each gas-outlet cell with one end open to the air and the other walled
  /// up.</summary>
  public BlastFurnaceRig WithOneOpenEndAFlue() {
    WithOpenExhaust();
    World.Place(
      _pos.AddCopy(0, 3, 2),
      TestBlocks.Configure(new Block(), "game:rock", 92)
    );
    return this;
  }

  /// <summary>Ticks the flues and then the furnace, once a second. <paramref name="medium"/>, where
  /// given, is fed into the flues between the two.</summary>
  public BlastFurnaceRig TickWithFlues(int seconds, string? medium = null) {
    for (int i = 0; i < seconds; i++) {
      foreach (var flue in _flues!) {
        flue.OnTick(World.Accessor, 1f, World.Networks);
        if (medium != null)
          Feed(flue, medium, 200f);
      }
      Tick();
    }
    return this;
  }

  /// <summary>Exhaust (L/s) the furnace pushed into its outlets on the last tick, summed.</summary>
  public float ExhaustVented =>
    (float)ReflectionHelpers.GetField(Furnace, "_exhaustVented")!;

  /// <summary>Exhaust gas standing in the flue networks - what the furnace has vented into them.</summary>
  public float ExhaustProduced {
    get {
      float total = 0f;
      foreach (var net in _flues ?? [])
        if (net?.State is { MediumType: "Exhaust" } state)
          total += state.Volume;
      return total;
    }
  }

  /// <summary>Sets every hearth pile burning again, as a player relighting the charge.</summary>
  public BlastFurnaceRig RelightHearth() {
    foreach (var pos in _pilePositions)
      if (
        World.Api.World.BlockAccessor.GetBlockEntity(pos)
        is BlockEntityCoalPile pile
      )
        ReflectionHelpers.SetField(pile, "burning", true);
    return this;
  }

  /// <summary>Whether any hearth pile is still burning - the hearth is alight.</summary>
  public bool HearthAlight {
    get {
      foreach (var pos in _pilePositions)
        if (
          World.Api.World.BlockAccessor.GetBlockEntity(pos)
          is BlockEntityCoalPile { IsBurning: true }
        )
          return true;
      return false;
    }
  }

  private PipeNetwork Tuyere(BlockPos pos, int id) {
    var pipe = PipeTestWorld.MakePipe(orientation: "ns", id: id);
    var be = new BlockEntityPipe { Pos = pos.Copy(), Block = pipe };
    World.Place(pos, pipe, be);
    World.Attach(be);
    World.AddNode(pos, "pipe");
    ReflectionHelpers.SetProperty(be, nameof(be.NetworkSystem), World.Networks);
    return (PipeNetwork)World.NetworkAt(pos)!;
  }

  /// <summary>
  /// Puts a one-pipe stub on each gas-outlet cell. A single node holds only one pipe's worth, so it
  /// saturates within a couple of ticks and the flue reads as blocked - the state a player reaches
  /// by valving their cowper stoves off the exhaust main, as the handbook's regenerator swap
  /// requires. Without this the rig has no outlets at all and the choke path never runs.
  /// </summary>
  public BlastFurnaceRig WithBlockedExhaust() {
    Tuyere(_pos.AddCopy(0, 3, 1), 30);
    Tuyere(_pos.AddCopy(0, 3, 3), 31);
    // Seal both stubs. An open end vents 8 L/s at 1 atm, which frees enough room for the next tick
    // to be accepted - so an unsealed stub only chokes intermittently and the extinguish timer
    // keeps resetting. The player's case is a main whose sink has been valved away: sealed, full,
    // and refusing every tick.
    foreach (var z in new[] { 0, 2, 4 })
      World.Place(
        _pos.AddCopy(0, 3, z),
        TestBlocks.Configure(new Block(), "game:rock", 90 + z)
      );
    return this;
  }

  /// <summary>
  /// Turns the air blowers on: pressurised blast at <paramref name="temp"/> delivered to each tuyere
  /// every tick. <paramref name="litresPerTuyere"/> is what the blowers can actually make - leave it
  /// at the default for an unlimited supply, or set it below the furnace's demand to model a plant
  /// whose blowers cannot keep up.
  /// </summary>
  public BlastFurnaceRig FeedBlast(
    float temp = 950f,
    float litresPerTuyere = 150f
  ) {
    _blastTemp = temp;
    _blastVolume = litresPerTuyere;
    return this;
  }

  /// <summary>Puts <paramref name="medium"/> into one tuyere's run every tick, whatever the blowers
  /// give the other.</summary>
  public BlastFurnaceRig FeedTuyere(int tuyere, string medium) {
    _media[tuyere] = medium;
    return this;
  }

  /// <summary>Opens the furnace door.</summary>
  public BlastFurnaceRig OpenDoor() {
    var door = new BEBehaviorDoor(Furnace);
    ReflectionHelpers.SetField(door, "opened", true);
    Furnace.Behaviors.Add(door);
    return this;
  }

  /// <summary>Puts one hearth pile out, so the charge is alight only in part.</summary>
  public BlastFurnaceRig LeaveOnePileUnlit() {
    ReflectionHelpers.SetField(HearthPiles.Last(), "burning", false);
    return this;
  }

  /// <summary>Stands an unlit pile of 16 burden high in the shaft, touching no other pile.</summary>
  public BlastFurnaceRig WithAPileApart() {
    BurdenPile(_pos.AddCopy(-1, 3, 1), 16);
    return LeaveOnePileUnlit();
  }

  /// <summary>Puts every hearth pile out but the first.</summary>
  public BlastFurnaceRig LightOnePileOnly() {
    foreach (var pile in HearthPiles.Skip(1))
      ReflectionHelpers.SetField(pile, "burning", false);
    return this;
  }

  /// <summary>Adds <paramref name="units"/> of burden to the first pile, as the hopper does.</summary>
  public BlastFurnaceRig Load(int units) {
    HearthPiles.First().inventory[0].Itemstack.StackSize += units;
    return this;
  }

  /// <summary>The door's info text, read past the second for which the furnace keeps it.</summary>
  public string Info() {
    World.AdvanceBlockEntityTime(1500);
    var text = new StringBuilder();
    Furnace.GetBlockInfo(null!, text);
    return text.ToString();
  }

  /// <summary>Cuts the blast off (the air blowers stopped / the cowpers ran cold).</summary>
  public BlastFurnaceRig CutBlast() {
    _blastTemp = -1f;
    return this;
  }

  /// <summary>Places an open iron tap below the furnace with a canal start under it.</summary>
  public BlastFurnaceRig WithIronTapAndCanal() {
    BlockPos tapPos = Global(2, -2, 2);
    var tap = new BlockEntityBlastFurnaceTap {
      Pos = tapPos.Copy(),
      Block = TestBlocks.Configure(
        new Block(),
        "smex:blastfurnacetap-north",
        30,
        ("side", "north")
      ),
    };
    World.Place(tapPos, tap.Block, tap);
    World.Attach(tap);
    tap.TogglePouring(); // open

    BlockPos canalPos = tapPos.AddCopy(BlockFacing.NORTH.Opposite).DownCopy();
    Canal = new BlockEntityMoltenCanalStart {
      Pos = canalPos.Copy(),
      Block = TestBlocks.Configure(
        new Block(),
        "smex:moltencanalstart-ns",
        31,
        ("type", "start"),
        ("orientation", "ns")
      ),
    };
    World.Place(canalPos, Canal.Block, Canal);
    World.Attach(Canal);
    return this;
  }

  private BlockPos Global(int x, int y, int z) =>
    (BlockPos)ReflectionHelpers.Invoke(Furnace, "GetGlobalPos", x, y, z)!;

  /// <summary>Advances the furnace tick <paramref name="ticks"/> times, re-feeding blast each tick.</summary>
  public BlastFurnaceRig Tick(int ticks = 1) {
    for (int i = 0; i < ticks; i++) {
      FeedTuyeres();
      ReflectionHelpers.Invoke(Furnace, "OnProductionTick", 1f);
      if (_stove != null)
        ReflectionHelpers.Invoke(Stove, "OnProductionTick", 1f);
    }
    return this;
  }

  /// <summary>Readies the runs for a second: the blast into the tuyeres, the spent exhaust gone.</summary>
  private void FeedTuyeres() {
    for (int t = 0; t < _tuyeres.Length; t++)
      if (_media[t] is { } medium)
        Feed(_tuyeres[t], medium, 200f);
      else if (_blastTemp >= 0f)
        Feed(_tuyeres[t], "Air", _blastTemp);
    foreach (var net in _tuyeres)
      net.Settle();
    _spent?.TryConsumeGas(float.MaxValue, World.Accessor);
  }

  /// <summary>This plant as one that can be left. A second runs on the machines' own listeners; the figure is
  /// the burden, the iron and the heat of the hearth and the stove, summed.</summary>
  public LeftPlant Left() =>
    new() {
      World = World,
      Machines = _stove == null ? [_pos] : [_pos, _stove.Pos],
      Step = () => {
        FeedTuyeres();
        World.Tick(1);
        World.AdvanceBlockEntityTime(1000);
      },
      Figure = () =>
        HearthBurden + MoltenIron + Temp + (_stove == null ? 0f : StoveCore),
    };

  private void Feed(PipeNetwork net, string medium, float temp) {
    if (medium == "Water")
      net.TryProduceLiquid(_blastVolume, 20f, 2f, World.Accessor);
    else
      net.TryProduceGas(
        _blastVolume,
        temp,
        medium,
        World.Accessor,
        maxOutputPressure: 5f
      );
    net.BroadcastUpdate(World.Accessor); // push Medium/Pressure/Temperature to the tuyere pipes
  }

  /// <summary>Real seconds per game hour at the default calendar speed: 48 minutes a day.</summary>
  public const double SecondsPerGameHour = 120.0;

  /// <summary>Burden standing in the hearth piles now, counted off the piles themselves.</summary>
  public int HearthBurden {
    get {
      int total = 0;
      foreach (var pos in _pilePositions)
        if (
          World.Api.World.BlockAccessor.GetBlockEntity(pos)
          is BlockEntityCoalPile pile
        )
          foreach (var slot in pile.inventory)
            if (!slot.Empty && slot.Itemstack.Collectible.Code.Path == "burden")
              total += slot.StackSize;
      return total;
    }
  }

  /// <summary>The hearth piles still standing.</summary>
  public System.Collections.Generic.IEnumerable<BlockEntityCoalPile> HearthPiles {
    get {
      foreach (var pos in _pilePositions)
        if (
          World.Api.World.BlockAccessor.GetBlockEntity(pos)
          is BlockEntityCoalPile pile
        )
          yield return pile;
    }
  }

  /// <summary>Takes the furnace out of its complete state, as the check that finds a wall cell gone
  /// does.</summary>
  public BlastFurnaceRig LoseStructure() {
    ReflectionHelpers.SetProperty(
      Furnace,
      nameof(Furnace.StructureComplete),
      false
    );
    ReflectionHelpers.Invoke(Furnace, "OnStructureLost");
    return this;
  }

  /// <summary>Hearth piles still standing.</summary>
  public int PileCount {
    get {
      int count = 0;
      foreach (var pos in _pilePositions)
        if (
          World.Api.World.BlockAccessor.GetBlockEntity(pos)
          is BlockEntityCoalPile
        )
          count++;
      return count;
    }
  }

  /// <summary>
  /// Runs <paramref name="seconds"/> one-second furnace ticks with the game clock moving at
  /// <see cref="SecondsPerGameHour"/>, the hearth piles' own burn tick and every other block-entity
  /// listener firing on their intervals. <paramref name="eachSecond"/> runs before each tick.
  /// </summary>
  public BlastFurnaceRig RunOnGameClock(
    int seconds,
    System.Action<BlastFurnaceRig>? eachSecond = null
  ) {
    foreach (var pos in _pilePositions)
      if (
        World.Api.World.BlockAccessor.GetBlockEntity(pos) is BlockEntityCoalPile {
          IsBurning: true
        } pile
      )
        pile.RegisterServerTickListener();
    for (int i = 0; i < seconds; i++) {
      eachSecond?.Invoke(this);
      World.AdvanceHours(1.0 / SecondsPerGameHour);
      Tick(1);
      World.AdvanceBlockEntityTime(1000);
    }
    return this;
  }

  #region Fast-forward + accessors

  public BlastFurnaceRig SetState(BlastFurnaceState s) {
    ReflectionHelpers.SetProperty(Furnace, nameof(Furnace.State), s);
    return this;
  }

  public BlastFurnaceRig SetTemp(float t) {
    ReflectionHelpers.SetField(Furnace, "_internalTemp", t);
    return this;
  }

  public BlastFurnaceRig SetBelowMeltingSeconds(float s) {
    ReflectionHelpers.SetField(Furnace, "_belowMeltingSeconds", s);
    return this;
  }

  public BlastFurnaceRig SetMeltSeconds(float s) {
    ReflectionHelpers.SetField(Furnace, "_meltSeconds", s);
    return this;
  }

  public BlastFurnaceRig SetMoltenIron(float v) {
    ReflectionHelpers.SetField(Furnace, "_moltenIron", v);
    return this;
  }

  public BlastFurnaceRig SetMoltenSlag(float v) {
    ReflectionHelpers.SetField(Furnace, "_moltenSlag", v);
    return this;
  }

  public BlastFurnaceState State => Furnace.State;
  public float Temp =>
    (float)ReflectionHelpers.GetField(Furnace, "_internalTemp")!;

  /// <summary>Burden still in the hearth, as the last tick counted it. Falls only when a melt
  /// cycle actually completes, so it is the honest witness for "is this furnace still working".</summary>
  public int BurdenCount =>
    (int)ReflectionHelpers.GetField(Furnace, "_cachedBurdenCount")!;

  /// <summary>Seconds accrued toward extinguishing. Stays 0 while nothing counts as a disruption.</summary>
  public float ExtinguishSeconds =>
    (float)ReflectionHelpers.GetField(Furnace, "_extinguishSeconds")!;

  public float MoltenIron =>
    (float)ReflectionHelpers.GetField(Furnace, "_moltenIron")!;
  public float MoltenSlag =>
    (float)ReflectionHelpers.GetField(Furnace, "_moltenSlag")!;
  public int CanalIron => Canal?.CellAmount ?? 0;

  /// <summary>The hearth ceiling the last tick computed from the blast it was fed.</summary>
  public float TargetTemp =>
    (float)ReflectionHelpers.GetField(Furnace, "_targetTemp")!;

  /// <summary>The melt multiplier the last tick ran at - heat margin and air supply combined.</summary>
  public float MeltSpeed =>
    (float)ReflectionHelpers.GetField(Furnace, "_meltSpeed")!;

  /// <summary>Air the tuyeres actually took last tick.</summary>
  public float AirDrawn =>
    (float)ReflectionHelpers.GetField(Furnace, "_airDrawn")!;

  /// <summary>Air the melt asked for last tick.</summary>
  public float AirRequested =>
    (float)ReflectionHelpers.GetField(Furnace, "_airRequested")!;

  #endregion
}
