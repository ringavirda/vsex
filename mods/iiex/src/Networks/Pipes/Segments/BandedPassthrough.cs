using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Definitions;
using IronIndustryExpanded.Structures.Furnaces.Brickwork;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.Networks.Pipes.Segments;

/// <summary>The straight pipe passthrough drawn with a band on its outer face: the form a laid passthrough takes
/// when the course it stands in is banded. Its code ends in a side letter, the face of the block that is outside the
/// structure: <c>n</c> or <c>s</c> for an <c>ns</c> pipe, <c>w</c> or <c>e</c> for <c>we</c>, any of the four for
/// <c>ud</c>, whose band runs across that side. It is no item; it drops and is picked as the plain passthrough.</summary>
public static class BandedPassthrough {
  private const string Plain = "-passthrough-";
  private const string Banded = "-passthroughbanded-";

  private static readonly string[] Sides = ["n", "e", "s", "w"];

  private static readonly (
    string Orientation,
    string Side,
    int RotateY,
    int RotateZ
  )[] Turns =
  [
    ("ns", "n", 0, 0),
    ("ns", "s", 180, 0),
    ("we", "w", 90, 0),
    ("we", "e", 270, 0),
    ("ud", "n", 0, 0),
    ("ud", "e", 0, 90),
    ("ud", "s", 0, 180),
    ("ud", "w", 0, 270),
  ];

  private static readonly (BlockFacing Face, string Side)[] Faces =
  [
    (BlockFacing.NORTH, "n"),
    (BlockFacing.WEST, "w"),
    (BlockFacing.SOUTH, "s"),
    (BlockFacing.EAST, "e"),
  ];

  /// <summary>Derives the banded passthrough of <paramref name="tier"/> from its plain definition: every key and
  /// behaviour the same, the shape the banded one, hidden from the creative inventory and the handbook, dropping the
  /// plain block.</summary>
  /// <param name="domain">The mod domain.</param>
  /// <param name="tier">The pipe tier, <c>cast</c> or <c>riveted</c>.</param>
  /// <param name="plain">The tier's straight passthrough definition, with its hand assembly declared.</param>
  public static ExBlockDef Of(string domain, string tier, ExBlockDef plain) {
    JObject json = plain.ToJson();
    ExBlockDef def = ExBlockDef.Create(
      domain,
      "pipe",
      $"pipe/{tier}/passthroughbanded"
    );
    foreach (JProperty property in json.Properties())
      switch (property.Name) {
        case "code":
        case "creativeinventory":
        case "variantgroups":
        case "shapebytype":
        case "attributes":
          break;
        default:
          def.RootKey(property.Name, property.Value.DeepClone());
          break;
      }
    foreach (JToken group in (JArray)json["variantgroups"]!)
      def.VariantGroup(
        (string)group["code"]!,
        (string?)group["code"] == "type"
          ? ["passthroughbanded"]
          : [.. group["states"]!.Select(s => (string)s!)]
      );
    def.VariantGroup("side", Sides);
    JArray skip = [];
    foreach (string orientation in new[] { "ns", "we", "ud" })
      foreach (string side in Sides)
        if (!Turns.Any(t => t.Orientation == orientation && t.Side == side))
          skip.Add($"*-passthroughbanded-*-{orientation}-{side}");
    def.RootKey("skipVariants", skip);
    foreach (
      (string orientation, string side, int rotateY, int rotateZ) in Turns
    ) {
      JObject shape = new() {
        ["base"] = (
          (string)json["shapebytype"]!.First!.First!["base"]!
        ).Replace(
          "/passthrough",
          orientation == "ud" ? "/passthroughbandedud" : "/passthroughbanded"
        ),
      };
      if (orientation == "ud") {
        shape["rotateX"] = 90;
        shape["rotateZ"] = rotateZ;
      } else
        shape["rotateY"] = rotateY;
      def.RootKeyByType(
        "shapebytype",
        $"*-passthroughbanded-*-{orientation}-{side}",
        shape
      );
    }
    foreach (JProperty attribute in ((JObject)json["attributes"]!).Properties())
      if (attribute.Name != "handbook")
        def.Attribute(attribute.Name, attribute.Value.DeepClone());
    return def.HandbookExclude()
      .Drop(
        "block",
        $"{domain}:pipe-{tier}-passthrough-{{brick}}-{{orientation}}"
      );
  }

  /// <summary>The side of the plain passthrough <paramref name="block"/> at <paramref name="pos"/> that is outside its course: of its two pipe faces the first open to the outside, of the four sides of a <c>ud</c> one the first open in the order north, west, south, east. A face toward a cell of <paramref name="course"/> is never open, and one toward a chunk that is not loaded is taken only when no other is open.</summary>
  /// <param name="course">The cells of the course the passthrough stands in; null for none.</param>
  /// <returns>A letter of <see cref="Sides"/>; the first of the candidate faces when none is open.</returns>
  public static string SideOf(
    IBlockAccessor blocks,
    BlockPos pos,
    Block block,
    IReadOnlyCollection<BlockPos>? course
  ) {
    string[] candidates = block.Variant["orientation"] switch {
      "ns" => ["n", "s"],
      "we" => ["w", "e"],
      _ => ["n", "w", "s", "e"],
    };
    string? unread = null;
    foreach ((BlockFacing face, string side) in Faces) {
      BlockPos beside = pos.AddCopy(face);
      if (!candidates.Contains(side) || (course?.Contains(beside) ?? false))
        continue;
      if (blocks.GetChunkAtBlockPos(beside) == null)
        unread ??= side;
      else if (BlockBandedBrick.IsOpen(blocks, pos, face))
        return side;
    }
    return unread ?? candidates[0];
  }

  /// <summary>The banded form of the plain passthrough <paramref name="block"/> with its band on <paramref name="side"/>.</summary>
  /// <param name="side">A letter of <see cref="Sides"/> the block's orientation takes, see <see cref="SideOf"/>.</param>
  /// <returns>The banded block's code, or null when <paramref name="block"/> is no plain straight passthrough.</returns>
  public static AssetLocation? BandedOf(Block block, string side) =>
    block.Code.Path.Contains(Plain)
      ? block.Code.CopyWithPath(
        block.Code.Path.Replace(Plain, Banded) + "-" + side
      )
      : null;

  /// <summary>The plain form of the banded passthrough <paramref name="block"/>.</summary>
  /// <returns>The plain block's code, or null when <paramref name="block"/> is no banded passthrough.</returns>
  public static AssetLocation? PlainOf(Block block) {
    if (!block.Code.Path.Contains(Banded))
      return null;
    string plain = block.Code.Path.Replace(Banded, Plain);
    return block.Code.CopyWithPath(plain[..plain.LastIndexOf('-')]);
  }
}
