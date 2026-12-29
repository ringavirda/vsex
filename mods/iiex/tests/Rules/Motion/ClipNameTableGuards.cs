using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;
using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.Machines.RollingMill;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>Which clip a job plays is its file's to say: no table in iiex's source names a clip of a shipped
/// shape.</summary>
public class ClipNameTableGuards {
  private static readonly Regex Token = new(
    "//[^\n]*|/\\*[\\s\\S]*?\\*/|\"\"\"[\\s\\S]*?\"\"\"|\\$?@\\$?\"(?:\"\"|[^\"])*\""
      + "|\\$?\"(?:\\\\.|[^\"\\\\\n])*\"|'(?:\\\\.|[^'\\\\\n])+'|\\w+|=>|\\S"
  );

  private static readonly string[] BeforeCollection = ["return", "in", "=>"];

  // What a bracket holds: a table's entries, something else, or (a tuple or a constructor) what its own bracket holds.
  private enum Holds {
    Entries,
    Other,
    AsOutside,
  }

  /// <summary>The plain string literals of <paramref name="source"/> that stand in a dictionary, array or switch.</summary>
  public static IEnumerable<string> Tabled(string source) {
    string[] tokens =
    [
      .. Token
        .Matches(source)
        .Select(m => m.Value)
        .Where(t => !t.StartsWith("//") && !t.StartsWith("/*")),
    ];
    var open = new Stack<Holds>();
    bool InTable() =>
      open.FirstOrDefault(h => h != Holds.AsOutside, Holds.Other)
      == Holds.Entries;
    for (int i = 0; i < tokens.Length; i++) {
      string token = tokens[i];
      string before = i > 0 ? tokens[i - 1] : "";
      if (token == "[")
        open.Push(
          BeforeCollection.Contains(before)
          || !(before is ")" or "]" || IsWord(before))
            ? Holds.Entries
            : Holds.Other
        );
      else if (token == "(")
        open.Push(
          before == "new"
          || (i > 1 && tokens[i - 2] == "new")
          || !(before is ")" or "]" or ">" || IsWord(before))
            ? Holds.AsOutside
            : Holds.Other
        );
      else if (token == "{")
        open.Push(
          OpensCollection(tokens, i, InTable()) ? Holds.Entries : Holds.Other
        );
      else if (token is "]" or ")" or "}")
        open.TryPop(out _);
      else if (
        token.Length > 1
        && token[0] == '"'
        && (
          InTable()
          || before is "case" or "or"
          || (i + 1 < tokens.Length && tokens[i + 1] is "=>" or "or")
        )
      )
        yield return token.Trim('"');
    }
  }

  private static bool IsWord(string token) =>
    token.Length > 0 && (char.IsLetter(token[0]) || token[0] == '_');

  // An array's or a collection's initializer, as against a body or an object initializer.
  private static bool OpensCollection(string[] tokens, int at, bool inside) {
    string before = at > 0 ? tokens[at - 1] : "";
    if (before is "=" or "]")
      return true;
    if (inside && before is "{" or ",")
      return true;
    // An object initializer starts with a member's name.
    string first = at + 1 < tokens.Length ? tokens[at + 1] : "";
    bool listed =
      first is "[" or "{"
      || (
        first.StartsWith('"')
        && at + 2 < tokens.Length
        && tokens[at + 2] is "," or "}"
      );
    for (int i = at - 1; i >= 0 && tokens[i] is not (";" or "{" or "}"); i--)
      if (tokens[i] == "new")
        return listed
          || tokens[i..at]
            .Any(t => t is "Dictionary" or "List" or "HashSet" or "[");
    return false;
  }

