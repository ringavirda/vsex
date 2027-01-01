using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using ExpandedLib.Definitions;
using ExpandedLib.Industry.Helpers;
using ExpandedLib.Testing;
using IronIndustryExpanded.Shared;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>Every clip under <c>assets/iiex/sounds</c> has a credits line and a catalogue entry in
/// <see cref="IiexSounds"/> (the clips in a subfolder, the numbered footstep sets, need only the credits
/// line; the block guard finds their codes), and every code of that catalogue and of
/// <see cref="ExSounds"/> resolves to a file.</summary>
public class SoundAssetGuards {
  private static string SoundsDir =>
    Path.Combine(RepoPaths.Mod("iiex"), "assets", "iiex", "sounds");

  // Fails when a clip has no credits line or no IiexSounds entry, or a credits line names no clip
  // (mutant: a file added under sounds with neither).
  [Fact]
  public void Every_clip_is_credited_and_catalogued() {
    string credits = Path.Combine(SoundsDir, "credits.tsv");
    Premise.NotEmpty(Directory.GetFiles(SoundsDir, "*.ogg"), "iiex clips");

    Assert.Empty(Unlisted(SoundsDir, credits, Codes(typeof(IiexSounds))));
  }

  // Fails when a catalogue code of IiexSounds or ExSounds names no file.
  [Fact]
  public void Every_catalogue_code_resolves_to_a_file() {
    string assets = Path.Combine(
      VsAssemblyResolver.InstallPath
        ?? throw new InvalidOperationException("no game install"),
      "assets"
    );
    string[] game =
    [
      Path.Combine(assets, "survival"),
      Path.Combine(assets, "game"),
    ];
    var found = new List<string>();
    foreach (AssetLocation code in Codes(typeof(IiexSounds)))
      found.AddRange(Unresolved(code, SoundsDir, game));
    foreach (AssetLocation code in Codes(typeof(ExSounds)))
      found.AddRange(Unresolved(code, SoundsDir, game));

    Assert.Empty(found);
  }

  // Fails when Unlisted passes a clip without a credits line or catalogue entry, or a credits line
  // or entry with no clip, or asks a vanilla entry for a clip of the mod's.
  [Fact]
  [PlantedDefect(typeof(SoundAssetGuards), nameof(Unlisted))]
  public void A_clip_without_credits_or_catalogue_entry_is_named() {
    string dir = Path.Combine(
      Path.GetTempPath(),
      "iiex-sound-" + Guid.NewGuid()
    );
    Directory.CreateDirectory(dir);
    try {
      File.WriteAllText(Path.Combine(dir, "bare.ogg"), "");
      File.WriteAllText(Path.Combine(dir, "listed.ogg"), "");
      Directory.CreateDirectory(Path.Combine(dir, "walk"));
      File.WriteAllText(Path.Combine(dir, "walk", "set1.ogg"), "");
      File.WriteAllText(Path.Combine(dir, "walk", "set2.ogg"), "");
      string credits = Path.Combine(dir, "credits.tsv");
      File.WriteAllText(
        credits,
        "listed.ogg\tt\ta\tu\tCC0 1.0\nghost.ogg\tt\ta\tu\tCC0 1.0\nwalk/set1.ogg\tt\ta\tu\tCC0 1.0\n"
      );

      Assert.Equal(
        [
          "bare.ogg: no credits line",
          "bare.ogg: no catalogue entry",
          "walk/set2.ogg: no credits line",
          "ghost.ogg: credits line without a clip",
          "ghost2.ogg: catalogue entry without a clip",
        ],
        Unlisted(
          dir,
          credits,
          [
            new("iiex:sounds/listed"),
            new("iiex:sounds/ghost2"),
            new("game:sounds/block/vanilla"),
          ]
        )
      );
    } finally {
      Directory.Delete(dir, true);
    }
  }

