using ExpandedLib.Structures;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Xunit;

namespace ExpandedLib.Tests;

/// <summary>The <c>structureTurn</c> attribute of a mega-block, read as <see cref="JsonObject"/> reads it.</summary>
public class StructureTurnTests {
  // Fails when the name is matched by case, or a string or a fraction is not read as AsInt reads it.
  [Theory]
  [InlineData("""{ "structureTurn": 90 }""", 90)]
  [InlineData("""{ "StructureTurn": 90 }""", 90)]
  [InlineData("""{ "structureturn": "180" }""", 180)]
  [InlineData("""{ "structureTurn": 90.7 }""", 90)]
  [InlineData("""{ "structureTurn": "half" }""", 0)]
  [InlineData("""{ "structureTurn": [90] }""", 0)]
  [InlineData("{}", 0)]
  public void The_structure_turn_is_read_as_json_objects_read(
    string attributes,
    int turn
  ) {
    var block = new Block { Attributes = JsonObject.FromJson(attributes) };

    Assert.Equal(turn, IFillerHost.AngleOf(block));
    Assert.Equal(turn, block.Attributes["structureTurn"].AsInt());
  }
}
