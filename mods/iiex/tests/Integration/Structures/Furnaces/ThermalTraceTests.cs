using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using ExpandedLib.Industry.Heat;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.Items.Materials;
using IronIndustryExpanded.Networks.Molten.Canals;
using IronIndustryExpanded.Networks.Molten.Ladles;
using IronIndustryExpanded.Structures.Furnaces;
using IronIndustryExpanded.Structures.Furnaces.Crucible;
using IronIndustryExpanded.Structures.Furnaces.Firebox;
using IronIndustryExpanded.Structures.Furnaces.Heating;
using IronIndustryExpanded.Structures.Furnaces.HollowFire;
using IronIndustryExpanded.Structures.Furnaces.Kilns;
using IronIndustryExpanded.Structures.Furnaces.Puddling;
using IronIndustryExpanded.Structures.Furnaces.Puddling.Chimney;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;
using static IronIndustryExpanded.Structures.Furnaces.HollowFire.HollowFireLayout;
using static IronIndustryExpanded.Tests.FurnaceLayoutRig;

namespace IronIndustryExpanded.Tests;

/// <summary>Scripted runs of every furnace in two climates, each tree key after each step held to a golden file.</summary>
[Collection(FurnaceConfigCollection.Name)]
public class ThermalTraceTests {
  private static readonly BlockPos Anchor = new(0, 16, 0);
  private static readonly float[] Climates = [20f, -10f];
  private const string Bituminous = "game:ore-bituminouscoal";

  #region Trace

  private sealed class Trace {
    private readonly List<string> _lines = [];

    public void Head(string text) => _lines.Add("# " + text);

    public void Line(string label, object value) =>
      _lines.Add($"{label}={Format(value)}");

    public void Step(
      string name,
      params (string Label, BlockEntity Entity)[] entities
    ) {
      Head(name);
      foreach ((string label, BlockEntity entity) in entities) {
        var tree = new TreeAttribute();
        entity.ToTreeAttributes(tree);
        var keys = new SortedDictionary<string, string>(StringComparer.Ordinal);
        Collect(tree, "", keys);
        foreach ((string key, string value) in keys)
          _lines.Add($"{label}.{key}={value}");
      }
    }

    private static void Collect(
      ITreeAttribute tree,
      string prefix,
      SortedDictionary<string, string> into
    ) {
      foreach (KeyValuePair<string, IAttribute> entry in tree) {
        string key = entry.Key;
        if (
          key is "posx" or "posy" or "posz" or "blockCode"
          || key.StartsWith("ff_", StringComparison.Ordinal)
        )
          continue;
        if (entry.Value is ITreeAttribute sub)
          Collect(sub, prefix + key + "/", into);
        else
          into[prefix + key] = Format(entry.Value.GetValue());
      }
    }

    private static string Format(object? value) =>
      value switch {
        null => "null",
        float f => f.ToString("R", CultureInfo.InvariantCulture),
        double d => d.ToString("R", CultureInfo.InvariantCulture),
        string s => s,
        byte[] bytes => Convert.ToHexString(bytes),
        ItemStack stack => $"{stack.Collectible?.Code} x{stack.StackSize} "
          + Format(stack.Attributes),
        ITreeAttribute tree => Nested(tree),
        IAttribute attribute => Format(attribute.GetValue()),
        IEnumerable list => "["
          + string.Join(",", list.Cast<object?>().Select(Format))
          + "]",
        _ => Convert.ToString(value, CultureInfo.InvariantCulture)!,
      };

    private static string Nested(ITreeAttribute tree) {
      var keys = new SortedDictionary<string, string>(StringComparer.Ordinal);
      Collect(tree, "", keys);
      return "{"
        + string.Join(";", keys.Select(k => $"{k.Key}={k.Value}"))
        + "}";
    }

