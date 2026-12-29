using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ExpandedLib.Industry.MechanicalPower;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockNetworkEnergy.BlockEntities;
using IronIndustryExpanded.Tests.Setups;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>A finished flywheel with a shaft on one side of its hub, at the far end of a breast wheel's line through
/// two line gears and a bevel, read back with its chunks in every order its block entities can initialize. A chunk
/// border runs through the line west of the hub.</summary>
[Collection(SetupsCollection.Name)]
public sealed class FlywheelReloadTests : IDisposable {
  // Added to the file's x, so that its chunk border at x = 0 falls on the fake world's at x = 32.
  private const int Shift = GlobalConstants.ChunkSize;

  private static readonly BlockPos Wheel = new(29, 0, 12, 0);
  private static readonly BlockPos WheelPort = new(30, 2, 11, 0);
  private static readonly BlockPos Drive = new(30, 2, 4, 0);
  private static readonly BlockPos Shaft = new(33, 2, 1, 0);
  private static readonly BlockPos Flywheel = new(34, 1, 1, 0);
  private static readonly BlockPos Hub = new(34, 2, 1, 0);

  // The second wheel of Line(secondWheel: true), north of the line's open end, and its port cell.
  private static readonly BlockPos SecondWheel = new(31, 0, -4, 0);
  private static readonly BlockPos SecondPort = new(30, 2, -3, 0);

  // These initialize in every order among themselves; the rest are shuffled around them.
  private static readonly BlockPos[] Permuted =
  [
    Flywheel,
    Hub,
    Shaft,
    Wheel,
    WheelPort,
  ];

  // Fails when a hosted port on a cell the graph already holds joins nothing: the hub is left on a network of its
  // own.
  [Fact]
  public void A_chunk_loading_back_in_one_session_keeps_one_run() {
    using var line = new Line();
    line.SpinUp();
    var saved = line.Save();
    float speed = line.HubSpeed;
    float inertia = line.Inertia;

    foreach (var order in line.Orders()) {
      line.Unload();
      int left = order.Count;
      line.World.LoadEntities(
        order,
        (at, _) => saved[at],
        _ => {
          if (--left > 0)
            line.Rebuild(Drive);
        }
      );

      line.AssertKept(order, speed, inertia);
    }
  }

  // Fails when the hub's filler, initializing after the breast wheel has rebuilt the run the graph kept, stays
  // off it.
  [Fact]
  public void A_hub_loading_after_the_wheel_rebuilt_a_kept_run_joins_it() {
    using var line = new Line();
    var saved = line.Save();
    line.Unload();
    line.EmptyGraph();
    line.World.LoadEntities(line.Entities, (at, _) => saved[at]);
    line.AssertOneRun(line.Entities);

    line.Unload();
    line.Run.OnTick(line.World.Accessor, 0.2f, line.World.Networks);
    List<BlockPos> order =
    [
      WheelPort,
      Wheel,
      .. line.Entities.Where(p => !Permuted.Contains(p)),
      Shaft,
      Flywheel,
      Hub,
    ];
    line.World.LoadEntities(order, (at, _) => saved[at]);

    line.AssertOneRun(order);
  }

  // Fails when a breast wheel's port filler, initializing after another breast wheel has rebuilt the run the
  // graph kept, stays off it.
  [Fact]
  public void A_wheel_port_loading_after_another_wheel_rebuilt_the_run_joins_it() {
    using var line = new Line(secondWheel: true);
    var saved = line.Save();
    line.AssertOneRun(line.Entities);

    line.Unload();
    line.World.UnloadChunkAt(SecondWheel, unloadEntities: true);
    line.World.UnloadChunkAt(SecondPort, unloadEntities: true);
    line.Run.OnTick(line.World.Accessor, 0.2f, line.World.Networks);
    List<BlockPos> order =
    [
      SecondWheel,
      .. line.Entities.Where(p =>
        p != SecondWheel && p != SecondPort && p != WheelPort && p != Wheel
      ),
      WheelPort,
      Wheel,
      SecondPort,
    ];
    line.World.LoadEntities(order, (at, _) => saved[at]);

    line.AssertOneRun(order);
  }

