using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Casting.Blocks;
using IronIndustryExpanded.BlockStructures.Engine.Blocks;
using IronIndustryExpanded.BlockStructures.Forming.Blocks;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>A block whose footprint is drawn turned says so at load when its definition gives no turn.</summary>
public class TurnedFootprintTests {
  // Fails when a class drops its load check, or the check passes a definition with no structureTurn or faults one
  // that states 0.
  [Theory]
  [InlineData(typeof(BlockSandCastingBed))]
  [InlineData(typeof(BlockSandCastingFloorFlask))]
  [InlineData(typeof(BlockSandCastingLongFlask))]
  [InlineData(typeof(BlockEngineWatt))]
  [InlineData(typeof(BlockEngineHorizontal))]
  [InlineData(typeof(BlockFastenerBench))]
  public void A_definition_without_a_turn_is_an_error(System.Type type) {
    using var world = new TestWorld();
    Block Load(string code, int id, string attributes) {
      var block = (Block)System.Activator.CreateInstance(type)!;
      block.Attributes = new JsonObject(JToken.Parse(attributes));
      TestBlocks.Configure(block, code, id, ("side", "n"));
      block.OnLoaded(world.Api);
      return block;
    }

    Load("iiex:stated-n", 1, """{ "structureTurn": 0 }""");
    Assert.Empty(world.Log.Errors);

    world.Log.Expect(EnumLogType.Error, "structureTurn");
    Load("iiex:silent-n", 2, "{}");
    Assert.Equal(
      "[iiex] iiex:silent-n has no 'structureTurn' attribute; its footprint stands at turn 0. State \"structureTurn\": 0 if it is drawn so.",
      Assert.Single(world.Log.Errors)
    );
  }
}
