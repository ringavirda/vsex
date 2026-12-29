using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using ExpandedLib.Testing;
using Newtonsoft.Json.Linq;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>Every block whose shape carries a port-lip stub draws it turning with the line at each port, and the shaft
/// stood at that port draws its half turning too: the drive law compares the two halves at each leg of a walk of the run.</summary>
[Collection(HarmonyCollection.Name)]
public partial class PortLipGuards {
  /// <summary>The blocktypes, as their goldens lie, whose shape has a lip named for a port.</summary>
  public static string[] Stubbed() {
    string shapes = Path.Combine(RepoPaths.Assets("iiex"), "shapes");
    HashSet<string> found = [];
    foreach (
      string file in Directory.EnumerateFiles(
        shapes,
        "*.json",
        SearchOption.AllDirectories
      )
    ) {
      string name = Path.GetFileNameWithoutExtension(file);
      string stem = Path.GetRelativePath(shapes, file)[..^5]
        .Replace(Path.DirectorySeparatorChar, '/');
      if (
        name.EndsWith("-proposed")
        || JObject.Parse(File.ReadAllText(file))["elements"] is not { } roots
        || !roots.SelectMany(Names).Any(n => PortLipName().IsMatch(n))
      )
        continue;
      found.Add(stem.Replace("-mirror", "").Replace("mirror", ""));
    }
    return [.. found.Order()];
  }

  /// <summary>The code prefix of the blocktypes whose code is not their file's path with its slash a dash.</summary>
  private static readonly Dictionary<string, string> Codes = new() {
    ["mpenergy/breastwheel"] = "iiex:mpenergy-breastwheel-normal-",
    ["mpenergy/breastwheellarge"] = "iiex:mpenergy-breastwheel-large-",
    ["mpenergy/breastwheelmirror"] = "iiex:mpenergy-breastwheelmirror-normal-",
    ["mpenergy/breastwheellargemirror"] =
      "iiex:mpenergy-breastwheelmirror-large-",
  };

  private static IEnumerable<string> Names(JToken element) =>
    new[] { (string?)element["name"] ?? "" }.Concat(
      (element["children"] ?? new JArray()).SelectMany(Names)
    );

  [GeneratedRegex("^Coupling[NSWE]Lip[NS]$")]
  private static partial Regex PortLipName();

  // Fails when a block drawing a port-lip stub is missing from the walk (mutant: a name dropped from Stubbed's result).
  [Fact]
  [PlantedDefect(typeof(PortLipGuards), nameof(Stubbed))]
  public void The_stubbed_blocks_are_the_alpha_machines_and_the_couplings() =>
    Assert.Equal(
      [
        "forming/bellyhelve",
        "forming/boltcutter",
        "forming/drillingpress",
        "forming/lathe",
        "forming/nailcutter",
        "forming/riveter",
        "forming/rollingmill",
        "forming/shaper",
        "forming/shear",
        "mpenergy/breastwheel",
        "mpenergy/breastwheellarge",
        "mpenergy/disengagingcoupling",
        "mpenergy/takeoff",
      ],
      Stubbed()
    );

  // Fails when a port lip is drawn off the half opposite its shaft's or at a constant angle while the run turns, on
  // either side (mutants: clip phase offset 45 degrees; clip turned the other way; stub held out of its clip).
  [Fact]
  public void Every_stub_turns_with_the_shaft_at_its_port() {
    string[] blocks = [.. Premise.NotEmpty(Stubbed(), "stubbed blocks")];
    BlockLaws.Law law = BlockLawGuards.Walk(
      "drive",
      [.. blocks, "mpenergy/shaft"]
    );
    Assert.True(law.Findings.Count == 0, string.Join("\n", law.Findings));
    foreach (string block in blocks) {
      string code = Codes.GetValueOrDefault(
        block,
        "iiex:" + block.Replace('/', '-') + "-"
      );
      string[] ports = [.. law.Compared.Where(c => c.StartsWith(code))];
      Assert.True(
        ports.Select(p => p.Split(' ')[0]).Distinct().Count() >= 2,
        $"{block} compared its lips in fewer than two variants: {string.Join(", ", ports)}"
      );
    }
  }
}
