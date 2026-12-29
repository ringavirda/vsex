using System.Collections.Generic;
using System.IO;
using System.Linq;
using ExpandedLib.Definitions;
using ExpandedLib.Testing;
using Newtonsoft.Json.Linq;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>Every sound a block definition names carries its domain: the game resolves a path without one inside
/// the block's own domain, where iiex ships only a few clips.</summary>
public class SoundDomainGuards {
  private static readonly System.Reflection.Assembly Mod =
    typeof(Recipes.Grid.Furnaces.FurnaceRecipeDefinitions).Assembly;

  // Fails when a sound value has no domain, e.g. "walk/metal" for "game:walk/metal", or names an iiex clip
  // the mod does not ship.
  [Fact]
  public void Every_sound_names_its_domain_and_an_iiex_one_names_a_shipped_clip() {
    IEnumerable<(string Owner, JToken Sounds)> sounds = Premise.NotEmpty(
      DefinitionGoldens
        .Collect("iiex", Mod)
        .OfType<ExBlockDef>()
        .Select(d => (d.Location.ToString(), d.ToJson()["sounds"]))
        .Where(s => s.Item2 != null)
        .Select(s => (s.Item1, s.Item2!)),
      "block definitions with sounds"
    );

    IReadOnlyList<string> faults = Faults(
      sounds,
      Path.Combine(RepoPaths.Assets("iiex"), "sounds")
    );

    Assert.True(
      faults.Count == 0,
      "Sounds the client cannot resolve:\n" + string.Join("\n", faults)
    );
  }

  // Fails when Faults passes a path without a domain at any depth, or an iiex clip with no file.
  [Fact]
  [PlantedDefect(typeof(SoundDomainGuards), nameof(Faults))]
  public void A_domainless_sound_and_a_missing_iiex_clip_are_named() {
    string root = Path.Combine(
      Path.GetTempPath(),
      "iiex-sounds-" + System.Guid.NewGuid().ToString("N")
    );
    Directory.CreateDirectory(Path.Combine(root, "machine"));
    File.WriteAllBytes(Path.Combine(root, "machine", "belt.ogg"), []);
    Directory.CreateDirectory(Path.Combine(root, "walk"));
    File.WriteAllBytes(Path.Combine(root, "walk", "iron1.ogg"), []);
    try {
      IReadOnlyList<string> faults = Faults(
        [
          (
            "iiex:block/a",
            JObject.Parse(
              """
              {
                "walk": "walk/metal",
                "place": "game:block/anvil",
                "byTool": { "Axe": { "hit": "block/chop-hit-axe", "break": "iiex:machine/belt" } }
              }
              """
            )
          ),
          (
            "iiex:block/b",
            JObject.Parse(
              """{ "walk": "iiex:machine/gone", "hit": "iiex:machine/gone*", "place": "iiex:walk/iron*" }"""
            )
          ),
        ],
        root
      );

      Assert.Equal(
        [
          "iiex:block/a: walk \"walk/metal\" has no domain",
          "iiex:block/a: byTool.Axe.hit \"block/chop-hit-axe\" has no domain",
          "iiex:block/b: walk \"iiex:machine/gone\" is no file under the mod's sounds",
          "iiex:block/b: hit \"iiex:machine/gone*\" is no file under the mod's sounds",
        ],
        faults
      );
    } finally {
      Directory.Delete(root, true);
    }
  }

  // A code ending in * picks one of the clips numbered from 1.
  private static bool Ships(string soundsRoot, string clip) =>
    File.Exists(
      Path.Combine(
        soundsRoot,
        (clip.EndsWith('*') ? clip[..^1] + "1" : clip) + ".ogg"
      )
    );

  /// <summary>The sound values that name no domain, or an iiex clip the mod does not ship.</summary>
  /// <param name="owners">Each definition's code with its <c>sounds</c> object, at any depth of nesting.</param>
  /// <param name="soundsRoot">The mod's sounds folder an <c>iiex:...</c> value is resolved under.</param>
  /// <returns>One line per fault, in the order the values stand; empty when every value resolves.</returns>
  public static IReadOnlyList<string> Faults(
    IEnumerable<(string Owner, JToken Sounds)> owners,
    string soundsRoot
  ) {
    var faults = new List<string>();
    foreach ((string owner, JToken sounds) in owners)
      foreach (
        JValue value in sounds
          .SelectTokens("$..*")
          .OfType<JValue>()
          .Where(v => v.Type == JTokenType.String)
      ) {
        string text = (string)value!;
        string path = value.Path;
        if (!text.Contains(':'))
          faults.Add($"{owner}: {path} \"{text}\" has no domain");
        else if (
          text.StartsWith("iiex:") && !Ships(soundsRoot, text["iiex:".Length..])
        )
          faults.Add(
            $"{owner}: {path} \"{text}\" is no file under the mod's sounds"
          );
      }
    return faults;
  }
}
