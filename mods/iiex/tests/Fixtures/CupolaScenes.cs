using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Definitions;
using ExpandedLib.Helpers;
using ExpandedLib.Industry;
using ExpandedLib.Industry.Heat;
using ExpandedLib.Industry.Metals;
using ExpandedLib.Industry.Pipes;
using ExpandedLib.Machines;
using ExpandedLib.Networks;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.Networks.Molten.Canals;
using IronIndustryExpanded.Structures.Furnaces;
using IronIndustryExpanded.Structures.Furnaces.BlastFurnace;
using IronIndustryExpanded.Structures.Furnaces.Brickwork;
using IronIndustryExpanded.Structures.Furnaces.Brickwork.Courses;
using IronIndustryExpanded.Structures.Furnaces.Charging;
using IronIndustryExpanded.Structures.Furnaces.Cupola;
using IronIndustryExpanded.Structures.Furnaces.Lining;
using IronIndustryExpanded.Structures.Furnaces.Puddling;
using IronIndustryExpanded.Structures.Furnaces.Tapping;
using IronIndustryExpanded.Tests;
using Newtonsoft.Json.Linq;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;

namespace IronIndustryExpanded.Tests;

/// <summary>Drives the cupola furnace headlessly around a real
/// <see cref="BlockEntityCupolaFurnace"/>, standing up a shaft, tuyere and taps for a scene
/// to charge, light, blow and tap.</summary>
internal sealed class CupolaRig {
  public readonly TestWorld World;
  public readonly BlockEntityCupolaFurnace Furnace;
  public BlockEntityMoltenCanalStart? CastIronCanal { get; private set; }

  /// <summary>The standing structure, for tests that address cells by their authored local offsets.</summary>
  public readonly StructureRig Structure;

  private readonly BlockPos _pos = new(0, 16, 0);
  private PipeNetwork[] _tuyeres;
  private readonly BurdenMix? _burden;
  private readonly string _chargeCode;

  /// <summary>The fuel this scene lays its rounds with; see <see cref="WithFuel"/>.</summary>
  private string _fuelCode = CokeCode;
  private float _blastTemp = -1f;
  private float _blastPressure = 5f;

  /// <param name="charge">Metal units laid into the shaft; 0 fills it to capacity, negative leaves it empty.</param>
  /// <param name="burden">Composition stamped on the charge; coke fraction sets the heat balance.</param>
  /// <param name="chargeCode">Item path in the iiex domain that the shaft piles hold.</param>
  /// <param name="tuyereBlocks">False leaves the hearth's two tuyere cells as the fillers the layout wants.</param>
  /// <param name="topStood">True stands the finished top part, so the structure stays complete under its monitor tick.</param>
  public CupolaRig(
    int charge = 0,
    BurdenMix? burden = null,
    string chargeCode = "metalchunk-pigiron",
    bool tuyereBlocks = true,
    bool topStood = false
  ) {
    _burden = burden ?? new BurdenMix(60f, 5f, 35f);
    _chargeCode = chargeCode;
    World = new TestWorld();
    // Server side: the production tick branches on Side == Server.
    World.World.Side.Returns(EnumAppSide.Server);

    // Registers both cast-iron and slag codes; the tap's metal lookup resolves regardless of
    // registry state.
    World.RegisterItem("iiex:ingot-castiron", 1200f);
    World.RegisterItem("game:ingot-castiron", 1200f);
    World.RegisterItem("iiex:slag", 1200f);
    World.RegisterItem("game:ingot-slag", 1200f);
    // What the hearth's lining gives back when the furnace is broken.
    World.RegisterItem("game:refractorybrick-fired-tier1");
    // The block the melt pools into, with the two cells that hold the metal.
    HearthRig.Register(World, "iiex:hearthmetal-castiron", 70);

    // The charge pile block and entity factory the cupola's SyncChargeBlocks materializes onto
    // its column.
    World.RegisterBlockEntityFactory(
      "iiex.BlockEntityChargePile",
      () => new BlockEntityChargePile()
    );
    Block chargePile = TestBlocks.Configure(
      new Block(),
      BlockChargePile.PileCode.ToShortString(),
      71,
      ("type", "chargepile")
    );
    chargePile.EntityClass = "iiex.BlockEntityChargePile";
    World.Register(chargePile);
    World.RegisterItem("iiex:" + chargeCode);

    IndustryModule.RegisterNetworkTypes(World.Networks);

    var stood = CupolaScenes.StandCupola(
      World,
      _pos,
      turn: 0,
      DefinitionStages.Last(BlockCupolaHearth.Definitions),
      topStage: topStood
        ? DefinitionStages.Last(BlockCupolaTop.Definitions)
        : -1
    );
    Furnace = stood.Furnace;
    Structure = stood.Structure;

    // Tuyeres north (0,2,-1) and south (0,2,1), one course above the well, paid on the hearth's filler cells.
    _tuyeres = tuyereBlocks
      ?
      [
        Tuyere(Structure.Cell(0, 2, -1), 40),
        Tuyere(Structure.Cell(0, 2, 1), 41),
      ]
      : [];

    // Charged after the structure completes; a push before that lands nowhere silently.
    if (charge >= 0)
      Lay(charge > 0 ? charge : ShaftCapacityUnits);
  }

