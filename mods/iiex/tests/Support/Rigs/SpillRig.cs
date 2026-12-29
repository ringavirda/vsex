using ExpandedLib.Industry.Molten;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockNetworkMolten.BlockEntities;
using IronIndustryExpanded.BlockNetworkMolten.Blocks;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;

namespace IronIndustryExpanded.Tests;

/// <summary>The blocks a floor spill places: the puddle, the slag heap and vanilla's fire, with the puddle's block entity.</summary>
public static class SpillRig {
  public const int PuddleId = 960;
  public const int HeapId = 959;
  public const int FireId = 958;

  /// <summary>Registers <c>iiex:moltenpuddle</c>, <c>iiex:slagheap</c> and <c>game:fire</c> in <paramref name="world"/>.</summary>
  public static void Register(TestWorld world) {
    world.RegisterBlockEntityFactory("iiex.BlockEntityMoltenPuddle", NewPuddle);
    world.Register(Spilled(BlockMoltenPuddle.PuddleCode, PuddleId));
    world.Register(Spilled(BlockMoltenPuddle.HeapCode, HeapId));
    world.Register(TestBlocks.Configure(new Block(), "game:fire", FireId));
  }

  /// <summary>A solid block a spill reads as a cast floor, <c>iiex:castiron-floor-fire</c>.</summary>
  /// <param name="id">The block's id.</param>
  public static Block CastFloor(int id) {
    Block block = TestBlocks.Configure(
      new Block(),
      "iiex:castiron-floor-fire",
      id
    );
    block.Attributes = new JsonObject(
      new JObject { [MoltenSpill.FloorAttribute] = "cast" }
    );
    return block;
  }

  private static Block Spilled(AssetLocation code, int id) {
    Block block = TestBlocks.Configure(
      new BlockMoltenPuddle(),
      code.ToString(),
      id
    );
    block.EntityClass = "iiex.BlockEntityMoltenPuddle";
    return block;
  }

  private static BlockEntityMoltenPuddle NewPuddle() {
    var be = new BlockEntityMoltenPuddle();
    var cell = new BEBehaviorMoltenCell(be);
    be.Behaviors.Add(cell);
    cell.ConfigureFromFiller(
      null,
      null,
      new JsonObject(
        JToken.Parse($$"""{ "capacity": {{BlockMoltenPuddle.CellCapacity}} }""")
      )
    );
    return be;
  }
}
