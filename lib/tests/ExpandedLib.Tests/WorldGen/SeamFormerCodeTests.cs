using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using ExpandedLib.WorldGen;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.GameContent;
using Vintagestory.ServerMods;
using Xunit;

namespace ExpandedLib.Tests.WorldGen;

/// <summary>A map region saved under a renamed seam's former code.</summary>
public class SeamFormerCodeTests {
  private const string Code = "massivehematite";
  private const string Former = "hematite-flat";

  private static SeamWorldGen Pass(
    SeamRig rig,
    System.Action<DepositVariant>? tweak = null
  ) {
    DepositGeneratorRegistry.RegisterDepositGenerator<SeamDepositGenerator>(
      SeamDepositGenerator.Code
    );
    SeamFixtures.AddBlocks(rig);
    rig.World.Api.WorldManager.Seed.Returns(1);
    rig.World.Api.WorldManager.MapSizeY.Returns(256);
    DepositVariant variant = SeamFixtures.Variant("hematite-flat");
    variant.TriesPerChunk = 1;
    tweak?.Invoke(variant);
    var pass = new SeamWorldGen();
    pass.Load(rig.World.Api, [variant], 1);
    pass.initWorldGen();
    return pass;
  }

  private static IntDataMap2D Full() {
    int size = SeamRig.Region / TerraGenConfig.oreMapScale + 1;
    return new IntDataMap2D {
      Data = Enumerable.Repeat(255, size * size).ToArray(),
      Size = size,
      BottomRightPadding = 1,
    };
  }

  private static (IMapRegion, Dictionary<string, IntDataMap2D>) Region(
    params (string Key, IntDataMap2D Map)[] saved
  ) {
    var maps = saved.ToDictionary(s => s.Key, s => s.Map);
    var region = Substitute.For<IMapRegion>();
    region.OreMaps.Returns(maps);
    return (region, maps);
  }

  private static int SeamBlocksIn(SeamRig rig, SeamWorldGen pass) {
    int limestone = rig
      .World.World.GetBlock(new AssetLocation("game:rock-limestone"))!
      .BlockId;
    var chunks = rig.Chunks(hostAt: (_, _) => limestone);
    var request = Substitute.For<IChunkColumnGenerateRequest>();
    request.Chunks.Returns(chunks);
    pass.Generate(request);
    return SeamRig.Count(
      chunks,
      rig.World.World.GetBlock(
        new AssetLocation("iiex:ore-massivehematite")
      )!.BlockId
    );
  }

  // Fails when the pass does not read the former key: a chunk made in an old region gets no seam.
  [Fact]
  public void A_chunk_made_in_an_old_region_gets_the_seam() {
    using var rig = new SeamRig();
    var pass = Pass(rig);
    var (region, _) = Region((Former, Full()));
    rig.World.Api.WorldManager.GetMapRegion(0, 0).Returns(region);

    Assert.True(SeamBlocksIn(rig, pass) > 0);
  }

  private sealed class Pick : ItemProspectingPick {
    public PropickReading Probe(IWorldAccessor world, BlockPos pos) =>
      GenProbeResults(world, pos);
  }

  private sealed class Workspace(int[] column) : ProPickWorkSpace {
    public override int[] GetRockColumn(int posX, int posZ) => column;
  }

  private static void Field(object target, string name, object value) {
    for (var type = target.GetType(); type != null; type = type.BaseType) {
      var field = type.GetField(
        name,
        BindingFlags.Instance
          | BindingFlags.NonPublic
          | BindingFlags.Public
          | BindingFlags.DeclaredOnly
      );
      if (field != null) {
        field.SetValue(target, value);
        return;
      }
    }
    Assert.Fail("no field " + name);
  }

  // Fails when the region load event is not hooked: vanilla's pick reads no seam in an old region.
  // Fails when the former code is given a deposit of its own too: the pick lists the seam twice.
  [Fact]
  public void The_prospecting_pick_reads_the_seam_in_a_loaded_old_region() {
    using var rig = new SeamRig();
    var pass = Pass(rig);
    var (region, _) = Region((Former, Full()));
    pass.StartServerSide(rig.World.Api);
    rig.World.Api.Event.MapRegionLoaded += Raise.Event<MapRegionLoadedDelegate>(
      new Vec2i(0, 0),
      region
    );
    int limestone = rig
      .World.World.GetBlock(new AssetLocation("game:rock-limestone"))!
      .BlockId;
    var workspace = new Workspace(Enumerable.Repeat(limestone, 256).ToArray());
    pass.RegisterProspecting(workspace);
    rig.World.Mods.Register(new GenDeposits { Deposits = [] });
    var accessor = Substitute.For<IBlockAccessor>();
    accessor.RegionSize.Returns(SeamRig.Region);
    accessor.GetMapRegion(0, 0).Returns(region);
    accessor.GetTerrainMapheightAt(Arg.Any<BlockPos>()).Returns(150);
    var world = Substitute.For<IWorldAccessor>();
    world.BlockAccessor.Returns(accessor);
    var pick = new Pick();
    Field(pick, "api", rig.World.Api);
    Field(pick, "ppws", workspace);

    var readings = pick.Probe(world, new BlockPos(16, 0, 16)).OreReadings;

    Assert.Equal([Code], readings.Keys);
    Assert.True(readings[Code].TotalFactor > 0.9);
    Assert.Equal("block-iiex:ore-massivehematite", workspace.pageCodes[Former]);
    Assert.DoesNotContain(Former, workspace.depositsByCode.Keys);
  }

  // Fails when the former map overwrites the new one, or when the change is not saved.
  [Fact]
  public void The_former_map_is_read_only_where_the_new_one_is_missing() {
    using var rig = new SeamRig();
    var pass = Pass(rig);
    IntDataMap2D old = Full();
    IntDataMap2D current = Full();
    var (lacking, lackingMaps) = Region((Former, old));
    var (having, havingMaps) = Region((Former, old), (Code, current));
    var (neither, neitherMaps) = Region();

    pass.ReadFormerCodes(lacking);
    pass.ReadFormerCodes(having);
    pass.ReadFormerCodes(neither);

    Assert.Same(old, lackingMaps[Code]);
    Assert.Same(old, lackingMaps[Former]);
    Assert.True(lacking.DirtyForSaving);
    Assert.Same(current, havingMaps[Code]);
    Assert.False(having.DirtyForSaving);
    Assert.Empty(neitherMaps);
    Assert.False(neither.DirtyForSaving);
  }

  // Fails when the noise is seeded from the new code: an old world's new regions jump at the border.
  [Fact]
  public void A_new_region_gets_the_map_the_former_code_made() {
    using var rig = new SeamRig();
    var renamed = Pass(rig);
    var before = Pass(
      rig,
      v => {
        v.Code = Former;
        v.Attributes.Token["formerCode"]!.Parent!.Remove();
      }
    );
    var (now, nowMaps) = Region();
    var (then, thenMaps) = Region();

    renamed.OnMapRegionGen(now, 3, 5);
    before.OnMapRegionGen(then, 3, 5);

    Assert.Equal(thenMaps[Former].Data, nowMaps[Code].Data);
    Assert.Contains(nowMaps[Code].Data, v => v != 0);
  }
}
