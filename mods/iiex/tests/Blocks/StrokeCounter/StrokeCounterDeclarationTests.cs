using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.Machines.StrokeCounter;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>Pins how the counter's declaration reads its properties: a lower-cased axis, and the refusals of
/// an unusable axis or stroke factor.</summary>
public class StrokeCounterDeclarationTests {
  private sealed class StubBlockEntity : BlockEntity;

  private const string Block = "iiex:enginehorizontal";

  private static JsonObject Json(string text) => new(JToken.Parse(text));

  // Fails when an upper-case axis is kept as written instead of read lower-cased, or an accepted axis is logged.
  [Theory]
  [InlineData("X", 'x')]
  [InlineData("Z", 'z')]
  [InlineData("y", 'y')]
  public void An_axis_is_read_lower_cased(string written, char expected) {
    var logger = new RecordingLogger();

    var read = CounterDeclaration.Read(
      Json($"{{\"needleAxis\":\"{written}\"}}"),
      Block,
      logger
    );

    Assert.Equal(expected, read.NeedleAxis);
    Assert.Empty(logger.Errors);
  }

  // Fails when an empty or unknown axis throws, is kept, or is not logged naming the block and the value.
  [Theory]
  [InlineData("")]
  [InlineData("w")]
  [InlineData("W")]
  [InlineData("yy")]
  public void An_unusable_axis_is_logged_and_falls_back_to_y(string written) {
    var logger = new RecordingLogger();

    var read = CounterDeclaration.Read(
      Json($"{{\"needleAxis\":\"{written}\"}}"),
      Block,
      logger
    );

    Assert.Equal('y', read.NeedleAxis);
    logger.Expect(EnumLogType.Error, Block);
    logger.Expect(EnumLogType.Error, $"'{written}'");
    Assert.Single(logger.Errors);
  }

  // Fails when the behaviour does not pass the game's logger to the declaration, so a refused axis is not logged.
  [Fact]
  public void The_behaviour_logs_a_refused_axis_to_the_game_logger() {
    var world = new TestWorld();
    var block = TestBlocks.Configure(new Block(), Block, 1);
    var be = new StubBlockEntity { Pos = new BlockPos(0, 0, 0), Block = block };
    world.Place(be.Pos, block, be);
    world.Attach(be);
    var counter = new BEBehaviorStrokeCounter(be);
    be.Behaviors.Add(counter);

    counter.Initialize(world.Api, Json("{\"needleAxis\":\"w\"}"));

    Assert.Equal('y', counter.Declaration.NeedleAxis);
    world.Log.Expect(EnumLogType.Error, Block);
    world.Log.Expect(EnumLogType.Error, "'w'");
    Assert.Single(world.Log.Errors);
  }

  // Fails when a stroke factor under 1 is kept, or is not logged naming the block and the value.
  [Theory]
  [InlineData(0)]
  [InlineData(-2)]
  public void An_unusable_stroke_factor_is_logged_and_falls_back_to_one(
    int written
  ) {
    var logger = new RecordingLogger();

    var read = CounterDeclaration.Read(
      Json($"{{\"strokesPerTick\":{written}}}"),
      Block,
      logger
    );

    Assert.Equal(1, read.StrokesPerTick);
    logger.Expect(EnumLogType.Error, Block);
    logger.Expect(EnumLogType.Error, $"strokesPerTick {written} ");
    Assert.Single(logger.Errors);
  }

  // Fails when a stroke factor of 1 or more is refused or altered.
  [Fact]
  public void A_stroke_factor_of_three_is_kept() {
    var logger = new RecordingLogger();

    var read = CounterDeclaration.Read(
      Json("{\"strokesPerTick\":3}"),
      Block,
      logger
    );

    Assert.Equal(3, read.StrokesPerTick);
    Assert.Empty(logger.Errors);
  }
}
