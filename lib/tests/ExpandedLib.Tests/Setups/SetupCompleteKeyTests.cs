using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using ExpandedLib.Assembling;
using ExpandedLib.Blocks;
using ExpandedLib.DevTools;
using ExpandedLib.Networks;
using ExpandedLib.Scenarios;
using ExpandedLib.Testing;
using ExpandedLib.Tests.Scenarios.Live;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;

namespace ExpandedLib.Tests.Setups;

/// <summary>How a <c>complete</c> pays a stage that opens a port a fixed shaft already stands against.</summary>
[Collection("Setups")]
public class SetupCompleteKeyTests {
  private static readonly string[] Axis = ["ns", "we", "ud"];

  private sealed class LatchedPort : BEBehaviorNetworkMember {
    public LatchedPort(BlockEntity be)
      : base(be) {
      NetworkType = "test";
    }

    public override bool HasConnectorAt(
      IBlockAccessor world,
      BlockPos pos,
      BlockFacing face
    ) =>
      face == BlockFacing.WEST
      && Blockentity.GetBehavior<ExRightClickConstructable>()
        is { CurrentCompletedStage: >= 1 };

    public override bool DrawnConnectorAt(
      IBlockAccessor world,
      BlockPos pos,
      BlockFacing face
    ) => face == BlockFacing.WEST;
  }

  private sealed class PortedEntity : BlockEntity;

  private static SetupScene Build(int keys) =>
    SetupScene.Build(
      SetupFile.Parse(
        "{\"setup\": \"t\", \"description\": \"d\", \"mods\": [\"setupbare\"], \"steps\": ["
          + "{\"place\": {\"id\": \"host\", \"code\": \"setupbare:barehost\", \"at\": [0, 0, 0]}}"
          + "], \"seconds\": 10, \"record\": {}, \"pack\": {\"scope\": \"all\", \"gathered\": "
          + "{\"setupbare:barehost\": 1, \"game:stick\": 2, \"game:key\": "
          + keys
          + "}}}",
        "t.json"
      ),
      [
        Path.Combine(
          RepoPaths.Root,
          "lib",
          "tests",
          "ExpandedLib.Tests",
          "Setups",
          "Fixtures",
          "SetupBare"
        ),
      ],
      w => {
        w.RegisterItem("game:stick");
        w.RegisterItem("game:key");
      },
      w =>
        w.RegisterClass(
            "ExRightClickConstructable",
            typeof(ExRightClickConstructable)
          )
          .RegisterClass(
            "BlockEntityInteract",
            typeof(Vintagestory.GameContent.BlockBehaviorBlockEntityInteract)
          )
          .RegisterClass("SetupBareBlock", typeof(SetupBareBlock))
          .RegisterClass("SetupFitFrame", typeof(SetupFitFrame))
    );

  private static BEBehaviorAssembled Shaft(TestWorld world, BlockPos at) {
    world.RegisterNetwork("test", sys => new StubNetwork(sys));
    TestNetworkBlock[] family = TestNetworkBlock.Family(
      "test",
      "test:shaft",
      "Axis",
      Axis
    );
    foreach (TestNetworkBlock block in family) {
      block.Attributes = new JsonObject(
        JToken.Parse(
          """{"handAssembly":{"tool":"test:wrench-*","fastener":"game:key","perJoint":2}}"""
        )
      );
      world.Register(block);
    }
    var entity = new OrientableNode {
      Orientation = "we",
      PossibleOrientations = Axis,
    };
    var record = new BEBehaviorAssembled(entity) { Fixed = true };
    entity.Behaviors.Add(record);
    world.Place(at, family.First(b => b.Orientation == "we"), entity);
    world.Initialize(entity);
    return record;
  }

  private static (BlockEntity Entity, BEBehaviorAssembled Shaft) Port(
    SetupScene scene
  ) {
    BlockPos at = scene.PositionOf("host");
    BlockEntity entity = scene.World.GetBlockEntity(at)!;
    entity.Behaviors.Add(new LatchedPort(entity));
    entity
      .GetBehavior<ExRightClickConstructable>()!
      .Construction.Stages[1]
      .OpensPorts = true;
    return (entity, Shaft(scene.World, at.AddCopy(BlockFacing.WEST)));
  }

