using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using ExpandedLib.Blocks;
using ExpandedLib.Catalogues;
using ExpandedLib.Definitions;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.Benches;
using ExpandedLib.Industry.Helpers;
using ExpandedLib.Industry.Machining;
using ExpandedLib.Industry.MechanicalPower;
using ExpandedLib.Networks;
using ExpandedLib.Rendering;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockNetworkEnergy.Blocks;
using IronIndustryExpanded.BlockStructures.Crafting;
using IronIndustryExpanded.BlockStructures.Forming;
using IronIndustryExpanded.BlockStructures.Forming.BlockEntities;
using IronIndustryExpanded.BlockStructures.Forming.Blocks;
using IronIndustryExpanded.BlockStructures.Forming.Items;
using IronIndustryExpanded.BlockStructures.Furnaces.Blocks;
using IronIndustryExpanded.Items;
using Newtonsoft.Json.Linq;
using NSubstitute;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The three fastener benches, one machine keyed by the block's <c>type</c> variant, and
/// the die that names its job.</summary>
public class FastenerBenchTests {
  #region Harness

  private const string NailPlate = "iiex:nailplate";
  private const string HeadingRod = "iiex:headingrod";
  private const string Nails = "game:metalnailsandstrips-iron";
  private const string Rivet = "iiex:rivet";

  private const float NmPerKnm = 1000f;

  internal static (
    TestWorld World,
    BlockEntityFastenerBench Bench,
    BlockPos Pos
  ) Bench(
    string type = BlockFastenerBench.NailCutter,
    string? orientation = null
  ) {
    orientation ??= type == BlockFastenerBench.Riveter ? "w" : "s";
    var world = new TestWorld();
    world.RegisterNetwork("mpshaft", n => new MpShaftNetwork(n));
    foreach (string code in new[] { NailPlate, HeadingRod, Nails, Rivet })
      world.RegisterItem(code);

    Block block = TestBlocks.Configure(
      new BlockFastenerBench(),
      $"iiex:forming-{type}-{orientation}",
      1,
      ("type", type),
      ("orientation", orientation)
    );
    IEnumerable<ExBlockDef> defs = BlockFastenerBench.Definitions("iiex");
    block.Attributes = new JsonObject(
      DefinitionLayouts.Resolved(
        defs.FirstOrDefault(d =>
          d.VariantGroups.Single(g => g.Name == "type").States[0] == type
        ) ?? defs.First()
      )["attributes"]!
    );
    var pos = new BlockPos(0, 1, 0);
    var bench = BenchJobs.Bind(world, new BlockEntityFastenerBench());
    world.Place(pos, block, bench);
    world.Initialize(bench);
    bench.Feeding = true;
    return (world, bench, pos);
  }

  private static int _dies;

  /// <summary>A die with one fixture job of its own in the world's registry.</summary>
  internal static ItemStack Die(
    TestWorld world,
    string machine,
    string input,
    string output,
    int count,
    double minTorque = 0,
    int strokes = 1,
    int durability = 0,
    int inputCount = 1,
    object? cut = null,
    int stocksPerPile = 1
  ) {
    string code = $"iiex:die-{machine}-{++_dies}";
    Item item = world.RegisterItem(code);
    item.Durability = durability;
    BenchJobs.Add(
      BenchJobs.Of(world),
      code,
      machine,
      input,
      output,
      count,
      (float)minTorque,
      strokes,
      inputCount,
      stocksPerPile,
      cut
    );
    return new ItemStack(item);
  }

  /// <summary>A nail-machine tool that also has the rivet job, so two different inputs are both its own.</summary>
  private static ItemStack TwoJobDie(TestWorld world) =>
    WithRivetJob(world, StrokeDie(world, strokes: 1));

  private static ItemStack WithRivetJob(TestWorld world, ItemStack die) {
    BenchJobs.Add(
      BenchJobs.Of(world),
      die.Collectible.Code.ToString(),
      BenchDieItemDefinitions.NailMachine,
      HeadingRod,
      Rivet
    );
    return die;
  }

  private static ExItemDef NailCuttersDefinition() =>
    BenchDieItemDefinitions
      .Definitions("iiex")
      .Single(d =>
        d.ToJson()["code"]!.ToString()
        == BenchDieItemDefinitions.NailCuttersCode
      );

  internal static ItemStack ShippedNailDie(TestWorld world) {
    JObject json = (JObject)NailCuttersDefinition().ToJson();
    Item item = world.RegisterItem("iiex:nailcutters");
    item.Attributes = new JsonObject(json["attributes"]!);
    return new ItemStack(item);
  }

  private static ItemStack NailDie(TestWorld world, double minTorque = 0) =>
    Die(
      world,
      BenchDieItemDefinitions.NailMachine,
      NailPlate,
      Nails,
      BenchDieItemDefinitions.NailsPerPlate,
      minTorque
    );

  internal static ItemStack RivetDie(TestWorld world) =>
    Die(
      world,
      BenchDieItemDefinitions.RivetMachine,
      HeadingRod,
      Rivet,
      1,
      strokes: BenchDieItemDefinitions.RivetStrokes
    );

  private static void PressRods(
    TestWorld world,
    BlockEntityFastenerBench bench,
    int rods = FastenerItemDefinitions.HeadingRodsPerRivetPile
  ) {
    for (int i = 0; i < rods; i++) {
      Assert.True(bench.TryPress(Stack(world, HeadingRod)).Accepted);
      if (i < rods - 1)
        Advance(bench, 9f);
    }
  }

  private static void AdvanceUntilPieces(
    BlockEntityFastenerBench bench,
    int pieces
  ) {
    for (int i = 0; i < 80 && bench.BinPieces < pieces; i++)
      bench.AdvanceStroke(0.25f);
  }

  private static int StrokesDone(BlockEntityFastenerBench bench) {
    var tree = new TreeAttribute();
    bench.ToTreeAttributes(tree);
    return tree.GetInt("benchStrokes");
  }

  private static ItemStack Stack(TestWorld world, string code) =>
    new(world.GetItem(new AssetLocation(code))!);

  private static void Turning(
    TestWorld world,
    BlockPos pos,
    float speed = MathF.Tau,
    float torque = 100f,
    double angle = 0d
  ) => MpRunSeed.TurnBench(world, pos, speed, torque * NmPerKnm, angle: angle);

  private static void Stopped(TestWorld world, BlockPos pos) =>
    Turning(world, pos, speed: 0f, torque: 0f);

  // Drives the stroke in the 250 ms steps the production clock uses.
  private static void Advance(BlockEntityFastenerBench bench, float seconds) {
    for (float t = 0; t < seconds; t += 0.25f)
      bench.AdvanceStroke(0.25f);
  }

  private static string Info(BlockEntityFastenerBench bench) {
    var dsc = new StringBuilder();
    bench.AppendStatus(dsc);
    return dsc.ToString();
  }

  #endregion

  #region The mass ledger

  /// <summary>The nail route conserves iron exactly: a plate equals its worth in bundles.</summary>
  // Fails when the block's own network type is not mpshaft, which the placement and wrench checks read.
  [Fact]
  public void The_fastener_bench_block_is_a_node_of_the_mpshaft_type() {
    Assert.Equal("mpshaft", new BlockFastenerBench().NetworkType);
  }

  [Fact]
  public void A_nail_plate_is_worth_exactly_its_own_metal_in_bundles() {
    const int VanillaBundleUnits = 25;
    double plate = RolledItemDefinitions.UnitsOf("nailplate");

    Assert.Equal(
      BenchDieItemDefinitions.NailsPerPlate * VanillaBundleUnits,
      plate
    );
  }

  [Fact]
  public void One_nail_plate_one_bundle() {
    Assert.Equal(1, BenchDieItemDefinitions.NailsPerPlate);

    var (world, bench, pos) = Bench();
    Turning(world, pos);
    bench.TryFitDie(NailDie(world), out _);
    world.Drops.Clear();
    bench.TryPress(Stack(world, NailPlate));
    Advance(bench, 2f);

    Assert.Equal(1, bench.Bin!.StackSize);
  }

  /// <summary>The rivet route conserves it too - the heading rod upset into a pile worth it, nothing added
  /// for the head and nothing lost to it.</summary>
  [Fact]
  public void Heading_rod_is_worth_exactly_a_rivet_pile() {
    Assert.Equal(
      FastenerItemDefinitions.RivetUnits,
      FastenerItemDefinitions.HeadingRodsPerRivetPile
        * RolledItemDefinitions.UnitsOf("headingrod"),
      3
    );
  }

  /// <summary>The rivet route yields strictly more fasteners per unit of iron than the nail route.</summary>
  [Fact]
  public void The_rivet_route_out_yields_the_nail_route_per_unit_of_iron() {
    const float VanillaBundleUnits = 25f;
    float nailsPer100 = 100f / VanillaBundleUnits;
    float rivetsPer100 = 100f / FastenerItemDefinitions.RivetUnits;

    Assert.True(
      rivetsPer100 > nailsPer100,
      $"rivets {rivetsPer100}/100 u do not beat nails {nailsPer100}/100 u"
    );
  }

  #endregion

  #region The die names the machine

  /// <summary>Which bench this is comes off the block's <c>type</c> variant.</summary>
  [Theory]
  [InlineData(BlockFastenerBench.NailCutter)]
  [InlineData(BlockFastenerBench.Riveter)]
  public void The_bench_reads_its_machine_key_off_its_own_variant(string type) {
    var (_, bench, _) = Bench(type);

    Assert.Equal(type, bench.MachineKey);
  }

  /// <summary>The nail cutters in a riveter is refused.</summary>
  [Fact]
  public void A_die_for_another_machine_gives_this_one_no_job() {
    var (world, bench, pos) = Bench(BlockFastenerBench.Riveter);
    Turning(world, pos);
    // A save can hold a die that fitting now refuses.
    bench.Inventory[BlockEntityFastenerBench.DieSlot].Itemstack = NailDie(
      world
    );

    Assert.Null(bench.JobFor(Stack(world, NailPlate)));
    Assert.Equal(
      BenchVerdict.NoJob,
      bench.TryPress(Stack(world, NailPlate)).Verdict
    );
  }

  /// <summary>A stroke takes the same energy off the run at any speed: the cut's torque over the cut's arc, in each of
  /// the plate's strokes.</summary>
  // Fails when the load follows the angle at the start of each tick, not the part of the tick in the cut.
  [Theory]
  [InlineData(1f)]
  [InlineData(4f)]
  public void A_stroke_takes_its_energy_at_any_speed(float speed) {
    var (world, bench, pos) = Bench();
    Turning(world, pos, speed: speed, torque: 1f, angle: NailStrikeAngle);
    bench.TryFitDie(ShippedNailDie(world), out _);
    bench.TryPress(ColdPlate(world));

    float taken = 0f;
    while (bench.IsStroking) {
      taken += bench.LoadTorque(speed) * speed * 0.25f;
      bench.AdvanceStroke(0.25f);
    }

    Assert.Equal(
      225f * BenchDieItemDefinitions.NailStrokes,
      taken,
      11f * BenchDieItemDefinitions.NailStrokes
    );
  }

  private static ItemStack ColdPlate(TestWorld world) {
    ItemStack plate = Stack(world, NailPlate);
    plate.Collectible.SetTemperature(world.World, plate, 20f);
    return plate;
  }

  /// <summary>A stroke stopped in the cut holds the cut's torque on the run, and one stopped before it holds none.</summary>
  // Fails when a run at rest sheds the load of a cut it stopped in.
  [Fact]
  public void A_stroke_stopped_in_the_cut_holds_its_load() {
    var (world, bench, pos) = Bench();
    Turning(world, pos, speed: 2f, torque: 1f, angle: NailStrikeAngle);
    bench.TryFitDie(ShippedNailDie(world), out _);
    bench.TryPress(ColdPlate(world));

    Assert.Equal(0f, bench.LoadTorque(0f));
    Advance(bench, 2.75f);

    Assert.Equal(244f, bench.LoadTorque(0f), 12f);
  }

  /// <summary>The control: the same die in the bench it was cut for does have the job.</summary>
  [Fact]
  public void A_die_for_this_machine_gives_it_the_job() {
    var (world, bench, pos) = Bench();
    Turning(world, pos);
    Assert.True(bench.TryFitDie(NailDie(world), out _));

    StrokeJob? job = bench.JobFor(Stack(world, NailPlate));

    Assert.NotNull(job);
    Assert.Equal(Nails, job!.Output);
    Assert.Equal(BenchDieItemDefinitions.NailsPerPlate, job.Count);
  }

  #endregion

  #region What the press refuses

  [Fact]
  public void A_bare_bench_has_no_work_at_all() {
    var (world, bench, pos) = Bench();
    Turning(world, pos);

    Assert.False(bench.HasDie);
    Assert.Equal(
      BenchVerdict.NoDie,
      bench.TryPress(Stack(world, NailPlate)).Verdict
    );
  }

  [Fact]
  public void A_blank_the_fitted_die_does_not_take_is_refused() {
    var (world, bench, pos) = Bench();
    Turning(world, pos);
    bench.TryFitDie(NailDie(world), out _);

    Assert.Equal(
      BenchVerdict.NoJob,
      bench.TryPress(Stack(world, HeadingRod)).Verdict
    );
  }

  /// <summary>A job far over the run's torque is taken: a weak run slows the stroke, it never refuses it.</summary>
  [Fact]
  public void A_weak_run_takes_the_press() {
    var (world, bench, pos) = Bench();
    // A drive of 1 kN*m against a cut of 1.08.
    Turning(world, pos, speed: 1f, torque: 1f);
    bench.TryFitDie(ShippedNailDie(world), out _);

    Assert.True(bench.TryPress(ColdPlate(world)).Accepted);
    Assert.NotNull(bench.PieceInWork);
  }

  /// <summary>A press at rest takes its piece and says it waits; the stroke starts when the run turns.</summary>
  [Fact]
  public void A_press_at_rest_waits_for_the_run() {
    var (world, bench, pos) = Bench();
    Stopped(world, pos);
    bench.TryFitDie(NailDie(world), out _);

    Assert.True(bench.TryPress(Stack(world, NailPlate)).Accepted);
    string info = Info(bench);
    Assert.Contains("bench-held-stalled", info);
    Assert.DoesNotContain("stroke-held", info);
    Advance(bench, 5f);
    Assert.NotNull(bench.PieceInWork);

    Turning(world, pos);
    Advance(bench, 2f);
    Assert.Null(bench.PieceInWork);
    Assert.Equal(1, bench.Bin!.StackSize);
  }

  /// <summary>A run that stops mid-stroke holds the piece where it is and the info line says so.</summary>
  [Fact]
  public void A_stalled_run_holds_the_piece_and_says_so() {
    var (world, bench, pos) = Bench();
    Turning(world, pos, angle: NailStrikeAngle);
    bench.TryFitDie(StrokeDie(world, strokes: 1), out _);
    bench.TryPress(Stack(world, NailPlate));
    Advance(bench, 0.5f);
    float held = bench.Remaining;
    Stopped(world, pos);

    Advance(bench, 10f);

    Assert.Equal(held, bench.Remaining);
    Assert.NotNull(bench.PieceInWork);
    string info = Info(bench);
    Assert.Contains("bench-held-stalled", info);
    Assert.DoesNotContain("bench-waiting", info);
  }

  #endregion

  #region The stroke

  // Fails when a bench drops what it hands back above its principal and not in the cell it is worked at, at the drop
  // height (mutant: DropAt not overridden).
  [Theory]
  [InlineData(
    BlockFastenerBench.NailCutter,
    BenchDieItemDefinitions.NailMachine
  )]
  [InlineData(BlockFastenerBench.BoltCutter, BlockFastenerBench.BoltCutter)]
  [InlineData(BlockFastenerBench.Riveter, BenchDieItemDefinitions.RivetMachine)]
  public void A_bench_drops_what_it_gives_back_in_the_cell_it_is_worked_at(
    string type,
    string machine
  ) {
    var (world, bench, pos) = Bench(
      type,
      type == BlockFastenerBench.Riveter ? "s" : "e"
    );
    Turning(world, pos);
    Assert.True(
      bench.TryFitDie(Die(world, machine, NailPlate, Nails, 1), out _)
    );
    world.Spawns.Clear();

    bench.OnBlockBroken();

    BlockPos face = ((BlockFastenerBench)world.GetBlock(pos)).FaceCell(pos);
    (_, Vec3d at) = Assert.Single(world.Spawns);
    Assert.Equal(face.X + 0.5, at.X, 3);
    Assert.Equal(face.Y + BlockEntityFastenerBench.DropHeight, at.Y, 3);
    Assert.Equal(face.Z + 0.5, at.Z, 3);
  }

  // Fails when a bench that stops under its blank is left showing the last turning speed after a save wrote it in
  // between (mutant: SyncStop reads the speed ToTreeAttributes wrote).
  [Fact]
  public void A_stop_under_a_blank_is_sent_whatever_wrote_the_bench_meanwhile() {
    var (world, _, pos) = Bench();
    var bench = BenchJobs.Bind(world, new DirtyBench());
    world.Place(pos, world.GetBlock(pos), bench);
    world.Initialize(bench);
    bench.Feeding = true;
    Turning(world, pos);
    bench.TryFitDie(NailDie(world), out _);
    Assert.True(bench.TryPress(Stack(world, NailPlate)).Accepted);
    bench.AdvanceStroke(0.25f);
    Stopped(world, pos);
    bench.ToTreeAttributes(new TreeAttribute());
    bench.Dirtied = 0;

    bench.AdvanceStroke(0.25f);

    Assert.Equal(1, bench.Dirtied);
    bench.AdvanceStroke(0.25f);
    Assert.Equal(1, bench.Dirtied);
  }

  private sealed class DirtyBench : BlockEntityFastenerBench {
    internal int Dirtied;

    public override void MarkDirty(
      bool redrawOnClient = false,
      IPlayer? skipPlayer = null
    ) {
      Dirtied++;
      base.MarkDirty(redrawOnClient, skipPlayer);
    }
  }

  [Fact]
  public void A_nail_plate_becomes_its_bundles_and_nothing_comes_back() {
    var (world, bench, pos) = Bench();
    Turning(world, pos);
    bench.TryFitDie(NailDie(world), out _);
    world.Drops.Clear();

    Assert.True(bench.TryPress(Stack(world, NailPlate)).Accepted);
    Assert.True(bench.IsStroking);
    Advance(bench, 2f);

    Assert.False(bench.IsStroking);
    // One stack: a whole-item job converts with no remainder.
    Assert.Empty(world.Drops);
    ItemStack drop = bench.Bin!;
    Assert.Equal(Nails, drop.Collectible.Code.ToString());
    Assert.Equal(BenchDieItemDefinitions.NailsPerPlate, drop.StackSize);
  }

  // Fails when the pile waits for more than the one heading rod a pile of four is upset from.
  [Fact]
  public void One_heading_rod_becomes_a_rivet_pile() {
    var (world, bench, pos) = Bench(BlockFastenerBench.Riveter);
    Turning(world, pos);
    bench.TryFitDie(RivetDie(world), out _);
    world.Drops.Clear();

    PressRods(world, bench, 1);
    Advance(bench, 9f);

    Assert.Empty(world.Drops);
    ItemStack bin = bench.Bin!;
    Assert.Equal(Rivet, bin.Collectible.Code.ToString());
    Assert.Equal(1, bin.StackSize);
    Assert.Equal(0, bench.BinPieces);
  }

  // Fails when a rod's stroke adds other than one piece to the bin count, or a pile is handed at four pieces
  // (mutant: the pile is the job's strokes alone).
  [Fact]
  public void A_heading_rod_adds_a_rivet_a_stroke_and_the_fourth_hands_the_pile() {
    var (world, bench, pos) = Bench(BlockFastenerBench.Riveter);
    Turning(world, pos);
    bench.TryFitDie(RivetDie(world), out _);

    PressRods(world, bench, 1);
    for (int stroke = 1; stroke <= 3; stroke++) {
      AdvanceUntilPieces(bench, stroke);
      Assert.Equal(stroke, bench.BinPieces);
      Assert.Null(bench.Bin);
    }
    Advance(bench, 9f);

    Assert.Equal(Rivet, bench.Bin!.Collectible.Code.ToString());
    Assert.Equal(1, bench.Bin.StackSize);
    Assert.Equal(0, bench.BinPieces);
    Assert.Null(bench.PieceInWork);
  }

