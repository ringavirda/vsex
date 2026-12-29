using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.Common;

namespace ExpandedLib.Testing;

// A folder lists its entries in the file system's order, which differs between machines: the harness's listings of
// asset and definition files go through here and come out ordinal.
internal static class FixedOrder {
  internal static IEnumerable<string> Files(
    string folder,
    string pattern,
    SearchOption option = SearchOption.TopDirectoryOnly
  ) => Paths(Directory.EnumerateFiles(folder, pattern, option));

  internal static IEnumerable<string> Folders(string folder) =>
    Paths(Directory.EnumerateDirectories(folder));

  internal static List<IAsset> Assets(
    IAssetOrigin origin,
    AssetCategory category,
    bool load
  ) =>
    [
      .. origin
        .GetAssets(category, load)
        .OrderBy(a => a.Location.ToString(), StringComparer.Ordinal),
    ];

  // For the files the manager lists by itself: InitAndLoadBaseAssets takes them as the folder gives them.
  internal static void Sort(AssetManager mgr) {
    IAsset[] assets =
    [
      .. mgr.Assets.Values.OrderBy(
        a => a.Location.ToString(),
        StringComparer.Ordinal
      ),
    ];
    mgr.Assets.Clear();
    foreach (IAsset asset in assets)
      mgr.Assets.Add(asset.Location, asset);
    var byCategory =
      (IDictionary<string, List<IAsset>>)
        ReflectionHelpers.GetField(mgr, "assetsByCategory")!;
    foreach (List<IAsset> list in byCategory.Values)
      list.Sort(
        (a, b) =>
          string.CompareOrdinal(a.Location.ToString(), b.Location.ToString())
      );
  }

  private static IEnumerable<string> Paths(IEnumerable<string> paths) =>
    paths.OrderBy(p => p.Replace('\\', '/'), StringComparer.Ordinal);
}