  // Fails when a clip the mod ships is played by nothing (mutant: a shipped clip whose IiexSounds entry no source reads).
  [Fact]
  public void Every_clip_has_a_caller() {
    string src = Path.Combine(RepoPaths.Mod("iiex"), "src");
    string[] sources =
    [
      .. Directory
        .GetFiles(src, "*.cs", SearchOption.AllDirectories)
        .Where(f =>
          !f.Contains(
            $"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}"
          )
          && !f.Contains(
            $"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}"
          )
          && Path.GetFileName(f) != "IiexSounds.cs"
        )
        .Select(File.ReadAllText),
    ];
    Premise.NotEmpty(sources, "iiex sources");

    Assert.Empty(
      Unplayed(
        SoundsDir,
        typeof(IiexSounds)
          .GetFields(
            BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static
          )
          .Where(f => f.FieldType == typeof(AssetLocation))
          .ToDictionary(f => f.Name, f => (AssetLocation)f.GetValue(null)!),
        sources
      )
    );
  }

  // Fails when a source of the mod plays the vanilla gearbox clip (mutant: a loop built on ExSounds.GearboxTurn).
  [Fact]
  public void No_machine_plays_the_gearbox_clip() {
    string src = Path.Combine(RepoPaths.Mod("iiex"), "src");
    string[] files =
    [
      .. Directory
        .GetFiles(src, "*.cs", SearchOption.AllDirectories)
        .Where(f =>
          !f.Contains(
            $"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}"
          )
          && !f.Contains(
            $"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}"
          )
        ),
    ];
    Premise.NotEmpty(files, "iiex sources");

    Assert.Empty(files.Where(f => File.ReadAllText(f).Contains("GearboxTurn")));
  }

  // Fails when Unplayed passes a clip whose catalogue field no source reads, or misses a clip with no catalogue field.
  [Fact]
  [PlantedDefect(typeof(SoundAssetGuards), nameof(Unplayed))]
  public void A_clip_nothing_plays_is_named() {
    string dir = Path.Combine(
      Path.GetTempPath(),
      "iiex-sound-" + Guid.NewGuid()
    );
    Directory.CreateDirectory(dir);
    try {
      foreach (string name in new[] { "played", "idle", "bare" })
        File.WriteAllText(Path.Combine(dir, name + ".ogg"), "");

      Assert.Equal(
        ["bare.ogg: no catalogue entry", "idle.ogg: nothing plays it"],
        Unplayed(
          dir,
          new Dictionary<string, AssetLocation> {
            ["Played"] = new("iiex:sounds/played"),
            ["Idle"] = new("iiex:sounds/idle"),
          },
          ["var x = IiexSounds.Played;"]
        )
      );
    } finally {
      Directory.Delete(dir, true);
    }
  }

  // Fails when a sound code of an iiex block def (plain, by type or by tool) names no file.
  [Fact]
  public void Every_block_def_sound_code_resolves_to_a_file() {
    string[] game = GameSounds();
    string mod = Path.Combine(RepoPaths.Assets("iiex"), "sounds");
    var found = new List<string>();
    int read = 0;
    foreach (
      ExBlockDef def in DefinitionGoldens
        .Collect(
          "iiex",
          typeof(Recipes.Grid.Furnaces.FurnaceRecipeDefinitions).Assembly
        )
        .OfType<ExBlockDef>()
    ) {
      read++;
      foreach (string code in DeadCodes(def.ToJson(), mod, game))
        found.Add($"{def.Code}: {code}");
    }

    Assert.True(read > 0, "no iiex block def collected");
    Assert.True(found.Count == 0, string.Join("\n", found));
  }

  // Fails when DeadCodes passes a code naming no file or a vanilla file without its domain, skips a
  // by-type or by-tool code, or rejects a numbered variant or a wildcard code.
  [Fact]
  [PlantedDefect(typeof(SoundAssetGuards), nameof(DeadCodes))]
  public void A_block_sound_code_naming_no_file_is_found() {
    string dir = Path.Combine(
      Path.GetTempPath(),
      "iiex-sound-" + Guid.NewGuid()
    );
    Directory.CreateDirectory(Path.Combine(dir, "game", "sounds", "block"));
    try {
      File.WriteAllText(
        Path.Combine(dir, "game", "sounds", "block", "chop1.ogg"),
        ""
      );
      File.WriteAllText(
        Path.Combine(dir, "game", "sounds", "block", "anvil.ogg"),
        ""
      );
      string[] game = [Path.Combine(dir, "game")];
      var block = JObject.Parse(
        """{ "sounds": { "place": "game:block/anvil", "break": "game:block/metal", "walk": "game:block/chop*", "hitByType": { "*": "game:walk/metal" }, "byTool": { "Axe": { "hit": "game:block/chop", "place": "block/anvil", "break": "game:block/nothing" } } } }"""
      );

      Assert.Equal(
        [
          "game:block/metal",
          "game:walk/metal",
          "block/anvil",
          "game:block/nothing",
        ],
        DeadCodes(block, dir, game)
      );
    } finally {
      Directory.Delete(dir, true);
    }
  }

