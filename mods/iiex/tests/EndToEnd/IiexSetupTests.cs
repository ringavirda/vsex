using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ExpandedLib.Assembling;
using ExpandedLib.Catalogues;
using ExpandedLib.Industry.Casting;
using ExpandedLib.Industry.Machining;
using ExpandedLib.Industry.Metals;
using ExpandedLib.Industry.Pipes;
using ExpandedLib.Networks;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using HarmonyLib;
using IronIndustryExpanded.Patches.Anvil;
using IronIndustryExpanded.Patches.Forge;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests.Setups;

/// <summary>Runs every setup file under <c>tests/EndToEnd/live/setups</c> in the harness and compares its
/// recording with the one under <c>tests/EndToEnd/Recordings</c>.</summary>
[Collection(SetupsCollection.Name)]
public class IiexSetupTests : IDisposable {
  private static readonly string Tests = Path.Combine(
    RepoPaths.Root,
    "mods",
    "iiex",
    "tests"
  );

  internal static readonly SetupRunOptions Options = new() {
    ModFolder = id =>
      id == "iiex"
        ? Path.Combine(RepoPaths.Root, "mods", "iiex")
        : throw new KeyNotFoundException(id),
    Recordings = Path.Combine(Tests, "EndToEnd", "Recordings"),
    ExlibVersion = "0.8.4",
    Status = true,
    DrawnControls = new HashSet<string>
    {
      "plate-n",
      "plate-e",
      "plate-s",
      "plate-w",
    },
    StatusKnown = StatusKnownFile.Read(),
    InfoKeys = Path.Combine(Tests, "Data", "goldens", "iiex", "infokeys"),
    // Fails when the strata stand-in goes: a file crafting with bituminous coal fails to load for want of worldgen/blocklayers.json.
    BeforeLoad = _ =>
      typeof(Vintagestory.GameContent.BlockBituCoal)
        .GetField(
          "rockStrata",
          System.Reflection.BindingFlags.NonPublic
            | System.Reflection.BindingFlags.Static
        )!
        .SetValue(null, new Vintagestory.API.Common.RockStrataConfig()),
    AfterLoad = world => {
      LoadCatalogues(world);
      // Fails when RegisterSlotSpill subscribes nothing: molten-moulds' mold left in its slot keeps its metal.
      IronIndustryExpandedModSystem.RegisterSlotSpill(world.Api);
      // Fails when the pig patch is not applied: pig-breaking then pays only the last hit's chunk, not the voxels the earlier hits shed.
      Patcher.CreateClassProcessor(typeof(AnvilPigBreakingPatches)).Patch();
      // Fails when the casing irons are not attached: a plate, stay or rod used on a cased cell then does nothing.
      IronIndustryExpanded.Structures.Furnaces.Puddling.Casing.CasingIrons.Attach(
        world.Api
      );
      // Fails when the forge patch is not applied: a plate bar too long for the forge is laid on it like any ingot.
      Patcher.CreateClassProcessor(typeof(ForgeAdmissionPatch)).Patch();
    },
  };

  // Each catalogue left unloaded fails a setup: beddingfloor (roles), rolling-mill-gap (routes).
  private static void LoadCatalogues(TestWorld world) {
    MaterialRoleLoader.Load(world.Api);
    ProcessRouteLoader.Load(world.Api);
  }

  private static readonly Harmony Patcher = new("iiex.setups");

  static IiexSetupTests() {
    SetupPlacers.Register(new StationPlacer());
    BenchShapes.Install();
  }

  public static IEnumerable<object[]> Rows() =>
    SetupCases.In(Path.Combine(Tests, "EndToEnd", "live", "setups"));

  [SetupTheory, MemberData(nameof(Rows))]
  public void Case(SetupCaseRow row) => SetupCases.Run(row, Options);

