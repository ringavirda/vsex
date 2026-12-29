using System.Text;
using ExpandedLib.Testing;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;
using Xunit;

namespace BoxStove.Tests;

/// <summary>A stove loaded, lit and burnt out by hand.</summary>
public class FireTests : LoadedTest {
  // Fails when the iron does not heat, or the smoke is not given to the run.
  [Fact]
  public void A_lit_stove_warms_and_smokes_into_the_pipe() {
    Scene scene = new Scene(World).Piped().Fuelled(8);
    Assert.Equal(0f, scene.Warmth);

    scene.Lit().Seconds(60);

    Assert.True(scene.Stove.Lit);
    Assert.Equal("Exhaust", scene.Run.State!.MediumType);
    Assert.True(scene.Run.State.Volume > 0f);
    Assert.InRange(scene.Run.State.Pressure, 0.01f, 1f);
    Assert.InRange(scene.Warmth, 9f, 10f);
  }

  // Fails when the stove offers more than twice what one open end leaks, or the collar is no opening.
  [Fact]
  public void The_collar_alone_smokes_into_the_room() {
    Scene scene = new Scene(World).Fuelled(8).Lit();

    scene.Seconds(60);

    Assert.True(scene.Stove.Lit);
    Assert.Equal(1, scene.Run.State!.OpeningsCount);
  }

  // Fails when a piece lasts its bare vanilla duration.
  [Theory]
  [InlineData(Scene.Firewood, 4.8f)]
  [InlineData("game:charcoal", 8f)]
  public void A_full_load_lasts_its_hours(string fuel, float hours) {
    Scene scene = new Scene(World).Piped().Fuelled(8, fuel).Lit();
    Assert.Equal(hours, scene.Stove.FuelHours, 0.01f);

    scene.Seconds((int)(hours * 120) - 5);
    Assert.True(scene.Stove.Lit);

    scene.Seconds(10);
    Assert.False(scene.Stove.Lit);
    Assert.Equal(0f, scene.Stove.FuelHours);
    Assert.Equal(EnumIgniteState.NotIgnitablePreventDefault, scene.Answer());
    Assert.StartsWith("boxstove:stove-cold-", scene.CodeAt(Scene.Pos));
  }

  // Fails when the iron keeps its heat once the fire is out.
  [Fact]
  public void The_iron_cools_after_the_fire() {
    Scene scene = new Scene(World).Piped().Fuelled().Lit();
    scene.Seconds(80);
    Assert.False(scene.Stove.Lit);
    float hot = scene.Warmth;
    Assert.True(hot > 1f);

    scene.Seconds(30);
    Assert.InRange(scene.Warmth, 0.1f, hot - 0.5f);

    scene.Seconds(300);
    Assert.Equal(0f, scene.Warmth, 0.01f);
  }

  // Fails when the stove takes more than eight, a second kind or what is no fuel.
  [Fact]
  public void A_ninth_piece_and_another_kind_stay_in_the_hand() {
    Scene scene = new Scene(World);
    scene.Player.Interact(Scene.Pos, scene.Stack("game:drygrass", 1));
    Assert.Equal(1, scene.Player.ActiveSlot.StackSize);

    scene.Fuelled(7);
    scene.Player.Interact(Scene.Pos, scene.Stack("game:charcoal", 1));
    Assert.Equal(1, scene.Player.ActiveSlot.StackSize);

    scene.Player.Hold(scene.Stack(Scene.Firewood, 2));
    scene.Player.Interact(Scene.Pos);
    scene.Player.Interact(Scene.Pos);
    Assert.Equal(1, scene.Player.ActiveSlot.StackSize);
  }

  // Fails when a flame lights it sooner, or without fuel.
  [Fact]
  public void A_flame_takes_three_seconds_and_needs_fuel() {
    Scene scene = new Scene(World);
    scene.Flame();
    Assert.False(scene.Stove.Lit);
    Assert.Equal(EnumIgniteState.NotIgnitablePreventDefault, scene.Answer());

    scene.Fuelled();
    scene.Flame(2.8f);
    Assert.False(scene.Stove.Lit);
    Assert.Equal(EnumIgniteState.Ignitable, scene.Answer(2.9f));

    scene.Lit();
    Assert.Equal(EnumIgniteState.NotIgnitablePreventDefault, scene.Answer());
  }

