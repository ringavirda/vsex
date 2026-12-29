using System.Collections.Generic;
using System.IO;
using System.Linq;
using ExpandedLib.Industry.Metals;
using ExpandedLib.Testing;
using Newtonsoft.Json;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>Checks what each shipped metal hands back as its solid drop, and that the drop is not a vanilla bit.</summary>
public class ShippedMetalDropTests {
  private static IEnumerable<(string File, MetalDef Def)> Shipped() {
    string dir = Path.Combine(RepoPaths.Assets("iiex"), "config", "metals");
    foreach (string file in Directory.EnumerateFiles(dir, "*.json")) {
      MetalDef? def = JsonConvert.DeserializeObject<MetalDef>(
        File.ReadAllText(file)
      );
      Assert.NotNull(def);
      yield return (Path.GetFileName(file), def!);
    }
  }

  #region The corpus is real

  [Fact]
  public void The_shipped_metal_catalogue_is_not_empty() {
    Assert.NotEmpty(Shipped());
  }

  #endregion

  #region A metal hands back its own metal

  [Fact]
  public void A_metal_that_generates_its_own_bits_drops_those_bits() {
    var offenders = new List<string>();
    foreach ((string file, MetalDef def) in Shipped()) {
      if (def.ItemForms == null || !def.ItemForms.Contains("bits"))
        continue;

      string own = $"iiex:metalbit-{def.Code}";
      if (def.SolidDrop != own)
        offenders.Add($"{file}: generates {own} but drops '{def.SolidDrop}'");
    }

    Assert.True(
      offenders.Count == 0,
      "metal(s) generate their own bits and hand back something else:\n  "
        + string.Join("\n  ", offenders)
    );
  }

  [Fact]
  public void No_shipped_metal_pays_out_in_vanilla_bits() {
    var offenders = Shipped()
      .Where(m => m.Def.SolidDrop?.StartsWith("game:") == true)
      .Select(m => $"{m.File}: drops '{m.Def.SolidDrop}'")
      .ToList();

    Assert.True(
      offenders.Count == 0,
      "metal(s) hand back vanilla bits, which smelt to a vanilla ingot and skip the process that "
        + "should have gated them:\n  "
        + string.Join("\n  ", offenders)
    );
  }

  [Fact]
  public void What_a_metal_pays_out_can_be_charged_back_into_the_cupola() {
    // The cupola charges only items holding the `scrap` role.
    string roles = File.ReadAllText(
      Path.Combine(RepoPaths.Assets("iiex"), "config", "materialroles.json")
    );

    var offenders = Shipped()
      .Where(m =>
        m.Def.SolidDrop != null && !roles.Contains($"\"{m.Def.SolidDrop}\"")
      )
      .Select(m =>
        $"{m.File}: drops '{m.Def.SolidDrop}', which holds no scrap role"
      )
      .ToList();

    Assert.True(
      offenders.Count == 0,
      "metal(s) hand back something the cupola will not take, so the recovery loop dead-ends:\n  "
        + string.Join("\n  ", offenders)
    );
  }

  #endregion
}
