using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.Molten;
using ExpandedLib.Testing;
using IronIndustryExpanded.Networks.Molten.Puddles;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;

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

  private sealed class Fire : BlockEntity { }

  /// <summary>Gives the registered <c>game:fire</c> its block entity, which keeps who lit it; call after
  /// <see cref="Register"/>.</summary>
  public static void KeepFireStarter(TestWorld world) {
    world.RegisterBlockEntityFactory(
      "test.Fire",
      () => {
        var fire = new Fire();
        fire.Behaviors.Add(new BEBehaviorBurning(fire));
        return fire;
      }
    );
    world.World.GetBlock(new AssetLocation("game:fire")).EntityClass =
      "test.Fire";
  }

  /// <summary>Readies a wooden floor whose fire keeps who lit it: planks in the free cells of the 3 by 3 under
  /// <paramref name="cell"/>, and all the blocks of a spill.</summary>
  public static void LayPlanks(TestWorld world, BlockPos cell) {
    Register(world);
    KeepFireStarter(world);
    Block planks = Planks(970);
    for (int x = -1; x <= 1; x++)
      for (int z = -1; z <= 1; z++)
        if (world.GetBlock(cell.AddCopy(x, -1, z)).Id == 0)
          world.Place(cell.AddCopy(x, -1, z), planks);
  }

  /// <summary>A solid <c>game:planks-oak</c>, a floor a spill sets on fire.</summary>
  /// <param name="id">The block's id.</param>
  public static Block Planks(int id) =>
    TestBlocks.Configure(
      new Block { BlockMaterial = EnumBlockMaterial.Wood },
      "game:planks-oak",
      id
    );

  /// <summary>The uid the first fire within three cells of <paramref name="cell"/>, on its level, is laid to; null with
  /// no fire there.</summary>
  public static string? FireStarter(TestWorld world, BlockPos cell) =>
    FireStarters(world, cell).FirstOrDefault();

  /// <summary>The uid of every fire within three cells of <paramref name="cell"/>, on its level.</summary>
  public static IEnumerable<string?> FireStarters(
    TestWorld world,
    BlockPos cell
  ) {
    for (int x = -3; x <= 3; x++)
      for (int z = -3; z <= 3; z++) {
        BlockPos at = cell.AddCopy(x, 0, z);
        if (world.GetBlock(at).Id == FireId)
          yield return (string?)
            ReflectionHelpers.GetField(
              world
                .Accessor.GetBlockEntity(at)!
                .GetBehavior<BEBehaviorBurning>()!,
              "startedByPlayerUid"
            );
      }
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
