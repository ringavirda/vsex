using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using ExpandedLib.Testing;
using Xunit;

namespace ExpandedLib.Tests;

/// <summary>A click reads the click modifiers, <c>ShiftKey</c> and <c>CtrlKey</c>, never the keys
/// that move the body, and a help line names them <c>shift</c> and <c>ctrl</c>.</summary>
public partial class BodyKeyReadGuards {
  private static readonly Dictionary<string, string> Allowed = new() {
    [
      "lib/src/ExpandedLib.Testing/Doubles/TestPlayer.cs: PressKeys reads Sneak"
    ] = "saves the body's keys to restore them",
    [
      "lib/src/ExpandedLib.Testing/Doubles/TestPlayer.cs: PressKeys reads Sprint"
    ] = "saves the body's keys to restore them",
    [
      "lib/src/ExpandedLib.DevTools/Recording/ServerRecording.cs: KeysHeld reads Sprint"
    ] = "a recording keeps every key held, the body's too",
    [
      "mods/ppex/src/BlockNetworkPipe/Blocks/BlockPressureValve.cs: a help line names sneak"
    ] = "a gesture of the published mod",
    [
      "mods/smex/src/BlockNetworkMolten/Blocks/BlockMoltenBarrel.cs: a help line names sneak"
    ] = "a gesture of the published mod",
    [
      "mods/smex/src/BlockNetworkMolten/Blocks/BlockMoltenCanalMoldPedestal.cs: a help line names sneak"
    ] = "a gesture of the published mod",
    [
      "mods/smex/src/BlockNetworkMolten/Blocks/BlockMoltenCanalMoldPedestal.cs: a help line names sprint"
    ] = "a gesture of the published mod",
    [
      "mods/smex/src/BlockNetworkMolten/Blocks/BlockMoltenCanalTap.cs: a help line names sneak"
    ] = "a gesture of the published mod",
    [
      "mods/smex/src/BlockNetworkMolten/Blocks/BlockMoltenCanalTap.cs: a help line names sprint"
    ] = "a gesture of the published mod",
    [
      "mods/smex/src/BlockStructures/Converter/Blocks/BlockConverterControl.cs: ResolveTarget reads Sneak"
    ] = "a gesture of the published mod",
    [
      "mods/smex/src/BlockStructures/Converter/Blocks/BlockConverterControl.cs: ResolveTarget reads Sprint"
    ] = "a gesture of the published mod",
    [
      "mods/smex/src/BlockStructures/Converter/Blocks/BlockConverterControl.cs: a help line names sneak"
    ] = "a gesture of the published mod",
    [
      "mods/smex/src/BlockStructures/Converter/Blocks/BlockConverterControl.cs: a help line names sprint"
    ] = "a gesture of the published mod",
  };

  private static readonly Dictionary<string, string> KnownFindings = new();

  [GeneratedRegex(@"(?i:controls)\??\.(Sneak|Sprint)\b(?!\s*=(?!=))")]
  private static partial Regex Read();

  [GeneratedRegex(
    @"HotKeyCodes?\s*=\s*(?:\[[^\]]*|[^;,\[\]{}]*)""(sneak|sprint)"""
  )]
  private static partial Regex Named();

  [GeneratedRegex(
    @"""(?:\\.|[^""\\\n])*""|'(?:\\.|[^'\\\n])+'|//[^\n]*|/\*[\s\S]*?\*/"
  )]
  private static partial Regex Token();

  [GeneratedRegex(
    @"^[ \t]*(?:(?:public|private|protected|internal|static|override|virtual)\s+)+[^=;(\n]*?\b(\w+)\s*(?:<[^>\n]*>)?\(",
    RegexOptions.Multiline
  )]
  private static partial Regex Method();

  /// <summary>One line per read of a body key and per help line naming one, as
  /// <c>{path}: {method} reads {key}</c> or <c>{path}: a help line names {key}</c>.</summary>
  public static IReadOnlyList<string> Findings(
    IEnumerable<(string Path, string Source)> files
  ) {
    var findings = new List<string>();
    foreach ((string path, string source) in files) {
      string code = Token()
        .Replace(source, m => m.Value[0] == '/' ? " " : m.Value);
      foreach (Match read in Read().Matches(code)) {
        string method =
          Method().Matches(code[..read.Index]).LastOrDefault()?.Groups[1].Value
          ?? "?";
        findings.Add($"{path}: {method} reads {read.Groups[1].Value}");
      }
      foreach (Match line in Named().Matches(code))
        findings.Add($"{path}: a help line names {line.Groups[1].Value}");
    }
    return findings;
  }

  private static IEnumerable<(string, string)> Sources() {
    string[] roots =
    [
      "lib/src",
      "lib/samples",
      "lib/templates",
      .. Directory
        .EnumerateDirectories(Path.Combine(RepoPaths.Root, "mods"))
        .Select(d => $"mods/{Path.GetFileName(d)}/src"),
    ];
    foreach (string root in roots) {
      string folder = Path.Combine(RepoPaths.Root, root);
      if (!Directory.Exists(folder))
        continue;
      foreach (
        string file in Directory.EnumerateFiles(
          folder,
          "*.cs",
          SearchOption.AllDirectories
        )
      ) {
        string path = Path.GetRelativePath(RepoPaths.Root, file)
          .Replace('\\', '/');
        if (path.Split('/').Any(part => part is "bin" or "obj"))
          continue;
        yield return (path, File.ReadAllText(file));
      }
    }
  }

  [Fact]
  public void No_click_reads_or_names_a_body_key() {
    FindingLists.Assert(
      Findings(Premise.NotEmpty(Sources().ToList(), "sources")),
      Allowed,
      KnownFindings
    );
  }

  // Fails when a read, a ternary or a listed help code passes, or a write, a comment or the click
  // modifiers are reported.
  [Fact]
  [PlantedDefect(typeof(BodyKeyReadGuards), nameof(Findings))]
  public void A_read_and_a_named_body_key_are_reported() {
    const string source = """
      class C {
        private void Click() {
          // Controls.Sneak in a comment
          if (!byEntity.Controls.Sneak) return;
          bool held = entity.Controls?.Sprint == true;
          controls.Sneak = controls.ShiftKey = held;
          var a = new WorldInteraction { HotKeyCode = held ? "sneak" : null };
          var b = new WorldInteraction { HotKeyCodes = ["shift", "sprint"] };
          var c = new WorldInteraction { HotKeyCode = "shift" };
        }
      }
      """;

    Assert.Equal(
      [
        "f.cs: Click reads Sneak",
        "f.cs: Click reads Sprint",
        "f.cs: a help line names sneak",
        "f.cs: a help line names sprint",
      ],
      Findings([("f.cs", source)])
    );
  }
}
