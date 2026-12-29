using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using ExpandedLib.Industry.Molten;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockNetworkMolten;
using IronIndustryExpanded.BlockNetworkMolten.BlockEntities;
using IronIndustryExpanded.BlockNetworkMolten.Blocks;
using IronIndustryExpanded.BlockStructures.Ladle.BlockEntities;
using NSubstitute;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>
/// One script of pours, ticks, draws and reloads against each owner of a hosted or canal cell, with what its client
/// draws. A line is the step, the cell (metal units+slag, temperature, set), the owner's saved keys, and the drawn
/// metal, fill and temperature, marked <c>kept</c> while the stack is the one the line before drew.
/// </summary>
[Collection("MetalRegistry")]
public class MoltenDrawnTraceTests {
  private const string Iron = "game:ingot-iron";
  private const string Copper = "game:ingot-copper";
  private const string Slag = "game:ingot-slag";

  private sealed class DrawnTrace {
    private readonly TestWorld _world;
    private readonly BlockEntity _server;
    private readonly BlockEntity _client;
    private readonly System.Func<BEBehaviorMoltenCell?> _cell;
    private readonly System.Func<
      BlockEntity,
      (ItemStack? Metal, float Fill, float Temperature)?
    > _drawn;
    private readonly string[] _keys;
    private readonly StringBuilder _lines = new();
    private ItemStack? _last;

    internal DrawnTrace(
      TestWorld world,
      BlockEntity server,
      System.Func<BEBehaviorMoltenCell?> cell,
      System.Func<
        BlockEntity,
        (ItemStack? Metal, float Fill, float Temperature)?
      > drawn,
      params string[] keys
    ) {
      _world = world;
      world.RegisterItem(Slag, 720f);
      world.RegisterItem(Copper, 1084f);
      world.RegisterItem("game:metalbit-copper");
      world.RegisterItem("game:metalbit-slag");
      _server = server;
      _cell = cell;
      _drawn = drawn;
      _keys = keys;
      _client = ClientTwin.Stand(world, server)[0].Twin;
    }

    internal void Step(string label, Func<object?>? act = null) {
      object? answer = act?.Invoke();
      var tree = new TreeAttribute();
      _server.ToTreeAttributes(tree);
      _client.FromTreeAttributes(tree, _world.ClientApi.World);
      _lines.Append(label);
      if (answer != null)
        _lines.Append($" = {Word(answer)}");
      if (_cell() is { } cell)
        _lines.Append(
          $" | {Short(cell.CellMetalType)} {cell.CellAmount}+{cell.SlagAmount} "
            + $"{Word(cell.CellTemperature)}{(cell.Solidified ? " set" : "")}"
        );
      _lines
        .Append(" | ")
        .AppendJoin(
          " ",
          tree.Where(e => _keys.Contains(e.Key))
            .OrderBy(e => e.Key, StringComparer.Ordinal)
            .Select(e => $"{e.Key}={Word(e.Value.GetValue())}")
        );
      if (_drawn(_client) is { } d) {
        _lines.Append(
          $" | {Short(d.Metal?.Collectible.Code.ToString() ?? "")} {Word(d.Fill)} {Word(d.Temperature)}"
        );
        if (d.Metal != null && ReferenceEquals(d.Metal, _last))
          _lines.Append(" kept");
        _last = d.Metal;
      } else {
        _lines.Append(" | none");
        _last = null;
      }
      _lines.Append('\n');
    }

    internal void Do(string label, Action act) =>
      Step(
        label,
        () => {
          act();
          return null;
        }
      );

    internal string Text => _lines.ToString();

    private static string Word(object value) =>
      value is ItemStack stack
        ? $"{stack.StackSize} {stack.Collectible.Code.Path}"
        : Convert.ToString(value, CultureInfo.InvariantCulture)!;

    private static string Short(string code) =>
      code.Length == 0 ? "-" : code["game:ingot-".Length..];
  }

  private static (ItemStack?, float, float)? OfPuddle(object? renderer) =>
    renderer is PuddleRenderer p
      ? (p.MetalStack, p.FillRatio, p.Temperature)
      : null;

  private static (ItemStack?, float, float)? OfSurface(object? renderer) =>
    renderer is MoltenRenderer m
      ? (m.MetalStack, m.FillRatio, m.Temperature)
      : null;

  private static object? Field(object owner, string name) =>
    ReflectionHelpers.GetField(owner, name);

  private static void Same(string expected, string actual) =>
    Assert.True(
      expected.ReplaceLineEndings("\n").Trim() == actual.Trim(),
      $"the trace is now:\n{actual}"
    );

