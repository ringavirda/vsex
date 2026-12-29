using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using ExpandedLib.Testing;
using Newtonsoft.Json.Linq;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>A bolt in a shipped iiex machine shape is one box: an element named for a bolt, nut or washer has a
/// <c>from</c> and a <c>to</c> and no children, no element is a separate shank, a nut or washer touches no other
/// fixing element, and no stud is drawn on a plate, so the machines not listed in <c>Multi</c> show their bolts
/// alike.</summary>
public class BoltShapeGuards {
  private static readonly Regex BoltName = new(@"(Bolt|Nut|Washer)[0-9A-Z]*$");
  private static readonly Regex FixingName = new(
    @"(Bolt|Nut|Washer|Stud|Shank)[0-9A-Z]*$"
  );
  private static readonly Regex NutOrWasherName = new(
    @"(Nut|Washer)[0-9A-Z]*$"
  );
  private static readonly Regex StudName = new(@"^Stud$");
  private static readonly Regex ShankName = new(
    @"^(?<pre>|Cap|Knee)Shank(?<suf>[0-9A-Z]*)$"
  );
  private static readonly Regex BoltPartName = new(
    @"^HeadBolt(Head|Nut)[0-9]*$"
  );

  /// <summary>Shapes whose bolt elements are still drawn as several boxes, and which element names that covers. A
  /// mirrored hand is covered by its drawing's entry.</summary>
  private static readonly Dictionary<string, Regex> Multi = new() {
    ["forming/boltcutter.json"] = new(@"^(Bolt\d+|Shank|Nut|StrungNut\d)$"),
    ["forming/riveter.json"] = new(@"^DieBolt$"),
    ["forming/drillingpress.json"] = new(@"^TableNut[WENS]$"),
    ["forming/lathe.json"] = new(@"^(PoppetNut|Screw[WE]Nut[12])$"),
    ["forming/lathemirror.json"] = new(@"^(PoppetNut|Screw[WE]Nut[12])$"),
    ["forming/shaper.json"] = new(@"^Washer$"),
    ["forming/shapermirror.json"] = new(@"^Washer$"),
    ["furnace/twintubblower.json"] = new(
      @"^(GlandNut[WE]|RegPiston(NutU|NutD|Washer)|Box(Washer|Nut))$"
    ),
  };

  /// <summary>The path of every element of <paramref name="shape"/> named for a bolt that is not one box (it has
  /// children, or no <c>from</c> or <c>to</c>) or a bolt drawn in parts: a shank, bare or capped or kneed, with a nut of its
  /// suffix beside it, or a <c>HeadBolt</c> head or nut. Names under <paramref name="exempt"/> are skipped.</summary>
  public static List<string> Findings(JObject shape, Regex? exempt = null) {
    var found = new List<string>();
    Walk(shape["elements"] as JArray, "", null, exempt, found);
    return found;
  }

  private static bool IsShankOfNut(string name, JArray elements) {
    var m = ShankName.Match(name);
    string nut = $"{m.Groups["pre"].Value}Nut{m.Groups["suf"].Value}";
    return m.Success
      && elements.OfType<JObject>().Any(e => (string?)e["name"] == nut);
  }

  private static bool Touches(JObject a, JObject b) {
    if (!HasBox(a) || !HasBox(b) || IsRotated(a) || IsRotated(b))
      return false;
    for (int i = 0; i < 3; i++) {
      double aLo = (double)a["from"]![i]!,
        aHi = (double)a["to"]![i]!,
        bLo = (double)b["from"]![i]!,
        bHi = (double)b["to"]![i]!;
      if (aLo > bHi + 0.02 || bLo > aHi + 0.02)
        return false;
    }
    return true;
  }

  private static bool HasBox(JObject e) => e["from"] != null && e["to"] != null;

  private static bool IsRotated(JObject e) =>
    e["rotationX"] != null || e["rotationY"] != null || e["rotationZ"] != null;

