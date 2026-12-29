using System;
using System.Globalization;
using System.Linq;
using System.Text;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockNetworkMolten.BlockEntities;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>
/// One script of pours, draws, soaks, ticks and reloads against a canal cell, its trace spelled out. A line is the
/// step and its answer, what the cell holds (units, metal, temperature, set), the lit glow, the dirty marks with
/// those that redraw, and the saved tree.
/// </summary>
public class MoltenCanalTraceTests {
  private const string Iron = "game:ingot-iron";
  private const string Copper = "game:ingot-copper";

  private sealed class CanalTrace {
    private readonly TestWorld _world = new();
    private readonly StringBuilder _lines = new();
    private readonly Func<BlockEntityMoltenCanal> _make;
    private readonly string[] _keys;
    private int _dirty;
    private int _redrawn;

    internal BlockEntityMoltenCanal Cell { get; private set; }
    internal IWorldAccessor World => _world.World;
    internal string Text => _lines.ToString();

    /// <param name="keys">The tree keys a line spells out.</param>
    internal CanalTrace(Func<BlockEntityMoltenCanal> make, string[] keys) {
      _make = make;
      _keys = keys;
      _world.RegisterItem(Iron, 1500f);
      _world.RegisterItem(Copper, 1084f);
      _world.RegisterItem("game:metalbit-iron");
      _world.RegisterItem("game:metalbit-copper");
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

    private BlockEntityMoltenCanal Place() {
      var be = _make();
      be.Pos = new BlockPos(0, 0, 0);
      be.Block = TestBlocks.Configure(
        new Block(),
        "iiex:moltencanal-straight-ns",
        1,
        ("type", "straight"),
        ("orientation", "ns")
      );
      _world.Attach(be);
      return be;
    }

    internal void Step(string label, Func<object?> act) {
      _dirty = 0;
      _redrawn = 0;
      object? answer = act();
      var tree = Saved();
      _lines
        .Append(label)
        .Append(answer == null ? "" : $" = {Word(answer)}")
        .Append(
          $" | {Cell.CellAmount} {Short(Cell.CellMetalType)} {Word(Cell.CellTemperature)}"
        )
        .Append(Cell.Solidified ? " set" : "")
        .Append($" | {Cell.LitGlow} | {_dirty}/{_redrawn} | ")
        .AppendJoin(
          " ",
          tree.Where(e => _keys.Contains(e.Key))
            .OrderBy(e => e.Key, StringComparer.Ordinal)
            .Select(e => $"{e.Key}={Word(e.Value.GetValue())}")
        )
        .Append('\n');
    }

    internal void Do(string label, Action act) =>
      Step(
        label,
        () => {
          act();
          return null;
        }
      );

    internal object Call(string method, params object[] args) =>
      ReflectionHelpers.Invoke(Cell, method, args)!;

    internal void Tick(double hours) =>
      Do(
        $"tick {Word(hours)}",
        () => {
          _world.AdvanceHours(hours);
          Call("UpdateThermal", World);
        }
      );

    internal void Load(string label, ITreeAttribute tree, bool carried = true) {
      Cell = Place();
      Do(
        label,
        () => {
          Cell.FromTreeAttributes(tree, World);
          if (carried)
            Call("EnsureMetalStack", World);
        }
      );
    }

    internal TreeAttribute Saved() {
      var tree = new TreeAttribute();
      Cell.ToTreeAttributes(tree);
      return tree;
    }

    private static string Word(object? value) =>
      Convert.ToString(value, CultureInfo.InvariantCulture)!;

    private static string Short(string code) =>
      code.Length == 0 ? "-" : code["game:ingot-".Length..];
  }

  private static void Same(string expected, string actual) =>
    Assert.True(
      expected.ReplaceLineEndings("\n").Trim() == actual.Trim(),
      $"the trace is now:\n{actual}"
    );