    public void Assert(string machine) {
      string file = DefinitionGoldens.SolutionRelative(
        $"mods/iiex/tests/Data/goldens/iiex/traces/{machine}.txt"
      );
      if (DefinitionGoldens.WriteRequested) {
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllLines(file, _lines);
        return;
      }
      Xunit.Assert.True(File.Exists(file), "missing trace golden: " + file);
      string[] expected = File.ReadAllLines(file);
      for (int i = 0; i < Math.Min(expected.Length, _lines.Count); i++)
        Xunit.Assert.True(
          expected[i] == _lines[i],
          $"{machine} trace line {i + 1}: expected '{expected[i]}', got '{_lines[i]}'"
        );
      Xunit.Assert.Equal(expected.Length, _lines.Count);
    }
  }

  #endregion

  #region Driving

  private static void Climate(TestWorld world, float temperature) {
    world
      .Accessor.GetClimateAt(
        Arg.Any<BlockPos>(),
        Arg.Any<EnumGetClimateMode>(),
        Arg.Any<double>()
      )
      .Returns(_ => new ClimateCondition { Temperature = temperature });
    world
      .Accessor.GetClimateAt(Arg.Any<BlockPos>(), Arg.Any<EnumGetClimateMode>())
      .Returns(_ => new ClimateCondition { Temperature = temperature });
  }

  // One live second: the calendar moves and every registered listener fires.
  private static void Second(TestWorld world) {
    world.World.Calendar.Add((float)TestWorld.GameHoursPerSecond);
    world.AdvanceBlockEntityTime(1000);
  }

  private static void Run(TestWorld world, int seconds) {
    for (int i = 0; i < seconds; i++)
      Second(world);
  }

  private static int Until(Func<bool> done, int maxSeconds, Action second) {
    for (int i = 0; i < maxSeconds; i++) {
      if (done())
        return i;
      second();
    }
    return done() ? maxSeconds : -1;
  }

  // Knocks out the first plain wall block and returns the mend that puts it back.
  private static Action Breach(StructureRig rig) {
    (BlockPos pos, _) = rig.Cells.First(c =>
      !c.Wanted.Contains('@')
      && !c.Wanted.Contains('*')
      && rig.World.GetBlock(c.Pos).Id != 0
      && rig.World.GetBlockEntity(c.Pos) == null
    );
    Block wall = rig.World.GetBlock(pos);
    rig.World.Place(
      pos,
      new Block { Code = new AssetLocation("game:air"), BlockId = 0 }
    );
    return () => rig.World.Place(pos, wall);
  }

  #endregion

  // Units the shaft still takes over all its columns.
  private static int Room(BlockEntityShaftFurnace shaft) =>
    shaft.ShaftColumns.Keys.Sum(c => shaft.Shaft().Capacity(c.X, c.Z))
    - shaft.ShaftChargeUnits;

  // Empties the canal and returns what stood in it, in units.
  private static int Drain(BlockEntityMoltenCanalStart canal) {
    int units = canal.CellAmount;
    if (units > 0)
      ReflectionHelpers.SetProperty(canal, "CellAmount", 0);
    return units;
  }

  #region Shaft furnaces

  [Fact]
  public void ColdBlast_trace_holds() {
    var trace = new Trace();
    foreach (float climate in Climates)
      foreach (
        string fuel in new[]
        {
        ColdBlastFurnaceRig.CokeCode,
        ColdBlastFurnaceRig.CharcoalCode,
        }
      )
        ColdBlast(trace, climate, fuel);
    trace.Assert("coldblast");
  }

