using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using ExpandedLib.Definitions;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.Molten;
using ExpandedLib.Registries;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockNetworkMolten;
using IronIndustryExpanded.BlockNetworkMolten.BlockEntities;
using IronIndustryExpanded.BlockNetworkMolten.Blocks;
using IronIndustryExpanded.BlockStructures.Furnaces;
using IronIndustryExpanded.BlockStructures.Furnaces.BlockEntities;
using IronIndustryExpanded.BlockStructures.Furnaces.Blocks;
using Newtonsoft.Json.Linq;
using NSubstitute;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The pouring flag of the blocks that draw a stream: set while a drain tick moves metal, clear on the first
/// tick that moves none, saved with the metal and temperature, and declared by every block whose entity pours.</summary>
public class MoltenPouringTests {
  private const string Iron = "game:ingot-iron";

  private static TestWorld NewWorld() {
    var world = new TestWorld();
    world.RegisterItem(Iron, 1500f);
    HearthRig.Register(world, "iiex:hearthmetal-pigiron", 70);
    return world;
  }

  private static ItemStack Metal(TestWorld world, float temp) =>
    MoltenMetal.CreateStack(world.World, Iron, temp)!;

  #region Canal tap

  private static BlockEntityMoltenCanalTap Tap(TestWorld world) {
    var be = new BlockEntityMoltenCanalTap {
      Pos = new BlockPos(0, 0, 0),
      Block = TestBlocks.Configure(
        new Block(),
        "smex:moltencanaltap-ns",
        3,
        ("type", "tap"),
        ("orientation", "ns")
      ),
    };
    world.Attach(be);
    be.Block.Attributes = new JsonObject(new JObject { ["drainSpeed"] = 10f });
    return be;
  }

  private static void ServerTick(BlockEntityMoltenCanalTap be) =>
    ReflectionHelpers.Invoke(be, "OnServerTick", 1f);

  [Fact]
  public void Tap_PouringFollowsDrain() {
    var world = NewWorld();
    var be = Tap(world);
    be.IsLadle = true;
    be.PushMetal(15, Metal(world, 1400f), world.World);
    Assert.False(be.Pouring);

    ServerTick(be);
    Assert.True(be.Pouring);
    Assert.Equal(5, be.CellAmount);

    ServerTick(be);
    Assert.True(be.Pouring);
    Assert.Equal(0, be.CellAmount);

    ServerTick(be);
    Assert.False(be.Pouring);
  }

  [Fact]
  public void Tap_PouringFollowsDrainIntoAMold() {
    var world = NewWorld();
    var be = Tap(world);
    var block = TestBlocks.Configure(new Block(), "smex:toolmold-anvil", 60);
    world.Register(block);
    be.AddMold(new ItemStack(block));
    be.PushMetal(10, Metal(world, 1400f), world.World);

    ServerTick(be);
    Assert.True(be.Pouring);
    Assert.Equal(10, be.MoldCurrentUnits);

    ServerTick(be);
    Assert.False(be.Pouring);
  }

  [Fact]
  public void Tap_PouringSavesWithMetalAndTemperature() {
    var world = NewWorld();
    var src = Tap(world);
    src.IsLadle = true;
    src.PushMetal(15, Metal(world, 1400f), world.World);
    ServerTick(src);

    var tree = new TreeAttribute();
    src.ToTreeAttributes(tree);
    var restored = Tap(world);
    restored.FromTreeAttributes(tree, world.World);

    Assert.True(restored.Pouring);
    Assert.Equal(Iron, tree.GetString("streamMetal"));
    Assert.Equal(1400f, tree.GetFloat("streamTemperature"), 0);

    var again = new TreeAttribute();
    restored.ToTreeAttributes(again);
    Assert.Equal(Iron, again.GetString("streamMetal"));
    Assert.Equal(1400f, again.GetFloat("streamTemperature"), 0);
  }

  [Fact]
  public void Tap_ExchangeDropsTheMeshesBuiltForTheOldFacing() {
    var world = NewWorld();
    var be = Tap(world);
    foreach (var field in new[] { "_ladleMesh", "_moldMesh" })
      ReflectionHelpers.SetField(be, field, new MeshData());

    be.OnExchanged(be.Block);

    foreach (var field in new[] { "_ladleMesh", "_moldMesh" })
      Assert.Null(ReflectionHelpers.GetField(be, field));
  }

