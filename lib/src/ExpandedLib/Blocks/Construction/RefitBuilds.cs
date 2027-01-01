using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Structures;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;

namespace ExpandedLib.Blocks;

/// <summary>One refit of a standing machine and how far it is built.</summary>
internal sealed class RefitBuild(ExRefit refit) {
  internal readonly ExRefit Refit = refit;

  /// <summary>The refit's own payments; stage 0 stands for the mark and takes and draws nothing.</summary>
  internal readonly ExRightClickConstruction Construction = new();

  internal bool Marked;

  internal ExRefitState State =>
    !Marked ? ExRefitState.None
    : Construction.CurrentCompletedStage == 0 ? ExRefitState.Marked
    : Construction.CurrentCompletedStage < Refit.Stages.Length
      ? ExRefitState.Begun
    : ExRefitState.Complete;

  internal bool Open => State is ExRefitState.Marked or ExRefitState.Begun;

  internal ExConstructionStage Next =>
    Refit.Stages[Construction.CurrentCompletedStage];

  /// <summary>The last stage paid; one must be.</summary>
  internal ExConstructionStage Last =>
    Refit.Stages[Construction.CurrentCompletedStage - 1];

  internal IEnumerable<ExConstructionStage> Built =>
    Refit.Stages.Take(Construction.CurrentCompletedStage);
}

/// <summary>The refits of one machine and their entries under <c>refits</c> in its save.</summary>
internal sealed class RefitBuilds {
  private const string Key = "refits";

  private readonly HashSet<string> _logged = [];
  private bool _bound;
  private string _owner = "";
  private ICoreAPI? _api;

  // Every entry until the refits are bound, then those no refit has.
  private ITreeAttribute _kept = new TreeAttribute();

  internal RefitBuild[] All { get; private set; } = [];

  /// <summary>The refit marked or begun, at most one; null for none.</summary>
  internal RefitBuild? Open => All.FirstOrDefault(b => b.Open);

  internal bool Begun => All.Any(b => b.State == ExRefitState.Begun);

  /// <summary><paramref name="baseStage"/> with the paid stages of every refit, as <see cref="StagePoint"/>
  /// reads them.</summary>
  internal int KeyOver(int baseStage) {
    int key = baseStage;
    for (int i = 0; i < All.Length; i++)
      key = StagePoint.With(key, i, All[i].Construction.CurrentCompletedStage);
    return key;
  }

  internal RefitBuild Of(string name) =>
    All.FirstOrDefault(b => b.Refit.Name == name)
    ?? throw new ArgumentException(
      $"{_owner} has no refit '{name}'.",
      nameof(name)
    );

  /// <summary>The state of the refit <paramref name="name"/>; None for any name until the refits are
  /// bound.</summary>
  internal ExRefitState StateOf(string name) =>
    _bound ? Of(name).State : ExRefitState.None;

  internal void Bind(
    ExRefit[] refits,
    ICoreAPI api,
    Func<Vec3d> positionForSound,
    string owner
  ) {
    ExRefit.Check(refits, owner);
    _api = api;
    _owner = owner;
    All = [.. refits.Select(r => new RefitBuild(r))];
    foreach (RefitBuild build in All)
      build.Construction.LateInit(
        [new ExConstructionStage(), .. build.Refit.Stages],
        api,
        positionForSound,
        $"{owner} refit {build.Refit.Name}"
      );
    _bound = true;
    Share();
  }

  internal void Read(ITreeAttribute tree) {
    _kept = tree.GetTreeAttribute(Key)?.Clone() ?? new TreeAttribute();
    if (_bound)
      Share();
  }

  internal void Write(ITreeAttribute tree) {
    ITreeAttribute entries = _kept.Clone();
    foreach (RefitBuild build in All)
      if (build.Marked)
        build.Construction.ToTreeAttributes(
          entries.GetOrAddTreeAttribute(build.Refit.Name)
        );
    if (entries.Count > 0)
      tree[Key] = entries;
  }

  private void Share() {
    foreach (RefitBuild build in All) {
      ITreeAttribute? entry = _kept.GetTreeAttribute(build.Refit.Name);
      build.Marked = entry != null;
      build.Construction.FromTreeAttributes(entry ?? new TreeAttribute());
      _kept.RemoveAttribute(build.Refit.Name);
    }
    foreach ((string name, _) in _kept)
      if (_logged.Add(name))
        _api?.Logger.Warning(
          $"{_owner}: no refit '{name}' is known, its saved entry is kept."
        );
  }
}
