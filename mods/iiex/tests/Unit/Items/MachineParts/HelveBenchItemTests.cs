using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Definitions;
using IronIndustryExpanded.Items.Castings;
using IronIndustryExpanded.Structures.Machines.BellyHelve;
using Newtonsoft.Json.Linq;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The belly helve's castings once they are worked at the vice.</summary>
public class HelveBenchItemTests {
  private const string Domain = "iiex";

  // Fails when a worked item's units leave its casting's, or it has no shape.
  [Fact]
  public void Worked_items_take_their_castings_units() {
    Dictionary<string, int> expected = new() {
      [HelveBenchItemDefinitions.HelveCode] =
        CastPartItemDefinitions.BellyHelveHelveUnits,
      [HelveBenchItemDefinitions.StandardCode] =
        CastPartItemDefinitions.BellyHelveStandardUnits,
      [HelveBenchItemDefinitions.CamringCode] =
        CastPartItemDefinitions.BellyHelveCamringUnits,
      [HelveBenchItemDefinitions.PropStandCode] =
        CastPartItemDefinitions.BellyHelvePropStandUnits,
      [HelveBenchItemDefinitions.AnvilCode] =
        CastPartItemDefinitions.BellyHelveAnvilUnits,
    };

    foreach (ExItemDef def in HelveBenchItemDefinitions.Definitions(Domain)) {
      JObject json = (JObject)def.ToJson();
      Assert.Equal(
        expected[def.Code],
        (int)json["attributes"]!["materialUnits"]!
      );
      Assert.NotNull((string?)json["shape"]!["base"]);
    }
    Assert.Equal(
      expected.Count,
      HelveBenchItemDefinitions.Definitions(Domain).Count()
    );
  }
}
