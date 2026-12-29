using System.Linq;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Furnaces;
using IronIndustryExpanded.BlockStructures.Furnaces.BlockEntities;
using IronIndustryExpanded.BlockStructures.Furnaces.Blocks;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.Tests;

/// <summary>A puddling furnace stood alone on its hearth block at (0, 16, 0), with no layout round it, and its bed.</summary>
internal static class PuddlingBed {
  /// <summary>A bare furnace on a hearth block facing <paramref name="side"/> in <paramref name="world"/>, or in a
  /// new world when none is given. The block carries no construction behaviour, so the furnace counts its hearth
  /// built.</summary>
  public static BlockEntityPuddlingFurnace Furnace(
    TestWorld? world = null,
    string side = "north"
  ) {
    world ??= new TestWorld();
    var furnace = new BlockEntityPuddlingFurnace {
      Pos = new BlockPos(0, 16, 0),
      Block = HearthBlock(side),
    };
    world.Place(furnace.Pos, furnace.Block, furnace);
    world.Attach(furnace);
    return furnace;
  }

  /// <summary>A furnace stood complete on its whole hearth layout at (0, 16, 0) facing <paramref name="side"/>, by the
  /// machine's own completion, with its hearth block in the anchor cell.</summary>
  /// <param name="side">The side the furnace faces.</param>
  /// <param name="world">The world the layout stands in, a server.</param>
  public static BlockEntityPuddlingFurnace Completed(
    out TestWorld world,
    string side = "north",
    BlockPos? anchor = null
  ) {
    var furnace = new BlockEntityPuddlingFurnace();
    StructureRig rig = FurnaceLayoutRig.Stand(
      furnace,
      BlockPuddlingHearth.Definitions("iiex").Single(),
      anchor ?? new BlockPos(0, 16, 0),
      "iiex:furnace-puddlinghearth",
      side
    );
    world = rig.World;
    world.Place(furnace.Pos, HearthBlock(side), furnace);
    return furnace;
  }

  // The hearth block with the one attribute of its definition the drawing reads.
  private static Block HearthBlock(string side) {
    Block block = TestBlocks.Configure(
      new BlockPuddlingHearth(),
      $"iiex:furnace-puddlinghearth-{side[0]}",
      1,
      ("type", "puddlinghearth"),
      ("side", side)
    );
    JToken glow = BlockPuddlingHearth.Definitions("iiex").Single().ToJson()[
      "attributes"
    ]!["heatGlow"]!;
    block.Attributes = new JsonObject(new JObject { ["heatGlow"] = glow });
    return block;
  }

  /// <summary>The bare bed of a furnace from <see cref="Furnace"/>.</summary>
  public static PuddlingHearth Bare() => Furnace().Hearth;
}
