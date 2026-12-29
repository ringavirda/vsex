using System.IO;
using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.Crafting.Workbench;
using Newtonsoft.Json;
using Vintagestory.API.Common;

namespace IronIndustryExpanded.Tests;

/// <summary>Serves the bench's piece measure the shapes from disk, since a harness world holds no assets.</summary>
internal static class BenchShapes {
  /// <summary>Points <see cref="BenchPiece.Load"/> at the game's and the repository's shape files.</summary>
  public static void Install() =>
    BenchPiece.Load = (_, path) =>
      JsonConvert.DeserializeObject<Shape>(File.ReadAllText(FileOf(path)));

  private static string FileOf(AssetLocation path) =>
    path.Domain == "game"
      ? Path.Combine(
        VsAssemblyResolver.InstallPath!,
        "assets",
        "survival",
        path.Path
      )
      : MegablockFrames.ShapeFile(
        new AssetLocation(path.Domain, path.Path[7..^5]).ToString()
      );
}
