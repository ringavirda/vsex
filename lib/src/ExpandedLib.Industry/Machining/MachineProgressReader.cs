using System;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using ExpandedLib.Catalogues;
using Vintagestory.API.Common;
using Vintagestory.API.Config;

namespace ExpandedLib.Industry.Machining;

/// <summary>Reads how far a piece taken out of a machine tool part cut had come, from the attributes
/// <see cref="BlockEntityMachineTool.TakeWork"/> leaves on it.</summary>
/// <param name="world">Resolves the jobs' stacks.</param>
/// <param name="jobs">The jobs read; <see cref="JobRegistry.Shared"/> when null.</param>
public sealed class MachineProgressReader(
  IWorldAccessor world,
  JobRegistry? jobs = null
) : IProgressReader {
  private JobRegistry Jobs => jobs ?? JobRegistry.Shared;

  /// <inheritdoc />
  public bool Claims(CollectibleObject collectible) {
    if (collectible.Code is null)
      return false;
    var piece = new ItemStack(collectible);
    return MachiningProgress.AllJobs(Jobs, world).Any(j => Takes(j.Job, piece));
  }

  // Claims runs from AssetsFinalize, where a collectible has no api yet and the game's exact match reads it.
  private static bool Takes(ResolvedJob job, ItemStack piece) =>
    job.Piece.MatchingType == EnumRecipeMatchType.Exact
      ? job.Piece.ResolvedItemStack?.Collectible.Code == piece.Collectible.Code
      : job.Takes(piece);

  /// <inheritdoc />
  public bool TryRead(
    ItemStack stack,
    [NotNullWhen(true)] out ProgressState? state
  ) {
    state = null;
    float within = WorkProgress.Within(stack.Attributes);
    if (
      within <= 0f
      || stack.Collectible.Code?.ToString() is not { } code
      || MachiningProgress.JobOf(stack, Jobs, world) is not { } on
      || MachiningProgress.KindOf(Jobs, on.Job.Job.Machine) is not { } kind
      || kind.StepOf(on.Cut.Step) is not { } kindStep
      || MachiningJobs.Resolved(
        on.Cut,
        code,
        world,
        CuttingMaterialRegistry.Shared
      )
        is not { } job
    )
      return false;
    string step = on.Cut.Step;
    string stepName = Lang.GetIfExists("exlib:machine-step-" + step) ?? step;
    string next = Lang.Get(ExlibLang.MachineProgressResume, stepName);
    if (job.Strokes is int strokes) {
      int done = Math.Min((int)within, strokes);
      int total = strokes;
      string unit = ExlibLang.ProgressUnitStrokes;
      if (job.Teeth is int teeth) {
        done = (int)((long)done * teeth / strokes);
        total = teeth;
        unit = ExlibLang.ProgressUnitTeeth;
      }
      state = new ProgressState(job.Output, done, total, unit, next);
      return true;
    }
    float energy = MachineCut.GameEnergy(
      job,
      kindStep,
      CuttingMaterialRegistry.Shared
    );
    if (energy <= 0f)
      return false;
    state = new ProgressState(
      job.Output,
      Math.Clamp((int)MathF.Round(within / energy * 100f), 0, 100),
      100,
      ExlibLang.ProgressUnitPercent,
      next
    );
    return true;
  }
}
