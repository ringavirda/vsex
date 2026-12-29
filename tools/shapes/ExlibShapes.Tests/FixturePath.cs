using System;
using System.IO;

namespace ExpandedLib.Shapes.Tests;

/// <summary>Resolves a fixture file under <c>fixtures/</c> straight off disk - fixtures are never
/// copied into the test output (see the csproj's <c>CopyToOutputDirectory="Never"</c>), since
/// <see cref="ShapeFile.Load"/> reads a shape from wherever it actually lives.</summary>
internal static class FixturePath {
  /// <summary>The absolute path to <c>fixtures/&lt;rel&gt;</c>, found by walking up from the test
  /// binary's directory to the one holding <c>ExlibShapes.Tests.csproj</c>.</summary>
  public static string Of(string rel) {
    for (
      DirectoryInfo? dir = new(AppContext.BaseDirectory);
      dir != null;
      dir = dir.Parent
    ) {
      string csproj = Path.Combine(dir.FullName, "ExlibShapes.Tests.csproj");
      if (File.Exists(csproj))
        return Path.Combine(dir.FullName, "fixtures", rel);
    }
    throw new DirectoryNotFoundException(
      "Could not find ExlibShapes.Tests.csproj above "
        + AppContext.BaseDirectory
    );
  }

  /// <summary>The absolute path to <c>expected/&lt;rel&gt;</c>, alongside <see cref="Of"/>.</summary>
  public static string Expected(string rel) {
    for (
      DirectoryInfo? dir = new(AppContext.BaseDirectory);
      dir != null;
      dir = dir.Parent
    ) {
      string csproj = Path.Combine(dir.FullName, "ExlibShapes.Tests.csproj");
      if (File.Exists(csproj))
        return Path.Combine(dir.FullName, "expected", rel);
    }
    throw new DirectoryNotFoundException(
      "Could not find ExlibShapes.Tests.csproj above "
        + AppContext.BaseDirectory
    );
  }

  /// <summary>True when <c>EXSHAPES_WRITE_EXPECTED=1</c>: a reference fact then calls
  /// <see cref="Written"/> in place of comparing.</summary>
  public static bool WriteExpected =>
    Environment.GetEnvironmentVariable("EXSHAPES_WRITE_EXPECTED") == "1";

  /// <summary>Writes <paramref name="content"/> to <c>expected/&lt;rel&gt;</c> and fails the fact
  /// with "written": a write run is never green.</summary>
  public static void Written(string rel, byte[] content) {
    File.WriteAllBytes(Expected(rel), content);
    throw new Xunit.Sdk.XunitException($"written {rel}");
  }

  /// <summary>Text form of <see cref="Written(string, byte[])"/>, written as given.</summary>
  public static void Written(string rel, string content) =>
    Written(rel, new System.Text.UTF8Encoding(false).GetBytes(content));

  /// <summary>The <c>tools/shapes</c> folder, the one above <c>ExlibShapes.Tests.csproj</c>'s.</summary>
  public static string ToolRoot {
    get {
      for (
        DirectoryInfo? dir = new(AppContext.BaseDirectory);
        dir != null;
        dir = dir.Parent
      ) {
        string csproj = Path.Combine(dir.FullName, "ExlibShapes.Tests.csproj");
        if (File.Exists(csproj))
          return dir.Parent!.FullName;
      }
      throw new DirectoryNotFoundException(
        "Could not find ExlibShapes.Tests.csproj above "
          + AppContext.BaseDirectory
      );
    }
  }

  /// <summary>The tree's root: the nearest ancestor of <see cref="ToolRoot"/> holding <c>exmod.json</c>.</summary>
  public static string TreeRoot {
    get {
      for (DirectoryInfo? dir = new(ToolRoot); dir != null; dir = dir.Parent)
        if (File.Exists(Path.Combine(dir.FullName, "exmod.json")))
          return dir.FullName;
      throw new DirectoryNotFoundException(
        "Could not find exmod.json above " + ToolRoot
      );
    }
  }

  /// <summary>The absolute path of a file or folder of the tree.</summary>
  /// <param name="relativePath">The path under <see cref="TreeRoot"/>, with <c>/</c> separators.</param>
  /// <exception cref="FileNotFoundException">Nothing is at the path.</exception>
  public static string Tree(string relativePath) {
    string path = Path.Combine(
      TreeRoot,
      relativePath.Replace('/', Path.DirectorySeparatorChar)
    );
    return Path.Exists(path)
      ? path
      : throw new FileNotFoundException(
        $"the tree has no {relativePath}",
        path
      );
  }

  /// <summary>
  /// The 1.22 client install a fact reading vanilla assets runs against: the nearest
  /// <c>.game/1.22-client</c> or <c>.game/1.22</c> (in that order within one <c>.game</c>) from
  /// <see cref="ToolRoot"/> upward that holds <paramref name="assetDir"/>, else the user store's
  /// client slot (<c>%LOCALAPPDATA%/exmod/game/1.22</c> on Windows,
  /// <c>~/Library/Application Support/exmod/game/1.22</c> on macOS,
  /// <c>~/.local/share/exmod/game/1.22</c> elsewhere) when it holds it. Null when none does.
  /// </summary>
  /// <param name="assetDir">A folder the install must hold, relative to its root (e.g.
  /// <c>"assets/game/textures/block"</c>). A dedicated-server install sits under the same slugs and
  /// ships no textures or shapes, so this is what tells a client apart.</param>
  public static string? ClientGame(string assetDir) {
    for (DirectoryInfo? dir = new(ToolRoot); dir != null; dir = dir.Parent) {
      foreach (string slug in new[] { "1.22-client", "1.22" }) {
        string candidate = Path.Combine(dir.FullName, ".game", slug);
        if (Directory.Exists(Path.Combine(candidate, assetDir)))
          return candidate;
      }
    }
    string? store = OperatingSystem.IsWindows()
      ? Environment.GetEnvironmentVariable("LOCALAPPDATA")
      : Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
        OperatingSystem.IsMacOS()
          ? "Library/Application Support"
          : ".local/share"
      );
    if (string.IsNullOrEmpty(store))
      return null;
    string slot = Path.Combine(store, "exmod", "game", "1.22");
    return Directory.Exists(Path.Combine(slot, assetDir)) ? slot : null;
  }
}