  private static readonly string[] CellKeys =
  [
    "mc_amount",
    "mc_slag",
    "mc_solid",
    "mc_temp",
    "mc_type",
  ];

  // Fails when the puddle draws no metal, keeps the old metal's stack, or builds a new stack for the same metal.
  [Fact]
  public void A_puddle_keeps_its_trace() {
    var world = new TestWorld();
    world.RegisterItem(Iron, 1500f);
    world.RegisterItem("game:metalbit-iron");
    SpillRig.Register(world);
    var spot = new BlockPos(16, 16, 16, 0);
    world.Place(spot.DownCopy(), SpillRig.CastFloor(961));
    MoltenSpill.Land(world.World, spot, Iron, 1600f, 40);
    var be = (BlockEntityMoltenPuddle)world.Accessor.GetBlockEntity(spot)!;
    BEBehaviorMoltenCell cell = be.Cell!;
    var t = new DrawnTrace(
      world,
      be,
      () => cell,
      client => OfPuddle(Field(client, "_renderer")),
      [.. CellKeys, "yield"]
    );
    IWorldAccessor w = world.World;

    t.Step("landed");
    t.Step("push 10", () => cell.PushMetalRaw(10, Iron, 1600f, w));
    t.Do(
      "tick 1",
      () => {
        world.AdvanceHours(0.01);
        world.AdvanceBlockEntityTime(1000);
      }
    );
    t.Step("drain all", () => cell.DrainMetal(1000));
    t.Step("push copper", () => cell.PushMetalRaw(20, Copper, 1200f, w));
    t.Do(
      "tick cold",
      () => {
        world.AdvanceHours(5);
        world.AdvanceBlockEntityTime(1000);
      }
    );
    t.Step("chisel", () => ((IChiselableMolten)be).ChiselOut());

    Same(Puddle, t.Text);
  }

  private const string Puddle = """
    landed | iron 40+0 1600 | mc_amount=40 mc_solid=False mc_temp=1600 mc_type=game:ingot-iron yield=1 | iron 0.4 1600
    push 10 = 10 | iron 50+0 1600 | mc_amount=50 mc_solid=False mc_temp=1600 mc_type=game:ingot-iron yield=1 | iron 0.5 1600 kept
    tick 1 | iron 50+0 1598.08 | mc_amount=50 mc_solid=False mc_temp=1598.08 mc_type=game:ingot-iron yield=1 | iron 0.5 1598.08 kept
    drain all = 50 | - 0+0 0 | mc_amount=0 mc_solid=False mc_temp=0 mc_type= yield=1 | - 0 1598.08
    push copper = 20 | copper 20+0 1200 | mc_amount=20 mc_solid=False mc_temp=1200 mc_type=game:ingot-copper yield=1 | copper 0.2 1200
    tick cold | copper 20+0 0 set | mc_amount=20 mc_solid=True mc_temp=0 mc_type=game:ingot-copper yield=1 | copper 0.2 0 kept
    chisel = 4 metalbit-copper | - 0+0 0 | mc_amount=0 mc_solid=False mc_temp=0 mc_type= yield=1 | - 0 0
    """;

  // Fails when the tap draws no spill, keeps the old metal's stack, or builds a new stack for the same metal.
  [Fact]
  public void A_tap_spill_keeps_its_trace() {
    var world = new TestWorld();
    world.RegisterItem(Iron, 1500f);
    world.RegisterItem("game:metalbit-iron");
    var spot = new BlockPos(16, 16, 16, 0);
    world.Place(
      spot.DownCopy(),
      TestBlocks.Configure(new Block(), "iiex:castiron-floor-fire", 961)
    );
    var be = new BlockEntityMoltenCanalTap();
    world.Place(
      spot,
      TestBlocks.Configure(
        new Block(),
        "iiex:moltencanaltap-ns",
        3,
        ("type", "tap"),
        ("orientation", "ns")
      ),
      be
    );
    world.Attach(be);
    BEBehaviorMoltenCell cell = be.Spill;
    var t = new DrawnTrace(
      world,
      be,
      () => cell,
      client => OfPuddle(Field(client, "_spillRenderer")),
      "sp_amount",
      "sp_solid",
      "sp_temp",
      "sp_type",
      "spillYield"
    );
    IWorldAccessor w = world.World;
    void Tick(double hours) {
      world.AdvanceHours(hours);
      ReflectionHelpers.Invoke(be, "TickSpill");
    }

    t.Step("empty");
    t.Step("push 40", () => cell.PushMetalRaw(40, Iron, 1600f, w));
    t.Step("push 10", () => cell.PushMetalRaw(10, Iron, 1600f, w));
    t.Do("tick 1", () => Tick(0.01));
    t.Step("drain all", () => cell.DrainMetal(1000));
    t.Step("push copper", () => cell.PushMetalRaw(20, Copper, 1200f, w));
    t.Do("tick cold", () => Tick(5));
    t.Step("drop", () => be.SpillDrop(w));
    t.Step("chisel", () => ((IChiselableMolten)be).ChiselOut());

    Same(TapSpill, t.Text);
  }

