using System;
using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using Newtonsoft.Json.Linq;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;

namespace ExpandedLib.Tests;

public class StructureStandingTests {
  private sealed class Entity : BlockEntity;

  private static Block Declaring(string name, bool construction) =>
    new() {
      Code = new AssetLocation("test", name),
      BlockEntityBehaviors = construction
        ? [new BlockEntityBehaviorType { Name = "ExRightClickConstructable" }]
        : [],
    };

  private static BlockEntity Built(
    BlockEntity entity,
    int stage,
    params string[] names
  ) {
    entity.Block = Declaring("built", construction: true);
    var behaviour = new ExRightClickConstructable(entity);
    ReflectionHelpers.SetField(
      behaviour,
      "rcc",
      new ExRightClickConstruction {
        Stages = [.. names.Select(n => new ExConstructionStage { Name = n })],
        CurrentCompletedStage = stage,
      }
    );
    entity.Behaviors.Add(behaviour);
    return entity;
  }

  private static readonly string[] Names = ["placed", "axle", "rim"];

  // A core and one wall cell, stood and left to the entity's own monitor.
  private static BlockEntityMultiblock Stand(TestWorld world, bool complete) {
    var furnace = new BlockEntityMultiblock { Pos = new BlockPos(1, 1, 1) };
    Block core = TestBlocks.Configure(
      new Block(),
      "exlib:teststand-n",
      1,
      ("side", "n")
    );
    core.Attributes = new JsonObject(
      JToken.Parse(
        """
        { "multiblockStructure": {
          "blockNumbers": { "exlib:teststand*": 1, "exlib:testbrick*": 2 },
          "offsets": [ { "x": 0, "y": 0, "z": 0, "w": 1 }, { "x": 1, "y": 0, "z": 0, "w": 2 } ] } }
        """
      )
    );
    world.Place(furnace.Pos, core, furnace);
    world.Initialize(furnace);
    var rig = StructureRig.Around(world, furnace);
    if (complete)
      rig.Raise();
    Assert.Equal(complete, rig.AwaitCompletion());
    return furnace;
  }

  [Theory]
  [InlineData(0, false, StructureState.Unbuilt)]
  [InlineData(1, false, StructureState.Building)]
  [InlineData(2, true, StructureState.Built)]
  public void The_standing_follows_the_stage_paid(
    int stage,
    bool built,
    StructureState state
  ) {
    var standing = StructureStanding.Of(Built(new Entity(), stage, Names));
    Assert.Equal(built, standing.IsBuilt);
    Assert.Equal(stage, standing.StageIndex);
    Assert.Equal(state, standing.State);
    Assert.True(standing.Reached("placed"));
    Assert.Equal(stage >= 1, standing.Reached("axle"));
    Assert.Equal(stage >= 2, standing.Reached("rim"));
  }

  [Fact]
  public void No_entity_reads_unbuilt() {
    var standing = StructureStanding.Of(null);
    Assert.False(standing.IsBuilt);
    Assert.False(standing.Reached("axle"));
    Assert.Equal(StructureState.Unbuilt, standing.State);
  }

  [Fact]
  public void A_block_declaring_no_construction_is_built() {
    var standing = StructureStanding.Of(
      new Entity { Block = Declaring("bare", construction: false) }
    );
    Assert.True(standing.IsBuilt);
    Assert.True(standing.Reached("axle"));
    Assert.Equal(0, standing.StageIndex);
    Assert.Equal(StructureState.Built, standing.State);
  }

  [Fact]
  public void A_declared_construction_with_no_behaviour_is_unbuilt() {
    var standing = StructureStanding.Of(
      new Entity { Block = Declaring("declared", construction: true) }
    );
    Assert.False(standing.IsBuilt);
    Assert.False(standing.Reached("axle"));
  }

  [Fact]
  public void A_missing_block_is_unbuilt() {
    Block block = Declaring("gone", construction: false);
    block.IsMissing = true;

    var standing = StructureStanding.Of(new Entity { Block = block });

    Assert.False(standing.IsBuilt);
    Assert.False(standing.Reached("axle"));
  }

