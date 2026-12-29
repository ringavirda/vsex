using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Industry.MechanicalPower;
using ExpandedLib.Networks;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Forming;
using IronIndustryExpanded.BlockStructures.Forming.BlockEntities;
using IronIndustryExpanded.BlockStructures.Forming.Blocks;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The fastener benches' loads from their dies' cuts, and the nail machine's wheel.</summary>
public class FastenerBenchLoadTests {
  private const string NailPlate = "iiex:nailplate";
  private const string HeadingRod = "iiex:headingrod";
  private const string SmallSquare = "iiex:smallsquare";
  private const string BoltBlank = "iiex:boltblank";
  private const string Nails = "game:metalnailsandstrips-iron";
  private const string Rivet = "iiex:rivet";
  private const string Bolt = "iiex:bolt";

  private const float ColdC = 20f;
  private const float HotC = 1000f;

  private static readonly BlockPos BenchAt = new(5, 0, 5);

  private const string NailCutters = BenchDieItemDefinitions.NailCuttersCode;

  private static JToken? DieJson(string code, string wildcard) {
    var json = (JObject)
      BenchDieItemDefinitions
        .Definitions("iiex")
        .Single(d => d.ToJson()["code"]!.ToString() == code)
        .ToJson();
    return code == NailCutters
      ? json["attributes"]!
      : json["attributesByType"]?[wildcard];
  }

  private static ItemStack Die(TestWorld world, string code, string variant) {
    Item item = world.RegisterItem(
      variant == "" ? $"iiex:{code}" : $"iiex:{code}-{variant}"
    );
    if (DieJson(code, $"*-{variant}") is { } attributes)
      item.Attributes = new JsonObject(attributes);
    return new ItemStack(item);
  }

  private static TestWorld NewWorld() {
    var world = new TestWorld();
    world.RegisterNetwork("mpshaft", n => new MpShaftNetwork(n));
    foreach (
      string code in new[]
      {
        NailPlate,
        HeadingRod,
        SmallSquare,
        BoltBlank,
        Nails,
        Rivet,
        Bolt,
      }
    )
      world.RegisterItem(code);
    return world;
  }

  private static BlockEntityFastenerBench Place(
    TestWorld world,
    string type,
    BlockPos pos
  ) {
    Block block = TestBlocks.Configure(
      new NorthSouthBench { Attributes = ShippedAttributes.Bench(type) },
      $"iiex:forming-{type}-{(type == BlockFastenerBench.Riveter ? "w" : "s")}",
      type == BlockFastenerBench.NailCutter ? 1 : 2,
      ("type", type),
      ("orientation", (type == BlockFastenerBench.Riveter ? "w" : "s"))
    );
    var bench = BenchJobs.Bind(world, new BlockEntityFastenerBench());
    world.Place(pos, block, bench);
    world.Initialize(bench);
    bench.Feeding = true;
    return bench;
  }

  private static (TestWorld World, BlockEntityFastenerBench Bench) Alone(
    string type,
    string dieCode,
    string variant
  ) {
    TestWorld world = NewWorld();
    BlockEntityFastenerBench bench = Place(world, type, new BlockPos(0, 1, 0));
    float strikeFrame = BenchDrive.StrikeFrame(type) ?? 0f;
    float strokeRad =
      type == BlockFastenerBench.NailCutter ? 2f * MathF.PI : 4f * MathF.PI;
    MpRunSeed.TurnBench(
      world,
      new BlockPos(0, 1, 0),
      2f,
      100_000f,
      angle: strikeFrame / BenchDrive.ClipFrames * strokeRad
    );
    Assert.True(bench.TryFitDie(Die(world, dieCode, variant), out _));
    return (world, bench);
  }

  private static ItemStack Piece(TestWorld world, string code, float tempC) {
    var stack = new ItemStack(world.GetItem(new AssetLocation(code))!);
    stack.Collectible.SetTemperature(world.World, stack, tempC);
    return stack;
  }

  // The nail stroke at 2 rad/s in the 250 ms steps the production clock uses, 5.5 rad in: inside the cut, which ends on the strike at the stroke's end.
  private static void IntoTheCut(BlockEntityFastenerBench bench) {
    for (int i = 0; i < 11; i++)
      bench.AdvanceStroke(0.25f);
  }

