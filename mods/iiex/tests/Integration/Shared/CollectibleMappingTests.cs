using System.Collections.Generic;
using ExpandedLib.Industry.MechanicalPower;
using ExpandedLib.Networks;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Forming.BlockEntities;
using IronIndustryExpanded.BlockStructures.Forming.Blocks;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>Pins one round trip behind the repo-wide collectible-mapping guard: <c>OnStoreCollectibleMappings</c> on the rolling mill's piece under the rolls.</summary>
public class CollectibleMappingTests {
  [Fact]
  public void The_rolling_mills_piece_under_the_rolls_maps_its_collectible() {
    var world = new TestWorld();
    var block = TestBlocks.Configure(
      new BlockRollingMill(),
      "iiex:forming-rollingmill-n",
      1,
      ("type", "rollingmill"),
      ("orientation", "n")
    );
    var pos = new BlockPos(0, 0, 0);
    var mill = new BlockEntityRollingMill();
    world.Place(pos, block, mill);
    // Initialize, not Attach: the container resolves its world off the API Initialize hands it.
    world.RegisterNetwork("mpshaft", n => new MpShaftNetwork(n));
    world.Initialize(mill);

    Item bloom = world.RegisterItem("iiex:stock-bloom");
    var piece = new ItemStack(bloom);

    Assert.True(
      mill.BeginPass(
        draft: 0.25f,
        width: 2f,
        length: 5f,
        tempC: 1100f,
        rollRadius: 3.7f,
        piece: piece
      )
    );

    var blockIdMapping = new Dictionary<int, AssetLocation>();
    var itemIdMapping = new Dictionary<int, AssetLocation>();
    mill.OnStoreCollectibleMappings(blockIdMapping, itemIdMapping);

    Assert.True(itemIdMapping.TryGetValue(bloom.Id, out AssetLocation? code));
    Assert.Equal(bloom.Code, code);
  }
}