  private static void ColdBlast(Trace trace, float climate, string fuel) {
    trace.Head($"climate {climate} fuel {fuel}");
    var rig = new ColdBlastFurnaceRig(
      charge: -1,
      burden: ColdBlastFurnaceScenes.Standard
    );
    Climate(rig.World, climate);
    int iron = 0;
    int slag = 0;
    void Live(int seconds) {
      for (int i = 0; i < seconds; i++) {
        rig.World.World.Calendar.Add((float)TestWorld.GameHoursPerSecond);
        rig.RunLive(1);
        iron += Drain(rig.IronCanal);
        slag += Drain(rig.SlagCanal);
      }
    }
    void Step(string name) => trace.Step(name, ("core", rig.Core));

    rig.ChargeWithFuel(fuel);
    Step("charged");
    rig.PressuriseBlast();
    rig.BlowIn();
    Step("lit");
    Live(30);
    Step("air 30 s");
    int melting = Until(() => rig.MoltenIron > 0f, 3000, () => Live(1));
    trace.Line("secondsToIron", melting);
    Live(240);
    Step("melted");
    rig.OpenIronTap();
    rig.OpenSlagTap();
    Live(120);
    Step("tapped");
    trace.Line("ironUnits", iron);
    trace.Line("slagUnits", slag);
    rig.CutBlast();
    for (int hour = 1; hour <= 4; hour++) {
      Live(120);
      Step($"blast cut {hour} h");
    }
    Action mend = Breach(rig.Structure);
    Live(120);
    Step("breached 1 h");
    mend();
    Live(120);
    Step("mended 1 h");
    int hours = 0;
    while (rig.State != FurnaceState.Idle && hours < 200) {
      FurnaceClock.Jump(rig.Core, 1.0);
      hours++;
    }
    trace.Line("hoursToOut", hours);
    Step("out");
    for (int hour = 1; hour <= 6; hour++)
      Live(120);
    Step("cooled 6 h");
    rig.Recharge(Room(rig.Core));
    rig.PressuriseBlast();
    rig.BlowIn();
    Step("relit");
    Live(600);
    Step("relit 600 s");
  }

  [Fact]
  public void Cupola_trace_holds() {
    var trace = new Trace();
    foreach (float climate in Climates)
      Cupola(trace, climate);
    trace.Assert("cupola");
  }

  private static void Cupola(Trace trace, float climate) {
    trace.Head($"climate {climate}");
    CupolaRig rig = new CupolaRig(
      charge: -1,
      tuyereBlocks: false,
      topStood: true
    )
      .WithTuyerePorts()
      .WithCastIronTapAndCanal();
    // The tap stays stopped until a band of iron stands in the hearth.
    rig.Furnace.IronHole.SetPlugged(true);
    Climate(rig.World, climate);
    int iron = 0;
    int slag = 0;
    void Live(int seconds) {
      for (int i = 0; i < seconds; i++) {
        rig.World.World.Calendar.Add((float)TestWorld.GameHoursPerSecond);
        rig.Tick(1);
        if (rig.CastIronCanalMetalType?.Contains("slag") == true)
          slag += Drain(rig.CastIronCanal!);
        else
          iron += Drain(rig.CastIronCanal!);
      }
    }
    void Monitor(bool whole) {
      rig.World.AdvanceBlockEntityTime(3000);
      Xunit.Assert.Equal(whole, rig.Furnace.StructureComplete);
    }
    void Step(string name) => trace.Step(name, ("core", rig.Furnace));

    rig.ChargeWithFuel(CupolaRig.CokeCode);
    Step("charged");
    rig.FeedBlast(20f, 5f);
    rig.BlowIn();
    Step("lit");
    Live(30);
    Step("air 30 s");
    trace.Line(
      "secondsToIron",
      Until(() => rig.MoltenCastIron > 0f, 3000, () => Live(1))
    );
    trace.Line(
      "secondsToBand",
      Until(
        () => rig.MoltenCastIron >= IiexValues.HearthUnitsPerBand,
        3000,
        () => Live(1)
      )
    );
    Step("band pooled");
    rig.Furnace.IronHole.SetPlugged(false);
    Live(240);
    Step("tapped");
    trace.Line("castIronUnits", iron);
    trace.Line("slagUnits", slag);
    rig.CutBlast();
    for (int hour = 1; hour <= 4; hour++) {
      Live(120);
      Step($"blast cut {hour} h");
    }
    Monitor(whole: true);
    Action mend = Breach(rig.Structure);
    Monitor(whole: false);
    Live(120);
    Step("breached 1 h");
    mend();
    Monitor(whole: true);
    Live(120);
    Step("mended 1 h");
    int hours = 0;
    while (rig.Furnace.State != FurnaceState.Idle && hours < 200) {
      FurnaceClock.Jump(rig.Furnace, 1.0);
      hours++;
    }
    trace.Line("hoursToOut", hours);
    Step("out");
    Live(720);
    Step("cooled 6 h");
    rig.ChargeWithFuel(
      CupolaRig.CokeCode,
      rig.ShaftCapacityUnits - rig.Furnace.ShaftChargeUnits
    );
    rig.FeedBlast(20f, 5f);
    rig.BlowIn();
    Step("relit");
    Live(600);
    Step("relit 600 s");
  }

