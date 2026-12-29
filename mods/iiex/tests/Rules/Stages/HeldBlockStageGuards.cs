using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using ExpandedLib.Blocks;
using ExpandedLib.Testing;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>Every golden construction stage paid in blocks is taken from a held block, with or without a
/// tool, the stored wildcards of the earlier stages filled in.</summary>
public class HeldBlockStageGuards {
  private const string Variant = "andesite";

  private sealed class StubBlockEntity : BlockEntity;

  /// <summary>The stage indexes of <paramref name="blocktype"/> that require a stack of type block; empty
  /// when it declares no <c>ExRightClickConstructable</c>.</summary>
  public static List<int> BlockStages(JObject blocktype) {
    var found = new List<int>();
    JArray? stages =
      blocktype["entityBehaviors"]
        ?.FirstOrDefault(b => (string?)b["name"] == "ExRightClickConstructable")
        ?["properties"]?["stages"] as JArray;
    for (int i = 1; i < (stages?.Count ?? 0); i++)
      if (
        stages![i]!["requireStacks"] is JArray stacks
        && stacks.Any(s => (string?)s["type"] == "block")
      )
        found.Add(i);
    return found;
  }

  private static string Concrete(string code) =>
    Regex.Replace(code.Replace("*", Variant), @"\{[^}]+\}", Variant);

  // The stage resolves every stack up to the one the held block pays.
  private static void RegisterRest(TestWorld world, JArray stacks) {
    int id = 9600;
    foreach (JToken stack in stacks) {
      var code = new AssetLocation(Concrete((string)stack["code"]!));
      if ((string?)stack["type"] != "block") {
        if (world.GetItem(code) == null)
          world.RegisterItem(code.ToString());
      } else if (world.World.GetBlock(code) == null)
        world.Register(
          TestBlocks.Configure(new Block(), code.ToString(), id++)
        );
    }
  }

  /// <summary>One line per block stage of <paramref name="blocktype"/> that a held block of its first
  /// required code does not pay; empty when every one does.</summary>
  public static List<string> Findings(JObject blocktype) {
    var found = new List<string>();
    List<int> indexes = BlockStages(blocktype);
    if (indexes.Count == 0)
      return found;
    JToken properties = blocktype["entityBehaviors"]!.First(b =>
      (string?)b["name"] == "ExRightClickConstructable"
    )["properties"]!;
    foreach (int index in indexes) {
      JToken stack = properties["stages"]![index]!["requireStacks"]!.First(s =>
        (string?)s["type"] == "block"
      );
      string code = (string)stack["code"]!;

      using var world = new TestWorld();
      var principal = TestBlocks.Configure(new Block(), "test:station", 9500);
      var held = TestBlocks.Configure(
        new Block(),
        Concrete(code),
        9501,
        ("rock", Variant)
      );
      world.Register(held);
      RegisterRest(
        world,
        (JArray)properties["stages"]![index]!["requireStacks"]!
      );
      var entity = new StubBlockEntity { Block = principal };
      var construction = new ExRightClickConstructable(entity);
      entity.Behaviors.Add(construction);
      world.Place(new BlockPos(10, 5, 10), principal, entity);
      construction.Initialize(world.Api, new JsonObject(properties));
      construction.Construction.CurrentCompletedStage = index - 1;
      foreach (Match m in Regex.Matches(properties.ToString(), @"\{([a-z]+)\}"))
        construction.Construction.StoredWildCards[m.Groups[1].Value] = Variant;

      if (!construction.NextStageTakesBlock(new ItemStack(held, 4)))
        found.Add($"stage {index} does not take {Concrete(code)} held");
    }
    return found;
  }

  [Fact]
  public void Every_block_stage_takes_a_held_block() {
    var files = SelectorCoverage.GoldenBlocktypes("iiex");
    Premise.NotEmpty(files, "golden blocktypes");

    var found = new List<string>();
    int stages = 0;
    foreach (string path in files) {
      JObject blocktype = JObject.Parse(
        File.ReadAllText(Path.Combine(RepoPaths.Root, path))
      );
      stages += BlockStages(blocktype).Count;
      foreach (string line in Findings(blocktype))
        found.Add($"{path}: {line}");
    }

    Premise.NotEmpty(Enumerable.Range(0, stages), "block stages");
    Assert.True(found.Count == 0, string.Join("\n", found));
  }

  // Fails when BlockStages skips a stage that names a tool, or counts one that requires no block.
  [Fact]
  [PlantedDefect(typeof(HeldBlockStageGuards), nameof(BlockStages))]
  public void Only_the_stages_paid_in_blocks_are_counted() {
    JObject blocktype = JObject.Parse(
      """
      {
        "entityBehaviors": [ { "name": "ExRightClickConstructable", "properties": { "stages": [
          { "requireStacks": [ { "type": "block", "code": "game:sand-*" } ] },
          { "requireStacks": [ { "type": "block", "code": "game:sand-*" } ] },
          { "tool": "game:hammer-*", "requireStacks": [ { "type": "block", "code": "game:sand-*" } ] },
          { "requireStacks": [ { "type": "item", "code": "game:rivet" } ] },
          { "tool": "game:hammer-*" }
        ] } } ]
      }
      """
    );

    Assert.Equal([1, 2], BlockStages(blocktype));
  }
}
