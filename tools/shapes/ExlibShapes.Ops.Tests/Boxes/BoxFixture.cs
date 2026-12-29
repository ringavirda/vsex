using System;
using System.IO;
using System.Linq;
using ExpandedLib.Shapes.Ops.Boxes;
using Newtonsoft.Json.Linq;

namespace ExpandedLib.Shapes.Ops.Tests.Boxes;

/// <summary>A temporary tree holding a copy of the cupola box sheets, goldens and the cupola top's layout file under
/// <c>mods/</c>, and the project over it. The goldens hold their boxes inline until <paramref name="layout"/> is
/// set.</summary>
internal sealed class BoxFixture : IDisposable {
  public static readonly string Source = Path.Combine(
    AppContext.BaseDirectory,
    "fixtures",
    "boxes"
  );

  public string Root { get; } =
    Path.Combine(Path.GetTempPath(), "boxes-" + Guid.NewGuid().ToString("N"));

  /// <param name="layout">True makes the cupola top's golden name its layout file.</param>
  public BoxFixture(bool layout = false) {
    Copy(Source, Root);
    if (layout)
      NameLayout();
  }

  public BoxProject Project() => new(Root);

  private void NameLayout() {
    string mod = Path.Combine(Root, "mods", "iiex");
    JObject file = JObject.Parse(
      File.ReadAllText(
        Path.Combine(
          mod,
          "assets",
          "iiex",
          "layouts",
          "furnace",
          "cupolatop.json"
        )
      )
    );
    var golden = new JObject {
      ["attributes"] = new JObject { ["layout"] = "iiex:furnace/cupolatop" },
      ["entityBehaviors"] = new JArray(
        new JObject {
          ["name"] = "ExRightClickConstructable",
          ["properties"] = new JObject {
            ["stages"] = new JArray(
              file["stages"]!.Select(s => new JObject { ["name"] = s["name"] })
            ),
          },
        }
      ),
    };
    File.WriteAllText(
      Path.Combine(
        mod,
        "tests",
        "goldens",
        "iiex",
        "blocktypes",
        "furnace",
        "cupolatop.json"
      ),
      golden.ToString()
    );
  }

  public static Sheet Sheet(string code) =>
    Ops.Boxes.Sheet.Read(
      Path.Combine(Source, "mods", "iiex", "tests", "boxsheets", code + ".json")
    );

  public static BoxDoc Doc(string code) {
    Sheet sheet = Sheet(code);
    return BoxDoc.FromGolden(
      JObject.Parse(File.ReadAllText(Path.Combine(Source, sheet.Golden))),
      sheet,
      new System.Collections.Generic.Dictionary<string, string>()
    );
  }

  public void Dispose() {
    try {
      Directory.Delete(Root, true);
    } catch (IOException) { }
  }

  private static void Copy(string from, string to) {
    Directory.CreateDirectory(to);
    foreach (string f in Directory.GetFiles(from))
      File.Copy(f, Path.Combine(to, Path.GetFileName(f)));
    foreach (string d in Directory.GetDirectories(from))
      Copy(d, Path.Combine(to, Path.GetFileName(d)));
  }
}