  #endregion

  #region Puddling

  [Fact]
  public void Puddling_trace_holds() {
    var trace = new Trace();
    foreach (float climate in Climates)
      foreach (
        string fuel in new[]
        {
        "game:coke",
        "game:charcoal",
        Bituminous,
        "game:ore-anthracite",
        }
      )
        Puddling(trace, climate, fuel);
    trace.Assert("puddling");
  }

  private static void Puddling(Trace trace, float climate, string fuel) {
    trace.Head($"climate {climate} fuel {fuel}");
    var furnace = new BlockEntityPuddlingFurnace();
    var def = BlockPuddlingHearth.Definitions("iiex").Single();
    StructureRig rig = Stand(
      furnace,
      def,
      Anchor,
      "iiex:furnace-puddlinghearth",
      "north",
      complete: false
    );
    BlockEntityPuddlingTop damper = SeatChimney(rig, "north", 9, 9);
    damper.Toggle();
    rig.Complete();
    TestWorld world = rig.World;
    Climate(world, climate);
    world.RegisterItem(SlagItemDefinitions.MoltenCode, 1200f);
    world.RegisterItem("iiex:" + FettleItemDefinitions.TapCinderCode);
    LoadFireboxes(
      rig,
      furnace,
      FuelBedText.DefaultCellCapacity,
      fuel,
      lit: false
    );
    PuddlingHearth bed = FireboxTickTests.ChargedBed(rig, furnace);
    BlockEntity firebox =
      BlockEntityStructureFiller.PrincipalEntityAt<BlockEntityPuddlingFirebox>(
        world.World,
        furnace.FireboxCells[0]
      )!;
    void Step(string name) =>
      trace.Step(name, ("core", furnace), ("firebox", firebox));
    ItemStack refill = new(world.RegisterItem(fuel), 4);
    void Refuel(int units) {
      foreach (BEBehaviorFuelBed fire in FireboxTickTests.BedsOf(furnace))
        fire.TryAdd(refill.Clone(), units);
    }

    Step("charged");
    damper.Toggle();
    furnace.TryIgnite();
    Step("lit");
    Run(world, 30);
    Step("air 30 s");
    trace.Line(
      "secondsToBath",
      Until(() => bed.HasBath, 1500, () => Second(world))
    );
    Step("melted");
    int strokes = 0;
    for (int i = 0; i < 1500 && bed.HasBath && !bed.AtNature; i++) {
      if (i % 7 == 6 && bed.TryRabble())
        strokes++;
      Second(world);
    }
    trace.Line("strokes", strokes);
    Step("boiled");
    int balls = 0;
    for (int i = 0; i < 600 && bed.AtNature && bed.BallsRemaining > 0; i++) {
      if (bed.TryRabble() && bed.TryDrawBall())
        balls++;
      Second(world);
    }
    trace.Line("balls", balls);
    trace.Line("cinderUnits", bed.CinderUnits);
    Step("drawn");
    damper.Toggle();
    Run(world, 240);
    Step("damper shut 2 h");
    damper.Toggle();
    Run(world, 120);
    Step("damper open 1 h");
    // Charcoal burns out before the tap without a second charge.
    if (fuel == "game:charcoal")
      Refuel(4);
    Action mend = Breach(rig);
    Run(world, 120);
    Step("breached 1 h");
    mend();
    Run(world, 120);
    Step("mended 1 h");
    BlockEntityShankLadle ladle = PuddlingTapTests.StandLadle(
      new PuddlingTapTests.Rig(furnace, world)
    );
    ReflectionHelpers.Invoke(furnace, "SetPlugged", false);
    trace.Line("run", furnace.RunTap(60f));
    trace.Line("ladleUnits", ladle.CurrentUnitAmount);
    Step("tapped");
    FireboxTickTests.SpendBeds(furnace);
    Run(world, 30);
    Step("out");
    Refuel(4);
    trace.Line("relightAtOnce", furnace.TryIgnite());
    Step("relit at once");
    FireboxTickTests.SpendBeds(furnace);
    Run(world, 30);
    Step("out again");
    Run(world, 720);
    Step("cooled 6 h");
    Refuel(4);
    furnace.TryIgnite();
    Step("relit");
    Run(world, 120);
    Step("relit 1 h");
  }

