using System;
using System.IO;
using System.Linq;
using ExpandedLib.Assets;
using ExpandedLib.Shapes.Ops.Assets;
using Xunit;

namespace ExpandedLib.Shapes.Ops.Tests.Assets;

public sealed class ElementVerbIiexTests : IDisposable {
  private readonly string _root = Path.Combine(
    Path.GetTempPath(),
    "asset-element-iiex-" + Guid.NewGuid().ToString("N")
  );
  private readonly string _mod;

  public ElementVerbIiexTests() {
    var at = new DirectoryInfo(AppContext.BaseDirectory);
    while (!Directory.Exists(Path.Combine(at.FullName, "mods", "iiex")))
      at = at.Parent!;
    _mod = Path.Combine(at.FullName, "mods", "iiex");
    Directory.CreateDirectory(Path.Combine(_root, "assets", "iiex"));
    File.Copy(
      Path.Combine(_mod, "src", "modinfo.json"),
      Path.Combine(_root, "modinfo.json")
    );
  }

  public void Dispose() => Directory.Delete(_root, true);

  // Indented by one space, by tabs and by two spaces, four each.
  [Theory]
  [InlineData("binder")]
  [InlineData("casting/sandcastingpitflask")]
  [InlineData("crafting/ledger")]
  [InlineData("item/pattern-bushblankbrass")]
  [InlineData("block/castanvil/face")]
  [InlineData("furnace/bandedbrickcorner")]
  [InlineData("item/anvilface")]
  [InlineData("item/corebox-casthollowfirereducer")]
  [InlineData("block/pile/anvilface-iron")]
  [InlineData("block/pile/rackbar")]
  [InlineData("casting/smallflask-filling-half")]
  [InlineData("molten/canal/bend")]
  public void A_move_and_back_is_byte_for_byte(string shape) {
    string path = $"assets/iiex/shapes/{shape}.json";
    string file = Path.Combine(_root, path);
    Directory.CreateDirectory(Path.GetDirectoryName(file)!);
    File.Copy(Path.Combine(_mod, path), file);
    byte[] bytes = File.ReadAllBytes(file);
    var elements = ShapeElements.Of(
      PositionedJson.Parse(File.ReadAllText(file))
    );
    // The leaves of one path each, so that no element named holds another.
    string[] leaves =
    [
      .. elements
        .Where(e =>
          elements.Count(o => o.Path == e.Path) == 1
          && !elements.Any(o =>
            o.Path.StartsWith(e.Path + "/", StringComparison.Ordinal)
          )
          && (
            e.Path.Contains('/') || elements.Count(o => o.Name == e.Name) == 1
          )
        )
        .Select(e => e.Path),
    ];
    Assert.NotEmpty(leaves);

    Move(path, leaves, "1,2,0.5");
    Assert.NotEqual(bytes, File.ReadAllBytes(file));
    Move(path, leaves, "-1,-2,-0.5");

    Assert.Equal(bytes, File.ReadAllBytes(file));
  }

  private void Move(string path, string[] elements, string by) {
    var error = new StringWriter();
    int code = AssetCli.Run(
      ["element", "move", path, .. elements, "--by", by],
      new StringWriter(),
      error,
      null,
      _root
    );
    Assert.True(code == 0, error.ToString());
  }
}