  /// <summary>A stroke is drawn from a turning run; a stopped run holds the press in place.</summary>
  [Fact]
  public void A_stalled_run_holds_the_press_without_losing_the_blank() {
    var (world, bench, pos) = Bench();
    Turning(world, pos);
    bench.TryFitDie(NailDie(world), out _);
    bench.TryPress(Stack(world, NailPlate));
    world.Drops.Clear();

    Stopped(world, pos);
    Advance(bench, 10f);

    Assert.True(bench.IsStroking);
    Assert.Empty(world.Drops);
  }

  /// <summary>The wrench recovery: a blank under a dead press comes back unchanged.</summary>
  [Fact]
  public void A_stuck_blank_can_be_taken_back_out() {
    var (world, bench, pos) = Bench();
    Turning(world, pos);
    bench.TryFitDie(NailDie(world), out _);
    bench.TryPress(Stack(world, NailPlate));

    ItemStack? freed = bench.ReleaseStuckBlank();

    Assert.NotNull(freed);
    Assert.Equal(NailPlate, freed!.Collectible.Code.ToString());
    Assert.False(bench.IsStroking);
  }

  // Fails when fitting takes a die whose jobs name another machine, or names the wrong one.
  [Theory]
  [InlineData(
    BlockFastenerBench.NailCutter,
    BlockFastenerBench.Riveter,
    "iiex-bench-otherdie-riveter"
  )]
  [InlineData(
    BlockFastenerBench.NailCutter,
    BlockFastenerBench.BoltCutter,
    "iiex-bench-otherdie-boltcutter"
  )]
  [InlineData(
    BlockFastenerBench.Riveter,
    BlockFastenerBench.NailCutter,
    "iiex-bench-otherdie-nailcutter"
  )]
  [InlineData(
    BlockFastenerBench.Riveter,
    BlockFastenerBench.BoltCutter,
    "iiex-bench-otherdie-boltcutter"
  )]
  [InlineData(
    BlockFastenerBench.BoltCutter,
    BlockFastenerBench.NailCutter,
    "iiex-bench-otherdie-nailcutter"
  )]
  [InlineData(
    BlockFastenerBench.BoltCutter,
    BlockFastenerBench.Riveter,
    "iiex-bench-otherdie-riveter"
  )]
  public void A_die_of_another_machine_stays_in_the_hand(
    string type,
    string owner,
    string refusal
  ) {
    Rig rig = Idle(type, type == BlockFastenerBench.Riveter ? "w" : "s");
    ItemStack die = Die(rig.World, owner, NailPlate, Nails, 1);
    rig.Player.Hold(die);

    Assert.True(rig.Start());

    Assert.Same(die, rig.Player.ActiveSlot.Itemstack);
    Assert.Equal(1, die.StackSize);
    Assert.False(rig.Bench.HasDie);
    Assert.Equal([refusal], Errors(rig));
    Assert.False(rig.Bench.TryFitDie(die, out _));
    Assert.False(rig.Bench.HasDie);
  }

  // Fails when an item no bench job names as its tool is fitted.
  [Fact]
  public void A_die_no_job_names_stays_in_the_hand() {
    Rig rig = Idle(BlockFastenerBench.NailCutter, "s");
    ItemStack die = new(rig.World.RegisterItem("iiex:die-unnamed"));
    rig.Player.Hold(die);

    rig.Start();

    Assert.Same(die, rig.Player.ActiveSlot.Itemstack);
    Assert.False(rig.Bench.HasDie);
    Assert.False(rig.Bench.TryFitDie(die, out _));
  }

  // Fails when the info line reads the fitted die from HasDie (it then says no die), or the take-out is gated on the
  // die having a job.
  [Fact]
  public void A_die_whose_job_is_gone_is_named_and_comes_out_by_hand() {
    Rig rig = Idle(BlockFastenerBench.NailCutter, "s", w => NailDie(w));
    ItemStack die = rig.Bench
      .Inventory[BlockEntityFastenerBench.DieSlot]
      .Itemstack!;
    AssetLocation code = die.Collectible.Code;
    ReflectionHelpers.SetProperty(rig.Bench, "Jobs", BenchJobs.Shipped());

    Assert.False(rig.Bench.HasDie);
    Assert.True(rig.Bench.HoldsDie);
    string info = Info(rig.Bench);
    Assert.Contains("bench-die-fitted-nailcutter", info);
    Assert.DoesNotContain("bench-die-none-nailcutter", info);

    rig.Player.Player.Entity.Controls.ShiftKey = true;
    rig.Start();

    Assert.False(rig.Bench.HoldsDie);
    Assert.Equal(code, rig.Player.ActiveSlot.Itemstack?.Collectible.Code);
    Assert.Equal(1, rig.Player.ActiveSlot.StackSize);
  }

  private static string[] Errors(Rig rig) =>
    [
      .. rig
        .Player.ServerPlayer!.ReceivedCalls()
        .Where(c => c.GetMethodInfo().Name == "SendIngameError")
        .Select(c => (string)c.GetArguments()[0]!),
    ];

  /// <summary>The tooling cannot change with a blank under it.</summary>
  [Fact]
  public void A_die_cannot_be_swapped_mid_stroke() {
    var (world, bench, pos) = Bench();
    Turning(world, pos);
    bench.TryFitDie(NailDie(world), out _);
    bench.TryPress(Stack(world, NailPlate));

    Assert.False(bench.TryFitDie(StrokeDie(world), out ItemStack? previous));
    Assert.Null(previous);
    Assert.True(bench.HasDie);
  }

  #endregion

  #region Strokes, clips and wear

  private static ItemStack StrokeDie(
    TestWorld world,
    int strokes = 4,
    int durability = 0,
    int count = 1,
    object? cut = null
  ) =>
    Die(
      world,
      BenchDieItemDefinitions.NailMachine,
      NailPlate,
      Nails,
      count,
      strokes: strokes,
      durability: durability,
      cut: cut
    );

  [Fact]
  public void A_job_of_four_strokes_completes_after_the_fourth() {
    var (world, bench, pos) = Bench();
    Turning(world, pos);
    bench.TryFitDie(StrokeDie(world), out _);
    bench.TryPress(Stack(world, NailPlate));
    world.Drops.Clear();

    Advance(bench, 3f);
    Assert.True(bench.IsStroking);
    Assert.Empty(world.Drops);

    Advance(bench, 1f);
    Assert.False(bench.IsStroking);
    Assert.Empty(world.Drops);
    Assert.Equal(Nails, bench.Bin!.Collectible.Code.ToString());
  }

  [Fact]
  public void Strokes_done_survive_save_and_load() {
    var (world, bench, pos) = Bench();
    Turning(world, pos);
    bench.TryFitDie(StrokeDie(world), out _);
    bench.TryPress(Stack(world, NailPlate));
    Advance(bench, 2f);

    var tree = new TreeAttribute();
    bench.ToTreeAttributes(tree);
    Assert.Equal(2, tree.GetInt("benchStrokes"));
    var (world2, restored, pos2) = Bench();
    Turning(world2, pos2);
    StrokeDie(world2);
    restored.FromTreeAttributes(tree, world2.World);
    world2.Drops.Clear();

    Advance(restored, 2f);

    Assert.False(restored.IsStroking);
    Assert.Equal(1, restored.Bin!.StackSize);
  }

  // Fails when a job's output loses its domain: the saved count belongs to another product and is dropped.
  [Fact]
  public void A_saved_heading_press_finishes_its_rod_and_counts_on() {
    var (world, bench, pos) = Bench(BlockFastenerBench.Riveter);
    Item die = world.RegisterItem("iiex:die-rivet");
    die.Durability = 0;
    Turning(world, pos);
    var slots = new TreeAttribute();
    slots.SetItemstack("0", new ItemStack(die));
    slots.SetItemstack("1", Stack(world, HeadingRod));
    var inventory = new TreeAttribute();
    inventory.SetInt("qslots", 2);
    inventory["slots"] = slots;
    var tree = new TreeAttribute();
    tree.SetInt("posx", pos.X);
    tree.SetInt("posy", pos.Y);
    tree.SetInt("posz", pos.Z);
    tree["inventory"] = inventory;
    tree.SetFloat("benchRemaining", 2f * MathF.PI);
    tree.SetInt("benchStrokes", 2);
    tree.SetInt("binPieces", 5);
    tree.SetString("binProduct", "iiex:rivet");
    tree.SetItemstack("benchTray", Stack(world, Rivet));

    bench.FromTreeAttributes(tree, world.World);
    Advance(bench, 20f);

    Assert.Null(bench.PieceInWork);
    Assert.Equal(0, bench.BinDropped);
    Assert.Equal(Rivet, bench.Bin!.Collectible.Code.ToString());
    Assert.Equal(2, bench.Bin.StackSize);
    Assert.Equal(3, bench.BinPieces);
  }

  // Fails when a job's stocksPerPile is not read and a pile is handed from one stock piece.
  [Fact]
  public void A_pile_of_two_stocks_waits_for_the_second() {
    var (world, bench, pos) = Bench(BlockFastenerBench.Riveter);
    Turning(world, pos);
    bench.TryFitDie(
      Die(
        world,
        BenchDieItemDefinitions.RivetMachine,
        HeadingRod,
        Rivet,
        1,
        strokes: 2,
        stocksPerPile: 2
      ),
      out _
    );

    PressRods(world, bench, 1);
    Advance(bench, 9f);
    Assert.Null(bench.Bin);
    Assert.Equal(2, bench.BinPieces);

    PressRods(world, bench, 1);
    Advance(bench, 9f);
    Assert.Equal(1, bench.Bin!.StackSize);
    Assert.Equal(0, bench.BinPieces);
  }

  [Fact]
  public void A_wrench_mid_job_returns_the_piece_whole() {
    var (world, bench, pos) = Bench();
    Turning(world, pos);
    bench.TryFitDie(StrokeDie(world), out _);
    bench.TryPress(Stack(world, NailPlate));
    world.Drops.Clear();
    Advance(bench, 2f);

    ItemStack? freed = bench.ReleaseStuckBlank();

    Assert.Equal(NailPlate, freed!.Collectible.Code.ToString());
    Assert.Empty(world.Drops);
    bench.TryPress(Stack(world, NailPlate));
    Advance(bench, 3f);
    Assert.True(bench.IsStroking);
  }

  [Fact]
  public void A_wrench_on_a_press_returns_the_rod_with_its_strokes_done() {
    Rig rig = RiveterRig(RivetDie);
    rig.World.RegisterItem("game:wrench-iron");
    rig.Bench.TryPress(Stack(rig.World, HeadingRod));
    AdvanceUntilPieces(rig.Bench, 2);
    rig.Player.Hold(Stack(rig.World, "game:wrench-iron"));
    rig.World.Drops.Clear();

    Assert.True(rig.Start());

    Assert.Null(rig.Bench.PieceInWork);
    ItemStack rod = Assert
      .Single(
        rig.Player.Hotbar,
        slot => slot.Itemstack?.Collectible.Code.ToString() == HeadingRod
      )
      .Itemstack!;
    Assert.Equal(
      2,
      rod.Attributes.GetInt(BlockEntityFastenerBench.StrokesDoneKey)
    );
    Assert.Equal(2, rig.Bench.BinPieces);
  }

  [Fact]
  public void A_die_with_durability_loses_one_a_job() {
    var (world, bench, pos) = Bench();
    Turning(world, pos);
    ItemStack die = StrokeDie(world, strokes: 3, durability: 10);
    bench.TryFitDie(die, out _);
    bench.TryPress(Stack(world, NailPlate));
    Advance(bench, 3f);

    Assert.Equal(9, die.Collectible.GetRemainingDurability(die));
    Assert.True(bench.HasDie);
  }

  [Fact]
  public void A_die_at_its_last_point_breaks_with_the_job() {
    var (world, bench, pos) = Bench();
    Turning(world, pos);
    bench.TryFitDie(StrokeDie(world, strokes: 1, durability: 1), out _);
    bench.TryPress(Stack(world, NailPlate));
    Advance(bench, 1f);

    Assert.False(bench.HasDie);
  }

  [Fact]
  public void Nail_die_is_not_worn() {
    var (world, bench, pos) = Bench();
    Turning(world, pos);
    ItemStack die = NailDie(world);
    bench.TryFitDie(die, out _);
    bench.TryPress(Stack(world, NailPlate));
    Advance(bench, 5f);

    Assert.True(bench.HasDie);
    Assert.False(die.Attributes.HasAttribute("durability"));
  }

  private static ItemStack NailDieWithCut(TestWorld world, object cut) =>
    StrokeDie(world, strokes: 1, cut: cut);

  private static ItemStack PieceAt(TestWorld world, float tempC) {
    ItemStack plate = Stack(world, NailPlate);
    plate.Collectible.SetTemperature(world.World, plate, tempC);
    return plate;
  }

  // Fails when the piece's glow ignores its temperature (mutant: PieceHeat returns 0) or reads the bench while nothing
  // is in work (mutant: the blank test out of PieceHeat).
  [Fact]
  public void The_piece_in_work_glows_by_its_heat_and_an_empty_press_does_not() {
    var (world, bench, pos) = Bench();
    Turning(world, pos);
    bench.TryFitDie(StrokeDie(world, strokes: 1), out _);
    Assert.Equal(0, bench.PieceHeat);

    bench.TryPress(PieceAt(world, 1000f));
    Assert.Equal(HeatGlow.Band(1000f), bench.PieceHeat);
  }

  // Fails when a cold piece is given a heat step (mutant: PieceHeat adds one).
  [Fact]
  public void A_cold_piece_in_work_has_no_heat_step() {
    var (world, bench, pos) = Bench();
    Turning(world, pos);
    bench.TryFitDie(StrokeDie(world, strokes: 1), out _);

    bench.TryPress(PieceAt(world, 20f));

    Assert.NotNull(bench.PieceInWork);
    Assert.Equal(0, bench.PieceHeat);
  }

  private const float FullLoop = 2f * MathF.PI;

  // The node angle on the nail strike: a stroke begun there has the whole loop ahead.
  private const float NailStrikeAngle = 44f / 60f * FullLoop;

  // Fails when the stroke counts from the feed, not from the drive phase (mutant: StrikeDistanceRad returns null).
  [Fact]
  public void The_nail_stroke_ends_on_drive_frame_44() {
    var (world, bench, pos) = Bench();
    Turning(world, pos);
    bench.TryFitDie(StrokeDie(world, strokes: 1), out _);
    bench.TryPress(Stack(world, NailPlate));

    bench.AdvanceStroke(0.25f);

    Assert.Equal(44f / 60f * FullLoop - 0.25f * FullLoop, bench.Remaining, 3);
    bench.AdvanceStroke(0.25f);
    Assert.NotNull(bench.PieceInWork);
    bench.AdvanceStroke(0.25f);
    Assert.Null(bench.PieceInWork);
  }

  // Fails when the strike is measured from angle 0, not from the angle the node is at (mutant: StrikeDistance
  // takes the phase as 0).
  [Fact]
  public void The_stroke_ends_on_the_strike_from_the_node_angle_it_began_at() {
    var (world, bench, pos) = Bench();
    MpRunSeed.TurnBench(
      world,
      pos,
      FullLoop,
      100f * NmPerKnm,
      angle: MathF.PI / 2f
    );
    bench.TryFitDie(StrokeDie(world, strokes: 1), out _);
    bench.TryPress(Stack(world, NailPlate));

    bench.AdvanceStroke(0.25f);

    float strike = 44f / 60f * FullLoop;
    Assert.Equal(strike - MathF.PI / 2f - 0.25f * FullLoop, bench.Remaining, 3);
  }

  // Fails when a stroke that would end inside its own cut is let end there, the cut cut short (mutant: the cut-arc
  // protection of StrikeDistanceRad returns the plain distance).
  [Fact]
  public void A_stroke_whose_cut_would_be_cut_short_waits_a_loop() {
    var (world, bench, pos) = Bench();
    Turning(world, pos, angle: NailStrikeAngle - 0.1f);
    bench.TryFitDie(ShippedNailDie(world), out _);
    bench.TryPress(ColdPlate(world));

    bench.AdvanceStroke(0.25f);

    Assert.Equal(0.1f + FullLoop - 0.25f * FullLoop, bench.Remaining, 3);
  }

  // Fails when the riveter strikes on the nail cutter's frame (mutant: StrikeFrame returns 44 for the riveter).
  [Fact]
  public void The_riveter_stroke_ends_on_drive_frame_17() {
    var (world, bench, pos) = Bench(BlockFastenerBench.Riveter);
    Turning(world, pos);
    bench.TryFitDie(
      Die(world, BlockFastenerBench.Riveter, HeadingRod, Rivet, 1),
      out _
    );
    bench.TryPress(Stack(world, HeadingRod));

    bench.AdvanceStroke(0.25f);

    Assert.Equal(
      17f / 60f * 2f * FullLoop - 0.25f * FullLoop,
      bench.Remaining,
      3
    );
  }

  // Fails when the run's sense is ignored (mutant: StrikeDistanceRad passes a sense of +1).
  [Fact]
  public void A_run_turning_the_other_way_reaches_the_strike_the_other_way() {
    var (world, bench, pos) = Bench();
    Turning(world, pos, speed: -FullLoop);
    bench.TryFitDie(StrokeDie(world, strokes: 1), out _);
    bench.TryPress(Stack(world, NailPlate));

    bench.AdvanceStroke(0.25f);

    Assert.Equal(16f / 60f * FullLoop - 0.25f * FullLoop, bench.Remaining, 3);
  }

  // Fails when a later stroke of a job is phased again, not a whole loop (mutant: CompleteStroke calls
  // BeginStroke() for the next stroke).
  [Fact]
  public void The_next_stroke_of_a_job_is_a_whole_loop() {
    var (world, bench, pos) = Bench();
    Turning(world, pos);
    bench.TryFitDie(StrokeDie(world, strokes: 2), out _);
    bench.TryPress(Stack(world, NailPlate));
    bench.AdvanceStroke(0.25f);
    bench.AdvanceStroke(0.25f);
    bench.AdvanceStroke(0.25f);
    Assert.Equal(FullLoop, bench.Remaining, 3);

    bench.AdvanceStroke(0.25f);

    Assert.Equal(FullLoop - 0.25f * FullLoop, bench.Remaining, 3);
  }

  // Fails when the bolt cutter's work is played on a timer, or phased to a strike (mutant: CycleFrame returns 0).
  [Fact]
  public void The_bolt_cutters_cycle_follows_the_stroke_progress() {
    var (world, bench, pos) = Bench(BlockFastenerBench.BoltCutter);
    Turning(world, pos);
    bench.TryFitDie(
      Die(world, BlockFastenerBench.BoltCutter, NailPlate, Nails, 1),
      out _
    );
    bench.StepCycle(0d);
    Assert.Equal(0f, bench.CycleFrame);
    bench.TryPress(Stack(world, NailPlate));

    bench.AdvanceStroke(0.5f);
    bench.StepCycle(0d);

    Assert.Equal(0.25f * 59f, bench.CycleFrame, 2);
  }

  // Fails when a release mid-stroke snaps the clip to rest (mutant: the ease sets _returnLeft to 0), or when a stroke
  // that ran to its end eases back through the loop it has just made (mutant: the abandoned test always true).
  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public void A_cut_short_stroke_eases_back_to_rest(bool release) {
    Rig rig = BoltRig(BoltBlank, 1);
    rig.Bench.TryFitDie(null, out _);
    rig.Bench.TryFitDie(
      Die(
        rig.World,
        BlockFastenerBench.BoltCutter,
        BoltBlank,
        Bolt,
        count: 1,
        strokes: 4
      ),
      out _
    );
    rig.Bench.TryPress(Stack(rig.World, BoltBlank));
    rig.Bench.StepCycle(0d);
    int steps = 0;
    for (; steps < 60 && rig.Bench.IsStroking; steps++) {
      if (steps == 2)
        break;
      rig.Bench.AdvanceStroke(0.25f);
      rig.Bench.StepCycle(0d);
    }
    float shown = rig.Bench.CycleFrame;
    Assert.True(shown > 0f);
    if (release)
      rig.Bench.ReleasePiece(rig.Player.Player);
    else
      while (rig.Bench.IsStroking) {
        rig.Bench.AdvanceStroke(0.25f);
        rig.Bench.StepCycle(0d);
        shown = rig.Bench.CycleFrame;
      }

    rig.Bench.StepCycle(0d, 0.25f);
    float middle = rig.Bench.CycleFrame;
    rig.Bench.StepCycle(0d, 0.3f);

    Assert.Equal(0f, rig.Bench.CycleFrame);
    if (release)
      Assert.InRange(middle, 0.001f, shown - 0.001f);
    else
      Assert.Equal(0f, middle);
  }

