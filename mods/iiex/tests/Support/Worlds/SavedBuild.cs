using System.Collections.Generic;
using System.IO;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Forming;
using Newtonsoft.Json;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.API.Util;

namespace IronIndustryExpanded.Tests;

/// <summary>A build saved as a WorldEdit schematic, laid into a test world as a chunk load brings it back: every block
/// set, every block entity read from its saved tree, and only then each one initialised.</summary>
internal static class SavedBuild {
  /// <summary>Lays the schematic in <paramref name="file"/> into <paramref name="world"/> with its least corner at
  /// <paramref name="origin"/>.</summary>
  /// <param name="world">The world the build is laid into; the cells it covers are overwritten.</param>
  /// <param name="file">A schematic JSON file, as WorldEdit exports and the play recorder stores.</param>
  /// <param name="origin">The world cell of the schematic's cell 0,0,0; the saved trees hold positions relative to
  /// it as the save had them.</param>
  /// <returns>The cells of the block entities laid, in the order they were initialised.</returns>
  /// <remarks>A block code the world does not hold is left as air and its block entity skipped; a code the forming
  /// machines' facing migration maps is laid as the block it maps to.</remarks>
  public static List<BlockPos> Lay(
    TestWorld world,
    string file,
    BlockPos origin
  ) {
    var schematic = JsonConvert.DeserializeObject<BlockSchematic>(
      File.ReadAllText(file)
    )!;
    var blocks = new Dictionary<int, Block?>();
    foreach ((int id, AssetLocation code) in schematic.BlockCodes) {
      Block? block = world.World.GetBlock(Remapped(code));
      block?.OnLoaded(world.Api);
      blocks[id] = block;
    }
    for (int i = 0; i < schematic.Indices.Count; i++) {
      if (blocks[schematic.BlockIds[i]] is not { } block)
        continue;
      world.Place(At(origin, schematic.Indices[i]), block);
    }
    var laid = new List<BlockPos>();
    foreach ((uint index, string data) in schematic.BlockEntities) {
      BlockPos pos = At(origin, index);
      Block block = world.GetBlock(pos);
      if (world.NewBlockEntityFor(block) is not { } be)
        continue;
      TreeAttribute tree = schematic.DecodeBlockEntityData(data);
      tree.SetInt("posx", pos.X);
      tree.SetInt("posy", pos.InternalY);
      tree.SetInt("posz", pos.Z);
      world.Place(pos, block, be);
      be.FromTreeAttributes(tree, world.World);
      be.OnLoadCollectibleMappings(
        world.World,
        schematic.BlockCodes,
        schematic.ItemCodes,
        0,
        false
      );
      laid.Add(pos);
    }
    foreach (BlockPos pos in laid)
      world.Initialize(world.GetBlockEntity(pos)!);
    return laid;
  }

  private static AssetLocation Remapped(AssetLocation code) {
    foreach (var (saved, facing) in MachineFacingMigration.Mapped)
      if (code.Domain == "iiex" && code.Path == saved)
        return new AssetLocation("iiex", facing);
    return code;
  }

  private static BlockPos At(BlockPos origin, uint index) =>
    origin.AddCopy(
      (int)(index & 0x3ff),
      (int)((index >> 20) & 0x3ff),
      (int)((index >> 10) & 0x3ff)
    );
}
