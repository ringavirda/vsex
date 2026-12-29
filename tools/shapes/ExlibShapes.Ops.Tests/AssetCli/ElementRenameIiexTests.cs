using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using ExpandedLib.Assets;
using ExpandedLib.Shapes.Ops.Assets;
using Xunit;

namespace ExpandedLib.Shapes.Ops.Tests.Assets;

public sealed class ElementRenameIiexTests : IDisposable {
  private string _schemas = "";
  private readonly string _root = Path.Combine(
    Path.GetTempPath(),
    "asset-rename-iiex-" + Guid.NewGuid().ToString("N")
  );

  public ElementRenameIiexTests() {
    var at = new DirectoryInfo(AppContext.BaseDirectory);
    while (!Directory.Exists(Path.Combine(at.FullName, "mods", "iiex")))
      at = at.Parent!;
    string mod = Path.Combine(at.FullName, "mods", "iiex");
    _schemas = Path.Combine(at.FullName, "lib", "build", "schemas");
    Copy(mod, "assets", _ => true);
    Copy(mod, "defs", _ => true);
    Copy(mod, "castings", _ => true);
    Copy(
      mod,
      "src",
      f => f.EndsWith(".cs") || f.EndsWith(".csproj") || f.EndsWith(".json")
    );
    Copy(mod, "tests", f => f.EndsWith(".cs"));
  }

  public void Dispose() => Directory.Delete(_root, true);

  [Fact]
  public void The_ladles_vessel_renamed_and_back() {
    Dictionary<string, string> files = Files();
    var (resolved, findings) = Check();

    Rename("Vessel", "Hull");

    Assert.NotEqual(
      files["assets/iiex/layouts/molten/ladle.json"],
      Files()["assets/iiex/layouts/molten/ladle.json"]
    );
    var renamed = Check();
    Assert.Equal(findings, renamed.Findings);
    Assert.Equal(resolved, renamed.Resolved);

    Rename("Hull", "Vessel");

    Assert.Equal(files, Files());
  }

  private void Rename(string element, string name) {
    var error = new StringWriter();
    int code = AssetCli.Run(
      [
        "element",
        "rename",
        "assets/iiex/shapes/molten/ladle.json",
        element,
        name,
        "--code-seen",
      ],
      new StringWriter(),
      error,
      null,
      _root
    );
    Assert.True(code == 0, error.ToString());
  }

  private (int Resolved, string Findings) Check() {
    var index = AssetIndex.Open(_root);
    var ladle = index.Find(AssetKind.Shape, "iiex", "molten/ladle.json")!;
    int resolved = index
      .References.Concat(index.ReferencesFrom(ladle))
      .Count(r => r.Resolution == Resolution.Resolved);
    var output = new StringWriter();
    AssetCli.Run(["check", "--schemas", _schemas], output, output, null, _root);
    return (resolved, output.ToString());
  }

  // Each file's hash: the shapes together are too big to hold twice.
  private Dictionary<string, string> Files() =>
    Directory
      .EnumerateFiles(_root, "*", SearchOption.AllDirectories)
      .ToDictionary(
        f => Path.GetRelativePath(_root, f).Replace('\\', '/'),
        f => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(f)))
      );

  private void Copy(string mod, string folder, Func<string, bool> wanted) {
    string from = Path.Combine(mod, folder);
    if (!Directory.Exists(from))
      return;
    foreach (
      string file in Directory.EnumerateFiles(
        from,
        "*",
        SearchOption.AllDirectories
      )
    ) {
      string relative = Path.GetRelativePath(mod, file);
      if (
        !wanted(file)
        || relative
          .Split(Path.DirectorySeparatorChar)
          .Any(p => p is "bin" or "obj" or "textures" or "sounds")
      )
        continue;
      string to = Path.Combine(_root, relative);
      Directory.CreateDirectory(Path.GetDirectoryName(to)!);
      File.Copy(file, to);
    }
  }
}