  // Fails when a cell key is not read back.
  [Fact]
  public void A_canal_cell_keeps_its_trace() {
    var t = new CanalTrace(
      () => new BlockEntityMoltenCanal(),
      [.. CellKeys, "passedAmount", "passedMetal", "sweptSide"]
    );
    IWorldAccessor w = t.World;
    object Push(int amount, string metal, float temp) =>
      t.Cell.PushMetalRaw(amount, metal, temp, w);

    t.Step("push 20 iron 1900", () => Push(20, Iron, 1900f));
    t.Step("push 10 iron 1600", () => Push(10, Iron, 1600f));
    t.Step("push 10 copper", () => Push(10, Copper, 1900f));
    t.Step("push 10 unknown", () => Push(10, "game:ingot-none", 1900f));
    t.Step("push 10 nothing", () => Push(10, "", 1900f));
    t.Step("push 0", () => Push(0, Iron, 1900f));
    t.Tick(0.1);
    t.Tick(0.001);
    t.Step("soak 1700", () => t.Call("SoakHeat", w, 1700f));
    t.Step("soak 1900", () => t.Call("SoakHeat", w, 1900f));
    t.Step("drain 0", () => t.Cell.DrainMetal(0));
    t.Step("drain 5", () => t.Cell.DrainMetal(5));
    t.Step("push 1000 iron 1600", () => Push(1000, Iron, 1600f));
    t.Load("reload", t.Saved());
    t.Tick(0.1);
    t.Step("drain 1000", () => t.Cell.DrainMetal(1000));
    t.Step("drain empty", () => t.Cell.DrainMetal(10));
    t.Step("soak empty", () => t.Call("SoakHeat", w, 1900f));
    t.Tick(0.1);
    t.Step("push 25 copper 1200", () => Push(25, Copper, 1200f));
    t.Load("reload uncarried", t.Saved(), carried: false);
    t.Tick(1);
    t.Step("soak uncarried", () => t.Call("SoakHeat", w, 1900f));
    t.Do("carry", () => t.Call("EnsureMetalStack", w));
    t.Tick(0.5);
    t.Tick(3);
    t.Step("push set", () => Push(10, Copper, 1900f));
    t.Step("drain set", () => t.Cell.DrainMetal(10));
    t.Load("reload set", t.Saved());
    t.Step(
      "chisel",
      () => t.Cell.ClearSolidified(false) is { } drop ? drop.StackSize : -1
    );
    t.Step("push 10 iron 1900", () => Push(10, Iron, 1900f));
    var emptied = t.Saved();
    emptied.SetInt("cellAmount", 0);
    emptied.SetBool("solidified", true);
    t.Load("reload emptied", emptied);

    Same(CanalCell, t.Text);
  }