  [Fact]
  public void A_client_entity_over_air_is_unbuilt() {
    using var world = new TestWorld();
    world.Api.Side.Returns(EnumAppSide.Client);
    var entity = new Entity {
      Block = Declaring("over-air", construction: false),
      Pos = new BlockPos(1, 1, 1),
      Api = world.Api,
    };

    Assert.False(StructureStanding.Of(entity).IsBuilt);
  }

  [Fact]
  public void An_entity_with_no_block_is_unbuilt() =>
    Assert.False(StructureStanding.Of(new Entity()).IsBuilt);

  // A loaded entity holds its saved stage before the behaviour has its stages.
  [Fact]
  public void An_uninitialised_behaviour_is_unbuilt_at_no_stage() {
    var standing = StructureStanding.Of(Built(new Entity(), 2));
    Assert.False(standing.IsBuilt);
    Assert.Equal(0, standing.StageIndex);
    Assert.False(standing.Reached("axle"));
  }

  [Theory]
  [InlineData(0, false)]
  [InlineData(1, true)]
  [InlineData(2, true)]
  public void A_loaded_stage_reaches_the_declared_names_before_Initialize(
    int stage,
    bool axle
  ) {
    BlockEntity entity = Built(new Entity(), stage);
    entity.Block.BlockEntityBehaviors[0].properties = JsonObject.FromJson(
      """{"stages":[{"name":"placed"},{"name":"axle"},{"name":"rim"}]}"""
    );

    var standing = StructureStanding.Of(entity);

    Assert.Equal(axle, standing.Reached("axle"));
    Assert.False(standing.IsBuilt);
    Assert.Equal(0, standing.StageIndex);
    Assert.Equal(StructureState.Unbuilt, standing.State);
  }

  [Theory]
  [InlineData(2, false, StructureState.Incomplete)]
  [InlineData(2, true, StructureState.Built)]
  [InlineData(1, false, StructureState.Building)]
  public void A_multiblock_with_parts_missing_is_incomplete_once_built(
    int stage,
    bool complete,
    StructureState state
  ) {
    using var world = new TestWorld();
    BlockEntityMultiblock furnace = Stand(world, complete);
    Built(furnace, stage, Names);
    Assert.Equal(state, StructureStanding.Of(furnace).State);
    Assert.Equal(stage == 2, StructureStanding.Of(furnace).IsBuilt);
  }

  [Fact]
  public void The_fake_completes_the_stages_the_block_declares() {
    Block block = Declaring("faked", construction: true);
    block.BlockEntityBehaviors[0].properties = JsonObject.FromJson(
      """{"stages":[{"name":"placed"},{"name":"axle"},{"name":"rim"}]}"""
    );
    var entity = new Entity { Block = block };

    RccFake.Complete(entity);

    var standing = StructureStanding.Of(entity);
    Assert.True(standing.IsBuilt);
    Assert.Equal(2, standing.StageIndex);
    Assert.True(standing.Reached("axle"));
  }

  private static (TestWorld World, Entity Entity) InWorld(
    string code,
    int stage = 2
  ) {
    var world = new TestWorld();
    var entity = new Entity();
    Built(entity, stage, Names);
    entity.Block = Declaring(code, construction: true);
    entity.Pos = new BlockPos(1, 1, 1);
    entity.Api = world.Api;
    return (world, entity);
  }

  [Fact]
  public void An_unknown_stage_throws_in_a_test_world() {
    var (world, entity) = InWorld("throwing");
    using var _ = world;
    var standing = StructureStanding.Of(entity);
    var thrown = Assert.Throws<InvalidOperationException>(() =>
      standing.Reached("hub")
    );
    Assert.Contains("'hub'", thrown.Message);
  }

  [Theory]
  [InlineData(1, false)]
  [InlineData(2, true)]
  public void An_unknown_stage_in_play_is_as_built_and_logged_once(
    int stage,
    bool built
  ) {
    var (world, entity) = InWorld($"playing{stage}", stage);
    using var _ = world;
    world.Api.ObjectCache.Remove(StructureStanding.TestWorldKey);
    world.Log.Expect(EnumLogType.Warning, "no construction stage 'hub'");
    var standing = StructureStanding.Of(entity);
    Assert.Equal(built, standing.Reached("hub"));
    Assert.Equal(built, standing.Reached("hub"));
    Assert.Single(
      world.Log.Warnings,
      w => w.Contains("no construction stage 'hub'", StringComparison.Ordinal)
    );
  }
}
