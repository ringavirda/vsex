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

/// <summary>The ironstone deposit file on exlib's seam generator, run against a column of host rock.</summary>
public class IronstoneSeamTests {
  private const int SeaLevel = 128;
  private const int RockTop = 130;
  private const string Seam = "iiex:seamore-ironstone";
  private static readonly string[] Hosts =
  [
    "claystone",
    "shale",
    "sandstone",
    "conglomerate",
  ];

  private static DepositVariant Variant() {
    string path = Path.Combine(
      RepoPaths.Assets("iiex"),
      "worldgen",
      "seams",
      "ironstone.json"
    );
    DepositVariant variant = JsonConvert.DeserializeObject<DepositVariant[]>(
      File.ReadAllText(path)
    )![0];
    variant.fromFile = "ironstone.json";
    return variant;
  }

  private static TestWorld World(string? setting = null) {
    var world = new TestWorld();
    world.World.SeaLevel.Returns(SeaLevel);
    world.Api.WorldManager.RegionSize.Returns(512);
    int id = 1;
    foreach (string rock in Hosts) {
      world.Register(Block($"game:rock-{rock}", id++, EnumBlockMaterial.Stone));
      foreach (string grade in (string[])["poor", "medium"])
        world.Register(
          Block(
            $"game:ore-{grade}-limonite-{rock}",
            id++,
            EnumBlockMaterial.Ore
          )
        );
    }
    world.Register(Block(Seam, id++, EnumBlockMaterial.Ore));
    world.Register(
      Block("iiex:looseore-ironstone-free", id, EnumBlockMaterial.Stone)
    );
    if (setting != null)
      world.Config.Tree.SetString("iiexBulkOre", setting);
    return world;
  }

  private static Block Block(string code, int id, EnumBlockMaterial material) {
    Block block = TestBlocks.Configure(new Block(), code, id);
    block.BlockMaterial = material;
    return block;
  }

  internal static DepositGeneratorBase Generator(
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
    string? setting = null,
    Action<DepositVariant>? tweak = null,
    string? warning = null
  ) {
    using TestWorld world = World(setting);
    if (warning != null) {
      world.Log.Expect(EnumLogType.Warning, warning);
    }
    DepositVariant variant = Variant();
    tweak?.Invoke(variant);
    DepositGeneratorBase generator = Generator(world, variant);
    ProPickWorkSpace.DummyChunk[] chunks = RockColumn(
      world.World.GetBlock(new AssetLocation("game:rock-claystone"))!.BlockId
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

  // Fails when the file's footprint, layers or world scale are not read: the generator logs the error and places nothing.
  [Fact]
  public void The_file_loads_on_the_generator_with_the_pages_footprint() {
    using TestWorld world = World();

    DepositGeneratorBase generator = Generator(world, Variant());

    Assert.Equal(348.8f, generator.GetMaxRadius(), 1);
    Assert.Equal(0.005f, Variant().TriesPerChunk, 6);
  }

  // Fails when the file loses its roll, swell or dip spread: the bed is a plane of one thickness and one dip.
  [Fact]
  public void The_file_rolls_swells_and_draws_its_dip() {
    JToken attributes = Variant().Attributes!.Token!;

    Assert.Equal(7f, (float)attributes["roll"]!["amplitude"]!);
    Assert.Equal(100f, (float)attributes["roll"]!["wavelength"]!);
    Assert.InRange((float)attributes["swell"]!["amplitude"]!, 0.1f, 0.5f);
    Assert.Equal(0.1f, (float)attributes["dip"]!["var"]!);
    Assert.Equal(240f, (float)attributes["footprint"]!["run"]!["avg"]!);
    Assert.Equal(480f, (float)attributes["footprint"]!["strike"]!["avg"]!);
  }

  // Fails when the dip is 0: the seam lies flat and its blocks span only its thickness.
  [Fact]
  public void The_seam_generates_in_a_test_world_and_falls_with_its_dip() {
    List<int> ys = Generate();

    Assert.NotEmpty(ys);
    Assert.InRange(ys.Max() - ys.Min(), 6, 40);
  }

  // Fails when the host list is empty: no rock is a host and nothing is written.
  [Fact]
  public void The_seam_replaces_only_its_listed_hosts() {
    Assert.NotEmpty(Generate());
    Assert.Empty(
      Generate(
        tweak: v =>
          v.Attributes!.Token!["inBlock"]!["allowedVariants"] =
            new Newtonsoft.Json.Linq.JArray(),
        warning: "no blocks found"
      )
    );
  }

  // Fails when the multiplier is ignored: off still writes a seam, rich keeps 0.005 tries.
  [Theory]
  [InlineData("off", 0f)]
  [InlineData("sparse", 0.0025f)]
  [InlineData("normal", 0.005f)]
  [InlineData("rich", 0.01f)]
  public void The_bulk_ore_setting_multiplies_the_tries(
    string setting,
    float tries
  ) {
    using TestWorld world = World(setting);
    DepositVariant variant = Variant();

    Generator(world, variant);

    Assert.Equal(tries, variant.TriesPerChunk, 6);
  }

  // Fails when worldconfig.json has no playStyles array: the main menu's save list walks it for every mod that
  // declares a world setting and throws on a missing one.
  [Fact]
  public void The_world_config_declares_its_play_styles() {
    string path = Path.Combine(
      RepoPaths.Root,
      "mods",
      "iiex",
      "src",
      "worldconfig.json"
    );
    JObject config = JObject.Parse(File.ReadAllText(path));

    Assert.Equal(JTokenType.Array, config["playStyles"]?.Type);
    Assert.All(
      config["worldConfigAttributes"]!,
      a => Assert.False(string.IsNullOrEmpty((string?)a["default"]))
    );
  }

  // Fails when the setting is missing from worldconfig.json or its values drift from the file's worldScale.
  [Fact]
  public void The_world_creation_setting_offers_the_values_the_file_scales() {
    string path = Path.Combine(
      RepoPaths.Root,
      "mods",
      "iiex",
      "src",
      "worldconfig.json"
    );
    var attribute = Newtonsoft.Json.Linq.JObject.Parse(File.ReadAllText(path))[
      "worldConfigAttributes"
    ]!.Single(a => (string?)a["code"] == "iiexBulkOre");
    string[] offered = attribute["values"]!.Select(v => (string)v!).ToArray();
    var scale = Variant().Attributes!.Token!["worldScale"]!["values"]!;

    Assert.Equal(
      offered.OrderBy(v => v),
      scale
        .Select(p => ((Newtonsoft.Json.Linq.JProperty)p).Name)
        .OrderBy(v => v)
    );
    Assert.Equal("normal", (string?)attribute["default"]);
    Assert.True((bool)attribute["onlyDuringWorldCreate"]!);
  }
}
