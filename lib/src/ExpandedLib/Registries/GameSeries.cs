using System;
using System.Reflection;
using Vintagestory.API.Config;

namespace ExpandedLib.Registries;

/// <summary>The game series (major.minor) this build is for and the one that runs it.</summary>
internal static class GameSeries {
  /// <summary>The series of the game this assembly was compiled against: a constant, copied in by the
  /// compiler.</summary>
  internal const string Built = GameVersion.OverallMajorMinor;

  /// <summary>The running game's version, previews with their suffix. Read by reflection: a plain use
  /// of the constant gives the version compiled against.</summary>
  internal static string Running =>
    (string)
      typeof(GameVersion)
        .GetField(
          nameof(GameVersion.ShortGameVersion),
          BindingFlags.Public | BindingFlags.Static
        )!
        .GetRawConstantValue()!;

  /// <summary>The first two numbers of <paramref name="version"/>: "1.23" of "1.23.0-rc.1".</summary>
  internal static string Of(string version) =>
    string.Join('.', version.Split('-')[0].Split('.')[..2]);

  /// <summary>Whether a build for the series <paramref name="built"/> may open a world on the game
  /// version <paramref name="running"/>: any patch or preview of the same series.</summary>
  internal static bool Fits(string built, string running) =>
    string.Equals(built, Of(running), StringComparison.Ordinal);
}
