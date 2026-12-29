using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using ExpandedLib.Helpers;
using Vintagestory.API.Common;

namespace ExpandedLib.Testing;

/// <summary>
/// Guards stacks handed to a player: the game's
/// <see cref="IPlayerInventoryManager.TryGiveItemstack"/> answers true when any part of the stack
/// fits, so a caller that drops the stack only on false loses the rest.
/// </summary>
public static class GiveUse {
  private static readonly Regex DirectCall = new(
    @"\bTryGiveItemstack\b",
    RegexOptions.Compiled
  );

  private const string Allowed = "/ExpandedLib/Helpers/ExDrops.cs";

  /// <summary>Every line of <paramref name="sourceFiles"/> that names <c>TryGiveItemstack</c>
  /// outside <see cref="ExDrops"/> itself, which drops or leaves what did not fit. Lines that start
  /// with <c>//</c> are skipped.</summary>
  /// <param name="sourceFiles">C# files to read; each is read whole.</param>
  /// <returns>One line per find, <c>file:line: reason</c>; empty when clean.</returns>
  public static IReadOnlyList<string> DirectGives(
    IEnumerable<string> sourceFiles
  ) {
    var offenders = new List<string>();
    foreach (string file in sourceFiles) {
      if (file.Replace('\\', '/').EndsWith(Allowed, StringComparison.Ordinal))
        continue;
      string[] lines = File.ReadAllLines(file);
      for (int i = 0; i < lines.Length; i++)
        if (
          !lines[i].TrimStart().StartsWith("//", StringComparison.Ordinal)
          && DirectCall.IsMatch(lines[i])
        )
          offenders.Add(
            $"{Path.GetFileName(file)}:{i + 1}: TryGiveItemstack called directly; use ExDrops"
          );
    }
    return offenders;
  }
}