  private static bool TouchesFixing(JObject e, string name, JArray elements) =>
    NutOrWasherName.IsMatch(name)
    && elements
      .OfType<JObject>()
      .Any(o =>
        o != e && FixingName.IsMatch((string?)o["name"] ?? "") && Touches(e, o)
      );

  private static bool IsStudOnPlate(string name, JObject? parent) =>
    StudName.IsMatch(name)
    && parent != null
    && HasBox(parent)
    && Enumerable
      .Range(0, 3)
      .Any(i => (double)parent["to"]![i]! > (double)parent["from"]![i]!);

  private static void Walk(
    JArray? elements,
    string path,
    JObject? parent,
    Regex? exempt,
    List<string> found
  ) {
    foreach (JObject e in elements?.OfType<JObject>() ?? []) {
      string name = (string?)e["name"] ?? "";
      var children = e["children"] as JArray;
      if (
        !(exempt?.IsMatch(name) ?? false)
        && (
          BoltPartName.IsMatch(name)
          || IsShankOfNut(name, elements!)
          || TouchesFixing(e, name, elements!)
          || IsStudOnPlate(name, parent)
          || BoltName.IsMatch(name)
            && (children?.Count > 0 || e["from"] == null || e["to"] == null)
        )
      )
        found.Add($"{path}/{name}");
      Walk(children, $"{path}/{name}", e, exempt, found);
    }
  }

  [Fact]
  public void Every_bolt_of_a_machine_shape_is_one_box() {
    string root = Path.Combine(RepoPaths.Assets("iiex"), "shapes");
    var files = Directory
      .GetFiles(root, "*.json", SearchOption.AllDirectories)
      .Where(f => !f.EndsWith("-proposed.json"))
      .Where(f => !Path.GetRelativePath(root, f).StartsWith("item"))
      .ToArray();
    Premise.NotEmpty(files, "shipped shapes");

    var found = new List<string>();
    foreach (string file in files) {
      string rel = Path.GetRelativePath(root, file).Replace('\\', '/');
      Multi.TryGetValue(rel.Replace("mirror.json", ".json"), out var exempt);
      found.AddRange(
        Findings(JObject.Parse(File.ReadAllText(file)), exempt)
          .Select(f => $"{rel}: {f}")
      );
    }

    Assert.True(found.Count == 0, string.Join("\n", found.Take(40)));
  }

  // Fails when a rolling mill bed stud is drawn at any size but the common bolt form of 0.8 x 0.5 x 0.8, or a shape
  // carries no bed stud.
  [Theory]
  [InlineData("rollingmill.json")]
  [InlineData("rollingmill-held.json")]
  public void Rolling_mill_bed_studs_are_the_common_bolt_form(string file) {
    var shape = JObject.Parse(
      File.ReadAllText(
        Path.Combine(RepoPaths.Assets("iiex"), "shapes", "forming", file)
      )
    );
    var studs = shape
      .SelectTokens("$..children[?(@.name =~ /^Foundation[NS][EW]$/)]")
      .Cast<JObject>()
      .ToList();
    Assert.Equal(4, studs.Count);

    var sizes = studs
      .Select(s =>
        string.Join(
          " x ",
          Enumerable
            .Range(0, 3)
            .Select(i =>
              Math.Round((double)s["to"]![i]! - (double)s["from"]![i]!, 3)
            )
        )
      )
      .Distinct();
    Assert.Equal(["0.8 x 0.5 x 0.8"], sizes);
  }