  // Fails when the placer's held-cell check goes: the bench then replaces the table in the cell.
  [Fact]
  public void Station_onto_a_held_cell_is_refused_naming_the_cell() {
    InvalidOperationException error = Assert.Throws<InvalidOperationException>(
      () =>
        Build(Table + "," + Bench(0))
    );
    Assert.Equal(
      $"t.json: steps[1]: InvalidOperationException: cell {new BlockPos(0, 0, 0)} holds "
        + "iiex:crafting-designtable-n, not air.",
      error.Message
    );
  }

  // Fails when the placer skips the block's OnBlockPlaced: the cell the bench reserves stays air.
  [Fact]
  public void Placed_bench_reserves_its_filler_cell() {
    SetupScene scene = Build(Bench(3));
    Assert.IsType<BlockStructureFiller>(
      scene.World.GetBlock(new BlockPos(4, 0, 0))
    );
  }

  // Fails when Dispose leaves the metals the load registered: the next test to register crucible steel logs a replaced-registrant warning.
  [Fact]
  public void Disposing_a_case_clears_the_metals_its_load_registered() {
    Build(Bench(3));
    Assert.NotEmpty(MetalRegistry.All);

    Dispose();

    Assert.Empty(MetalRegistry.All);
  }

  // Fails when the cap step holds the wrench in the main hand and the cap in the off hand (mutant: the harness cap step reverted to the off hand): the fit finds no cap in the main hand, so the east end carries no cap.
  [Fact]
  public void CastMainCap_FitsFromTheMainHand() {
    SetupScene scene = Build(
      "{\"assemble\": {\"id\": \"s1\", \"code\": \"iiex:pipe-cast-straight-we\", \"at\": [4, 0, 0], \"arms\": \"ew\"}},"
        + "{\"cap\": {\"at\": [4, 0, 0], \"face\": \"e\"}}",
      "\"ground\": 1, \"config\": {\"iiex\": {\"FlowPipes\": true}}, \"load\": [\"game:wrench-iron\"], "
    );

    BEBehaviorAssembled joints = scene
      .World.World.BlockAccessor.GetBlockEntity(new BlockPos(4, 0, 0, 0))
      .GetBehavior<BEBehaviorAssembled>();
    object? cap = typeof(BEBehaviorAssembled)
      .GetMethod(
        "CapAt",
        System.Reflection.BindingFlags.NonPublic
          | System.Reflection.BindingFlags.Instance
      )!
      .Invoke(joints, [BlockFacing.EAST]);
    Assert.Equal(
      "iiex:pipecap-cast",
      ((ItemStack?)cap)?.Collectible.Code.ToString()
    );
  }

  // Fails when the passthroughs' opt-in is dropped: the assemble step finds no handAssembly on the block (mutant: the cast passthrough left out of the opt-in).
  [Theory]
  [InlineData("cast", "iiex:pipe-cast-passthrough-fire-we")]
  [InlineData("riveted", "iiex:pipe-riveted-passthrough-fire-we")]
  public void Passthrough_FixedByHand(string tier, string code) {
    SetupScene scene = Build(
      "{\"assemble\": {\"id\": \"s1\", \"code\": \""
        + code
        + "\", \"at\": [4, 0, 0], \"arms\": \"ew\"}}",
      "\"ground\": 1, \"config\": {\"iiex\": {\"FlowPipes\": true}}, \"load\": [\"game:wrench-iron\"], "
    );

    BEBehaviorAssembled joints = scene
      .World.World.BlockAccessor.GetBlockEntity(new BlockPos(4, 0, 0, 0))
      .GetBehavior<BEBehaviorAssembled>();
    Assert.True(joints.Fixed, tier);
  }