  /// <summary>Litres each tuyere's network holds, north tuyere first.</summary>
  public float[] TuyereVolumes =>
    [.. _tuyeres.Select(n => n.State?.Volume ?? 0f)];

  /// <summary>Total units the shaft can hold across all columns.</summary>
  public int ShaftCapacityUnits {
    get {
      int total = 0;
      foreach (var (x, z) in Furnace.ShaftColumns.Keys)
        total += Furnace.Shaft().Capacity(x, z);
      return total;
    }
  }

  /// <summary>Lays <paramref name="total"/> units of the scene's charge into the shaft, clamped
  /// to each column's capacity.</summary>
  /// <param name="rounds">True lays fuel-and-metal rounds; false lays charge alone (unburnable).</param>
  private void Lay(int total, bool rounds = true) {
    if (total <= 0)
      return;
    int remaining = total;
    var keys = new List<(int X, int Z)>(Furnace.ShaftColumns.Keys);
    keys.Sort((a, b) => a.X != b.X ? a.X.CompareTo(b.X) : a.Z.CompareTo(b.Z));

    foreach (var (x, z) in keys) {
      if (remaining <= 0)
        break;
      ChargeColumn column = Furnace.ChargeColumnAt(x, z)!;
      int give = System.Math.Min(
        remaining,
        Furnace.Shaft().Capacity(x, z) - column.TotalUnits
      );
      if (give <= 0)
        continue;
      if (rounds)
        LayRounds(column, give);
      else
        // One fixed temperature: the charge arrives as a single band.
        column.Push(
          $"iiex:{_chargeCode}",
          give,
          ChargeTemp,
          _burden ?? default
        );
      remaining -= give;
    }

    Furnace.SyncChargeBlocks();
  }

  /// <summary>Units a fuel item takes against one a burden item takes: 1/16 m3 against 1/32. A round stays the furnace's block of units; the scene's fuel fraction is the share of the old one-unit fuel item, so the round holds the same fuel items per metal unit and its fuel share by volume is 2f/(1+f).</summary>
  private const int FuelUnitsPerBurdenUnit = 2;

  /// <summary>Lays <paramref name="units"/> into one column as fuel-then-metal rounds at the
  /// scene's fuel fraction.</summary>
  private void LayRounds(ChargeColumn column, int units) {
    int perRound = System.Math.Max(2, Furnace.ChargeUnitsPerBlock);
    float fuelFrac = (_burden ?? default).FuelFrac;
    float oldShare = fuelFrac > 0f ? fuelFrac : 0.35f;
    float volumeShare = FuelUnitsPerBurdenUnit * oldShare / (1f + oldShare);
    int fuelPerRound = System.Math.Max(1, (int)(perRound * volumeShare));

    int left = units;
    while (left > 0) {
      int fuel = System.Math.Min(fuelPerRound, left);
      column.Push(_fuelCode, fuel, ChargeTemp, default);
      left -= fuel;
      if (left <= 0)
        break;

      int metal = System.Math.Min(perRound - fuelPerRound, left);
      column.Push($"iiex:{_chargeCode}", metal, ChargeTemp, _burden ?? default);
      left -= metal;
    }
  }

