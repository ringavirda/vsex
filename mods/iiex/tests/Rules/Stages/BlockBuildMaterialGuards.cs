using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using ExpandedLib.Definitions;
using ExpandedLib.Testing;
using Vintagestory.API.Common;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>
/// Every alpha block type declares the <c>blockmaterial</c> its player builds it from: cast or wrought iron is
/// Metal, timber Wood, brick Ceramic (vanilla's brick) or Brick, sand Sand.
/// </summary>
public class BlockBuildMaterialGuards {
  private const string Domain = "iiex";
  private static readonly Assembly Mod =
    typeof(Recipes.Grid.Furnaces.FurnaceRecipeDefinitions).Assembly;

  private static readonly EnumBlockMaterial[] Iron = [EnumBlockMaterial.Metal];
  private static readonly EnumBlockMaterial[] Timber = [EnumBlockMaterial.Wood];
  private static readonly EnumBlockMaterial[] Sand = [EnumBlockMaterial.Sand];
  private static readonly EnumBlockMaterial[] Stone = [EnumBlockMaterial.Stone];
  private static readonly EnumBlockMaterial[] Masonry =
  [
    EnumBlockMaterial.Ceramic,
    EnumBlockMaterial.Brick,
  ];

  /// <summary>Def paths (<c>binder</c>, or <c>dir/*</c> for a folder) with the materials their build allows. The
  /// first matching row wins.</summary>
  private static readonly (string Path, EnumBlockMaterial[] Allowed)[] Built =
  [
    ("binder", Iron),
    ("boiler/cornish", Iron),
    ("casting/castanvil", Iron),
    ("casting/floorflask", Sand),
    ("casting/longflask", Masonry),
    ("casting/mold", Iron),
    ("casting/sandbed", Sand),
    ("casting/smallflask", Timber),
    ("charging/placed", Iron),
    ("crafting/*", Timber),
    ("engine/*", Iron),
    ("flue/*", Masonry),
    ("forming/bellyhelve", [EnumBlockMaterial.Metal, EnumBlockMaterial.Wood]),
    ("forming/*", Iron),
    ("furnace/chargepile", [EnumBlockMaterial.Soil, EnumBlockMaterial.Gravel]),
    ("furnace/chargelid", Iron),
    ("furnace/kilncone", Iron),
    ("furnace/kilneye", Iron),
    ("furnace/kilnhead", Iron),
    ("furnace/puddlingpull", Iron),
    ("furnace/puddlingtop", Iron),
    ("furnace/puddlinghearth", Iron),
    ("furnace/puddlinghearthmirror", Iron),
    ("furnace/twintubblower", Timber),
    ("furnace/twintubblowermirror", Timber),
    ("furnace/*", Masonry),
    ("hearthmetal", Iron),
    ("hopper/*", Masonry),
    ("manualfluidpump", Iron),
    ("molten/canal/*", Masonry),
    ("molten/*", Iron),
    ("moltenpuddle", Iron),
    ("mpenergy/axlewall/brick", Masonry),
    ("mpenergy/axlewall/rock", Stone),
    ("mpenergy/axlewall/*", Timber),
    ("mpenergy/breastwheel", Iron),
    ("mpenergy/breastwheellarge", Iron),
    ("mpenergy/breastwheelmirror", Iron),
    ("mpenergy/breastwheellargemirror", Iron),
    ("mpenergy/wallboxmain/brick", Masonry),
    ("mpenergy/wallboxmain/rock", Stone),
    ("mpenergy/*", Iron),
    ("ore/beddingfloortimber", Timber),
    ("ore/beddingfloor", Masonry),
    ("ore/cracked", [EnumBlockMaterial.Ore]),
    ("ore/seam", [EnumBlockMaterial.Ore]),
    ("ore/looseore", Stone),
    ("pipe/cast/passthrough", Masonry),
    ("pipe/cast/passthroughbanded", Masonry),
    ("pipe/cast/passthroughbend", Masonry),
    ("pipe/riveted/passthrough", Masonry),
    ("pipe/riveted/passthroughbanded", Masonry),
    ("pipe/riveted/passthroughbend", Masonry),
    ("pipe/*", Iron),
    ("probe/*", Timber),
    ("slag/path", [EnumBlockMaterial.Gravel]),
    ("slag/pathslab", [EnumBlockMaterial.Gravel]),
    ("slag/pathstairs", [EnumBlockMaterial.Gravel]),
    ("slag/*", Stone),
    ("slagheap", Stone),
    ("smokestack/*", Masonry),
    ("steamcondenser", Iron),
    ("steelcrucible", Masonry),
    ("storage/*", Timber),
    ("structural/*", Iron),
  ];

  /// <summary>The materials the build of the def at <paramref name="path"/> allows; null when no row names it.</summary>
  public static EnumBlockMaterial[]? AllowedFor(string path) {
    foreach ((string row, EnumBlockMaterial[] allowed) in Built)
      if (row == path || row.EndsWith("/*") && path.StartsWith(row[..^1]))
        return allowed;
    return null;
  }

  /// <summary>The def paths whose declared material is outside what their build allows, or that no row names;
  /// each with a reason.</summary>
  public static List<string> Findings(
    IEnumerable<(string Path, EnumBlockMaterial Declared)> defs
  ) {
    var findings = new List<string>();
    foreach ((string path, EnumBlockMaterial declared) in defs) {
      EnumBlockMaterial[]? allowed = AllowedFor(path);
      if (allowed == null)
        findings.Add($"{path}: declares {declared}, no row names its build");
      else if (!allowed.Contains(declared))
        findings.Add(
          $"{path}: declares {declared}, its build is {string.Join(" or ", allowed)}"
        );
    }
    return findings;
  }

  private static List<(string Path, EnumBlockMaterial Declared)> Declared() =>
    [
      .. DefinitionGoldens
        .Collect(Domain, Mod)
        .OfType<ExBlockDef>()
        .Select(d =>
          (
            d.Location.Path["blocktypes/".Length..^".json".Length],
            System.Enum.Parse<EnumBlockMaterial>(
              (string?)d.ToJson()["blockmaterial"] ?? "Stone"
            )
          )
        ),
    ];

  [Fact]
  public void A_block_declares_the_material_it_is_built_from() {
    List<string> findings = Findings(
      Premise.NotEmpty(Declared(), "iiex block defs")
    );

    Assert.True(findings.Count == 0, string.Join("\n", findings));
  }

  // Fails when a def's material is judged against a row it does not belong to: a def outside every row, or a material
  // its row does not allow (mutant: Findings returns an empty list).
  [Fact]
  [PlantedDefect(typeof(BlockBuildMaterialGuards), nameof(Findings))]
  public void The_findings_name_a_material_off_its_row_and_a_def_no_row_names() {
    Assert.Empty(Findings([("casting/sandbed", EnumBlockMaterial.Sand)]));
    Assert.Single(Findings([("casting/sandbed", EnumBlockMaterial.Ceramic)]));
    Assert.Single(Findings([("nowhere/block", EnumBlockMaterial.Metal)]));
  }
}
