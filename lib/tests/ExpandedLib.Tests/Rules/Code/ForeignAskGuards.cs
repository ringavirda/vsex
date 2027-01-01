using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using ExpandedLib.Testing;
using Xunit;

namespace ExpandedLib.Tests;

/// <summary>exlib asks a block or item for its boxes, meshes, names, colours and interaction help through
/// <c>ForeignAsk</c>, or inside <c>ControlBoxes.Guarded</c>: it may be another mod's, and an exception of it ends
/// the client.</summary>
/// <remarks>Read from the sources by the asks' names. An ask through a delegate, or by a method of the game's, is not
/// seen.</remarks>
public class ForeignAskGuards {
  private static readonly Dictionary<string, string> Allowed = new() {
    ["ForeignAsk.cs"] = "the helper itself, each ask in its own catch",
    ["BlockStructureFiller.cs"] =
      "forwards the game's own ask to the principal, which the game asks the same way",
    ["FillerFaces.cs"] = "asks exlib's own filler only",
    ["ControlAim.cs"] =
      "called by tests and scenario steps, which show what it throws",
    ["FreeCellReach.cs"] =
      "catches around the whole index, which has to know that an ask threw",
  };

  private static readonly Regex Ask = new(
    @"(?<!\bbase\s*)\.\s*(?<ask>GetSelectionBoxes|GetCollisionBoxes|GetParticleCollisionBoxes|GetBlockIntersectionBoxes"
      + @"|GetPlacedBlockName|GetPlacedBlockInfo|GetHeldItemName|GetHeldItemInfo|GetName|GenMesh|GetMeshCacheKey"
      + @"|GetColor|GetRandomColor|GetSelectionColor|GetPlacedBlockInteractionHelp|GetHeldInteractionHelp)\s*\("
      + @"(?!\s*\)\s*\.\s*Name\b)",
    RegexOptions.Compiled
  );

  private static readonly Regex Comment = new(
    @"//[^\n]*|/\*.*?\*/",
    RegexOptions.Compiled | RegexOptions.Singleline
  );

  private static readonly Regex Guard = new(
    @"(\bGuarded|\bForeignAsk\s*\.\s*\w+)\s*(<[^()]*>)?\s*$",
    RegexOptions.Compiled
  );

  /// <summary>Every ask in the sources that stands in the parentheses of no guard.</summary>
  /// <param name="sourceFiles">C# files; comments are not read.</param>
  /// <returns>One line per ask, <c>file:line: name</c>; empty when clean.</returns>
  public static IReadOnlyList<string> Bare(IEnumerable<string> sourceFiles) {
    var found = new List<string>();
    foreach (string file in sourceFiles) {
      string text = Comment.Replace(
        File.ReadAllText(file),
        m => Regex.Replace(m.Value, @"[^\n]", " ")
      );
      foreach (Match ask in Ask.Matches(text))
        if (!Guarded(text, ask.Index))
          found.Add(
            $"{Path.GetFileName(file)}:{1 + text.AsSpan(0, ask.Index).Count('\n')}: {ask.Groups["ask"].Value}"
          );
    }
    return found;
  }

  private static bool Guarded(string text, int at) {
    int depth = 0;
    for (int i = at - 1; i >= 0; i--)
      if (text[i] == ')')
        depth++;
      else if (text[i] == '(' && --depth < 0) {
        if (Guard.IsMatch(text[Math.Max(0, i - 200)..i]))
          return true;
        depth = 0;
      }
    return false;
  }

  [Fact]
  public void Every_ask_of_a_foreign_block_or_item_is_guarded() {
    char slash = Path.DirectorySeparatorChar;
    string[] sources =
    [
      .. new[] { "ExpandedLib", "ExpandedLib.Industry" }
        .SelectMany(project =>
          Directory.GetFiles(
            Path.Combine(RepoPaths.Root, "lib", "src", project),
            "*.cs",
            SearchOption.AllDirectories
          )
        )
        .Where(f => !f.Contains($"{slash}obj{slash}")),
    ];
    Premise.NotEmpty(sources, "exlib sources");

    FindingLists.Assert(
      Bare(sources),
      Allowed,
      new Dictionary<string, string>(),
      f => f.Split(':')[0]
    );
  }

  // Fails when Bare passes an ask outside a guard or after one has closed, or reports a guarded one, a call of the
  // base, an assembly's name or a comment.
  [Fact]
  [PlantedDefect(typeof(ForeignAskGuards), nameof(Bare))]
  public void A_bare_ask_is_reported() {
    string file = Path.GetTempFileName();
    try {
      File.WriteAllText(
        file,
        """
        class A {
          void Ask() {
            boxes = block.GetSelectionBoxes(accessor, pos);
            boxes = Guarded<Cuboidf[]>(block, pos, () => block.GetSelectionBoxes(accessor, pos), null);
            name = Guarded(block, pos, () => "", "") + stack.GetName();
            name = ForeignAsk.Of(code, "name", stack, s => { return (s.GetName()); }, "");
            name = assembly.GetName().Name + base.GetPlacedBlockName(world, pos);
            // block.GetColor(capi, pos)
            mesh = source
              .GenMesh(held, atlas, null);
            name = Guarded(block, pos, () => "", "") + Join(stack.GetName());
          }
        }
        """
      );

      Assert.Equal(
        ["3: GetSelectionBoxes", "5: GetName", "10: GenMesh", "11: GetName"],
        Bare([file]).Select(f => f[(Path.GetFileName(file).Length + 1)..])
      );
    } finally {
      File.Delete(file);
    }
  }
}
