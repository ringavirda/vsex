using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Definitions;
using ExpandedLib.Storage;
using IronIndustryExpanded.Structures.Machines.Stock;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Util;

namespace IronIndustryExpanded.Items;

/// <summary>
/// Gives every item variant of this mod the GroundStorable of its class, from the extents <see cref="IiexStorage"/>
/// measured, or the exemption <see cref="ExStorage.Classify"/> names; a def that has either already is left alone.
/// </summary>
public class IiexStorageRule : IExItemDefDecorator {
  private const string Domain = "iiex";

  /// <summary>The reason of a work item's exemption.</summary>
  public const string WorkItemReason = "a work item, as vanilla's";

  /// <summary>The reason of a variant whose shape was not measured.</summary>
  public const string NoShapeReason = "draws no shape";

  /// <summary>The texture of a pile of a casting that names none of its own.</summary>
  public const string CastIronTexture = "iiex:block/metal/castiron";

  private static readonly HashSet<string> Fasteners =
  [
    "bolt",
    "boltblank",
    "rivet",
  ];

  public void Decorate(ExItemDef def) {
    if (def.Domain != Domain)
      return;
    JObject json = def.ToJson();
    if (
      ExStorage.HasGroundStorable(def)
      || json["attributes"]?[ExStorage.ExemptKey] != null
    )
      return;
    ExStorage.Store(
      def,
      [
        .. FactsOf(def)
          .Select(v =>
          {
            StorageSpec spec = ExStorage.Classify(v.Facts);
            return spec.Class switch
            {
              StorageClass.Kept => new StorageVariant(v.Path),
              StorageClass.Exempt => new StorageVariant(
                v.Path,
                Reason: spec.Reason
              ),
              _ => new StorageVariant(v.Path, Props: Props(v.Path, spec)),
            };
          }),
      ]
    );
  }

  /// <summary>What <see cref="ExStorage.Classify"/> reads of each variant of <paramref name="def"/>, less its
  /// <c>skipVariants</c>, as the table <see cref="IiexStorage"/> and the def give it.</summary>
  /// <param name="def">An item of this mod whose variant groups list their states.</param>
  /// <returns>One entry for each variant: its code path and facts; a variant the table has no row for is
  /// unplaceable.</returns>
  /// <exception cref="InvalidOperationException">A variant group of <paramref name="def"/> lists no
  /// states.</exception>
  public static IReadOnlyList<(string Path, StorageFacts Facts)> FactsOf(
    ExItemDef def
  ) {
    JObject json = def.ToJson();
    string cls = (string?)json["class"] ?? "";
    bool underTools = def.Location.Path.StartsWith("itemtypes/tools/");
    return
    [
      .. Paths(def.Code, json)
        .Select(path =>
        {
          IiexStorage.Variants.TryGetValue(Domain + ":" + path, out var row);
          string? unplaceable =
            cls.EndsWith("WorkItem") ? WorkItemReason
            : row == null ? NoShapeReason
            : null;
          return (
            path,
            new StorageFacts(
              row?.A ?? 0,
              row?.B ?? 0,
              row?.C ?? 0,
              row?.Fill ?? 0,
              MaxStack(json, path),
              UnderTools: underTools,
              StockPiece: cls.EndsWith("ItemStockPiece")
                || cls.EndsWith("ItemBloomPile"),
              LooseShape: IsLoose(path),
              Fastener: Fasteners.Contains(def.Code),
              Unplaceable: unplaceable
            )
          );
        }),
    ];
  }

  /// <summary>The model of the pile <paramref name="path"/> lies in, as a shape location.</summary>
  public static string PileModel(string path) => StockGround.PileFolder + path;

  /// <summary>The texture a pile of <paramref name="path"/> draws: the table's, or
  /// <see cref="CastIronTexture"/> for an item whose texture comes from its shape.</summary>
  public static string PileTextureOf(string path) =>
    IiexStorage.Variants[Domain + ":" + path].Texture ?? CastIronTexture;

  private static JObject Props(string path, StorageSpec spec) =>
    ExStorage.GroundProps(
      spec,
      null,
      PileModel(path),
      spec.Class == StorageClass.Pile
        ? new Dictionary<string, string> {
          [StockGround.PileTexture] = PileTextureOf(path),
        }
        : null
    );

  private static bool IsLoose(string path) =>
    path.Contains("crushed") || path.Contains("powder");

  private static int MaxStack(JObject json, string path) {
    if (json["maxstacksizeByType"] is JObject byType)
      foreach (var (wildcard, value) in byType)
        if (WildcardUtil.Match(wildcard, path))
          return (int)value!;
    return (int?)json["maxstacksize"] ?? 1;
  }

  private static IEnumerable<string> Paths(string code, JObject json) {
    IEnumerable<string> paths = [code];
    if (json["variantgroups"] is JArray groups)
      foreach (JToken group in groups) {
        if (group["states"] is not JArray states)
          throw new InvalidOperationException(
            $"{code} has a variant group with no states"
          );
        paths = paths.SelectMany(p => states.Select(s => p + "-" + (string)s!));
      }
    string[] skipped = json["skipVariants"] is JArray skip
      ? [.. skip.Select(s => (string)s!)]
      : [];
    return paths.Where(p =>
      !skipped.Any(w => WildcardUtil.Match(w.Replace(Domain + ":", ""), p))
    );
  }
}