  // Energy (J) a stroke takes off a run held at `speed`, summed over the 250 ms ticks it takes.
  private static float StrokeEnergy(BlockEntityFastenerBench bench, float speed) {
    float taken = 0f;
    for (int tick = 0; bench.IsStroking; tick++) {
      Assert.True(tick < 1000, "the stroke stands still");
      taken += bench.LoadTorque(speed) * speed * 0.25f;
      bench.AdvanceStroke(0.25f);
    }
    return taken;
  }

  // Fails when the bench reads the run on its own cell and not on the cell of its port: the stroke then stands still
  // on a run that turns at the port.
  [Fact]
  public void The_stroke_turns_with_the_run_at_the_port() {
    var (world, bench) = Alone(BlockFastenerBench.NailCutter, NailCutters, "");
    Assert.True(bench.TryPress(Piece(world, NailPlate, ColdC)).Accepted);
    float before = bench.Remaining;

    bench.AdvanceStroke(0.25f);

    Assert.True(bench.Remaining < before);
  }

  // Fails when the nail cut is taken across the plate's 10 length in place of its 4 width (2.5 times the energy and
  // the torque), or the strength or the cold ramp is left out.
  [Fact]
  public void Nail_cut_from_the_plate_section() {
    var (world, bench) = Alone(BlockFastenerBench.NailCutter, NailCutters, "");
    Assert.True(bench.TryPress(Piece(world, NailPlate, ColdC)).Accepted);

    IntoTheCut(bench);
    float arc = ExpandedLib.Industry.Benches.StrokeCut.Arc(0.25f, 1.26f, 1f);

    Assert.Equal(244f, bench.LoadTorque(2f), 12f);
    Assert.Equal(225f, bench.LoadTorque(2f) * arc, 11f);
    Assert.Equal(IiexValues.BenchStandingNm, bench.StandingNm);
  }

  // Fails when the cut's share is taken from the signed speed: a backward run at a tick that only starts into the cut
  // charges the in-cut flag, nothing here, not the share the same speed forward charges.
  [Fact]
  public void A_backward_run_charges_the_cut_a_forward_one_does() {
    var (world, bench) = Alone(BlockFastenerBench.NailCutter, NailCutters, "");
    Assert.True(bench.TryPress(Piece(world, NailPlate, ColdC)).Accepted);
    for (int tick = 0; tick < 1000 && bench.LoadTorque(2f) == 0f; tick++)
      bench.AdvanceStroke(0.05f);

    float forward = bench.LoadTorque(2f);

    Assert.True(forward > 0f);
    Assert.Equal(0f, bench.LoadTorque(0f));
    Assert.Equal(forward, bench.LoadTorque(-2f), 3);
  }

  // The four strokes of the rod, a head of 210 J hot a stroke.
  // Fails when the rivet head's flow stress is taken at the cold ramp whatever the rod's heat, or the ramp is left out.
  [Theory]
  [InlineData(HotC, 840f)]
  [InlineData(ColdC, 8400f)]
  public void Rivet_head_from_its_upset_volume(float tempC, float joules) {
    var (world, bench) = Alone(BlockFastenerBench.Riveter, "die", "rivet");
    Assert.True(bench.TryPress(Piece(world, HeadingRod, tempC)).Accepted);

    Assert.Equal(joules, StrokeEnergy(bench, 2f), joules * 0.05f);
  }

  // The bolt's four blows, a head of 252 J hot in all.
  // Fails when the bolt head's volume is taken at a different size than the die's 1.8 vx^3.
  [Fact]
  public void Bolt_head_from_its_upset_volume() {
    var (world, bench) = Alone(BlockFastenerBench.Riveter, "die", "bolt");
    Assert.True(bench.TryPress(Piece(world, SmallSquare, HotC)).Accepted);

    Assert.Equal(252f, StrokeEnergy(bench, 2f), 12.6f);
  }

