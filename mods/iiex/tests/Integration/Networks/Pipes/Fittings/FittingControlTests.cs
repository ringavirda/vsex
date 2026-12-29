using System.Collections.Generic;
using System.Linq;
using System.Text;
using ExpandedLib.Assembling;
using ExpandedLib.Blocks;
using ExpandedLib.Definitions;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.Pipes;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockNetworkPipe;
using IronIndustryExpanded.BlockNetworkPipe.BlockEntities;
using IronIndustryExpanded.BlockNetworkPipe.Blocks;
using Newtonsoft.Json.Linq;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The valves, pressure valves and indicators routing a click and a look by the id of the control aimed at.</summary>
public class FittingControlTests {
  internal static readonly BlockPos At = new(0, 64, 0);

  internal static TestWorld NewWorld() {
    TestLang.Init();
    PipeTestWorld.SeedTiers();
    var world = new TestWorld();
    world.RegisterClasses(
      typeof(IronIndustryExpandedModSystem).Assembly,
      typeof(BEBehaviorClipActions).Assembly
    );
    world.RegisterNetwork("pipe", sys => new PipeNetwork(sys));
    world.Log.Expect(EnumLogType.Warning, "Block or Collectible behavior");
    return world;
  }

  private static TestWorld NewIndicatorWorld() {
    TestWorld world = NewWorld();
    world.Log.Expect(EnumLogType.Warning, "Block entity behavior");
    return world;
  }

  private static string FirstTurn(string type, string orientation) =>
    (
      type switch {
        "pressurevalve" => PipeTurns.PressureValve(orientation),
        "indicator" => PipeTurns.Indicator(orientation),
        _ => PipeTurns.Across(orientation),
      }
    )[0];

  internal static BlockEntityPipe Stand(
    TestWorld world,
    ExBlockDef def,
    string tier,
    string type,
    string orientation,
    string? turn = null
  ) {
    string tail = def.VariantGroups.Any(g => g.Name == "turn")
      ? $"-{orientation}-{turn ?? FirstTurn(type, orientation)}"
      : $"-{orientation}";
    var variant = DefinitionCodes
      .Expand(def)
      .Single(c => c.Code.EndsWith($"-{tier}-{type}{tail}"));
    Block block = world.DefineBlock(def, variant);
    world.Accessor.SetBlock(block.Id, At);
    var be = (BlockEntityPipe)world.GetBlockEntity(At)!;
    ReflectionHelpers.SetProperty(be, nameof(be.NetworkSystem), world.Networks);
    return be;
  }

  private static ExBlockDef Indicator(string tier) =>
    PipeIndicatorDefinitions
      .Definitions("iiex")
      .Single(d =>
        d.VariantGroups.Single(g => g.Name == "tier").States[0] == tier
      );

  private static string Info(
    TestPlayer player,
    BlockEntityPipe be,
    string? look
  ) {
    if (look != null)
      player.LookAt(At, look);
    else
      player.Player.CurrentBlockSelection.Returns((BlockSelection)null!);
    var text = new StringBuilder();
    be.GetBlockInfo(player.Player, text);
    return text.ToString();
  }

  public static TheoryData<string, string, string> ValveControls() {
    var data = new TheoryData<string, string, string>();
    foreach (string o in new[] { "ns", "we", "ud", "sn", "ew", "du" }) {
      data.Add("cast", "handwheel", o);
      data.Add("riveted", "gate", o);
    }
    return data;
  }

  // Fails when the valve's router no longer takes the control's id, so a click on it opens or shuts nothing.
  [Theory]
  [MemberData(nameof(ValveControls))]
  public void A_valve_control_turns_the_valve_at_every_facing(
    string tier,
    string control,
    string orientation
  ) {
    using var world = NewWorld();
    var valve = (BlockEntityValve)Stand(
      world,
      BlockValve.Definitions("iiex").Single(),
      tier,
      "valve",
      orientation
    );
    bool open = valve.IsOpen();

    Assert.True(world.Player().UseControl(At, control));
    Assert.NotEqual(open, valve.IsOpen());
  }

  public static TheoryData<string, string> PressureValves() {
    var data = new TheoryData<string, string>();
    foreach (string o in new[] { "ns", "we", "ud", "sn", "ew", "du" }) {
      data.Add("cast", o);
    }
    return data;
  }

  // Fails when the lever's id is not routed, so a click on it leaves the gate where it was.
  [Theory]
  [MemberData(nameof(PressureValves))]
  public void The_lever_lifts_the_gate_at_every_facing(
    string tier,
    string orientation
  ) {
    using var world = NewWorld();
    var valve = (BlockEntityPressureValve)Stand(
      world,
      BlockPressureValve.Definitions("iiex").Single(),
      tier,
      "pressurevalve",
      orientation
    );
    float gate = valve.GatePressure;

    Assert.True(world.Player().UseControl(At, "lever"));
    Assert.True(valve.GatePressure > gate);
  }

