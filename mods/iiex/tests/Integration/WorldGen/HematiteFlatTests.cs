using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ExpandedLib.Testing;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.GameContent;
using Vintagestory.ServerMods;
using Xunit;

namespace IronIndustryExpanded.Tests.WorldGen;

/// <summary>The hematite flat deposit file on exlib's seam generator, run against a column of host rock.</summary>
public class HematiteFlatTests {
  private const int SeaLevel = 128;
  private const int RockTop = 130;
  private const string Seam = "iiex:seamore-massivehematite";
  private static readonly string[] Hosts = ["limestone", "claystone"];

  private static DepositVariant Variant() {
    string path = Path.Combine(
      RepoPaths.Assets("iiex"),
      "worldgen",
      "seams",
      "hematite-flat.json"
    );
    DepositVariant variant = JsonConvert.DeserializeObject<DepositVariant[]>(
      File.ReadAllText(path)
    )![0];
    variant.fromFile = "hematite-flat.json";
    return variant;
  }

  private static TestWorld World(string? setting = null) {
    var world = new TestWorld();
    world.World.SeaLevel.Returns(SeaLevel);
    world.Api.WorldManager.RegionSize.Returns(512);
    int id = 1;
    foreach (string rock in Hosts) {
      world.Register(Block($"game:rock-{rock}", id++, EnumBlockMaterial.Stone));
    }
    world.Register(Block(Seam, id, EnumBlockMaterial.Ore));
    if (setting != null)
      world.Config.Tree.SetString("iiexBulkOre", setting);
    return world;
  }

  private static Block Block(string code, int id, EnumBlockMaterial material) {
    Block block = TestBlocks.Configure(new Block(), code, id);
    block.BlockMaterial = material;
    return block;
  }

  private static DepositGeneratorBase Generator(
    TestWorld world,
    DepositVariant variant
  ) {
    Type type = typeof(ExpandedLib.ExpandedLibModSystem).Assembly.GetType(
      "ExpandedLib.WorldGen.SeamDepositGenerator"
    )!;
    var generator = (DepositGeneratorBase)
      Activator.CreateInstance(
        type,
        world.Api,
        variant,
        new LCGRandom(1),
        NormalizedSimplexNoise.FromDefaultOctaves(2, 0.05, 0.8, 99)
      )!;
    generator.Init();
    return generator;
  }

  private static ProPickWorkSpace.DummyChunk[] RockColumn(int host) {
    var map = Substitute.For<IMapChunk>();
    var heights = new ushort[1024];
    Array.Fill(heights, (ushort)RockTop);
    map.WorldGenTerrainHeightMap.Returns(heights);
    map.RainHeightMap.Returns(heights);
    var chunks = new ProPickWorkSpace.DummyChunk[8];
    for (int i = 0; i < chunks.Length; i++)
      chunks[i] = new ProPickWorkSpace.DummyChunk(32) {
        MapChunk = map,
        chunkY = i,
      };
    for (int y = 1; y <= RockTop; y++)
      for (int idx = 0; idx < 1024; idx++)
        ((IServerChunk)chunks[y / 32]).Data.SetBlockUnsafe(
          (y % 32) * 1024 + idx,
          host
        );
    return chunks;
  }

  // The y of every seam block written into the column.
  private static List<int> SeamYs(
    ProPickWorkSpace.DummyChunk[] chunks,
    int seamId
  ) {
    var ys = new List<int>();
    for (int y = 0; y < chunks.Length * 32; y++)
      for (int idx = 0; idx < 1024; idx++)
        if (
          ((IServerChunk)chunks[y / 32]).Data.GetBlockIdUnsafe(
            (y % 32) * 1024 + idx
          ) == seamId
        )
          ys.Add(y);
    return ys;
  }

  private static List<int> Generate(
    string host = "limestone",
    Action<DepositVariant>? tweak = null
  ) {
    using TestWorld world = World();
    DepositVariant variant = Variant();
    tweak?.Invoke(variant);
    DepositGeneratorBase generator = Generator(world, variant);
    ProPickWorkSpace.DummyChunk[] chunks = RockColumn(
      world.World.GetBlock(new AssetLocation($"game:rock-{host}"))!.BlockId
    );
    var sub = new Dictionary<BlockPos, DepositVariant>();
    generator.GenDeposit(
      Substitute.For<IBlockAccessor>(),
      chunks,
      0,
      0,
      new BlockPos(16, 100, 16),
      ref sub
    );
    return SeamYs(
      chunks,
      world.World.GetBlock(new AssetLocation(Seam))!.BlockId
    );
  }

  // Fails when the file's footprint or world scale are not read: the generator logs the error and places nothing.
  [Fact]
  public void The_file_loads_on_the_generator_with_the_pages_lens() {
    using TestWorld world = World();

    DepositGeneratorBase generator = Generator(world, Variant());

    Assert.Equal(40f, generator.GetMaxRadius());
    Assert.Equal(0.0012f, Variant().TriesPerChunk, 6);
  }

  // Fails when the dip rises above 0.1: the flat lies at a slope and its blocks span more than its thickness plus 0.1 of the run.
  [Fact]
  public void The_flat_lies_nearly_level() {
    JToken dip = Variant().Attributes!.Token!["dip"]!;
    List<int> ys = Generate();

    Assert.InRange((double)dip["avg"]! + (double)dip["var"]!, 0, 0.1);
    Assert.NotEmpty(ys);
    Assert.InRange(ys.Max() - ys.Min(), 0, 11);
  }

  // Fails when the depth leaves 12 to 40 below the surface: the flat then outcrops or lies under the seams' band.
  [Fact]
  public void The_flat_lies_twelve_to_forty_below_the_surface() {
    List<int> ys = Generate();

    Assert.NotEmpty(ys);
    Assert.InRange(ys.Min(), RockTop - 40 - 7, RockTop);
    Assert.InRange(ys.Max(), 0, RockTop - 12 + 4);
  }

  // Fails when the host list gains claystone or loses limestone.
  [Fact]
  public void The_flat_replaces_only_limestone() {
    Assert.NotEmpty(Generate());
    Assert.Empty(Generate("claystone"));
  }

  // Fails when the multiplier is ignored: off still writes a flat, rich keeps 0.0012 tries.
  [Theory]
  [InlineData("off", 0f)]
  [InlineData("sparse", 0.0006f)]
  [InlineData("normal", 0.0012f)]
  [InlineData("rich", 0.0024f)]
  public void The_bulk_ore_setting_multiplies_the_tries(
    string setting,
    float tries
  ) {
    using TestWorld world = World(setting);
    DepositVariant variant = Variant();

    Generator(world, variant);

    Assert.Equal(tries, variant.TriesPerChunk, 6);
  }
}