  private const string CanalCell = """
    push 20 iron 1900 = 20 | 20 iron 1900 | 24 | 1/0 | cellAmount=20 cellMetalType=game:ingot-iron cellTemperature=1900 passedAmount=0 passedMetal= solidified=False sweptSide=
    push 10 iron 1600 = 10 | 30 iron 1800 | 24 | 1/0 | cellAmount=30 cellMetalType=game:ingot-iron cellTemperature=1800 passedAmount=0 passedMetal= solidified=False sweptSide=
    push 10 copper = 0 | 30 iron 1800 | 24 | 0/0 | cellAmount=30 cellMetalType=game:ingot-iron cellTemperature=1800 passedAmount=0 passedMetal= solidified=False sweptSide=
    push 10 unknown = 0 | 30 iron 1800 | 24 | 0/0 | cellAmount=30 cellMetalType=game:ingot-iron cellTemperature=1800 passedAmount=0 passedMetal= solidified=False sweptSide=
    push 10 nothing = 0 | 30 iron 1800 | 24 | 0/0 | cellAmount=30 cellMetalType=game:ingot-iron cellTemperature=1800 passedAmount=0 passedMetal= solidified=False sweptSide=
    push 0 = 0 | 30 iron 1800 | 24 | 0/0 | cellAmount=30 cellMetalType=game:ingot-iron cellTemperature=1800 passedAmount=0 passedMetal= solidified=False sweptSide=
    tick 0.1 | 30 iron 1779.5353 | 24 | 1/0 | cellAmount=30 cellMetalType=game:ingot-iron cellTemperature=1779.5353 passedAmount=0 passedMetal= solidified=False sweptSide=
    tick 0.001 | 30 iron 1779.5353 | 24 | 0/0 | cellAmount=30 cellMetalType=game:ingot-iron cellTemperature=1779.5353 passedAmount=0 passedMetal= solidified=False sweptSide=
    soak 1700 = False | 30 iron 1779.5353 | 24 | 0/0 | cellAmount=30 cellMetalType=game:ingot-iron cellTemperature=1779.5353 passedAmount=0 passedMetal= solidified=False sweptSide=
    soak 1900 = True | 30 iron 1900 | 24 | 1/0 | cellAmount=30 cellMetalType=game:ingot-iron cellTemperature=1900 passedAmount=0 passedMetal= solidified=False sweptSide=
    drain 0 = 0 | 30 iron 1900 | 24 | 1/0 | cellAmount=30 cellMetalType=game:ingot-iron cellTemperature=1900 passedAmount=0 passedMetal= solidified=False sweptSide=
    drain 5 = 5 | 25 iron 1900 | 24 | 1/0 | cellAmount=25 cellMetalType=game:ingot-iron cellTemperature=1900 passedAmount=0 passedMetal= solidified=False sweptSide=
    push 1000 iron 1600 = 85 | 110 iron 1668.1818 | 24 | 1/0 | cellAmount=110 cellMetalType=game:ingot-iron cellTemperature=1668.1818 passedAmount=0 passedMetal= solidified=False sweptSide=
    reload | 110 iron 1668.1818 | 24 | 0/0 | cellAmount=110 cellMetalType=game:ingot-iron cellTemperature=1668.1818 passedAmount=0 passedMetal= solidified=False sweptSide=
    tick 0.1 | 110 iron 1649.2157 | 24 | 1/0 | cellAmount=110 cellMetalType=game:ingot-iron cellTemperature=1649.2157 passedAmount=0 passedMetal= solidified=False sweptSide=
    drain 1000 = 110 | 0 - 0 | 24 | 1/0 | cellAmount=0 cellMetalType= cellTemperature=0 passedAmount=110 passedMetal=game:ingot-iron solidified=False sweptSide=
    drain empty = 0 | 0 - 0 | 24 | 0/0 | cellAmount=0 cellMetalType= cellTemperature=0 passedAmount=110 passedMetal=game:ingot-iron solidified=False sweptSide=
    soak empty = False | 0 - 0 | 24 | 0/0 | cellAmount=0 cellMetalType= cellTemperature=0 passedAmount=110 passedMetal=game:ingot-iron solidified=False sweptSide=
    tick 0.1 | 0 - 0 | 24 | 0/0 | cellAmount=0 cellMetalType= cellTemperature=0 passedAmount=110 passedMetal=game:ingot-iron solidified=False sweptSide=
    push 25 copper 1200 = 25 | 25 copper 1200 | 24 | 1/0 | cellAmount=25 cellMetalType=game:ingot-copper cellTemperature=1200 passedAmount=110 passedMetal=game:ingot-iron solidified=False sweptSide=
    reload uncarried | 25 copper 1200 | 24 | 0/0 | cellAmount=25 cellMetalType=game:ingot-copper cellTemperature=1200 passedAmount=110 passedMetal=game:ingot-iron solidified=False sweptSide=
    tick 1 | 25 copper 1200 | 24 | 0/0 | cellAmount=25 cellMetalType=game:ingot-copper cellTemperature=1200 passedAmount=110 passedMetal=game:ingot-iron solidified=False sweptSide=
    soak uncarried = False | 25 copper 1200 | 24 | 0/0 | cellAmount=25 cellMetalType=game:ingot-copper cellTemperature=1200 passedAmount=110 passedMetal=game:ingot-iron solidified=False sweptSide=
    carry | 25 copper 1200 | 24 | 0/0 | cellAmount=25 cellMetalType=game:ingot-copper cellTemperature=1200 passedAmount=110 passedMetal=game:ingot-iron solidified=False sweptSide=
    tick 0.5 | 25 copper 1131.784 | 24 | 1/0 | cellAmount=25 cellMetalType=game:ingot-copper cellTemperature=1131.784 passedAmount=110 passedMetal=game:ingot-iron solidified=False sweptSide=
    tick 3 | 25 copper 745.7557 set | 24 | 1/1 | cellAmount=25 cellMetalType=game:ingot-copper cellTemperature=745.7557 passedAmount=110 passedMetal=game:ingot-iron solidified=True sweptSide=
    push set = 0 | 25 copper 745.7557 set | 24 | 0/0 | cellAmount=25 cellMetalType=game:ingot-copper cellTemperature=745.7557 passedAmount=110 passedMetal=game:ingot-iron solidified=True sweptSide=
    drain set = 0 | 25 copper 745.7557 set | 24 | 0/0 | cellAmount=25 cellMetalType=game:ingot-copper cellTemperature=745.7557 passedAmount=110 passedMetal=game:ingot-iron solidified=True sweptSide=
    reload set | 25 copper 745.7557 set | 24 | 0/0 | cellAmount=25 cellMetalType=game:ingot-copper cellTemperature=745.7557 passedAmount=110 passedMetal=game:ingot-iron solidified=True sweptSide=
    chisel = 5 | 0 - 0 | 24 | 1/0 | cellAmount=0 cellMetalType= cellTemperature=0 passedAmount=110 passedMetal=game:ingot-iron solidified=False sweptSide=
    push 10 iron 1900 = 10 | 10 iron 1900 | 24 | 1/0 | cellAmount=10 cellMetalType=game:ingot-iron cellTemperature=1900 passedAmount=110 passedMetal=game:ingot-iron solidified=False sweptSide=
    reload emptied | 0 - 1900 | 24 | 0/0 | cellAmount=0 cellMetalType= cellTemperature=1900 passedAmount=110 passedMetal=game:ingot-iron solidified=False sweptSide=
    """;

