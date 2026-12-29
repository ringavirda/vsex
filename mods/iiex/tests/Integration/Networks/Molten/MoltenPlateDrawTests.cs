using System;
using System.IO;
using System.Linq;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockNetworkMolten.BlockEntities;
using IronIndustryExpanded.BlockNetworkMolten.Blocks;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>A canal joint's plate as the loaded game draws it: the cast plate in cast iron, the forged one in wrought sheet, one layer thick.</summary>
[Collection(ItemViewsCollection.Name)]
public class MoltenPlateDrawTests(MoltenPlateDrawTests.DrawWorld shared)
  : IClassFixture<MoltenPlateDrawTests.DrawWorld> {
  /// <summary>One loaded game that tesselates, shared by every case.</summary>
  public sealed class DrawWorld : IDisposable {
    public TestWorld World { get; } = Load();

    private static TestWorld Load() {
      var world = new TestWorld { ClientTesselates = true };
      try {
        world.LoadAsGame([RepoPaths.Mod("iiex")]);
      } finally {
        ItemViewsCollection.Reseed();
      }
      return world;
    }

    public void Dispose() => World.Dispose();
  }

  private static int _row;

  private DrawnCell Drawn(string forgedLetters) {
    TestWorld world = shared.World;
    BlockPos pos = new(
      8 + 16 * System.Threading.Interlocked.Increment(ref _row),
      8,
      8
    );
    Block block = world.World.GetBlock(
      new AssetLocation("iiex:molten-canal-straight-red-ns")
    );
    var be = new BlockEntityMoltenCanal { Pos = pos, Block = block };
    world.Place(pos, block, be);
    world.Initialize(be);
    var tree = new TreeAttribute();
    tree.SetString("plate", "n");
    tree.SetString("forgedplate", forgedLetters);
    be.FromTreeAttributes(tree, world.World);
    return DrawnCell.Of(world, pos);
  }

  private static PooledMesh PlateOf(DrawnCell cell) =>
    cell.Meshes.Where(m => !m.FromBlock).Last();

  private static double Thickness(PooledMesh m) {
    var z = Enumerable
      .Range(0, m.Mesh.VerticesCount)
      .Select(i => (double)m.Mesh.xyz[i * 3 + 2])
      .ToArray();
    return z.Max() - z.Min();
  }

  // Fails when the forged plate in a canal is tesselated from the cast plate's shape (mutant: forged forced false in
  // BlockEntityMoltenCanal.OnTesselation), which draws it two voxels thick in cast iron.
  [Fact]
  public void A_forged_plate_is_drawn_one_layer_thick_and_a_cast_plate_two() {
    DrawnCell cast = Drawn("");
    DrawnCell forged = Drawn("n");

    Assert.Null(cast.Threw);
    Assert.Null(forged.Threw);
    Assert.Equal(2 / 16.0, Thickness(PlateOf(cast)), 0.001);
    Assert.Equal(1 / 16.0, Thickness(PlateOf(forged)), 0.001);
  }

  // Fails when a plate's mesh is cached under its face alone (mutant: key (plate, false)): a cell whose plate at the
  // same face turns from cast to forged keeps drawing the cast mesh.
  [Fact]
  public void A_plate_changed_from_cast_to_forged_is_redrawn_forged() {
    TestWorld world = shared.World;
    DrawnCell first = Drawn("");
    var server = (BlockEntityMoltenCanal)world.GetBlockEntity(first.Pos)!;
    ClientTwin twin = ClientTwin.Stand(world, server)[0];
    Assert.Equal(2 / 16.0, Thickness(PlateOf(DrawnCell.Of(twin))), 0.001);
    var tree = new TreeAttribute();
    tree.SetString("plate", "n");
    tree.SetString("forgedplate", "n");
    server.FromTreeAttributes(tree, world.World);
    server.MarkDirty();
    Assert.True(twin.Sync());

    DrawnCell second = DrawnCell.Of(twin);

    Assert.Equal(1 / 16.0, Thickness(PlateOf(second)), 0.001);
  }

  // Fails when the canal does not declare the forged plate's texture key (mutant: no `iron5` in the canal's
  // texture set), which draws the forged plate white.
  [Fact]
  public void Every_texture_key_the_forged_plate_shape_uses_is_declared_by_the_canal() {
    Block block = shared.World.World.GetBlock(
      new AssetLocation("iiex:molten-canal-straight-red-ns")
    );
    string path = Path.Combine(
      RepoPaths.Mod("iiex"),
      "assets/iiex/shapes/molten/canal/plate-forged.json"
    );
    string[] keys = System
      .Text.RegularExpressions.Regex.Matches(
        File.ReadAllText(path),
        "\"texture\"\\s*:\\s*\"#([^\"]+)\""
      )
      .Select(m => m.Groups[1].Value)
      .Distinct()
      .ToArray();

    Assert.NotEmpty(keys);
    foreach (string key in keys)
      Assert.True(
        block.Textures.ContainsKey(key),
        $"the canal declares no texture '{key}'"
      );
  }

  // Fails when both plates share one selection and collision box (mutant: the forged box z from 13/16 and 14/16),
  // which stands the forged plate's outline three voxels deep.
  [Theory]
  [InlineData("", 2)]
  [InlineData("n", 1)]
  public void A_plate_is_selected_and_collided_as_deep_as_its_kind(
    string forgedLetters,
    int voxels
  ) {
    DrawnCell cell = Drawn(forgedLetters);
    var canal = (BlockMoltenCanal)
      shared.World.World.BlockAccessor.GetBlock(cell.Pos);

    Cuboidf selection = canal
      .GetSelectionBoxes(shared.World.World.BlockAccessor, cell.Pos)
      .Last();
    Cuboidf collision = canal
      .GetCollisionBoxes(shared.World.World.BlockAccessor, cell.Pos)
      .Last();

    Assert.Equal(voxels / 16.0, selection.Length, 0.001);
    Assert.Equal(voxels / 16.0, collision.Length, 0.001);
  }
}