  // Fails when a valve answers a click on its body with a verb of its own.
  [Theory]
  [InlineData("cast", "valve")]
  [InlineData("riveted", "valve")]
  [InlineData("cast", "pressurevalve")]
  public void An_empty_hand_on_a_valve_body_is_refused(string tier, string type) {
    using var world = NewWorld();
    ExBlockDef def =
      type == "valve"
        ? BlockValve.Definitions("iiex").Single()
        : BlockPressureValve.Definitions("iiex").Single();
    BlockEntityPipe be =
      type == "valve"
        ? (BlockEntityValve)Stand(world, def, tier, type, "ns")
        : (BlockEntityPressureValve)Stand(world, def, tier, type, "ns");

    bool open = (be as BlockEntityValve)?.IsOpen() ?? true;
    float gate = (be as BlockEntityPressureValve)?.GatePressure ?? 0f;

    Assert.False(world.Player().Interact(At, null));

    Assert.Equal(open, (be as BlockEntityValve)?.IsOpen() ?? true);
    Assert.Equal(gate, (be as BlockEntityPressureValve)?.GatePressure ?? 0f);
  }

  // Fails when a held item is taken by a valve control or the body: the wrench's own verb must still run.
  [Fact]
  public void A_held_item_on_a_valve_control_is_declined() {
    using var world = NewWorld();
    var valve = (BlockEntityValve)Stand(
      world,
      BlockValve.Definitions("iiex").Single(),
      "cast",
      "valve",
      "ns"
    );
    var held = new ItemStack(
      TestBlocks.Configure(new Block(), "game:rock", 99)
    );

    bool open = valve.IsOpen();

    Assert.False(world.Player().UseControl(At, "handwheel", held));
    Assert.Equal(open, valve.IsOpen());
  }

  // Fails when the cock's id is not routed to the indicator.
  [Fact]
  public void The_cock_turns_and_turns_back() {
    using var world = NewIndicatorWorld();
    var indicator = (BlockEntityIndicator)Stand(
      world,
      Indicator("cast"),
      "cast",
      "indicator",
      "ns"
    );
    TestPlayer player = world.Player();

    Assert.True(player.UseControl(At, "cock"));
    Assert.True(indicator.CockShut);
    Assert.True(player.UseControl(At, "cock"));
    Assert.False(indicator.CockShut);
  }

  // Fails when TurnCock leaves the entity unmarked: the client's gauge keeps the old cock (mutant: MarkDirty removed from BlockEntityIndicator.TurnCock).
  [Fact]
  public void The_cock_turned_on_the_server_reaches_the_client() {
    using var world = NewIndicatorWorld();
    var indicator = (BlockEntityIndicator)Stand(
      world,
      Indicator("cast"),
      "cast",
      "indicator",
      "ns"
    );
    ClientTwin twin = ClientTwin.Stand(world, indicator)[0];
    var shown = (BlockEntityIndicator)twin.Twin;
    Assert.False(shown.CockShut);

    indicator.TurnCock();
    Assert.True(twin.Sync());
    Assert.True(shown.CockShut);

    indicator.TurnCock();
    Assert.True(twin.Sync());
    Assert.False(shown.CockShut);
  }

  // Fails when the turned-down gauge is placed over a cell it would stand in (mutant: the block-below check removed from BlockIndicator.Allows).
  [Fact]
  public void The_indicator_turned_down_is_refused_over_a_block() {
    using var world = NewIndicatorWorld();
    Stand(world, Indicator("cast"), "cast", "indicator", "ns", "d");
    Block block = world.World.BlockAccessor.GetBlock(At);
    world.Accessor.SetBlock(block.Id, At.DownCopy());

    Assert.False(
      ((IHandAssemblyPart)block).Allows(world.World, At, block, out string? _)
    );
  }

  // Fails when the gauge turned down is refused over air (mutant: the check inverted), or the gauge turned up is refused over a block (mutant: the turn test of BlockIndicator.Allows removed).
  [Theory]
  [InlineData("d", false)]
  [InlineData("u", true)]
  [InlineData("u", false)]
  public void The_indicator_is_allowed_where_its_gauge_has_room(
    string turn,
    bool blockBelow
  ) {
    using var world = NewIndicatorWorld();
    Stand(world, Indicator("cast"), "cast", "indicator", "ns", turn);
    Block block = world.World.BlockAccessor.GetBlock(At);
    if (blockBelow)
      world.Accessor.SetBlock(block.Id, At.DownCopy());

    Assert.True(
      ((IHandAssemblyPart)block).Allows(world.World, At, block, out string? _)
    );
  }

  // Fails when the refusal carries no code of its own (mutant: failureCode left null in BlockIndicator.Allows).
  [Fact]
  public void The_indicator_refusal_names_its_code() {
    using var world = NewIndicatorWorld();
    Stand(world, Indicator("cast"), "cast", "indicator", "ns", "d");
    Block block = world.World.BlockAccessor.GetBlock(At);
    world.Accessor.SetBlock(block.Id, At.DownCopy());

    ((IHandAssemblyPart)block).Allows(world.World, At, block, out string? code);

    Assert.Equal("iiex-indicator-noroom", code);
  }

