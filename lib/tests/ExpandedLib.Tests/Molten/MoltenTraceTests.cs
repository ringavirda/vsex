using System;
using System.Globalization;
using System.Linq;
using System.Text;
using ExpandedLib.Industry.Metals;
using ExpandedLib.Industry.Molten;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using Newtonsoft.Json.Linq;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;

namespace ExpandedLib.Tests.Molten;

/// <summary>
/// One script of pours, draws, soaks, ticks and reloads against a molten holder, its trace spelled out. A line is the
/// step and its answer, what is held (metal units+slag, temperature, set), the sound units and the top layer, the
/// dirty marks with those that redraw, and the saved tree.
/// </summary>
[Collection("MetalRegistry")] // MoltenMetal.SlagCode reads the process-wide registry
public class MoltenTraceTests {
  public MoltenTraceTests() => MetalRegistry.Clear();

  private const string Iron = "game:ingot-iron";
  private const string Steel = "game:ingot-steel";
  private const string Slag = "game:ingot-slag";

  private sealed class CellTrace {
    private readonly TestWorld _world = new();
    private readonly StringBuilder _lines = new();
    private readonly string _props;
    private int _dirty;
    private int _redrawn;

    internal BEBehaviorMoltenCell Cell { get; private set; }
    internal IWorldAccessor World => _world.World;

    internal CellTrace(string props) {
      _props = props;
      _world.RegisterItem(Iron, 1500f);
      _world.RegisterItem(Steel, 1500f);
      _world.RegisterItem(Slag, 720f);
      _world.RegisterItem("game:metalbit-iron");
      _world.RegisterItem("game:metalbit-slag");
      _world
        .Accessor.When(a => a.MarkBlockEntityDirty(Arg.Any<BlockPos>()))
        .Do(_ => _dirty++);
      _world
        .Accessor.When(a =>
          a.MarkBlockDirty(Arg.Any<BlockPos>(), Arg.Any<IPlayer>())
        )
        .Do(_ => _redrawn++);
      Cell = Place();
    }

    private BEBehaviorMoltenCell Place() {
      var filler = TestBlocks.Configure(
        new BlockStructureFiller(),
        "exlib:structurefiller",
        70
      );
      var be = new BlockEntityStructureFiller();
      _world.Place(new BlockPos(0, 0, 0), filler, be);
      _world.Attach(be);
      var cell = new BEBehaviorMoltenCell(be);
      be.Behaviors.Add(cell);
      cell.ConfigureFromFiller(
        null,
        null,
        new JsonObject(JToken.Parse(_props))
      );
      return cell;
    }

    internal void Step(string label, Func<object?> act) {
      _dirty = _redrawn = 0;
      object? answer = act();
      string result = answer == null ? "" : $" = {Word(answer)}";
      int dirty = _dirty;
      int redrawn = _redrawn;
      _lines.Append(
        $"{label}{result} | {Short(Cell.CellMetalType)} {Cell.CellAmount}+{Cell.SlagAmount} "
          + $"{Word(Cell.CellTemperature)}{(Cell.Solidified ? " set" : "")} | "
          + $"{Cell.SoundAmount} {Short(Cell.SurfaceMetal)} | {dirty}/{redrawn} | "
          + $"{Written(Saved())}\n"
      );
    }

    internal void Do(string label, Action act) =>
      Step(
        label,
        () => {
          act();
          return null;
        }
      );

    internal void Tick(double hours) =>
      Do(
        $"tick {Word(hours)}",
        () => {
          _world.AdvanceHours(hours);
          Cell.UpdateThermal(World);
        }
      );

    internal void Load(string label, ITreeAttribute tree) {
      Cell = Place();
      Do(
        label,
        () => {
          Cell.FromTreeAttributes(tree, World);
          Cell.EnsureMetalStack(World);
        }
      );
    }

    internal TreeAttribute Saved() {
      var tree = new TreeAttribute();
      Cell.ToTreeAttributes(tree);
      return tree;
    }

    internal string Text => _lines.ToString();

    private static string Written(TreeAttribute tree) =>
      string.Join(
        " ",
        tree.OrderBy(e => e.Key, StringComparer.Ordinal)
          .Select(e => $"{e.Key}={Word(e.Value.GetValue())}")
      );

    private static string Word(object value) =>
      value is ItemStack[] stacks
        ? string.Join(
          "+",
          stacks.Select(s => $"{s.StackSize} {s.Collectible.Code.Path}")
        )
        : Convert.ToString(value, CultureInfo.InvariantCulture)!;

    private static string Short(string code) =>
      code.Length == 0 ? "-" : code["game:ingot-".Length..];
  }

