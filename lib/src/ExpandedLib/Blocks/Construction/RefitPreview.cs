using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Assembling;
using ExpandedLib.Helpers;
using ExpandedLib.Structures;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace ExpandedLib.Blocks;

/// <summary>What a held refit diagram shows on the machine aimed at: the parts the refit adds, washed pale, and
/// its cells tinted.</summary>
internal static class RefitPreview {
  /// <summary>Readies the preview of every diagram a loaded refit names. Client only, once a world, after the
  /// blocks and items are loaded.</summary>
  internal static void Attach(ICoreClientAPI capi) {
    foreach (string code in RefitCatalogue.Of(capi).Keys)
      if (capi.World.GetItem(new AssetLocation(code)) is { } diagram)
        Attach(capi, diagram);
  }

  private static void Attach(ICoreClientAPI capi, Item diagram) {
    AimedPlacement.Preview(
      diagram,
      capi,
      (player, aimed) =>
        At(capi.World, diagram, aimed.Position) is { } at
        && at.Machine.RefitMesh(capi, at.Refit) is { } mesh
          ? new AimedPlacement(
            at.Machine.Block,
            at.Machine.Pos,
            Refusal(at.Machine, at.Refit, player),
            mesh
          ) {
            Fitted = true,
          }
          : null
    );
    var cells = new ExCoursePreview(capi, "exlib:refit-" + diagram.Code);
    capi.Event.RegisterGameTickListener(
      _ => {
        if (
          capi.World.Player is { } player
          && ReferenceEquals(
            player.InventoryManager?.ActiveHotbarSlot?.Itemstack?.Collectible,
            diagram
          )
        )
          cells.Drive(
            player,
            diagram,
            player.CurrentBlockSelection,
            aimed =>
              At(capi.World, diagram, aimed.Position) is { } at
                ? Cells(at.Machine, at.Refit)
                : ([], [])
          );
      },
      50
    );
  }

  /// <summary>The machine at <paramref name="aimed"/>, one of its filler cells included, with the refit
  /// <paramref name="diagram"/> would show on it; null when it would show none.</summary>
  internal static (ExRightClickConstructable Machine, ExRefit Refit)? At(
    IWorldAccessor world,
    CollectibleObject diagram,
    BlockPos aimed
  ) =>
    world
      .BlockAccessor.GetBlockEntity(
        HandFitAim.PrincipalOf(world.BlockAccessor, aimed)
      )
      ?.GetBehavior<ExRightClickConstructable>()
      is { } machine
    && machine.RefitOfDiagram(diagram) is { } refit
    && machine.ShowsRefit(refit)
      ? (machine, refit)
      : null;

  /// <summary>The code that turns the parts red: the refusal of the mark, or on a marked machine the cells
  /// taken since; null for none.</summary>
  internal static string? Refusal(
    ExRightClickConstructable machine,
    ExRefit refit,
    IPlayer player
  ) =>
    machine.RefitStateOf(refit.Name) != ExRefitState.Marked
      ? machine.RefitRefusal(refit.Name, player).Code
    : Cells(machine, refit).Taken.Count > 0 ? "exlib-refit-room"
    : null;

  /// <summary>The cells <paramref name="refit"/> adds, in world coordinates, apart by whether something stands
  /// in them.</summary>
  internal static (
    IReadOnlyList<BlockPos> Free,
    IReadOnlyList<BlockPos> Taken
  ) Cells(ExRightClickConstructable machine, ExRefit refit) {
    List<FillerCell> cells = machine.RefitAdds(refit.Name);
    if (cells.Count == 0)
      return ([], []);
    List<BlockPos> taken = StructureFillers.RefusingCells(
      machine.Api.World,
      cells
    );
    return ([.. cells.Select(c => c.Pos).Except(taken)], taken);
  }
}
