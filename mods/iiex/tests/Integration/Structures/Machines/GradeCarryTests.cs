using System;
using System.IO;
using System.Linq;
using ExpandedLib.Catalogues;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.Forming;
using ExpandedLib.Industry.MechanicalPower;
using ExpandedLib.Industry.Metals;
using ExpandedLib.Networks;
using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.Machines.RollingMill;
using IronIndustryExpanded.Structures.Machines.Shear;
using IronIndustryExpanded.Structures.Machines.Stock;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The grade through the mill's weld, admit and claim and through the shear's cuts, on the shipped iron
/// ladder.</summary>
[Collection(ItemViewsCollection.Name)]
public class GradeCarryTests : IDisposable {
  private const string PlateCode = "game:metalplate-iron";

  public void Dispose() => GradeLadders.Shared.Clear();

  #region Harness

  internal static GradeLadder Iron() {
    JObject root = JObject.Parse(
      File.ReadAllText(
        Path.Combine(
          RepoPaths.Assets("iiex"),
          "config",
          "gradeladders",
          "iron.json"
        )
      )
    );
    return new GradeLadder(
      "iron",
      [
        .. root["grades"]!.Select(g => new GradeStep(
          (int)g["grade"]!,
          (string)g["name"]!,
          (float)g["durability"]!,
          (float)g["speed"]!,
          (float)g["attack"]!
        )),
      ],
      [.. root["members"]!.Select(m => (string)m!)]
    );
  }

  internal static void Resolve(TestWorld world) {
    GradeLadders.Shared.Clear();
    GradeLadders.Shared.Register(Iron());
    GradeLadders.Shared.Resolve(world.Api.World.Collectibles);
  }

  private static ItemStack Graded(TestWorld world, string code, int grade) {
    var stack = new ItemStack(world.World.GetItem(new AssetLocation(code))!);
    Grades.Set(stack, grade);
    return stack;
  }

  internal static (TestWorld World, BlockEntityRollingMill Mill) Mill() {
    var world = new TestWorld();
    world.RegisterNetwork("mpshaft", sys => new MpShaftNetwork(sys));
    foreach (
      string code in new[]
      {
        "iiex:stock-pile4",
        "iiex:stock-pile2",
        "iiex:stock-merchantbar",
        "iiex:merchantbar",
        "game:rod-iron",
        PlateCode,
      }
    )
      world.RegisterItem(code);

    var block = TestBlocks.Configure(
      new BlockRollingMill(),
      "iiex:forming-rollingmill-n",
      1,
      ("type", "rollingmill"),
      ("orientation", "n")
    );
    block.SetNetworkTypeForTest("rollingmill");
    block.ApplyOrientationForTest("we");
    var pos = new BlockPos(0, 0, 0);
    var mill = new BlockEntityRollingMill();
    world.Place(pos, block, mill);
    world.Attach(mill);
    world.AddNode(pos, "mpshaft");
    ReflectionHelpers.SetProperty(mill, "NetworkSystem", world.Networks);
    ReflectionHelpers.SetProperty(mill, "Routes", PileRoute());

    var set = GroovedSet(world);
    Assert.True(mill.TryFitRollSet(set, out _));
    Resolve(world);
    return (world, mill);
  }

  internal static ItemStack GroovedSet(TestWorld world) {
    JToken spec = RollSetItemDefinitions.Definitions("iiex").Single().ToJson()[
      "attributesByType"
    ]!["*-grooved"]!;
    Item item = world.RegisterItem("iiex:rollset-grooved");
    item.Attributes = new JsonObject(spec);
    return new ItemStack(item);
  }

  // The pile's grooves walk 1.5 then 1.0, and the last claims a vanilla plate.
  private static ProcessRouteRegistry PileRoute() {
    var registry = new ProcessRouteRegistry();
    Assert.True(
      ProcessRoute.TryParse(
        new JsonObject(
          JToken.Parse(
            $$"""
            { "family": "pile4",
              "stages": [
                { "thickness": 1.75, "acceptedBy": [ "grooved" ], "halfStep": true },
                { "thickness": 1.5, "acceptedBy": [ "grooved" ] },
                { "thickness": 1.25, "acceptedBy": [ "grooved" ], "halfStep": true },
                { "thickness": 1.0, "acceptedBy": [ "grooved" ], "code": "{{PlateCode}}" }
              ] }
            """
          )
        ),
        out ProcessRoute? route,
        out string? error
      ),
      error
    );
    registry.Contribute(route!);
    return registry;
  }

  private static ItemStack Pile(TestWorld world, int grade, bool welded) {
    ItemStack stack = Graded(world, "iiex:stock-pile4", grade);
    (WorkPiece.Fresh(Stock.Pile4) with { Welded = welded }).ToStack(stack);
    stack.Collectible.SetTemperature(world.World, stack, 1100f);
    return stack;
  }

  // Feeds the piece through the rolls `feeds` times, each time taking up what came out; each gap takes two feeds, the
  // half-step then the gap.
  private static ItemStack Roll(
    TestWorld world,
    BlockEntityRollingMill mill,
    ItemStack piece,
    int feeds
  ) {
    for (int feed = 0; feed < feeds; feed++) {
      FeedDecision decision = mill.TryFeed(piece, feed / 2);
      Assert.True(
        decision.Accepted,
        $"feed {feed} was refused: {decision.Verdict}"
      );
      Assert.True(mill.AdvancePass(1f, speed: 100f));
      piece = world.Drops[^1];
    }
    return piece;
  }

  #endregion

  #region The mill

  // Fails when the first pass leaves the pile at the grade it was laid with (mutant: the raise in CompletePass removed).
  [Fact]
  public void Welding_pass_raises_the_pile() {
    var (world, mill) = Mill();

    ItemStack out1 = Roll(world, mill, Pile(world, 1, welded: false), 1);

    Assert.Equal(2, Grades.Of(out1));
  }