  private const string TapSpill = """
    empty | - 0+0 0 | sp_amount=0 sp_solid=False sp_temp=0 sp_type= spillYield=0.75 | none
    push 40 = 40 | iron 40+0 1600 | sp_amount=40 sp_solid=False sp_temp=1600 sp_type=game:ingot-iron spillYield=0.75 | iron 0.4 1600
    push 10 = 10 | iron 50+0 1600 | sp_amount=50 sp_solid=False sp_temp=1600 sp_type=game:ingot-iron spillYield=0.75 | iron 0.5 1600 kept
    tick 1 | iron 50+0 1598.08 | sp_amount=50 sp_solid=False sp_temp=1598.08 sp_type=game:ingot-iron spillYield=0.75 | iron 0.5 1598.08 kept
    drain all = 50 | - 0+0 0 | sp_amount=0 sp_solid=False sp_temp=0 sp_type= spillYield=0.75 | - 0 1598.08
    push copper = 20 | copper 20+0 1200 | sp_amount=20 sp_solid=False sp_temp=1200 sp_type=game:ingot-copper spillYield=0.75 | copper 0.2 1200
    tick cold | copper 20+0 0 set | sp_amount=20 sp_solid=True sp_temp=0 sp_type=game:ingot-copper spillYield=0.75 | copper 0.2 0 kept
    drop = 3 metalbit-copper | copper 20+0 0 set | sp_amount=20 sp_solid=True sp_temp=0 sp_type=game:ingot-copper spillYield=0.75 | copper 0.2 0 kept
    chisel = 3 metalbit-copper | - 0+0 0 | sp_amount=0 sp_solid=False sp_temp=0 sp_type= spillYield=0.75 | - 0 0
    """;

  // Fails when the launder draws no metal, keeps the old metal's stack, or builds a new stack for the same metal.
  [Fact]
  public void A_launder_keeps_its_trace() {
    TestWorld world = LadleSupportTests.Stand();
    world
      .ClientApi.Render.UploadMesh(Arg.Any<MeshData>())
      .Returns(_ => Substitute.For<MeshRef>());
    LadleSupportTests.Attach(world, BlockFacing.WEST);
    BlockEntityLadleSupport support = LadleSupportTests.Support(
      world,
      BlockFacing.WEST
    );
    BEBehaviorMoltenCell cell = support.Launder!;
    var t = new DrawnTrace(
      world,
      support,
      () => cell,
      client => OfSurface(Field(client, "_renderer")),
      CellKeys
    );
    IWorldAccessor w = world.World;

    t.Step("empty");
    t.Step("push 40", () => cell.PushMetalRaw(40, Iron, 1600f, w));
    t.Step("push 10", () => cell.PushMetalRaw(10, Iron, 1600f, w));
    t.Do(
      "tick 1",
      () => {
        world.AdvanceHours(0.01);
        cell.UpdateThermal(w);
      }
    );
    t.Step("drain all", () => cell.DrainMetal(1000));
    t.Step("push copper", () => cell.PushMetalRaw(20, Copper, 1200f, w));
    t.Do(
      "tick cold",
      () => {
        world.AdvanceHours(5);
        cell.UpdateThermal(w);
      }
    );
    t.Do("clear", cell.ClearContents);

    Same(Launder, t.Text);
  }

