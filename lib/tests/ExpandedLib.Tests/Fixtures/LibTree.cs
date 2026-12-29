using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ExpandedLib.Testing;

namespace ExpandedLib.Tests;

/// <summary>The library's own part of the repository, <c>lib/</c>: what its source and asset laws judge.</summary>
internal static class LibTree {
  public static string Root => Path.Combine(RepoPaths.Root, "lib");

  /// <summary>The dev tools mod's project folder.</summary>
  public static string DevTools =>
    Path.Combine(Root, "src", "ExpandedLib.DevTools");

  /// <summary>The manifest's mod folders under <see cref="Root"/>, then <see cref="DevTools"/>.</summary>
  public static IEnumerable<string> Mods =>
    RepoManifest.Mods.Values.Where(Holds).Append(DevTools);

  /// <summary><see cref="RepoPaths.AllAssetTrees"/> under <see cref="Root"/>, then the assets of
  /// <see cref="DevTools"/>.</summary>
  public static IEnumerable<string> AssetTrees =>
    RepoPaths
      .AllAssetTrees()
      .Where(Holds)
      .Append(Path.Combine(DevTools, "assets"));

  private static bool Holds(string path) =>
    path.StartsWith(
      Root + Path.DirectorySeparatorChar,
      StringComparison.Ordinal
    );
}
