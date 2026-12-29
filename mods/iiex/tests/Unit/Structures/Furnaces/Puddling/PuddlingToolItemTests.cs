using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Definitions;
using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.Furnaces.Puddling;
using Newtonsoft.Json.Linq;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The rabble and the paddle: both lean on a wall in ground storage and are carried on the shoulder, as a vanilla spear is.</summary>
public class PuddlingToolItemTests {
  private static readonly System.Reflection.Assembly Iiex =
    typeof(PuddlingToolItemDefinitions).Assembly;

  public static IEnumerable<object[]> Tools() =>
    [
      [PuddlingToolItemDefinitions.RabbleCode],
      [PuddlingToolItemDefinitions.PaddleCode],
    ];

  private static JToken ToolJson(string code) =>
    DefinitionGoldens
      .Collect("iiex", Iiex)
      .OfType<ExItemDef>()
      .Single(d => d.Code == code)
      .ToJson();

  // Fails when a bar loses its GroundStorable behaviour, the layout changes from WallHalves, the wall height
  // drops below the leaning head, or the leaning transform is dropped; the paddle's behaviour removed.
  [Theory]
  [MemberData(nameof(Tools))]
  public void Puddling_tools_lean_on_a_wall(string code) {
    JToken json = ToolJson(code);
    JToken storable = json["behaviors"]!.Single(b =>
      (string?)b["name"] == "GroundStorable"
    )["properties"]!;
    Assert.Equal("WallHalves", (string?)storable["layout"]);
    Assert.Equal(3, (int)storable["wallOffY"]!);
    Assert.True((bool)storable["ctrlKey"]!);
    JToken transform = json["attributes"]!["groundStorageTransform"]!;
    Assert.Equal(16, (double)transform["rotation"]!["x"]!);
    Assert.InRange((double)transform["scale"]!, 0.5, 1.0);
  }

  // Fails when a bar loses the AnimationAuthoritative behaviour or its onlyOnEntity flag or game-domain strikeSound, the breaktool hit
  // animation, or the wrench's attack power.
  [Theory]
  [MemberData(nameof(Tools))]
  public void Puddling_tools_strike_creatures_as_an_axe_does(string code) {
    JToken json = ToolJson(code);
    JToken authoritative = json["behaviors"]!.Single(b =>
      (string?)b["name"] == "AnimationAuthoritative"
    )["properties"]!;
    Assert.True((bool)authoritative["onlyOnEntity"]!);
    Assert.Equal(
      "game:sounds/player/strike",
      (string?)authoritative["strikeSound"]
    );
    Assert.Equal("breaktool", (string?)json["heldTpHitAnimation"]);
    Assert.Equal(2.25, (double)json["attackpower"]!);
  }

  // Fails when a bar loses the spear's idle or ready animation or its third-person hand transform.
  [Theory]
  [MemberData(nameof(Tools))]
  public void Puddling_tools_are_carried_as_a_spear_is(string code) {
    JToken json = ToolJson(code);
    Assert.Equal("spearidle", (string?)json["heldTpIdleAnimation"]);
    Assert.Equal("spearidle", (string?)json["heldRightReadyAnimation"]);
    JToken hand = json["tpHandTransform"]!;
    double length = code == PuddlingToolItemDefinitions.RabbleCode ? 48 : 44;
    double grip = Math.Round(0.3834 * length / 16, 4);
    Assert.Equal(grip, (double)hand["origin"]!["y"]!);
    Assert.Equal(-0.5, (double)hand["translation"]!["x"]!);
    Assert.Equal(
      Math.Round((0.38 / 16 - grip) / 1.0, 3),
      (double)hand["translation"]!["y"]!
    );
    Assert.Equal(-0.494, (double)hand["translation"]!["z"]!);
    Assert.Equal(-90, (double)hand["rotation"]!["x"]!);
    Assert.Equal(-90, (double)hand["rotation"]!["z"]!);
    Assert.Equal(1.0, (double)hand["scale"]!);
  }
}