  // Fails when the thread is put on the cut's arc, where it would take its energy in a pulse (or none at all), not
  // the same torque the stroke through.
  [Fact]
  public void Thread_is_spread_over_the_stroke() {
    var (world, bench) = Alone(
      BlockFastenerBench.BoltCutter,
      "threaddie",
      "iron"
    );
    Assert.True(bench.TryPress(Piece(world, BoltBlank, ColdC)).Accepted);

    float first = bench.LoadTorque(2f);
    bench.AdvanceStroke(0.25f);
    float second = bench.LoadTorque(2f);
    for (int i = 0; i < 8; i++)
      bench.AdvanceStroke(0.25f);
    float late = bench.LoadTorque(2f);

    Assert.Equal(86.2f, first, 4.5f);
    Assert.Equal(first, second, 1);
    Assert.Equal(first, late, 1);
    Assert.Equal(1083f, first * 4f * MathF.PI, 57f);
  }

  // Fails when the nail machine reports no wheel to the run, or the riveter reports one.
  [Fact]
  public void Nail_machine_carries_its_wheel() {
    float OnTheRun(string type) {
      TestWorld world = NewWorld();
      var pos = new BlockPos(0, 1, 0);
      Place(world, type, pos);
      BlockPos port = MpRunSeed.PortOf(world, pos);
      var run = (MpShaftNetwork)world.NetworkAt(port)!;
      run.OnTick(world.Accessor, 0.2f, world.Networks);
      return run.Store.InertiaOf(run.Store.IndexOf(NodeKey.Centre(port)));
    }

    Assert.Equal(
      24.35f,
      OnTheRun(BlockFastenerBench.NailCutter),
      24.35f * 0.05f
    );
    Assert.Equal(0f, OnTheRun(BlockFastenerBench.Riveter));
  }

  private sealed class NorthSouthBench : BlockFastenerBench {
    public override bool HasConnectorAt(BlockFacing face) =>
      MachineKey == BoltCutter
      && (face == BlockFacing.NORTH || face == BlockFacing.SOUTH);

    public override BlockFacing[]? GetConnectorFaces() =>
      MachineKey == BoltCutter ? [BlockFacing.NORTH, BlockFacing.SOUTH] : [];
  }

  private sealed class Cell : BlockEntity, IMpEnergyStorage {
    public float Inertia => 1e6f;
  }

  private sealed class Host : BlockEntity;

  private sealed class CellMember : BEBehaviorNetworkMember {
    public CellMember(BlockEntity be, string connectors)
      : base(be) {
      NetworkType = "mpshaft";
      DeclareConnectors(connectors);
    }
  }

  private sealed class LinkMember : BEBehaviorNetworkMember, INetworkMember {
    private readonly BlockFacing _benchFace;

    public LinkMember(BlockEntity be, string connectors, BlockFacing benchFace)
      : base(be) {
      _benchFace = benchFace;
      NetworkType = "mpshaft";
      DeclareConnectors(connectors);
    }

    IReadOnlyList<byte> INetworkMember.Slots(
      IBlockAccessor world,
      BlockPos pos
    ) => [NodeKey.PortBase, NodeKey.PortBase + 1];

    IEnumerable<NodeCrossing> INetworkMember.Crossings(
      IBlockAccessor world,
      NodeKey key
    ) {
      yield return new NodeCrossing(
        key.Slot == NodeKey.PortBase ? BlockFacing.WEST : _benchFace
      );
    }
  }

  private static int _ids = 9500;

  private static void Put(
    TestWorld world,
    BlockPos pos,
    BlockEntity be,
    BEBehaviorNetworkMember member
  ) {
    be.Behaviors.Add(member);
    int id = _ids++;
    world.Place(
      pos,
      TestBlocks.Configure(new Block(), $"test:benchline{id}", id),
      be
    );
    world.Initialize(be);
  }