  private static readonly string[] CellKeys =
  [
    "cellAmount",
    "cellMetalType",
    "cellTemperature",
    "solidified",
  ];

  // Fails when a fitting that declares its own state drops the cell's four keys.
  [Theory]
  [InlineData(typeof(BlockEntityMoltenCanalTap))]
  [InlineData(typeof(BlockEntityMoltenCanalStart))]
  public void A_fitting_keeps_the_four_cell_keys(Type fitting) {
    var t = new CanalTrace(
      () => (BlockEntityMoltenCanal)Activator.CreateInstance(fitting)!,
      CellKeys
    );

    t.Step(
      "push 20 iron 1900",
      () => t.Cell.PushMetalRaw(20, Iron, 1900f, t.World)
    );
    t.Load("reload", t.Saved());
    t.Tick(3);
    t.Load("reload set", t.Saved());

    Same(Fitting, t.Text);
  }

  private const string Fitting = """
    push 20 iron 1900 = 20 | 20 iron 1900 | 24 | 1/0 | cellAmount=20 cellMetalType=game:ingot-iron cellTemperature=1900 solidified=False
    reload | 20 iron 1900 | 24 | 0/0 | cellAmount=20 cellMetalType=game:ingot-iron cellTemperature=1900 solidified=False
    tick 3 | 20 iron 1251.9489 set | 24 | 1/1 | cellAmount=20 cellMetalType=game:ingot-iron cellTemperature=1251.9489 solidified=True
    reload set | 20 iron 1251.9489 set | 24 | 0/0 | cellAmount=20 cellMetalType=game:ingot-iron cellTemperature=1251.9489 solidified=True
    """;
}