  // Fails when the valve's candidates offer no turn but the first, or the fix spends other than two bolts per joint (mutant: the valve's per-joint count set to 1): a cast valve between two fixed straights is fixed at the turn s, and each of its two joints holds two bolts.
  [Fact]
  public void Valve_FixedByHandAtALaterTurn() {
    SetupScene scene = Build(
      "{\"assemble\": {\"code\": \"iiex:pipe-cast-straight-we\", \"at\": [3, 0, 0], \"arms\": \"ew\"}},"
        + "{\"assemble\": {\"code\": \"iiex:pipe-cast-straight-we\", \"at\": [5, 0, 0], \"arms\": \"ew\"}},"
        + "{\"assemble\": {\"code\": \"iiex:pipe-cast-valve-we-s\", \"at\": [4, 0, 0], \"arms\": \"ew\", \"turn\": \"s\"}}",
      "\"ground\": 1, \"load\": [\"game:wrench-iron\"], "
    );

    var pos = new BlockPos(4, 0, 0, 0);
    Assert.Equal(
      "iiex:pipe-cast-valve-we-s",
      scene.World.World.BlockAccessor.GetBlock(pos).Code.ToString()
    );
    BEBehaviorAssembled joints = scene
      .World.World.BlockAccessor.GetBlockEntity(pos)
      .GetBehavior<BEBehaviorAssembled>();
    Assert.True(joints.Fixed);
    Assert.Equal(2, joints.FastenerAt(BlockFacing.EAST)?.StackSize);
    Assert.Equal(2, joints.FastenerAt(BlockFacing.WEST)?.StackSize);
  }

  // Fails when a pressure valve's candidates offer a turn the piece does not take (mutant: "u" left in the horizontal turns of PipeTurns.PressureValve): on a west-east run the turns u, d, e and w are never offered and n and s are.
  [Fact]
  public void PressureValve_OffersOnlyTheTurnsAcrossTheRun() {
    string valve(int x, string turn) =>
      "{\"assemble\": {\"code\": \"iiex:pipe-cast-pressurevalve-we-n\", \"at\": ["
      + x
      + ", 0, 0], \"arms\": \"ew\", \"turn\": \""
      + turn
      + "\""
      + (turn is "n" or "s" ? "" : ", \"fails\": \"harness-nocandidate\"")
      + "}}";
    SetupScene scene = Build(
      "{\"assemble\": {\"code\": \"iiex:pipe-cast-straight-we\", \"at\": [3, 0, 0], \"arms\": \"ew\"}},"
        + "{\"assemble\": {\"code\": \"iiex:pipe-cast-straight-we\", \"at\": [5, 0, 0], \"arms\": \"ew\"}},"
        + "{\"assemble\": {\"code\": \"iiex:pipe-cast-straight-we\", \"at\": [7, 0, 0], \"arms\": \"ew\"}},"
        + string.Join(
          ",",
          new[] { "u", "d", "e", "w" }.Select(t => valve(4, t))
        )
        + ","
        + valve(4, "n")
        + ","
        + valve(6, "s"),
      "\"ground\": 1, \"load\": [\"game:wrench-iron\"], "
    );

    string Turn(int x) =>
      scene
        .World.World.BlockAccessor.GetBlock(new BlockPos(x, 0, 0, 0))
        .Variant["turn"]!;
    Assert.Equal("n", Turn(4));
    Assert.Equal("s", Turn(6));
  }

  // Fails when the turned-down gauge is offered over a block, or refused over air (mutant: the block-below check removed from BlockIndicator.Allows): over the ground the indicator takes u and is never offered d, and one cell up over air it takes d.
  [Fact]
  public void Indicator_TurnedDownNeedsTheCellBelow() {
    SetupScene scene = Build(
      "{\"assemble\": {\"code\": \"iiex:pipe-cast-straight-we\", \"at\": [3, 0, 0], \"arms\": \"ew\"}},"
        + "{\"assemble\": {\"code\": \"iiex:pipe-cast-straight-we\", \"at\": [5, 0, 0], \"arms\": \"ew\"}},"
        + "{\"assemble\": {\"code\": \"iiex:pipe-cast-straight-we\", \"at\": [3, 2, 0], \"arms\": \"ew\"}},"
        + "{\"assemble\": {\"code\": \"iiex:pipe-cast-straight-we\", \"at\": [5, 2, 0], \"arms\": \"ew\"}},"
        + "{\"assemble\": {\"code\": \"iiex:pipe-cast-indicator-we-d\", \"at\": [4, 0, 0], \"arms\": \"ew\", \"turn\": \"d\", \"fails\": \"harness-nocandidate\"}},"
        + "{\"assemble\": {\"code\": \"iiex:pipe-cast-indicator-we-u\", \"at\": [4, 0, 0], \"arms\": \"ew\", \"turn\": \"u\"}},"
        + "{\"assemble\": {\"code\": \"iiex:pipe-cast-indicator-we-d\", \"at\": [4, 2, 0], \"arms\": \"ew\", \"turn\": \"d\"}}",
      "\"ground\": 1, \"load\": [\"game:wrench-iron\"], "
    );

    Assert.Equal(
      "iiex:pipe-cast-indicator-we-u",
      scene
        .World.World.BlockAccessor.GetBlock(new BlockPos(4, 0, 0, 0))
        .Code.ToString()
    );
    Assert.Equal(
      "iiex:pipe-cast-indicator-we-d",
      scene
        .World.World.BlockAccessor.GetBlock(new BlockPos(4, 2, 0, 0))
        .Code.ToString()
    );
  }

