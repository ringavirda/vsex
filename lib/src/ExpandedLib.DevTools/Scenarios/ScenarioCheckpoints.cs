using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Vintagestory.Common;
using Vintagestory.Server;

namespace ExpandedLib.DevTools;

/// <summary>Where and how often a run writes checkpoints.</summary>
/// <param name="Folder">The folder that holds one folder a setup.</param>
/// <param name="Seconds">Server seconds of running between two of them.</param>
internal sealed record CheckpointSettings(string Folder, double Seconds) {
  public const string FolderSwitch = "EXMOD_SCENARIO_CHECKPOINTS";
  public const string SecondsSwitch = "EXMOD_SCENARIO_CHECKPOINT_SECONDS";

  /// <summary>The settings the environment names; null when it names no folder.</summary>
  public static CheckpointSettings? Asked() =>
    Environment.GetEnvironmentVariable(FolderSwitch) is { Length: > 0 } folder
      ? new CheckpointSettings(
        folder,
        double.Parse(
          Environment.GetEnvironmentVariable(SecondsSwitch) ?? "60",
          CultureInfo.InvariantCulture
        )
      )
      : null;
}

/// <summary>The world a checkpoint is made of.</summary>
internal interface IWorldStore : IDisposable {
  /// <summary>Writes the world as it stands into the server's own database, in place of what stood
  /// there.</summary>
  void Save();

  /// <summary>Copies the database as the last save left it to <paramref name="path"/>.</summary>
  void Copy(string path);
}

/// <summary>Writes a case's checkpoints: the world, saved and copied out before the first top-level step that
/// starts once the interval is over. The newest <see cref="Newest"/> stay, and the last of each
/// <see cref="Span"/> of the case.</summary>
/// <param name="folder">The setup's own folder, one folder a checkpoint in it, <c>step-N</c>.</param>
/// <param name="seconds">Seconds of <paramref name="clock"/> between two checkpoints; longer when a save costs
/// over <see cref="CheapSeconds"/>, so that saving stays under <see cref="Share"/> of the run.</param>
/// <param name="state">The state file's content before a step.</param>
/// <param name="keep">Whether checkpoints of other runs stay; else the folder is emptied first.</param>
/// <param name="played">Seconds of the case played before the checkpoint the run goes on from.</param>
/// <param name="cost">Real seconds, as <paramref name="clock"/> stands still while the world is saved.</param>
internal sealed class ScenarioCheckpoints : IDisposable {
  public const string World = "world.vcdbs";
  public const string State = "state.json";

  internal const int Newest = 3;

  /// <summary>Seconds of the case, of which one checkpoint stays.</summary>
  internal const double Span = 600;
  internal const double CheapSeconds = 2;
  internal const double Share = 0.03;

  private readonly string _folder;
  private readonly double _seconds;
  private readonly IWorldStore _store;
  private readonly Func<double> _clock;
  private readonly Func<double> _cost;
  private readonly Func<int, JObject> _state;
  private readonly Action<string> _output;
  private readonly double _start;
  private double _last;
  private double _interval;
  private int _written;
  private double _spent;
  private long _bytes;
  private string? _said;

  public ScenarioCheckpoints(
    string folder,
    double seconds,
    IWorldStore store,
    Func<double> clock,
    Func<double> cost,
    Func<int, JObject> state,
    Action<string> output,
    bool keep,
    double played = 0
  ) {
    _folder = folder;
    _seconds = _interval = seconds;
    _store = store;
    _clock = clock;
    _cost = cost;
    _state = state;
    _output = output;
    _last = clock();
    _start = _last - played;
    if (!keep && Directory.Exists(folder))
      Directory.Delete(folder, recursive: true);
  }

  /// <summary>Writes the checkpoint before <paramref name="step"/>, from 1, when one is due. One that cannot be
  /// written is logged once and tried again before the next step.</summary>
  public void Before(int step) {
    if (_clock() - _last < _interval)
      return;
    double began = _cost();
    try {
      JObject state = _state(step);
      state["second"] = Math.Round(_clock() - _start, 1);
      Write(step, state);
    } catch (Exception e) {
      string why =
        e is CheckpointRefusal
          ? $"{e.Message} cannot be written down"
          : ScenarioSteps.Describe(e);
      if (_said != why)
        _output(ScenarioOutput.NoCheckpoint(step, why));
      _said = why;
      return;
    }
    double took = _cost() - began;
    _said = null;
    _written++;
    _spent += took;
    _interval =
      took > CheapSeconds ? Math.Max(_seconds, took / Share) : _seconds;
    _last = _clock();
    _output(ScenarioOutput.Checkpoint(step, took, _bytes));
    Prune();
  }

  /// <summary>Logs how many checkpoints were written and what one cost; nothing when none was.</summary>
  public void Report() {
    if (_written > 0)
      _output(
        ScenarioOutput.Checkpoints(
          _written,
          _spent / _written,
          _bytes,
          _interval
        )
      );
  }