  // Fails when the flywheel's saved run is not taken back as one column loads back beside the other, which
  // stayed, the run rebuilt between.
  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public void A_column_loading_back_beside_the_other_keeps_one_run(
    bool hubsColumn
  ) {
    using var line = new Line();
    line.SpinUp();
    var saved = line.Save();
    float speed = line.HubSpeed;
    float inertia = line.Inertia;
    BlockPos gone = hubsColumn ? Hub : Drive;
    BlockPos stayed = hubsColumn ? Drive : Hub;

    foreach (var order in line.Orders()) {
      // A line that loads back stands, taking its share of the flywheel's speed: each order starts from a restart.
      if (!hubsColumn) {
        line.Unload();
        line.EmptyGraph();
        line.World.LoadEntities(order, (at, _) => saved[at]);
        line.Run.OnTick(line.World.Accessor, 1e-12f, line.World.Networks);
        speed = line.HubSpeed;
      }
      line.World.UnloadChunkAt(gone, unloadEntities: true);
      line.Rebuild(stayed);
      List<BlockPos> column = [.. order.Where(p => SameColumn(p, gone))];
      int left = column.Count;
      line.World.LoadEntities(
        column,
        (at, _) => saved[at],
        _ => {
          if (--left > 0)
            line.Rebuild(stayed);
        }
      );

      if (hubsColumn)
        line.AssertKept(order, speed, inertia);
      else {
        line.AssertOneRun(order);
        line.AssertMomentum(order, speed, speed * line.FlywheelInertia);
        line.AssertInertia(order, inertia);
      }
    }
  }

  // Fails when a restart that loads the hub's column after the line's leaves the run apart or loses the
  // flywheel's momentum.
  [Fact]
  public void A_column_loading_later_after_a_restart_keeps_one_run() {
    using var line = new Line();
    line.SpinUp();
    var saved = line.Save();
    float speed = line.HubSpeed;
    float inertia = line.Inertia;
    float momentum = speed * line.FlywheelInertia;

    foreach (var order in line.Orders()) {
      line.Unload();
      line.EmptyGraph();
      line.World.LoadEntities(
        [.. order.Where(p => !SameColumn(p, Hub))],
        (at, _) => saved[at]
      );
      line.Rebuild(Drive);
      line.World.LoadEntities(
        [.. order.Where(p => SameColumn(p, Hub))],
        (at, _) => saved[at]
      );

      line.AssertOneRun(order);
      line.AssertMomentum(order, speed, momentum);
      line.AssertInertia(order, inertia);
    }
  }

  // Fails when the flywheel's saved run is lost or restored in part. The line saves no run of its own, so what comes
  // back is the flywheel's momentum spread over the run's inertia.
  [Theory]
  [InlineData(false)]
  // Fails when the mod system drops the graph as it is disposed, which a stopping server does before it saves
  // the chunks.
  [InlineData(true)]
  public void A_restart_keeps_one_run_and_the_flywheels_momentum(bool stopping) {
    using var line = new Line();
    line.SpinUp();
    if (stopping)
      line.World.Networks.Dispose();
    var saved = line.Save();
    float speed = line.HubSpeed;
    float inertia = line.Inertia;
    float momentum = speed * line.FlywheelInertia;

    foreach (var order in line.Orders()) {
      line.Unload();
      line.EmptyGraph();
      line.World.LoadEntities(order, (at, _) => saved[at]);

      line.AssertOneRun(order);
      line.AssertMomentum(order, speed, momentum);
      line.AssertInertia(order, inertia);
    }
  }