  #endregion

  #region Slope runner

  // Fails when the runner's declared lip leaves its drop cell: the stream starts over a cell the metal is not in.
  [Fact]
  public void SlopeRunner_SpoutLeavesFromTheDropCell() {
    var def = BlockMoltenCanalSlopeRunner.Definitions("iiex").First().ToJson();
    var spout = def["attributes"]![MoltenSpout.AttributeKey]!;
    float[] lip = [.. spout["lip"]!.Values<float>()];

    Assert.InRange(
      lip[2],
      16f * (BlockMoltenCanalSlopeRunner.Cells - 1),
      16f * BlockMoltenCanalSlopeRunner.Cells
    );
    Assert.InRange(lip[0], 7f, 9f);
    Assert.Equal(-1.6f, spout["landing"]!.Value<float>(), 2);
  }

  #endregion

  #region Flasks

  private static void AssertPouringFollowsFill(CastingCellScenes rig) {
    Assert.False(rig.Cell.Pouring);

    rig.FeedOneTick(25, 1300f);
    Assert.True(rig.Cell.Pouring);

    var tree = new TreeAttribute();
    rig.Cell.ToTreeAttributes(tree);
    Assert.Equal(CastingCellScenes.Metal, tree.GetString("streamMetal"));
    Assert.True(tree.GetFloat("streamTemperature") > 1000f);

    rig.FeedOneTick(0, 1300f);
    Assert.False(rig.Cell.Pouring);
  }

  // Fails when the flag is never cleared.
  [Fact]
  public void SmallFlask_PouringFollowsFill() {
    var rig = CastingCellScenes.RammedFull();
    rig.Interact(rig.PatternStack("plate", capacity: 600));

    AssertPouringFollowsFill(rig);
  }

  // Fails when the flag is never cleared.
  [Fact]
  public void LongFlask_PouringFollowsFill() {
    var rig = CastingCellScenes.RammedFullLongFlask();
    rig.Interact(
      rig.PatternStack("castslab", size: "longflask", capacity: 600)
    );

    AssertPouringFollowsFill(rig);
  }

  // Fails when the flag is never cleared.
  [Fact]
  public void FloorFlask_PouringFollowsFill() {
    var rig = CastingCellScenes.RammedFullFloorFlask();
    rig.Interact(
      rig.PatternStack("castslab", size: "floorflask", capacity: 600)
    );

    AssertPouringFollowsFill(rig);
  }

  // Fails when the flag stays set once the cavity is full and the pull refuses.
  [Fact]
  public void SmallFlask_FullCavityDoesNotPour() {
    var rig = CastingCellScenes.RammedFull();
    rig.Interact(rig.PatternStack("plate", capacity: 25));
    rig.FeedOneTick(25, 1300f);
    Assert.True(rig.Cell.Pouring);

    rig.FeedOneTick(25, 1300f);

    Assert.False(rig.Cell.Pouring);
  }

  #endregion

  #region Furnace tap

  private sealed class HoleHost : BlockEntity;

  private static FurnaceTapHole FurnaceTap(TestWorld world) {
    var host = new HoleHost {
      Pos = new BlockPos(0, 12, 0),
      Block = TestBlocks.Configure(
        new Block(),
        "iiex:furnace-coldblasthearth-n",
        1,
        ("side", "north")
      ),
    };
    world.Place(host.Pos, host.Block, host);
    world.Attach(host);
    return new FurnaceTapHole(host, () => BlockFacing.NORTH, () => null);
  }

  private static void StartBelow(TestWorld world, FurnaceTapHole tap) {
    var pos = tap.Pos.AddCopy(BlockFacing.NORTH.Opposite).DownCopy();
    var start = new BlockEntityMoltenCanalStart {
      Block = TestBlocks.Configure(
        new Block(),
        "smex:moltencanalstart-ns",
        2,
        ("type", "start"),
        ("orientation", "ns")
      ),
    };
    world.Place(pos, start.Block, start);
    world.Attach(start);
  }

