using System.Linq;
using ExpandedLib.Definitions;
using ExpandedLib.Helpers;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Boiler.Blocks;
using Newtonsoft.Json.Linq;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;
using BoilerState = IronIndustryExpanded.BlockStructures.Boiler.BlockEntityBoiler.BoilerState;

namespace IronIndustryExpanded.Tests;

/// <summary>Pins the Cornish boiler's fuel bed, its burn-down and its port faces.</summary>
public class BoilerFireboxTests {
  #region Firing

  [Fact]
  public void A_charged_bed_can_be_lit_only_through_an_open_main_hatch() {
    var rig = new BoilerRig().ExtinguishFire();

    Assert.False(
      rig.Be.CanLightBed,
      "a full bed behind a shut firing door is not ready to light"
    );

    rig.Be.ToggleMainHatch();
    Assert.True(rig.Be.CanLightBed);

    rig.Be.LightBed();
    Assert.True(rig.Lit);
    // Lighting consumes the gesture.
    Assert.False(rig.Be.CanLightBed);
  }

  [Fact]
  public void A_part_charged_bed_takes_a_light() {
    var rig = new BoilerRig().ExtinguishFire();
    rig.ChargeBed(BoilerRig.DefaultFuel, units: 1);
    rig.Be.ToggleMainHatch();

    Assert.False(rig.Bed.IsFull);
    Assert.True(rig.Be.CanLightBed);
    rig.Be.LightBed();
    Assert.True(rig.Lit);
  }

  [Fact]
  public void An_empty_bed_will_not_take_a_light() {
    var rig = new BoilerRig().ExtinguishFire();
    rig.Bed.Clear();
    rig.Be.ToggleMainHatch();

    Assert.False(rig.Be.CanLightBed);
    rig.Be.LightBed();
    Assert.False(rig.Lit);
  }

  [Fact]
  public void Charging_takes_fuel_out_of_the_hand_and_refuses_what_does_not_burn() {
    var rig = new BoilerRig();
    rig.Bed.Clear();

    var rock = new DummySlot(
      new ItemStack(rig.World.RegisterItem("game:rock-granite"), 4)
    );
    rig.Be.TryChargeBed(Substitute.For<IPlayer>(), rock);
    Assert.Equal(0, rig.Bed.Units);
    Assert.Equal(4, rock.Itemstack!.StackSize);

    var coal = new DummySlot(
      new ItemStack(rig.World.RegisterItem(BoilerRig.DefaultFuel), 4)
    );
    rig.Be.TryChargeBed(Substitute.For<IPlayer>(), coal);
    Assert.Equal(4, rig.Bed.Units);
    Assert.True(coal.Empty, "the charged units leave the hand");
  }

  #endregion

  #region Burn-down

  // Bituminous coal burns 84 s per unit, per vanilla's combustibleProps.
  private const float BituminousSecondsPerUnit = 84f;

  [Fact]
  public void A_lit_bed_loses_one_unit_per_the_fuels_own_burn_duration() {
    var rig = new BoilerRig().SetState(BoilerState.Idle);
    int charged = rig.Bed.Units;

    rig.Tick(times: (int)BituminousSecondsPerUnit - 1);
    Assert.Equal(charged, rig.Bed.Units);

    rig.Tick();
    Assert.Equal(charged - 1, rig.Bed.Units);
  }

  [Fact]
  public void An_unlit_bed_is_not_drawn_down() {
    var rig = new BoilerRig().SetState(BoilerState.Idle).ExtinguishFire();
    int charged = rig.Bed.Units;

    rig.Tick(times: (int)BituminousSecondsPerUnit * 2);

    Assert.Equal(charged, rig.Bed.Units);
  }

  [Fact]
  public void The_fire_goes_out_when_the_last_unit_burns_away() {
    var rig = new BoilerRig().SetState(BoilerState.Idle);
    rig.ChargeBed(BoilerRig.DefaultFuel, units: 1);
    rig.RelightFire();

    rig.Tick(times: (int)BituminousSecondsPerUnit);

    Assert.Equal(0, rig.Bed.Units);
    Assert.False(rig.Lit, "an empty bed cannot stay alight");
  }

  #endregion

  #region Port faces

  /// <summary>A boiler carrying the shipped attributes at <paramref name="side"/>.</summary>
  private static BlockBoilerCornish BlockAt(string side, int id) {
    var block = TestBlocks.Configure(
      new BlockBoilerCornish(),
      $"iiex:boilercornish-{side[0]}-boilerplate",
      id,
      ("side", side)
    );
    ExBlockDef def = BlockBoilerCornish.Definitions("iiex").Single();
    block.Attributes = new JsonObject(
      (JObject)DefinitionLayouts.Resolved(def)["attributes"]!
    );
    return block;
  }

  // Fails when the vessel's angle stops being the side angle, so a port face stays put while the vessel turns.
  [Theory]
  [InlineData("north", "south", "east")]
  [InlineData("east", "west", "south")]
  [InlineData("south", "north", "west")]
  [InlineData("west", "east", "north")]
  public void The_port_faces_turn_with_the_vessel(
    string side,
    string feedwater,
    string exhaust
  ) {
    BlockBoilerCornish block = BlockAt(side, 500 + side.Length);

    Assert.Equal(
      ExOrientation.FacingFromSide(feedwater),
      block.FeedwaterWorldFace
    );
    Assert.Equal(ExOrientation.FacingFromSide(exhaust), block.ExhaustWorldFace);
    // The steam port is declared UP; no rotation moves it.
    Assert.Equal(BlockFacing.UP, block.SteamWorldFace);
    // The feed couples at its south port cell, so the principal answers on no face.
    foreach (BlockFacing face in BlockFacing.ALLFACES)
      Assert.False(
        block.HasConnectorAt(face),
        $"the principal still answers as the feed on {face}"
      );
  }

  #endregion
}
