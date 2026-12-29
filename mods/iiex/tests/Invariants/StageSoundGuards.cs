using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using ExpandedLib.Blocks;
using ExpandedLib.Testing;
using Vintagestory.API.Common;
using Vintagestory.API.Util;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>Every paid stage of every iiex construction plays a sound, whichever variant of each material
/// the player pays with and whichever tool the stage's pattern admits.</summary>
[Collection(SharedIiex.Name)]
public class StageSoundGuards(SharedIiex shared) {
  /// <summary>One line per stage after stage 0 of <paramref name="constructions"/> that some payment leaves
  /// silent: each material paid as a variant of <paramref name="world"/> without a place sound where it has
  /// one, then each item the stage's tool pattern matches, or the pattern itself when none does, asked
  /// for the stage's sound.</summary>
  /// <param name="world">The world whose items and blocks the materials and tools resolve to.</param>
  /// <param name="constructions">Each block code with its stage table.</param>
  /// <returns>Empty when every stage resolves a sound; a material that matches nothing is left out.</returns>
  public static List<string> Silent(
    IWorldAccessor world,
    IEnumerable<(string Block, ExConstructionStage[] Stages)> constructions
  ) {
    var candidates = new Dictionary<string, CollectibleObject[]>();
    var found = new List<string>();
    foreach ((string block, ExConstructionStage[] stages) in constructions)
      for (int i = 1; i < stages.Length; i++) {
        ExConstructionStage stage = stages[i];
        List<ItemStack> taken = [];
        foreach (
          ExConstructionIngredient ingredient in stage.RequireStacks ?? []
        ) {
          CollectibleObject[] matches = Matches(world, ingredient, candidates);
          if (matches.Length == 0)
            continue;
          CollectibleObject paid =
            matches.FirstOrDefault(c =>
              ExRightClickConstruction.PlaceSound(new ItemStack(c)) == null
            ) ?? matches[0];
          taken.Add(new ItemStack(paid));
        }
        string?[] tools =
          stage.Tool == null
            ? [null]
            :
            [
              .. world
                .Items.Where(item =>
                  item?.Code != null
                  && WildcardUtil.Match(stage.Tool, item.Code.ToString())
                )
                .Select(item => item.Code.ToString())
                .DefaultIfEmpty(stage.Tool),
            ];
        foreach (string? tool in tools)
          if (ExRightClickConstruction.PaidSound(stage, tool, taken) == null) {
            found.Add(
              $"{block} stage {i}: [{string.Join(", ", taken.Select(s => s.Collectible.Code))}] with {tool ?? "no tool"}"
            );
            break;
          }
      }
    return found;
  }

  private static CollectibleObject[] Matches(
    IWorldAccessor world,
    ExConstructionIngredient ingredient,
    Dictionary<string, CollectibleObject[]> cache
  ) {
    string code = Regex.Replace(ingredient.Code.ToString(), @"\{[^}]*\}", "*");
    string key = ingredient.Type + " " + code;
    if (cache.TryGetValue(key, out CollectibleObject[]? held))
      return held;
    IEnumerable<CollectibleObject> pool =
      ingredient.Type == EnumItemClass.Block
        ? world.Blocks.Where(b => b is { Id: not 0 })
        : world.Items;
    return cache[key] = [
      .. pool.Where(c =>
        c?.Code != null && WildcardUtil.Match(code, c.Code.ToString())
      ),
    ];
  }

  // Fails when a stage that names a tool and pays only material with no place sound resolves none: the
  // tool's default dropped behind the materials in ExRightClickConstruction.PaidSound.
  [Fact]
  public void Every_construction_stage_resolves_a_sound() {
    TestWorld world = shared.World;
    var constructions =
      new Dictionary<string, (string, ExConstructionStage[])>();
    foreach (Block block in world.World.Blocks.Where(b => b?.Code != null))
      foreach (
        BlockEntityBehaviorType behaviour in block.BlockEntityBehaviors ?? []
      )
        if (behaviour.Name == "ExRightClickConstructable")
          constructions.TryAdd(
            behaviour.properties["stages"].ToString(),
            (
              block.Code.ToString(),
              behaviour.properties["stages"].AsObject<ExConstructionStage[]>([])
            )
          );

    Assert.Empty(
      Silent(
        world.World,
        Premise.NotEmpty(constructions.Values, "iiex construction stage tables")
      )
    );
  }

  // Fails when Silent passes an axe stage paying only an unsounded part, or flags a stage that sounds by
  // its material's places entry, by the hammer's default, by the build sound or by its own sound.
  [Fact]
  [PlantedDefect(typeof(StageSoundGuards), nameof(Silent))]
  public void A_tool_stage_paying_only_an_unsounded_part_with_a_silent_tool_is_reported() {
    using var world = new TestWorld();
    world.RegisterItem("game:hammer-iron");
    world.RegisterItem("game:axe-iron");
    world.RegisterItem("test:part");
    world.RegisterItem("iiex:bolt");
    ExConstructionStage Stage(
      string? tool,
      string material,
      string? sound = null
    ) =>
      new() {
        Tool = tool,
        Sound = sound,
        RequireStacks =
        [
          new ExConstructionIngredient
          {
            Type = EnumItemClass.Item,
            Code = new AssetLocation(material),
            Quantity = 1,
          },
        ],
      };

    Assert.Equal(
      ["test:frame stage 1: [test:part] with game:axe-iron"],
      Silent(
        world.World,
        [
          (
            "test:frame",
            [
              new ExConstructionStage(),
              Stage("game:axe-*", "test:part"),
              Stage("game:axe-*", "iiex:bolt"),
              Stage("game:hammer-*", "test:part"),
              Stage(null, "test:part"),
              Stage("game:axe-*", "test:part", "game:sounds/block/planks"),
            ]
          ),
        ]
      )
    );
  }
}
