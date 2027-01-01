using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Testing;
using NSubstitute;
using PipesAndPowerExpanded.BlockStructures.Engine;
using PipesAndPowerExpanded.BlockStructures.Engine.BlockEntities;
using PipesAndPowerExpanded.BlockStructures.Engine.Blocks;
using Vintagestory.API.Common;
using Xunit;

namespace PipesAndPowerExpanded.Tests;

/// <summary>What an engine gives back when it is taken down: all it was paid, or, broken down, that
/// less the repair bill.</summary>
public class EngineRefundTests {
  private static Dictionary<string, int> Refund(
    string file,
    BlockEntityEngine engine,
    BlockEngine block,
    string metal,
    bool broken,
    IPlayer? by = null,
    bool blast = false
  ) {
    var rig = new ConstructionRigs.Rig(
      $"ppex/assets/ppex/blocktypes/engine/{file}.json",
      makeEntity: () => engine,
      metal: metal,
      domain: "ppex"
    );
    for (
      int stage = 1;
      stage
        < ConstructionRigs
          .Stages($"ppex/assets/ppex/blocktypes/engine/{file}.json")
          .Count;
      stage++
    )
      rig.Pay(stage);
    engine.Block = block;
    ReflectionHelpers.SetField(engine, "<IsBroken>k__BackingField", broken);

    if (blast) {
      block.EntityClass = "Engine";
      block.OnBlockExploded(
        rig.World.World,
        engine.Pos,
        engine.Pos,
        EnumBlastType.RockBlast,
        null
      );
    } else
      engine.OnBlockBroken(by);

    return rig
      .Drops.GroupBy(s => s.Collectible.Code.Path)
      .ToDictionary(g => g.Key, g => g.Sum(s => s.StackSize));
  }

  private static Dictionary<string, int> Watt(string metal, bool broken) =>
    Refund(
      "watt",
      new BlockEntityEngineWatt(),
      TestBlocks.Configure(
        new BlockEngineWatt(),
        "ppex:enginewatt-north",
        20,
        ("side", "north")
      ),
      metal,
      broken
    );

  private static Dictionary<string, int> Cornish(string metal, bool broken) =>
    Refund(
      "cornish",
      new BlockEntityEngineCornish(),
      TestBlocks.Configure(
        new BlockEngineCornish(),
        "ppex:enginecornish-north",
        20,
        ("side", "north")
      ),
      metal,
      broken
    );

  [Fact]
  public void A_creative_player_gets_nothing_from_a_broken_down_engine() {
    var creative = Substitute.For<IPlayer>();
    creative.WorldData.CurrentGameMode.Returns(EnumGameMode.Creative);

    Assert.Empty(
      Refund(
        "watt",
        new BlockEntityEngineWatt(),
        TestBlocks.Configure(
          new BlockEngineWatt(),
          "ppex:enginewatt-north",
          20,
          ("side", "north")
        ),
        "iron",
        true,
        creative
      )
    );
  }

  [Theory]
  [InlineData("iron")]
  [InlineData("steel")]
  public void A_broken_down_engine_keeps_its_repair_bill(string metal) {
    foreach (var refund in new[] { Watt, Cornish }) {
      var sound = refund(metal, false);
      var broken = refund(metal, true);

      Assert.Equal(
        sound["metalplate-" + metal] - 4,
        broken.GetValueOrDefault("metalplate-" + metal)
      );
      Assert.Equal(sound["rod-" + metal] - 2, broken["rod-" + metal]);
      Assert.Equal(
        sound["metalnailsandstrips-" + metal],
        broken["metalnailsandstrips-" + metal]
      );
      Assert.Equal(sound["burnedbrick-fire"], broken["burnedbrick-fire"]);
    }
  }

  // Fails when only an engine taken down by hand loses the bill.
  [Fact]
  public void A_blast_takes_the_repair_bill_off_a_broken_down_engine() {
    Dictionary<string, int> Blown(bool broken) =>
      Refund(
        "watt",
        new BlockEntityEngineWatt(),
        TestBlocks.Configure(
          new BlockEngineWatt(),
          "ppex:enginewatt-north",
          20,
          ("side", "north")
        ),
        "iron",
        broken,
        blast: true
      );

    var sound = Blown(false);
    var broken = Blown(true);

    Assert.Equal(
      sound["metalplate-iron"] - 4,
      broken.GetValueOrDefault("metalplate-iron")
    );
    Assert.Equal(sound["rod-iron"] - 2, broken["rod-iron"]);
  }
}