  /// <summary>The fuel the scene's rounds are laid with by default.</summary>
  public const string CokeCode = "game:coke";

  /// <summary>Vanilla charcoal: the pre-coke reductant, worth 0.28 of coke per unit.</summary>
  public const string CharcoalCode = "game:charcoal";

  /// <summary>The temperature the scene's charge is laid at; <see cref="ChargeColumn.Push"/>
  /// merges only within 1 C.</summary>
  private const float ChargeTemp = 20f;

  /// <summary>The mix the scene stamped on its charge.</summary>
  public BurdenMix ChargedMix => _burden ?? default;

  /// <summary>Alias for <see cref="FuelBandUnits"/>; equals <see cref="CarbonUnits"/> only on a
  /// coke-charged cupola.</summary>
  public int CokeUnits => FuelBandUnits;

  /// <summary>Charge units standing in fuel bands of any material, by column volume, not by
  /// carbon content.</summary>
  public int FuelBandUnits {
    get {
      int units = 0;
      foreach (ChargeColumn column in Furnace.ShaftColumns.Values)
        foreach (ChargeSegment segment in column.Segments)
          if (BlockEntityFurnaceCore.IsFuelCode(segment.Material))
            units += segment.Units;
      return units;
    }
  }

  /// <summary>Carbon standing in the shaft, in coke units, from each fuel band's volume and
  /// <c>CarbonPerUnit</c>.</summary>
  public float CarbonUnits {
    get {
      float carbon = 0f;
      foreach (ChargeColumn column in Furnace.ShaftColumns.Values)
        foreach (ChargeSegment segment in column.Segments)
          carbon +=
            segment.Units
            * BlockEntityFurnaceCore.CarbonPerUnit(segment.Material);
      return carbon;
    }
  }

  /// <summary>Fills the shaft with charge alone - no fuel bands: a full cupola that cannot burn.</summary>
  public CupolaRig ChargeWithoutCoke(int units = 0) {
    Lay(units > 0 ? units : ShaftCapacityUnits, rounds: false);
    return this;
  }

  /// <summary>Switches which fuel the scene's rounds are laid with (<see cref="CokeCode"/> by
  /// default); must be called before charging.</summary>
  public CupolaRig WithFuel(string fuelCode) {
    _fuelCode = fuelCode;
    return this;
  }

  /// <summary>Lays a full shaft of rounds in <paramref name="fuelCode"/>.</summary>
  public CupolaRig ChargeWithFuel(string fuelCode, int units = 0) {
    WithFuel(fuelCode);
    Lay(units > 0 ? units : ShaftCapacityUnits);
    return this;
  }

  /// <summary>A pipe stood in a blast-fed tuyere cell, and its network.</summary>
  private PipeNetwork Tuyere(BlockPos pos, int id) {
    var pipe = PipeTestWorld.MakePipe(id: id);
    var be = new TuyerePipe(Furnace) { Pos = pos.Copy(), Block = pipe };
    World.Place(pos, pipe, be);
    World.Attach(be);
    World.AddNode(pos, "pipe");
    ReflectionHelpers.SetProperty(be, nameof(be.NetworkSystem), World.Networks);
    return (PipeNetwork)World.NetworkAt(pos)!;
  }

  // The pipe takes a filler cell of the hearth, so it answers for that cell's course iron.
  private sealed class TuyerePipe(ICourseIron hearth)
    : BlockEntityPipe,
      ICourseIron {
    public IReadOnlyList<BlockPos> Course(BlockPos cell) => hearth.Course(cell);

    public CourseIron IronAt(BlockPos cell) => hearth.IronAt(cell);

    public CourseAnswer Asks(BlockPos cell, CourseIron iron) =>
      hearth.Asks(cell, iron);

    public void Set(BlockPos cell, CourseIron iron) => hearth.Set(cell, iron);

    public string? KeepsIron(BlockPos cell) => hearth.KeepsIron(cell);
  }

