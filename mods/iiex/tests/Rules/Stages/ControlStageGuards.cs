using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Definitions;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using Newtonsoft.Json.Linq;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>Every control of a block that builds in stages is offered by a stage the block has, so a control is not
/// hidden on the finished machine.</summary>
public class ControlStageGuards {
  /// <summary>One line per control of <paramref name="def"/> whose stage is not below its construction's stage
  /// count, or whose refit stage no refit has, as <c>code control: stage s of n</c>; empty when the block has no controls or no construction.</summary>
  public static List<string> Findings(JObject def) {
    JToken? construction = def["entityBehaviors"]
      ?.FirstOrDefault(b => (string?)b["name"] == "ExRightClickConstructable")
      ?["properties"];
    if (
      construction?["stages"] is not JArray list
      || def["attributes"]?["controls"] is not JArray controls
    )
      return [];

    int[] refits =
    [
      .. (construction["refits"] ?? new JArray()).Select(r =>
        ((JArray)r["stages"]!).Count
      ),
    ];
    bool Has(int stage) =>
      StagePoint.IsRefit(stage)
        ? Enumerable
          .Range(0, refits.Length)
          .Any(r =>
            stage > StagePoint.Of(r, 0) && stage <= StagePoint.Of(r, refits[r])
          )
        : stage < list.Count;
    return
    [
      .. controls
        .Where(c => !Has((int?)c["stage"] ?? 0))
        .Select(c =>
          $"{(string?)def["code"]} {(string?)c["id"]}: stage {(int?)c["stage"]} of {list.Count}"
        ),
    ];
  }

  // Fails when a control sits at a stage past the block's last (mutant: the shear's blades control at stage 3).
  [Fact]
  public void Every_control_stage_is_one_the_block_builds() {
    var defs = BlockLawGuards
      .Defs.Value.OfType<ExBlockDef>()
      .Select(DefinitionLayouts.Resolved)
      .Where(j =>
        j["entityBehaviors"] != null && j["attributes"]?["controls"] != null
      )
      .ToList();
    Premise.NotEmpty(defs, "blocks with controls and a construction");

    List<string> wrong = [.. defs.SelectMany(Findings)];
    Assert.True(wrong.Count == 0, string.Join("\n", wrong));
  }

  // Fails when Findings passes a stage equal to the stage count or past a refit's last, flags the last stage of
  // either, or reads a block with no construction.
  [Fact]
  [PlantedDefect(typeof(ControlStageGuards), nameof(Findings))]
  public void A_control_past_the_last_stage_is_refused() {
    JObject Def(int stageCount, params int[] controlStages) =>
      Refitted(stageCount, [], controlStages);
    JObject Refitted(
      int stageCount,
      int[] refitStages,
      params int[] controlStages
    ) =>
      new() {
        ["code"] = "m",
        ["entityBehaviors"] = new JArray(
          new JObject {
            ["name"] = "ExRightClickConstructable",
            ["properties"] = new JObject {
              ["stages"] = new JArray(
                Enumerable.Range(0, stageCount).Select(_ => new JObject())
              ),
              ["refits"] = new JArray(
                refitStages.Select(n => new JObject {
                  ["stages"] = new JArray(
                    Enumerable.Range(0, n).Select(_ => new JObject())
                  ),
                })
              ),
            },
          }
        ),
        ["attributes"] = new JObject {
          ["controls"] = new JArray(
            controlStages.Select(
              (s, i) => new JObject { ["id"] = $"c{i}", ["stage"] = s }
            )
          ),
        },
      };

    Assert.Equal(
      ["m c1: stage 3 of 3", "m c2: stage 4 of 3"],
      Findings(Def(3, 2, 3, 4))
    );
    Assert.Equal(
      ["m c2: stage 260 of 3", "m c4: stage 514 of 3", "m c5: stage 769 of 3"],
      Findings(Refitted(3, [3, 1], 257, 259, 260, 513, 514, 769))
    );
    Assert.Empty(
      Findings(
        new JObject {
          ["code"] = "m",
          ["attributes"] = new JObject {
            ["controls"] = new JArray(
              new JObject { ["id"] = "c", ["stage"] = 5 }
            ),
          },
        }
      )
    );
  }
}