  // Fails when a run saved in two parts, the flywheel's standing and the line's turning, loads as two runs.
  [Fact]
  public void A_save_of_a_split_run_loads_as_one_run_that_turns() {
    using var line = new Line();
    var standing = line.Save();
    line.SpinUp();
    var saved = line.Save();
    saved[Flywheel] = standing[Flywheel];
    saved[Hub] = standing[Hub];

    foreach (var order in line.Orders()) {
      line.Unload();
      line.EmptyGraph();
      line.World.LoadEntities(order, (at, _) => saved[at]);

      line.AssertOneRun(order);
      line.Scene.Scene.Step(5);
      float hub = line.HubSpeed;
      Assert.True(MathF.Abs(hub) > 0.1f, $"hub at {hub}: {Text(order)}");
      Assert.Equal(line.Run.NodeSpeedRadS(Shaft), hub, 3);
    }
  }

  private static string Text(IEnumerable<BlockPos> order) =>
    string.Join(" ", order.Select(p => $"{p.X},{p.Y},{p.Z}"));

  private static bool SameColumn(BlockPos a, BlockPos b) =>
    a.X / GlobalConstants.ChunkSize == b.X / GlobalConstants.ChunkSize;

  public void Dispose() {
    ItemViewsCollection.Reseed();
  }

  // The setup's line as built, with its sluice open and no time passed.
  private sealed class Line : IDisposable {
    private readonly List<BlockPos> _entities = [];
    private readonly List<BlockPos> _nodes;

    public Line(bool secondWheel = false) {
      var file = JObject.Parse(
        File.ReadAllText(
          Path.Combine(
            RepoPaths.Root,
            "mods",
            "iiex",
            "tests",
            "EndToEnd",
            "live",
            "setups",
            "flywheel-reload.json"
          )
        )
      );
      // The harness has no reload of its own: the file is cut where it starts to wait for one.
      file["steps"] = new JArray(
        file["steps"]!.TakeWhile(step => step["wait"] == null)
      );
      if (secondWheel) {
        var steps = (JArray)file["steps"]!;
        foreach (
          string step in (string[])
            [
              Support(-2, 1, 2),
              Support(-2, 1, -1),
              Place("iiex:mpenergy-shaft-main-ns", -2, 2, 2),
              Place("iiex:mpenergy-shaft-main-ns", -2, 2, 1),
              Place("iiex:mpenergy-shaft-main-ns", -2, 2, 0),
              Place("iiex:mpenergy-shaft-main-ns", -2, 2, -1),
              Place("iiex:mpenergy-shaft-main-ns", -2, 2, -2),
              """{ "place": { "id": "wheel2", "code": "iiex:mpenergy-breastwheel-normal-cream-s", "at": [-1, 0, -4] } }""",
              """{ "complete": { "of": "wheel2" } }""",
            ]
        )
          steps.Add(JObject.Parse(step));
      }
      foreach (
        JProperty at in file.Descendants()
          .OfType<JProperty>()
          .Where(p => p.Name is "at" or "from" or "to" && p.Value is JArray)
      )
        at.Value[0] = (int)at.Value[0]! + Shift;
      Scene = SetupScene.Build(
        SetupFile.Parse(file.ToString(), "flywheel-reload.json"),
        [Path.Combine(RepoPaths.Root, "mods", "iiex")]
      );
      for (int x = 18; x <= 41; x++)
        for (int y = 0; y <= 6; y++)
          for (int z = -6; z <= 16; z++) {
            var pos = new BlockPos(x, y, z, 0);
            if (World.GetBlockEntity(pos) != null)
              _entities.Add(pos);
          }
      _nodes = [.. _entities.Where(p => World.NetworkAt(p) != null)];
      Assert.All(Permuted, p => Assert.Contains(p, _entities));
      Assert.All([Hub, Shaft, WheelPort], p => Assert.Contains(p, _nodes));
      if (secondWheel)
        Assert.Contains(SecondPort, _nodes);
    }

    private static string Place(string code, int x, int y, int z) =>
      $$"""{ "place": { "code": "{{code}}", "at": [{{x}}, {{y}}, {{z}}] } }""";

    private static string Support(int x, int y, int z) =>
      $$"""{ "fill": { "code": "game:rock-granite", "from": [{{x}}, {{y}}, {{z}}], "to": [{{x}}, {{y}}, {{z}}] } }""";