  /// <summary>Feeds the blast through pipe nodes hosted by the two tuyere fillers, which the structure monitor counts
  /// whole; needs <c>tuyereBlocks: false</c>.</summary>
  public CupolaRig WithTuyerePorts() {
    _tuyeres =
    [
      TuyerePort(Structure.Cell(0, 2, -1), "n"),
      TuyerePort(Structure.Cell(0, 2, 1), "s"),
    ];
    return this;
  }

  private PipeNetwork TuyerePort(BlockPos pos, string face) {
    World.PlaceFillerNode(pos, "pipe", face, Furnace.Pos);
    return (PipeNetwork)World.NetworkAt(pos)!;
  }

  /// <summary>Turns the blast on: air at <paramref name="temp"/> and <paramref name="pressure"/> at the tuyere.</summary>
  public CupolaRig FeedBlast(float temp = 950f, float pressure = 5f) {
    _blastTemp = temp;
    _blastPressure = pressure;
    return this;
  }

  /// <summary>Cuts the blast off.</summary>
  /// <summary>Lights the furnace, through the cast-iron tap when one is stood up, or straight
  /// at the furnace.</summary>
  public CupolaRig BlowIn() {
    BlowInRig.BlowIn(World, Furnace);
    return this;
  }

  public CupolaRig CutBlast() {
    _blastTemp = -1f;
    return this;
  }

  // The tap is a hole of the hearth part itself, in its I cell; it stands open over a canal start at its spout. TryPourMetal spouts at the hole's facing.

  /// <summary>Opens the iron hole of the hearth's I cell (west wall, facing east) over a canal start under its
  /// spout.</summary>
  public CupolaRig WithCastIronTapAndCanal() {
    CastIronCanal = HoleAndCanal(Furnace.IronHole, "east", 30);
    return this;
  }

  private BlockEntityMoltenCanalStart HoleAndCanal(
    FurnaceTapHole hole,
    string side,
    int canalId
  ) {
    hole.SetPlugged(false);

    // The hole pours into the canal start at Pos + facing.Opposite + down (its spout foot).
    BlockPos canalPos = hole
      .Pos.AddCopy(BlockFacing.FromCode(side).Opposite)
      .DownCopy();
    var canal = new BlockEntityMoltenCanalStart {
      Pos = canalPos.Copy(),
      Block = TestBlocks.Configure(
        new Block(),
        "smex:moltencanalstart-ns",
        canalId,
        ("type", "start"),
        ("orientation", "ns")
      ),
    };
    World.Place(canalPos, canal.Block, canal);
    World.Attach(canal);
    return canal;
  }

  private BlockPos Global(int x, int y, int z) =>
    (BlockPos)ReflectionHelpers.Invoke(Furnace, "GetGlobalPos", x, y, z)!;

  /// <summary>The real tunnel door on the drawing's D cell, once <see cref="WithTunnelDoor"/> has stood one up.</summary>
  public BlockEntityTunnelDoor? Door { get; private set; }

  /// <summary>Stands the real tunnel door, shutter lifted, on the drawing's D cell.</summary>
  public CupolaRig WithTunnelDoor() {
    Door = CupolaScenes.PlaceTop(
      World,
      Structure,
      DefinitionStages.Last(BlockCupolaTop.Definitions)
    );
    Door.Line(0);
    Door.Toggle();
    return this;
  }

  /// <summary>Registers an item the door can be charged with, declaring <paramref name="materialUnits"/> when
  /// positive and <paramref name="smeltedRatio"/> bits to the ingot when positive.</summary>
  public Item Stock(string code, int materialUnits = 0, int smeltedRatio = 0) {
    Item item =
      World.GetItem(new AssetLocation(code)) ?? World.RegisterItem(code);
    if (materialUnits > 0)
      item.Attributes = new JsonObject(
        JObject.Parse($"{{\"materialUnits\": {materialUnits}}}")
      );
    if (smeltedRatio > 0) {
      item.CombustibleProps ??= new CombustibleProperties();
      item.CombustibleProps.SmeltedRatio = smeltedRatio;
    }
    return item;
  }