  private static void Same(string expected, string actual) =>
    Assert.True(
      expected.ReplaceLineEndings("\n").Trim() == actual.Trim(),
      $"the trace is now:\n{actual}"
    );

  // Fails when Mean is read as Incoming and when slag is saved at 0.
  [Fact]
  public void A_hosted_cell_keeps_its_trace() {
    var t = new CellTrace("{ \"capacity\": 100, \"cooldownSpeed\": 60 }");
    IWorldAccessor w = t.World;

    t.Step("push 40 iron 2000", () => t.Cell.PushMetalRaw(40, Iron, 2000f, w));
    t.Step("push 30 iron 1650", () => t.Cell.PushMetalRaw(30, Iron, 1650f, w));
    t.Step("push 10 steel", () => t.Cell.PushMetalRaw(10, Steel, 1900f, w));
    t.Step("push 10 slag", () => t.Cell.PushMetalRaw(10, Slag, 1900f, w));
    t.Step("push 10 unknown", () => t.Cell.PushMetalRaw(10, "", 1900f, w));
    t.Tick(0.1);
    t.Tick(0.001);
    t.Step("soak 1700", () => t.Cell.SoakHeat(w, 1700f));
    t.Step("soak 1900", () => t.Cell.SoakHeat(w, 1900f));
    t.Step("run 20 slag 1700", () => t.Cell.RunIn(20, Slag, 1700f, w));
    t.Step("run 20 steel 1900", () => t.Cell.RunIn(20, Steel, 1900f, w));
    t.Step("run 20 iron 1650", () => t.Cell.RunIn(20, Iron, 1650f, w));
    t.Step("push 5 iron 1900", () => t.Cell.PushMetalRaw(5, Iron, 1900f, w));
    t.Step("drops", () => t.Cell.GetRecoveryDrops(w).ToArray());
    t.Step("spill", () => t.Cell.GetSpillRecoveryDrops(w, 0.24f).ToArray());
    t.Step("drain 30", () => t.Cell.DrainMetal(30));
    t.Load("reload", t.Saved());
    t.Tick(0.1);
    t.Step("drain 100", () => t.Cell.DrainMetal(100));
    t.Step("run 25 iron 1900", () => t.Cell.RunIn(25, Iron, 1900f, w));
    t.Step("run 5 slag 1600", () => t.Cell.RunIn(5, Slag, 1600f, w));
    t.Step("drain 25", () => t.Cell.DrainMetal(25));
    t.Step("push 5 slag 1500", () => t.Cell.PushMetalRaw(5, Slag, 1500f, w));
    t.Step("drain 30", () => t.Cell.DrainMetal(30));
    t.Step("drain empty", () => t.Cell.DrainMetal(10));
    t.Step("soak empty", () => t.Cell.SoakHeat(w, 1900f));
    t.Step("run 50 iron 1510", () => t.Cell.RunIn(50, Iron, 1510f, w));
    t.Step("run 10 slag 1510", () => t.Cell.RunIn(10, Slag, 1510f, w));
    t.Tick(0.5);
    t.Tick(0.5);
    t.Step("push set", () => t.Cell.PushMetalRaw(10, Iron, 1900f, w));
    t.Step("run set", () => t.Cell.RunIn(10, Iron, 1900f, w));
    t.Step("drain set", () => t.Cell.DrainMetal(10));
    t.Load("reload set", t.Saved());
    t.Do("clear", t.Cell.ClearContents);

    Same(HostedCell, t.Text);
  }

