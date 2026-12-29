using ExpandedLib.Testing;
using Xunit;
using BoilerState = IronIndustryExpanded.Structures.Steam.Boilers.BlockEntityBoiler.BoilerState;

namespace IronIndustryExpanded.Tests;

/// <summary>
/// A boiler's fire draws only through a chimney or a stack on its exhaust run. An unpiped exhaust
/// port and open pipe ends give no draught, so a fire with nothing else chokes.
/// </summary>
public class BoilerDraughtTests {
  #region Fixtures

  private static BoilerRig Fired(BoilerRig rig) {
    rig.SetState(BoilerState.Idle).SetWater(400f);
    rig.Tick(times: 3);
    return rig;
  }

  private static bool Choked(BoilerRig rig) =>
    (bool)ReflectionHelpers.GetField(rig.Be, "_choked")!;

  private static bool Burning(BoilerRig rig) =>
    (bool)ReflectionHelpers.GetField(rig.Be, "_burning")!;

  #endregion

  #region Draught

  // Fails when an unpiped exhaust port counts as draught.
  [Fact]
  public void An_unpiped_exhaust_chokes_the_fire() {
    BoilerRig rig = Fired(new BoilerRig(flue: false));

    Assert.True(Choked(rig), "an unpiped exhaust gave the fire draught");
    Assert.False(Burning(rig));
  }

  // Fails when the fire's draught is judged by the exhaust back-pressure alone.
  [Fact]
  public void An_open_ended_flue_chokes_the_fire() {
    BoilerRig rig = Fired(new BoilerRig(flue: false).WithFlue(chimney: false));

    Assert.True(Choked(rig), "an open end gave the fire draught");
    Assert.False(Burning(rig));
  }

  // Fails when the boiler never finds draught on its exhaust run.
  [Fact]
  public void A_chimney_on_the_flue_keeps_the_fire_drawing() {
    BoilerRig rig = Fired(new BoilerRig());

    Assert.False(Choked(rig), "a chimney left the fire choked");
    Assert.True(Burning(rig));
  }

  #endregion
}