  /// <summary>Drops <paramref name="count"/> of <paramref name="code"/> into the door's tank and lets it drip
  /// until the tank is empty or the shaft will take no more.</summary>
  public CupolaRig Charge(string code, int count) {
    Item item = World.GetItem(new AssetLocation(code))!;
    Door!.TryDeposit(
      new DummySlot(new ItemStack(item, count)),
      wholeStack: true
    );
    for (int i = 0; i < count && Door.TankCount > 0; i++)
      ReflectionHelpers.Invoke(Door, "OnServerTick", 1f);
    return this;
  }

  /// <summary>Advances the furnace tick <paramref name="ticks"/> times, re-feeding blast each tick.</summary>
  public CupolaRig Tick(int ticks = 1) {
    for (int i = 0; i < ticks; i++) {
      if (Door != null)
        ReflectionHelpers.Invoke(Door, "OnServerTick", 1f);
      if (_blastTemp >= 0f)
        foreach (var net in _tuyeres) {
          net.TryProduceGas(
            150f,
            _blastTemp,
            "Air",
            World.Accessor,
            maxOutputPressure: _blastPressure
          );
          net.BroadcastUpdate(World.Accessor);
        }
      Furnace
        .GetBehavior<BEBehaviorProductionMachine>()
        .DriveProductionTick(1f);
    }
    return this;
  }

  #region Fast-forward + accessors

  // State has no setter; a scene reaches Melting by charging, lighting and blowing through
  // RunUntil/HeatSoak.

  /// <summary>
  /// Runs the cupola until <paramref name="done"/> holds, up to <paramref name="maxSeconds"/>, returning the
  /// seconds it took or -1 if it never did.
  /// </summary>
  public int RunUntil(
    System.Func<CupolaRig, bool> done,
    int maxSeconds,
    System.Action<CupolaRig>? each = null
  ) {
    for (int i = 1; i <= maxSeconds; i++) {
      Tick(1);
      each?.Invoke(this);
      if (done(this))
        return i;
    }
    return -1;
  }

  /// <summary>Runs until the cupola reaches <see cref="FurnaceState.Melting"/>, asserting that it does.</summary>
  public CupolaRig HeatSoak(int maxSeconds = 600) {
    int took = RunUntil(r => r.State == FurnaceState.Melting, maxSeconds);
    Xunit.Assert.True(
      took > 0,
      // Reports weighted carbon, not band volume: the two differ 2x on charcoal.
      $"the cupola should have reached Melting within {maxSeconds} s; it was {State} at "
        + $"{Temp:F0} C with {CarbonUnits:F0} u of carbon left ({FuelBandUnits} u of fuel bands)"
    );
    return this;
  }

  public CupolaRig SetTemp(float t) {
    ReflectionHelpers.SetProperty(Furnace, "_internalTemp", t);
    return this;
  }

  public CupolaRig SetMoltenCastIron(float v) {
    ReflectionHelpers.Invoke(Furnace, "PoolIntoHearth", (int)v, 0);
    return this;
  }

  public CupolaRig SetMoltenSlag(float v) {
    ReflectionHelpers.Invoke(Furnace, "PoolIntoHearth", 0, (int)v);
    return this;
  }

  public FurnaceState State => Furnace.State;
  public float Temp =>
    (float)ReflectionHelpers.GetProperty(Furnace, "_internalTemp")!;
  public float MoltenCastIron => Furnace.PooledMetalUnits;
  public float MoltenSlag => Furnace.PooledSlagUnits;
  public int CastIronCanalUnits => CastIronCanal?.CellAmount ?? 0;

  /// <summary>Full item code of the metal the lower tap poured.</summary>
  public string? CastIronCanalMetalType => CastIronCanal?.CellMetalType;

  /// <summary>The block at a structure-local cell.</summary>
  public Block BlockAtLocal(int x, int y, int z) =>
    World.GetBlock(Global(x, y, z));

  /// <summary>The charge pile at a structure-local shaft cell, or null.</summary>
  public BlockEntityChargePile? PileAtLocal(int x, int y, int z) =>
    World.GetBlockEntity(Global(x, y, z)) as BlockEntityChargePile;

