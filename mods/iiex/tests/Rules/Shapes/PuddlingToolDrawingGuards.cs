using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ExpandedLib.Testing;
using Newtonsoft.Json.Linq;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The rabble and the paddle the puddling hearth works are the hand items' drawings laid
/// along the hearth's Z axis: every box, its size and place against the shaft, and every face's
/// texture and uv.</summary>
public class PuddlingToolDrawingGuards {
  private static readonly string Shapes = Path.Combine(
    RepoPaths.Assets("iiex"),
    "shapes"
  );

  public sealed record Tool(
    string Hearth,
    string Item,
    int Roll,
    Dictionary<string, string> Names
  );

  // The item's up (+Y) runs to -Z in the hearth. Roll 0 keeps the item's X on X; roll 2 turns the
  // tool over. The paddle's IronBall elements are a separate root of its item and are not drawn here.
  private static readonly Tool[] Tools =
  [
    new("Rabble", "tool-rabble", 0, new() { ["Hook"] = "RabbleHook" }),
    new(
      "Paddle",
      "tool-paddle",
      2,
      new()
      {
        ["Shaft2"] = "PaddleShaft2",
        ["Shaft3"] = "PaddleShaft3",
        ["Pad"] = "PaddlePad",
      }
    ),
  ];

  private static readonly Dictionary<int, Dictionary<string, string>> FaceTo =
    new() {
      [0] = new() {
        ["up"] = "north",
        ["down"] = "south",
        ["south"] = "up",
        ["north"] = "down",
        ["east"] = "east",
        ["west"] = "west",
      },
      [2] = new() {
        ["up"] = "north",
        ["down"] = "south",
        ["south"] = "down",
        ["north"] = "up",
        ["east"] = "west",
        ["west"] = "east",
      },
    };

  private sealed record Box(
    string Name,
    double[] From,
    double[] To,
    JObject Faces
  );

  private static IEnumerable<Box> Flatten(JObject e, double[] origin) {
    double[] from = Add(origin, e["from"]!),
      to = Add(origin, e["to"]!);
    yield return new Box((string)e["name"]!, from, to, (JObject)e["faces"]!);
    foreach (JObject c in e["children"]?.OfType<JObject>() ?? [])
      foreach (Box b in Flatten(c, from))
        yield return b;
  }

  private static double[] Add(double[] o, JToken t) =>
    [o[0] + (double)t[0]!, o[1] + (double)t[1]!, o[2] + (double)t[2]!];

  private static JObject Find(JToken root, string name) =>
    root.SelectTokens("$..elements[*]")
      .Concat(root.SelectTokens("$..children[*]"))
      .OfType<JObject>()
      .First(e => (string)e["name"]! == name);

  private static double[] Map(double[] p, int roll) =>
    roll == 0 ? [p[0], p[2], -p[1]] : [-p[0], -p[2], -p[1]];

  /// <summary>One line per difference between a hearth tool and its item drawing.</summary>
  public static List<string> Differences(
    JObject hearth,
    JObject item,
    Tool tool
  ) {
    var found = new List<string>();
    List<Box> drawn = Flatten(Find(hearth, tool.Hearth), [0, 0, 0]).ToList();
    List<Box> source = Flatten(Find(item, "Shaft1"), [0, 0, 0]).ToList();
    var mapped = source
      .Select(b => {
        double[] a = Map(b.From, tool.Roll),
          z = Map(b.To, tool.Roll);
        return (
          b,
          lo: a.Zip(z, Math.Min).ToArray(),
          hi: a.Zip(z, Math.Max).ToArray()
        );
      })
      .ToList();
    double[] rootLo = mapped[0].lo;
    double[] drawnRoot = drawn[0].From;
    if (drawn.Count != mapped.Count)
      found.Add(
        $"{tool.Hearth}: {drawn.Count} boxes drawn, the item has {mapped.Count}"
      );
    foreach (var (b, lo, hi) in mapped) {
      string name = tool.Names.GetValueOrDefault(b.Name, b.Name);
      if (b == source[0])
        name = tool.Hearth;
      Box? d = drawn.FirstOrDefault(x => x.Name == name);
      if (d == null) {
        found.Add($"{tool.Hearth}: no box {name} for the item's {b.Name}");
        continue;
      }
      for (int i = 0; i < 3; i++) {
        if (
          Math.Abs(d.From[i] - drawnRoot[i] - (lo[i] - rootLo[i])) > 0.01
          || Math.Abs(d.To[i] - drawnRoot[i] - (hi[i] - rootLo[i])) > 0.01
        ) {
          found.Add(
            $"{name}: box differs from {b.Name} of {tool.Item} on axis {"XYZ"[i]}"
          );
          break;
        }
      }
      foreach (JProperty f in b.Faces.Properties()) {
        string face = FaceTo[tool.Roll][f.Name];
        JToken? got = d.Faces[face];
        if (
          got == null
          || (string?)got["texture"] != (string?)f.Value["texture"]
        )
          found.Add(
            $"{name}: face {face} is not {tool.Item}'s {f.Name} texture"
          );
      }
    }
    return found;
  }

  // Fails when a box of the hearth's rabble or paddle, or one of its faces' textures, differs from the
  // hand item's drawing (mutation: a pad box of the hearth moved 1 voxel).
  [Fact]
  public void The_hearths_tools_are_the_hand_items_drawings() {
    JObject hearth = JObject.Parse(
      File.ReadAllText(Path.Combine(Shapes, "furnace", "puddlinghearth.json"))
    );
    foreach (Tool tool in Premise.NotEmpty(Tools, "hearth tools")) {
      JObject item = JObject.Parse(
        File.ReadAllText(Path.Combine(Shapes, "item", tool.Item + ".json"))
      );
      Assert.True(
        Differences(hearth, item, tool).Count == 0,
        string.Join("\n", Differences(hearth, item, tool))
      );
    }
  }

  // Fails when the comparison finds nothing against a tool laid the wrong way (mutation: Differences
  // returning no findings), so the law above cannot pass by comparing nothing.
  [Fact]
  [PlantedDefect(typeof(PuddlingToolDrawingGuards), nameof(Differences))]
  public void A_tool_laid_the_wrong_way_differs() {
    JObject hearth = JObject.Parse(
      File.ReadAllText(Path.Combine(Shapes, "furnace", "puddlinghearth.json"))
    );
    JObject item = JObject.Parse(
      File.ReadAllText(Path.Combine(Shapes, "item", "tool-paddle.json"))
    );
    Assert.NotEmpty(Differences(hearth, item, Tools[1] with { Roll = 0 }));
  }
}