  /// <summary>The sound codes of one block type that name no file.</summary>
  /// <param name="block">The block type's JSON; its <c>sounds</c> strings are read at any depth, so
  /// plain, <c>...ByType</c> and <c>byTool</c> entries all count.</param>
  /// <param name="modSounds">The mod's <c>sounds</c> folder, for <c>iiex:</c> codes.</param>
  /// <param name="game">The game's asset folders, each holding a <c>sounds</c> folder, for other
  /// domains. A code without a domain is read as <c>iiex:</c>, as the game reads an iiex block's.</param>
  /// <returns>Each code with no <c>sounds/&lt;path&gt;.ogg</c> or <c>sounds/&lt;path&gt;&lt;digits&gt;.ogg</c>
  /// (a trailing <c>*</c> is dropped); empty when all resolve or the block has no <c>sounds</c>.</returns>
  public static IReadOnlyList<string> DeadCodes(
    JObject block,
    string modSounds,
    string[] game
  ) {
    var dead = new List<string>();
    foreach (JToken token in block["sounds"]?.SelectTokens("$..*") ?? []) {
      if (token.Type != JTokenType.String)
        continue;
      string code = (string)token!;
      var location = AssetLocation.Create(code.TrimEnd('*'), "iiex");
      string path = location.Path.StartsWith("sounds/")
        ? location.Path[7..]
        : location.Path;
      string[] roots =
        location.Domain == "iiex"
          ? [modSounds]
          : [.. game.Select(g => Path.Combine(g, "sounds"))];
      if (!roots.Any(r => Exists(Path.Combine(r, path))))
        dead.Add(code);
    }
    return dead;
  }

  // A literal under the sounds folder, or a path given to a name that holds "Sound".
  private static readonly Regex LooseSound = new(
    """(?:\bnew\s+SoundAttributes\(\s*|\w*Sound\w*\s*=\s*)(?:new(?:\s+AssetLocation)?\s*\(\s*)?"(?<named>[^"{}\s]+/[^"{}\s]+)"|"(?<path>(?:[a-z]+:)?sounds/[^"{}\s]+)["]""",
    RegexOptions.Compiled
  );

  private static readonly Regex CommentLine = new(
    @"^\s*//.*$",
    RegexOptions.Compiled | RegexOptions.Multiline
  );

  // Fails when a sound string in the sources or the assets of the library, iiex or bbm names no file.
  [Fact]
  public void Every_loose_sound_string_resolves_to_a_file() {
    string lib = Path.Combine(RepoPaths.Root, "lib", "src");
    string[] roots = [lib, RepoPaths.Mod("iiex"), RepoPaths.Mod("bbm")];
    string[] Files(string root, string pattern) =>
      [
        .. Directory
          .GetFiles(root, pattern, SearchOption.AllDirectories)
          .Where(f =>
            !Path.GetRelativePath(root, f)
              .Split(Path.DirectorySeparatorChar)
              .Any(d => d is "bin" or "obj" or "tests" or "lang" or "shapes")
          ),
      ];
    string[] sources = [.. roots.SelectMany(r => Files(r, "*.cs"))];
    string[] assets =
    [
      .. roots
        .SelectMany(r => Files(r, "*.json"))
        .Where(f => f.Replace('\\', '/').Contains("/assets/")),
    ];
    Premise.NotEmpty(sources, "sources");
    Premise.NotEmpty(assets, "asset files");
    var found = new List<string>();
    int read = 0;
    void Check(
      string file,
      IEnumerable<string> codes,
      string domain,
      bool whole
    ) {
      foreach (string code in codes) {
        read++;
        if (!Resolves(code, domain, whole))
          found.Add($"{Path.GetRelativePath(RepoPaths.Root, file)}: {code}");
      }
    }
    foreach (string file in sources)
      Check(file, SourceSounds(File.ReadAllText(file)), "game", true);
    foreach (string file in assets) {
      string text = File.ReadAllText(file);
      if (text.Contains("sound", StringComparison.OrdinalIgnoreCase))
        Check(
          file,
          AssetSounds(JToken.Parse(text)),
          file.Replace('\\', '/').Split("/assets/")[^1].Split('/')[0],
          false
        );
    }

    Assert.True(read > 0, "no sound string read");
    Assert.True(found.Count == 0, string.Join("\n", found));
  }

