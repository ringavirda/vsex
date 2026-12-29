using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using ExpandedLib.Definitions;
using ExpandedLib.Helpers;
using ExpandedLib.Registries;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Casting;
using IronIndustryExpanded.BlockStructures.Structural;
using Vintagestory.API.Common;
using Vintagestory.API.Util;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>What the cast-iron structural splits give back under the cheap recipe level, against what the joins take, and the
/// texture keys the structural blocks name against what their shapes draw.</summary>
[Collection(SharedIiex.Name)]
public class StructuralCheapSplitTests(SharedIiex shared) {
  private static readonly System.Reflection.Assembly Iiex =
    typeof(PatternItemDefinitions).Assembly;

  private TestWorld _world => shared.World;

  private GridRecipe Recipe(string name) =>
    _world.World.GridRecipes.First(r =>
      r.Name.ToString()
        .Equals($"iiex:{name}", StringComparison.OrdinalIgnoreCase)
    );

  private static int Taken(
    GridRecipe join,
    System.Func<CraftingRecipeIngredient, bool> pick
  ) =>
    join
      .ResolvedIngredients.Where(i => i?.Code != null && !i.IsTool && pick(i))
      .Sum(i => i.Quantity);

  private static readonly string[] BrickStates =
  [
    .. StructuralDefinitions.Bricks.Where(b => b != "slag"),
    "slag",
  ];

  private static string Kind(string state) =>
    state switch {
      "fire" => "Fire Brick",
      "slag" => "Slag Brick",
      _ => "Coloured Brick",
    };

  private static string Cap(string state) =>
    char.ToUpperInvariant(state[0]) + state[1..];

  // The split's output is what the join consumed of that item, and each returned stack is what the join consumed of the
  // item it matches.
  private IEnumerable<string> Mismatches(string join, string split) {
    GridRecipe joined = Recipe(join);
    GridRecipe cut = Recipe(split);
    AssetLocation output = cut.Output.Code;
    int took = Taken(joined, i => i.Code.Path == output.Path);
    int gave = cut.Output.ResolvedItemStack.StackSize;
    if (took != gave)
      yield return $"{split} gives {gave} {output} and {join} takes {took}";

    CraftingRecipeIngredient block = cut.ResolvedIngredients.First(i =>
      i?.Code != null && !i.IsTool
    );
    if (block.ReturnedStack == null)
      yield break;
    AssetLocation back = block.ReturnedStack.Code;
    joined = _world.World.GridRecipes.First(r =>
      r.Name.ToString()
        .Equals($"iiex:{join}", StringComparison.OrdinalIgnoreCase)
      && Taken(r, i => WildcardUtil.Match(i.Code, back)) > 0
    );
    took = Taken(joined, i => WildcardUtil.Match(i.Code, back));
    int returned = block.ReturnedStack.ResolvedItemStack.StackSize;
    if (took != returned || block.ReturnedStack.Quantity != returned)
      yield return $"{split} returns {returned} ({block.ReturnedStack.Quantity}) {back} and {join} takes {took}";
  }

  [Fact]
  // Fails when a split gives back other than the join took at cheap: a cast plate pinned to a smaller output than the join
  // takes (the floor split's output pinned at 1 plate against the join's 2), or bricks returned at their normal count.
  public void Under_cheap_a_brick_split_gives_back_what_the_join_took() {
    using var cheap = new CheapLevel(_world);
    (string Join, string Split)[] families =
    [
      ("Floor-Plate Floor", "Floor-Plate Floor Split"),
      ("Floor-Plate Stairs", "Floor-Plate Stairs Split"),
      ("Wall Box", "Wall Box Split"),
    ];

    string[] mismatches =
    [
      .. families.SelectMany(f =>
        BrickStates.SelectMany(state =>
          Mismatches(
            $"{f.Join} ({Kind(state)})",
            $"{f.Split} ({Cap(state)} Brick)"
          )
        )
      ),
    ];

    Assert.Empty(mismatches);
    Assert.Equal(
      2,
      Recipe(
        "Floor-Plate Floor Split (Black Brick)"
      ).Output.ResolvedItemStack.StackSize
    );
  }

  [Fact]
  // Fails when a second catalogue key matches a cast piece, so one output has two keys ruling its splits (mutant: "castchequerplate-grid" added beside the split key).
  public void Each_cast_piece_has_one_cost_key() {
    string[] pieces =
    [
      "iiex:castplate-chequer",
      "iiex:castplate-casing",
      "iiex:castwallbox",
    ];
    Dictionary<string, RecipeCostEntry> catalogue =
      IiexRecipeConfig.DefaultCatalogue();

    foreach (string piece in pieces)
      Assert.Single(catalogue.Values, e => e.Match == piece);
  }