  private const string HostedCell = """
    push 40 iron 2000 = 40 | iron 40+0 2000 | 40 iron | 1/0 | mc_amount=40 mc_solid=False mc_temp=2000 mc_type=game:ingot-iron
    push 30 iron 1650 = 30 | iron 70+0 1850 | 70 iron | 1/0 | mc_amount=70 mc_solid=False mc_temp=1850 mc_type=game:ingot-iron
    push 10 steel = 0 | iron 70+0 1850 | 70 iron | 0/0 | mc_amount=70 mc_solid=False mc_temp=1850 mc_type=game:ingot-iron
    push 10 slag = 0 | iron 70+0 1850 | 70 iron | 0/0 | mc_amount=70 mc_solid=False mc_temp=1850 mc_type=game:ingot-iron
    push 10 unknown = 0 | iron 70+0 1850 | 70 iron | 0/0 | mc_amount=70 mc_solid=False mc_temp=1850 mc_type=game:ingot-iron
    tick 0.1 | iron 70+0 1794.5 | 70 iron | 1/0 | mc_amount=70 mc_solid=False mc_temp=1794.5 mc_type=game:ingot-iron
    tick 0.001 | iron 70+0 1794.5 | 70 iron | 0/0 | mc_amount=70 mc_solid=False mc_temp=1794.5 mc_type=game:ingot-iron
    soak 1700 = False | iron 70+0 1794.5 | 70 iron | 0/0 | mc_amount=70 mc_solid=False mc_temp=1794.5 mc_type=game:ingot-iron
    soak 1900 = True | iron 70+0 1900 | 70 iron | 1/0 | mc_amount=70 mc_solid=False mc_temp=1900 mc_type=game:ingot-iron
    run 20 slag 1700 = 20 | iron 70+20 1855.5555 | 70 slag | 1/0 | mc_amount=70 mc_slag=20 mc_solid=False mc_sound=70 mc_temp=1855.5555 mc_type=game:ingot-iron
    run 20 steel 1900 = 0 | iron 70+20 1855.5555 | 70 slag | 0/0 | mc_amount=70 mc_slag=20 mc_solid=False mc_sound=70 mc_temp=1855.5555 mc_type=game:ingot-iron
    run 20 iron 1650 = 10 | iron 80+20 1835 | 70 slag | 1/0 | mc_amount=80 mc_slag=20 mc_solid=False mc_sound=70 mc_temp=1835 mc_type=game:ingot-iron
    push 5 iron 1900 = 0 | iron 80+20 1835 | 70 slag | 0/0 | mc_amount=80 mc_slag=20 mc_solid=False mc_sound=70 mc_temp=1835 mc_type=game:ingot-iron
    drops = 16 metalbit-iron+4 metalbit-slag | iron 80+20 1835 | 70 slag | 0/0 | mc_amount=80 mc_slag=20 mc_solid=False mc_sound=70 mc_temp=1835 mc_type=game:ingot-iron
    spill = 3 metalbit-iron | iron 80+20 1835 | 70 slag | 0/0 | mc_amount=80 mc_slag=20 mc_solid=False mc_sound=70 mc_temp=1835 mc_type=game:ingot-iron
    drain 30 = 30 | iron 50+20 1835 | 50 slag | 1/0 | mc_amount=50 mc_slag=20 mc_solid=False mc_sound=70 mc_temp=1835 mc_type=game:ingot-iron
    reload | iron 50+20 1835 | 50 slag | 0/0 | mc_amount=50 mc_slag=20 mc_solid=False mc_sound=70 mc_temp=1835 mc_type=game:ingot-iron
    tick 0.1 | iron 50+20 1779.95 | 50 slag | 1/0 | mc_amount=50 mc_slag=20 mc_solid=False mc_sound=70 mc_temp=1779.95 mc_type=game:ingot-iron
    drain 100 = 50 | slag 20+0 1779.95 | 0 slag | 1/0 | mc_amount=20 mc_solid=False mc_temp=1779.95 mc_type=game:ingot-slag
    run 25 iron 1900 = 25 | iron 25+20 1846.6444 | 0 slag | 1/0 | mc_amount=25 mc_slag=20 mc_solid=False mc_sound=0 mc_temp=1846.6444 mc_type=game:ingot-iron
    run 5 slag 1600 = 5 | iron 25+25 1821.98 | 0 slag | 1/0 | mc_amount=25 mc_slag=25 mc_solid=False mc_sound=0 mc_temp=1821.98 mc_type=game:ingot-iron
    drain 25 = 25 | slag 25+0 1821.98 | 0 slag | 1/0 | mc_amount=25 mc_solid=False mc_temp=1821.98 mc_type=game:ingot-slag
    push 5 slag 1500 = 5 | slag 30+0 1768.3167 | 0 slag | 1/0 | mc_amount=30 mc_solid=False mc_temp=1768.3167 mc_type=game:ingot-slag
    drain 30 = 30 | - 0+0 0 | 0 - | 1/0 | mc_amount=0 mc_solid=False mc_temp=0 mc_type=
    drain empty = 0 | - 0+0 0 | 0 - | 0/0 | mc_amount=0 mc_solid=False mc_temp=0 mc_type=
    soak empty = False | - 0+0 0 | 0 - | 0/0 | mc_amount=0 mc_solid=False mc_temp=0 mc_type=
    run 50 iron 1510 = 50 | iron 50+0 1510 | 50 iron | 1/0 | mc_amount=50 mc_solid=False mc_temp=1510 mc_type=game:ingot-iron
    run 10 slag 1510 = 10 | iron 50+10 1510 | 50 slag | 1/0 | mc_amount=50 mc_slag=10 mc_solid=False mc_sound=50 mc_temp=1510 mc_type=game:ingot-iron
    tick 0.5 | iron 50+10 1283.5 set | 50 slag | 1/0 | mc_amount=50 mc_slag=10 mc_solid=True mc_sound=50 mc_temp=1283.5 mc_type=game:ingot-iron
    tick 0.5 | iron 50+10 1090.975 set | 50 slag | 1/0 | mc_amount=50 mc_slag=10 mc_solid=True mc_sound=50 mc_temp=1090.975 mc_type=game:ingot-iron
    push set = 0 | iron 50+10 1090.975 set | 50 slag | 0/0 | mc_amount=50 mc_slag=10 mc_solid=True mc_sound=50 mc_temp=1090.975 mc_type=game:ingot-iron
    run set = 0 | iron 50+10 1090.975 set | 50 slag | 0/0 | mc_amount=50 mc_slag=10 mc_solid=True mc_sound=50 mc_temp=1090.975 mc_type=game:ingot-iron
    drain set = 0 | iron 50+10 1090.975 set | 50 slag | 0/0 | mc_amount=50 mc_slag=10 mc_solid=True mc_sound=50 mc_temp=1090.975 mc_type=game:ingot-iron
    reload set | iron 50+10 1090.975 set | 50 slag | 0/0 | mc_amount=50 mc_slag=10 mc_solid=True mc_sound=50 mc_temp=1090.975 mc_type=game:ingot-iron
    clear | - 0+0 0 | 0 - | 1/1 | mc_amount=0 mc_solid=False mc_temp=0 mc_type=
    """;