  [Fact]
  public void FurnaceTap_NotPouringWithNoStart() {
    var world = NewWorld();
    var tap = FurnaceTap(world);
    tap.SetPlugged(false);

    Assert.Equal(0, tap.TryPourMetal(Metal(world, 1400f), 1400f));

    Assert.False(tap.Pouring);
  }

  [Fact]
  public void FurnaceTap_PouringFollowsAcceptedPour() {
    var world = NewWorld();
    var tap = FurnaceTap(world);
    StartBelow(world, tap);
    tap.SetPlugged(false);

    Assert.True(tap.TryPourMetal(Metal(world, 1400f), 1400f) > 0);
    Assert.True(tap.Pouring);

    tap.EndPour();
    Assert.False(tap.Pouring);
  }

  [Fact]
  public void FurnaceTap_PluggingEndsThePour() {
    var world = NewWorld();
    var tap = FurnaceTap(world);
    StartBelow(world, tap);
    tap.SetPlugged(false);
    tap.TryPourMetal(Metal(world, 1400f), 1400f);
    Assert.True(tap.Pouring);

    tap.SetPlugged(true);

    Assert.False(tap.Pouring);
  }

  [Fact]
  public void FurnaceTap_PourEndsWhenTheFurnaceStopsDraining() {
    var world = NewWorld();
    var tap = FurnaceTap(world);
    StartBelow(world, tap);
    tap.SetPlugged(false);
    tap.TryPourMetal(Metal(world, 1400f), 1400f);

    world.World.ElapsedMilliseconds.Returns(1000L);
    ReflectionHelpers.Invoke(tap, "EndStalePour");
    Assert.True(tap.Pouring);

    world.World.ElapsedMilliseconds.Returns(5000L);
    ReflectionHelpers.Invoke(tap, "EndStalePour");
    Assert.False(tap.Pouring);
  }

  #endregion

  #region Declaration

  private static readonly Assembly Iiex = typeof(IiexConfig).Assembly;

  [Fact]
  public void Spout_EveryPouringBlockDeclaresIt() {
    var pouring = ReflectionScan
      .GetCandidateTypes(Iiex)
      .Where(t =>
        typeof(IMoltenStreamSource).IsAssignableFrom(t) && !t.IsAbstract
      )
      .Select(t => EntityRegistry.KeyFor("iiex", t))
      .ToHashSet(StringComparer.Ordinal);
    Assert.NotEmpty(pouring);

    var missing = new List<string>();
    int seen = 0;
    foreach (var def in DefinitionGoldens.Collect("iiex", Iiex)) {
      if (def.ToJson() is not JObject json)
        continue;
      string? entity = json["entityClass"]?.Value<string>();
      if (entity == null || !pouring.Contains(entity))
        continue;
      seen++;
      var attributes = json["attributes"];
      if (
        attributes?[MoltenSpout.AttributeKey] is not JObject
        && attributes?[MoltenSpout.AttributeKey + "ByType"] is not JObject
      )
        missing.Add(def.Location.ToString());
    }

    Assert.True(seen >= 6, $"only {seen} pouring block defs found");
    Assert.True(missing.Count == 0, string.Join("\n  ", missing));
  }

  [Fact]
  public void Spout_ReadsTheAttribute() {
    var block = new Block {
      Attributes = new JsonObject(
        JObject.Parse(
          """{"moltenSpout":{"lip":[8,14,8],"landing":2,"width":1.5,"depth":1}}"""
        )
      ),
    };

    var spout = MoltenSpout.Of(block)!;

    Assert.Equal(new Vec3f(8f, 14f, 8f), spout.Lip);
    Assert.Equal(2f, spout.Landing);
    Assert.Equal(1.5f, spout.Width);
    Assert.Equal(1f, spout.Depth);
  }

  [Fact]
  public void Spout_MissingOrMalformedReadsNull() {
    Assert.Null(MoltenSpout.Of(new Block()));
    var shortLip = new Block {
      Attributes = new JsonObject(
        JObject.Parse("""{"moltenSpout":{"lip":[8,14],"landing":2}}""")
      ),
    };
    Assert.Null(MoltenSpout.Of(shortLip));
  }

  #endregion
}