  private void Write(int step, JObject state) {
    string at = Path.Combine(_folder, $"step-{step}");
    string making = Path.Combine(_folder, $".step-{step}");
    if (Directory.Exists(making))
      Directory.Delete(making, recursive: true);
    Directory.CreateDirectory(making);
    string world = Path.Combine(making, World);
    _store.Save();
    _store.Copy(world);
    File.WriteAllText(
      Path.Combine(making, State),
      state.ToString(Formatting.Indented)
    );
    if (Directory.Exists(at))
      Directory.Delete(at, recursive: true);
    Directory.Move(making, at);
    _bytes = new FileInfo(Path.Combine(at, World)).Length;
  }

  private void Prune() {
    var newestFirst = Directory
      .GetDirectories(_folder, "step-*")
      .Select(at =>
        (
          At: at,
          State: ScenarioFrom.Parse(File.ReadAllText(Path.Combine(at, State)))
        )
      )
      .OrderByDescending(
        c => (string)c.State["written"]!,
        StringComparer.Ordinal
      )
      .ToList();
    var spans = new HashSet<double>();
    for (int i = 0; i < newestFirst.Count; i++)
      if (
        spans.Add(Math.Floor((double)newestFirst[i].State["second"]! / Span))
          is false
        && i >= Newest
      )
        Directory.Delete(newestFirst[i].At, recursive: true);
  }

  public void Dispose() => _store.Dispose();
}

/// <summary><see cref="IWorldStore"/> over the running server. The server's own autosave is off until
/// <see cref="Dispose"/>, since it would save the world in the middle of a step.</summary>
/// <remarks>Main thread only. The save is whole when the call returns, unlike <c>autosavenow</c>, which
/// writes the chunks while the world ticks on; and it leaves out the players.</remarks>
internal sealed class ServerWorldStore : IWorldStore {
  private const BindingFlags Hidden =
    BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
  private const int SuspendMilliseconds = 10000;

  private readonly ServerMain _server;
  private readonly long _autosave = MagicNum.ServerAutoSave;
  private readonly object _thread;
  private readonly object _saver;
  private readonly GameDatabase _database;
  private readonly object _savingLock;
  private readonly object _stream;

  /// <exception cref="MissingMemberException">The engine lacks a member the save needs.</exception>
  public ServerWorldStore(ServerMain server) {
    _server = server;
    _thread = Read(server, "chunkThread");
    _saver = Read(_thread, "loadsavegame");
    _database = (GameDatabase)Read(_thread, "gameDatabase");
    _savingLock = Read(_saver, "savingLock");
    _stream = _saver
      .GetType()
      .GetProperty("reusableStream", Hidden)!
      .GetValue(_saver)!;
    MagicNum.ServerAutoSave = 0;
  }

  public void Save() =>
    Suspended(() => {
      object game = Read(_server, "SaveGameData");
      // Its own save, which the event would start, writes the chunks later and on another thread.
      FieldInfo ignore = Field(_saver, "ignoreSave");
      ignore.SetValue(_saver, true);
      try {
        _server.EventManager.TriggerGameWorldBeingSaved();
      } finally {
        ignore.SetValue(_saver, false);
      }
      Field(_thread, "runOffThreadSaveNow").SetValue(_thread, false);
      Call(game, "WillSave", _stream);
      Call(_saver, "SaveAllDirtyMapRegions", _stream);
      Call(_saver, "SaveAllDirtyMapChunks", _stream);
      Call(_saver, "SaveAllDirtyLoadedChunks", false, _stream);
      Call(_saver, "SaveAllDirtyGeneratingChunks", _stream);
      Call(game, "UpdateLandClaims", _server.WorldMap.All);
      Call(_database, "StoreSaveGame", game, _stream);
    });

  public void Copy(string path) =>
    Suspended(() => _database.CreateBackup(Path.GetFullPath(path)));

  public void Dispose() => MagicNum.ServerAutoSave = _autosave;

  private void Suspended(Action act) {
    if (!_server.Suspend(true, SuspendMilliseconds))
      throw new InvalidOperationException("the server did not pause");
    try {
      lock (_savingLock)
        act();
    } finally {
      _server.Suspend(false);
    }
  }

  private static FieldInfo Field(object of, string name) =>
    of.GetType().GetField(name, Hidden)
    ?? throw new MissingMemberException(of.GetType().Name, name);

  private static object Read(object of, string name) =>
    Field(of, name).GetValue(of)!;

  private static void Call(object of, string name, params object[] args) =>
    (
      of.GetType()
        .GetMethods(Hidden)
        .FirstOrDefault(m =>
          m.Name == name
          && m.GetParameters().Length == args.Length
          && m.GetParameters()
            .Zip(args)
            .All(p => p.First.ParameterType.IsInstanceOfType(p.Second))
        )
      ?? throw new MissingMemberException(of.GetType().Name, name)
    ).Invoke(of, args);
}