  // Fails when Findings passes a bolt with children or no box of its own, names a one-box bolt or a non-bolt group, or
  // ignores the exempt names.
  [Fact]
  [PlantedDefect(typeof(BoltShapeGuards), nameof(Findings))]
  public void A_bolt_with_a_shank_child_is_named() {
    var shape = JObject.Parse(
      File.ReadAllText(
        Path.Combine(
          RepoPaths.Assets("iiex"),
          "shapes",
          "mpenergy",
          "takeoff.json"
        )
      )
    );
    JToken bolt = shape.SelectTokens("$..[?(@.name == 'BoltA1')]").Single();
    bolt["children"] = new JArray(
      new JObject {
        ["name"] = "BoltA1Pin",
        ["from"] = new JArray(0, 0, 0),
        ["to"] = new JArray(1, 1, 1),
      }
    );
    JToken group = shape.SelectTokens("$..[?(@.name == 'BoltB1')]").Single();
    group["from"]!.Parent!.Remove();

    Assert.Equal(["/StandardA/BoltA1", "/StandardB/BoltB1"], Findings(shape));
    Assert.Empty(Findings(shape, new Regex(@"^Bolt[AB]1$")));
  }

  // Fails when Findings skips a shank drawn beside a nut of its name, or names a shank that has no such nut.
  [Fact]
  [PlantedDefect(typeof(BoltShapeGuards), nameof(Findings))]
  public void A_shank_drawn_beside_a_nut_is_named() {
    var shape = JObject.Parse(
      """
      {"elements":[{"name":"Hanger","from":[0,0,0],"to":[1,1,1],"children":[
        {"name":"Nut1","from":[10,0,0],"to":[11,1,1]},
        {"name":"Shank1","from":[0,0,0],"to":[1,1,1]},
        {"name":"CapNutEN","from":[20,0,0],"to":[21,1,1]},
        {"name":"CapShankEN","from":[0,0,0],"to":[1,1,1]},
        {"name":"Shank","from":[0,0,0],"to":[1,1,1]},
        {"name":"HeadBoltNut2","from":[30,0,0],"to":[31,1,1]}]}]}
      """
    );

    Assert.Equal(
      ["/Hanger/Shank1", "/Hanger/CapShankEN", "/Hanger/HeadBoltNut2"],
      Findings(shape)
    );
  }

  // Fails when Findings passes a nut or washer of several boxes, one touching a sibling fixing element, or a stud on a
  // plate, or names fixings that are apart, a nut touching a plate, or a rotated pair.
  [Fact]
  [PlantedDefect(typeof(BoltShapeGuards), nameof(Findings))]
  public void A_nut_stack_is_named() {
    var shape = JObject.Parse(
      """
      {"elements":[{"name":"Frame","from":[0,0,0],"to":[9,9,9],"children":[
        {"name":"ArborNut","from":[0,0,0],"to":[1,1,1],"children":[
          {"name":"ArborNutCross","from":[0,0,0],"to":[1,1,1]}]},
        {"name":"RodNut","from":[2,0,0],"to":[3,1,1]},
        {"name":"RodBolt","from":[3,0,0],"to":[4,1,1]},
        {"name":"CapWasher","from":[5,0,0],"to":[6,1,1]},
        {"name":"CapNut","from":[5,1,0],"to":[6,2,1]},
        {"name":"FarNut","from":[7,0,0],"to":[8,1,1]},
        {"name":"FarBolt","from":[8.5,0,0],"to":[9,1,1]},
        {"name":"Plate","from":[0,3,0],"to":[1,4,1]},
        {"name":"PlateNut","from":[0,4,0],"to":[1,5,1]},
        {"name":"TiltNut","from":[0,6,0],"to":[1,7,1],"rotationY":45},
        {"name":"TiltBolt","from":[1,6,0],"to":[2,7,1]},
        {"name":"Foundation","from":[0,7,0],"to":[1,8,1],"children":[
          {"name":"Stud","from":[0.2,1,0.2],"to":[0.8,1.5,0.8]}]},
        {"name":"Group","from":[0,0,0],"to":[0,0,0],"children":[
          {"name":"Stud","from":[0,0,0],"to":[1,1,1]}]}]}]}
      """
    );

    Assert.Equal(
      [
        "/Frame/ArborNut",
        "/Frame/RodNut",
        "/Frame/CapWasher",
        "/Frame/CapNut",
        "/Frame/Foundation/Stud",
      ],
      Findings(shape)
    );
  }
}