  // Fails when the cycle clip waits for the next sync (mutant: StepCycle ignores the node angle).
  [Fact]
  public void The_cycle_advances_between_syncs_as_the_run_turns() {
    var (world, bench, pos) = Bench(BlockFastenerBench.BoltCutter);
    Turning(world, pos);
    bench.TryFitDie(
      Die(world, BlockFastenerBench.BoltCutter, NailPlate, Nails, 1),
      out _
    );
    bench.TryPress(Stack(world, NailPlate));
    bench.StepCycle(0d);
    bench.AdvanceStroke(0.25f);
    bench.StepCycle(0d);
    float synced = bench.CycleFrame;
    float remaining = bench.Remaining;

    bench.StepCycle(0.5d);
    float between = bench.CycleFrame;
    bench.StepCycle(100d);
    float capped = bench.CycleFrame;
    bench.AdvanceStroke(0.25f);
    bench.StepCycle(100d);

    Assert.Equal(remaining, bench.Remaining + 0.25f * MathF.Tau, 3);
    Assert.True(between > synced);
    Assert.True(capped > between);
    Assert.Equal(
      BenchDrive.CycleFrame(1f - bench.Remaining / (2f * FullLoop)),
      bench.CycleFrame,
      2
    );
    bench.StepCycle(0d);
    Assert.True(bench.CycleFrame >= capped);
  }

  // Fails when a stalled run still prints the working line (mutant: the line is printed whatever the speed).
  [Fact]
  public void A_run_at_rest_prints_only_the_stalled_line() {
    var (world, bench, pos) = Bench();
    Stopped(world, pos);
    bench.TryFitDie(StrokeDie(world, strokes: 1), out _);
    bench.TryPress(Stack(world, NailPlate));
    string waiting = Info(bench);
    Turning(world, pos);
    bench.AdvanceStroke(0.1f);
    Stopped(world, pos);
    string stalled = Info(bench);

    Assert.DoesNotContain("bench-stroking", waiting);
    Assert.Contains("bench-held-stalled", waiting);
    Assert.DoesNotContain("bench-stroking", stalled);
    Assert.Contains("bench-held-stalled", stalled);
  }

  private static string StalledInfo(
    TestWorld world,
    BlockEntityFastenerBench bench,
    BlockPos pos,
    ItemStack die,
    float tempC
  ) {
    bench.TryFitDie(die, out _);
    bench.TryPress(PieceAt(world, tempC));
    Turning(world, pos);
    bench.AdvanceStroke(0.1f);
    Stopped(world, pos);
    return Info(bench);
  }

  // Fails when the stalled line never names the cold piece (mutant: PieceIsCold is false).
  [Fact]
  public void A_stalled_cold_piece_is_named_cold() {
    var (world, bench, pos) = Bench();

    string info = StalledInfo(world, bench, pos, ShippedNailDie(world), 20f);

    Assert.Contains("stroke-held-cold", info);
  }

  // Fails when the cold line is printed for a piece at heading heat (mutant: PieceIsCold ignores the heat factor).
  [Fact]
  public void A_stalled_hot_piece_is_not_named_cold() {
    var (world, bench, pos) = Bench();

    string info = StalledInfo(world, bench, pos, ShippedNailDie(world), 1300f);

    Assert.Contains("bench-held-stalled", info);
    Assert.DoesNotContain("stroke-held-cold", info);
  }

  // Fails when a thread, which is cut cold whatever the piece's heat, is called cold (mutant: the Kind guard of
  // PieceIsCold removed).
  [Fact]
  public void A_stalled_thread_is_never_named_cold() {
    var (world, bench, pos) = Bench();

    string info = StalledInfo(
      world,
      bench,
      pos,
      NailDieWithCut(world, BenchCut.Thread(100f)),
      1300f
    );

    Assert.Contains("bench-held-stalled", info);
    Assert.DoesNotContain("stroke-held-cold", info);
  }

  #endregion

  #region Feeding and the bin

  internal sealed record Rig(
    TestWorld World,
    BlockEntityFastenerBench Bench,
    BlockPos Pos,
    TestPlayer Player
  ) {
    public BlockFastenerBench Block => (BlockFastenerBench)Bench.Block;

    public BlockPos Face => Block.FaceCell(Pos);

    public BlockSelection Sel => new() { Position = Pos.Copy() };

    public int Held => Player.ActiveSlot.Itemstack?.StackSize ?? 0;

    public bool Start() =>
      ((IFillerInteractionTarget)Block).OnFillerInteractStart(
        World.World,
        Player.Player,
        Sel,
        Face
      );

    public bool Step() =>
      Block.OnFillerInteractStep(0.1f, World.World, Player.Player, Sel, Face);

    public void Stop() =>
      Block.OnFillerInteractStop(0.1f, World.World, Player.Player, Sel, Face);
  }

  /// <summary>A built bench on a turning line, its die fitted and nail plates in the player's hand.</summary>
  /// <param name="held">The nail plates held, at least 1.</param>
  /// <param name="die">Makes the fitted die; null fits a nail die of one stroke.</param>
  /// <param name="type">The <c>type</c> state of the bench stood.</param>
  internal static Rig Fed(
    int held,
    System.Func<TestWorld, ItemStack>? die = null,
    string type = BlockFastenerBench.NailCutter
  ) {
    var (world, bench, pos) = Bench(type);
    Turning(world, pos);
    bench.TryFitDie(die?.Invoke(world) ?? StrokeDie(world, strokes: 1), out _);
    TestPlayer player = world.Player();
    ItemStack plates = Stack(world, NailPlate);
    plates.StackSize = held;
    player.Hold(plates);
    return new Rig(world, bench, pos, player);
  }

  private static int Binned(BlockEntityFastenerBench bench) =>
    bench.Bin?.StackSize ?? 0;

  [Fact]
  public void Holding_feeds_one_piece_each_time_the_bench_is_free() {
    Rig rig = Fed(3);

    Assert.True(rig.Start());
    Assert.Equal(2, rig.Held);
    Assert.True(rig.Step());
    Assert.Equal(2, rig.Held);

    for (int piece = 2; piece <= 3; piece++) {
      Advance(rig.Bench, 1f);
      Assert.Equal(piece - 1, Binned(rig.Bench));
      Assert.True(rig.Step());
      Assert.Equal(3 - piece, rig.Held);
    }
    Advance(rig.Bench, 1f);

    Assert.Equal(3, Binned(rig.Bench));
    Assert.Null(rig.Player.ActiveSlot.Itemstack);
    Assert.False(rig.Step());
  }

  [Fact]
  public void Releasing_stops_the_feed() {
    Rig rig = Fed(3);
    rig.Start();

    rig.Stop();
    Advance(rig.Bench, 1f);

    Assert.False(rig.Step());
    Assert.Equal(3, rig.Held);
    Assert.Null(rig.Bench.PieceInWork);
    Assert.Equal(0, Binned(rig.Bench));
  }

  [Fact]
  public void A_full_bin_stops_the_feed() {
    Rig rig = Fed(3, w => StrokeDie(w, strokes: 1, count: 4));
    rig.World.GetItem(new AssetLocation(Nails))!.MaxStackSize = 4;
    rig.Start();
    Advance(rig.Bench, 1f);
    Assert.Equal(4, Binned(rig.Bench));

    Assert.False(rig.Step());

    Assert.Equal(2, rig.Held);
    Assert.Null(rig.Bench.PieceInWork);
    string info = Info(rig.Bench);
    Assert.Contains("bench-binfull", info);
    Assert.DoesNotMatch("bench-bin(?!full)", info);
  }

  [Fact]
  public void The_bin_holds_the_product() {
    Rig rig = Fed(1);
    rig.World.Drops.Clear();
    rig.Start();
    Advance(rig.Bench, 1f);

    Assert.Empty(rig.World.Drops);
    Assert.Equal(Nails, rig.Bench.Bin!.Collectible.Code.ToString());
    Assert.Contains("bench-bin", Info(rig.Bench));
  }

  [Fact]
  public void An_empty_hand_on_the_working_face_takes_nothing() {
    Rig rig = Fed(1);
    rig.Start();
    Advance(rig.Bench, 1f);
    rig.Player.Hold(null);

    Assert.False(rig.Start());

    Assert.Equal(1, Binned(rig.Bench));
  }

  private static bool ClickBin(Rig rig) =>
    rig.Block.OnBlockInteractStart(
      rig.World.World,
      rig.Player.Player,
      new BlockSelection {
        Position = rig.Pos.Copy(),
        SelectionBoxId = BlockFastenerBench.BinControl,
      }
    );

  [Fact]
  public void An_empty_hand_on_the_bin_takes_it() {
    Rig rig = Fed(1);
    rig.Start();
    Advance(rig.Bench, 1f);
    rig.Player.Hold(null);
    rig.World.Drops.Clear();

    Assert.True(ClickBin(rig));

    Assert.Null(rig.Bench.Bin);
    Assert.Empty(rig.World.Drops);
    Assert.Contains(
      rig.Player.Hotbar,
      slot => slot.Itemstack?.Collectible.Code.ToString() == Nails
    );
  }

  [Fact]
  public void A_bin_taken_with_a_full_inventory_goes_to_the_ground() {
    Rig rig = Fed(1);
    rig.Start();
    Advance(rig.Bench, 1f);
    rig.Player.Hold(null);
    rig.Player.Player.InventoryManager.TryGiveItemstack(
        Arg.Any<ItemStack>(),
        Arg.Any<bool>()
      )
      .Returns(false);
    rig.World.Drops.Clear();

    Assert.True(ClickBin(rig));

    Assert.Null(rig.Bench.Bin);
    Assert.Equal(
      Nails,
      Assert.Single(rig.World.Drops).Collectible.Code.ToString()
    );
  }

  // Fails when the rest of a bin that only partly fits is lost (mutant: TakeBin drops on TryGiveItemstack's false only).
  [Fact]
  public void A_bin_taken_into_a_nearly_full_inventory_drops_the_rest() {
    Rig rig = Fed(1, w => StrokeDie(w, strokes: 1, count: 4));
    rig.Start();
    Advance(rig.Bench, 1f);
    rig.Player.Hold(null);
    int binned = Binned(rig.Bench);
    Assert.True(binned > 1);
    // An empty hand has room for any bin, so the inventory is made to take one.
    rig.Player.Player.InventoryManager.TryGiveItemstack(
        Arg.Any<ItemStack>(),
        Arg.Any<bool>()
      )
      .Returns(call => {
        ItemStack stack = call.Arg<ItemStack>();
        rig.Player.Hotbar[5].Itemstack = new ItemStack(stack.Collectible);
        stack.StackSize -= 1;
        return true;
      });
    rig.World.Drops.Clear();

    Assert.True(ClickBin(rig));

    Assert.Equal(1, rig.Player.Hotbar[5].StackSize);
    ItemStack rest = Assert.Single(rig.World.Drops);
    Assert.Equal(Nails, rest.Collectible.Code.ToString());
    Assert.Equal(binned - 1, rest.StackSize);
  }

  [Fact]
  public void A_different_input_is_refused_while_a_piece_is_in_work() {
    Rig rig = Fed(2, TwoJobDie);
    rig.Start();
    ItemStack rod = Stack(rig.World, HeadingRod);
    rig.Player.Hold(rod);

    Assert.True(rig.Start());

    Assert.Equal(NailPlate, rig.Bench.PieceInWork!.Collectible.Code.ToString());
    Assert.Equal(1, rod.StackSize);
    Assert.Contains(
      rig.Player.ServerPlayer!.ReceivedCalls(),
      c =>
        c.GetMethodInfo().Name == "SendIngameError"
        && (string)c.GetArguments()[0]! == "iiex-bench-midstroke"
    );
  }

  // Fails when a bench whose stroke stands, or that waits for the rest of a job's input, tells the player to wait.
  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public void A_bench_that_will_not_free_itself_asks_for_the_stock_out(
    bool stopped
  ) {
    var (world, bench, pos) = Bench();
    Turning(world, pos, stopped ? 0f : 1f);
    bench.TryFitDie(
      WithRivetJob(
        world,
        Die(
          world,
          BenchDieItemDefinitions.NailMachine,
          NailPlate,
          Nails,
          1,
          inputCount: stopped ? 1 : 2
        )
      ),
      out _
    );
    TestPlayer player = world.Player();
    player.Hold(Stack(world, NailPlate));
    var rig = new Rig(world, bench, pos, player);
    Assert.True(rig.Start());
    Assert.Equal(stopped, bench.IsStroking);
    player.Hold(Stack(world, HeadingRod));

    Assert.True(rig.Start());

    Assert.Equal(
      "iiex-bench-busy",
      Assert
        .Single(
          player.ServerPlayer!.ReceivedCalls(),
          c => c.GetMethodInfo().Name == "SendIngameError"
        )
        .GetArguments()[0]
    );
  }

  [Fact]
  public void The_bin_survives_save_and_load() {
    Rig rig = Fed(1);
    rig.Start();
    Advance(rig.Bench, 1f);

    var tree = new TreeAttribute();
    rig.Bench.ToTreeAttributes(tree);
    Assert.True(tree.HasAttribute("benchTray"));
    var (world2, restored, _) = Bench();
    restored.FromTreeAttributes(tree, world2.World);

    Assert.Equal(Nails, restored.Bin!.Collectible.Code.ToString());
    Assert.Equal(1, restored.Bin.StackSize);
  }

  [Fact]
  public void A_break_drops_the_bin_and_the_piece() {
    Rig rig = Fed(2);
    rig.Start();
    Advance(rig.Bench, 1f);
    rig.Step();
    rig.World.Drops.Clear();

    rig.Bench.OnBlockBroken();

    Assert.Equal(3, rig.World.Drops.Count);
    Assert.Contains(
      rig.World.Drops,
      d => d.Collectible.Code.ToString() == Nails
    );
    Assert.Contains(
      rig.World.Drops,
      d => d.Collectible.Code.ToString() == NailPlate
    );
    Assert.Null(rig.Bench.Bin);
  }

  [Fact]
  public void Bin_level_follows_the_stack() {
    var (world, bench, pos) = Bench();
    Turning(world, pos);
    world.GetItem(new AssetLocation(Nails))!.MaxStackSize = 30;
    bench.TryFitDie(StrokeDie(world, strokes: 1), out _);
    var levels = new Dictionary<int, int>();

    for (int made = 0; made <= 30; made++) {
      levels[made] = bench.BinLevel;
      bench.TryPress(Stack(world, NailPlate));
      Advance(bench, 1f);
    }

    Assert.Equal(
      new[] { 0, 1, 1, 2, 2, 3, 3 },
      new[] { 0, 1, 10, 11, 20, 21, 30 }.Select(n => levels[n]).ToArray()
    );
  }

  [Fact]
  public void The_shape_shows_the_piece_and_the_fill() {
    var (world, bench, pos) = Bench();
    Turning(world, pos);
    bench.TryFitDie(StrokeDie(world, strokes: 1), out _);
    Assert.Empty(bench.ShownGroups);

    bench.TryPress(Stack(world, NailPlate));
    Assert.Equal(new[] { "PieceInWork/NailPlate" }, bench.ShownGroups);

    Advance(bench, 1f);
    Assert.Equal(new[] { "NailTray/Box/BinLow/*" }, bench.ShownGroups);
  }

  // Fails when the fitted cutters stop adding their blade groups to ShownGroups, or the groups stay with the cutters out.
  [Fact]
  public void The_nail_machine_draws_its_blades_only_while_the_cutters_are_fitted() {
    var (world, bench, pos) = Bench();
    Turning(world, pos);
    string[] blades = BlockFastenerBench.ToolGroups[
      BenchDieItemDefinitions.NailCuttersCode
    ];

    Assert.Equal(3, blades.Length);
    Assert.Empty(bench.ShownGroups);

    Assert.True(bench.TryFitDie(ShippedNailDie(world), out _));
    Assert.Equal(blades, bench.ShownGroups);

    Assert.True(bench.TryFitDie(null, out _));
    Assert.Empty(bench.ShownGroups);
  }

  // Fails when a die that is not the cutters fitted in the nail machine shows the blade groups.
  [Fact]
  public void A_die_without_a_drawn_tool_adds_no_groups() {
    var (world, bench, pos) = Bench();
    Turning(world, pos);
    bench.TryFitDie(StrokeDie(world, strokes: 1), out _);

    Assert.Empty(bench.ShownGroups);
  }

  // Fails when the fit or the take leaves ShownGroups, which the bench's redraw key joins, unchanged.
  [Fact]
  public void Fitting_and_taking_the_cutters_change_what_the_redraw_compares() {
    var (world, bench, pos) = Bench();
    Turning(world, pos);
    string bare = string.Join(',', bench.ShownGroups);

    bench.TryFitDie(ShippedNailDie(world), out _);
    string fitted = string.Join(',', bench.ShownGroups);
    bench.TryFitDie(null, out _);

    Assert.NotEqual(bare, fitted);
    Assert.Equal(bare, string.Join(',', bench.ShownGroups));
  }

  // Fails when a blade stays in the casing or cutter group that is always drawn, or a tool path names no element.
  [Fact]
  public void The_blades_are_kept_out_of_the_fixed_groups_and_exist_in_the_shape() {
    JObject shape = JObject.Parse(
      File.ReadAllText(
        Path.Combine(
          RepoPaths.Assets("iiex"),
          "shapes",
          "forming",
          "nailcutter.json"
        )
      )
    );
    var paths = new HashSet<string>();
    void Walk(JToken node, string parent) {
      foreach (
        JObject e in node["elements"] ?? node["children"] ?? new JArray()
      ) {
        string path =
          parent.Length == 0 ? (string)e["name"]! : parent + "/" + e["name"];
        paths.Add(path);
        Walk(e, path);
      }
    }
    Walk(shape, "");

    string[] fixedGroups =
    [
      .. BlockFastenerBench.NailCasing,
      .. DefinitionStages.Elements(
        BlockFastenerBench.Definitions("iiex").First(),
        "cutter"
      ),
    ];
    foreach (
      string blade in BlockFastenerBench.ToolGroups[
        BenchDieItemDefinitions.NailCuttersCode
      ]
    ) {
      Assert.Contains(blade[..^2], paths);
      Assert.False(ExShapeElements.Matches(blade[..^2], fixedGroups), blade);
    }
    foreach (string fixedPath in fixedGroups)
      Assert.Contains(fixedPath, paths);
  }

  [Fact]
  public void A_bench_without_a_drawn_bin_shows_and_keeps_nothing() {
    var (_, bench, _) = Bench("drawbench");

    Assert.False(bench.HasBin);
    Assert.Null(bench.Bin);
    Assert.Empty(bench.ShownGroups);
  }

  #endregion

  #region The held stack in the hand

  private static ItemRenderInfo Render() =>
    new() { Transform = new ModelTransform().EnsureDefaultValues() };

  private static EnumItemRenderTarget Target(string name) =>
    Enum.Parse<EnumItemRenderTarget>(name);

  [Theory]
  [InlineData("HandFp", true)]
  [InlineData("HandTp", true)]
  [InlineData("HandTpOff", true)]
  [InlineData("Gui", false)]
  [InlineData("Ground", false)]
  public void The_held_stack_is_not_drawn_while_feeding(
    string target,
    bool blanked
  ) {
    if (!Enum.GetNames<EnumItemRenderTarget>().Contains(target))
      return;
    HeldFeed.Hold(1000);
    try {
      ItemRenderInfo info = Render();

      HeldFeed.Blank(Target(target), 1100, info);

      Assert.Equal(blanked ? 0f : 1f, info.Transform.ScaleXYZ.X);
    } finally {
      HeldFeed.Release();
    }
  }

