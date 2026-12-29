using System.ComponentModel;
using System.Linq;
using ExpandedLib.Registries;
using ExpandedLib.Scenarios;
using Vintagestory.API.Common;
using Vintagestory.API.Server;

namespace ExpandedLib.DevTools;

/// <summary>
/// Adds <c>/exmod scenario run &lt;names...&gt; [keep]</c>: runs the named scenarios from
/// <c>&lt;dataPath&gt;/Scenarios</c> and logs the <c>[scenario]</c> lines.
/// </summary>
[SubCommandRegister(Side = EnumAppSide.Server)]
[EditorBrowsable(EditorBrowsableState.Never)]
public sealed class ScenarioSubCommand : IExSubCommand {
  private ScenarioRunner? _runner;
  private ClimateHold? _climate;

  public string ParentName => "exmod";

  public void Register(ICoreAPI api, Mod mod, IChatCommand parent) {
    var server = (ICoreServerAPI)api;
    if (ScenarioFrom.Asked() is { } from)
      GoOn(server, from);
    parent
      .BeginSubCommand("scenario")
      .RequiresPrivilege(Privilege.controlserver)
      .WithDescription("Runs live scenarios.")
      .BeginSubCommand("run")
      .WithDescription("run <names...> [keep]")
      .WithArgs(api.ChatCommands.Parsers.OptionalAll("names"))
      .HandleWith(args => Run(server, args))
      .EndSubCommand()
      .EndSubCommand();
  }

  // The plot's chunks load with the spawn's, after WorldReady: the case's config and climate stand before
  // its block entities do, and the case goes on at the first tick.
  private void GoOn(ICoreServerAPI api, ScenarioFrom from) {
    api.Event.ServerRunPhase(
      EnumServerRunPhase.WorldReady,
      () => {
        _climate = new ClimateHold(api.WorldManager.RegionSize);
        _climate.Hold(from.Box);
        api.Event.OnGetClimate += _climate.Apply;
        _climate.Attached = true;
        string file = System.IO.Path.Combine(
          api.GetOrCreateDataPath("Scenarios"),
          from.Setup + ".json"
        );
        new SetupConfig(file).Apply(
          SetupFileModel.Parse(System.IO.File.ReadAllText(file), file).Config
        );
      }
    );
    api.Event.ServerRunPhase(
      EnumServerRunPhase.RunGame,
      () =>
        _runner = new ScenarioRunner(
          api,
          [from.Setup],
          from.Keep,
          null,
          null,
          _climate,
          from: from,
          checkpoints: CheckpointSettings.Asked()
        )
    );
  }

  private TextCommandResult Run(ICoreServerAPI api, TextCommandCallingArgs args) {
    if (_runner is { Active: true })
      return TextCommandResult.Error("A scenario run is already in progress.");
    string[] words = ((string?)args[0] ?? "").Split(
      ' ',
      System.StringSplitOptions.RemoveEmptyEntries
    );
    bool keep = words.Contains("keep");
    string[] names = [.. words.Where(w => w != "keep")];
    _climate ??= new ClimateHold(api.WorldManager.RegionSize);
    _runner = new ScenarioRunner(
      api,
      names,
      keep,
      args.Caller.Player as IServerPlayer,
      _runner?.Plots,
      _climate,
      checkpoints: CheckpointSettings.Asked()
    );
    return TextCommandResult.Success(
      $"Scenario run started: {names.Length} name(s)."
    );
  }
}
