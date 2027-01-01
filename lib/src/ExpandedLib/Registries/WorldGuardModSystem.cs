using System;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.Server;
using Vintagestory.Client;

namespace ExpandedLib.Registries;

/// <summary>Ends the server before it loads a chunk when the game is of another series than the one this
/// build is for, or a mod of <see cref="IncompatibleMods"/> is outdated: the game would discard the
/// block entities of the code that does not load, and save the chunks without them.</summary>
internal sealed class WorldGuardModSystem : ModSystem {
  private bool _refused;

  // Found at StartPre and refused at the next phase, once the server has the mods' languages.
  private IncompatibleMods.Finding? _outdated;

  /// <summary>The version of the game that runs.</summary>
  internal string Running { get; init; } = GameSeries.Running;

  /// <summary>Ends the process with an exit code.</summary>
  internal Action<int> Exit { get; init; } = Environment.Exit;

  /// <summary>Ahead of every other system.</summary>
  public override double ExecuteOrder() => double.MinValue;

  /// <summary>Called ahead of every phase, <c>Dispose</c> included, and the one call where an exception
  /// ends the server and is not only logged. Refuses once: the shutdown calls it again.</summary>
  public override bool ShouldLoad(ICoreAPI api) {
    if (_refused || api is not ICoreServerAPI server)
      return false;
    if (!GameSeries.Fits(GameSeries.Built, Running))
      Refuse(server, WrongSeries(LangFolder, Lang.CurrentLocale));
    else if (_outdated != null)
      Refuse(server, _outdated.Refusal(Lang.CurrentLocale));
    return !_refused;
  }

  public override void StartPre(ICoreAPI api) =>
    _outdated = IncompatibleMods.Find(api, Mod.Info.Version);

  // A dedicated server ends as /stop ends it. A single player server hands the sentence to the client's
  // screen by the exception.
  private void Refuse(ICoreServerAPI api, string sentence) {
    _refused = true;
    Mod.Logger.Fatal(sentence);
    if (!api.Server.IsDedicated)
      throw new RestartGameException(sentence);
    api.Server.ShutDown();
    // The game would go on loading the mods of the stopped server.
    Exit(1);
  }

  private static string LangFolder =>
    Path.Combine(
      Path.GetDirectoryName(typeof(WorldGuardModSystem).Assembly.Location)!,
      "assets",
      "exlib",
      "lang"
    );

  /// <summary>The refusal in <paramref name="locale"/>, or in English where it is not translated. Read
  /// from the lang files in <paramref name="folder"/>: the game loads no mod's languages before
  /// <c>Start</c>.</summary>
  internal string WrongSeries(string folder, string locale) {
    string key = ExlibLang.WrongGameSeries.Split(':')[1];
    string? line = null;
    foreach (string code in new[] { locale, "en" }) {
      string file = Path.Combine(folder, code + ".json");
      if (line == null && File.Exists(file))
        JsonConvert
          .DeserializeObject<Dictionary<string, string>>(
            File.ReadAllText(file)
          )!
          .TryGetValue(key, out line);
    }
    return string.Format(
      line!,
      Mod.Info.Name,
      Mod.Info.Version,
      GameSeries.Built,
      GameSeries.Of(Running)
    );
  }
}
