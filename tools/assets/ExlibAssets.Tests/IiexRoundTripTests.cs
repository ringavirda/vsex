using System;
using System.IO;
using System.Linq;
using Xunit;

namespace ExpandedLib.Assets.Tests;

public class IiexRoundTripTests {
  /// <summary>The tree's root: the nearest ancestor of the test binary holding <c>exmod.json</c>.</summary>
  /// <exception cref="DirectoryNotFoundException">No ancestor holds it.</exception>
  internal static string TreeRoot() {
    for (
      var d = new DirectoryInfo(AppContext.BaseDirectory);
      d != null;
      d = d.Parent
    )
      if (File.Exists(Path.Combine(d.FullName, "exmod.json")))
        return d.FullName;
    throw new DirectoryNotFoundException(
      "no exmod.json above " + AppContext.BaseDirectory
    );
  }

  /// <summary>The iiex mod folder: EXLIB_IIEX_DIR, else the tree's <c>mods/iiex</c>.</summary>
  private static string IiexDir() {
    string? env = Environment.GetEnvironmentVariable("EXLIB_IIEX_DIR");
    string dir = string.IsNullOrEmpty(env)
      ? Path.Combine(TreeRoot(), "mods", "iiex")
      : env;
    Assert.True(Directory.Exists(dir), "no iiex mod folder at " + dir);
    return dir;
  }

  // Mutation: Write serialises the document's tree with indentation instead of its text.
  [Fact]
  public void EveryIiexJsonAssetSurvivesReadAndWriteByteEqual() {
    string dir = IiexDir();
    string scratch = Path.Combine(
      Path.GetTempPath(),
      "exlib-rt-" + Path.GetRandomFileName()
    );
    Directory.CreateDirectory(scratch);
    try {
      var files = Directory
        .EnumerateFiles(
          Path.Combine(dir, "assets"),
          "*.json",
          SearchOption.AllDirectories
        )
        .ToList();
      Assert.NotEmpty(files);
      foreach (string src in files) {
        string copy = Path.Combine(scratch, "f.json");
        File.Copy(src, copy, true);
        var file = AssetWriter.Read(copy);
        AssetWriter.Write(file, file.Document);
        Assert.True(
          File.ReadAllBytes(src).SequenceEqual(File.ReadAllBytes(copy)),
          src
        );
      }
    } finally {
      Directory.Delete(scratch, true);
    }
  }

  [Fact]
  public void IiexIndexesEveryFileWithoutProblems() {
    string dir = IiexDir();
    var index = AssetIndex.Open(dir);
    int onDisk = Directory
      .EnumerateFiles(
        Path.Combine(dir, "assets"),
        "*",
        SearchOption.AllDirectories
      )
      .Count();
    Assert.Equal("iiex", index.ModId);
    Assert.Equal(
      onDisk,
      index.Entries.Count(e => e.Kind != AssetKind.CompactDefinition)
    );
    Assert.Empty(index.Problems);
    Assert.NotEmpty(index.OfKind(AssetKind.Lang));
    Assert.NotEmpty(index.OfKind(AssetKind.Shape));
  }
}
