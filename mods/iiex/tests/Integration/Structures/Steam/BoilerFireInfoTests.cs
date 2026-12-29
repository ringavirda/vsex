using System.Text;
using ExpandedLib.Testing;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>Pins the fire line the boiler's HUD gives beside its fuel line.</summary>
public class BoilerFireInfoTests {
  private static string Hud(BoilerRig rig) {
    var sb = new StringBuilder();
    rig.Be.GetBlockInfo(null!, sb);
    return sb.ToString();
  }

  // Fails when a lit bed that is not making steam is not told apart from a burning one.
  [Fact]
  public void A_lit_bed_with_no_boil_reads_lit() {
    BoilerRig rig = new();
    ReflectionHelpers.SetField(rig.Be, "_burning", false);

    string hud = Hud(rig);

    Assert.Contains("iiex:firebox-lit", hud);
    Assert.DoesNotContain("iiex:firebox-burning", hud);
  }

  // Fails when a burning fire does not read burning, or still reads lit as well.
  [Fact]
  public void A_burning_bed_reads_burning_only() {
    BoilerRig rig = new();
    ReflectionHelpers.SetField(rig.Be, "_burning", true);

    string hud = Hud(rig);

    Assert.Contains("iiex:firebox-burning", hud);
    Assert.DoesNotContain("iiex:firebox-lit", hud);
  }

  // Fails when an unlit bed, or a lit flag over an empty bed, prints a fire line.
  [Fact]
  public void An_unlit_or_empty_bed_prints_no_fire_line() {
    BoilerRig unlit = new BoilerRig().ExtinguishFire();
    BoilerRig empty = new BoilerRig().EmptyBed();
    ReflectionHelpers.SetField(empty.Be, "_burning", false);

    foreach (BoilerRig rig in new[] { unlit, empty }) {
      string hud = Hud(rig);
      Assert.DoesNotContain("iiex:firebox-lit", hud);
      Assert.DoesNotContain("iiex:firebox-burning", hud);
    }
  }
}
