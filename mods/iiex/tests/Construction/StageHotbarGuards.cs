using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using IronIndustryExpanded.Items;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Util;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>Everything a construction stage of an alpha machine asks for fits the hotbar at once: its tool, the stacks
/// of its exact bill and, where the stage opens ports, one stack of shaft keys. The off-hand tool is not counted.</summary>
[Collection(IiexWorldCollection.Name)]
public class StageHotbarGuards(IiexWorld shared) : IClassFixture<IiexWorld> {
  private const int HotbarSlots = 10;

  // Stack sizes of the game's items a stage names, by the first word of the code.
  private static readonly Dictionary<string, int> GameStacks = new() {
    ["book"] = 1,
    ["burnedbrick"] = 64,
    ["candle"] = 32,
    ["clay"] = 64,
    ["ingot"] = 16,
    ["leather"] = 64,
    ["metalnailsandstrips"] = 32,
    ["metalplate"] = 8,
    ["mortar"] = 64,
    ["plank"] = 64,
    ["refractorybrick"] = 64,
    ["resin"] = 32,
    ["rod"] = 16,
    ["sand"] = 64,
    ["stone"] = 64,
    ["woodenaxle"] = 16,
  };

  private int StackOf(string code) {
    // The game's items are not in the world, named with its domain or none, plainly or in an "@(" regex.
    Match game = Regex.Match(code, @"^(?:@\()?(?:game:)?([a-z]+)(?![a-z]*:)");
    if (game.Success)
      return GameStacks[game.Groups[1].Value];
    var world = shared.World.World;
    return world
      .Items.Cast<CollectibleObject>()
      .Concat(world.Blocks)
      .Where(c =>
        c?.Code != null && WildcardUtil.Match(code, c.Code.ToString())
      )
      .Min(c => c.MaxStackSize);
  }

  private int Slots(JToken stage) {
    int bill = (stage["requireStacks"] ?? new JArray())
      .GroupBy(
        s => Regex.Replace((string)s["code"]!, @"\{\w+\}", "*"),
        s => (int?)s["quantity"] ?? 1
      )
      .Sum(g => (g.Sum() + StackOf(g.Key) - 1) / StackOf(g.Key));
    return bill
      + (stage["tool"] != null ? 1 : 0)
      + ((bool?)stage["opensPorts"] == true ? 1 : 0);
  }

  // Fails when a stage's tool and bill need an eleventh slot (the plain bearing back at a stack of 1: the shear).
  [Fact]
  public void Every_stage_bill_fits_the_hotbar() {
    var machines = shared
      .World.World.Blocks.Where(b =>
        b?.Code?.Domain == "iiex"
        && !IiexReleases.LaterCodes.Any(w => WildcardUtil.Match(w, b.Code.Path))
      )
      .Select(b =>
        (
          Code: b.Code.ToString(),
          Stages: b.BlockEntityBehaviors?.FirstOrDefault(e =>
              e.Name == "ExRightClickConstructable"
            )
            ?.properties?.Token["stages"] as JArray
        )
      )
      .Where(m => m.Stages != null)
      .ToList();
    Assert.Contains(machines, m => m.Code.StartsWith("iiex:forming-shear-"));

    Assert.Empty(
      machines.SelectMany(m =>
        m.Stages!.Select((s, i) => (Index: i, Slots: Slots(s)))
          .Where(s => s.Slots > HotbarSlots)
          .Select(s => $"{m.Code} stage {s.Index}: {s.Slots} slots")
      )
    );
  }
}
