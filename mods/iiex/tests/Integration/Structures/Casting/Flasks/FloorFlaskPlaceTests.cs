using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.Casting.Beds;
using IronIndustryExpanded.Structures.Crafting.DesignTable;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The floor flask's own refusal of a placement outside its pit.</summary>
public class FloorFlaskPlaceTests {
  private static readonly BlockPos At = new(48, 12, 48, 0);

  // Fails when the flask answers with the sand station's code instead of the pit diagrams'.
  [Fact]
  public void Placed_on_open_ground_it_is_refused_with_the_pit_diagrams_code() {
    var world = new TestWorld();
    var block = TestBlocks.Configure(
      new BlockSandCastingFloorFlask(),
      "iiex:casting-floorflask-floor-n",
      211,
      ("depth", "floor"),
      ("side", "n")
    );
    block.Attributes = new JsonObject(
      JObject.Parse("{\"pit\": {\"sand\": 2}}")
    );
    string failure = "";

    Assert.False(
      block.CanPlaceBlock(
        world.World,
        world.Player().Player,
        new BlockSelection { Position = At.Copy(), Face = BlockFacing.UP },
        ref failure
      )
    );
    Assert.Equal(ItemDiagram.BadPitCode, failure);
  }
}
