using System;
using System.Linq;
using ExpandedLib.Definitions;
using ExpandedLib.Industry;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockNetworkMolten.BlockEntities;
using IronIndustryExpanded.BlockNetworkMolten.Blocks;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary><see cref="BlockMoltenCanal.OnPickBlock"/> on the red-brick canal's definitions: a
/// solidified canal picks the clean variant its drop and an empty canal give.</summary>
public class MoltenCanalPickTests(MoltenCanalPickWorld shared)
  : IClassFixture<MoltenCanalPickWorld> {
  // Fails when a solidified canal picks another variant than its clean drop, as its placed
  // orientation when no ns variant of its type exists.
  [Theory]
  [InlineData("straight", "we", "ns")]
  [InlineData("bend", "se", "nw")]
  [InlineData("tjunction", "nes", "esw")]
  [InlineData("tjunction", "wne", "esw")]
  public void A_solidified_canal_picks_the_clean_variant_an_empty_one_picks(
    string type,
    string placed,
    string clean
  ) {
    TestWorld world = shared.World;
    var solid = new BlockPos(64, 16, 64, 0);
    var empty = new BlockPos(66, 16, 64, 0);
    var canal = (BlockMoltenCanal)
      world.World.GetBlock(
        new AssetLocation($"iiex:molten-canal-{type}-red-{placed}")
      );
    var be = new BlockEntityMoltenCanal();
    world.Place(solid, canal, be).Attach(be);
    var tree = new TreeAttribute();
    tree.SetInt("cellAmount", 10);
    tree.SetString("cellMetalType", "game:ingot-iron");
    tree.SetFloat("cellTemperature", 20f);
    tree.SetBool("solidified", true);
    be.FromTreeAttributes(tree, world.World);
    var bare = new BlockEntityMoltenCanal();
    world.Place(empty, canal, bare).Attach(bare);
    Assert.True(be.Solidified, "the canal at solid is not solidified");

    ItemStack pick = canal.OnPickBlock(world.World, solid);

    Assert.Equal(
      $"iiex:molten-canal-{type}-red-{clean}",
      pick.Collectible.Code.ToString()
    );
    Assert.Equal(
      canal.OnPickBlock(world.World, empty).Collectible.Code,
      pick.Collectible.Code
    );
    Assert.Equal(
      canal.GetDrops(world.World, solid, null)[0].Collectible.Code,
      pick.Collectible.Code
    );
  }
}

/// <summary>The red-brick canal definitions stood up in a bare world, shared by every test of the class.</summary>
public sealed class MoltenCanalPickWorld : IDisposable {
  public TestWorld World { get; }

  public MoltenCanalPickWorld() {
    World = new TestWorld();
    World.RegisterClasses(
      typeof(BlockStructureFiller).Assembly,
      typeof(IndustryModule).Assembly,
      typeof(IronIndustryExpandedModSystem).Assembly
    );
    World.RegisterClass("Lockable", typeof(BlockBehaviorLockable));
    IndustryModule.RegisterNetworkTypes(World.Networks);
    foreach (ExBlockDef def in BlockMoltenCanal.Definitions("iiex"))
      foreach (DefinitionCodes.Registered variant in DefinitionCodes.Expand(def))
        if (variant.Code.Contains("-red-", StringComparison.Ordinal))
          World.DefineBlock(def, variant);
  }

  public void Dispose() => World.Dispose();
}