  // Fails when a cell that does not solidify latches, or when the override or the prefix leaves the tree.
  [Fact]
  public void A_cell_that_never_sets_keeps_its_trace_under_its_own_prefix() {
    var t = new CellTrace(
      "{ \"capacity\": 60, \"cooldownSpeed\": 600, \"solidifies\": false, \"key\": \"sp_\" }"
    );
    IWorldAccessor w = t.World;

    t.Do("capacity 80", () => t.Cell.SetCapacity(80));
    t.Step("run 90 slag 1400", () => t.Cell.RunIn(90, Slag, 1400f, w));
    t.Tick(0.1);
    t.Tick(0.5);
    t.Load("reload", t.Saved());
    t.Tick(0.1);
    t.Do("capacity back", t.Cell.ClearCapacity);

    Same(OpenCell, t.Text);
  }

  private const string OpenCell = """
    capacity 80 | - 0+0 0 | 0 - | 1/0 | sp_amount=0 sp_patcap=80 sp_solid=False sp_temp=0 sp_type=
    run 90 slag 1400 = 80 | slag 80+0 1400 | 0 slag | 1/0 | sp_amount=80 sp_patcap=80 sp_solid=False sp_temp=1400 sp_type=game:ingot-slag
    tick 0.1 | slag 80+0 980 | 0 slag | 1/0 | sp_amount=80 sp_patcap=80 sp_solid=False sp_temp=980 sp_type=game:ingot-slag
    tick 0.5 | slag 80+0 0 | 0 slag | 1/0 | sp_amount=80 sp_patcap=80 sp_solid=False sp_temp=0 sp_type=game:ingot-slag
    reload | slag 80+0 0 | 0 slag | 0/0 | sp_amount=80 sp_patcap=80 sp_solid=False sp_temp=0 sp_type=game:ingot-slag
    tick 0.1 | slag 80+0 0 | 0 slag | 0/0 | sp_amount=80 sp_patcap=80 sp_solid=False sp_temp=0 sp_type=game:ingot-slag
    capacity back | slag 80+0 0 | 0 slag | 1/0 | sp_amount=80 sp_solid=False sp_temp=0 sp_type=game:ingot-slag
    """;

  // Fails when the scrub on load is skipped: the empty cell comes back set, with a metal, slag and a sound count.
  [Fact]
  public void An_empty_cell_loads_scrubbed() {
    var t = new CellTrace("{ \"capacity\": 100, \"cooldownSpeed\": 60 }");
    var stale = new TreeAttribute();
    stale.SetInt("mc_amount", 0);
    stale.SetString("mc_type", Iron);
    stale.SetFloat("mc_temp", 700f);
    stale.SetBool("mc_solid", true);
    stale.SetInt("mc_slag", 5);
    stale.SetInt("mc_sound", 5);

    t.Load("stale", stale);
    t.Step("run 10 iron 1600", () => t.Cell.RunIn(10, Iron, 1600f, t.World));

    Same(StaleCell, t.Text);
  }

  private const string StaleCell = """
    stale | - 0+0 700 | 0 - | 0/0 | mc_amount=0 mc_solid=False mc_temp=700 mc_type=
    run 10 iron 1600 = 10 | iron 10+0 1600 | 10 iron | 1/0 | mc_amount=10 mc_solid=False mc_temp=1600 mc_type=game:ingot-iron
    """;
}
