using System.Collections.Generic;
using System.IO;
using System.Linq;
using ExpandedLib.Testing;
using Newtonsoft.Json.Linq;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The names of the plate bar route's items take the form of a name in all three languages; the rule is
/// <see cref="NameForm"/>.</summary>
[GuardOf(typeof(NameForm), nameof(NameForm.Rows))]
public class RouteNameGuards {
  private static readonly string[] Codes =
  [
    "item-stock-bloom",
    "item-stock-pile2",
    "item-stock-pile4",
    "item-stock-rodpile",
    "item-stock-bloompile2",
    "item-stock-bloompilerod",
    "item-stock-bloompile4",
    "item-merchantbar",
    "item-merchantbarhalf",
    "item-stock-merchantbar",
    "item-platebar",
    "item-stock-platebar",
    "item-squarebar",
    "item-squarebarhalf",
    "item-stock-squarebar",
    "item-smallsquare",
    "item-smallsquarehalf",
    "item-stock-smallsquare",
    "item-nailplate",
    "item-rollset-flat",
    "item-rollset-flatwide",
    "item-rollset-grooved",
  ];

  private static JObject Lang(string language) =>
    JObject.Parse(
      File.ReadAllText(
        Path.Combine(RepoPaths.Assets("iiex"), "lang", language + ".json")
      )
    );

  // Fails when a route item's en name leaves the form: an old Title Case name restored is not sentence case.
  [Fact]
  public void Route_names_take_the_name_form() {
    JObject en = Lang("en");
    string[] findings =
    [
      .. Premise
        .NotEmpty(Codes, "route item codes")
        .SelectMany(code =>
          NameForm.Rows((string)en[code]!).Select(row => $"en: {code}: {row}")
        ),
    ];

    Assert.Empty(findings);
  }

  // Fails when the material word is dropped from a stock name: metal stock carries its metal, in front or bracketed.
  [Fact]
  public void Stock_names_carry_their_metal() {
    JObject en = Lang("en");
    string[] bare =
    [
      .. Codes
        .Where(code => !code.Contains("rollset"))
        .Where(code =>
          !((string)en[code]!).Contains("Iron", System.StringComparison.Ordinal)
        ),
    ];

    Assert.Empty(bare);
  }

  // Fails when ru or uk lose a name or the rolled bar's: the route's names exist in every language.
  [Theory]
  [InlineData("ru")]
  [InlineData("uk")]
  public void Route_names_exist_in_every_language(string language) {
    JObject lang = Lang(language);
    IEnumerable<string> missing = Codes
      .Append("item-rolledbar")
      .Where(code => lang[code] is not { Type: JTokenType.String });

    Assert.Empty(missing);
  }
}
