using System;
using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Motion;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Casting.BlockEntities;
using NSubstitute;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Xunit;
using Game = IronIndustryExpanded.Tests.PuddlingMotionTests.Game;

namespace IronIndustryExpanded.Tests;

/// <summary>The long flask's cope on the motion layer: the poses it draws against the game's animator run on the
/// same clock.</summary>
public class LongFlaskCopePoseTests {
  private const float Dt = 1f / 60f;
  private const string Shape = "sandcastinglongflask";
  private static readonly string[] Parts = ["Cope"];

  // Fails when the cope is thrown over another time than the animator threw it, or a throw caught mid way jumps.
  [Fact]
  public void The_cope_is_drawn_as_the_animator_threw_it() {
    using var world = World();
    var (flask, twin) = Stand(world, fitted: true, open: false);
    var game = new Game(Shape, "casting");
    game.Rest("closed");
    Run(twin, game, 60);

    Throw(flask, twin, true);
    game.Throw("open", "closed");
    float swing = Run(twin, game, 60);

    Throw(flask, twin, false);
    game.Throw("closed", "open");
    swing = Math.Max(swing, Run(twin, game, 60));

    Throw(flask, twin, true);
    game.Throw("open", "closed");
    Run(twin, game, 20);
    PuddlingMotionTests.TurnsBack(
      twin,
      Parts,
      () => Throw(flask, twin, false),
      swing
    );
    Arrived(twin, "closed");
  }

  // Fails when a cope open on the server comes up shut on a new client, or is not handed to the layer.
  [Fact]
  public void A_cope_left_open_stands_open_on_a_new_client() {
    using var world = World();
    var (_, twin) = Stand(world, fitted: true, open: true);
    var game = new Game(Shape, "casting");
    game.Rest("open");
    Run(twin, game, 10);
    Draw(world, twin);

    Assert.Contains("Cope", Layer(twin).Shown!.Parts.Select(p => p.Path));
  }

  // Fails when a cope another player hung swings up from shut, or stays shut.
  [Fact]
  public void A_cope_just_hung_stands_thrown_back_at_once() {
    using var world = World();
    var (flask, twin) = Stand(world, fitted: false, open: false);
    var game = new Game(Shape, "casting");
    game.Rest("closed");
    Run(twin, game, 10);

    flask.FitCope();
    Assert.True(twin.Sync());

    var hung = new Game(Shape, "casting");
    hung.Rest("open");
    Run(twin, hung, 10);
  }

  // Fails when the click that hangs the cope leaves it drawn shut on the client that clicked, before the server's
  // answer or after it.
  [Fact]
  public void The_client_that_hangs_the_cope_draws_it_thrown_back() {
    LongFlaskCopeTests.Rig rig = LongFlaskCopeTests.PayCasts();
    using TestWorld world = rig.World;
    ChargeDoorClipTests.Watch(world);
    ClientTwin twin = ClientTwin.Stand(world, rig.Flask)[0];
    var game = new Game(Shape, "casting");
    game.Rest("closed");
    Run(twin, game, 10);

    LongFlaskCopeTests.Hold(rig, LongFlaskCopeTests.Hardware());
    rig.Block.OnBlockInteractStart(
      world.ClientApi.World,
      rig.Player.Player,
      new BlockSelection { Position = LongFlaskCopeTests.Origin.Copy() }
    );
    Assert.True(((BlockEntitySandCastingLongFlask)twin.Twin).CopeOpen);
    Assert.False(rig.Flask.CopeOpen);
    var hung = new Game(Shape, "casting");
    hung.Rest("open");
    Run(twin, hung, 10);

    LongFlaskCopeTests.Hold(rig, LongFlaskCopeTests.Hardware());
    LongFlaskCopeTests.ClickBody(rig);
    Assert.True(rig.Flask.CopeOpen);
    Assert.True(twin.Sync());
    Run(twin, hung, 10);
    Draw(world, twin);
    Assert.Contains("Cope", Layer(twin).Shown!.Parts.Select(p => p.Path));
  }

