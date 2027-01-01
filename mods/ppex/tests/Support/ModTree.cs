using System.IO;
using ExpandedLib.Testing;

namespace PipesAndPowerExpanded.Tests;

/// <summary>Where the two mods' files and their tests' data stand in the tree.</summary>
internal static class ModTree {
  /// <summary>The folder the mods stand in; a path that starts with a mod id is under it.</summary>
  public static string Root => Path.Combine(RepoPaths.Root, "mods");

  /// <summary>The folder <paramref name="name"/> of a mod's test data.</summary>
  /// <param name="mod">The mod id, <c>ppex</c> or <c>smex</c>.</param>
  /// <param name="name">The folder's path under <c>tests/Data</c>.</param>
  public static string Data(string mod, params string[] name) =>
    Path.Combine([Root, mod, "tests", "Data", .. name]);
}
