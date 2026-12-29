using System;
using System.Linq;
using ExpandedLib.Catalogues;
using ExpandedLib.Testing;
using IronIndustryExpanded.Tests.Setups;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.ServerMods;
using Xunit;

namespace IronIndustryExpanded.Tests.WorldGen;

/// <summary>The rocks of Geology Additions our seams take as hosts, read through the game's patch loader and
/// exlib's seam generator.</summary>
[Collection(SetupsCollection.Name)]
public sealed class OtherRockSeamTests : IDisposable {
  public void Dispose() {
    MaterialRoleSeeds.SeedIiexDefaults();
    FuelBedSeeds.SeedIiexFuels();
    FuelRoleProbe.Register();
    StockFormSeeds.SeedIiexStockForms();
    ProcessRouteSeeds.SeedIiexRoutes();
    CastingJobSeeds.SeedShared();
    MoldFitSeeds.SeedIiexMoldFits();
    PipeTestWorld.SeedTiers();
  }

  [Theory]
  [InlineData("ironstone", "mudstone", true)]
  [InlineData("ironstone", "siltstone", true)]
  [InlineData("ironstone", "dolostone", false)]
  [InlineData("ironstone", "claystone", true)]
  [InlineData("hematite-flat", "dolostone", true)]
  [InlineData("hematite-flat", "mudstone", false)]
  [InlineData("hematite-flat", "limestone", true)]
  public void With_geology_additions_its_sediments_host_our_seams(
    string seam,
    string rock,
    bool hosts
  ) => AssertHost(seam, rock, hosts, "geoaddons");

  // Fails when an entry of seam-hosts.json drops its dependsOn.
  [Theory]
  [InlineData("ironstone", "mudstone", false)]
  [InlineData("ironstone", "siltstone", false)]
  [InlineData("ironstone", "claystone", true)]
  [InlineData("hematite-flat", "dolostone", false)]
  [InlineData("hematite-flat", "limestone", true)]
  public void Without_it_a_rock_of_that_name_is_no_host(
    string seam,
    string rock,
    bool hosts
  ) => AssertHost(seam, rock, hosts, null);

  // A host carries the handbook's "found in" pair and counts in the pick's reading of a column of it.
  private static void AssertHost(
    string seam,
    string rock,
    bool hosts,
    string? mod
  ) {
    using var world = new TestWorld();
    world.World.SeaLevel.Returns(110);
    world.Api.WorldManager.RegionSize.Returns(512);
    if (mod != null)
      world.Mods.Add(mod, "1.0.0");
    world.LoadAssets(RepoPaths.Mod("iiex"));
    DepositVariant variant = world
      .Api.Assets.Get(new AssetLocation("iiex", $"worldgen/seams/{seam}.json"))
      .ToObject<DepositVariant[]>()[0];
    variant.fromFile = seam + ".json";
    variant.addHandbookAttributes = true;
    Block host = Rock(world, rock, 60001);
    // The seam's own rock stands beside one that is no host, so the deposit finds something to replace.
    if (!hosts)
      Rock(world, seam == "ironstone" ? "claystone" : "limestone", 60002);
    Block ore = world.Api.World.GetBlock(
      new AssetLocation(
        seam == "ironstone"
          ? "iiex:seamore-ironstone"
          : "iiex:seamore-massivehematite"
      )
    )!;

    DepositGeneratorBase generator = IronstoneSeamTests.Generator(
      world,
      variant
    );
    generator.GetPropickReading(
      new BlockPos(0, 100, 0),
      255,
      Enumerable.Repeat(host.BlockId, 128).ToArray(),
      out _,
      out double share
    );

    Assert.Equal(hosts ? 1 : 0, share, 3);
    Assert.Equal(
      hosts,
      host.Attributes?["hostRockFor"].AsArray<int>()?.Contains(ore.BlockId)
        == true
    );
  }

  private static Block Rock(TestWorld world, string rock, int id) {
    Block block = TestBlocks.Configure(new Block(), $"game:rock-{rock}", id);
    world.Register(block);
    return block;
  }
}