  // Fails when a driven or knocked out wedge leaves the cramp drawn as it was.
  [Fact]
  public void A_driven_wedge_draws_its_cramp_driven() {
    using var world = World();
    var (flask, twin) = Stand(world, fitted: true, open: false);
    Draw(world, twin);
    string[] Drawn() => Layer(twin).Shown!.Elements!;
    Assert.Contains("CopeGear/Cramp1/Loose/*", Drawn());

    ReflectionHelpers.SetField(flask, "_wedged1", true);
    flask.MarkDirty();
    twin.Sync();
    Draw(world, twin);

    Assert.Contains("CopeGear/Cramp1/Driven/*", Drawn());
    Assert.Contains("CopeGear/Cramp2/Loose/*", Drawn());
  }

  // Fails when an exchanged block leaves the parts drawn for the old side.
  [Fact]
  public void A_turned_flask_is_drawn_anew() {
    using var world = World();
    var (_, twin) = Stand(world, fitted: true, open: false);
    Draw(world, twin);
    var before = Layer(twin).Parts.ToList();

    twin.Twin.OnExchanged(
      world.World.GetBlock(new AssetLocation("iiex:casting-longflask-fire-e"))
    );
    Draw(world, twin);

    var after = Layer(twin).Parts.ToList();
    Assert.NotEmpty(before);
    Assert.NotEmpty(after);
    Assert.Empty(after.Intersect(before));
  }

  // Fails when the stages' meshes are left to the click that pays them.
  [Fact]
  public void The_stages_are_meshed_ahead_of_their_clicks() {
    using var world = World();
    var (_, twin) = Stand(world, fitted: true, open: false);
    int held = PartMeshes.Of(world.ClientApi).Count;

    twin.Frames(Dt, 120);

    Assert.True(PartMeshes.Of(world.ClientApi).Count > held);
  }

  private static TestWorld World() {
    TestWorld world = LongFlaskBoxesTests.StandPlaced();
    ChargeDoorClipTests.Watch(world);
    return world;
  }

  private static (BlockEntitySandCastingLongFlask Flask, ClientTwin Twin) Stand(
    TestWorld world,
    bool fitted,
    bool open
  ) {
    LongFlaskBoxesTests.Place(world, 0, 4);
    var flask = (BlockEntitySandCastingLongFlask)
      world.GetBlockEntity(SandBedBoxesTests.Origin)!;
    var rcc = (ExRightClickConstruction)
      ReflectionHelpers.GetField(
        flask.GetBehavior<ExRightClickConstructable>()!,
        "rcc"
      )!;
    rcc.CurrentCompletedStage = rcc.Stages.Length - 1;
    if (fitted)
      flask.FitCope();
    ReflectionHelpers.SetField(flask, "_copeOpen", open);
    return (flask, ClientTwin.Stand(world, flask)[0]);
  }

  private static void Throw(
    BlockEntitySandCastingLongFlask flask,
    ClientTwin twin,
    bool open
  ) {
    ReflectionHelpers.SetField(flask, "_copeOpen", open);
    flask.MarkDirty();
    Assert.True(twin.Sync());
  }

  private static BEBehaviorMotion Layer(ClientTwin twin) =>
    twin.Twin.GetBehavior<BEBehaviorMotion>()!;

  private static float Run(ClientTwin twin, Game game, int frames) =>
    PuddlingMotionTests.Run(twin, game, Parts, frames);

  private static void Arrived(ClientTwin twin, string clip) =>
    PuddlingMotionTests.Arrived(twin, Shape, clip, Parts, "casting");

  // The chunk takes the still body, after which the parts are drawn.
  private static void Draw(TestWorld world, ClientTwin twin) {
    twin.Twin.OnTesselation(
      Substitute.For<ITerrainMeshPool>(),
      world.ClientApi.Tesselator
    );
    twin.Frames(Dt, 10);
  }
}