  [Fact]
  public void The_bench_stock_blanks_through_its_own_render_hook() {
    var item = new ItemBenchStock {
      Code = new AssetLocation("iiex:nailplate"),
    };
    HeldFeed.Hold(Environment.TickCount64);
    try {
      ItemRenderInfo info = Render();

      item.OnBeforeRender(
        null!,
        new ItemStack(item),
        EnumItemRenderTarget.HandTp,
        ref info
      );

      Assert.Equal(0f, info.Transform.ScaleXYZ.X);
    } finally {
      HeldFeed.Release();
    }
  }

  [Fact]
  public void The_feed_flag_clears_on_release() {
    Rig rig = Fed(1);
    HeldFeed.Hold(Environment.TickCount64);
    try {
      rig.Block.OnFillerInteractStop(
        0.1f,
        rig.World.ClientApi.World,
        rig.Player.Player,
        rig.Sel,
        rig.Face
      );

      Assert.False(HeldFeed.IsFeeding(Environment.TickCount64));
    } finally {
      HeldFeed.Release();
    }
  }

  // Fails when the client ends a hold on the last piece because its hand is empty before the bench's update shows
  // the piece (mutant: the client's feeding clause of HandleStep removed), or keeps a lapsed one (clause made true).
  [Fact]
  public void A_client_hold_on_the_last_piece_goes_on_until_the_bench_shows_it() {
    Rig rig = Fed(1);
    Rig unsynced = Fed(1);
    IWorldAccessor client = rig.World.ClientApi.World;
    client
      .BlockAccessor.GetBlockEntity(Arg.Is<BlockPos>(p => p.Equals(rig.Pos)))
      .Returns(unsynced.Bench);
    try {
      Assert.True(
        ((IFillerInteractionTarget)rig.Block).OnFillerInteractStart(
          client,
          rig.Player.Player,
          rig.Sel,
          rig.Face
        )
      );
      Assert.True(rig.Start());
      Assert.Equal(0, rig.Held);

      Assert.True(
        rig.Block.OnFillerInteractStep(
          0.1f,
          client,
          rig.Player.Player,
          rig.Sel,
          rig.Face
        )
      );

      HeldFeed.Release();
      Assert.False(
        rig.Block.OnFillerInteractStep(
          0.1f,
          client,
          rig.Player.Player,
          rig.Sel,
          rig.Face
        )
      );
    } finally {
      HeldFeed.Release();
    }
  }

  // Fails when an empty-handed step on the client leaves the feed to lapse while a piece is in work (mutant: the
  // HeldFeed.Hold in HandleStep's piece-in-work branch removed).
  [Fact]
  public void An_empty_handed_step_with_a_piece_in_work_renews_the_feed() {
    Rig rig = Fed(1);
    IWorldAccessor client = rig.World.ClientApi.World;
    client
      .BlockAccessor.GetBlockEntity(Arg.Is<BlockPos>(p => p.Equals(rig.Pos)))
      .Returns(rig.Bench);
    try {
      Assert.True(rig.Start());
      Assert.NotNull(rig.Bench.PieceInWork);
      long now = Environment.TickCount64;
      HeldFeed.Hold(now - (HeldFeed.LapseMs - 100));

      Assert.True(
        rig.Block.OnFillerInteractStep(
          0.1f,
          client,
          rig.Player.Player,
          rig.Sel,
          rig.Face
        )
      );

      Assert.True(HeldFeed.IsFeeding(now + HeldFeed.LapseMs - 100));
    } finally {
      HeldFeed.Release();
    }
  }

  // Fails when the server reads the client's feed flag, which a single-player game shares with it (mutant: the side
  // check of HandleStep's feeding clause removed).
  [Fact]
  public void The_server_ends_an_empty_handed_hold_with_no_piece_whatever_the_client_feeds() {
    Rig rig = Fed(1);
    rig.Player.ActiveSlot.Itemstack = null;
    HeldFeed.Hold(Environment.TickCount64);
    try {
      Assert.False(rig.Step());
    } finally {
      HeldFeed.Release();
    }
  }

  [Fact]
  public void A_feed_that_is_never_released_lapses() {
    HeldFeed.Hold(1000);
    try {
      Assert.True(HeldFeed.IsFeeding(1000 + HeldFeed.LapseMs - 1));
      Assert.False(HeldFeed.IsFeeding(1000 + HeldFeed.LapseMs));
    } finally {
      HeldFeed.Release();
    }
  }

  #endregion

  #region Break safety

  [Fact]
  public void Breaking_the_bench_returns_the_die_and_any_blank() {
    var (world, bench, pos) = Bench();
    Turning(world, pos);
    bench.TryFitDie(NailDie(world), out _);
    bench.TryPress(Stack(world, NailPlate));
    world.Drops.Clear();

    bench.OnBlockBroken();

    Assert.Equal(2, world.Drops.Count);
    Assert.False(bench.HasDie);
  }

  #endregion

  #region The shipped tooling

  // Fails when a bench job names a tool no shipped definition makes, or a shipped die has no job.
  [Fact]
  public void Every_shipped_die_is_the_tool_of_a_bench_job() {
    string[] tools =
    [
      .. new[]
      {
        BlockFastenerBench.NailCutter,
        BlockFastenerBench.Riveter,
        BlockFastenerBench.BoltCutter,
      }.SelectMany(BenchJobs.DieCodes),
    ];

    Assert.Equal(
      [
        "iiex:die-bolt",
        "iiex:die-rivet",
        "iiex:nailcutters",
        "iiex:threaddie-iron",
        "iiex:threaddie-meteoriciron",
        "iiex:threaddie-steel",
      ],
      tools.Order(StringComparer.Ordinal)
    );
    Assert.Equal(
      ["die", "nailcutters", "threaddie"],
      BenchDieItemDefinitions
        .Definitions("iiex")
        .Select(d => (string)d.ToJson()["code"]!)
        .Where(c => tools.Any(t => t.StartsWith("iiex:" + c)))
        .Order(StringComparer.Ordinal)
    );
  }

  #endregion

  #region The nail machine's drawing

  private static JObject NailCutterJson() =>
    DefinitionLayouts.Resolved(BlockFastenerBench.Definitions("iiex").First());

  private static float[] Box(JToken box) =>
    new[] { "x1", "y1", "z1", "x2", "y2", "z2" }
      .Select(k => (float)box[k]!)
      .ToArray();

  private static bool Overlap(float[] a, float[] b) =>
    Enumerable
      .Range(0, 3)
      .All(i => a[i] < b[i + 3] - 1e-6f && b[i] < a[i + 3] - 1e-6f);

  /// <summary>The cell the player works at is the one carrying the <c>operator</c> control's boxes.</summary>
  [Fact]
  public void Working_face_is_the_operator_control_home() {
    JToken cell = NailCutterJson()["attributes"]!["fillerOffsets"]!.Single(f =>
      f["controls"] is JArray c && c.Any(x => (string)x["id"]! == "operator")
    );
    Block block = TestBlocks.Configure(
      new BlockFastenerBench {
        Attributes = ShippedAttributes.Bench(BlockFastenerBench.NailCutter),
      },
      "iiex:forming-nailcutter-s",
      1,
      ("type", BlockFastenerBench.NailCutter),
      ("orientation", "s")
    );
    var origin = new BlockPos(4, 1, 4);

    BlockPos face = ((BlockFastenerBench)block).FaceCell(origin);

    Assert.Equal(
      origin.AddCopy((int)cell["x"]!, (int)cell["y"]!, (int)cell["z"]!),
      face
    );
    Assert.Contains(cell["controls"]!, c => (string)c["id"]! == "operator");
  }

  /// <summary>The bin is boxed apart: a selection box of its own on the principal that neither the plate's nor
  /// the die's control box touches.</summary>
  [Fact]
  public void Nail_machine_bin_is_its_own_selection_box() {
    JToken principal = NailCutterJson()["attributes"]!["principalCell"]!;
    JToken[] controls = [.. principal["controls"]!];
    float[] bin = Box(controls.Single(c => (string)c["id"]! == "bin")["box"]!);

    Assert.Contains(
      principal["selectionBoxes"]!,
      b => Box(b).SequenceEqual(bin)
    );
    foreach (JToken other in controls.Where(c => (string)c["id"]! != "bin"))
      Assert.False(
        Overlap(bin, Box(other["box"]!)),
        $"the bin's box overlaps {(string)other["id"]!}"
      );
  }

  /// <summary>The runtime shape carries the bin's level groups and the piece in work, and the block's
  /// selective elements leave them undrawn.</summary>
  [Fact]
  public void Bin_and_piece_groups_are_in_the_runtime_shape() =>
    HiddenGroupsHold(
      "nailcutter",
      NailCutterJson(),
      "*-s",
      [
        "NailTray/Box/SideW",
        "NailTray/Box/SideE",
        "NailTray/Box/EndN",
        "NailTray/Box/EndS",
        "NailTray/Box/Handle",
      ],
      "NailTray/Box/BinLow",
      "NailTray/Box/BinMid",
      "NailTray/Box/BinFull",
      "PieceInWork"
    );

  private static void HiddenGroupsHold(
    string shapeFile,
    JObject def,
    string orientationKey,
    string[] walls,
    params string[] groups
  ) {
    JObject shape = JObject.Parse(
      File.ReadAllText(
        Path.Combine(
          RepoPaths.Assets("iiex"),
          "shapes",
          "forming",
          shapeFile + ".json"
        )
      )
    );
    string[] patterns =
    [
      .. def["shapebytype"]![orientationKey]!["selectiveElements"]!.Select(p =>
        (string)p!
      ),
    ];
    var paths = new HashSet<string>();
    void Walk(IEnumerable<JToken> elements, string prefix) {
      foreach (JToken element in elements) {
        string path = prefix + (string)element["name"]!;
        Assert.True(paths.Add(path), $"{path} is drawn twice in the shape");
        Walk(element["children"] ?? new JArray(), path + "/");
      }
    }
    Walk(shape["elements"]!, "");

    bool Drawn(string path) =>
      patterns.Any(p =>
        path == p[..^2] || path.StartsWith(p[..^1], StringComparison.Ordinal)
      );

    foreach (string wall in walls) {
      Assert.True(paths.Contains(wall), $"{wall} is not in the shape");
      Assert.True(Drawn(wall), $"{wall} is not drawn by a selective element");
    }
    foreach (string group in groups) {
      Assert.True(paths.Contains(group), $"{group} is not in the shape");
      Assert.False(Drawn(group), $"{group} is drawn by a selective element");
    }
  }

  #endregion

  #region The bolt cutter's drawing

  private const string BoltBlank = "iiex:boltblank";
  private const string Bolt = "iiex:bolt";

  private static ExBlockDef BoltCutterDef() =>
    BlockFastenerBench
      .Definitions("iiex")
      .Single(d =>
        d.VariantGroups.Single(g => g.Name == "type").States[0]
        == BlockFastenerBench.BoltCutter
      );

  private static JObject BoltCutterJson() =>
    DefinitionLayouts.Resolved(BoltCutterDef());

  private static BlockFastenerBench BoltBlock(string orientation) =>
    (BlockFastenerBench)
      TestBlocks.Configure(
        new BlockFastenerBench {
          Attributes = new JsonObject(BoltCutterJson()["attributes"]!),
        },
        $"iiex:forming-boltcutter-{orientation}",
        1,
        ("type", BlockFastenerBench.BoltCutter),
        ("orientation", orientation)
      );

  /// <summary>The bolt cutter is named for the face its port is on: the shape is drawn with the port south, and
  /// each facing turns the shape and the footprint by the same angle.</summary>
  // Fails when a facing's shape rotation or the block's footprint angle is not the turn that takes the
  // port-south drawing to that facing.
  [Theory]
  [InlineData("s", 0)]
  [InlineData("e", 90)]
  [InlineData("n", 180)]
  [InlineData("w", 270)]
  public void Bolt_cutter_turns_four_ways(string facing, int angle) {
    Assert.Equal(
      angle,
      (int)BoltCutterJson()["shapebytype"]![$"*-{facing}"]!["rotateY"]!
    );
    Assert.Equal(angle, ((IFillerHost)BoltBlock(facing)).StructureAngle);
  }

  /// <summary>The one port is on the rear face of the principal: the face the drawing's south port turns to.</summary>
  // Fails when a facing's connector is on any face but the one its turned port points at.
  [Theory]
  [InlineData("s")]
  [InlineData("e")]
  [InlineData("n")]
  [InlineData("w")]
  public void Bolt_cutter_port_is_its_rear_face(string facing) {
    BlockFastenerBench block = BoltBlock(facing);
    typeof(BlockNetworkNode)
      .GetProperty(nameof(BlockNetworkNode.Orientation))!
      .SetValue(block, facing);
    Vec3i port = ExOrientation.RotateOffset(
      new Vec3i(0, 0, 1),
      ((IFillerHost)block).StructureAngle
    );

    foreach (BlockFacing face in BlockFacing.HORIZONTALS)
      Assert.Equal(
        face.Normali.X == port.X && face.Normali.Z == port.Z,
        block.HasConnectorAt(face)
      );
    Assert.False(block.HasConnectorAt(BlockFacing.UP));
    Assert.False(block.HasConnectorAt(BlockFacing.DOWN));
  }

  // Fails when the bolt cutter is on any network but the shaft one its siblings drive from, or loses the bin.
  [Fact]
  public void Bolt_cutter_is_a_bench_node() {
    BlockFastenerBench block = BoltBlock("s");

    Assert.Equal("mpshaft", block.NetworkType);
    Assert.Equal(BlockFastenerBench.BoltCutter, block.MachineKey);
  }

  /// <summary>The bin is boxed apart: its own control box and a selection box of its cell, which no other
  /// control in that cell overlaps.</summary>
  // Fails when the bin's box is merged into another control's, overlapped by one, or has no selection box.
  [Fact]
  public void Bolt_cutter_bin_is_its_own_selection_box() {
    JToken cell = BoltCutterJson()["attributes"]!["fillerOffsets"]!.Single(f =>
      f["controls"] is JArray c
      && c.Any(x => (string)x["id"]! == BlockFastenerBench.BinControl)
    );
    JToken[] controls = [.. cell["controls"]!];
    float[] bin = Box(
      controls.Single(c => (string)c["id"]! == BlockFastenerBench.BinControl)[
        "box"
      ]!
    );

    Assert.Contains(cell["selectionBoxes"]!, b => Box(b).SequenceEqual(bin));
    foreach (
      JToken other in controls.Where(c =>
        (string)c["id"]! != BlockFastenerBench.BinControl
      )
    )
      Assert.False(
        Overlap(bin, Box(other["box"]!)),
        $"the bin's box overlaps {(string)other["id"]!}"
      );
  }

  /// <summary>The runtime shape carries the bin's level groups and the piece in work, and the block's
  /// selective elements leave them undrawn.</summary>
  // Fails when a hidden group is missing from the converted shape or is matched by a selective element.
  [Fact]
  public void Bolt_cutter_bin_and_piece_groups_are_in_the_runtime_shape() =>
    HiddenGroupsHold(
      "boltcutter",
      BoltCutterJson(),
      "*-s",
      ["Tray/Back", "Tray/Front", "Tray/SideW", "Tray/SideE", "Tray/Floor"],
      "Tray/BinLow",
      "Tray/BinMid",
      "Tray/BinFull",
      "PieceInWork",
      "ThreadDie",
      "ThreadTap"
    );

  private static ItemStack BoltDie(TestWorld world) =>
    Die(world, BlockFastenerBench.BoltCutter, BoltBlank, Bolt, count: 1);

  private static Rig BoltRig(string heldCode, int held) {
    var (world, bench, pos) = Bench(BlockFastenerBench.BoltCutter, "s");
    foreach (string code in new[] { BoltBlank, Bolt })
      world.RegisterItem(code);
    Turning(world, pos);
    bench.TryFitDie(BoltDie(world), out _);
    TestPlayer player = world.Player();
    ItemStack stack = Stack(world, heldCode);
    stack.StackSize = held;
    player.Hold(stack);
    return new Rig(world, bench, pos, player);
  }

  private static string?[] BoxIdsAt(Rig rig, BlockPos cell) =>
    [
      .. rig
        .World.Accessor.GetBlock(cell)
        .GetSelectionBoxes(rig.World.Accessor, cell)
        .Select(b => (b as CuboidfWithId)?.Id),
    ];

  // The bolt cutter built to `completed` of its four stages, its construction a behaviour the control states read.
  private static Rig Built(Rig rig, int completed) {
    Stage(rig.Bench, completed);
    return rig;
  }

  /// <summary>A bolt cutter at its first stage outlines its bed at the working face and offers no operator; the
  /// operator's box comes with the carriages.</summary>
  // Fails when the operator box shows before the carriages are built (mutant: the operator cell's CollisionStages start
  // at 0 in the layout), or the bed box is missing at the first stage.
  [Fact]
  public void Bolt_cutter_offers_the_bed_first_and_the_operator_with_the_carriages() {
    Rig rig = BoltRig(BoltBlank, 1);
    BlockPos slide = rig.Face.UpCopy();
    rig.World.PlaceFiller(rig.Face, principal: rig.Pos);
    rig.World.PlaceFiller(slide, principal: rig.Pos);

    string?[] first = BoxIdsAt(Built(rig, 0), rig.Face);
    string?[] slideFirst = BoxIdsAt(rig, slide);
    string?[] carriages = BoxIdsAt(Built(rig, 2), slide);

    Assert.Contains("bed", first);
    Assert.DoesNotContain("operator", slideFirst);
    Assert.Contains("operator", carriages);
  }

  private static bool ClickAt(Rig rig, string controlId) =>
    rig.Block.OnBlockInteractStart(
      rig.World.World,
      rig.Player.Player,
      new BlockSelection {
        Position = rig.Pos.Copy(),
        SelectionBoxId = controlId,
      }
    );

  /// <summary>A blank in the hand feeds at the operator, and on nothing else.</summary>
  // Fails when the operator refuses the blank, or the bed takes one (mutant: BoltCutterFeedControls is ["bed"]).
  [Theory]
  [InlineData("operator", true)]
  [InlineData("bed", false)]
  public void A_held_blank_feeds_at_the_operator_only(
    string control,
    bool feeds
  ) {
    Rig rig = BoltRig(BoltBlank, 2);

    ClickAt(rig, control);

    Assert.Equal(feeds, rig.Bench.PieceInWork != null);
    Assert.Equal(feeds ? 1 : 2, rig.Held);
  }

  /// <summary>A thread die in the hand fits on the operator box, and on the bed as on any box of the footprint: the
  /// fit follows the held stack, not the box.</summary>
  // Fails when a die click stops fitting the die (mutant: FitDie is skipped in HandleInteract).
  [Theory]
  [InlineData("operator")]
  [InlineData("bed")]
  public void A_held_die_fits_on_the_operator_and_the_bed(string control) {
    Rig rig = BoltRig(BoltBlank, 1);
    rig.Bench.TryFitDie(null, out _);
    rig.Player.Hold(BoltDie(rig.World));
    Assert.False(rig.Bench.HasDie);

    ClickAt(rig, control);

    Assert.True(rig.Bench.HasDie);
  }

  // Fails when the bolt cutter draws a waiting pair for a stroke already done (mutant: the pairs left ignore strokes done,
  // or are one more than 3 less the strokes done).
  [Theory]
  [InlineData(0, new[] { "Waiting1", "Waiting2", "Waiting3" })]
  [InlineData(1, new[] { "Waiting1", "Waiting2" })]
  [InlineData(2, new[] { "Waiting1" })]
  [InlineData(3, new string[0])]
  public void The_bolt_cutter_draws_a_waiting_pair_less_for_each_stroke(
    int done,
    string[] waiting
  ) {
    Rig rig = BoltRig(BoltBlank, 1);
    rig.Bench.TryFitDie(
      Die(
        rig.World,
        BlockFastenerBench.BoltCutter,
        BoltBlank,
        Bolt,
        count: 1,
        strokes: 4
      ),
      out _
    );
    rig.Bench.TryPress(Stack(rig.World, BoltBlank));
    for (int i = 0; i < 80 && StrokesDone(rig.Bench) < done; i++)
      rig.Bench.AdvanceStroke(0.25f);

    Assert.Equal(done, StrokesDone(rig.Bench));
    Assert.Equal(
      new[]
      {
        "PieceInWork/BlankHead/*",
        "PieceInWork/BlankShank/*",
        "PieceInWork/Nut/*",
      }.Concat(waiting.Select(w => $"PieceInWork/{w}/*")),
      rig.Bench.ShownGroups.Where(g => g.StartsWith("PieceInWork/"))
    );
  }

