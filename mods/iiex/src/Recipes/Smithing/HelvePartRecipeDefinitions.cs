using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Definitions;

namespace IronIndustryExpanded.Recipes.Smithing;

/// <summary>Smithing (anvil) recipes for the belly helve's lifter, hammer face, hammer pad and prop post, each
/// from <c>game:ingot-iron</c>;
/// <see cref="Patterns"/> holds each part's voxel plan.</summary>
public class HelvePartRecipeDefinitions : IExRecipeDefProvider {
  /// <summary>Voxels one ingot forges.</summary>
  public const int VoxelsPerIngot = 42;

  /// <summary>The lifter's pattern: three layers of a 4 x 4 grid, the body two rows, the neck and the head, the lifter lying on its side; the head's top edge is chamfered.</summary>
  public static readonly string[][] LifterPattern =
  [
    ["####", "####", "_##_", "####"],
    ["####", "####", "_##_", "####"],
    ["####", "####", "_##_", "_##_"],
  ];

  /// <summary>The hammer pad's pattern: two layers of 9 rows of 13, the pad's plate under its tenon.</summary>
  public static readonly string[][] PadPattern =
  [
    [
      "#############",
      "#############",
      "#############",
      "#############",
      "#############",
      "#############",
      "#############",
      "#############",
      "#############",
    ],
    [
      "_____####____",
      "_____####____",
      "_____####____",
      "_____####____",
      "_____####____",
      "_____####____",
      "_____####____",
      "_____####____",
      "_____####____",
    ],
  ];

  /// <summary>The hammer face's pattern: three layers of 5 rows of 6, the face and its tenon under the wedge.</summary>
  public static readonly string[][] FacePattern =
  [
    ["######", "######", "######", "######", "######"],
    ["######", "######", "######", "######", "######"],
    ["______", "######", "######", "######", "______"],
  ];

  /// <summary>The prop post's pattern: three layers of 7 rows of 15, the post lying flat-backed with its handle across the cap end.</summary>
  public static readonly string[][] PropPattern =
  [
    [
      "_________#_____",
      "_________#_____",
      "_________#____#",
      "###############",
      "###############",
      "_________#____#",
      "_________#_____",
    ],
    [
      "_______________",
      "_______________",
      "______________#",
      "###############",
      "###############",
      "______________#",
      "_______________",
    ],
    [
      "_______________",
      "_______________",
      "______________#",
      "###______##___#",
      "###______##___#",
      "______________#",
      "_______________",
    ],
  ];

  /// <summary>Each part's code, without a domain, to its smithing pattern.</summary>
  public static readonly IReadOnlyDictionary<string, string[][]> Patterns =
    new Dictionary<string, string[][]> {
      ["helvelifter"] = LifterPattern,
      ["helveface"] = FacePattern,
      ["helvepad"] = PadPattern,
      ["helveprop"] = PropPattern,
    };

  /// <summary>The voxels of <paramref name="pattern"/>, every <c>#</c> in every layer.</summary>
  public static int Voxels(string[][] pattern) =>
    pattern
      .SelectMany(layer => layer)
      .SelectMany(row => row)
      .Count(c => c == '#');

  /// <summary>The ingots that forge <paramref name="pattern"/>, rounded up.</summary>
  public static int Ingots(string[][] pattern) =>
    (Voxels(pattern) + VoxelsPerIngot - 1) / VoxelsPerIngot;

  public static IEnumerable<ExRecipeDef> Definitions(string domain) =>
    Patterns.Select(p => Part(domain, p.Key, p.Value));

  private static ExRecipeDef Part(
    string domain,
    string code,
    string[][] pattern
  ) =>
    ExRecipeDef
      .Create(domain, "smithing", code)
      .Body(
        new {
          ingredient = new { type = "item", code = "game:ingot-iron" },
          name = code,
          pattern,
          code,
          output = new { type = "item", code = $"{domain}:{code}" },
        }
      );
}
