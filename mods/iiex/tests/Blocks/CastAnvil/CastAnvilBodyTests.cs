using System.Collections.Generic;
using System.IO;
using System.Linq;
using ExpandedLib.Definitions;
using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.Casting.Patterns;
using Newtonsoft.Json.Linq;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The cast anvil body from the pour to the unfaced block: the rough casting is laid on the bench top and planed; its pritchel is cored.</summary>
public class CastAnvilBodyTests {
  private static readonly System.Reflection.Assembly Iiex =
    typeof(PatternItemDefinitions).Assembly;

  private static JObject Route(string name) =>
    ViceJobFiles.Jobs().Single(j => (string?)j["name"] == name);

  private static IReadOnlyList<JObject> Steps(string recipe) =>
    [
      .. (
        (JArray)
          ViceJobFiles.Sequences()["sequences"]!
            .OfType<JObject>()
            .Single(q => (string?)q["recipe"] == recipe)["steps"]!
      ).Cast<JObject>(),
    ];

  [Fact]
  // Fails when the planing step loses its file (mutant: the file step is dropped) or the chisel loses the hammer in the off hand.
  public void The_rough_casting_is_planed_with_chisel_and_hammer_then_the_file() {
    IReadOnlyList<JObject> steps = Steps("iiex:planed cast anvil (on the top)");

    Assert.Equal(2, steps.Count);
    Assert.Equal("game:chisel-*", (string)steps[0]["tool"]!);
    Assert.Equal("game:hammer-*", (string)steps[0]["offhand"]!);
    Assert.Equal(12, (int)steps[0]["hits"]!);
    Assert.Equal("iiex:file-*", (string)steps[1]["tool"]!);
    Assert.Equal(8, (int)steps[1]["hits"]!);
  }

  [Fact]
  // Fails when the planing route gives anything but the unfaced block (mutant: its output set back to castanvil-rough).
  public void The_rough_anvil_is_planed_into_the_bare_block() {
    JObject job = Route("Planed Cast Anvil (on the Top)");

    Assert.Equal("iiex:castanvil-rough", (string)job["inputs"]![0]!["code"]!);
    Assert.Equal("block", (string)job["outputs"]![0]!["type"]!);
    Assert.Equal("iiex:castanvil-bare", (string)job["outputs"]![0]!["code"]!);
    Assert.Equal("top", (string)job["show"]!["seat"]!);
  }

  [Fact]
  // Fails when a hand drill step is appended to the planing route (mutant: a handdrill step added), or a drilling recipe returns.
  public void The_anvil_takes_no_drill_step() {
    Assert.DoesNotContain(
      Steps("iiex:planed cast anvil (on the top)"),
      s => ((string?)s["tool"])!.StartsWith("iiex:handdrill")
    );
    Assert.DoesNotContain(
      ViceJobFiles.Jobs(),
      j => ((string?)j["name"])!.StartsWith("Drilled Cast Anvil")
    );
  }

  private static string ItemShape(string code) =>
    (string)
      DefinitionGoldens
        .Collect("iiex", Iiex)
        .OfType<ExItemDef>()
        .Single(d => d.Code == code)
        .ToJson()["shape"]!["base"]!;

  private static bool HasPritchel(string shape) =>
    JObject
      .Parse(
        File.ReadAllText(
          Path.Combine(
            RepoPaths.Assets("iiex"),
            "shapes",
            $"{shape.Split(':')[1]}.json"
          )
        )
      )
      .Descendants()
      .OfType<JProperty>()
      .Any(p =>
        p.Name == "name" && ((string?)p.Value)!.StartsWith("HeadPritchel")
      );

  [Theory]
  [InlineData("castanvil-rough", "iiex:block/castanvil/rough")]
  // Fails when an item is pointed back at the drilled body (mutant: castanvil-rough on block/castanvil/body), which draws the pritchel on the rough casting.
  public void The_rough_item_draws_its_own_shape_without_the_pritchel(
    string code,
    string shape
  ) {
    Assert.Equal(shape, ItemShape(code));
    Assert.False(HasPritchel(shape));
  }

  [Fact]
  // Fails when the drilled body shape loses its HeadPritchel elements, so the cored hole is not drawn.
  public void The_drilled_body_shape_has_the_pritchel() =>
    Assert.True(HasPritchel("iiex:block/castanvil/body"));
}
