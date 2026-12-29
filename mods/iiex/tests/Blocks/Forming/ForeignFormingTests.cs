using System;
using System.IO;
using System.Linq;
using ExpandedLib.Bills;
using ExpandedLib.Blocks;
using ExpandedLib.Catalogues;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.Forming;
using ExpandedLib.Industry.MechanicalPower;
using ExpandedLib.Networks;
using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.Machines.FastenerBenches;
using IronIndustryExpanded.Structures.Machines.RollingMill;
using IronIndustryExpanded.Structures.Machines.Stock;
using NSubstitute;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>A content mod of another domain: a die with its job for the riveter, a stock form with its route and
/// feedstock, and a roll set of a new family.</summary>
[Collection(SharedIiex.Name)]
public class ForeignFormingTests : IDisposable {
  // Shaft speed (rad/s) at which one 4 pi stroke takes 3 s, a thousandth over to clear the last tick.
  private const float StrokeSpeed = 4f * MathF.PI / 3f * 1.001f;

  private static string Fixture =>
    Path.Combine(RepoPaths.Root, "mods", "iiex", "tests", "Fixtures", "fixmod");

  // The load's own catalogues hold the fixture's entries, which the shared world's seeds would replace.
  private static TestWorld World =>
    GameWorlds.Get(
      [RepoPaths.Mod("iiex"), Fixture],
      variant: nameof(ForeignFormingTests)
    );

  public void Dispose() {
    GameWorlds.Release();
    ItemViewsCollection.Reseed();
  }

  private static ItemStack Stack(TestWorld world, string code) =>
    new(world.World.GetItem(new AssetLocation(code))!);

  private static (BlockEntityRollingMill Mill, BlockPos Pos) Mill(
    TestWorld world
  ) {
    var block = TestBlocks.Configure(
      new BlockRollingMill(),
      "iiex:forming-rollingmill-n",
      1,
      ("type", "rollingmill"),
      ("orientation", "n")
    );
    block.SetNetworkTypeForTest("rollingmill");
    block.ApplyOrientationForTest("n");
    var pos = new BlockPos(20, 1, 20);
    var mill = new BlockEntityRollingMill();
    world.Place(pos, block, mill);
    world.Attach(mill);
    world.AddNode(pos, "mpshaft");
    ReflectionHelpers.SetProperty(mill, "NetworkSystem", world.Networks);
    return (mill, pos);
  }

  private static void HandbookAndBill(
    TestWorld world,
    string job,
    string piece,
    string made
  ) {
    Assert.Contains(ProcessText.Shared.EdgesFor(made), e => e.Input == piece);
    Assert.Contains(new JobBillSource().Edges(world.World), e => e.Job == job);
    Assert.Contains(Bill.Routes(world.World, made), r => r.Output == made);
  }

  private static void Makes(TestWorld world, string block, string made) {
    var capi = Substitute.For<ICoreClientAPI>();
    var client = Substitute.For<IClientWorldAccessor>();
    client
      .GetItem(Arg.Any<AssetLocation>())
      .Returns(c => world.World.GetItem(c.Arg<AssetLocation>()));
    client
      .GetBlock(Arg.Any<AssetLocation>())
      .Returns(c => world.World.GetBlock(c.Arg<AssetLocation>()));
    capi.World.Returns(client);

    var section = HandbookSections.Makes(
      capi,
      world.World.GetBlock(new AssetLocation(block))!,
      JobRegistry.Shared
    );

    Assert.Contains(
      section!.Lines.SelectMany(l => l).OfType<StackPart>(),
      p => p.Stacks[0].Collectible.Code.ToString() == made
    );
  }