  /// <summary>The burden mix standing in the charge block at a structure-local cell, or default
  /// when the column does not reach it or holds no burden there.</summary>
  public BurdenMix SalvageAtLocal(int x, int y, int z) {
    if (
      Furnace.ChargeColumnAt(Global(x, y, z), out int blockIndex)
      is not { } column
    )
      return default;

    int low = blockIndex * Furnace.ChargeUnitsPerBlock;
    int high = low + Furnace.ChargeUnitsPerBlock;
    int at = 0;
    foreach (ChargeSegment segment in column.Segments) {
      int end = at + segment.Units;
      // IsFuelCode, not != CokeCode: != CokeCode misreads a charcoal band as burden.
      if (
        end > low
        && at < high
        && !BlockEntityFurnaceCore.IsFuelCode(segment.Material)
      )
        return segment.Mix;
      at = end;
    }
    return default;
  }

  /// <summary>The block entity at a structure-local cell.</summary>
  public BlockEntity? BlockEntityAtLocal(int x, int y, int z) =>
    World.GetBlockEntity(Global(x, y, z));

  /// <summary>Whether a fuel band stands in the block-sized column slice covering structure-local
  /// cell <c>(x, y, z)</c>.</summary>
  public bool HoldsFuelAtLocal(int x, int y, int z) {
    if (
      Furnace.ChargeColumnAt(Global(x, y, z), out int blockIndex)
      is not { } column
    )
      return false;

    int perBlock = System.Math.Max(1, Furnace.ChargeUnitsPerBlock);
    int low = blockIndex * perBlock;
    int at = 0;
    foreach (ChargeSegment segment in column.Segments) {
      int end = at + segment.Units;
      if (
        end > low
        && at < low + perBlock
        && BlockEntityFurnaceCore.IsFuelCode(segment.Material)
      )
        return true;
      at = end;
      if (at >= low + perBlock)
        break;
    }
    return false;
  }

  #endregion
}

/// <summary>A cupola stood by <see cref="CupolaScenes.StandCupola"/>.</summary>
/// <param name="Furnace">The hearth part's entity, the principal.</param>
/// <param name="Structure">The standing structure: the hearth, the laid courses and the top's cell.</param>
/// <param name="Top">The top part's entity, or null when the top was left to the layout's stand-in.</param>
internal sealed record StoodCupola(
  BlockEntityCupolaFurnace Furnace,
  StructureRig Structure,
  BlockEntityTunnelDoor? Top
);