    public List<BlockPos> Entities => [.. _entities];

    public SetupScene Scene { get; }

    public TestWorld World => Scene.World;

    public MpShaftNetwork Run => (MpShaftNetwork)World.NetworkAt(Hub)!;

    public float HubSpeed => Run.NodeSpeedRadS(Hub);

    public float Inertia =>
      Enumerable.Range(0, Run.Store.GroupCount).Sum(Run.Store.ReflectedInertia);

    public float FlywheelInertia =>
      ((BlockEntityFlywheel)World.GetBlockEntity(Flywheel)!).Inertia;

    public void SpinUp() {
      Scene.Scene.Step(40);
      Assert.True(MathF.Abs(HubSpeed) > 0.5f, $"hub only at {HubSpeed}");
    }

    public Dictionary<BlockPos, TreeAttribute> Save() =>
      _entities.ToDictionary(
        p => p,
        p => {
          var tree = new TreeAttribute();
          World.GetBlockEntity(p)!.ToTreeAttributes(tree);
          return tree;
        }
      );

    public void Unload() {
      World.UnloadChunkAt(Wheel, unloadEntities: true);
      World.UnloadChunkAt(Hub, unloadEntities: true);
    }

    public void Rebuild(BlockPos root) =>
      World.Networks.RebuildFromRoot(World.Accessor, root, "mpshaft");

    public void AssertMomentum(
      List<BlockPos> order,
      float speed,
      float momentum
    ) {
      // Too short for the wheel's torque to add momentum.
      Run.OnTick(World.Accessor, 1e-12f, World.Networks);
      float kept = HubSpeed * Inertia / momentum;
      Assert.True(
        kept is >= 0.95f and <= 1.01f,
        $"hub at {HubSpeed} of {speed}: {Text(order)}"
      );
    }

    public void EmptyGraph() {
      foreach (BlockPos node in _nodes)
        World.RemoveNode(node);
      Assert.All(_nodes, p => Assert.Null(World.NetworkAt(p)));
    }

    // Every order of the permuted entities, each with two seeded shuffles of the others, and the order saved in.
    public IEnumerable<List<BlockPos>> Orders() {
      var random = new Random(1);
      yield return [.. _entities];
      foreach (BlockPos[] permutation in Permutations(Permuted))
        for (int sample = 0; sample < 2; sample++) {
          List<BlockPos> order = [.. _entities.OrderBy(_ => random.Next())];
          int next = 0;
          for (int i = 0; i < order.Count; i++)
            if (Permuted.Contains(order[i]))
              order[i] = permutation[next++];
          yield return order;
        }
    }

    private static IEnumerable<BlockPos[]> Permutations(BlockPos[] items) =>
      items.Length <= 1
        ? [items]
        : items.SelectMany(first =>
          Permutations([.. items.Where(i => i != first)])
            .Select(rest => (BlockPos[])[first, .. rest])
        );

    public void AssertOneRun(List<BlockPos> order) {
      var run = World.NetworkAt(Hub);
      Assert.NotNull(run);
      var apart = _nodes.Where(p => World.NetworkAt(p) != run).ToList();
      Assert.True(
        apart.Count == 0,
        $"off the hub's run: {Text(apart)}; order {Text(order)}"
      );
    }

    public void AssertKept(List<BlockPos> order, float speed, float inertia) {
      AssertOneRun(order);
      Run.OnTick(World.Accessor, 0.2f, World.Networks);
      float kept = HubSpeed / speed;
      Assert.True(
        kept is >= 0.95f and <= 1.01f,
        $"hub at {HubSpeed} of {speed}: {Text(order)}"
      );
      AssertInertia(order, inertia);
    }

    // The run sums its parts in the order they joined, so the last float digits differ between orders.
    public void AssertInertia(List<BlockPos> order, float inertia) =>
      Assert.True(
        MathF.Abs(Inertia - inertia) < 0.1f,
        $"inertia {Inertia:0.000} of {inertia:0.000}: {Text(order)}"
      );

    public void Dispose() => Scene.Dispose();
  }
}
