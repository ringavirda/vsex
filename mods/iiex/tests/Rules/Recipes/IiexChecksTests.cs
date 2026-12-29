using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using ExpandedLib.Checks;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Casting;
using Newtonsoft.Json.Linq;
using NSubstitute;
using Vintagestory.API.Common;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>What <see cref="IiexChecks.Declare"/> hands exlib's checks.</summary>
[Collection(ItemViewsCollection.Name)]
public class IiexChecksTests {
  // Fails when Declare stops declaring the workbench grid: the 5 x 5 small flask recipe is then
  // larger than the hand grid.
  [Fact]
  public void Declare_holds_grid_recipes_to_the_workbench_grid() {
    IiexChecks.Declare("iiex");

    GridRecipes.Result result = GridRecipes.Check(
      "iiex",
      ("iiex", typeof(IronIndustryExpandedModSystem).Assembly)
    );

    Assert.True(result.Recipes > 0, "iiex ships no grid recipe");
    Assert.Empty(result.Findings.Where(f => f.Contains("is larger than")));
  }

  // Fails when a Collision exemption of Declare names a recipe position no finding of the grid
  // check carries, as when a route inserted into viceroutes.json moves the recipes behind it.
  [Fact]
  public void Declare_exempts_only_collisions_the_grid_check_finds() {
    IiexChecks.Declare("iiex");
    GridRecipes.Result result = GridRecipes.Check(
      "iiex",
      IiexChecks.Grids,
      ("iiex", typeof(IronIndustryExpandedModSystem).Assembly)
    );

    string[] unmatched =
    [
      .. CollisionExemptions("iiex")
        .Where(codes =>
          !result.Findings.Any(f =>
            codes.All(c =>
              Regex.IsMatch(f, $@"(?<![\w#.]){Regex.Escape(c)}(?![\w#])")
            )
          )
        )
        .Select(codes => string.Join(" + ", codes)),
    ];

    Assert.Empty(unmatched);
  }

  // Fails when a lathe job's output is declared made by no machine, as when the bevel job's output is
  // dropped from the lathe's Produces list.
  [Fact]
  public void Declare_covers_every_lathe_job_output() {
    IiexChecks.Declare("iiex");
    FieldInfo list = typeof(ExlibChecks).GetField(
      "_produced",
      BindingFlags.NonPublic | BindingFlags.Static
    )!;
    HashSet<string> declared =
    [
      .. ((IEnumerable)list.GetValue(null)!)
        .Cast<object>()
        .Select(d => (string)d.GetType().GetProperty("Code")!.GetValue(d)!),
    ];
    string[] missing =
    [
      .. MachiningJobFiles
        .Of("lathe")
        .Select(j => j.Output)
        .Where(code => !declared.Contains(code))
        .Distinct(),
    ];

    Assert.Empty(missing);
  }

  // Fails when the mod system's AssetsFinalize stops declaring the patterns' castings, which Start cannot do with no
  // station registered, or a casting is declared at another block than its station's.
  [Fact]
  public void AssetsFinalize_declares_each_casting_at_its_stations_block() {
    const string Domain = "castprobe";
    var world = new TestWorld();
    var mod = Substitute.For<Mod>();
    ReflectionHelpers.SetProperty(
      mod,
      nameof(Mod.Info),
      new ModInfo { ModID = Domain }
    );
    var system = new IronIndustryExpandedModSystem();
    ReflectionHelpers.SetProperty(system, nameof(ModSystem.Mod), mod);

    system.AssetsFinalize(world.Api);

    FieldInfo list = typeof(ExlibChecks).GetField(
      "_produced",
      BindingFlags.NonPublic | BindingFlags.Static
    )!;
    string[] declared =
    [
      .. ((IEnumerable)list.GetValue(null)!)
        .Cast<object>()
        .Where(d => (string)Read(d, "Domain")! == Domain)
        .Select(d => $"{Read(d, "Code")} {Read(d, "At")}")
        .Order(),
    ];
    Dictionary<string, string> flasks = new() {
      ["smallflask"] = "iiex:casting-smallflask-*",
      ["floorflask"] = "iiex:casting-floorflask-floor-*",
      ["pitflask"] = "iiex:casting-floorflask-pit-*",
      ["longflask"] = "iiex:casting-longflask-*",
    };
    Assert.Equal(
      CastingJobSpecs
        .Casts()
        .Select(c => $"{c.Code} {flasks[c.Size]}")
        .Distinct()
        .Order(),
      declared
    );

    static object? Read(object row, string name) =>
      row.GetType().GetProperty(name)!.GetValue(row);
  }

  private static IEnumerable<string[]> CollisionExemptions(string domain) {
    FieldInfo list = typeof(ExlibChecks).GetField(
      "_exemptions",
      BindingFlags.NonPublic | BindingFlags.Static
    )!;
    foreach (object exemption in (IEnumerable)list.GetValue(null)!) {
      Type type = exemption.GetType();
      if (
        (string)type.GetProperty("Domain")!.GetValue(exemption)! == domain
        && (string)type.GetProperty("Rule")!.GetValue(exemption)!
          == "GridRecipeCollision"
      )
        yield return (string[])type.GetProperty("Codes")!.GetValue(exemption)!;
    }
  }

  // Fails when Declare stops declaring a Gathered pattern for the seam, cracked or loose ore: the
  // walk, given a kit without those rows, then reports the ore kinds as reached by nothing.
  [Fact]
  public void Declare_gathers_the_worldgen_ores_without_kit_rows() {
    string kitFile = Path.Combine(
      RepoPaths.Mod("iiex"),
      "tests",
      "Rules",
      "Lists",
      "craft-kit.json"
    );
    var kit = JObject.Parse(File.ReadAllText(kitFile));
    foreach (string row in new[] { "seamore", "crackedore", "looseore" })
      foreach (JProperty p in kit.Properties().ToList())
        if (p.Name.StartsWith($"iiex:{row}", StringComparison.Ordinal))
          p.Remove();
    string stripped = Path.Combine(
      Path.GetTempPath(),
      $"craft-kit-{Guid.NewGuid():N}.json"
    );
    File.WriteAllText(stripped, kit.ToString());
    try {
      IiexChecks.Declare("iiex");
      using TestWorld world = CraftWalkGuards.LoadWithRecipes();
      CraftWalkGuards.StartPower(world);
      CraftWalk.Result result = CraftWalk.Run(
        world,
        "iiex",
        stripped,
        null,
        _ => false
      );

      Assert.Empty(
        result.Findings.Where(f =>
          f.Contains("seamore", StringComparison.Ordinal)
          || f.Contains("crackedore", StringComparison.Ordinal)
          || f.Contains("looseore", StringComparison.Ordinal)
        )
      );
    } finally {
      File.Delete(stripped);
    }
  }
}