  #endregion

  #region Hollow fire

  [Fact]
  public void HollowFire_trace_holds() {
    var trace = new Trace();
    foreach (float climate in Climates) {
      HollowFire(trace, climate, main: false);
      HollowFire(trace, climate, main: true);
    }
    trace.Assert("hollowfire");
  }

  private static void HollowFire(Trace trace, float climate, bool main) {
    trace.Head($"climate {climate} air {(main ? "main" : "bellows")}");
    HollowFireBlockTests.Rig rig = HollowFireBlockTests.Stand();
    Climate(rig.World, climate);
    HollowFireMainTests.Main? line = main
      ? HollowFireMainTests.Join(rig)
      : null;
    float need = BlockEntityHollowFire.MainNeedM3s * 1000f;
    void Step(string name) => trace.Step(name, ("core", rig.Fire));
    void Live(int seconds, bool air) {
      for (int i = 0; i < seconds; i++) {
        if (line != null)
          line.Second(air ? need : 0f, 20f, tick: true);
        else {
          if (air && i % 3 == 0)
            ReflectionHelpers.SetProperty(
              rig.Fire,
              nameof(rig.Fire.Stroke),
              MaxBlast
            );
          HollowFireFireTests.Pass(rig, TestWorld.GameHoursPerSecond);
        }
      }
    }
    void Fuel(int units) {
      var slot = new DummySlot(
        new ItemStack(rig.World.RegisterItem("game:coke"), units)
      );
      for (int i = 0; i < units; i++)
        rig.Fire.TryAddFuel(slot);
    }

    rig.Fire.ToggleWest();
    rig.Fire.ToggleEast();
    trace.Line(
      "laid",
      rig.Fire.TryLay(
        new DummySlot(
          HollowFireFireTests.Stock(
            rig,
            "iiex:stock-test",
            HollowFireFireTests.Bloom
          )
        ),
        0f,
        10f
      )
    );
    Fuel(8);
    Step("charged");
    trace.Line("light", rig.Fire.TryLight());
    if (main)
      rig.Fire.ToggleCock();
    Step("lit");
    Live(30, true);
    Step("air 30 s");
    Live(210, true);
    Step("air 2 h");
    if (main)
      rig.Fire.ToggleCock();
    Live(240, false);
    Step("air cut 2 h");
    trace.Line(
      "secondsToOut",
      Until(() => !rig.Fire.Lit, 20000, () => Live(1, false))
    );
    Step("out");
    Live(720, false);
    Step("cooled 6 h");
    Fuel(8);
    trace.Line("relight", rig.Fire.TryLight());
    if (main)
      rig.Fire.ToggleCock();
    Step("relit");
    Live(120, true);
    Step("relit 1 h");
  }