internal static class CupolaScenes {
  /// <summary>Stands a whole cupola: the hearth part on a real block at <paramref name="at"/>, the laid courses,
  /// lined and ironed, the fillers of both parts, their courses ironed, and the top part at (1,5,0) of the hearth's
  /// frame.</summary>
  /// <param name="world">A world with the blocks the layout names registered.</param>
  /// <param name="at">Cell of the hearth's principal.</param>
  /// <param name="turn">Degrees the cupola turns about Y: north 0, west 90, south 180, east 270.</param>
  /// <param name="hearthStage">Last completed construction stage of the hearth, 0 to
  /// the last stage of its definition.</param>
  /// <param name="topStage">Last completed construction stage of the top, 0 to
  /// the last stage of its definition; negative leaves the top's cell to the layout's stand-in, its courses reading
  /// ironed all the same.</param>
  /// <param name="iron"><see cref="CourseIron.Hoop"/> or <see cref="CourseIron.Band"/>, on all nine courses.</param>
  /// <returns>The stood cupola. The structure completes with both parts finished, then the stages are set, so a
  /// part below its finished stage stands in a formed structure.</returns>
  public static StoodCupola StandCupola(
    TestWorld world,
    BlockPos at,
    int turn,
    int hearthStage,
    int topStage,
    CourseIron iron = CourseIron.Hoop
  ) {
    string side = ExOrientation.SideFromAngle(turn);
    var furnace = new BlockEntityCupolaFurnace {
      Pos = at.Copy(),
      Block = TestBlocks.Configure(
        new BlockCupolaHearth(),
        $"iiex:furnace-cupolahearth-{ExOrientation.SideFromAngle(turn, asLetter: true)}",
        1,
        ("side", side)
      ),
    };
    world.Place(furnace.Pos, furnace.Block, furnace);
    world.Attach(furnace);

    StructureRig structure = StructureRig.Around(
      world,
      furnace,
      BlockCupolaHearth.Definitions("iiex").Single(),
      turn
    );
    BlockEntityTunnelDoor? top =
      topStage >= 0
        ? PlaceTop(
          world,
          structure,
          DefinitionStages.Last(BlockCupolaTop.Definitions),
          iron
        )
        : null;
    LayCourses(world, structure, iron);
    for (int course = 0; course < CupolaHearthLayout.IronCourses; course++) {
      BlockPos cell = at.UpCopy(course);
      foreach (BlockPos pos in furnace.Course(cell))
        if (!pos.Equals(at))
          Fill(world, pos, at);
      ((ICourseIron)furnace).Set(cell, iron);
    }
    furnace.Line(1);
    furnace.Line(2);
    top?.Line(0);
    if (top == null)
      StandInTop(world, structure, iron);
    structure.Complete();

    if (hearthStage < DefinitionStages.Last(BlockCupolaHearth.Definitions))
      Stage(
        furnace,
        DefinitionStages.Last(BlockCupolaHearth.Definitions) + 1,
        hearthStage
      );
    if (
      top != null
      && topStage < DefinitionStages.Last(BlockCupolaTop.Definitions)
    )
      Stage(
        top,
        DefinitionStages.Last(BlockCupolaTop.Definitions) + 1,
        topStage
      );
    return new StoodCupola(furnace, structure, top);
  }

  /// <summary>Links a filler at each cell of <paramref name="top"/>'s further courses and set cap to it, as its
  /// claim does.</summary>
  public static void HoldCap(TestWorld world, BlockEntityTunnelDoor top) {
    var filler = new BlockStructureFiller {
      Code = new AssetLocation("exlib", "structurefiller"),
    };
    foreach (BlockPos pos in top.ClaimedCells.Select(cell => cell.Pos))
      world.Place(
        pos,
        filler,
        new BlockEntityStructureFiller {
          Pos = pos,
          Block = filler,
          Principal = top.Pos.Copy(),
        }
      );
  }

  private static void LayCourses(
    TestWorld world,
    StructureRig structure,
    CourseIron iron
  ) {
    foreach (int y in LiningFurnace.Cupola.Levels)
      foreach (int x in new[] { -1, 0, 1 })
        foreach (int z in new[] { -1, 0, 1 }) {
          if (x == 0 && z == 0)
            continue;
          string kind = x != 0 && z != 0 ? "corner" : "linedface";
          string family = iron == CourseIron.Hoop ? "hoopedbrick" : "bandedbrick";
          string code = $"iiex:{family}-{kind}-red-n";
          Block brick =
            world.World.GetBlock(new AssetLocation(code))
            ?? TestBlocks.Configure(
              iron == CourseIron.Hoop
                ? (Block)new BlockHoopedBrick()
                : new BlockBandedBrick(),
              code,
              (kind == "corner" ? 82 : 83) + (iron == CourseIron.Hoop ? 0 : 2),
              ("side", "n")
            );
          structure.Occupy(structure.Cell(x, y, z), brick);
        }
  }

  private static void Fill(TestWorld world, BlockPos pos, BlockPos principal) {
    Block filler =
      world.World.GetBlock(new AssetLocation("exlib:structurefiller"))
      ?? TestBlocks.Configure(
        new BlockStructureFiller(),
        "exlib:structurefiller",
        81
      );
    world.Place(
      pos,
      filler,
      new BlockEntityStructureFiller {
        Pos = pos.Copy(),
        Block = filler,
        Principal = principal.Copy(),
      }
    );
  }