  // Fails when a lit stove gives no fire.
  [Fact]
  public void A_torch_takes_fire_from_a_lit_stove_only() {
    Scene scene = new Scene(World).Fuelled();
    Assert.Equal(EnumIgniteState.NotIgnitable, scene.Gives(3.1f));

    scene.Lit();

    Assert.Equal(EnumIgniteState.Ignitable, scene.Gives(2.9f));
    Assert.Equal(EnumIgniteState.IgniteNow, scene.Gives(3.1f));
  }

  // Fails when a code of the fuels list names nothing or does not burn.
  [Fact]
  public void Every_listed_fuel_loads_and_burns() {
    string[] fuels = new Scene(World)
      .Stove.Block.Attributes["fuels"]
      .AsArray<string>();
    Assert.Equal(8, fuels.Length);
    for (int i = 0; i < fuels.Length; i++) {
      World.Accessor.SetBlock(0, Scene.Pos);
      Assert.True(
        new Scene(World).Fuelled(1, fuels[i]).Stove.CanLight,
        fuels[i]
      );
    }
  }

  // Fails when a creative hand pays.
  [Fact]
  public void A_creative_hand_keeps_its_fuel() {
    Scene scene = new Scene(World);
    scene.Player.GameMode = EnumGameMode.Creative;

    Assert.True(
      scene.Player.Interact(Scene.Pos, scene.Stack(Scene.Firewood, 1))
    );

    Assert.Equal(1, scene.Player.ActiveSlot.StackSize);
    Assert.True(scene.Stove.CanLight);
  }

  // Fails when the cold variants draw the bed.
  [Fact]
  public void The_embers_are_drawn_only_while_lit() {
    Scene scene = new Scene(World).Fuelled();
    World.ClientTesselates = true;
    int cold = DrawnCell.Of(World, Scene.Pos).Vertices;
    Assert.True(cold > 0);

    scene.Lit();

    // The bed's five drawn faces.
    Assert.Equal(cold + 20, DrawnCell.Of(World, Scene.Pos).Vertices);
  }

  // Fails when the lit or turned variant drops itself, or the fuel is lost.
  [Fact]
  public void A_break_drops_the_stove_and_the_unburnt_fuel() {
    Scene scene = new Scene(World, BlockFacing.EAST).Fuelled(8).Lit();
    scene.Seconds(80);

    Assert.Equal(
      "boxstove:stove-cold-n",
      World
        .Accessor.GetBlock(Scene.Pos)
        .OnPickBlock(World.World, Scene.Pos)
        .Collectible.Code.ToString()
    );
    World.Accessor.BreakBlock(Scene.Pos, scene.Player.Player);

    Assert.Equal(
      ["boxstove:stove-cold-n 1", "game:firewood 6"],
      scene.Dropped()
    );
  }

  // Fails when the fuel or the heat is not saved.
  [Fact]
  public void A_reload_keeps_the_fire_the_fuel_and_the_heat() {
    Scene scene = new Scene(World).Piped().Fuelled(8).Lit();
    scene.Seconds(100);
    float hours = scene.Stove.FuelHours;
    float warmth = scene.Warmth;

    World.Reload(Scene.Pos);

    Assert.True(scene.Stove.Lit);
    Assert.Equal(hours, scene.Stove.FuelHours, 0.001f);
    Assert.Equal(warmth, scene.Warmth, 0.01f);
    scene.Seconds(20);
    Assert.True(scene.Stove.Lit);
    Assert.True(scene.Stove.FuelHours < hours);
  }

  // Fails when a line is missing or shown in the wrong state.
  [Fact]
  public void The_looks_read_the_fire_and_the_hours() {
    Scene scene = new Scene(World).Piped().Shut();
    Assert.Equal("boxstove:stove-info-out\n", Looks(scene));

    scene.Fuelled(8).Lit();
    Assert.Equal("boxstove:stove-info-burning\n", Looks(scene));

    scene.Seconds(120);
    Assert.Equal(
      "boxstove:stove-info-out\nboxstove:stove-info-choked\n",
      Looks(scene)
    );
  }

  private static string Looks(Scene scene) {
    var text = new StringBuilder();
    scene.Stove.GetBlockInfo(scene.Player.Player, text);
    return text.ToString().ReplaceLineEndings("\n");
  }
}