  // The game puts sounds/ before the path of an asset's code and not of a source's; whole asks for it in the code.
  private static bool Resolves(string code, string domain, bool whole) {
    var location = AssetLocation.Create(code.TrimEnd('*'), domain);
    if (whole && !location.Path.StartsWith("sounds/"))
      return false;
    string path = location.WithPathPrefixOnce("sounds/").Path;
    string[] roots = location.Domain is "iiex" or "bbm"
      ? [RepoPaths.Assets(location.Domain)]
      : GameSounds();
    return roots.Any(r => Exists(Path.Combine(r, path)));
  }

  // Fails when SourceSounds skips a literal under sounds/ or one a Sound is set to without that folder, or reads a comment
  // or another string; or when AssetSounds skips a string under a key that holds "sound" at any depth or in any case.
  [Fact]
  [PlantedDefect(typeof(SoundAssetGuards), nameof(SourceSounds))]
  [PlantedDefect(typeof(SoundAssetGuards), nameof(AssetSounds))]
  public void A_loose_sound_string_is_read() {
    IReadOnlyList<string> source = SourceSounds(
      """
      public const string Sound = "game:block/gravel";
      // Sound = "game:block/comment";
      Hit = new SoundAttributes(new AssetLocation("game:block/sand"), true),
      Loop = new(
        "game:sounds/effect/gone"
      );
      path.WithPathPrefixOnce("sounds/"); Texture = "game:block/metal";
      """
    );

    Assert.Equal(
      ["game:block/gravel", "game:block/sand", "game:sounds/effect/gone"],
      source
    );
    Assert.All(source, code => Assert.False(Resolves(code, "game", true)));
    Assert.True(Resolves("game:sounds/block/gravel", "game", true));
    Assert.True(Resolves("game:block/gravel", "game", false));
    Assert.False(Resolves("game:sound/block/sand", "game", false));
    Assert.Equal(
      ["game:sound/block/sand", "game:sounds/block/a", "block/b"],
      AssetSounds(
        JToken.Parse(
          """{ "placeSound": "game:sound/block/sand", "texture": "game:block/x", "steps": [{ "openSoundByType": { "*": { "path": "game:sounds/block/a" } } }], "sounds": { "byTool": { "Axe": { "hit": "block/b" } } } }"""
        )
      )
    );
  }

  /// <summary>The sound strings of one C# source: each literal under <c>sounds/</c>, and each path a name holding
  /// <c>Sound</c> is set to. Comment lines are not read.</summary>
  public static IReadOnlyList<string> SourceSounds(string source) =>
    [
      .. LooseSound
        .Matches(CommentLine.Replace(source, ""))
        .Select(m =>
          m.Groups["path"].Success
            ? m.Groups["path"].Value
            : m.Groups["named"].Value
        ),
    ];

  /// <summary>The strings of an asset under any key that holds <c>sound</c>, at any depth.</summary>
  public static IReadOnlyList<string> AssetSounds(JToken asset) =>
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

  private static string[] GameSounds() {
    string assets = Path.Combine(
      VsAssemblyResolver.InstallPath
        ?? throw new InvalidOperationException("no game install"),
      "assets"
    );
    return [Path.Combine(assets, "survival"), Path.Combine(assets, "game")];
  }