  // The top's ring and chimney cells answer as ironed while no top part stands; PlaceTop takes them over.
  private static void StandInTop(
    TestWorld world,
    StructureRig structure,
    CourseIron iron
  ) {
    var (door, wanted) = structure.Cells.Single(c =>
      c.Wanted.StartsWith(
        "iiex:furnace-cupolatop",
        System.StringComparison.Ordinal
      )
    );
    world.Place(
      door,
      TestBlocks.Configure(new Block(), wanted, 80),
      new StandInIrons(iron)
    );
    foreach (int y in new[] { 5, 6, 7 })
      foreach (int x in new[] { -1, 0, 1 })
        foreach (int z in new[] { -1, 0, 1 }) {
          BlockPos pos = structure.Cell(x, y, z);
          if ((x != 0 || z != 0) && !pos.Equals(door))
            Fill(world, pos, door);
        }
    Fill(world, structure.Cell(0, 8, 0), door);
  }

  private sealed class StandInIrons(CourseIron iron) : BlockEntity, ICourseIron {
    public IReadOnlyList<BlockPos> Course(BlockPos cell) => [cell];

    public CourseIron IronAt(BlockPos cell) => iron;

    public CourseAnswer Asks(BlockPos cell, CourseIron wanted) => new(null);

    public void Set(BlockPos cell, CourseIron wanted) { }

    public string? KeepsIron(BlockPos cell) => null;
  }

  /// <summary>Stands the top part's entity on its cell of <paramref name="structure"/> at
  /// <paramref name="stage"/>, the fillers of its courses linked to it and each course wearing
  /// <paramref name="iron"/>.</summary>
  public static BlockEntityTunnelDoor PlaceTop(
    TestWorld world,
    StructureRig structure,
    int stage,
    CourseIron iron = CourseIron.Hoop
  ) {
    var (pos, wanted) = structure.Cells.Single(c =>
      c.Wanted.StartsWith(
        "iiex:furnace-cupolatop",
        System.StringComparison.Ordinal
      )
    );
    Block block = TestBlocks.Configure(
      new BlockCupolaTop(),
      wanted,
      80,
      ("side", wanted[(wanted.LastIndexOf('-') + 1)..])
    );
    var top = new BlockEntityTunnelDoor { Pos = pos.Copy(), Block = block };
    world.Place(pos, block, top);
    world.Attach(top);
    for (int course = 0; course < 4; course++) {
      BlockPos cell = pos.UpCopy(course);
      foreach (BlockPos at in top.Course(cell))
        if (!at.Equals(pos))
          Fill(world, at, pos);
      top.Set(cell, iron);
    }
    if (stage < DefinitionStages.Last(BlockCupolaTop.Definitions))
      Stage(top, DefinitionStages.Last(BlockCupolaTop.Definitions) + 1, stage);
    return top;
  }

  /// <summary>Gives <paramref name="part"/> a construction of <paramref name="stages"/> stages with no bill,
  /// named as its block declares them, with <paramref name="completed"/> the last one done.</summary>
  public static void Stage(BlockEntity part, int stages, int completed) {
    var construction = new ExRightClickConstruction {
      Stages =
      [
        .. DefinitionStages
          .Names(DefinitionsOf(part))
          .Take(stages)
          .Select(name => new ExConstructionStage { Name = name }),
      ],
      CurrentCompletedStage = completed,
    };
    var rcc = new ExRightClickConstructable(part) { Api = part.Api };
    ReflectionHelpers.SetField(rcc, "rcc", construction);
    ReflectionHelpers.SetField(
      part,
      "Behaviors",
      new List<BlockEntityBehavior> { rcc }
    );
  }

  /// <summary>Gives <paramref name="part"/> a construction with every stage of its definition built.</summary>
  public static void Finish(BlockEntity part) {
    int last = DefinitionStages.Last(DefinitionsOf(part));
    Stage(part, last + 1, last);
  }

  private static System.Func<string, IEnumerable<ExBlockDef>> DefinitionsOf(
    BlockEntity part
  ) =>
    part.Block switch {
      BlockCupolaTop => BlockCupolaTop.Definitions,
      BlockColdBlastHearth => BlockColdBlastHearth.Definitions,
      BlockPuddlingHearth => BlockPuddlingHearth.Definitions,
      BlockPuddlingFirebox => BlockPuddlingFirebox.Definitions,
      _ => BlockCupolaHearth.Definitions,
    };
}
