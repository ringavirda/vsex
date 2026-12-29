using System;
using System.IO;
using System.Linq;
using ExpandedLib.Shapes.Ops.Assets;
using Newtonsoft.Json.Linq;
using Xunit;

namespace ExpandedLib.Shapes.Ops.Tests.Boxes;

public sealed class LayoutBoxesIiexTests : IDisposable {
  private readonly string _root = Path.Combine(
    Path.GetTempPath(),
    "asset-box-iiex-" + Guid.NewGuid().ToString("N")
  );

  public LayoutBoxesIiexTests() {
    var at = new DirectoryInfo(AppContext.BaseDirectory);
    while (!Directory.Exists(Path.Combine(at.FullName, "mods", "iiex")))
      at = at.Parent!;
    string mod = Path.Combine(at.FullName, "mods", "iiex");
    Copy(Path.Combine(mod, "src", "modinfo.json"), "modinfo.json");
    foreach (string kind in new[] { "blocktypes", "layouts" }) {
      string from = Path.Combine(mod, "assets", "iiex", kind);
      foreach (
        string file in Directory.EnumerateFiles(
          from,
          "*.json",
          SearchOption.AllDirectories
        )
      )
        Copy(file, $"assets/iiex/{kind}/{Path.GetRelativePath(from, file)}");
    }
  }

  public void Dispose() => Directory.Delete(_root, true);

  private void Copy(string from, string relative) {
    string to = Path.Combine(_root, relative);
    Directory.CreateDirectory(Path.GetDirectoryName(to)!);
    File.Copy(from, to);
  }

  private string Run(string path, params string[] args) {
    var output = new StringWriter { NewLine = "\n" };
    var error = new StringWriter { NewLine = "\n" };
    int code = AssetCli.Run(
      ["box", args[0], path, .. args[1..]],
      output,
      error,
      null,
      _root
    );
    Assert.True(code == 0, $"{string.Join(" ", args)}: {error}");
    return output.ToString();
  }

  [Theory]
  [InlineData("forming/shaper")]
  [InlineData("molten/ladle")]
  [InlineData("mpenergy/disengagingcoupling-mirror")]
  [InlineData("furnace/cupolatop")]
  [InlineData("forming/lathe")]
  public void EveryBoxMovesAndGoesBackByteForByte(string layout) {
    string path = $"assets/iiex/layouts/{layout}.json";
    string file = Path.Combine(_root, path);
    byte[] bytes = File.ReadAllBytes(file);
    var cells = (JArray)JObject.Parse(File.ReadAllText(file))["cells"]!;
    int moved = 0;
    foreach (
      string line in Run(path, "list")
        .Split('\n', StringSplitOptions.RemoveEmptyEntries)
    ) {
      string[] parts = line.Split("  ");
      string[] address = parts[0].Split('/');
      if (parts[0] is "stage" || address[1] == "doors")
        continue;
      JToken cell = cells.First(c =>
        string.Join(",", c["at"]!.Values<int>()) == address[0]
      );
      if (address[1] != "controls")
        Assert.Equal(
          cell[address[1]]![int.Parse(address[2])]!["box"]!.Values<double>(),
          parts[1].Split(',').Select(double.Parse)
        );
      if (address[1] == "particle")
        continue;
      Run(path, "move", parts[0], "--by", "1,0,0");
      Assert.NotEqual(bytes, File.ReadAllBytes(file));
      Run(path, "move", parts[0], "--by", "-1,0,0");
      Assert.Equal(bytes, File.ReadAllBytes(file));
      moved++;
    }
    Assert.True(moved > 0);
  }
}
