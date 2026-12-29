using System.Collections.Generic;
using System.IO;
using System.Linq;
using ExpandedLib.Assembling;
using ExpandedLib.Testing;
using IronIndustryExpanded.Networks.Molten.Ladles;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Util;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>Every item or block a player gesture reads from the off hand carries the off-hand storage flag,
/// so the game's off-hand slot takes it: the workbench and vice step hands, the charging box's fuel and scrap,
/// the ladle cover's fuels, the flask pit's sand and the tool each part fixed or laid by hand asks for.</summary>
[Collection(SharedIiex.Name)]
public class OffHandItemGuards(SharedIiex shared) {
  private readonly TestWorld _world = shared.World;

  /// <summary>The flask pit's sand, as <c>ItemDiagram</c> reads it.</summary>
  private const string FlaskPitSand = "game:sand-*";

  // Fails when a gesture's off-hand item lacks the Offhand bit: removing it from one item names that item.
  [Fact]
  public void Every_item_a_gesture_reads_from_the_off_hand_takes_the_off_hand_flag() {
    IReadOnlyList<string> findings = Unflagged(
      _world.World,
      Patterns(_world.World)
    );

    Assert.True(
      findings.Count == 0,
      "Off-hand items the game's off-hand slot refuses:\n"
        + string.Join("\n", findings)
    );
  }

  // Fails when Unflagged passes an item without the Offhand bit, or a pattern that matches nothing.
  [Fact]
  [PlantedDefect(typeof(OffHandItemGuards), nameof(Unflagged))]
  public void An_item_without_the_off_hand_bit_and_a_pattern_without_items_are_named() {
    IReadOnlyList<string> findings = Unflagged(
      _world.World,
      new SortedDictionary<string, string> {
        ["game:ingot-iron"] = "a",
        ["game:hammer-iron"] = "b",
        ["test:none-*"] = "c",
      }
    );

    Assert.Equal(
      [
        "game:ingot-iron: storage flags 5 (a)",
        "test:none-*: matches nothing (c)",
      ],
      findings
    );
  }

  /// <summary>The patterns a gesture reads from the off hand, each with where it is read.</summary>
  private static SortedDictionary<string, string> Patterns(IWorldAccessor world) {
    string config = Path.Combine(
      RepoPaths.Mod("iiex"),
      "assets",
      "iiex",
      "config"
    );
    var patterns = new SortedDictionary<string, string>(
      System.StringComparer.Ordinal
    ) {
      [FlaskPitSand] = "flask pit sand",
      ["iiex:boltblank"] = "screw plate",
      ["iiex:vicescrewblank"] = "screw plate",
    };
    foreach (
      JToken material in Premise.NotEmpty(
        JObject.Parse(
          File.ReadAllText(Path.Combine(config, "materialroles.json"))
        )["materials"]!.Where(m => (string?)m["role"] is "fuel" or "scrap"),
        "fuel and scrap roles"
      )
    )
      patterns.TryAdd(
        (string)material["code"]!,
        $"charging box {(string)material["role"]!}"
      );
    foreach (string sequences in new[] { "workbench", "workbench-vice" }) {
      JToken root =
        sequences == "workbench-vice"
          ? ViceJobFiles.Sequences()
          : JToken.Parse(
            File.ReadAllText(
              Path.Combine(config, "craftsequences", sequences + ".json")
            )
          );
      foreach (
        string code in Premise.NotEmpty(
          ((JContainer)root)
            .Descendants()
            .OfType<JProperty>()
            .Where(p =>
              p.Name == "offhand" && p.Value.Type == JTokenType.String
            )
            .Select(p => (string)p.Value!),
          sequences + " offhand keys"
        )
      )
        patterns.TryAdd(code, sequences + " step hand");
    }
    foreach (ItemStack fuel in LadleCover.Stacks(world))
      patterns.TryAdd(fuel.Collectible.Code.ToString(), "ladle cover fuel");
    foreach (
      string tool in Premise.NotEmpty(
        world
          .Blocks.Where(b => b?.Code?.Domain == "iiex")
          .Select(b => HandAssemblySpec.Of(b)?.Tool)
          .OfType<string>()
          .Distinct(),
        "hand assembly tools"
      )
    )
      patterns.TryAdd(tool, "hand assembly tool");
    return patterns;
  }

  /// <summary>The patterns whose collectibles the game's off-hand slot refuses, or that match none.</summary>
  /// <param name="world">The loaded world whose items and blocks the patterns match.</param>
  /// <param name="patterns">Each code or <c>*</c> pattern with the gesture that reads it.</param>
  /// <returns>One <c>code: reason (gesture)</c> line per refused collectible or empty pattern, in order; empty
  /// when every match takes the off hand.</returns>
  public static IReadOnlyList<string> Unflagged(
    IWorldAccessor world,
    IReadOnlyDictionary<string, string> patterns
  ) {
    var found = new List<string>();
    foreach ((string pattern, string gesture) in patterns) {
      CollectibleObject[] matches =
      [
        .. world
          .Items.Where(i => i?.Code != null)
          .Cast<CollectibleObject>()
          .Concat(world.Blocks.Where(b => b is { Id: not 0 }))
          .Where(c => WildcardUtil.Match(pattern, c.Code.ToString())),
      ];
      if (matches.Length == 0)
        found.Add($"{pattern}: matches nothing ({gesture})");
      foreach (CollectibleObject c in matches)
        if (!OffHandRule.Takes(new ItemStack(c)))
          found.Add(
            $"{c.Code}: storage flags {(int)c.GetStorageFlags(new ItemStack(c))} ({gesture})"
          );
    }
    found.Sort(System.StringComparer.Ordinal);
    return found;
  }
}
