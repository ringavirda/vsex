using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using ExpandedLib.Definitions;
using ExpandedLib.Testing;
using Newtonsoft.Json.Linq;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The faces a block of iiex or bbm takes another block on stand in its layout file: no definition, blocktype
/// JSON or source gives one beside it, but for those named here.</summary>
public class FillerFaceGuards {
  private static readonly string[] Mods = ["iiex", "bbm"];

  /// <summary>Why each stands, and for a block with no layout file the wildcard of <see cref="IiexReleases.LaterCodes"/>
  /// that withholds it.</summary>
  private static readonly Dictionary<
    string,
    (string Reason, string? Withheld)
  > Excepted = new() {
    ["iiex/blocktypes/storage/storagerack.json"] = (
      "no layout file",
      "storage-rack-*"
    ),
    ["iiex/blocktypes/furnace/heatinghearth.json"] = (
      "no layout file",
      "furnace-heatinghearth-*"
    ),
    ["iiex/blocktypes/forming/bendingmachine.json"] = (
      "no layout file",
      "forming-bendingmachine-*"
    ),
    ["iiex/blocktypes/forming/horizontalboring.json"] = (
      "no layout file",
      "forming-horizontalboring-*"
    ),
    ["iiex/blocktypes/forming/planer.json"] = (
      "no layout file",
      "forming-planer-*"
    ),
    ["iiex/blocktypes/engine/horizontal.json"] = (
      "no layout file",
      "enginehorizontal-*"
    ),
    ["BlockSteamCondenser.cs:CanAttachBlockAt"] = (
      "a one-cell block's connector faces",
      null
    ),
    ["BlockMoltenCanalTap.cs:TakesHeldBlock"] = (
      "a ladle or mold set on the tap",
      null
    ),
    ["BlockLadle.cs:TakesHeldBlock"] = ("a ladle's support", null),
    ["BlockColdBlastHearth.cs:TakesHeldBlock"] = ("a next stage's item", null),
    ["BlockCupolaHearth.cs:TakesHeldBlock"] = ("a next stage's item", null),
    ["BlockPuddlingFirebox.cs:AttachesHeldBlock"] = ("the roof's seat", null),
  };

  private static readonly Regex Override = new(
    @"\bbool\s+(?:IFillerInteractionTarget\.)?(CanAttachBlockAt|AttachesHeldBlock|TakesHeldBlock)\s*\("
  );

  /// <summary>Whether a <c>fillerOffsets</c> row of <paramref name="json"/>, shared or by type, lets a block on.</summary>
  internal static bool GivesFace(JObject json) =>
    ((json["attributesByType"] as JObject)?.PropertyValues() ?? [])
      .Append(json["attributes"])
      .OfType<JObject>()
      .SelectMany(set =>
        (set["fillerOffsets"] as JArray ?? []).OfType<JObject>()
      )
      .Any(row =>
        (bool?)row["allowAttach"] == true
        || !string.IsNullOrEmpty((string?)row["attachFaces"])
      );

  /// <summary>The methods of <paramref name="source"/>, a file named <paramref name="file"/>, that give a face.</summary>
  internal static IEnumerable<string> Overrides(string file, string source) =>
    Override.Matches(source).Select(m => $"{file}:{m.Groups[1].Value}");

  /// <summary>What is found and not excepted, then what is excepted and not found.</summary>
  public static List<string> Wrong(
    IEnumerable<string> found,
    IEnumerable<string> excepted
  ) =>
    [
      .. found.Except(excepted).Select(f => $"{f}: gives a face"),
      .. excepted.Except(found).Select(e => $"{e}: excepted and gives no face"),
    ];

  private static IEnumerable<string> Found() {
    foreach (string mod in Mods) {
      string root = Path.Combine(RepoPaths.Root, "mods", mod);
      string assets = Path.Combine(root, "assets");
      foreach (
        string file in Directory.EnumerateFiles(
          Path.Combine(assets, mod, "blocktypes"),
          "*.json",
          SearchOption.AllDirectories
        )
      )
        if (GivesFace(JObject.Parse(File.ReadAllText(file))))
          yield return Path.GetRelativePath(assets, file).Replace('\\', '/');

      string src = Path.Combine(root, "src");
      foreach (
        string file in Directory.EnumerateFiles(
          src,
          "*.cs",
          SearchOption.AllDirectories
        )
      ) {
        string under = Path.GetRelativePath(src, file).Replace('\\', '/');
        if (under.StartsWith("obj/") || under.StartsWith("bin/"))
          continue;
        foreach (
          string method in Overrides(
            Path.GetFileName(file),
            File.ReadAllText(file)
          )
        )
          yield return method;
      }
    }
    foreach (
      ExBlockDef def in DefinitionGoldens
        .Collect("iiex", typeof(IronIndustryExpandedModSystem).Assembly)
        .OfType<ExBlockDef>()
    )
      if (GivesFace(def.ToJson()))
        yield return DefinitionGoldens.RelativePath(def).Replace('\\', '/');
  }

  // Fails when a block gives a face outside its layout, or an exception no longer does.
  [Fact]
  public void Only_a_layout_gives_a_block_its_faces() {
    List<string> wrong = Wrong(
      Premise.NotEmpty(Found(), "blocks that give a face").Distinct(),
      Excepted.Keys
    );

    Assert.True(wrong.Count == 0, string.Join("\n", wrong));
  }

  // Fails when a block excepted for having no layout file is one the release ships.
  [Fact]
  public void A_block_excepted_for_its_missing_layout_is_withheld() =>
    Assert.All(
      Excepted.Values.Where(e => e.Withheld != null),
      e => Assert.Contains(e.Withheld!, IiexReleases.LaterCodes)
    );

  // Fails when a row, a method or a stale exception passes.
  [Fact]
  [PlantedDefect(typeof(FillerFaceGuards), nameof(Wrong))]
  public void A_face_given_beside_a_layout_is_a_finding() {
    Assert.True(
      GivesFace(
        JObject.Parse(
          """{ "attributes": { "fillerOffsets": [{ "allowAttach": true }] } }"""
        )
      )
    );
    Assert.True(
      GivesFace(
        JObject.Parse(
          """{ "attributesByType": { "*": { "fillerOffsets": [{ "attachFaces": "u" }] } } }"""
        )
      )
    );
    Assert.False(
      GivesFace(
        JObject.Parse(
          """{ "attributes": { "fillerOffsets": [{ "attachFaces": "" }] } }"""
        )
      )
    );
    Assert.Equal(
      ["A.cs:TakesHeldBlock"],
      Overrides("A.cs", "  bool IFillerInteractionTarget.TakesHeldBlock(\n")
    );
    Assert.Equal(
      ["new: gives a face", "old: excepted and gives no face"],
      Wrong(["new", "kept"], ["kept", "old"])
    );
  }
}
