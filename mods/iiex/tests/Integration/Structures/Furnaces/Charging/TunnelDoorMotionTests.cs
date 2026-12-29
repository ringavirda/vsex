using System;
using System.Linq;
using System.Numerics;
using ExpandedLib.Blocks;
using ExpandedLib.Definitions;
using ExpandedLib.Motion;
using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.Furnaces.BlastFurnace;
using IronIndustryExpanded.Structures.Furnaces.Charging;
using IronIndustryExpanded.Structures.Furnaces.Cupola;
using Newtonsoft.Json.Linq;
using NSubstitute;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;
using Xunit;
using Game = IronIndustryExpanded.Tests.PuddlingMotionTests.Game;

namespace IronIndustryExpanded.Tests;

/// <summary>The shaft furnaces' tunnel door on the motion layer: the poses it draws against the game's animator
/// run on the same clock.</summary>
public class TunnelDoorMotionTests {
  private const float Dt = 1f / 60f;

  private static string[] Parts(string top) =>
    top == "cupolatop"
      ? ["Stage7/Shutter", "Stage7/Lever", "Stage7/Chain", "Stage7/HandChain"]
      : ["Stage4/Shutter", "Stage2/Lever", "Stage4/Chain", "Stage4/HandChain"];

  // Fails when a top takes ClipActions again.
  [Theory]
  [InlineData("coldblasttop")]
  [InlineData("cupolatop")]
  public void The_top_draws_its_door_on_the_motion_layer(string top) {
    var behaviors = ((JArray)Def(top).ToJson()["entityBehaviors"]!)
      .Select(b => (string?)b["name"])
      .ToList();

    Assert.Contains("Motion", behaviors);
    Assert.DoesNotContain("ClipActions", behaviors);
  }

  // Fails when the shutter is thrown over another time than the animator threw it, or a throw caught mid way
  // jumps.
  [Theory]
  [InlineData("coldblasttop")]
  [InlineData("cupolatop")]
  public void The_shutter_is_drawn_as_the_animator_threw_it(string top) {
    using var world = new TestWorld();
    var (door, twin) = Stand(world, top, open: false);
    var game = new Game(top);
    game.Rest("closed");
    Run(twin, game, top, 100);

    Toggle(door, twin);
    game.Throw("open", "closed");
    float swing = Run(twin, game, top, 100);

    Toggle(door, twin);
    game.Throw("closed", "open");
    swing = Math.Max(swing, Run(twin, game, top, 100));

    Toggle(door, twin);
    game.Throw("open", "closed");
    Run(twin, game, top, 20);
    PuddlingMotionTests.TurnsBack(
      twin,
      Parts(top),
      () => Toggle(door, twin),
      swing
    );
    PuddlingMotionTests.Arrived(twin, top, "closed", Parts(top));
  }

  // Fails when a door open on the server comes up shut on a new client, its parts are not handed to the layer, or
  // a throw from there caught mid way jumps.
  [Theory]
  [InlineData("coldblasttop")]
  [InlineData("cupolatop")]
  public void A_door_left_open_stands_open_on_a_new_client(string top) {
    using var world = new TestWorld();
    var (door, twin) = Stand(world, top, open: true);
    var game = new Game(top);
    game.Rest("open");
    Run(twin, game, top, 10);
    Draw(world, twin);

    var drawn = Layer(twin).Shown!.Parts.Select(p => p.Path).ToList();
    foreach (string part in Parts(top))
      Assert.Contains(part, drawn);

    Toggle(door, twin);
    game.Throw("closed", "open");
    float swing = Run(twin, game, top, 100);
    Toggle(door, twin);
    game.Throw("open", "closed");
    swing = Math.Max(swing, Run(twin, game, top, 100));

    Toggle(door, twin);
    game.Throw("closed", "open");
    Run(twin, game, top, 20);
    PuddlingMotionTests.TurnsBack(
      twin,
      Parts(top),
      () => Toggle(door, twin),
      swing
    );
    PuddlingMotionTests.Arrived(twin, top, "open", Parts(top));
  }

