using System.Collections.Generic;
using System.IO;
using System.Linq;
using ExpandedLib.Testing;
using Newtonsoft.Json;
using NSubstitute;
using Vintagestory.ServerMods;
using Xunit;

namespace IronIndustryExpanded.Tests.WorldGen;

/// <summary>Every block a shipped seam names exists for every host rock it replaces.</summary>
[Collection(ItemViewsCollection.Name)]
public class SeamHostTests {
  // Fails when a seam asks a host for a block the game lacks (mutant: "hosts" dropped from the ironstone
  // outcrop).
  [Fact]
  public void No_seam_warns_of_a_missing_block_in_any_host() {
    using TestWorld world = ItemViewsCollection.LoadIiex();
    world.World.SeaLevel.Returns(110);
    world.Api.WorldManager.RegionSize.Returns(512);
    string[] files = Directory.GetFiles(
      Path.Combine(RepoPaths.Assets("iiex"), "worldgen"),
      "*.json",
      SearchOption.AllDirectories
    );
    int before = world.Log.Warnings.Count();

    foreach (string file in Premise.NotEmpty(files, "worldgen files"))
      foreach (
        DepositVariant variant in JsonConvert.DeserializeObject<DepositVariant[]>(
          File.ReadAllText(file)
        )!
      ) {
        variant.fromFile = Path.GetFileName(file);
        IronstoneSeamTests.Generator(world, variant);
      }

    Assert.Empty(world.Log.Warnings.Skip(before));
  }
}
