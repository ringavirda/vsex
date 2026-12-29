using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using ExpandedLib.Definitions;
using ExpandedLib.Testing;
using Newtonsoft.Json.Linq;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>Every iiex code-first def against the file the build writes for it below assets/, using the harness in
/// <see cref="DefinitionGoldens"/>.</summary>
public class IiexDefinitionGoldenTests {
  private const string Domain = "iiex";
  private static readonly Assembly Mod =
    typeof(Recipes.Grid.Furnaces.FurnaceRecipeDefinitions).Assembly;
  private static readonly string GoldenRoot = Path.GetDirectoryName(
    RepoPaths.Assets(Domain)
  )!;

  public static IEnumerable<object[]> Defs() =>
    DefinitionGoldens.Cases(Domain, Mod);

  [Theory]
  [MemberData(nameof(Defs))]
  public void Def_reproduces_its_golden(string relativePath) {
    var (ok, message) = DefinitionGoldens.CheckGolden(
      Domain,
      Mod,
      relativePath,
      GoldenRoot
    );
    Assert.True(ok, message);
  }

  // Fails when BlockLawGuards narrows the breast wheels' brick variants on the shared Collect set.
  [Fact]
  public void The_block_law_narrowing_leaves_the_shared_defs_alone() {
    IExDef[] narrowed = BlockLawGuards.Defs.Value;
    foreach (
      string path in new[]
      {
        "iiex/blocktypes/mpenergy/breastwheel.json",
        "iiex/blocktypes/mpenergy/breastwheellarge.json",
        "iiex/blocktypes/mpenergy/breastwheelmirror.json",
        "iiex/blocktypes/mpenergy/breastwheellargemirror.json",
      }
    ) {
      var (ok, message) = DefinitionGoldens.CheckGolden(
        Domain,
        Mod,
        path,
        GoldenRoot
      );
      Assert.True(ok, message);
      Assert.Contains(
        "mpenergy-breastwheel*-*-tan-*",
        narrowed
          .Single(d => DefinitionGoldens.RelativePath(d) == path)
          .ToJson()["skipVariants"]!.Values<string>()
      );
    }
  }

  // A file no definition builds is DefinitionDriftGuards' finding.
  [Fact]
  public void Every_def_has_its_file() {
    var (missing, _) = DefinitionGoldens.CheckCompleteness(
      Domain,
      Mod,
      GoldenRoot
    );
    Assert.True(
      missing.Count == 0,
      "defs with no file under assets (build): " + string.Join(", ", missing)
    );
  }

  /// <summary>Every shape a def names must resolve to a shipped file.</summary>
  [Fact]
  public void Every_shape_reference_resolves_to_a_shipped_file() {
    IReadOnlyList<string> missing = DefinitionAssets.MissingShapes(Domain, Mod);

    Assert.True(
      missing.Count == 0,
      "definitions naming shapes that do not exist: "
        + string.Join("; ", missing)
    );
  }

  /// <summary>Every locale's name key for a variant-grouped block must be wildcarded, never the bare code.</summary>
  [Fact]
  public void Variant_grouped_blocks_never_carry_a_bare_name_key() {
    string langDir = Path.Combine(RepoPaths.Assets("iiex"), "lang");
    var variantBlockCodes = DefinitionGoldens
      .Collect(Domain, Mod)
      .OfType<ExBlockDef>()
      .Where(d =>
        d.ToJson()["variantgroups"] is JArray groups && groups.Count > 0
      )
      .Select(d => d.Code)
      .Distinct()
      .OrderBy(c => c)
      .ToList();

    var failures = new List<string>();
    foreach (string langFile in Directory.EnumerateFiles(langDir, "*.json")) {
      var lang = JObject.Parse(File.ReadAllText(langFile));
      string locale = Path.GetFileName(langFile);
      foreach (string code in variantBlockCodes) {
        string bareKey = "block-" + code;
        if (lang.ContainsKey(bareKey))
          failures.Add(
            $"{locale}: '{bareKey}' is bare but '{code}' has variant groups - use '{bareKey}*'"
          );
      }
    }

    Assert.True(failures.Count == 0, string.Join("\n", failures));
  }

  /// <summary>Vanilla's coloured brick files are translucent overlays over cream1, so a colour is a
  /// cream base with the colour overlaid; fire, cream and the two clinker files are opaque and stand alone. A furnace face marker (<c>iiex:block/furnace/</c>) is no brick overlay.</summary>
  [Fact]
  public void Brick_variant_textures_are_opaque_or_overlaid_on_cream() {
    const string Brick = "clay/brick/";
    var failures = new List<string>();
    foreach (
      ExBlockDef def in DefinitionGoldens
        .Collect(Domain, Mod)
        .OfType<ExBlockDef>()
        .Where(d =>
          d.ToJson()["variantgroups"] is JArray groups
          && groups.Any(g => g["code"]?.ToString() == "brick")
        )
    ) {
      JObject json = def.ToJson();
      var entries = new List<(string Where, JToken Texture)>();
      if (json["textures"] is JObject plain)
        entries.AddRange(
          plain.Properties().Select(p => ($"textures.{p.Name}", p.Value))
        );
      if (json["texturesByType"] is JObject byType)
        foreach (JProperty type in byType.Properties())
          foreach (JProperty key in ((JObject)type.Value).Properties())
            entries.Add(($"texturesByType[{type.Name}].{key.Name}", key.Value));

      foreach ((string where, JToken texture) in entries) {
        string baseTexture = texture is JObject o
          ? o["base"]?.ToString() ?? ""
          : texture.ToString();
        int overlays =
          texture is JObject ov && ov["overlays"] is JArray a
            ? a.Count(o => !o.ToString().StartsWith("iiex:block/furnace/"))
            : 0;
        if (!baseTexture.Contains(Brick))
          continue;
        bool opaque =
          baseTexture.EndsWith("/cream1")
          || baseTexture.EndsWith("/fire1")
          || baseTexture.EndsWith("/clinker1");
        bool onCream = baseTexture.EndsWith("/cream1") && overlays > 0;
        if (!opaque || (overlays > 0 && !onCream))
          failures.Add(
            $"{def.Code} {where}: base {baseTexture} with {overlays} overlays"
          );
      }
    }

    Assert.True(failures.Count == 0, string.Join("\n", failures));
  }

  /// <summary>A shape's brick texture names the game's file with its domain.</summary>
  [Fact]
  public void Shape_brick_textures_carry_the_game_domain() {
    var failures = new List<string>();
    string shapes = Path.Combine(RepoPaths.Assets("iiex"), "shapes");
    foreach (
      string file in Directory.EnumerateFiles(
        shapes,
        "*.json",
        SearchOption.AllDirectories
      )
    ) {
      if (
        JObject.Parse(File.ReadAllText(file))["textures"]
        is not JObject textures
      )
        continue;
      foreach (JProperty texture in textures.Properties())
        if (
          texture.Value.ToString() is { } path
          && path.Contains("block/clay/brick/")
          && !path.StartsWith("game:")
        )
          failures.Add(
            $"{Path.GetRelativePath(shapes, file)} {texture.Name}: {path}"
          );
    }

    Assert.True(failures.Count == 0, string.Join("\n", failures));
  }
}
