using System.Collections.Generic;
using System.IO;
using System.Linq;
using ExpandedLib.Testing;
using Newtonsoft.Json.Linq;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>
/// Every texture key a pipe shape draws is a key the game resolves: the shape's own, and for a support
/// tesselated with its pipe block as texture source, the block's shape's too.
/// </summary>
public class PipeShapeTextureGuards {
  private static readonly string Pipes = Path.Combine(
    RepoPaths.Assets("iiex"),
    "shapes",
    "pipe"
  );

  // The folder under shapes/pipe, empty for the shapes that sit in it.
  private static string Folder(string file) =>
    Path.GetRelativePath(Pipes, Path.GetDirectoryName(file)!).TrimStart('.');

  private static JObject Load(string tier, string name) =>
    JObject.Parse(File.ReadAllText(Path.Combine(Pipes, tier, name + ".json")));

  /// <summary>The keys the faces of <paramref name="shape"/>'s elements, children included, draw, without
  /// the leading <c>#</c>.</summary>
  public static IReadOnlySet<string> FaceKeys(JObject shape) =>
    shape
      .Descendants()
      .OfType<JProperty>()
      .Where(p => p.Name == "texture" && p.Value.Type == JTokenType.String)
      .Select(p => ((string)p.Value!).TrimStart('#'))
      .Where(k => k.Length > 0)
      .ToHashSet();

  /// <summary>The keys <paramref name="shape"/> draws that <paramref name="source"/>'s top-level
  /// <c>textures</c> map does not hold.</summary>
  public static IReadOnlyList<string> Unresolved(
    JObject shape,
    JObject source
  ) => [.. FaceKeys(shape).Where(k => source["textures"]?[k] == null).Order()];

  public static IEnumerable<object[]> Supports() =>
    Directory
      .GetFiles(Pipes, "*support*.json", SearchOption.AllDirectories)
      .Select(f => (Tier: Folder(f), Name: Path.GetFileNameWithoutExtension(f)))
      .Select(s =>
        new object[]
        {
          s.Tier,
          s.Name,
          s.Name.StartsWith("bend") ? "bend" : "straight",
        }
      );

  public static IEnumerable<object[]> Shapes() =>
    Directory
      .GetFiles(Pipes, "*.json", SearchOption.AllDirectories)
      .Select(f =>
        new object[] { Folder(f), Path.GetFileNameWithoutExtension(f) }
      );

  /// <summary>Fails when a pipe shape draws a key its own textures map lacks.</summary>
  [Theory]
  [MemberData(nameof(Shapes))]
  public void A_pipe_shape_draws_only_keys_it_declares(string tier, string name) {
    Premise.NotEmpty(FaceKeys(Load(tier, name)), $"texture keys of {name}");
    Assert.Empty(Unresolved(Load(tier, name), Load(tier, name)));
  }

  // Fails when a support draws a key its block's shape lacks (mutant: the iron5 entry dropped from riveted/straight.json).
  // The game maps only the block's own keys, so the face draws the missing-texture grey.
  [Theory]
  [MemberData(nameof(Supports))]
  public void A_support_draws_only_keys_its_block_shape_declares(
    string tier,
    string support,
    string host
  ) {
    Assert.Empty(Unresolved(Load(tier, support), Load(tier, host)));
  }

  // Fails when Unresolved misses a key the source lacks or reports one it holds.
  [Fact]
  [PlantedDefect(typeof(PipeShapeTextureGuards), nameof(Unresolved))]
  public void A_key_is_unresolved_when_the_source_textures_map_lacks_it() {
    JObject shape = JObject.Parse(
      """{ "elements": [ { "faces": { "up": { "texture": "#a" } }, "children": [ { "faces": { "up": { "texture": "#b" } } } ] } ] }"""
    );
    JObject source = JObject.Parse("""{ "textures": { "a": "x" } }""");

    Assert.Equal(["b"], Unresolved(shape, source));
  }
}
