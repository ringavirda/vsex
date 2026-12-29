using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using ExpandedLib.Testing;
using Newtonsoft.Json.Linq;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>Every block entity of a staged golden blocktype that builds a <c>ConstructedAnimator</c> calls
/// <c>WarmStages</c> right after the animator's <c>Initialize</c>, so a stage click finds its mesh cached.</summary>
public class StageWarmGuards {
  // The animator of these takes a texture source or a build hook, so WarmStages is a no-op for it.
  private static readonly string[] Uncacheable = ["BlockEntityBoiler"];

  private static string Src => Path.Combine(RepoPaths.Mod("iiex"), "src");

  /// <summary>True when <paramref name="source"/> calls <c>WarmStages</c> on the line after the
  /// animator's <c>Initialize</c>.</summary>
  public static bool WarmsAfterInitialize(string source) =>
    Regex.IsMatch(
      source,
      @"_animator\.Initialize\([^;\n]*\);\s*\n\s*_animator\.WarmStages\(\);"
    );

  private static string[] Sources() =>
    Directory.GetFiles(Src, "*.cs", SearchOption.AllDirectories);

  private static string ShortName(string entityClass) =>
    entityClass[(entityClass.LastIndexOf('.') + 1)..];

  [Fact]
  public void Every_staged_block_entity_with_an_animator_warms_its_stages() {
    var files = SelectorCoverage.GoldenBlocktypes("iiex");
    Premise.NotEmpty(files, "golden blocktypes");
    string[] sources = Sources();

    var classes = new SortedSet<string>();
    foreach (string path in files) {
      JObject blocktype = JObject.Parse(
        File.ReadAllText(Path.Combine(RepoPaths.Root, path))
      );
      bool staged =
        blocktype["entityBehaviors"]
          ?.Any(b => (string?)b["name"] == "ExRightClickConstructable") == true;
      string? entity = (string?)blocktype["entityClass"];
      if (staged && entity != null)
        classes.Add(ShortName(entity));
    }

    var found = new List<string>();
    int checkedClasses = 0;
    foreach (string name in classes) {
      string? current = name;
      string? file = null;
      while (current != null) {
        var declared = new Regex(
          @"class " + current + @"\b\s*(?:\([^)]*\))?\s*:\s*(\w+)"
        );
        string? hit = sources.FirstOrDefault(s =>
          declared.IsMatch(File.ReadAllText(s))
        );
        if (hit == null)
          break;
        if (File.ReadAllText(hit).Contains("new ConstructedAnimator")) {
          file = hit;
          break;
        }
        current = declared.Match(File.ReadAllText(hit)).Groups[1].Value;
      }
      if (file == null || Uncacheable.Contains(current))
        continue;
      checkedClasses++;
      if (!WarmsAfterInitialize(File.ReadAllText(file)))
        found.Add($"{current} ({name}): no WarmStages after Initialize");
    }

    Assert.True(checkedClasses > 0, "no staged block entity with an animator");
    Assert.True(found.Count == 0, string.Join("\n", found.Distinct()));
  }

  // Fails when WarmsAfterInitialize accepts source without the call, or refuses source that has it.
  [Fact]
  [PlantedDefect(typeof(StageWarmGuards), nameof(WarmsAfterInitialize))]
  public void A_block_entity_without_the_warm_call_is_refused() {
    Assert.True(
      WarmsAfterInitialize(
        "_animator.Initialize(ApplyPose);\n    _animator.WarmStages();\n"
      )
    );
    Assert.False(WarmsAfterInitialize("_animator.Initialize(ApplyPose);\n"));
  }
}