  #endregion

  #region Withheld furnaces

  [Fact]
  public void Heating_trace_holds() {
    var trace = new Trace();
    foreach (float climate in Climates) {
      trace.Head($"climate {climate}");
      var furnace = new BlockEntityHeatingFurnace();
      StructureRig rig = Stand(
        furnace,
        BlockHeatingFurnaceCore.Definitions("iiex").Single(),
        Anchor,
        "iiex:furnace-heatingcore-tier1",
        "north"
      );
      Climate(rig.World, climate);
      LoadFireboxes(rig, furnace, FuelBedText.DefaultCellCapacity, lit: false);
      Firebox(trace, rig, furnace);
    }
    trace.Assert("heating");
  }

  [Fact]
  public void Crucible_trace_holds() {
    var trace = new Trace();
    foreach (float climate in Climates) {
      trace.Head($"climate {climate}");
      var furnace = new BlockEntityCrucibleFurnace();
      StructureRig rig = Stand(
        furnace,
        BlockCrucibleFurnaceCore.Definitions("iiex").Single(),
        Anchor,
        "iiex:furnace-cruciblecore-tier1",
        "north"
      );
      Climate(rig.World, climate);
      SeatCrucibleHearth(rig, furnace, 12, lit: false);
      Firebox(trace, rig, furnace);
    }
    trace.Assert("crucible");
  }

  // The shorter run of a firebox furnace standing with its beds loaded and unlit.
  private static void Firebox(
    Trace trace,
    StructureRig rig,
    BlockEntityFireboxFurnace furnace
  ) {
    TestWorld world = rig.World;
    (string, BlockEntity)[] entities =
    [
      ("core", furnace),
      .. furnace.FireboxCells.Select(
        (cell, i) => ($"firebox{i}", world.GetBlockEntity(cell)!)
      ),
    ];
    void Step(string name) => trace.Step(name, entities);
    ItemStack refill = new(world.RegisterItem("game:coke"), 4);
    void Refuel() {
      foreach (BEBehaviorFuelBed bed in FireboxTickTests.BedsOf(furnace))
        bed.TryAdd(refill.Clone(), 4);
    }

    Step("charged");
    furnace.TryIgnite();
    Step("lit");
    Run(world, 30);
    Step("air 30 s");
    Run(world, 450);
    Step("air 4 h");
    Action mend = Breach(rig);
    Run(world, 120);
    Step("breached 1 h");
    mend();
    Run(world, 120);
    Step("mended 1 h");
    FireboxTickTests.SpendBeds(furnace);
    Run(world, 30);
    Step("out");
    Refuel();
    trace.Line("relightAtOnce", furnace.TryIgnite());
    Step("relit at once");
    FireboxTickTests.SpendBeds(furnace);
    Run(world, 30);
    Step("out again");
    Run(world, 720);
    Step("cooled 6 h");
    Refuel();
    furnace.TryIgnite();
    Step("relit");
    Run(world, 120);
    Step("relit 1 h");
  }