  // A bench belted from pulley size `from` to `to` on a run held at `heldSpeed` rad/s, `lead` settle steps before `piece`
  // goes in; the slowest the bench's shaft turns in the stroke, and whether the stroke finished.
  private static (float Least, bool Done, string State) OnBelt(
    string type,
    string dieCode,
    string variant,
    int from,
    int to,
    string input,
    int pieces,
    float tempC,
    float heldSpeed = 4f,
    int lead = 0
  ) {
    TestWorld world = NewWorld();
    BlockEntityFastenerBench bench = Place(world, type, BenchAt);
    BlockPos port = MpRunSeed.PortOf(world, BenchAt);
    bool nail = type == BlockFastenerBench.NailCutter;
    BlockPos linkAt = port.AddCopy(nail ? BlockFacing.WEST : BlockFacing.NORTH);
    BlockPos heldAt = linkAt.AddCopy(BlockFacing.WEST);
    var held = new Cell();
    Put(world, heldAt, held, new CellMember(held, "e"));
    var host = new Host();
    Put(
      world,
      linkAt,
      host,
      new LinkMember(
        host,
        nail ? "we" : "ws",
        nail ? BlockFacing.EAST : BlockFacing.SOUTH
      )
    );
    var belt = new BEBehaviorMpBelt(host);
    belt.Connect(NodeKey.Port(linkAt, 0), NodeKey.Port(linkAt, 1), from, to);
    host.Behaviors.Add(belt);
    Assert.True(bench.TryFitDie(Die(world, dieCode, variant), out _));

    var run = (MpShaftNetwork)world.NetworkAt(heldAt)!;
    var driven = (MpShaftNetwork)world.NetworkAt(port)!;
    run.OnTick(world.Accessor, 0.05f, world.Networks);
    run.Store.Mix(
      run.Store.GroupOf(run.Store.IndexOf(NodeKey.Centre(heldAt))),
      1e9f,
      heldSpeed
    );
    for (int i = 0; i < 40 + lead; i++)
      Settle(run, driven, world, 0.05f);

    for (int i = 0; i < pieces; i++)
      Assert.True(bench.TryPress(Piece(world, input, tempC)).Accepted);
    float least = float.MaxValue;
    for (int i = 0; i < 600 && bench.IsStroking; i++) {
      for (int step = 0; step < 5; step++) {
        Settle(run, driven, world, 0.05f);
        least = MathF.Min(least, BenchSpeed(driven));
      }
      bench.AdvanceStroke(0.25f);
    }
    return (
      least,
      !bench.IsStroking,
      $"remaining {bench.Remaining} least {least} bench {BenchSpeed(driven)} held {run.Store.NodeSpeed(run.Store.IndexOf(NodeKey.Centre(heldAt)))} load {bench.LoadTorque(2f)}"
    );

    float BenchSpeed(MpShaftNetwork net) =>
      net.Store.NodeSpeed(net.Store.IndexOf(NodeKey.Centre(port)));
  }

  private static void Settle(
    MpShaftNetwork run,
    MpShaftNetwork driven,
    TestWorld world,
    float dt
  ) {
    run.OnTick(world.Accessor, dt, world.Networks);
    if (!ReferenceEquals(run, driven))
      driven.OnTick(world.Accessor, dt, world.Networks);
  }

  // Fails when the nail machine's cut stalls it below 2 rad/s on its belt, or the bench does not join the belt's run.
  [Fact]
  public void A_belted_nail_machine_cuts_at_speed() {
    var (least, done, state) = OnBelt(
      BlockFastenerBench.NailCutter,
      NailCutters,
      "",
      2,
      2,
      NailPlate,
      1,
      ColdC
    );

    Assert.True(done, $"the stroke did not finish: {state}");
    Assert.True(least > 2f, $"the machine slowed to {least} rad/s");
  }

  // Fails when the nail cut stalls the machine below 2 rad/s on a belt stepped from size 2 to size 1, whatever the
  // stroke tick's phase against the settle steps before the plate goes in.
  [Fact]
  public void A_nail_machine_on_a_stepped_belt_cuts() {
    var failed = new List<string>();
    for (int lead = 0; lead <= 4; lead++) {
      var (least, done, state) = OnBelt(
        BlockFastenerBench.NailCutter,
        NailCutters,
        "",
        2,
        1,
        NailPlate,
        1,
        ColdC,
        3f,
        lead
      );
      if (!done || least <= 2f)
        failed.Add($"lead {lead}: done {done}, least {least} rad/s; {state}");
    }

    Assert.True(failed.Count == 0, string.Join("\n", failed));
  }

  // Fails when the bolt die's blows stall the riveter below 2 rad/s on a size 1 branch, or the bench does not join the
  // belt's run.
  [Fact]
  public void The_riveter_heads_a_blank_on_a_size_1_branch() {
    var (least, done, state) = OnBelt(
      BlockFastenerBench.Riveter,
      "die",
      "bolt",
      1,
      1,
      SmallSquare,
      1,
      HotC
    );

    Assert.True(done, $"the stroke did not finish: {state}");
    Assert.True(least > 2f, $"the machine slowed to {least} rad/s");
  }
}