  [Fact]
  // Fails when the binder split's pin is dropped (it then gives back 2 rods against the join's 1), or a railing split's
  // returned rods are left at their normal count.
  public void Under_cheap_the_binder_and_railing_splits_give_back_what_the_join_took() {
    using var cheap = new CheapLevel(_world);
    (string Join, string Split)[] pairs =
    [
      ("Binder", "Binder Split"),
      ("Cast-Iron Railing (Straight)", "Cast-Iron Railing Split (Straight)"),
      ("Cast-Iron Railing (Raking)", "Cast-Iron Railing Split (Raking)"),
    ];

    string[] mismatches =
    [
      .. pairs.SelectMany(p => Mismatches(p.Join, p.Split)),
    ];

    Assert.Empty(mismatches);
    Assert.Equal(1, Recipe("Binder Split").Output.ResolvedItemStack.StackSize);
  }

  [Fact]
  // Fails when the rod output pin spreads to a recipe outside the binder split.
  public void The_rod_pin_matches_only_the_binder_split() {
    using var cheap = new CheapLevel(_world);

    string[] names =
    [
      .. _world
        .World.GridRecipes.Where(r =>
          r.Output?.Code?.ToString() == "game:rod-iron"
        )
        .Select(r => r.Name.ToString()),
    ];

    Assert.All(
      names,
      n => Assert.Equal("iiex:binder split", n.ToLowerInvariant())
    );
  }

  private static readonly Regex ShapeRef = new(
    "\"iiex:((?:castiron|mpenergy)/[a-z-]+|binder)\"",
    RegexOptions.Compiled
  );

  private static readonly Regex Drawn = new(
    "\"#([a-z0-9-]+)\"",
    RegexOptions.Compiled
  );

  [Fact]
  // Fails when a structural blocktype keys a texture that neither its shape nor, on a stair, its railing parts draw, the
  // particle key aside (the floor's `brick` against `#fire1`): every brick state then renders the shape's fire brick.
  public void Each_structural_blocktype_keys_only_textures_its_shape_draws() {
    ExBlockDef[] blocks =
    [
      .. DefinitionGoldens
        .Collect("iiex", Iiex)
        .OfType<ExBlockDef>()
        .Where(d => d.Code.StartsWith("castiron-") || d.Code == "binder"),
    ];
    var undrawn = new List<string>();

    foreach (ExBlockDef block in blocks) {
      var json = (Newtonsoft.Json.Linq.JObject)block.ToJson();
      string text = json.ToString();
      HashSet<string> drawn =
      [
        .. ShapeRef
          .Matches(text)
          .Select(m => m.Groups[1].Value)
          .Distinct()
          .SelectMany(path =>
            Drawn
              .Matches(
                File.ReadAllText(
                  Path.Combine(
                    RepoPaths.Mod("iiex"),
                    "assets",
                    "iiex",
                    "shapes",
                    $"{path}.json"
                  )
                )
              )
              .Select(m => m.Groups[1].Value)
          ),
      ];
      if (block.Code is "castiron-stairs" or "castiron-gratestairs")
        drawn.UnionWith(
          Directory
            .EnumerateFiles(
              Path.Combine(
                RepoPaths.Mod("iiex"),
                "assets",
                "iiex",
                "shapes",
                "castiron",
                "railing-parts"
              ),
              "*.json"
            )
            .SelectMany(f =>
              Drawn.Matches(File.ReadAllText(f)).Select(m => m.Groups[1].Value)
            )
        );
      IEnumerable<string> keys =
        ((Newtonsoft.Json.Linq.JObject?)json["textures"])
          ?.Properties()
          .Select(p => p.Name)
        ?? [];
      keys = keys.Concat(
        ((Newtonsoft.Json.Linq.JObject?)json["texturesByType"])
          ?.Properties()
          .SelectMany(p => ((Newtonsoft.Json.Linq.JObject)p.Value).Properties())
          .Select(p => p.Name)
          ?? []
      );
      undrawn.AddRange(
        keys.Distinct()
          .Where(k => k != IiexBlockDefaults.ParticleKey && !drawn.Contains(k))
          .Select(k => $"{block.Code}: {k}")
      );
    }

    Assert.NotEmpty(blocks);
    Assert.Empty(undrawn);
  }
}