  [Fact]
  public void CokeOven_trace_holds() {
    var trace = new Trace();
    foreach (float climate in Climates) {
      trace.Head($"climate {climate}");
      var oven = new BlockEntityCokeOven();
      StructureRig rig = Stand(
        oven,
        BlockCokeOvenCore.Definitions("iiex").Single(),
        Anchor,
        "iiex:furnace-cokeovencore",
        "north",
        complete: false
      );
      CloseCokeOven(rig);
      rig.Complete();
      TestWorld world = rig.World;
      Climate(world, climate);
      world.RegisterItem("game:coke");
      LoadColumns(
        oven,
        IiexValues.ChargeItemsPerBand * ChargeColumn.BandsPerBlock,
        Bituminous
      );
      void Step(string name) => trace.Step(name, ("core", oven));

      Step("charged");
      oven.TryIgnite();
      Step("lit");
      Run(world, 30);
      Step("air 30 s");
      Run(world, 450);
      Step("fired 4 h");
      Action mend = Breach(rig);
      Run(world, 120);
      Step("breached 1 h");
      mend();
      Run(world, 120);
      Step("mended 1 h");
      void Draw() {
        foreach (BlockPos cell in oven.Chambers.SelectMany(c => c)) {
          Vec3i local = oven.LocalOf(cell);
          ChargeColumn? drawn = oven.ChargeColumnAt(local.X, local.Z);
          drawn?.Take(drawn.TotalUnits);
        }
        trace.Line(
          "secondsToOut",
          Until(
            () => oven.State == FurnaceState.Idle,
            3000,
            () => Second(world)
          )
        );
      }
      void Reload(string label) {
        LoadColumns(
          oven,
          IiexValues.ChargeItemsPerBand * ChargeColumn.BandsPerBlock,
          Bituminous
        );
        trace.Line(label, oven.TryIgnite());
      }

      Draw();
      Step("out");
      Reload("relightAtOnce");
      Step("relit at once");
      Draw();
      Step("out again");
      Run(world, 720);
      Step("cooled 6 h");
      Reload("relight");
      Step("relit");
      Run(world, 120);
      Step("relit 1 h");
    }
    trace.Assert("cokeoven");
  }

  [Fact]
  public void CalciningKiln_trace_holds() {
    var trace = new Trace();
    foreach (float climate in Climates) {
      trace.Head($"climate {climate}");
      var (kiln, eyes, rig) = KilnRoastTests.StoodIn();
      TestWorld world = rig.World;
      Climate(world, climate);
      world.RegisterItem(KilnRoastTests.Charge);
      var column = KilnRoastTests.Column;
      BlockEntityKilnEye eye = eyes[column];
      // StoodIn codes every eye for the north face; the other three faces want their own.
      foreach (BlockEntityKilnEye drawn in eyes.Values)
        world.Place(
          drawn.Pos,
          TestBlocks.Configure(
            new Block(),
            rig.Cells.Single(c => c.Pos.Equals(drawn.Pos))
              .Wanted.Replace("*", "left"),
            drawn.Block.BlockId
          ),
          drawn
        );
      void Step(string name) => trace.Step(name, ("core", kiln), ("eye", eye));
      void Lay() {
        ChargeColumn? laid = kiln.ChargeColumnAt(column.X, column.Z);
        laid?.Take(laid.TotalUnits);
        KilnRoastTests.Lay(
          kiln,
          column,
          8,
          KilnRoastTests.Fuel(IiexValues.KilnRoastC)
        );
      }

      Lay();
      Step("charged");
      eye.ToggleMain();
      trace.Line("light", kiln.TryLightColumn(column));
      Step("lit");
      Run(world, 30);
      Step("air 30 s");
      eye.ToggleMain();
      Run(world, 120);
      Step("eye shut 1 h");
      eye.ToggleMain();
      Action mend = Breach(rig);
      Run(world, 120);
      Step("breached 1 h");
      mend();
      Run(world, 120);
      Step("mended 1 h");
      trace.Line("relightAfterMend", kiln.TryLightColumn(column));
      void BurnOut() =>
        trace.Line(
          "secondsToOut",
          Until(
            () => kiln.State == FurnaceState.Idle,
            20000,
            () => Second(world)
          )
        );
      BurnOut();
      Step("out");
      Lay();
      trace.Line("relightAtOnce", kiln.TryLightColumn(column));
      Step("relit at once");
      BurnOut();
      Step("out again");
      Run(world, 720);
      Step("cooled 6 h");
      Lay();
      trace.Line("relight", kiln.TryLightColumn(column));
      Step("relit");
      Run(world, 120);
      Step("relit 1 h");
    }
    trace.Assert("calciningkiln");
  }

  #endregion
}
