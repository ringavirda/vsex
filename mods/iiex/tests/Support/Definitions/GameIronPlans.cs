using System;
using System.Collections.Generic;
using System.IO;
using ExpandedLib.Testing;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.GameContent;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The game's smithing plans for iron ingots, plates, rods and nails, registered beside iiex's for as long
/// as the instance lives.</summary>
internal sealed class GameIronPlans : IDisposable {
  private readonly RecipeRegistrySystem _registry;
  private readonly List<SmithingRecipe> _plans = [];

  /// <param name="world">The world whose recipe registry takes the plans.</param>
  public GameIronPlans(IWorldAccessor world) {
    _registry = world.Api.ModLoader.GetModSystem<RecipeRegistrySystem>();
    string game = VsAssemblyResolver.InstallPath!;
    foreach (string file in new[] { "ingot", "plate", "rod", "nails" }) {
      JToken plans = JToken.Parse(
        File.ReadAllText(
            Path.Combine(
              game,
              "assets/survival/recipes/smithing",
              file + ".json"
            )
          )
          .Replace("ingot-*", "ingot-iron")
          .Replace("{metal}", "iron")
      );
      foreach (JToken plan in plans is JArray all ? all : new JArray(plans)) {
        plan["ingredient"]!["allowedVariants"]?.Parent!.Remove();
        var recipe = plan.ToObject<SmithingRecipe>()!;
        Assert.True(recipe.Resolve(world, file));
        _plans.Add(recipe);
      }
    }
    _registry.SmithingRecipes.AddRange(_plans);
  }

  public void Dispose() => _registry.SmithingRecipes.RemoveAll(_plans.Contains);
}