  // Words that stand in a table for something other than the clip a job plays.
  private static readonly Dictionary<string, string> Allowed = new() {
    ["Networks/Molten/MoltenSurfaces.cs: fill"] = "a surface's variable",
    ["Networks/Molten/MoltenSurfaces.cs: temperature"] = "a surface's variable",
    ["Networks/Pipes/Fittings/PipeIndicatorDefinitions.cs: pressure"] =
      "the indicator's own dial",
    ["Networks/Pipes/Fittings/PipeIndicatorDefinitions.cs: temperature"] =
      "the indicator's own dial",
    ["Networks/Pipes/Fittings/PipeIndicatorDefinitions.cs: cockshut"] =
      "the indicator's own cock",
    ["Networks/Pipes/Fittings/BlockIndicator.cs: turn"] = "a variant group",
    ["Structures/Furnaces/Puddling/BlockEntityPuddlingFurnace.cs: Paddle"] =
      "the drawing's element",
    ["Structures/Casting/Patterns/PatternItemDefinitions.cs: fill"] =
      "an attribute's name",
    ["Structures/Casting/Patterns/PatternItemDefinitions.cs: closed"] =
      "an attribute's value",
  };

  private static HashSet<string> ClipCodes() {
    var codes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    foreach (string domain in new[] { "iiex", "game" })
      foreach (
        string shape in LoopingAnimations.ShapeFiles(RepoPaths.Assets(domain))
      ) {
        using var doc = JsonDocument.Parse(
          File.ReadAllText(Path.Combine(RepoPaths.Root, shape)),
          new JsonDocumentOptions {
            CommentHandling = JsonCommentHandling.Skip,
            AllowTrailingCommas = true,
          }
        );
        if (doc.RootElement.TryGetProperty("animations", out var clips))
          foreach (JsonElement clip in clips.EnumerateArray())
            if (clip.TryGetProperty("code", out var code))
              codes.Add(code.GetString()!);
      }
    return codes;
  }

  [Theory]
  [InlineData(
    "Dictionary<string, string> t = new() { [\"a\"] = \"b\" };",
    "a,b"
  )]
  [InlineData("var t = new Dictionary<string, int> { { \"a\", 1 } };", "a")]
  [InlineData("string[] t = [\"a\", \"b\"];", "a,b")]
  [InlineData("var t = new[] { \"a\" }; string[] u = { \"b\" };", "a,b")]
  [InlineData("return [(0f, \"a\")];", "a")]
  [InlineData("Span[] t = [new(\"a\", 1), new Span(\"b\")];", "a,b")]
  [InlineData("var t = new HashSet<string>() { \"a\", \"b\" };", "a,b")]
  [InlineData("var t = [Define(\"a\").With(\"b\")];", "")]
  [InlineData("var t = clip switch { \"a\" => 1, _ => 2 };", "a")]
  [InlineData("switch (clip) { case \"a\": break; }", "a")]
  [InlineData("[Persist(\"a\")] private bool _b;", "")]
  [InlineData("const string A = \"a\"; Play(\"b\"); var c = tree[\"c\"];", "")]
  [InlineData("var m = new AnimationMetaData { Code = \"a\" }; // [\"b\"]", "")]
  [PlantedDefect(typeof(ClipNameTableGuards), nameof(Tabled))]
  public void A_literal_in_a_table_is_told_from_one_alone(
    string source,
    string tabled
  ) => Assert.Equal(tabled, string.Join(',', Tabled(source)));

  // Fails when a table of clip names comes back into the source (mutant: the shaper's stroke clips by feed clip).
  [Fact]
  public void No_table_in_the_source_names_a_shipped_clip() {
    HashSet<string> codes = ClipCodes();
    Premise.NotEmpty(codes, "clips of shipped shapes");
    string root = RepoPaths.Src("iiex");

    // The mill's gap clips are one a rung of its screw.
    string[] found =
    [
      .. Directory
        .EnumerateFiles(root, "*.cs", SearchOption.AllDirectories)
        .Select(f =>
          (Path: Path.GetRelativePath(root, f).Replace('\\', '/'), Full: f)
        )
        .Where(f => !f.Path.StartsWith("obj/") && !f.Path.StartsWith("bin/"))
        .SelectMany(f =>
          Tabled(File.ReadAllText(f.Full))
            .Where(codes.Contains)
            .Where(c =>
              !(
                f.Path.EndsWith("/MillPose.cs") && MillPose.GapClips.Contains(c)
              )
            )
            .Select(c => $"{f.Path}: {c}")
        ),
    ];

    FindingLists.Assert(
      found.Distinct().ToList(),
      Allowed,
      new Dictionary<string, string>(),
      f => f
    );
  }
}