  // Fails when OwedKeys returns nothing: the click is then short of the key and builds no stage.
  [Fact]
  public void A_stage_that_opens_a_port_on_a_shaft_lays_the_shafts_key() {
    using SetupScene scene = Build(2);
    (BlockEntity entity, BEBehaviorAssembled shaft) = Port(scene);

    scene.CompleteConstruction(entity, entity.Pos, "steps[1]");

    Assert.True(entity.GetBehavior<ExRightClickConstructable>()!.IsComplete);
    Assert.Equal(2, shaft.FastenerAt(BlockFacing.EAST)?.StackSize);
  }

  // Walks a live construction onto a shaft; returns the stacks the click was handed.
  private static List<string> LiveWalk(SetupPack? pack) {
    var fixture = new LiveFixture();
    TestWorld world = fixture.Test;
    world.RegisterItem("game:key");
    var at = new BlockPos(100, 50, 100);
    var block = TestBlocks.Configure(new Block(), "stub:ported", 5106);
    var entity = new PortedEntity { Block = block, Pos = at };
    entity.Initialize(world.Api);
    var behavior = new ExRightClickConstructable(entity);
    behavior.Initialize(
      world.Api,
      new JsonObject(JToken.Parse("""{"stages":[{},{"opensPorts":true}]}"""))
    );
    entity.Behaviors.Add(behavior);
    entity.Behaviors.Add(new LatchedPort(entity));
    world.Place(at, block, entity);
    Shaft(world, at.AddCopy(BlockFacing.WEST));
    fixture.Context.Player = (ScenarioPlayer)
      RuntimeHelpers.GetUninitializedObject(typeof(ScenarioPlayer));
    var local = new BlockPos(0, 0, 0);
    pack?.TakeStanding("stub:ported", local);
    fixture.Context.Pack = pack;
    var laid = new List<string>();

    ConstructionWalk
      .Walk(
        fixture.Context,
        local,
        behavior,
        null,
        null,
        new StepReport(),
        (
          BlockPos _,
          IReadOnlyList<ItemStack> supply,
          ItemStack? _,
          ItemStack? _,
          out string left,
          out ItemStack? toolLeft
        ) => {
          laid.AddRange(
            supply.Select(s => $"{s.Collectible.Code} x {s.StackSize}")
          );
          behavior.Construction.CurrentCompletedStage++;
          left = "";
          toolLeft = null;
          return true;
        }
      )
      .ToList();

    return laid;
  }

  private static SetupPack Gathered(int keys, string after = "") =>
    SetupPack.Start(
      LiveFixture
        .Case(
          "[]",
          "{\"pack\": {\"scope\": \"all\", \"gathered\": {\"game:key\": "
            + keys
            + "}"
            + after
            + "}}"
        )
        .Model,
      _ =>
        LiveFixture
          .Case(
            "[]",
            "{\"pack\": {\"scope\": \"all\", "
              + "\"ends\": {\"standing\": [\"stub:ported\"]}}}"
          )
          .Model
    );

  // Fails when the live walk lays a stage's materials without the shaft's key.
  [Fact]
  public void The_live_walk_supplies_the_shafts_key() {
    Assert.Equal(["game:key x 2"], LiveWalk(null));
  }

  // Fails when the live walk lays the keys without drawing them from the pack.
  [Fact]
  public void A_live_walk_draws_the_shafts_key_from_the_pack() {
    SetupPack pack = Gathered(3);

    LiveWalk(pack);

    Assert.Equal(1, pack.Held("game:key"));
  }

  // Fails when the live walk lays the keys without drawing them from the pack.
  [Fact]
  public void A_live_pack_short_of_the_shafts_key_fails_the_step() {
    var e = Assert.Throws<StepFailure>(() => LiveWalk(Gathered(1)));

    Assert.Contains("game:key", e.Message);
  }

  // Fails when the live walk draws keys for a construction the pack took standing.
  [Fact]
  public void A_live_walk_of_a_standing_construction_draws_no_key() {
    SetupPack pack = Gathered(1, ", \"after\": {\"exlib/setups/earlier\": 1}");

    Assert.Equal(["game:key x 2"], LiveWalk(pack));
    Assert.Equal(1, pack.Held("game:key"));
  }

  // Fails when the keys are laid without being drawn from the pack.
  [Fact]
  public void A_pack_short_of_the_shafts_key_fails_the_step() {
    using SetupScene scene = Build(1);
    (BlockEntity entity, _) = Port(scene);

    var e = Assert.Throws<InvalidOperationException>(() =>
      scene.CompleteConstruction(entity, entity.Pos, "steps[1]")
    );

    Assert.Contains("game:key", e.Message);
  }
}
