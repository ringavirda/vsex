using System.Collections.Generic;
using System.IO;
using System.Linq;
using ExpandedLib.Testing;
using Newtonsoft.Json.Linq;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>Every golden blocktype built by <c>ExRightClickConstructable</c> carries the
/// <c>BlockEntityInteract</c> block behaviour, which is what carries a click on the block to the
/// construction.</summary>
public class ConstructionBehaviourGuards {
  /// <summary>One line when <paramref name="blocktype"/> declares <c>ExRightClickConstructable</c>
  /// without a <c>BlockEntityInteract</c> block behaviour; empty otherwise.</summary>
  public static List<string> Findings(JObject blocktype) {
    var found = new List<string>();
    bool builds =
      blocktype["entityBehaviors"]
        ?.Any(b => (string?)b["name"] == "ExRightClickConstructable") == true;
    bool clickable =
      blocktype["behaviors"]
        ?.Any(b => (string?)b["name"] == "BlockEntityInteract") == true;
    if (builds && !clickable)
      found.Add("ExRightClickConstructable without BlockEntityInteract");
    return found;
  }

  [Fact]
  public void Every_construction_block_carries_the_interact_behaviour() {
    var files = SelectorCoverage.GoldenBlocktypes("iiex");
    Premise.NotEmpty(files, "golden blocktypes");

    var found = new List<string>();
    foreach (string path in files)
      foreach (
        string line in Findings(
          JObject.Parse(File.ReadAllText(Path.Combine(RepoPaths.Root, path)))
        )
      )
        found.Add($"{path}: {line}");

    Assert.True(found.Count == 0, string.Join("\n", found));
  }

  // Fails when Findings accepts a constructable block without the behaviour, or flags one that has it.
  [Fact]
  [PlantedDefect(typeof(ConstructionBehaviourGuards), nameof(Findings))]
  public void A_construction_block_without_the_interact_behaviour_is_refused() {
    JObject bare = JObject.Parse(
      """
      {
        "behaviors": [ { "name": "MultiblockStructure" } ],
        "entityBehaviors": [ { "name": "ExRightClickConstructable" } ]
      }
      """
    );
    JObject clickable = JObject.Parse(
      """
      {
        "behaviors": [ { "name": "BlockEntityInteract" } ],
        "entityBehaviors": [ { "name": "ExRightClickConstructable" } ]
      }
      """
    );
    JObject plain = JObject.Parse(
      """{ "behaviors": [ { "name": "MultiblockStructure" } ] }"""
    );

    Assert.Single(Findings(bare));
    Assert.Empty(Findings(clickable));
    Assert.Empty(Findings(plain));
  }
}