  // Fails when the riveted def names no cap, so the fit is refused (mutant: the riveted def's cap left out): the east end of a riveted straight carries the riveted cap and the flow run lays no opening there, while the open west end keeps one.
  [Fact]
  public void Cap_RivetedCapShutsRivetedEnd() {
    SetupScene scene = Build(
      "{\"assemble\": {\"id\": \"s1\", \"code\": \"iiex:pipe-riveted-straight-we\", \"at\": [4, 0, 0], \"arms\": \"ew\"}},"
        + "{\"cap\": {\"at\": [4, 0, 0], \"face\": \"e\"}}",
      "\"ground\": 1, \"config\": {\"iiex\": {\"FlowPipes\": true}}, \"load\": [\"game:wrench-iron\"], "
    );
    var pos = new BlockPos(4, 0, 0, 0);

    BEBehaviorAssembled joints = scene
      .World.World.BlockAccessor.GetBlockEntity(pos)
      .GetBehavior<BEBehaviorAssembled>();
    object? cap = typeof(BEBehaviorAssembled)
      .GetMethod(
        "CapAt",
        System.Reflection.BindingFlags.NonPublic
          | System.Reflection.BindingFlags.Instance
      )!
      .Invoke(joints, [BlockFacing.EAST]);
    Assert.Equal(
      "iiex:pipecap-riveted",
      ((ItemStack?)cap)?.Collectible.Code.ToString()
    );

    var run = (PipeFlowNetwork)scene.World.NetworkAt(pos)!;
    run.OnTick(scene.World.Accessor, 1e-12f, scene.World.Networks);
    int node = run.Store.IndexOf(NodeKey.Centre(pos));
    Assert.True(
      run.Store.FindOpening(node, (byte)(1 + BlockFacing.WEST.Index)) >= 0
    );
    Assert.True(
      run.Store.FindOpening(node, (byte)(1 + BlockFacing.EAST.Index)) < 0
    );
  }

  private const string Table =
    "{\"place\": {\"id\": \"table\", \"code\": \"iiex:crafting-designtable-n\", \"at\": [0, 0, 0]}}";

  private static string Bench(int x) =>
    $"{{\"place\": {{\"id\": \"bench\", \"code\": \"iiex:crafting-workbench-n\", \"at\": [{x}, 0, 0]}}}}";

  private static SetupScene Build(string steps, string header = "") =>
    SetupScene.Build(
      SetupFile.Parse(
        "{\"setup\": \"t\", \"description\": \"d\", \"mods\": [\"iiex\"], "
          + header
          + "\"steps\": ["
          + steps
          + "], \"seconds\": 10, \"record\": {}}",
        "t.json"
      ),
      [Path.Combine(RepoPaths.Root, "mods", "iiex")]
    );

  // The case's world load empties every per-world registry (ExWorldState.ResetOnLoad); the other
  // tests read the ones ModuleInit seeded and the fuel probe's grant.
  public void Dispose() {
    Patcher.UnpatchAll(Patcher.Id);
    ItemViewsCollection.Reseed();
  }
}