  // Fails when a pile that went cold in a stalled bite is welded as the pass ends (mutant: the heat test in
  // CompletePass dropped).
  [Fact]
  public void A_pile_gone_cold_in_the_bite_comes_out_as_laid() {
    var (world, mill) = Mill();
    ItemStack piece = Pile(world, 1, welded: false);
    Assert.True(mill.TryFeed(piece, 0).Accepted);
    Assert.False(mill.AdvancePass(600f, speed: 0f));

    Assert.True(mill.AdvancePass(10f, speed: 1f));

    ItemStack out1 = world.Drops[^1];
    WorkPiece left = WorkPiece.FromStack(out1)!;
    Assert.False(left.Welded);
    Assert.Equal(Stock.Pile4.BaseThickness, left.Thickness);
    Assert.Equal(1, Grades.Of(out1));
  }

  // Fails when a pass that finds the pile welded raises it again (mutant: the raise in CompletePass made on every
  // pass, the unwelded test dropped).
  [Fact]
  public void Second_pass_does_not_raise() {
    var (world, mill) = Mill();

    ItemStack out2 = Roll(world, mill, Pile(world, 1, welded: false), 2);

    Assert.Equal(2, Grades.Of(out2));
  }

  // Fails when the rod, which enters welded, is raised on entering (mutant: MarkEntered raises the pile).
  [Fact]
  public void Entered_rod_keeps_its_grade() {
    var (world, _) = Mill();

    ItemStack? admitted = WorkPiece.Admit(
      world.World,
      Graded(world, "game:rod-iron", 2)
    );

    Assert.Equal("iiex:stock-pile2", admitted!.Collectible.Code.ToString());
    Assert.Equal(2, Grades.Of(admitted));
  }

  // Fails when a bar offered to the mill comes in as plain stock (mutant: the carry in Admit removed).
  [Fact]
  public void Admitted_bar_keeps_its_grade() {
    var (world, _) = Mill();

    ItemStack? admitted = WorkPiece.Admit(
      world.World,
      Graded(world, "iiex:merchantbar", 2)
    );

    Assert.Equal(
      "iiex:stock-merchantbar",
      admitted!.Collectible.Code.ToString()
    );
    Assert.Equal(2, Grades.Of(admitted));
  }

  // Fails when the plate the last stage claims comes out plain (mutant: the carry in ClaimFinishedPiece removed).
  [Fact]
  public void Claimed_plate_keeps_the_pile_grade() {
    var (world, mill) = Mill();

    ItemStack plate = Roll(world, mill, Pile(world, 2, welded: true), 4);

    Assert.Equal(PlateCode, plate.Collectible.Code.ToString());
    Assert.Equal(2, Grades.Of(plate));
  }

  // Fails when a pile of No. 2 bar does not reach No. 3 (mutant: the weld raise stops at No. 2).
  [Fact]
  public void Square_bar_pile_gives_no_3() {
    var (world, mill) = Mill();

    ItemStack plate = Roll(world, mill, Pile(world, 2, welded: false), 4);

    Assert.Equal(PlateCode, plate.Collectible.Code.ToString());
    Assert.Equal(3, Grades.Of(plate));
  }

  #endregion

  #region The shear

  // Fails when the bars cut from a pile come out plain (mutant: the carry in CompleteStroke removed).
  [Fact]
  public void Shear_cuts_keep_the_grade() {
    (TestWorld world, BlockEntityShear shear, BlockPos pos) =
      ShearStationTests.Shear(ShearStationTests.Registry());
    Resolve(world);
    shear.TryFitBlades(ShearStationTests.Blades(world, 1), out _);
    ShearStationTests.Turning(world, pos);
    ItemStack pile = ShearStationTests.Stock(world);
    Grades.Set(pile, 2);

    Assert.True(shear.TryCrop(pile).Accepted);
    for (int tick = 0; tick < 240 && shear.IsStroking; tick++)
      ShearStationTests.Roll(shear, 0.25f);

    ItemStack[] bars =
    [
      .. world.Drops.Where(d =>
        d.Collectible.Code.ToString() == "iiex:squarebar"
      ),
    ];
    Assert.Equal(2, bars.Length);
    Assert.All(bars, bar => Assert.Equal(2, Grades.Of(bar)));
  }

  // Fails when a bar's halves come out one, or plain (mutants: the job's count 1; a half left out of the ladder's
  // members).
  [Theory]
  [InlineData("iiex:merchantbar", "iiex:merchantbarhalf")]
  [InlineData("iiex:squarebar", "iiex:squarebarhalf")]
  [InlineData("iiex:smallsquare", "iiex:smallsquarehalf")]
  public void A_whole_bar_cut_gives_two_halves_at_its_grade(
    string bar,
    string half
  ) {
    (TestWorld world, BlockEntityShear shear, BlockPos pos) =
      ShearStationTests.Shear(ShearStationTests.Shipped());
    world.RegisterItem(bar);
    world.RegisterItem(half);
    Resolve(world);
    shear.TryFitBlades(ShearStationTests.Blades(world, 1), out _);
    ShearStationTests.Turning(world, pos);

    Assert.True(shear.TryCrop(Graded(world, bar, 2)).Accepted);
    for (int tick = 0; tick < 240 && shear.IsStroking; tick++)
      ShearStationTests.Roll(shear, 0.25f);

    ItemStack[] halves =
    [
      .. world.Drops.Where(d => d.Collectible.Code.ToString() == half),
    ];
    Assert.Equal(2, halves.Sum(h => h.StackSize));
    Assert.All(halves, h => Assert.Equal(2, Grades.Of(h)));
  }

  #endregion
}
