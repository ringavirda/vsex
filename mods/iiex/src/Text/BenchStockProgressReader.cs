using System.Diagnostics.CodeAnalysis;
using System.Linq;
using ExpandedLib;
using ExpandedLib.Catalogues;
using IronIndustryExpanded.BlockStructures.Forming;
using IronIndustryExpanded.BlockStructures.Forming.BlockEntities;
using IronIndustryExpanded.BlockStructures.Forming.Items;
using Vintagestory.API.Common;
using Vintagestory.API.Config;

namespace IronIndustryExpanded.Text;

/// <summary>Reads the strokes a fastener bench has worked on a stock piece it gave back.</summary>
/// <param name="jobs">The catalogue that holds the bench jobs; <see cref="JobRegistry.Shared"/> when null.</param>
/// <param name="say">Translates a full lang key with its arguments; <see cref="Lang.Get(string, object[])"/> when null.</param>
public sealed class BenchStockProgressReader(
  JobRegistry? jobs = null,
  System.Func<string, object[], string>? say = null
) : IProgressReader {
  private readonly JobRegistry _jobs = jobs ?? JobRegistry.Shared;

  private readonly System.Func<string, object[], string> _say =
    say ?? ((key, args) => Lang.Get(key, args));

  /// <inheritdoc />
  public bool Claims(CollectibleObject collectible) =>
    collectible is ItemBenchStock or ItemStockPiece;

  /// <inheritdoc />
  public bool TryRead(
    ItemStack stack,
    [NotNullWhen(true)] out ProgressState? state
  ) {
    state = null;
    int done =
      stack.Attributes?.GetInt(BlockEntityFastenerBench.StrokesDoneKey) ?? 0;
    string code = stack.Collectible.Code.ToString();
    if (
      done <= 0
      || BenchDieItemDefinitions
        .BenchJobs(_jobs)
        .FirstOrDefault(j => j.Matches(code, null, null))
        is not { } job
      || _jobs.Machine(job.Job.Machine) is not { } machine
    )
      return false;
    state = new ProgressState(
      job.Output,
      done,
      job.Strokes,
      ExlibLang.ProgressUnitStrokes,
      _say(IiexLang.ProcesstextLoad, [_say(machine.Name, [])])
    );
    return true;
  }
}
