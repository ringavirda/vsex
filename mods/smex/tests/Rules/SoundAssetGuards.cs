using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ExpandedLib.Testing;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Xunit;

namespace SteelmakingExpanded.Tests;

/// <summary>Every sound ppex's and smex's asset trees name resolves to a file, as the game resolves it: a
/// path without a domain is read in the mod's own, and <c>sounds/</c> goes before it once.</summary>
public class SoundAssetGuards {
  // Fails when a sound string of either mod names no file, e.g. slag's "place" set to "game:block/stone" or
  // the tap's "walk" set to "walk/stone".
  [Fact]
  public void Every_sound_an_asset_names_resolves_to_a_file() {
    string install =
      VsAssemblyResolver.InstallPath
      ?? throw new InvalidOperationException("no game install");
    var found = new List<string>();
    foreach (string mod in LoadedLine.Mods) {
      IReadOnlyList<string> files = Premise.NotEmpty(
        Directory
          .GetFiles(
            RepoPaths.Assets(mod),
            "*.json",
            SearchOption.AllDirectories
          )
          .Where(f =>
            !Path.GetRelativePath(RepoPaths.Assets(mod), f)
              .Split(Path.DirectorySeparatorChar)
              .Any(d => d is "lang" or "shapes")
          )
          .ToArray(),
        $"{mod} asset files"
      );
      int read = 0;
      foreach (string file in files) {
        var asset = JToken.Parse(File.ReadAllText(file));
        read += Sounds(asset).Count;
        foreach (
          string code in Dead(
            asset,
            mod,
            domain =>
              domain == "game"
                ?
                [
                  Path.Combine(install, "assets", "survival"),
                  Path.Combine(install, "assets", "game"),
                ]
                : [RepoPaths.Assets(domain)]
          )
        )
          found.Add($"{Path.GetRelativePath(RepoPaths.Root, file)}: {code}");
      }
      Assert.True(read > 0, $"no sound string read in {mod}");
    }

    Assert.True(found.Count == 0, string.Join("\n", found));
  }

  // Fails when Dead passes a code naming no file, a vanilla file without its domain or "sound/" for
  // "sounds/", skips a nested, by-type or attribute code, reads another key, or rejects a numbered clip.
  [Fact]
  [PlantedDefect(typeof(SoundAssetGuards), nameof(Dead))]
  public void A_sound_string_naming_no_file_is_found() {
    string dir = Path.Combine(
      Path.GetTempPath(),
      "smex-sound-" + Guid.NewGuid().ToString("N")
    );
    Directory.CreateDirectory(Path.Combine(dir, "game", "sounds", "block"));
    try {
      File.WriteAllBytes(
        Path.Combine(dir, "game", "sounds", "block", "anvil1.ogg"),
        []
      );
      File.WriteAllBytes(
        Path.Combine(dir, "game", "sounds", "block", "sand.ogg"),
        []
      );
      var asset = JToken.Parse(
        """{ "texture": "game:block/x", "sounds": { "place": "game:block/anvil", "break": "game:block/stone", "hit": "game:block/anvil*", "byTool": { "Axe": { "hit": "block/sand" } } }, "attributes": { "placeSound": "game:sound/block/sand", "openSoundByType": { "*": "game:sounds/block/sand" }, "tumbleSound": { "path": "game:block/gone" } } }"""
      );

      Assert.Equal(
        [
          "game:block/stone",
          "block/sand",
          "game:sound/block/sand",
          "game:block/gone",
        ],
        Dead(asset, "smex", domain => [Path.Combine(dir, domain)])
      );
    } finally {
      Directory.Delete(dir, true);
    }
  }

  /// <summary>The sound strings of one asset that name no file.</summary>
  /// <param name="asset">The asset; a string under any key holding <c>sound</c> is read, at any depth.</param>
  /// <param name="mod">The domain of a code that names none.</param>
  /// <param name="roots">A domain's asset folders, each holding a <c>sounds</c> folder.</param>
  /// <returns>Each code with no <c>sounds/&lt;path&gt;.ogg</c> or <c>sounds/&lt;path&gt;&lt;digits&gt;.ogg</c>
  /// (a trailing <c>*</c> is dropped), in the order they stand.</returns>
  public static IReadOnlyList<string> Dead(
    JToken asset,
    string mod,
    System.Func<string, string[]> roots
  ) =>
    [
      .. Sounds(asset)
        .Where(code =>
        {
          var location = AssetLocation.Create(code.TrimEnd('*'), mod);
          string path = location.WithPathPrefixOnce("sounds/").Path;
          return !roots(location.Domain)
            .Any(r => Exists(Path.Combine(r, path)));
        }),
    ];

  private static IReadOnlyList<string> Sounds(JToken asset) =>
    [
      .. asset
        .SelectTokens("$..*")
        .Where(t =>
          t.Type == JTokenType.String
          && t.AncestorsAndSelf()
            .OfType<JProperty>()
            .Any(p =>
              p.Name.Contains("sound", StringComparison.OrdinalIgnoreCase)
            )
        )
        .Select(t => (string)t!),
    ];

  private static bool Exists(string stem) {
    string dir = Path.GetDirectoryName(stem)!;
    string name = Path.GetFileName(stem);
    return Directory.Exists(dir)
      && Directory
        .GetFiles(dir, name + "*.ogg")
        .Select(f => Path.GetFileNameWithoutExtension(f)[name.Length..])
        .Any(rest => rest.All(char.IsDigit));
  }
}
