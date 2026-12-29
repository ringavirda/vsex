using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Testing;
using Vintagestory.API.Common;
using Xunit;

namespace LeverShear.Tests;

/// <summary>A plate cut to nails in the jaw of a built shear.</summary>
public class CuttingTests : LoadedTest {
  private const string Plate = "game:metalplate-copper";
  private const string Nails = "game:metalnailsandstrips-copper";

  // Seconds in which the wheel of Scene.Turning gives the shaft two turns and more.
  private const float TwoCuts = 20;

  private Scene Laid(string plate = Plate) {
    Scene scene = new Scene(World).Built();
    Assert.True(scene.Player.Interact(Scene.Pos, scene.Stack(plate, 1)));
    Assert.Equal(plate, scene.Shear.Piece!.Collectible.Code.ToString());
    return scene;
  }

  // Fails when a cut needs no player at the jaw, or one hold feeds the ticks after it.
  [Fact]
  public void A_turning_shaft_cuts_only_while_the_plate_is_held() {
    Scene scene = Laid().Turning();
    Assert.Equal(0, scene.Shear.Cuts);

    scene.Hold(TwoCuts, () => scene.Shear.Cuts == 1);
    Assert.Equal(1, scene.Shear.Cuts);
    scene.Run(TwoCuts);
    Assert.Equal(1, scene.Shear.Cuts);

    scene.Hold(TwoCuts, () => scene.Shear.Cuts == 2);
    Assert.Equal(2, scene.Shear.Cuts);
  }

  // Fails when the port loads the shaft so hard that one wheel saws it up and down.
  [Fact]
  public void One_wheel_holds_the_shaft_at_speed() {
    Scene scene = new Scene(World).Built().Turning();
    scene.Run(40);
    var speeds = new List<float>();

    for (int i = 0; i < 80; i++) {
      scene.Run(0.5f);
      speeds.Add(scene.Port.Speed);
    }

    Assert.InRange(speeds.Min(), 0.2f, 0.4f);
  }

  // Fails when a fed plate loads the shaft no more than an idle shear, or the load stays on after the hold.
  [Fact]
  public void The_shaft_is_loaded_with_a_cut_only_while_the_plate_is_fed() {
    Scene scene = Laid().Turning();
    scene.Run(40);
    float idle = scene.Port.Speed;
    Assert.Equal(0.1f, scene.Port.Resistance);

    var loads = new List<float>();
    var speeds = new List<float>();
    scene.Hold(
      10,
      () => {
        loads.Add(scene.Port.Resistance);
        speeds.Add(scene.Port.Speed);
        return false;
      }
    );
    Assert.Equal(0.2f, loads[^1]);
    // One wheel swings under the cut, so the hold is read by its mean.
    Assert.InRange(speeds.Average(), 0.15f, idle - 0.02f);

    scene.Run(1);
    Assert.Equal(0.1f, scene.Port.Resistance);
  }

  // Fails when the hold cuts without the port turning.
  [Fact]
  public void A_shaft_at_rest_cuts_nothing() {
    Scene scene = Laid();

    scene.Hold(TwoCuts);

    Assert.Equal(0, scene.Shear.Cuts);
    Assert.NotNull(scene.Shear.Piece);
  }

  // Fails when the piece or its cuts are not saved.
  [Fact]
  public void The_plate_and_its_cuts_last_over_a_reload() {
    Scene scene = Laid().Turning();
    scene.Hold(TwoCuts, () => scene.Shear.Cuts == 1);

    World.Reload(Scene.Pos);

    Assert.Equal(1, scene.Shear.Cuts);
    Assert.Equal(Plate, scene.Shear.Piece!.Collectible.Code.ToString());
  }

  // Fails when a job gives another count, or the nails come out cold.
  [Theory]
  [InlineData("copper", 20f)]
  [InlineData("copper", 700f)]
  [InlineData("tinbronze", 700f)]
  [InlineData("iron", 900f)]
  public void Four_cuts_make_eight_nails_as_hot_as_the_plate(
    string metal,
    float heat
  ) {
    Scene scene = new Scene(World).Built().Turning();
    ItemStack plate = scene.Stack($"game:metalplate-{metal}", 1);
    plate.Collectible.SetTemperature(World.World, plate, heat);
    Assert.True(scene.Player.Interact(Scene.Pos, plate));

    // Without tongs the player drops what is too hot to hold.
    scene.Player.HoldOffHand(scene.Stack("game:tongs", 1));
    var cuts = new List<int>();

    scene.Hold(
      3 * TwoCuts,
      () => {
        cuts.Add(scene.Shear.Cuts);
        return scene.Shear.Piece == null;
      }
    );

    Assert.Equal(
      [0, 1, 2, 3, 0],
      cuts.Where((c, i) => i == 0 || c != cuts[i - 1])
    );
    Assert.Null(scene.Shear.Piece);
    ItemStack nails = Enumerable
      .Range(0, TestPlayer.HotbarSlots)
      .Select(scene.Player.StackInSlot)
      .Single(s =>
        s?.Collectible.Code.ToString() == $"game:metalnailsandstrips-{metal}"
      )!;
    Assert.Equal(8, nails.StackSize);
    Assert.Equal(
      heat,
      nails.Collectible.GetTemperature(World.World, nails),
      1f
    );
  }

  // Fails when Lay takes an item the shear has no job for, or a second plate.
  [Theory]
  [InlineData("game:ingot-copper", false)]
  [InlineData(Nails, false)]
  [InlineData("game:metalplate-gold", false)]
  [InlineData(Plate, true)]
  public void What_the_jaw_does_not_take_stays_in_the_hand(
    string code,
    bool full
  ) {
    Scene scene = full ? Laid() : new Scene(World).Built();

    scene.Player.Interact(Scene.Pos, scene.Stack(code, 3));

    Assert.Equal(full, scene.Shear.Piece != null);
    Assert.Equal(3, scene.Player.ActiveSlot.StackSize);
    Assert.Empty(World.Drops);
  }
}