  // Fails when a bolt cutter drops its product on the ground, or draws no fill for it.
  [Fact]
  public void Bolt_cutter_keeps_its_product_in_the_bin() {
    Rig rig = BoltRig(BoltBlank, 1);
    rig.World.Drops.Clear();

    rig.Bench.TryPress(Stack(rig.World, BoltBlank));
    Advance(rig.Bench, 2.5f);

    Assert.True(rig.Bench.HasBin);
    Assert.Empty(rig.World.Drops);
    Assert.Equal(Bolt, rig.Bench.Bin!.Collectible.Code.ToString());
    Assert.Equal(new[] { "Tray/BinLow/*" }, rig.Bench.ShownGroups);
  }

  /// <summary>A die of the item code a bench draws by, carrying the job of <paramref name="job"/>.</summary>
  private static ItemStack DieCoded(TestWorld world, string code, ItemStack job) {
    Item item = world.RegisterItem(code);
    item.Attributes = job.Collectible.Attributes;
    return new ItemStack(item);
  }

  /// <summary>No die group is drawn until a die is fitted; each die draws its own groups, the thread die its tap
  /// as well, and taking the die back hides them again.</summary>
  // Fails when a die draws another die's group, loses its tap or leaves its groups drawn once taken.
  [Theory]
  [InlineData(BlockFastenerBench.Riveter, "iiex:die-rivet", "DieRivet/*")]
  [InlineData(BlockFastenerBench.Riveter, "iiex:die-bolt", "DieBolt/*")]
  [InlineData(
    BlockFastenerBench.BoltCutter,
    "iiex:threaddie-iron",
    "ThreadDie/*",
    "ThreadTap/*"
  )]
  public void A_fitted_die_draws_its_groups_until_it_is_taken(
    string machine,
    string code,
    params string[] groups
  ) {
    var (world, bench, pos) = Bench(
      machine,
      machine == BlockFastenerBench.Riveter ? "w" : "s"
    );
    Turning(world, pos);
    bench.Block.Shape = new CompositeShape { SelectiveElements = ["Head/*"] };
    Assert.Empty(bench.ShownGroups);

    Assert.True(
      bench.TryFitDie(
        DieCoded(world, code, Die(world, machine, HeadingRod, Rivet, count: 1)),
        out _
      )
    );
    Assert.Equal(groups, bench.ShownGroups);
    Assert.All(groups, g => Assert.Contains(g, bench.ComposeBin(null)!));

    Assert.True(bench.TryFitDie(null, out ItemStack? taken));
    Assert.NotNull(taken);
    Assert.Empty(bench.ShownGroups);
  }

  /// <summary>A die whose jobs are another bench's draws nothing, as it works nothing.</summary>
  // Fails when a bench draws a die by its code alone (mutant: the die seat fits every die).
  [Fact]
  public void A_die_for_another_bench_draws_no_groups() {
    var (world, bench, pos) = Bench();
    Turning(world, pos);

    bench.Inventory[BlockEntityFastenerBench.DieSlot].Itemstack = new ItemStack(
      world.RegisterItem("iiex:die-rivet")
    );

    Assert.Empty(bench.DieJobs);
    Assert.Empty(bench.ShownGroups);
  }

  /// <summary>Swapping one die for another changes the groups, which is what redraws the bench.</summary>
  // Fails when the rivet die and the bolt die draw the same groups (mutant: both codes mapped to the rivet group).
  [Fact]
  public void Swapping_the_riveter_die_changes_the_shown_groups() {
    var (world, bench, pos) = Bench(BlockFastenerBench.Riveter, "w");
    Turning(world, pos);
    bench.TryFitDie(
      DieCoded(
        world,
        "iiex:die-rivet",
        Die(world, BlockFastenerBench.Riveter, HeadingRod, Rivet, count: 1)
      ),
      out _
    );
    string[] rivet = [.. bench.ShownGroups];

    bench.TryFitDie(
      DieCoded(
        world,
        "iiex:die-bolt",
        Die(world, BlockFastenerBench.Riveter, HeadingRod, Rivet, count: 1)
      ),
      out _
    );

    Assert.NotEqual(rivet, bench.ShownGroups);
  }

  /// <summary>No construction stage, taken with the earlier ones, draws a hidden group or anything in one.</summary>
  // Fails when a stage lists an element a hidden group sits in, so the group is drawn from that stage on.
  [Theory]
  [InlineData(
    "boltcutter",
    "ThreadDie",
    "ThreadTap",
    "PieceInWork",
    "Tray/BinLow",
    "Tray/BinMid",
    "Tray/BinFull"
  )]
  [InlineData(
    "riveter",
    "DieRivet",
    "DieBolt",
    "PieceInWork",
    "PieceSquare",
    "Tray/Blanks",
    "Tray/Rivets"
  )]
  public void No_construction_stage_draws_a_hidden_group(
    string shapeFile,
    params string[] hidden
  ) {
    JObject def = shapeFile == "boltcutter" ? BoltCutterJson() : RiveterJson();
    string[] patterns =
    [
      .. def["entityBehaviors"]!.Single(b =>
        (string?)b["name"] == "ExRightClickConstructable"
      )["properties"]!["stages"]!
        .SelectMany(st => st["addElements"] ?? new JArray())
        .Select(e => (string)e! + "/*"),
    ];
    JObject shape = JObject.Parse(
      File.ReadAllText(
        Path.Combine(
          RepoPaths.Assets("iiex"),
          "shapes",
          "forming",
          shapeFile + ".json"
        )
      )
    );
    var paths = new List<string>();
    void Walk(IEnumerable<JToken> elements, string prefix) {
      foreach (JToken element in elements) {
        string path = prefix + (string)element["name"]!;
        paths.Add(path);
        Walk(element["children"] ?? new JArray(), path + "/");
      }
    }
    Walk(shape["elements"]!, "");

    foreach (string group in hidden) {
      Assert.Contains(group, paths);
      foreach (
        string path in paths.Where(p => p == group || p.StartsWith(group + "/"))
      )
        Assert.False(
          ExShapeElements.Matches(path, patterns),
          $"{path} is drawn by a stage"
        );
    }
  }

  // Fails when a machine with no construction draws the whole shape, hidden groups and all, instead of the
  // block's own selective elements with the shown groups added.
  [Fact]
  public void A_machine_with_no_construction_composes_from_its_own_selective_elements() {
    Rig rig = BoltRig(BoltBlank, 1);
    rig.Bench.Block.Shape = new CompositeShape {
      SelectiveElements = ["Head/*"],
    };
    rig.Bench.TryPress(Stack(rig.World, BoltBlank));

    Assert.Equal(
      new[]
      {
        "Head/*",
        "PieceInWork/BlankHead/*",
        "PieceInWork/BlankShank/*",
        "PieceInWork/Nut/*",
        "PieceInWork/Waiting1/*",
        "PieceInWork/Waiting2/*",
        "PieceInWork/Waiting3/*",
      },
      rig.Bench.ComposeBin(null)
    );
  }

  // Fails when the bench draws both lip halves of its port with the main shafts registered, instead of the half its
  // world face picks.
  [Fact]
  public void A_placed_bench_draws_the_lip_half_its_port_picks() {
    var (world, bench, _) = Bench(BlockFastenerBench.BoltCutter, "s");
    world.RegisterClasses(
      typeof(IronIndustryExpandedModSystem).Assembly,
      typeof(ExpandedLib.Blocks.BEBehaviorClipActions).Assembly
    );
    foreach (ExBlockDef def in BlockCastIronShaft.Definitions("iiex"))
      foreach (DefinitionCodes.Registered variant in DefinitionCodes.Expand(def))
        world.DefineBlock(def, variant);
    bench.Block.Shape = new CompositeShape {
      SelectiveElements = PortLips.Staged(
        DefinitionStages.Elements(BoltCutterDef(), "spindles")
      ),
    };

    string[] shown = UndrawnLips.Shown(
      bench.Block,
      world.World,
      bench.ComposeBin(null)
    )!;

    Assert.Contains("PortShaft/CouplingSLipN/*", shown);
    Assert.DoesNotContain("PortShaft/CouplingSLipS/*", shown);
  }

  #endregion

  #region The riveter's drawing

  private const string SmallSquare = "iiex:smallsquare";

  private static JObject RiveterJson() =>
    DefinitionLayouts.Resolved(
      BlockFastenerBench
        .Definitions("iiex")
        .Single(d =>
          d.VariantGroups.Single(g => g.Name == "type").States[0]
          == BlockFastenerBench.Riveter
        )
    );

  private static JToken RiveterCell(string control) =>
    RiveterJson()["attributes"]!["fillerOffsets"]!.Single(f =>
      f["controls"] is JArray c && c.Any(x => (string)x["id"]! == control)
    );

  /// <summary>The cell a stack is fed at is the cell the bed control is homed in.</summary>
  // Fails when the interaction cell is any cell but the one holding the bed control, as the principal.
  [Fact]
  public void Riveter_working_face_is_the_bed_control_home() {
    JToken home = RiveterCell("bed");
    BlockFastenerBench block = (BlockFastenerBench)
      TestBlocks.Configure(
        new BlockFastenerBench {
          Attributes = ShippedAttributes.Bench(BlockFastenerBench.Riveter),
        },
        "iiex:forming-riveter-w",
        1,
        ("type", BlockFastenerBench.Riveter),
        ("orientation", "w")
      );
    var origin = new BlockPos(0, 1, 0);
    BlockPos face = block.FaceCell(origin);

    Assert.Equal(
      ((int)home["x"]!, (int)home["y"]!, (int)home["z"]!),
      (face.X - origin.X, face.Y - origin.Y, face.Z - origin.Z)
    );
  }

  /// <summary>Every control the plan lists has a box somewhere: the moving parts carry no box of their own per
  /// element.</summary>
  // Fails when a listed control has no box, or a box carries an id the plan does not list.
  [Theory]
  [InlineData("nail", "operator,bin")]
  [InlineData("bolt", "operator,bed,bin")]
  [InlineData("rivet", "operator,bed,bin,frame")]
  public void Every_listed_control_has_a_box(string bench, string ids) {
    JObject json = bench switch {
      "nail" => NailCutterJson(),
      "bolt" => BoltCutterJson(),
      _ => RiveterJson(),
    };
    List<JToken> cells = [.. json["attributes"]!["fillerOffsets"]!];
    if (json["attributes"]!["principalCell"] is JToken principal)
      cells.Add(principal);
    string[] boxed =
    [
      .. cells
        .SelectMany(c => c["controls"] as IEnumerable<JToken> ?? [])
        .Select(c => (string)c["id"]!),
    ];

    Assert.Equal(ids.Split(',').Order(), boxed.Distinct().Order());
  }

  /// <summary>The bin is boxed apart from the bed on the cell they share: its own control box that is not the
  /// bed's, and a selection box of its own.</summary>
  // Fails when the bin's box is merged into the bed's or has no selection box of its own.
  [Fact]
  public void Riveter_bin_is_its_own_selection_box() {
    JToken cell = RiveterCell(BlockFastenerBench.BinControl);
    JToken[] controls = [.. cell["controls"]!];
    float[] bin = Box(
      controls.Single(c => (string)c["id"]! == BlockFastenerBench.BinControl)[
        "box"
      ]!
    );
    float[] bedBox = Box(
      controls.First(c => (string)c["id"]! == "bed")["box"]!
    );

    Assert.NotEqual(bin, bedBox);
    Assert.Contains(cell["selectionBoxes"]!, b => Box(b).SequenceEqual(bin));
  }

  /// <summary>The runtime shape carries both pieces in work and both heaps with their levels, and the block's
  /// selective elements leave them undrawn.</summary>
  // Fails when a hidden group is missing from the converted shape or is matched by a selective element.
  [Fact]
  public void Riveter_piece_and_heap_groups_are_in_the_runtime_shape() =>
    HiddenGroupsHold(
      "riveter",
      RiveterJson(),
      "*-w",
      ["Tray/Back", "Tray/Front", "Tray/SideW", "Tray/SideE", "Tray/Floor"],
      "PieceInWork",
      "PieceSquare",
      "DieRivet",
      "DieBolt",
      "Tray/Blanks",
      "Tray/Rivets",
      "Tray/Blanks/BinLow",
      "Tray/Blanks/BinMid",
      "Tray/Blanks/BinFull",
      "Tray/Rivets/BinLow",
      "Tray/Rivets/BinMid",
      "Tray/Rivets/BinFull"
    );

  private static Rig RiveterRig(System.Func<TestWorld, ItemStack> die) {
    var (world, bench, pos) = Bench(BlockFastenerBench.Riveter);
    foreach (string code in new[] { SmallSquare, BoltBlank })
      world.RegisterItem(code);
    Turning(world, pos);
    bench.TryFitDie(die(world), out _);
    return new Rig(world, bench, pos, world.Player());
  }

  /// <summary>The heading rod shows as the piece in work and the rivets as the heap in the bin.</summary>
  // Fails when the riveter shows no piece for the rivet job or fills the blanks' heap for rivets.
  [Fact]
  public void The_riveter_shows_a_rivet_job_and_its_heap_of_rivets() {
    Rig rig = RiveterRig(RivetDie);

    rig.Bench.TryPress(Stack(rig.World, HeadingRod));
    Assert.Equal(new[] { "PieceInWork/*" }, rig.Bench.ShownGroups);

    Advance(rig.Bench, 9f);
    Assert.Equal(new[] { "Tray/Rivets/BinLow/*" }, rig.Bench.ShownGroups);
  }

  /// <summary>The small square shows as its own piece and the blanks as a heap of their own.</summary>
  // Fails when the bolt die's piece is drawn as the heading rod or its product heaped as rivets.
  [Fact]
  public void The_riveter_shows_a_small_square_job_and_its_heap_of_blanks() {
    Rig rig = RiveterRig(world =>
      Die(world, BlockFastenerBench.Riveter, SmallSquare, BoltBlank, count: 1)
    );

    rig.Bench.TryPress(Stack(rig.World, SmallSquare));
    Assert.Equal(new[] { "PieceSquare/Square" }, rig.Bench.ShownGroups);

    Advance(rig.Bench, 2.5f);
    Assert.Equal(new[] { "Tray/Blanks/BinLow/*" }, rig.Bench.ShownGroups);
  }

  private static ItemStack SquareDie(TestWorld world) =>
    Die(
      world,
      BlockFastenerBench.Riveter,
      SmallSquare,
      BoltBlank,
      count: 1,
      strokes: BenchDieItemDefinitions.BoltStrokes
    );

  // Fails when a stop resets the pieces counted or the square's strokes done (mutant: the stalled branch zeroes
  // _binPieces and _strokesDone).
  [Fact]
  public void A_stop_keeps_the_pieces_counted_and_the_strokes_done() {
    Rig rig = RiveterRig(SquareDie);
    rig.Bench.TryPress(Stack(rig.World, SmallSquare));
    AdvanceUntilPieces(rig.Bench, 2);

    Stopped(rig.World, rig.Pos);
    Advance(rig.Bench, 2f);

    Assert.Equal(2, rig.Bench.BinPieces);
    Assert.Equal(2, StrokesDone(rig.Bench));
    Assert.NotNull(rig.Bench.PieceInWork);
  }

  // Fails when a bolt-die square makes other than four blanks in four strokes, or hands the bundle before the
  // fourth (mutant: the pile is the strokes of two squares).
  [Fact]
  public void A_square_makes_four_blanks_and_hands_one_bundle() {
    Rig rig = RiveterRig(SquareDie);
    rig.Bench.TryPress(Stack(rig.World, SmallSquare));

    AdvanceUntilPieces(rig.Bench, 3);
    Assert.Equal(3, rig.Bench.BinPieces);
    Assert.Null(rig.Bench.Bin);
    Advance(rig.Bench, 9f);

    Assert.Equal(1, rig.Bench.Bin!.StackSize);
    Assert.Equal(BoltBlank, rig.Bench.Bin.Collectible.Code.ToString());
    Assert.Equal(0, rig.Bench.BinPieces);
    Assert.Null(rig.Bench.PieceInWork);
  }

  // Fails when the wrench returns a part-used square without its strokes done (mutant: CarryProgress writes no
  // attribute).
  [Fact]
  public void The_wrench_returns_a_part_used_square_with_its_strokes_done() {
    Rig rig = RiveterRig(SquareDie);
    rig.Bench.TryPress(Stack(rig.World, SmallSquare));
    AdvanceUntilPieces(rig.Bench, 2);

    ItemStack? freed = rig.Bench.ReleaseStuckBlank();

    Assert.Equal(SmallSquare, freed!.Collectible.Code.ToString());
    Assert.Equal(
      2,
      freed.Attributes.GetInt(BlockEntityFastenerBench.StrokesDoneKey)
    );
    Assert.Null(rig.Bench.PieceInWork);
  }

  // Fails when the square is drawn at a length other than its strokes left (mutant: the index is fixed at 0).
  [Theory]
  [InlineData(1, "PieceSquare/Square3")]
  [InlineData(2, "PieceSquare/Square2")]
  [InlineData(3, "PieceSquare/Square1")]
  public void The_square_is_drawn_a_quarter_shorter_a_stroke(
    int done,
    string group
  ) {
    Rig rig = RiveterRig(SquareDie);
    rig.Bench.TryPress(Stack(rig.World, SmallSquare));
    AdvanceUntilPieces(rig.Bench, done);

    Assert.Equal([group], rig.Bench.ShownGroups);
  }

  /// <summary>A bin that holds one kind refuses the other kind's job until it is emptied.</summary>
  // Fails when a job whose product differs from the bin's contents is taken.
  [Fact]
  public void The_riveter_bin_holds_one_kind() {
    Rig rig = RiveterRig(RivetDie);
    PressRods(rig.World, rig.Bench);
    Advance(rig.Bench, 9f);
    Assert.True(
      rig.Bench.TryFitDie(
        Die(
          rig.World,
          BlockFastenerBench.Riveter,
          SmallSquare,
          BoltBlank,
          count: 1
        ),
        out _
      )
    );

    Assert.Equal(
      BenchVerdict.BinFull,
      rig.Bench.TryPress(Stack(rig.World, SmallSquare)).Verdict
    );
  }

  #endregion

  #region Foreign tools

  // Fails when a shipped tool stops drawing these groups, or is drawn a second time from its item.
  [Theory]
  [InlineData(
    BlockFastenerBench.NailCutter,
    "iiex:nailcutters",
    "MachineCasing/Cube29/Cube78/BedKnife/*,CutterGroup/Cutter/CutterBlade/*,CutterGroup/Cutter/CutterEdge/*"
  )]
  [InlineData(BlockFastenerBench.Riveter, "iiex:die-rivet", "DieRivet/*")]
  [InlineData(BlockFastenerBench.Riveter, "iiex:die-bolt", "DieBolt/*")]
  [InlineData(
    BlockFastenerBench.BoltCutter,
    "iiex:threaddie-iron",
    "ThreadDie/*,ThreadTap/*"
  )]
  [InlineData(
    BlockFastenerBench.BoltCutter,
    "iiex:threaddie-meteoriciron",
    "ThreadDie/*,ThreadTap/*"
  )]
  [InlineData(
    BlockFastenerBench.BoltCutter,
    "iiex:threaddie-steel",
    "ThreadDie/*,ThreadTap/*"
  )]
  public void A_shipped_die_draws_its_own_groups(
    string type,
    string die,
    string groups
  ) {
    var (world, bench, _) = Bench(type);

    Assert.True(bench.TryFitDie(new ItemStack(world.RegisterItem(die)), out _));

    Assert.Equal(groups.Split(','), bench.ShownGroups);
    Assert.Empty(bench.Seated);
  }

  private static Item Drawable(TestWorld world, string code, string shape) {
    Item item = world.RegisterItem(code);
    item.Shape = new CompositeShape { Base = new AssetLocation(shape) };
    return item;
  }

  // A fixture die of another mod with one job over a stock of its own, both drawable from a shipped item shape.
  private static (ItemStack Die, ItemStack Stock) Foreign(
    TestWorld world,
    string machine
  ) {
    Item die = Drawable(world, "test:die", "iiex:item/rivetdie");
    Item stock = Drawable(world, "test:blank", "iiex:item/nailcutters");
    BenchJobs.Add(
      BenchJobs.Of(world),
      "test:die",
      machine,
      "test:blank",
      Rivet,
      strokes: 2
    );
    return (new ItemStack(die), new ItemStack(stock));
  }

