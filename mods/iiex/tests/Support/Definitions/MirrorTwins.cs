using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace IronIndustryExpanded.Tests;

/// <summary>The mirrored puddling hearth, firebox and roof read in the words of their drawn twins, whose rows on the
/// guards' lists they share.</summary>
internal static class MirrorTwins {
  private static readonly Regex Mirrored = new(
    "(puddling(?:hearth|firebox|roof))mirror"
  );

  private static readonly Regex Drawn = new(
    "puddling(?:hearth|firebox|roof)(?!mirror)"
  );

  private static readonly Regex Across = new(
    @"(?<=\bbounds )(-?[\d.]+?)\.\.(-?\d+(?:\.\d+)?)"
  );

  private static readonly Regex Cell = new(@"(?<=\bcell at \()(-?\d+)(?=, )");

  /// <summary><paramref name="line"/> as the drawn twin has it: the part's drawn name, and the x range after
  /// <c>bounds</c> and the x of a <c>cell at</c> (cells, north frame) reflected in the principal cell.</summary>
  /// <returns><paramref name="line"/> itself when it names none of the three mirrored parts.</returns>
  public static string Of(string line) =>
    Mirrored.IsMatch(line)
      ? Across.Replace(
        Cell.Replace(
          Mirrored.Replace(line, "$1"),
          x =>
            (-int.Parse(x.Value, CultureInfo.InvariantCulture)).ToString(
              CultureInfo.InvariantCulture
            )
        ),
        range =>
          $"{Reflected(range.Groups[2].Value)}..{Reflected(range.Groups[1].Value)}"
      )
      : line;

  /// <summary><paramref name="name"/> with each of the three parts it names in its mirrored form.</summary>
  /// <returns><paramref name="name"/> itself when it names none of them.</returns>
  public static string MirrorOf(string name) => Drawn.Replace(name, "$0mirror");

  /// <summary><paramref name="findings"/> with each one of a mirrored part that its twin has too in the twin's words;
  /// one the twin lacks keeps the mirrored name, which no list has.</summary>
  /// <param name="findings">The findings of one run over both hands.</param>
  public static List<string> Shared(IEnumerable<string> findings) {
    List<string> all = [.. findings];
    HashSet<string> own = new(all, StringComparer.Ordinal);
    return [.. all.Select(f => own.Contains(Of(f)) ? Of(f) : f)];
  }

  private static string Reflected(string x) =>
    (1 - decimal.Parse(x, CultureInfo.InvariantCulture)).ToString(
      "0.##",
      CultureInfo.InvariantCulture
    );
}
