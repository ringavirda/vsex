using System.Diagnostics.CodeAnalysis;
using ExpandedLib.Catalogues;
using ExpandedLib.Industry.Benches;
using IronIndustryExpanded.Structures.Machines.RollingMill;
using IronIndustryExpanded.Structures.Machines.Shear;
using IronIndustryExpanded.Structures.Machines.Stock;
using Vintagestory.API.Common;

namespace IronIndustryExpanded.Text.Progress;

/// <summary>Reads the cuts the shear has taken off a stock piece it gave back.</summary>
/// <param name="world">The world that resolves names.</param>
/// <param name="jobs">The jobs read; <see cref="JobRegistry.Shared"/> when null.</param>
/// <param name="words">The words to print in, asked at each read; <see cref="ProcessWords.Of"/> of the world when null.</param>
public sealed class ShearProgressReader(
  IWorldAccessor world,
  JobRegistry? jobs = null,
  System.Func<ProcessWords>? words = null
) : IProgressReader {
  /// <inheritdoc />
  public bool Claims(CollectibleObject collectible) =>
    collectible is ItemStockPiece;

  /// <inheritdoc />
  public bool TryRead(
    ItemStack stack,
    [NotNullWhen(true)] out ProgressState? state
  ) {
    state = null;
    if (
      WorkPiece.FromStack(stack) is not { Cropped: > 0 } piece
      || StrokeJobs.For(
        jobs ?? JobRegistry.Shared,
        BlockEntityShear.MachineKey,
        null,
        stack.Collectible.Code.ToString(),
        piece.Thickness,
        piece.Family
      )
        is not { Stage: not null } job
      || piece.IsSpent(job.Count)
    )
      return false;
    ProcessWords say = words?.Invoke() ?? ProcessWords.Of(world);
    state = new ProgressState(
      job.Output,
      piece.Cropped,
      piece.Cropped + piece.CutsLeft(job.Count),
      IiexLang.ProgressUnitCuts,
      "",
      null,
      [
        say.Say(
          IiexLang.ProcesstextCutleft,
          [
            piece.Cropped,
            piece.Cropped + piece.CutsLeft(job.Count),
            MillWords.Product(say, job.Output, piece.CropsLeft(job.Count)),
          ]
        ),
      ]
    );
    return true;
  }
}