  private const string Launder = """
    empty | - 0+0 0 | mc_amount=0 mc_solid=False mc_temp=0 mc_type= | - 0 0
    push 40 = 40 | iron 40+0 1600 | mc_amount=40 mc_solid=False mc_temp=1600 mc_type=game:ingot-iron | iron 0.36363637 1600
    push 10 = 10 | iron 50+0 1600 | mc_amount=50 mc_solid=False mc_temp=1600 mc_type=game:ingot-iron | iron 0.45454547 1600 kept
    tick 1 | iron 50+0 1598.08 | mc_amount=50 mc_solid=False mc_temp=1598.08 mc_type=game:ingot-iron | iron 0.45454547 1598.08 kept
    drain all = 50 | - 0+0 0 | mc_amount=0 mc_solid=False mc_temp=0 mc_type= | - 0 0
    push copper = 20 | copper 20+0 1200 | mc_amount=20 mc_solid=False mc_temp=1200 mc_type=game:ingot-copper | copper 0.18181819 1200
    tick cold | copper 20+0 480 set | mc_amount=20 mc_solid=True mc_temp=480 mc_type=game:ingot-copper | copper 0.18181819 480 kept
    clear | - 0+0 0 | mc_amount=0 mc_solid=False mc_temp=0 mc_type= | - 0 0
    """;

  // Fails when a canal cell draws no metal, keeps the old metal's stack, or builds a new stack for the same metal.
  [Fact]
  public void A_drawn_canal_cell_keeps_its_trace() {
    TestWorld world = LadleSupportTests.Stand();
    LadleSupportTests.Define(
      world,
      BlockMoltenCanal.Definitions("iiex").First()
    );
    BlockEntityMoltenCanal canal = LadleSupportTests.CanalCell(
      world,
      new BlockPos(32, 64, 64),
      "straight"
    );
    var t = new DrawnTrace(
      world,
      canal,
      () => null,
      client => OfSurface(Field(client, "_renderer")),
      "cellAmount",
      "cellMetalType"
    );
    IWorldAccessor w = world.World;

    t.Step("empty");
    t.Step("push 20", () => canal.PushMetalRaw(20, Iron, 1600f, w));
    t.Step("push 10", () => canal.PushMetalRaw(10, Iron, 1600f, w));
    t.Step("drain all", () => canal.DrainMetal(1000));
    t.Step("push copper", () => canal.PushMetalRaw(20, Copper, 1200f, w));
    t.Step("drain 5", () => canal.DrainMetal(5));

    Same(Canal, t.Text);
  }

  private const string Canal = """
    empty | cellAmount=0 cellMetalType= | - 0 0
    push 20 = 20 | cellAmount=20 cellMetalType=game:ingot-iron | iron 0.18181819 1600
    push 10 = 10 | cellAmount=30 cellMetalType=game:ingot-iron | iron 0.27272728 1600 kept
    drain all = 30 | cellAmount=0 cellMetalType= | iron 0.27272728 1600 kept
    push copper = 20 | cellAmount=20 cellMetalType=game:ingot-copper | copper 0.18181819 1200
    drain 5 = 5 | cellAmount=15 cellMetalType=game:ingot-copper | copper 0.13636364 1200 kept
    """;

  // Fails when a runner's step draws no metal, or slag's cell is not drawn as slag.
  [Fact]
  public void A_slope_runner_keeps_its_trace() {
    TestWorld world = SlopeRunnerTests.Stand();
    BlockEntityMoltenCanalSlopeRunner runner = SlopeRunnerTests.PlaceRunner(
      world,
      out _,
      out _
    );
    BEBehaviorMoltenCell cell = runner.Cells()[0]!;
    var t = new DrawnTrace(
      world,
      runner,
      () => cell,
      client => {
        ReflectionHelpers.Invoke(client, "UpdateSurfaces");
        var surfaces =
          (List<(MoltenRenderer Renderer, int Step)>)
            Field(client, "_surfaces")!;
        return surfaces.Count == 0 ? null : OfSurface(surfaces[0].Renderer);
      }
    );
    IWorldAccessor w = world.World;

    t.Step("empty");
    t.Step("push 40", () => cell.PushMetalRaw(40, Iron, 1600f, w));
    t.Step("push 10", () => cell.PushMetalRaw(10, Iron, 1600f, w));
    t.Step("run slag", () => cell.RunIn(10, Slag, 1600f, w));
    t.Step("drain 50", () => cell.DrainMetal(50));
    t.Do("clear", cell.ClearContents);

    Same(Runner, t.Text);
  }

  private const string Runner = """
    empty | - 0+0 0 |  | - 0 0
    push 40 = 40 | iron 40+0 1600 |  | iron 0.36363637 1600
    push 10 = 10 | iron 50+0 1600 |  | iron 0.45454547 1600
    run slag = 10 | iron 50+10 1600 |  | slag 0.54545456 1600
    drain 50 = 50 | slag 10+0 1600 |  | slag 0.09090909 1600
    clear | - 0+0 0 |  | - 0 1600
    """;
}