  private static Vec3f Middle(MeshData mesh) {
    (Vec3f min, Vec3f max) = BenchItemMesher.Bounds(mesh);
    return new Vec3f(
      (min.X + max.X) / 2f,
      (min.Y + max.Y) / 2f,
      (min.Z + max.Z) / 2f
    );
  }

  private static void AssertAt(Vec3f expected, MeshData mesh) {
    Vec3f at = Middle(mesh);
    Assert.Equal(expected.X, at.X, 3);
    Assert.Equal(expected.Y, at.Y, 3);
    Assert.Equal(expected.Z, at.Z, 3);
  }

  // Fails when a tool or a piece the shape does not draw is left out of the chunk mesh, stands off its seat, or
  // does not turn with the block. The seats are the machine files', in voxels.
  [Theory]
  [InlineData(BlockFastenerBench.NailCutter, 0, 8, 20.35, 3.68, 8, 19.6, 10.68)]
  [InlineData(BlockFastenerBench.Riveter, 0, -7.73, 14.5, 8, -8, 13.54, 8)]
  [InlineData(BlockFastenerBench.Riveter, 90, -7.73, 14.5, 8, -8, 13.54, 8)]
  [InlineData(
    BlockFastenerBench.BoltCutter,
    180,
    7.5,
    16.07,
    -5.95,
    8,
    16.07,
    -12.18
  )]
  public void A_foreign_die_and_its_piece_are_drawn_at_the_seats(
    string type,
    int turn,
    double toolX,
    double toolY,
    double toolZ,
    double pieceX,
    double pieceY,
    double pieceZ
  ) {
    var (world, bench, pos) = Bench(type);
    world.ClientTesselates = true;
    bench.Block.Shape = new CompositeShape {
      Base = new AssetLocation("iiex:forming/" + type),
      rotateY = turn,
    };
    var (die, stock) = Foreign(world, type);
    Turning(world, pos);
    ClientTwin twin = ClientTwin.Stand(world, bench)[0];
    var drawn = (BlockEntityFastenerBench)twin.Twin;
    BenchJobs.Bind(world, drawn);

    Assert.True(bench.TryFitDie(die, out _));
    Assert.True(bench.TryPress(stock).Accepted);
    twin.Sync();
    var pool = new RecordingMeshPool();
    drawn.OnTesselation(pool, world.ClientApi.Tesselator);

    Assert.DoesNotContain(
      drawn.ShownGroups,
      g => g.StartsWith("Die") || g.StartsWith("Piece")
    );
    // The still body, then the two seated meshes.
    Assert.Equal(3, pool.Meshes.Count);
    // The block's quarter turns, about the middle of its cell.
    Vec3f Turned(double x, double y, double z) {
      float u = (float)x / 16f,
        v = (float)z / 16f;
      (float tx, float tz) = turn switch {
        90 => (v, 1f - u),
        180 => (1f - u, 1f - v),
        _ => (u, v),
      };
      return new Vec3f(tx, (float)y / 16f, tz);
    }
    AssertAt(Turned(toolX, toolY, toolZ), pool.Meshes[1].Mesh);
    AssertAt(Turned(pieceX, pieceY, pieceZ), pool.Meshes[2].Mesh);
  }

  // Fails when the seated piece is meshed cold (mutant: SeatedMesh given 0 for the blank), or the die takes its heat.
  [Fact]
  public void A_hot_foreign_piece_is_drawn_glowing_at_its_seat() {
    const string type = BlockFastenerBench.Riveter;
    var (world, bench, pos) = Bench(type);
    world.ClientTesselates = true;
    bench.Block.Shape = new CompositeShape {
      Base = new AssetLocation("iiex:forming/" + type),
    };
    var (die, stock) = Foreign(world, type);
    stock.Collectible.SetTemperature(world.World, stock, 900f);
    Turning(world, pos);
    ClientTwin twin = ClientTwin.Stand(world, bench)[0];
    var drawn = (BlockEntityFastenerBench)twin.Twin;
    BenchJobs.Bind(world, drawn);

    Assert.True(bench.TryFitDie(die, out _));
    Assert.True(bench.TryPress(stock).Accepted);
    twin.Sync();
    ((IRenderer)drawn).OnRenderFrame(1f / 60f, EnumRenderStage.Before);
    var pool = new RecordingMeshPool();
    drawn.OnTesselation(pool, world.ClientApi.Tesselator);

    int[] Glows(MeshData mesh) =>
      [
        .. mesh
          .Flags.Take(mesh.VerticesCount)
          .Select(f => f & VertexFlags.GlowLevelBitMask)
          .Distinct(),
      ];
    Assert.Equal([0], Glows(pool.Meshes[1].Mesh));
    Assert.Equal(
      [HeatGlow.Vertex(HeatGlow.BandTemp(HeatGlow.Band(900f)))],
      Glows(pool.Meshes[2].Mesh)
    );
  }

  // Fails when the foreign fit leaves the redraw key as it was: the chunk then keeps the empty seat.
  [Fact]
  public void Fitting_a_foreign_die_redraws_the_bench() {
    var (world, bench, _) = Bench(BlockFastenerBench.Riveter);
    var (die, _) = Foreign(world, BlockFastenerBench.Riveter);
    ClientTwin twin = ClientTwin.Stand(world, bench)[0];
    BenchJobs.Bind(world, (BlockEntityFastenerBench)twin.Twin);
    IBlockAccessor client = world.ClientApi.World.BlockAccessor;
    client.ClearReceivedCalls();

    Assert.True(bench.TryFitDie(die, out _));
    Assert.True(twin.Sync());

    Assert.Contains(
      client.ReceivedCalls(),
      c => c.GetMethodInfo().Name == nameof(IBlockAccessor.MarkBlockDirty)
    );
  }

  // Fails when a die without drawn groups over our own stock draws that stock from its item instead of the shape.
  [Fact]
  public void A_die_without_groups_over_a_drawn_stock_keeps_the_shapes_piece() {
    Rig rig = RiveterRig(RivetDie);

    rig.Bench.TryPress(Stack(rig.World, HeadingRod));

    Assert.Equal(["PieceInWork/*"], rig.Bench.ShownGroups);
    Assert.Equal([-7.73f], rig.Bench.Seated.Select(s => s.Seat.Origin![0]));
  }

  // Fails when the groups are found by the code's path alone: a die of another mod named as ours then draws ours.
  [Fact]
  public void A_die_of_another_mod_named_as_ours_is_drawn_from_its_item() =>
    Assert.Empty(
      BlockFastenerBench.GroupsOf(new AssetLocation("test:die-rivet"))
    );

  #endregion

  #region Drawn paths

  private sealed class DrawnList(string shape, string[] paths) : IExDef {
    public AssetLocation Location { get; } =
      new("iiex", "blocktypes/forming/drawn");

    public JToken ToJson() =>
      new JObject {
        ["shape"] = new JObject {
          ["base"] = $"iiex:forming/{shape}",
          ["selectiveElements"] = new JArray(paths),
        },
      };
  }

  private static ItemStack TrayOf(TestWorld world, string code, int level) {
    ItemStack tray = Stack(world, code);
    int max = System.Math.Max(1, tray.Collectible.MaxStackSize);
    tray.StackSize = level switch {
      1 => 1,
      2 => max / 2,
      _ => max,
    };
    return tray;
  }

  private static void ShowsOnlyLeavesAndSubtrees(
    string shape,
    BlockEntityFastenerBench bench
  ) {
    string[] asked = bench.ComposeBin([])!;
    Assert.Equal(asked.Distinct().Count(), asked.Length);
    Assert.Empty(
      SelectiveElements
        .Check(
          [new DrawnList(shape, [.. asked])],
          "iiex",
          Path.Combine(RepoPaths.Assets("iiex"), "shapes")
        )
        .Findings
    );
  }

  // Fails when a path the bolt cutter hands the animator is a group drawn without its children or names no element
  // (mutant: the blank's head or shank asked as the bare group).
  [Fact]
  public void The_bolt_cutter_asks_only_for_leaves_and_subtrees_in_every_state() {
    for (int done = 0; done <= 3; done++)
      for (int level = 0; level <= 3; level++) {
        Rig rig = BoltRig(BoltBlank, 1);
        rig.Bench.TryFitDie(
          Die(
            rig.World,
            BlockFastenerBench.BoltCutter,
            BoltBlank,
            Bolt,
            count: 1,
            strokes: 4
          ),
          out _
        );
        Assert.True(rig.Bench.TryPress(Stack(rig.World, BoltBlank)).Accepted);
        ReflectionHelpers.SetField(rig.Bench, "_strokesDone", done);
        ReflectionHelpers.SetField(
          rig.Bench,
          "_tray",
          level == 0 ? null : TrayOf(rig.World, Bolt, level)
        );

        Assert.Equal(level, rig.Bench.BinLevel);
        ShowsOnlyLeavesAndSubtrees("boltcutter", rig.Bench);
      }
  }

  // Fails when a path the nail cutter hands the animator is a bare group or names no element (mutant: a plate length
  // or the tray's box asked by another name).
  [Fact]
  public void The_nail_cutter_asks_only_for_leaves_and_subtrees_in_every_state() {
    for (int done = 0; done <= 3; done++)
      for (int level = 0; level <= 3; level++) {
        var (world, bench, pos) = Bench();
        Turning(world, pos);
        bench.TryFitDie(ShippedNailDie(world), out _);
        Assert.True(bench.TryPress(Stack(world, NailPlate)).Accepted);
        ReflectionHelpers.SetField(bench, "_strokesDone", done);
        ReflectionHelpers.SetField(
          bench,
          "_tray",
          level == 0 ? null : TrayOf(world, Nails, level)
        );

        Assert.Equal(level, bench.BinLevel);
        ShowsOnlyLeavesAndSubtrees("nailcutter", bench);
      }
  }

  // Fails when a path the riveter hands the animator is a bare group or names no element (mutant: a square length or
  // the blanks' or rivets' heap asked by another name).
  [Theory]
  [InlineData(true, SmallSquare, BoltBlank)]
  [InlineData(true, SmallSquare, Rivet)]
  [InlineData(false, HeadingRod, BoltBlank)]
  [InlineData(false, HeadingRod, Rivet)]
  public void The_riveter_asks_only_for_leaves_and_subtrees_in_every_state(
    bool square,
    string blank,
    string product
  ) {
    for (int done = 0; done <= 3; done++)
      for (int level = 0; level <= 3; level++) {
        Rig rig = RiveterRig(square ? SquareDie : RivetDie);
        Assert.True(rig.Bench.TryPress(Stack(rig.World, blank)).Accepted);
        ReflectionHelpers.SetField(rig.Bench, "_strokesDone", done);
        ReflectionHelpers.SetField(
          rig.Bench,
          "_tray",
          level == 0 ? null : TrayOf(rig.World, product, level)
        );

        Assert.Equal(level, rig.Bench.BinLevel);
        ShowsOnlyLeavesAndSubtrees("riveter", rig.Bench);
      }
  }

  #endregion

  #region Construction

  private sealed class LoadedRcc(BlockEntity be) : ExRightClickConstructable(be) {
    public override void Initialize(ICoreAPI api, JsonObject properties) { }
  }

  // The bench's construction with `completed` as its last paid stage; the last stage is a finished machine.
  private static void Stage(BlockEntityFastenerBench bench, int completed) {
    var rcc = new LoadedRcc(bench);
    ExBlockDef def = BlockFastenerBench
      .Definitions("iiex")
      .Single(d =>
        d.VariantGroups.Single(g => g.Name == "type").States[0]
        == bench.MachineKey
      );
    ReflectionHelpers.SetField(
      rcc,
      "rcc",
      new ExRightClickConstruction {
        Stages =
        [
          .. DefinitionStages
            .Of(def)
            .Select(s => new ExConstructionStage { Name = (string)s["name"]! }),
        ],
        CurrentCompletedStage = completed,
      }
    );
    bench.Behaviors.RemoveAll(b => b is ExRightClickConstructable);
    bench.Behaviors.Add(rcc);
  }

  // Fails when a machine short of its last stage takes a die or a plate, shows a feed that would go on, or draws
  // standing load off the run, or when the finished one stops doing so.
  [Fact]
  public void Nail_machine_cuts_only_when_built() {
    var (world, bench, pos) = Bench();
    Turning(world, pos);
    Stage(bench, 1);

    Assert.False(bench.IsConstructed);
    Assert.False(bench.TryFitDie(NailDie(world), out _));
    Assert.False(bench.HasDie);
    Assert.False(bench.CanFeed(Stack(world, NailPlate)));
    Assert.Equal(
      BenchVerdict.NoJob,
      bench.TryPress(Stack(world, NailPlate)).Verdict
    );
    Assert.Null(bench.PieceInWork);
    Assert.Equal(0f, bench.StandingNm);

    Stage(bench, 2);

    Assert.True(bench.IsConstructed);
    Assert.True(bench.TryFitDie(NailDie(world), out _));
    Assert.True(bench.CanFeed(Stack(world, NailPlate)));
    Assert.Equal(
      BenchVerdict.Ok,
      bench.TryPress(Stack(world, NailPlate)).Verdict
    );
    Assert.Equal(IiexValues.BenchStandingNm, bench.StandingNm);
  }

  // Fails when the die line is printed before the bench is built, or goes missing on a built bench with no die.
  [Fact]
  public void The_die_line_waits_for_a_built_bench() {
    var (_, bench, _) = Bench();
    Stage(bench, 1);

    Assert.False(bench.IsConstructed);
    Assert.DoesNotContain("bench-die-none", Info(bench));

    Stage(bench, 2);

    Assert.True(bench.IsConstructed);
    Assert.Contains("bench-die-none", Info(bench));
  }

  // Fails when a bolt cutter short of its last stage takes a die or a blank, shows a feed that would go on, or draws
  // standing load off the run, or when the finished one stops doing so.
  [Fact]
  public void Bolt_cutter_threads_only_when_built() {
    Rig rig = BoltRig(BoltBlank, 1);
    BlockEntityFastenerBench bench = rig.Bench;
    Stage(bench, 2);

    Assert.False(bench.IsConstructed);
    Assert.False(bench.CanFeed(Stack(rig.World, BoltBlank)));
    Assert.Equal(
      BenchVerdict.NoJob,
      bench.TryPress(Stack(rig.World, BoltBlank)).Verdict
    );
    Assert.Null(bench.PieceInWork);
    Assert.Equal(0f, bench.StandingNm);
    Assert.False(bench.TryFitDie(BoltDie(rig.World), out _));

    Stage(bench, 3);

    Assert.True(bench.IsConstructed);
    Assert.True(bench.CanFeed(Stack(rig.World, BoltBlank)));
    Assert.Equal(
      BenchVerdict.Ok,
      bench.TryPress(Stack(rig.World, BoltBlank)).Verdict
    );
    Assert.Equal(IiexValues.BenchStandingNm, bench.StandingNm);
  }

  // Fails when a riveter short of its last stage takes a die or a blank, shows a feed that would go on, or draws
  // standing load off the run, or when the finished one stops doing so.
  [Fact]
  public void Riveter_heads_only_when_built() {
    Rig rig = RiveterRig(RivetDie);
    BlockEntityFastenerBench bench = rig.Bench;
    bench.TryFitDie(null, out _);
    Stage(bench, 1);

    Assert.False(bench.IsConstructed);
    Assert.False(bench.CanFeed(Stack(rig.World, HeadingRod)));
    Assert.Equal(
      BenchVerdict.NoJob,
      bench.TryPress(Stack(rig.World, HeadingRod)).Verdict
    );
    Assert.Null(bench.PieceInWork);
    Assert.Equal(0f, bench.StandingNm);
    Assert.False(bench.TryFitDie(RivetDie(rig.World), out _));

    Stage(bench, 2);

    Assert.True(bench.IsConstructed);
    Assert.True(bench.TryFitDie(RivetDie(rig.World), out _));
    Assert.True(bench.CanFeed(Stack(rig.World, HeadingRod)));
    Assert.Equal(
      BenchVerdict.Ok,
      bench.TryPress(Stack(rig.World, HeadingRod)).Verdict
    );
    Assert.Equal(IiexValues.BenchStandingNm, bench.StandingNm);
  }

  // Fails when breaking a bolt cutter mid-job loses the bolts in its bin or the blank under the press, or returns
  // the die as new instead of worn.
  [Fact]
  public void Break_mid_job_returns_bin_piece_and_worn_die() {
    var (world, bench, pos) = Bench(BlockFastenerBench.BoltCutter, "s");
    foreach (string code in new[] { BoltBlank, Bolt })
      world.RegisterItem(code);
    Turning(world, pos);
    bench.TryFitDie(
      Die(
        world,
        BlockFastenerBench.BoltCutter,
        BoltBlank,
        Bolt,
        count: 1,
        durability: 10
      ),
      out _
    );
    bench.TryPress(Stack(world, BoltBlank));
    Advance(bench, 2.5f);
    bench.TryPress(Stack(world, BoltBlank));
    world.Drops.Clear();

    bench.OnBlockBroken();

    Assert.Equal(3, world.Drops.Count);
    Assert.Contains(world.Drops, d => d.Collectible.Code.ToString() == Bolt);
    Assert.Contains(
      world.Drops,
      d => d.Collectible.Code.ToString() == BoltBlank
    );
    ItemStack die = Assert.Single(
      world.Drops,
      d => d.Collectible.Code.Path.StartsWith("die-")
    );
    Assert.Equal(9, die.Collectible.GetRemainingDurability(die));
  }

  #endregion

  #region Help and status

  internal static Rig Idle(
    string type,
    string orientation,
    System.Func<TestWorld, ItemStack>? die = null
  ) {
    var (world, bench, pos) = Bench(type, orientation);
    foreach (string code in new[] { SmallSquare, BoltBlank, Bolt })
      world.RegisterItem(code);
    foreach (string code in BenchJobs.DieCodes(type))
      world.RegisterItem(code);
    Turning(world, pos);
    if (die != null)
      bench.TryFitDie(die(world), out _);
    return new Rig(world, bench, pos, world.Player());
  }

  private static string[] HelpAt(Rig rig, string box, BlockPos? cell = null) =>
    [
      .. rig
        .Block.GetFillerInteractionHelp(
          rig.World.World,
          new BlockSelection
          {
            Position = rig.Pos.Copy(),
            SelectionBoxId = box,
          },
          rig.Player.Player,
          cell ?? rig.Pos
        )
        .Select(h => h.ActionLangCode),
    ];

  private static WorldInteraction[] HelpLines(
    Rig rig,
    string box,
    BlockPos cell
  ) =>
    rig.Block.GetFillerInteractionHelp(
      rig.World.World,
      new BlockSelection { Position = rig.Pos.Copy(), SelectionBoxId = box },
      rig.Player.Player,
      cell
    );

  private const string Press = "iiex:bench-help-press";
  private const string FitNail = "iiex:bench-help-fit-nailcutter";
  private const string FitRiveter = "iiex:bench-help-fit-riveter";
  private const string FitBolt = "iiex:bench-help-fit-boltcutter";
  private const string TakeNail = "iiex:bench-help-takedie-nailcutter";
  private const string TakeRiveter = "iiex:bench-help-takedie-riveter";
  private const string TakeBolt = "iiex:bench-help-takedie-boltcutter";
  private const string Free = "iiex:bench-help-free";
  private const string OpenDies = "iiex:bench-help-opendies";
  private const string TakeBin = "iiex:bench-help-takebin";
  private const string Load = "iiex:bench-help-load";

  // Fails when a nail cutter's control with no die fitted offers anything but fitting one, or the fit line does not
  // carry the nail cutters.
  [Fact]
  public void A_nail_cutter_with_no_die_offers_the_die_at_plate_and_die() {
    Rig rig = Idle(BlockFastenerBench.NailCutter, "s");

    WorldInteraction[] fit = HelpLines(rig, "operator", rig.Face);

    Assert.Equal(FitNail, Assert.Single(fit).ActionLangCode);
    Assert.Equal(
      "iiex:nailcutters",
      Assert.Single(fit[0].Itemstacks).Collectible.Code.ToString()
    );
    Assert.Empty(HelpAt(rig, "bin"));
  }

