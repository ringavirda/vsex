using System;
using System.IO;
using System.Linq;
using ExpandedLib.Testing;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>
/// The literal lang-key rule (<see cref="LangKeys"/>) over iiex's own source: an iiex key
/// resolves in iiex's lang tree, an exlib key in exlib's, any other domain fails.
/// </summary>
public class LangKeyResolutionTests {
  private static readonly string[] SourceRoots = [RepoPaths.Src("iiex")];

  [Fact]
  public void Every_literal_lang_key_resolves_in_english() {
    var own = LangKeys.Check(
      SourceRoots,
      Path.Combine(RepoPaths.Assets("iiex"), "lang")
    );
    var exlib = LangKeys.Check(
      SourceRoots,
      Path.Combine(RepoPaths.Assets("exlib"), "lang")
    );
    var missing = own.Where(m =>
        !m.StartsWith("exlib:", StringComparison.Ordinal)
      )
      .Concat(
        exlib.Where(m => m.StartsWith("exlib:", StringComparison.Ordinal))
      )
      .ToList();

    Assert.True(
      missing.Count == 0,
      $"{missing.Count} lang key(s) render as their own code in game: "
        + string.Join("; ", missing)
    );
  }

  [Fact]
  public void The_scan_finds_the_calls_it_is_meant_to_guard() {
    Assert.NotEmpty(LangKeys.Literals(SourceRoots));
  }
}