  // Fails when a die of another domain names no job (mutant: JobRegistry.ToolOf taking iiex tools alone).
  [Fact]
  public void A_foreign_die_heads_a_foreign_rod_at_the_riveter() {
    TestWorld world = World;
    Block block = TestBlocks.Configure(
      new BlockFastenerBench {
        Attributes = ShippedAttributes.Bench(BlockFastenerBench.Riveter),
      },
      "iiex:forming-riveter-w",
      1,
      ("type", BlockFastenerBench.Riveter),
      ("orientation", "w")
    );
    var pos = new BlockPos(0, 1, 0);
    var bench = new BlockEntityFastenerBench();
    world.Place(pos, block, bench);
    world.Initialize(bench);
    bench.Feeding = true;
    MpRunSeed.TurnBench(world, pos, StrokeSpeed, 100_000f);

    Assert.True(bench.TryFitDie(Stack(world, "fixmod:die-pin"), out _));
    Assert.True(bench.TryPress(Stack(world, "fixmod:pinrod")).Accepted);
    for (float t = 0; t < 4 * 3f; t += 0.25f)
      bench.AdvanceStroke(0.25f);

    Assert.Equal("fixmod:pin", bench.Bin!.Collectible.Code.ToString());
    HandbookAndBill(
      world,
      "fixmod:riveter/pinrod-pin",
      "fixmod:pinrod",
      "fixmod:pin"
    );
    Makes(world, "iiex:forming-riveter-w", "fixmod:pin");
  }

  // Fails when the foreign feedstock is not taken in as the foreign form, or the roll set of a new family gets no
  // schedule, job, process line or bill edge.
  [Fact]
  public void A_foreign_roll_set_rolls_a_foreign_form_from_its_feedstock() {
    TestWorld world = World;
    var (mill, _) = Mill(world);
    Assert.True(mill.TryFitRollSet(Stack(world, "fixmod:rollset-vee"), out _));

    ItemStack bar = Stack(world, "fixmod:rawbar");
    bar.Collectible.SetTemperature(world.World, bar, 1100f);
    Assert.Equal(FeedVerdict.Ok, mill.TryFeed(bar, 0).Verdict);
    // The bite takes the bar down a quarter voxel a pass: two passes to the stage.
    for (int pass = 0; pass < 2; pass++) {
      int before = world.Spawns.Count;
      if (pass > 0)
        Assert.Equal(FeedVerdict.Ok, mill.TryFeed(bar, 0).Verdict);
      for (int i = 0; i < 400 && !mill.AdvancePass(0.25f, 2f); i++) { }
      bar = world.Spawns.Skip(before).Single().Stack;
      if (pass == 0) {
        Assert.Equal("fixmod:stock-fixbar", bar.Collectible.Code.ToString());
        Assert.Equal(1.75f, WorkPiece.FromStack(bar)!.Thickness);
      }
    }

    Assert.Equal("fixmod:flatrod", bar.Collectible.Code.ToString());
    HandbookAndBill(
      world,
      "fixmod:rollingmill/fixbar-vee",
      "fixmod:stock-fixbar",
      "fixmod:flatrod"
    );
    Makes(world, "iiex:forming-rollingmill-n", "fixmod:flatrod");
  }

  // Fails when the fixture's set is not drawn at the seat with its rolls lying across the stand.
  [Fact]
  public void A_foreign_roll_set_lies_across_the_stand() {
    TestWorld world = World;
    world.ClientTesselates = true;
    world.ClientAssets("fixmod", Path.Combine(Fixture, "assets", "fixmod"));
    var (mill, _) = Mill(world);
    mill.Block.Shape = new CompositeShape {
      Base = new AssetLocation("iiex:forming/rollingmill"),
    };
    Assert.True(mill.TryFitRollSet(Stack(world, "fixmod:rollset-vee"), out _));
    ClientTwin twin = ClientTwin.Stand(world, mill)[0];

    var client = (BlockEntityRollingMill)twin.Twin;
    DrawnCell cell = DrawnCell.Of(twin);
    Assert.Equal(2, cell.Meshes.Count);
    MeshData set = cell.Meshes[0].Mesh;

    double Extent(int axis) {
      float[] at =
      [
        .. Enumerable
          .Range(0, set.VerticesCount)
          .Select(i => set.xyz[i * 3 + axis]),
      ];
      return at.Max() - at.Min();
    }
    Assert.Equal(24 / 16.0, Extent(0), 3);
    Assert.Equal(15 / 16.0, Extent(1), 3);
    Assert.Equal(7 / 16.0, Extent(2), 3);
  }
}