  // Fails when a second look at the fit line resolves the dies again (mutant: DieStacks returns ResolveDieStacks
  // uncached).
  [Fact]
  public void The_fit_lines_dies_are_resolved_once_a_world() {
    Rig rig = Idle(BlockFastenerBench.NailCutter, "s");

    ItemStack[] first = HelpLines(rig, "operator", rig.Face)[0].Itemstacks;
    ItemStack[] second = HelpLines(rig, "operator", rig.Face)[0].Itemstacks;

    Assert.NotEmpty(first);
    Assert.Same(first, second);
  }

  // Fails when the housing box stops taking the plate (mutant: the operator control's alsoIds in the nail cutter's layout are ["die"] alone).
  [Fact]
  public void A_nail_cutter_takes_the_plate_and_the_die_at_its_housing_box() {
    Rig rig = Idle(BlockFastenerBench.NailCutter, "s");

    rig.Player.Hold(NailDie(rig.World));
    ClickAt(rig, "operator");
    Assert.True(rig.Bench.HasDie);

    rig.Player.Hold(Stack(rig.World, NailPlate));
    ClickAt(rig, "operator");
    Assert.NotNull(rig.Bench.PieceInWork);
  }

  // Fails when the plate control off the face cell stops offering the feed, a die at rest still offers fitting at the plate, loses the input stack, shows a wrench line with
  // nothing in the press, or the die control offers no take-back.
  [Fact]
  public void A_nail_cutter_with_a_die_at_rest_offers_feed_and_take_back() {
    Rig rig = Idle(BlockFastenerBench.NailCutter, "s", w => NailDie(w));

    WorldInteraction[] feed = HelpLines(rig, "operator", rig.Face);

    Assert.Equal([Press, TakeNail], feed.Select(h => h.ActionLangCode));
    Assert.Equal(
      NailPlate,
      Assert.Single(feed[0].Itemstacks).Collectible.Code.ToString()
    );
    Assert.Equal([Press, TakeNail], HelpAt(rig, "operator"));
    Assert.DoesNotContain(Free, HelpAt(rig, "bin"));
  }

  // Fails when the wrench line is missing while a piece is stroking, when it keeps the feed and die lines, or when
  // the bin loses its own line beside it.
  [Fact]
  public void A_nail_cutter_stroking_offers_the_wrench_and_no_feed() {
    Rig rig = Idle(BlockFastenerBench.NailCutter, "s", w => NailDie(w));
    rig.Bench.TryPress(Stack(rig.World, NailPlate));

    Assert.True(rig.Bench.IsStroking);
    Assert.Equal([Free], HelpAt(rig, "operator", rig.Face));
    Assert.Equal([Free], HelpAt(rig, "bin"));
  }

  // Fails when a bin holding product offers anything but taking it out.
  [Fact]
  public void A_bin_with_product_offers_to_take_it() {
    Rig rig = Idle(BlockFastenerBench.NailCutter, "s", w => NailDie(w));
    rig.Bench.TryPress(Stack(rig.World, NailPlate));
    Advance(rig.Bench, 1f);

    Assert.Equal([TakeBin], HelpAt(rig, "bin"));
  }

  // Fails when a full bin still offers to feed.
  [Fact]
  public void A_full_bin_offers_no_feed() {
    Rig rig = Idle(
      BlockFastenerBench.NailCutter,
      "s",
      w => StrokeDie(w, strokes: 1, count: 4)
    );
    rig.World.GetItem(new AssetLocation(Nails))!.MaxStackSize = 4;
    rig.Bench.TryPress(Stack(rig.World, NailPlate));
    Advance(rig.Bench, 1f);

    Assert.True(rig.Bench.BinIsFull);
    Assert.Equal([TakeNail], HelpAt(rig, "operator", rig.Face));
  }

  // Fails when a riveter's rod or top die offers the wrong line without a die, with a die, or while a rod is in work, or the
  // feed line is the hold line.
  [Fact]
  public void A_riveter_help_follows_its_die_and_its_rods() {
    Rig rig = Idle(BlockFastenerBench.Riveter, "w");
    Assert.Equal([FitRiveter], HelpAt(rig, "operator", rig.Face));
    Assert.Equal(2, HelpLines(rig, "bed", rig.Pos)[0].Itemstacks.Length);

    rig = Idle(BlockFastenerBench.Riveter, "w", w => RivetDie(w));
    WorldInteraction[] feed = HelpLines(rig, "operator", rig.Face);
    Assert.Equal([Load, TakeRiveter], feed.Select(h => h.ActionLangCode));
    Assert.Equal(1, Assert.Single(feed[0].Itemstacks).StackSize);
    Assert.Equal([FitRiveter, TakeRiveter], HelpAt(rig, "bed"));

    rig.Bench.TryPress(Stack(rig.World, HeadingRod));
    Assert.True(rig.Bench.IsStroking);
    Assert.Equal([Free], HelpAt(rig, "operator", rig.Face));
    Assert.Equal([Free], HelpAt(rig, "operator"));
    Assert.Equal([Free], HelpAt(rig, "bed"));
  }

  // Fails when the bolt cutter's bed or the operator offers the wrong line at rest, with a die or
  // stroking, or the wrench line there says anything but opening the dies.
  [Fact]
  public void A_bolt_cutter_help_follows_its_die_and_its_stroke() {
    Rig rig = Idle(BlockFastenerBench.BoltCutter, "s");
    Assert.Equal([FitBolt], HelpAt(rig, "operator"));
    Assert.Equal(3, HelpLines(rig, "operator", rig.Pos)[0].Itemstacks.Length);

    rig = Idle(BlockFastenerBench.BoltCutter, "s", w => BoltDie(w));
    Assert.Equal([Press, TakeBolt], HelpAt(rig, "operator"));

    rig.Bench.TryPress(Stack(rig.World, BoltBlank));
    Assert.True(rig.Bench.IsStroking);
    Assert.Equal([OpenDies], HelpAt(rig, "operator"));
    Assert.Equal([OpenDies], HelpAt(rig, "bin"));
  }

  // Fails when the bolt cutter's bed offers fitting or taking back the die, with none fitted or one (mutant: the
  // die id is an alsoIds of the bed in the layout and OnDie reads "bed").
  [Fact]
  public void A_bolt_cutter_bed_offers_no_die_line() {
    Rig bare = Idle(BlockFastenerBench.BoltCutter, "s");
    Rig fitted = Idle(BlockFastenerBench.BoltCutter, "s", w => BoltDie(w));

    Assert.Empty(HelpAt(bare, "bed"));
    Assert.Empty(HelpAt(fitted, "bed"));
  }

  // Fails when a box where an empty hand with shift takes the die back does not offer it, on any of the three
  // benches (mutant: the take line is gated on the die's own box).
  [Theory]
  [InlineData(BlockFastenerBench.NailCutter, "s", "operator", TakeNail)]
  [InlineData(BlockFastenerBench.Riveter, "w", "operator", TakeRiveter)]
  [InlineData(BlockFastenerBench.Riveter, "w", "bed", TakeRiveter)]
  [InlineData(BlockFastenerBench.BoltCutter, "s", "operator", TakeBolt)]
  public void The_take_die_line_shows_on_every_box_that_takes_it(
    string type,
    string orientation,
    string box,
    string take
  ) {
    Rig rig = Idle(
      type,
      orientation,
      type switch {
        BlockFastenerBench.NailCutter => w => NailDie(w),
        BlockFastenerBench.Riveter => w => RivetDie(w),
        _ => w => BoltDie(w),
      }
    );

    Assert.Contains(take, HelpAt(rig, box, rig.Face));
    Assert.DoesNotContain(take, HelpAt(rig, "bin"));
  }

  // Fails when the bin's partial count toward the next pile is left off the status, names the wrong product, or
  // reads the wrong pile size (mutant: the Toward line is not appended).
  [Theory]
  [InlineData(BlockFastenerBench.NailCutter, "s", "iiex:bench-toward-nails", 4)]
  [InlineData(BlockFastenerBench.Riveter, "w", "iiex:bench-toward-rivets", 4)]
  [InlineData(BlockFastenerBench.BoltCutter, "s", "iiex:bench-toward-bolts", 4)]
  public void The_status_counts_the_pieces_toward_the_next_pile(
    string type,
    string orientation,
    string key,
    int pile
  ) {
    (string input, string output) = type switch {
      BlockFastenerBench.NailCutter => (NailPlate, Nails),
      BlockFastenerBench.Riveter => (HeadingRod, Rivet),
      _ => (BoltBlank, Bolt),
    };
    Rig rig = Idle(
      type,
      orientation,
      w => Die(w, type, input, output, count: 1, strokes: 4)
    );
    Assert.DoesNotContain("bench-toward", Info(rig.Bench));
    rig.Bench.TryPress(Stack(rig.World, input));
    AdvanceUntilPieces(rig.Bench, 2);
    Assert.Equal(2, rig.Bench.BinPieces);

    Assert.Contains(key, Info(rig.Bench));

    TestLang
      .Service.Received()
      .Get(
        key,
        Arg.Is<object[]>(a =>
          a.Length == 2 && (int)a[0] == 2 && (int)a[1] == pile
        )
      );
  }

  // Fails when the principal's own operator box shows only the rotate line, or loses the control's help.
  [Fact]
  public void The_bolt_cutter_principal_offers_its_controls_help() {
    Rig rig = Idle(BlockFastenerBench.BoltCutter, "s", w => BoltDie(w));

    string[] help =
    [
      .. rig
        .Block.GetPlacedBlockInteractionHelp(
          rig.World.World,
          new BlockSelection
          {
            Position = rig.Pos.Copy(),
            SelectionBoxId = "operator",
          },
          rig.Player.Player
        )
        .Select(h => h.ActionLangCode),
    ];

    Assert.Equal([Press, TakeBolt], help.Take(2));
  }

  // Fails when a wrench on the operator with a bundle in the dies does not hand the bundle back.
  [Fact]
  public void A_wrench_on_the_bolt_cutters_operator_opens_the_dies() {
    Rig rig = Idle(BlockFastenerBench.BoltCutter, "s", w => BoltDie(w));
    rig.Bench.TryPress(Stack(rig.World, BoltBlank));
    Item wrench = rig.World.RegisterItem("game:wrench-iron");
    rig.Player.Hold(new ItemStack(wrench));

    Assert.True(
      rig.Block.OnBlockInteractStart(
        rig.World.World,
        rig.Player.Player,
        new BlockSelection {
          Position = rig.Pos.Copy(),
          SelectionBoxId = "operator",
        }
      )
    );

    Assert.Null(rig.Bench.PieceInWork);
  }

  private static BlockSelection Own(Rig rig, string? box = null) =>
    new() { Position = rig.Pos.Copy(), SelectionBoxId = box };

  // Fails when a finished bench takes a click it has no verb for on its own cell (mutant: the bench rule answers
  // Taken), or the construction swallows it.
  [Fact]
  public void A_built_bench_leaves_a_click_it_has_no_use_for_to_the_held_item() {
    Rig rig = Built(Idle(BlockFastenerBench.BoltCutter, "s"), 3);
    rig.Block.BlockBehaviors =
    [
      new BlockBehaviorBlockEntityInteract(rig.Block),
    ];
    rig.Player.Hold(new ItemStack(rig.World.RegisterItem("game:stick")));

    Assert.False(
      rig.Block.OnBlockInteractStart(
        rig.World.World,
        rig.Player.Player,
        Own(rig)
      )
    );
  }

  // Fails when a sneaked block on the principal's own cell is fed (mutant: the PlacesBlock test dropped), or one on a
  // footprint cell the filler forwards is not (mutant: the ClickedCell test dropped).
  [Theory]
  [InlineData(false, false)]
  [InlineData(true, true)]
  public void A_sneaked_block_is_left_to_its_placing_on_the_own_cell_only(
    bool footprint,
    bool taken
  ) {
    Rig rig = Idle(BlockFastenerBench.BoltCutter, "s", w => BoltDie(w));
    rig.Player.Hold(
      new ItemStack(TestBlocks.Configure(new Block(), "game:rock-granite", 906))
    );
    rig.Player.Player.Entity.Controls.ShiftKey = true;

    Assert.Equal(
      taken,
      rig.Block.Clicks.Run(
        rig.World.World,
        rig.Player.Player,
        Own(rig, "operator"),
        footprint ? rig.Face : null
      )
    );
  }

  private static string StatusOf(Rig rig) => Info(rig.Bench);

  // Fails when a bench with no die prints a line of what it takes, or one of another bench's dies.
  [Theory]
  [InlineData(BlockFastenerBench.NailCutter, "s")]
  [InlineData(BlockFastenerBench.Riveter, "w")]
  [InlineData(BlockFastenerBench.BoltCutter, "s")]
  public void A_bench_with_no_die_prints_no_takes_line(
    string type,
    string orientation
  ) {
    Rig rig = Idle(type, orientation);

    string status = StatusOf(rig);

    Assert.Contains("bench-die-none", status);
    Assert.DoesNotContain("bench-takes", status);
  }

  // Fails when an empty bin offers a take line (mutant: the bin line drops its Bin != null test) or a full bin
  // offers none.
  [Fact]
  public void An_empty_bin_offers_no_take_line_and_a_full_one_does() {
    Rig rig = Idle(BlockFastenerBench.NailCutter, "s", w => NailDie(w));
    Assert.Empty(HelpAt(rig, "bin"));

    rig.Bench.TryPress(Stack(rig.World, NailPlate));
    Advance(rig.Bench, 1f);

    Assert.NotNull(rig.Bench.Bin);
    Assert.Equal([TakeBin], HelpAt(rig, "bin"));
  }

  // Fails when the nail machine and bolt cutter do not say hold, or the heading machine says anything but
  // click.
  [Fact]
  public void The_feed_line_says_hold_for_the_hand_worked_benches_and_click_for_the_heading_machine() {
    Rig nail = Idle(BlockFastenerBench.NailCutter, "s", w => NailDie(w));
    Rig bolt = Idle(BlockFastenerBench.BoltCutter, "s", w => BoltDie(w));
    Rig riveter = Idle(BlockFastenerBench.Riveter, "w", w => RivetDie(w));

    Assert.Equal([Press, TakeNail], HelpAt(nail, "plate"));
    Assert.Equal([Press, TakeBolt], HelpAt(bolt, "operator"));
    Assert.Equal([Load, TakeRiveter], HelpAt(riveter, "rod", riveter.Face));
  }

  // Fails when a fitted die's input line is dropped, leaves out the piece's name, or leaves out the count a job
  // takes.
  [Fact]
  public void A_bench_with_a_die_says_what_it_takes() {
    Rig nail = Idle(BlockFastenerBench.NailCutter, "s", w => NailDie(w));
    Assert.Contains("bench-takes", StatusOf(nail));
    Assert.Equal(
      [Stack(nail.World, NailPlate).GetName()],
      nail.Bench.InputNames()
    );

    Rig riveter = Idle(BlockFastenerBench.Riveter, "w", w => RivetDie(w));
    Assert.Equal(
      [Stack(riveter.World, HeadingRod).GetName()],
      riveter.Bench.InputNames()
    );
    Assert.Equal(1, Assert.Single(riveter.Bench.InputStacks()).StackSize);

    Rig bolt = Idle(BlockFastenerBench.BoltCutter, "s", w => BoltDie(w));
    Assert.Equal(
      [Stack(bolt.World, BoltBlank).GetName()],
      bolt.Bench.InputNames()
    );
  }

  // Fails when a die for another machine says it takes a piece here.
  [Fact]
  public void A_die_for_another_bench_says_it_has_no_job_here() {
    Rig rig = Idle(BlockFastenerBench.Riveter, "w");
    rig.Bench.Inventory[BlockEntityFastenerBench.DieSlot].Itemstack = NailDie(
      rig.World
    );

    string status = StatusOf(rig);

    Assert.Contains("bench-takes-nothing", status);
  }

  // Fails when a bench with a piece in the press still prints what it takes.
  [Fact]
  public void A_piece_in_the_press_holds_back_the_takes_line() {
    Rig rig = Idle(BlockFastenerBench.NailCutter, "s", w => NailDie(w));
    Assert.Contains("bench-takes", StatusOf(rig));

    rig.Bench.TryPress(Stack(rig.World, NailPlate));

    string status = StatusOf(rig);
    Assert.Contains("bench-in-work", status);
    Assert.DoesNotContain("bench-takes", status);
  }

  // Fails when a refusal names another bench's tool or stock: each case feeds a piece with no tool fitted, or a
  // piece the fitted tool has no job for, and reads the key the machine's own line is sent under.
  [Theory]
  [InlineData(
    BlockFastenerBench.NailCutter,
    "s",
    "operator",
    false,
    NailPlate,
    "iiex-bench-nodie-nailcutter"
  )]
  [InlineData(
    BlockFastenerBench.Riveter,
    "w",
    "operator",
    false,
    HeadingRod,
    "iiex-bench-nodie-riveter"
  )]
  [InlineData(
    BlockFastenerBench.BoltCutter,
    "s",
    "operator",
    false,
    BoltBlank,
    "iiex-bench-nodie-boltcutter"
  )]
  [InlineData(
    BlockFastenerBench.NailCutter,
    "s",
    "operator",
    true,
    HeadingRod,
    "iiex-bench-nojob-nailcutter"
  )]
  [InlineData(
    BlockFastenerBench.Riveter,
    "w",
    "operator",
    true,
    NailPlate,
    "iiex-bench-nojob-riveter"
  )]
  [InlineData(
    BlockFastenerBench.BoltCutter,
    "s",
    "operator",
    true,
    NailPlate,
    "iiex-bench-nojob-boltcutter"
  )]
  public void A_refusal_is_sent_under_the_benchs_own_line(
    string type,
    string orientation,
    string box,
    bool fitted,
    string held,
    string expected
  ) {
    System.Func<TestWorld, ItemStack>? die = !fitted
      ? null
      : type switch {
        BlockFastenerBench.NailCutter => w => NailDie(w),
        BlockFastenerBench.Riveter => w => RivetDie(w),
        _ => w => BoltDie(w),
      };
    Rig rig = Idle(type, orientation, die);
    rig.World.RegisterItem(held);
    rig.Player.Hold(Stack(rig.World, held));

    ClickAt(rig, box);

    Assert.Contains(
      rig.Player.ServerPlayer!.ReceivedCalls(),
      c =>
        c.GetMethodInfo().Name == "SendIngameError"
        && (string)c.GetArguments()[0]! == expected
    );
  }

  // Fails when a bench's help or status line is another bench's, or a key that is no bench's is answered instead of
  // refused.
  [Theory]
  [InlineData(BenchDieItemDefinitions.NailMachine)]
  [InlineData(BenchDieItemDefinitions.RivetMachine)]
  [InlineData(BenchDieItemDefinitions.BoltCutterMachine)]
  public void A_bench_line_is_keyed_to_its_machine(string machine) {
    string[] constants =
    [
      BenchLines.Fit(machine),
      BenchLines.TakeBack(machine),
      BenchLines.Fitted(machine),
      BenchLines.None(machine),
    ];
    string[] errors = [BenchLines.NoDie(machine), BenchLines.NoJob(machine)];

    Assert.All(constants, c => Assert.EndsWith("-" + machine, c));
    Assert.All(errors, e => Assert.EndsWith("-" + machine, e));
    Assert.Equal(constants.Length, constants.Distinct().Count());
    Assert.Throws<ArgumentException>(() => BenchLines.Fit("shear"));
    Assert.Throws<ArgumentException>(() => BenchLines.NoJob("shear"));
  }

  #endregion

  #region Hold and stock progress

  // Fails on RefusePartWorked dropped from Feed or moved below the Feeding flag, or the player passed on a step too:
  // the riveter takes a nail machine's plate, starts a feed for it or says so twice for one click.
  [Fact]
  public void A_plate_part_worked_elsewhere_is_refused_at_another_bench() {
    Rig rig = RiveterRig(SquareDie);
    BenchDies.Register(rig.World);
    ShippedNailDie(rig.World);
    rig.Bench.Feeding = false;
    ItemStack plate = Stack(rig.World, NailPlate);
    plate.Attributes.SetInt(BlockEntityFastenerBench.StrokesDoneKey, 2);
    rig.Player.Hold(plate);

    Assert.True(rig.Start());
    Assert.False(rig.Step());

    Assert.False(rig.Bench.Feeding);
    Assert.Null(rig.Bench.PieceInWork);
    Assert.Equal(1, rig.Held);
    Assert.Equal(
      ["iiex-partworked-nailcutter"],
      rig.Player.ServerPlayer!.ReceivedCalls()
        .Where(c => c.GetMethodInfo().Name == "SendIngameError")
        .Select(c => (string)c.GetArguments()[0]!)
    );
  }