  /// <summary>The clips and entries of one sounds folder that do not match up.</summary>
  /// <param name="soundsDir">The folder holding the <c>.ogg</c> clips.</param>
  /// <param name="credits">The tab-separated credits file, file name in the first column.</param>
  /// <param name="catalogue">The iiex catalogue's locations; those of the <c>game:</c> domain name vanilla files and are
  /// left out.</param>
  /// <returns>One line per clip lacking a credits line or a catalogue entry, and per credits line
  /// or entry with no clip; empty when all three agree.</returns>
  public static IReadOnlyList<string> Unlisted(
    string soundsDir,
    string credits,
    IReadOnlyCollection<AssetLocation> catalogue
  ) {
    string[] clips =
    [
      .. Directory
        .GetFiles(soundsDir, "*.ogg", SearchOption.AllDirectories)
        .Select(f => Path.GetRelativePath(soundsDir, f).Replace('\\', '/'))
        .Order(StringComparer.Ordinal),
    ];
    HashSet<string> credited =
    [
      .. File.ReadAllLines(credits)
        .Where(l => l.Length > 0)
        .Select(l => l.Split('\t')[0]),
    ];
    HashSet<string> catalogued =
    [
      .. catalogue
        .Where(c => c.Domain == "iiex")
        .Select(c => Path.GetFileName(c.Path) + ".ogg"),
    ];

    var found = new List<string>();
    foreach (string clip in clips) {
      if (!credited.Contains(clip))
        found.Add($"{clip}: no credits line");
      if (!clip.Contains('/') && !catalogued.Contains(clip))
        found.Add($"{clip}: no catalogue entry");
    }
    found.AddRange(
      credited
        .Except(clips)
        .Order(StringComparer.Ordinal)
        .Select(c => $"{c}: credits line without a clip")
    );
    found.AddRange(
      catalogued
        .Except(clips)
        .Order(StringComparer.Ordinal)
        .Select(c => $"{c}: catalogue entry without a clip")
    );
    return found;
  }

  /// <summary>The clips of one sounds folder that no source plays.</summary>
  /// <param name="soundsDir">The folder holding the <c>.ogg</c> clips.</param>
  /// <param name="catalogue">The iiex catalogue's locations by field name.</param>
  /// <param name="sources">The text of the sources that may play a clip, the catalogue's own file left out.</param>
  /// <returns>One line per clip with no catalogue entry or whose entry's field no source names; empty when every
  /// clip is played.</returns>
  public static IReadOnlyList<string> Unplayed(
    string soundsDir,
    IReadOnlyDictionary<string, AssetLocation> catalogue,
    IReadOnlyCollection<string> sources
  ) {
    var found = new List<string>();
    foreach (
      string clip in Directory
        .GetFiles(soundsDir, "*.ogg")
        .Select(f => Path.GetFileName(f)!)
        .Order(StringComparer.Ordinal)
    ) {
      string[] fields =
      [
        .. catalogue
          .Where(e => Path.GetFileName(e.Value.Path) + ".ogg" == clip)
          .Select(e => e.Key),
      ];
      if (fields.Length == 0)
        found.Add($"{clip}: no catalogue entry");
      else if (
        !sources.Any(s => fields.Any(f => s.Contains("IiexSounds." + f)))
      )
        found.Add($"{clip}: nothing plays it");
    }
    return found;
  }

  /// <summary>The lines for a catalogue code that names no file.</summary>
  /// <param name="code">A catalogue location, <c>iiex:</c> or <c>game:</c>.</param>
  /// <param name="modSounds">The mod's sounds folder, for <c>iiex:</c> codes.</param>
  /// <param name="game">The game's <c>assets/survival</c> and <c>assets/game</c> folders, for <c>game:</c>
  /// codes.</param>
  /// <returns>One line naming the code, or empty when <c>&lt;path&gt;.ogg</c> or the first of a
  /// numbered variant set (<c>&lt;path&gt;1.ogg</c>) exists.</returns>
  public static IReadOnlyList<string> Unresolved(
    AssetLocation code,
    string modSounds,
    string[] game
  ) {
    string[] stems =
      code.Domain == "iiex"
        ? [Path.Combine(modSounds, Path.GetFileName(code.Path))]
        : [.. game.Select(g => Path.Combine(g, code.Path))];
    return stems.Any(s => File.Exists(s + ".ogg") || File.Exists(s + "1.ogg"))
      ? []
      : [$"{code}: no file at {stems[0]}.ogg"];
  }

  private static List<AssetLocation> Codes(Type catalogue) =>
    [
      .. catalogue
        .GetFields(
          BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static
        )
        .Where(f => f.FieldType == typeof(AssetLocation))
        .Select(f => (AssetLocation)f.GetValue(null)!),
    ];
}
