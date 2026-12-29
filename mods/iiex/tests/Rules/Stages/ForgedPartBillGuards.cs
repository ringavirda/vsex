using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using ExpandedLib.Definitions;
using ExpandedLib.Testing;
using IronIndustryExpanded.Items;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Util;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>Each alpha machine whose shape draws a lever, link, pull hook, rack bar or crank handle in wrought iron
/// pays that forged item in a stage or a grid recipe. A part drawn mostly in another texture is a casting and is
/// not held to it. The kinds, the wrought texture and the names left out are the <c>forged</c> section of
/// <c>drawn-parts.json</c>.</summary>
public class ForgedPartBillGuards {
  private sealed record Rules(
    Regex Wrought,
    Dictionary<string, Regex> Kinds,
    Regex Ignore
  );

  private static readonly Lazy<Rules> Section = new(() => {
    JToken forged = JObject.Parse(
      File.ReadAllText(
        Path.Combine(
          RepoPaths.Mod("iiex"),
          "tests",
          "Rules",
          "Lists",
          "drawn-parts.json"
        )
      )
    )["forged"]!;
    return new Rules(
      new Regex((string)forged["wrought"]!),
      ((JObject)forged["kinds"]!)
        .Properties()
        .ToDictionary(p => p.Name, p => new Regex((string)p.Value!)),
      new Regex((string)forged["ignore"]!)
    );
  });

  /// <summary>Machines whose payment lands with the order named; the finding of a machine listed here stays until
  /// the order lands and the list holds nothing else.</summary>
  private static readonly Dictionary<string, string> Known = new() {
    ["furnace/puddlinghearth"] =
      "order 0179 pays the lever and the pull hook on its puddling branch",
  };

  public static IEnumerable<object[]> Machines() =>
    StageBillGuards
      .Machines()
      .Where(r =>
        !Known.ContainsKey((string)r[0])
        && !Withheld(StageBillGuards.Defs.Value, (string)r[0])
      );

  private static bool Withheld(IExDef[] defs, string machine) {
    IExDef def = defs.Single(d =>
      DefinitionGoldens.RelativePath(d)
      == "iiex/blocktypes/" + machine + ".json"
    );
    JObject json = (JObject)def.ToJson();
    return IiexReleases
      .CodesOf((string)json["code"]!, json)
      .All(c => IiexReleases.LaterCodes.Any(w => WildcardUtil.Match(w, c)));
  }

  private static (int Wrought, int Total) Faces(JToken element, Rules rules) {
    int wrought = 0;
    int total = 0;
    foreach (
      JToken face in element["faces"]?.Values() ?? Enumerable.Empty<JToken>()
    )
      if (face["texture"] != null) {
        total++;
        if (rules.Wrought.IsMatch((string)face["texture"]!))
          wrought++;
      }
    foreach (JToken child in element["children"] ?? new JArray()) {
      (int w, int t) = Faces(child, rules);
      wrought += w;
      total += t;
    }
    return (wrought, total);
  }

  /// <summary>The forged kinds <paramref name="element"/> and its children draw: each element whose name matches a
  /// kind and is not ignored, drawn mostly in the wrought texture.</summary>
  private static void Drawn(JToken element, Rules rules, HashSet<string> kinds) {
    string name = (string)element["name"]!;
    if (!rules.Ignore.IsMatch(name))
      foreach ((string kind, Regex pattern) in rules.Kinds)
        if (pattern.IsMatch(name)) {
          (int wrought, int total) = Faces(element, rules);
          if (wrought * 2 > total)
            kinds.Add(kind);
          break;
        }
    foreach (JToken child in element["children"] ?? new JArray())
      Drawn(child, rules, kinds);
  }

  private static HashSet<string> Drawn(string machine) {
    Rules rules = Section.Value;
    IExDef def = StageBillGuards.Defs.Value.Single(d =>
      DefinitionGoldens.RelativePath(d)
      == "iiex/blocktypes/" + machine + ".json"
    );
    JToken blocktype = DefinitionLayouts.Resolved((JObject)def.ToJson());
    JToken[] elements = StageBillGuards.Elements(blocktype);
    var kinds = new HashSet<string>();
    foreach (
      JToken stage in (JArray)
        StageBillGuards.Constructable(blocktype)!["stages"]!
    ) {
      HashSet<string> listed =
        stage["addElements"]?.Select(p => (string)p!).ToHashSet() ?? [];
      foreach (string path in listed)
        if (StageBillGuards.Find(elements, path) is JToken root)
          Drawn(root, rules, kinds);
    }
    return kinds;
  }

  private static HashSet<string> Paid(string machine) {
    JToken blocktype = StageBillGuards
      .Defs.Value.Single(d =>
        DefinitionGoldens.RelativePath(d)
        == "iiex/blocktypes/" + machine + ".json"
      )
      .ToJson();
    IEnumerable<string> codes = (
      (JArray)StageBillGuards.Constructable(blocktype)!["stages"]!
    )
      .SelectMany(StageBillGuards.Requires)
      .Select(r => r.Code)
      .Concat(
        StageBillGuards.Grid(blocktype).SelectMany(g => g).Select(g => g.Code)
      );
    return codes
      .Where(c => c.StartsWith("iiex:"))
      .Select(c => c["iiex:".Length..])
      .ToHashSet();
  }

  [Theory]
  [MemberData(nameof(Machines))]
  public void Every_drawn_forged_part_is_paid(string machine) {
    HashSet<string> paid = Paid(machine);
    string[] missing =
    [
      .. Drawn(machine).Where(k => !paid.Contains(k)).Order(),
    ];
    Assert.True(
      missing.Length == 0,
      $"{machine} draws {string.Join(", ", missing)} wrought and pays no such item"
    );
  }

  // Fails when a casting is counted as a forged part, or a wrought one is not.
  [Fact]
  public void A_part_drawn_cast_is_not_forged() {
    JObject Lever(string texture) =>
      new() {
        ["name"] = "Lever",
        ["faces"] = new JObject {
          ["north"] = new JObject { ["texture"] = texture },
        },
      };

    var wrought = new HashSet<string>();
    Drawn(Lever("#iron5"), Section.Value, wrought);
    var cast = new HashSet<string>();
    Drawn(Lever("#cast-iron1"), Section.Value, cast);

    Assert.Equal(["lever"], wrought);
    Assert.Empty(cast);
  }
}
