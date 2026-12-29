using System;
using System.Collections.Concurrent;
using ExpandedLib.Blocks;
using Vintagestory.API.Common;

namespace ExpandedLib.Structures;

/// <summary>How far a block stands built.</summary>
public enum StructureState {
  /// <summary>No stage is paid since the block was placed, or the entity cannot tell: it is null, has no
  /// block, its block is missing, it is a client's entity over air, or the construction its block declares is
  /// absent or uninitialised.</summary>
  Unbuilt,

  /// <summary>Stages are paid and at least one is left.</summary>
  Building,

  /// <summary>Every stage is paid, or the block declares no construction.</summary>
  Built,

  /// <summary>As <see cref="Built"/>, on a <see cref="BlockEntityMultiblockStructure"/> whose
  /// <see cref="BlockEntityMultiblockStructure.StructureComplete"/> is false.</summary>
  Incomplete,
}

/// <summary>What a block entity's <see cref="ExRightClickConstructable"/> says about how far it is built,
/// read once by <see cref="Of"/>.</summary>
/// <remarks>The default value reads unbuilt.</remarks>
public readonly struct StructureStanding {
  /// <summary>The object cache key under which a test world makes an unknown stage name throw.</summary>
  internal const string TestWorldKey = "exlib:testworld";

  private const string ConstructionBehaviour = "ExRightClickConstructable";

  private static readonly ConcurrentDictionary<string, byte> _logged = new();

  /// <summary>Forgets the unknown stage names already logged, so a new world names them again.</summary>
  internal static void ResetForWorld() => _logged.Clear();

  private readonly BlockEntity _entity;
  private readonly ExConstructionStage[]? _stages;

  // The construction Initialize has not yet given its stages; it already holds the saved stage.
  private readonly ExRightClickConstructable? _loaded;

  private StructureStanding(
    BlockEntity entity,
    ExConstructionStage[]? stages,
    bool built,
    int stageIndex
  ) {
    _entity = entity;
    _stages = stages;
    IsBuilt = built;
    StageIndex = stageIndex;
    State = !built
      ? stageIndex == 0
        ? StructureState.Unbuilt
        : StructureState.Building
      : entity is BlockEntityMultiblockStructure { StructureComplete: false }
        ? StructureState.Incomplete
        : StructureState.Built;
  }

  private StructureStanding(
    BlockEntity entity,
    ExRightClickConstructable loaded
  ) {
    _entity = entity;
    _loaded = loaded;
  }

  /// <summary>Whether every construction stage is paid; true for a block that declares no construction.
  /// The parts of a multiblock structure do not count.</summary>
  public bool IsBuilt { get; }

  /// <summary>The index of the last stage paid, 0 as placed. Also 0 with no initialised construction.</summary>
  public int StageIndex { get; }

  /// <summary>The standing as one value.</summary>
  public StructureState State { get; }

  /// <summary>Reads <paramref name="entity"/>'s standing.</summary>
  /// <param name="entity">The entity of the constructed block. Null, one whose block is missing and a client's
  /// one over air read unbuilt.</param>
  /// <returns>A snapshot: later payments do not change it.</returns>
  public static StructureStanding Of(BlockEntity? entity) {
    if (
      entity == null
      || entity.Block is { IsMissing: true }
      || entity.IsOverAir()
    )
      return default;
    if (entity.GetBehavior<ExRightClickConstructable>() is { } construction) {
      ExConstructionStage[] stages = construction.Construction.Stages;
      return stages.Length == 0
        ? new(entity, construction)
        : new(
          entity,
          stages,
          construction.IsComplete,
          construction.CurrentCompletedStage
        );
    }
    return
      entity.Block is not { } block
      || Array.Exists(
        block.BlockEntityBehaviors ?? [],
        b => b.Name == ConstructionBehaviour
      )
      ? default
      : new(entity, null, true, 0);
  }

  /// <summary>Whether the stage named <paramref name="stage"/> is paid. A finished structure has reached
  /// every stage. Answers from the saved stage before the construction is initialised, by the stages
  /// the block declares, while <see cref="IsBuilt"/> and <see cref="StageIndex"/> still read unbuilt.</summary>
  /// <param name="stage">A stage's <see cref="ExConstructionStage.Name"/>.</param>
  /// <returns>True for any name on a block that declares no construction; false for an entity that
  /// <see cref="Of"/> cannot tell by its block or that lacks the behaviour its block declares. For a name no
  /// stage has, <see cref="IsBuilt"/>.</returns>
  /// <exception cref="InvalidOperationException">No stage has the name and the entity stands in a test
  /// world. In play one warning is logged for each block and name.</exception>
  public bool Reached(string stage) {
    ExConstructionStage[]? stages =
      _loaded == null ? _stages : Declared(_entity.Block);
    if (stages == null)
      return IsBuilt;
    for (int i = 0; i < stages.Length; i++)
      if (stages[i].Name == stage)
        return (_loaded?.CurrentCompletedStage ?? StageIndex) >= i;

    string message =
      $"{_entity.Block?.Code} has no construction stage '{stage}'";
    if (_entity.Api?.ObjectCache?.ContainsKey(TestWorldKey) == true)
      throw new InvalidOperationException(message);
    if (_logged.TryAdd(message, 0))
      _entity.Api?.Logger.Warning("[exlib] {0}", message);
    return IsBuilt;
  }

  // Null when the block declares no stage.
  private static ExConstructionStage[]? Declared(Block? block) =>
    Array
      .Find(
        block?.BlockEntityBehaviors ?? [],
        b => b.Name == ConstructionBehaviour
      )
      ?.properties?["stages"].AsObject<ExConstructionStage[]>(null);
}