  // Fails when the exchange that every tip sends leaves the open door drawn shut until a frame runs, or when an
  // exchange to another block leaves the old parts drawn.
  [Fact]
  public void A_tip_exchange_keeps_the_open_door_posed() {
    using var world = new TestWorld();
    var (_, twin) = Stand(world, "cupolatop", open: true);
    Draw(world, twin);
    var drawn = Layer(twin).Shown!.Parts.ToList();
    var poses = Parts("cupolatop").Select(Layer(twin).PoseOf).ToList();
    Assert.NotEmpty(drawn);
    Assert.NotEqual(Matrix4x4.Identity, poses[0]);

    twin.Twin.OnExchanged(twin.Twin.Block);

    Assert.Equal(drawn, Layer(twin).Shown!.Parts);
    Assert.Equal(poses, Parts("cupolatop").Select(Layer(twin).PoseOf));

    var before = Layer(twin).Parts.ToList();
    twin.Twin.OnExchanged(Turned(world, "cupolatop"));
    Draw(world, twin);

    Assert.NotEmpty(Layer(twin).Parts);
    Assert.Empty(Layer(twin).Parts.Intersect(before));
    Assert.Equal(poses, Parts("cupolatop").Select(Layer(twin).PoseOf));
  }

  // Fails when a wrench turn leaves the parts drawn for the old side.
  [Fact]
  public void A_turned_top_is_drawn_anew() {
    using var world = new TestWorld();
    var (_, twin) = Stand(world, "coldblasttop", open: false);
    Draw(world, twin);
    var before = Layer(twin).Parts.ToList();
    twin.Twin.OnExchanged(Turned(world, "coldblasttop"));
    Draw(world, twin);

    var after = Layer(twin).Parts.ToList();
    Assert.NotEmpty(before);
    Assert.NotEmpty(after);
    Assert.Empty(after.Intersect(before));
  }

  private static ExBlockDef Def(string top) =>
    (
      top == "cupolatop"
        ? BlockCupolaTop.Definitions("iiex")
        : BlockColdBlastTop.Definitions("iiex")
    ).Single();

  private static Block Turned(TestWorld world, string top) {
    ExBlockDef def = Def(top);
    return world.DefineBlock(def, DefinitionCodes.Expand(def).Skip(1).First());
  }

  private static (BlockEntityTunnelDoor Door, ClientTwin Twin) Stand(
    TestWorld world,
    string top,
    bool open
  ) {
    ChargeDoorClipTests.Watch(world);
    ExBlockDef def = Def(top);
    Block block = world.DefineBlock(def, DefinitionCodes.Expand(def).First());
    var pos = new BlockPos(0, 64, 0);
    world.Accessor.SetBlock(block.Id, pos);
    var door = (BlockEntityTunnelDoor)world.GetBlockEntity(pos)!;
    var rcc = (ExRightClickConstruction)
      ReflectionHelpers.GetField(
        door.GetBehavior<ExRightClickConstructable>()!,
        "rcc"
      )!;
    rcc.CurrentCompletedStage = rcc.Stages.Length - 1;
    if (open)
      door.Toggle();
    return (door, ClientTwin.Stand(world, door)[0]);
  }

  private static void Toggle(BlockEntityTunnelDoor door, ClientTwin twin) {
    door.Toggle();
    twin.Sync();
  }

  private static BEBehaviorMotion Layer(ClientTwin twin) =>
    twin.Twin.GetBehavior<BEBehaviorMotion>()!;

  private static float Run(
    ClientTwin twin,
    Game game,
    string top,
    int frames
  ) => PuddlingMotionTests.Run(twin, game, Parts(top), frames);

  // The chunk takes the still body, after which the parts are drawn.
  private static void Draw(TestWorld world, ClientTwin twin) {
    twin.Twin.OnTesselation(
      Substitute.For<ITerrainMeshPool>(),
      world.ClientApi.Tesselator
    );
    twin.Frames(Dt, 10);
  }
}
