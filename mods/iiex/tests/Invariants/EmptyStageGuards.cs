using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Testing;
using Vintagestory.API.Common;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>Every iiex construction stage after the first names a material or a tool, in a world loaded
/// as the game: a stage that names none reads as free to every list built from the stage data. Every
/// stage has a name of its own, which the save keeps the built stage under.</summary>
[Collection(ItemViewsCollection.Name)]
public class EmptyStageGuards {
  // Fails when a hearth's tuyere stages lose their ingredient: coldblasthearth stages 3 and 4, cupolahearth 9 and 10.
  [Fact]
  public void No_stage_after_the_first_is_empty() {
    using TestWorld world = ItemViewsCollection.LoadIiex();

    IReadOnlyList<string> empty = Empty(Staged(world));

    Assert.True(
      empty.Count == 0,
      "stages that name no material or tool:\n" + string.Join("\n", empty)
    );
  }

  // Fails when Empty passes a later stage that names nothing, or names a first stage, a paid one or a tool's.
  [Fact]
  [PlantedDefect(typeof(EmptyStageGuards), nameof(Empty))]
  public void A_later_stage_that_names_nothing_is_found() =>
    Assert.Equal(
      ["iiex:a stage 3"],
      Empty([
        (
          "iiex:a",
          [
            new ExConstructionStage(),
            new ExConstructionStage
            {
              RequireStacks = [new ExConstructionIngredient()],
            },
            new ExConstructionStage { Tool = "game:hammer-*" },
            new ExConstructionStage(),
          ]
        ),
      ])
    );

  // Fails when a stage loses its name, or takes another's, in any iiex construction.
  [Fact]
  public void Every_stage_has_a_name_of_its_own() {
    using TestWorld world = ItemViewsCollection.LoadIiex();

    IReadOnlyList<string> unnamed = Unnamed(Staged(world));

    Assert.True(
      unnamed.Count == 0,
      "stages with no name of their own:\n" + string.Join("\n", unnamed)
    );
  }

  // Fails when Unnamed passes a stage with no name or an empty one, or a name used twice.
  [Fact]
  [PlantedDefect(typeof(EmptyStageGuards), nameof(Unnamed))]
  public void A_missing_or_repeated_name_is_found() =>
    Assert.Equal(
      ["iiex:a stage 1", "iiex:a stage 2", "iiex:a stage 3"],
      Unnamed([
        (
          "iiex:a",
          [
            new ExConstructionStage { Name = "frame" },
            new ExConstructionStage(),
            new ExConstructionStage { Name = "" },
            new ExConstructionStage { Name = "frame" },
          ]
        ),
      ])
    );

  /// <summary>The stages that have no name, an empty one, or the name of an earlier stage of their
  /// block.</summary>
  /// <param name="staged">Each block's code with its stages in order.</param>
  /// <returns>One line per stage, <c>code stage index</c>; empty when every name is its own.</returns>
  public static IReadOnlyList<string> Unnamed(
    IEnumerable<(string Code, ExConstructionStage[] Stages)> staged
  ) {
    var unnamed = new List<string>();
    foreach ((string code, ExConstructionStage[] stages) in staged) {
      var taken = new HashSet<string>();
      for (int i = 0; i < stages.Length; i++)
        if (stages[i].Name is not { Length: > 0 } name || !taken.Add(name))
          unnamed.Add($"{code} stage {i}");
    }
    return unnamed;
  }

  private static IReadOnlyList<(
    string Code,
    ExConstructionStage[] Stages
  )> Staged(TestWorld world) =>
    Premise.NotEmpty(
      world
        .World.Blocks.Where(b => b?.Code?.Domain == "iiex")
        .Select(b => (Code: b.Code.ToString(), Stages: StagesOf(b)))
        .Where(b => b.Stages != null)
        .Select(b => (b.Code, b.Stages!))
        .ToList(),
      "iiex blocks with construction stages"
    );

  /// <summary>The stages after a block's first that name neither a material nor a tool.</summary>
  /// <param name="staged">Each block's code with its stages in order.</param>
  /// <returns>One line per stage, <c>code stage index</c>; empty when every stage names one.</returns>
  public static IReadOnlyList<string> Empty(
    IEnumerable<(string Code, ExConstructionStage[] Stages)> staged
  ) {
    var empty = new List<string>();
    foreach ((string code, ExConstructionStage[] stages) in staged)
      for (int i = 1; i < stages.Length; i++)
        if (
          stages[i].RequireStacks is not { Length: > 0 }
          && stages[i].Tool == null
        )
          empty.Add($"{code} stage {i}");
    return empty;
  }

  private static ExConstructionStage[]? StagesOf(Block block) =>
    block
      .BlockEntityBehaviors?.FirstOrDefault(b =>
        b.Name == nameof(ExRightClickConstructable)
      )
      ?.properties?["stages"].AsObject<ExConstructionStage[]>(null);
}