  // Fails when the looked-at id is ignored and every reading is shown.
  [Fact]
  public void Each_instrument_gives_its_own_reading_and_the_cock_its_state() {
    using var world = NewIndicatorWorld();
    var indicator = (BlockEntityIndicator)Stand(
      world,
      Indicator("cast"),
      "cast",
      "indicator",
      "ns"
    );
    ReflectionHelpers.SetProperty(indicator, "Pressure", 3f);
    ReflectionHelpers.SetProperty(indicator, "Temperature", 123f);
    TestPlayer player = world.Player();

    string gauge = Info(player, indicator, "gauge");
    string thermometer = Info(player, indicator, "thermometer");
    string cock = Info(player, indicator, "cock");
    string body = Info(player, indicator, null);

    Assert.Contains("indicator-pressure", gauge);
    Assert.DoesNotContain("indicator-temperature", gauge);
    Assert.Contains("indicator-temperature", thermometer);
    Assert.DoesNotContain("indicator-pressure", thermometer);
    Assert.Contains("indicator-cock", cock);
    Assert.DoesNotContain("indicator-temperature", cock);
    Assert.DoesNotContain("indicator-temperature", body);
    Assert.DoesNotContain("indicator-cock", body);
  }

  private static Cuboidf Handwheel(ExBlockDef def) =>
    CellBoxes
      .Read(
        new JsonObject(
          (JObject)
            DefinitionLayouts.Resolved(def)["attributesByType"]![
              "*-cast-valve-*"
            ]!["principalCell"]!
        )
      )!
      .Controls!.Single(c => c.Id == "handwheel")
      .Box;

  // Fails when the du valve's boxes are turned by the base class's du rotation and not by the shape's.
  [Fact]
  public void The_du_handwheel_is_where_the_du_shape_draws_it() {
    using var world = NewWorld();
    ExBlockDef def = BlockValve.Definitions("iiex").Single();
    Stand(world, def, "cast", "valve", "du");
    JToken shape = def.ToJson()["shapebytype"]!["*-cast-valve-du-n"]!;
    float x = (float?)shape["rotateX"] ?? 0;
    float y = (float?)shape["rotateY"] ?? 0;
    float z = (float?)shape["rotateZ"] ?? 0;
    Cuboidf planned = Handwheel(def);
    Cuboidf want = planned.RotatedCopy(x, y, z, new Vec3d(0.5, 0.5, 0.5));

    Cuboidf[] boxes = world
      .Accessor.GetBlock(At)
      .GetSelectionBoxes(world.Accessor, At);
    var have = boxes.Single(b => b is CuboidfWithId { Id: "handwheel" });

    Assert.Equal(want.X1, have.X1, 4);
    Assert.Equal(want.Y1, have.Y1, 4);
    Assert.Equal(want.Z1, have.Z1, 4);
    Assert.Equal(want.X2, have.X2, 4);
    Assert.Equal(want.Y2, have.Y2, 4);
    Assert.Equal(want.Z2, have.Z2, 4);
  }

  // Fails when the valve's boxes are turned about the pipe's axis by the base class's rotation alone, so the handwheel does not stand toward the face its variant names (mutant: the valve's GetTurnedRotations override removed).
  [Theory]
  [InlineData("ns", "u")]
  [InlineData("ns", "d")]
  [InlineData("ns", "e")]
  [InlineData("ns", "w")]
  [InlineData("we", "s")]
  [InlineData("ud", "w")]
  [InlineData("du", "e")]
  public void Turn_BoxesFollowTurn(string orientation, string turn) {
    using var world = NewWorld();
    ExBlockDef def = BlockValve.Definitions("iiex").Single();
    Stand(world, def, "cast", "valve", orientation, turn);

    Cuboidf[] boxes = world
      .Accessor.GetBlock(At)
      .GetSelectionBoxes(world.Accessor, At);
    var wheel = boxes.Single(b => b is CuboidfWithId { Id: "handwheel" });
    Cuboidf planned = Handwheel(def);
    var face = new Dictionary<string, Vec3d> {
      ["u"] = new Vec3d(0, 1, 0),
      ["d"] = new Vec3d(0, -1, 0),
      ["n"] = new Vec3d(0, 0, -1),
      ["s"] = new Vec3d(0, 0, 1),
      ["e"] = new Vec3d(1, 0, 0),
      ["w"] = new Vec3d(-1, 0, 0),
    }[turn];

    Assert.True(
      (((wheel.X1 + wheel.X2) / 2) - 0.5) * face.X
        + (((wheel.Y1 + wheel.Y2) / 2) - 0.5) * face.Y
        + (((wheel.Z1 + wheel.Z2) / 2) - 0.5) * face.Z
        > 0.2,
      $"{orientation}-{turn}: handwheel at {((wheel.X1 + wheel.X2) / 2)},{((wheel.Y1 + wheel.Y2) / 2)},{((wheel.Z1 + wheel.Z2) / 2)}, planned centre {((planned.X1 + planned.X2) / 2)},{((planned.Y1 + planned.Y2) / 2)},{((planned.Z1 + planned.Z2) / 2)}"
    );
  }
}