  private static Rig PlateRig(int held = 1) =>
    Fed(held, w => StrokeDie(w, strokes: 4));

  private static List<ItemStack> PlatesOf(Rig rig) =>
    [
      .. rig
        .Player.Hotbar.Select(slot => slot.Itemstack)
        .Where(stack => stack?.Collectible.Code.ToString() == NailPlate)
        .Select(stack => stack!),
    ];

  // Fails when a stroke runs on a bench nobody holds (mutant: AdvanceStroke without the Held return).
  [Fact]
  public void An_unheld_bench_keeps_its_stroke_where_it_is() {
    var (world, bench, pos) = Bench();
    Turning(world, pos, speed: 2f, torque: 1f, angle: NailStrikeAngle);
    bench.TryFitDie(StrokeDie(world, strokes: 1), out _);
    bench.TryPress(Stack(world, NailPlate));
    bench.Feeding = false;
    float loaded = bench.Remaining;

    Advance(bench, 2.5f);

    Assert.Equal(loaded, bench.Remaining);
    Assert.Contains("bench-unheld", Info(bench));
    bench.Feeding = true;
    Advance(bench, 2.5f);
    Assert.True(bench.Remaining < loaded);
  }

  // Fails when a held bench on a stopped drive says anything but that it waits for the drive (mutant: the
  // stalled line answers the unheld one).
  [Fact]
  public void A_held_bench_on_a_stopped_drive_says_it_waits_for_the_drive() {
    Rig rig = PlateRig();
    rig.Start();
    Stopped(rig.World, rig.Pos);
    Advance(rig.Bench, 1f);

    string info = Info(rig.Bench);

    Assert.Contains("bench-held-stalled", info);
    Assert.DoesNotContain("bench-unheld", info);
    Assert.DoesNotContain("bench-stroking", info);
  }

  // Fails when the shipped nail cutters job asks for one stroke (mutant: NailCutters drops the strokes argument).
  [Fact]
  public void The_shipped_nail_cutters_need_four_held_strokes_for_one_pile() {
    JObject json = (JObject)
      BenchDieItemDefinitions
        .Definitions("iiex")
        .Single(d => (string?)d.ToJson()["code"] == "nailcutters")
        .ToJson();
    Rig rig = Fed(
      1,
      w => {
        Item item = w.RegisterItem("iiex:nailcutters");
        item.Attributes = new JsonObject(json["attributes"]!);
        return new ItemStack(item);
      }
    );
    Assert.Equal(
      BenchDieItemDefinitions.NailStrokes,
      StrokeJob
        .Of(BenchJobs.Shipped().Find("iiex:nailcutter/nailplate-nails")!)
        .Strokes
    );

    rig.Start();
    int strokes = 0;
    for (int step = 0; step < 400 && Binned(rig.Bench) == 0; step++) {
      int before = rig.Bench.BinPieces;
      Advance(rig.Bench, 0.25f);
      if (rig.Bench.BinPieces != before)
        strokes++;
    }

    Assert.Equal(1, Binned(rig.Bench));
    Assert.Equal(BenchDieItemDefinitions.NailStrokes, strokes);
  }

  // Fails when a plate comes back without the strokes done (mutant: ReleaseStuckBlank clears the mark) or loses
  // the pieces counted (mutant: ReleasePiece zeroes _binPieces).
  [Fact]
  public void A_released_plate_comes_back_with_its_strokes_done() {
    Rig rig = PlateRig();
    rig.Start();
    Advance(rig.Bench, 2f);

    rig.Stop();

    Assert.Null(rig.Bench.PieceInWork);
    Assert.False(rig.Bench.IsStroking);
    ItemStack plate = Assert.Single(PlatesOf(rig));
    Assert.Equal(
      2,
      plate.Attributes.GetInt(BlockEntityFastenerBench.StrokesDoneKey)
    );
    Assert.Equal(2, rig.Bench.BinPieces);
    Assert.Equal(0, Binned(rig.Bench));
  }

  // Fails when a re-fed plate starts again from no strokes (mutant: TryPress sets _strokesDone to 0).
  [Fact]
  public void A_released_plate_re_fed_finishes_in_the_strokes_left() {
    Rig rig = PlateRig();
    rig.Start();
    Advance(rig.Bench, 2f);
    rig.Stop();
    rig.Player.Hold(Assert.Single(PlatesOf(rig)));

    Assert.True(rig.Start());
    Advance(rig.Bench, 1f);
    Assert.Equal(0, Binned(rig.Bench));
    Advance(rig.Bench, 1f);

    Assert.Equal(1, Binned(rig.Bench));
    Assert.Null(rig.Bench.PieceInWork);
    Assert.Equal(0, rig.Bench.BinPieces);
  }

  // Fails when the cut-off stroke counts (mutant: ReleasePiece completes the stroke it abandons).
  [Fact]
  public void The_stroke_cut_off_by_a_release_counts_nothing() {
    Rig rig = PlateRig();
    rig.Start();
    Advance(rig.Bench, 1.25f);

    rig.Stop();

    Assert.Equal(
      1,
      Assert
        .Single(PlatesOf(rig))
        .Attributes.GetInt(BlockEntityFastenerBench.StrokesDoneKey)
    );
    Assert.Equal(1, rig.Bench.BinPieces);
  }

  // Fails when the plate loses its heat on the way back (mutant: ReleasePiece hands over a clone without
  // attributes).
  [Fact]
  public void A_released_plate_keeps_its_temperature() {
    var (world, bench, pos) = Bench();
    Turning(world, pos);
    bench.TryFitDie(StrokeDie(world, strokes: 4), out _);
    TestPlayer player = world.Player();
    ItemStack plate = PieceAt(world, 150f);
    Assert.True(bench.TryPress(plate).Accepted);
    Advance(bench, 1f);
    Assert.NotNull(bench.PieceInWork);

    bench.ReleasePiece(player.Player);

    ItemStack back = Assert
      .Single(
        player.Hotbar,
        slot => slot.Itemstack?.Collectible.Code.ToString() == NailPlate
      )
      .Itemstack!;
    Assert.Equal(150f, back.Collectible.GetTemperature(world.World, back), 1);
  }

  // Fails when the partial count is not saved (mutant: binPieces loses its Persist).
  [Fact]
  public void The_pieces_counted_toward_a_pile_survive_save_and_load() {
    Rig rig = PlateRig();
    rig.Start();
    Advance(rig.Bench, 2f);
    rig.Stop();

    var tree = new TreeAttribute();
    rig.Bench.ToTreeAttributes(tree);
    var (world2, restored, _) = Bench();
    restored.FromTreeAttributes(tree, world2.World);

    Assert.Equal(2, restored.BinPieces);
  }

  // Fails when a break drops the counted pieces as items (mutant: OnBlockBroken spills a stack for _binPieces)
  // or keeps the count, or when the plate in the press leaves without its strokes (mutant: no CarryProgress).
  [Fact]
  public void A_break_loses_the_partial_count_and_returns_the_plate_part_worked() {
    Rig rig = PlateRig();
    rig.Start();
    Advance(rig.Bench, 2f);
    rig.World.Drops.Clear();

    rig.Bench.OnBlockBroken();

    ItemStack plate = Assert.Single(
      rig.World.Drops,
      d => d.Collectible.Code.ToString() == NailPlate
    );
    Assert.Equal(
      2,
      plate.Attributes.GetInt(BlockEntityFastenerBench.StrokesDoneKey)
    );
    Assert.Equal(0, rig.Bench.BinPieces);
  }

  // Fails when the bundle leaves the bolt cutter on a release (mutant: ReleasePiece takes the blank out for
  // every machine) or the cut-off stroke counts (mutant: _binPieces++ before AbandonStroke).
  [Fact]
  public void A_release_at_the_bolt_cutter_keeps_the_bundle_loaded() {
    Rig rig = BoltRig(BoltBlank, 1);
    rig.Bench.TryFitDie(null, out _);
    rig.Bench.TryFitDie(
      Die(
        rig.World,
        BlockFastenerBench.BoltCutter,
        BoltBlank,
        Bolt,
        count: 1,
        strokes: 4
      ),
      out _
    );
    rig.Bench.TryPress(Stack(rig.World, BoltBlank));
    Advance(rig.Bench, 2.5f);

    rig.Bench.ReleasePiece(rig.Player.Player);

    Assert.NotNull(rig.Bench.PieceInWork);
    Assert.False(rig.Bench.IsStroking);
    Assert.Equal(1, rig.Bench.BinPieces);
    Assert.Equal(1, rig.Held);
    Assert.True(rig.Bench.Resume());
    Advance(rig.Bench, 2.25f);
    Assert.Equal(2, rig.Bench.BinPieces);
  }

  // Fails when a loaded bench cannot be taken up again with an empty hand (mutant: the empty-hand hold ends the
  // feed at once, as it did).
  [Fact]
  public void An_empty_hand_on_a_loaded_bench_holds_it_and_works_the_piece() {
    Rig rig = PlateRig();
    rig.Bench.TryPress(Stack(rig.World, NailPlate));
    rig.Bench.Feeding = false;
    rig.Player.Hold(null);
    Advance(rig.Bench, 1f);
    Assert.Equal(0, rig.Bench.BinPieces);

    Assert.True(rig.Start());
    Assert.True(rig.Step());
    Advance(rig.Bench, 1f);

    Assert.True(rig.Bench.Feeding);
    Assert.Equal(1, rig.Bench.BinPieces);
  }

  // Fails when the plate is drawn at a length other than its strokes done (mutant: the index is fixed at 0).
  [Theory]
  [InlineData(0, "PieceInWork/NailPlate")]
  [InlineData(1, "PieceInWork/NailPlate3")]
  [InlineData(2, "PieceInWork/NailPlate2")]
  [InlineData(3, "PieceInWork/NailPlate1")]
  public void The_plate_is_drawn_a_quarter_shorter_a_stroke(
    int done,
    string group
  ) {
    Rig rig = PlateRig();
    rig.Start();
    Advance(rig.Bench, done);

    Assert.Contains(group, rig.Bench.ShownGroups);
  }

  private static BlockEntityFastenerBench Reloaded(
    BlockEntityFastenerBench source,
    string type,
    string orientation,
    out TestWorld world2
  ) {
    var tree = new TreeAttribute();
    source.ToTreeAttributes(tree);
    (world2, BlockEntityFastenerBench restored, _) = Bench(type, orientation);
    restored.Feeding = false;
    restored.FromTreeAttributes(tree, world2.World);
    return restored;
  }

  // Fails when a nail machine reloaded holding a plate with no hold keeps it (mutant: the load branch is dropped),
  // loses its strokes done, or counts the half stroke.
  [Fact]
  public void A_reloaded_nail_machine_ejects_its_plate_with_the_strokes_done() {
    Rig rig = PlateRig();
    rig.Start();
    Advance(rig.Bench, 1.5f);
    int done = rig.Bench.BinPieces;
    Assert.InRange(done, 1, 3);
    rig.Bench.Feeding = false;

    BlockEntityFastenerBench restored = Reloaded(
      rig.Bench,
      BlockFastenerBench.NailCutter,
      "s",
      out TestWorld world2
    );

    Assert.Null(restored.PieceInWork);
    Assert.False(restored.IsStroking);
    ItemStack plate = Assert.Single(
      world2.Drops,
      d => d.Collectible.Code.ToString() == NailPlate
    );
    Assert.Equal(
      done,
      plate.Attributes.GetInt(BlockEntityFastenerBench.StrokesDoneKey)
    );
    Assert.Equal(done, restored.BinPieces);
  }

  // Fails when a reload ejects a bolt cutter's bundle (mutant: the load branch ejects for every hand-worked
  // bench) or resumes the stroke.
  [Fact]
  public void A_reloaded_bolt_cutter_keeps_its_bundle_loaded_and_still() {
    Rig rig = BoltRig(BoltBlank, 1);
    rig.Bench.TryPress(Stack(rig.World, BoltBlank));
    Advance(rig.Bench, 1f);
    rig.Bench.Feeding = false;

    BlockEntityFastenerBench restored = Reloaded(
      rig.Bench,
      BlockFastenerBench.BoltCutter,
      "s",
      out TestWorld world2
    );

    Assert.NotNull(restored.PieceInWork);
    Assert.False(restored.IsStroking);
    Assert.Empty(world2.Drops);
  }

  #endregion

  #region Sounds, glow and the stalled line

  private static int Played(TestWorld world, AssetLocation sound) =>
    world
      .World.ReceivedCalls()
      .Count(c =>
        c.GetMethodInfo().Name == "PlaySoundAt"
        && c.GetArguments()[0] is AssetLocation played
        && played.Equals(sound)
      );

  // Fails when the held feed takes a plate in silence (mutant: the ExSounds.Play call out of TryPress) or sounds a
  // plate the press refuses (mutant: the call moved above the Busy refusal).
  [Fact]
  public void A_plate_taken_sounds_its_pick_up_and_a_refused_one_does_not() {
    var (world, bench, pos) = Bench();
    Turning(world, pos);
    bench.TryFitDie(ShippedNailDie(world), out _);

    Assert.True(bench.TryPress(Stack(world, NailPlate)).Accepted);
    Assert.Equal(1, Played(world, ExSounds.Ingot));
    Assert.False(bench.TryPress(Stack(world, NailPlate)).Accepted);
    Assert.Equal(1, Played(world, ExSounds.Ingot));
  }

  // Fails when the heading blow sounds the shear's knock or a cut sounds the anvil (mutant: the machine test in
  // StrikeSound swapped).
  [Theory]
  [InlineData(BlockFastenerBench.Riveter, "game:sounds/effect/anvilhit")]
  [InlineData(
    BlockFastenerBench.NailCutter,
    "game:sounds/block/heavymetal-hit"
  )]
  [InlineData(
    BlockFastenerBench.BoltCutter,
    "game:sounds/block/heavymetal-hit"
  )]
  public void Each_bench_cuts_with_its_sound(string machine, string sound) =>
    Assert.Equal(
      new AssetLocation(sound),
      BlockEntityFastenerBench.StrikeSound(machine)
    );

  // Fails when a stroke sounds before its cut ends, twice in one stroke, or not again in the next (mutants:
  // the cut-end test dropped, the struck flag never set, the flag never cleared when the stroke ends).
  [Fact]
  public void A_stroke_sounds_its_cut_once_as_it_reaches_the_cut_end() {
    bool struck = false;

    Assert.False(
      BlockEntityFastenerBench.StrikeDue(true, 0.4f, 0.5f, ref struck)
    );
    Assert.True(
      BlockEntityFastenerBench.StrikeDue(true, 0.5f, 0.5f, ref struck)
    );
    Assert.False(
      BlockEntityFastenerBench.StrikeDue(true, 0.8f, 0.5f, ref struck)
    );
    Assert.False(
      BlockEntityFastenerBench.StrikeDue(false, 0f, 0.5f, ref struck)
    );
    Assert.True(
      BlockEntityFastenerBench.StrikeDue(true, 0.6f, 0.5f, ref struck)
    );
  }

  // Fails when the nail cut sounds at the stroke's half, off the descent of the cutter, or the others leave the
  // half (mutants: the nail cutter's value 0.5, the others' value the nail's).
  [Fact]
  public void The_nail_cut_sounds_where_the_stroke_ends_and_the_others_at_the_half() {
    Assert.Equal(
      58f / 59f,
      BlockEntityFastenerBench.CutEndProgress(BlockFastenerBench.NailCutter),
      4
    );
    Assert.Equal(
      0.5f,
      BlockEntityFastenerBench.CutEndProgress(BlockFastenerBench.Riveter),
      4
    );
    Assert.Equal(
      0.5f,
      BlockEntityFastenerBench.CutEndProgress(BlockFastenerBench.BoltCutter),
      4
    );
  }

  // Fails when a machine sounds its cut on the server or while it stands (mutants: the side test or the cutting test
  // dropped from CutSounds.Sounds).
  [Theory]
  [InlineData(true, EnumAppSide.Client, true)]
  [InlineData(true, EnumAppSide.Server, false)]
  [InlineData(false, EnumAppSide.Client, false)]
  public void A_machine_sounds_its_cut_on_the_client_while_it_cuts(
    bool cutting,
    EnumAppSide side,
    bool sounds
  ) => Assert.Equal(sounds, CutSounds.Sounds(cutting, side));

  private static string StalledWith(bool beltSlips, float tempC) {
    var (world, bench, pos) = Bench();
    string info = StalledInfo(world, bench, pos, ShippedNailDie(world), tempC);
    if (!beltSlips)
      return info;
    var tree = new TreeAttribute();
    bench.ToTreeAttributes(tree);
    tree.SetBool("benchBeltSlips", true);
    bench.FromTreeAttributes(tree, world.World);
    return Info(bench);
  }

  // Fails when a stalled bench on a slipping belt names the heat or no cause (mutant: StalledLine ignores the belt
  // flag), whether the piece is hot or cold.
  [Theory]
  [InlineData(1300f)]
  [InlineData(20f)]
  public void A_stalled_bench_on_a_slipping_belt_names_the_belt(float tempC) {
    string info = StalledWith(true, tempC);

    Assert.Contains("stroke-held-belt", info);
    Assert.DoesNotContain("stroke-held-cold", info);
  }

  // Fails when a belt that holds still hides the cold piece (mutant: StalledLine returns the belt line always).
  [Fact]
  public void A_stalled_cold_piece_on_a_holding_belt_is_still_named_cold() {
    string info = StalledWith(false, 20f);

    Assert.Contains("stroke-held-cold", info);
    Assert.DoesNotContain("stroke-held-belt", info);
  }

  #endregion

  #region Heat

  private static float BinHeat(
    TestWorld world,
    BlockEntityFastenerBench bench
  ) => bench.Bin!.Collectible.GetTemperature(world.World, bench.Bin);

  // Fails when the product leaves at the default 20 (the carry in Deposit removed).
  [Fact]
  public void A_nail_bundle_cut_from_a_hot_plate_is_hot() {
    var (world, bench, pos) = Bench();
    Turning(world, pos);
    bench.TryFitDie(NailDie(world), out _);
    bench.TryPress(PieceAt(world, 1000f));
    Advance(bench, 2f);

    Assert.Equal(1000f, BinHeat(world, bench), 1);
  }

  // Fails when a second bundle replaces the bin's heat or leaves it as it was instead of averaging the two by count
  // (the mean in Deposit removed): 1000 and 400 make 700.
  [Fact]
  public void A_bundle_joining_the_bin_averages_with_what_is_in_it() {
    var (world, bench, pos) = Bench();
    Turning(world, pos);
    bench.TryFitDie(NailDie(world), out _);
    bench.TryPress(PieceAt(world, 1000f));
    Advance(bench, 2f);
    bench.TryPress(PieceAt(world, 400f));
    Advance(bench, 2f);

    Assert.Equal(2, bench.Bin!.StackSize);
    Assert.Equal(700f, BinHeat(world, bench), 1);
  }

  // Fails when a cold plate leaves a temperature on the bin's stack (the cold check dropped), or the heat held on
  // from a quarter hour later (cooldown delay): 1000 degrees reads 1000 - 0.25 * 120 * 5 = 850 then.
  [Fact]
  public void A_cold_bin_has_no_temperature_and_a_hot_one_cools_on() {
    var (world, bench, pos) = Bench();
    Turning(world, pos);
    bench.TryFitDie(NailDie(world), out _);
    bench.TryPress(PieceAt(world, 20f));
    Advance(bench, 2f);
    Assert.Null(bench.Bin!.Attributes["temperature"]);
    bench.TakeBin();

    bench.TryPress(PieceAt(world, 1000f));
    Advance(bench, 2f);
    world.AdvanceHours(0.25);

    Assert.Equal(850f, BinHeat(world, bench), 1);
  }

  #endregion
}
