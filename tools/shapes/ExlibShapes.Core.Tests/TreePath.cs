using System;
using System.IO;

namespace ExpandedLib.Shapes.Core.Tests;

internal static class TreePath {
  /// <summary>The absolute path of a file or folder of the tree, the nearest ancestor of the test binary that
  /// holds <c>exmod.json</c>.</summary>
  /// <param name="relativePath">The path under the tree's root, with <c>/</c> separators.</param>
  /// <exception cref="FileNotFoundException">No root is found or nothing is at the path.</exception>
  public static string Of(string relativePath) {
    for (
      DirectoryInfo? dir = new(AppContext.BaseDirectory);
      dir != null;
      dir = dir.Parent
    ) {
      if (!File.Exists(Path.Combine(dir.FullName, "exmod.json")))
        continue;
      string path = Path.Combine(dir.FullName, relativePath);
      if (Path.Exists(path))
        return path;
      break;
    }
    throw new FileNotFoundException($"the tree has no {relativePath}");
  }
}
