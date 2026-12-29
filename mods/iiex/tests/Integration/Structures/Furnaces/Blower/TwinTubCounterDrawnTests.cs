using System.IO;
using System.Linq;
using ExpandedLib.Helpers;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Furnaces.Blocks;
using IronIndustryExpanded.BlockStructures.StrokeCounter;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>What the twin-tub blower draws of its stroke counter: the stages' elements composed with and without a
/// fitted counter, and its motion behaviour.</summary>
public class TwinTubCounterDrawnTests {
  private static JObject Def() =>
    DefinitionLayouts.Resolved(
      BlockTwinTubMPBlower.Definitions("iiex").First()
    );

  private static string ShapePath() =>
    Path.Combine(
      RepoPaths.Assets("iiex"),
      "shapes",
      "furnace",
      "twintubblower.json"
    );

  private static string[] Built() =>
    (
      (JArray)
        Def()["entityBehaviors"]!.Single(b =>
          (string?)b["name"] == "ExRightClickConstructable"
        )["properties"]!["stages"]!
    )
      .SelectMany(stage => stage["addElements"]!.Select(e => (string)e! + "/*"))
      .ToArray();

  private static BEBehaviorStrokeCounter Counter(TestWorld world) {
    var block = TestBlocks.Configure(new Block(), "iiex:twintubfixture", 1);
    var be = new StubBlockEntity { Pos = new BlockPos(0, 0, 0), Block = block };
    world.Place(be.Pos, block, be);
    world.Attach(be);
    var counter = new BEBehaviorStrokeCounter(be);
    be.Behaviors.Add(counter);
    counter.Initialize(
      world.Api,
      new JsonObject(
        Def()["entityBehaviors"]!.Single(b =>
          (string?)b["name"] == "iiex.BEBehaviorStrokeCounter"
        )["properties"]!
      )
    );
    return counter;
  }

  private sealed class StubBlockEntity : BlockEntity;

  private static Shape Drawn() =>
    JsonConvert.DeserializeObject<Shape>(File.ReadAllText(ShapePath()))!;

  // Fails when the composer returns the stages' elements as they are, or the seat leaves the hidden set: the
  // unfitted machine would draw the case, lid, dials, bracket, wipers or the seat floating without its bracket.
  [Fact]
  public void An_unfitted_machine_draws_no_counter_part() {
    var counter = Counter(new TestWorld());

    string[] drawn = counter.ComposeElements(Built(), Drawn());

    Assert.DoesNotContain(drawn, e => e.StartsWith("Counter/"));
    Assert.DoesNotContain("Counter/*", drawn);
    Assert.DoesNotContain(drawn, e => e.StartsWith("Counter/CounterFoot"));
    Assert.DoesNotContain(drawn, e => e.StartsWith("Counter/CounterLid"));
    Assert.DoesNotContain(drawn, e => e.StartsWith("Counter/CounterBracket"));
    Assert.DoesNotContain(drawn, e => e.Contains("CounterWiper"));
    Assert.DoesNotContain(drawn, e => e.Contains("CounterAxle"));
    Assert.Contains("Drive/Axle/AxleBarWA_s0/*", drawn);
    Assert.Contains("Sills/*", drawn);
    Assert.Contains("ReceiverLow/*", drawn);
  }

  // Fails when a fitted counter's parts stay hidden.
  [Fact]
  public void A_fitted_machine_draws_the_whole_counter() {
    var world = new TestWorld();
    var counter = Counter(world);
    TestPlayer player = TestPlayer.Create(world);
    player.Hold(new ItemStack(world.RegisterItem("iiex:strokecounter")));
    counter.TryFit(player.ActiveSlot);

    string[] drawn = counter.ComposeElements(Built(), Drawn());

    Assert.Contains("Counter/*", drawn);
    Assert.Contains("Drive/Axle/CounterWiper/*", drawn);
    Assert.Contains("Drive/Axle/CounterAxleA/*", drawn);
    Assert.Contains("Drive/Axle/CounterAxleB/*", drawn);
  }

  // Fails when the block takes ClipActions again, which draws the lid beside the motion layer, or loses Motion.
  [Fact]
  public void The_blower_draws_on_the_motion_layer() {
    var behaviors = Def()["entityBehaviors"]!
      .Select(b => (string?)b["name"])
      .ToList();

    Assert.Contains("Motion", behaviors);
    Assert.DoesNotContain("ClipActions", behaviors);
  }
}
