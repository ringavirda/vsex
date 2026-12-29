using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace ExpandedLib.Blocks;

/// <summary>
/// Sends a click on a principal to the handler of the control it hit. A control's handler works only on that
/// control's box; the body takes machine-wide verbs only.
/// </summary>
/// <remarks>
/// Built once per principal block and given to <see cref="ClickPipeline.Controls"/>, or called through
/// <see cref="Route"/> from the block's click methods.
/// </remarks>
public sealed class ControlRouter {
  private sealed record Entry(
    string Id,
    System.Func<ItemStack?, bool>? Held,
    System.Func<StructureClick, ClickAnswer> Handler
  );

  private readonly List<Entry> _entries = [];
  private System.Func<StructureClick, ClickAnswer>? _body;

  /// <summary>Registers <paramref name="handler"/> for the control <paramref name="id"/>, taking any held item.
  /// </summary>
  /// <returns>This router.</returns>
  public ControlRouter Verb(
    string id,
    System.Func<StructureClick, ClickAnswer> handler
  ) => Verb(id, null, handler);

  /// <summary>Registers <paramref name="handler"/> for the control <paramref name="id"/> when the held item
  /// satisfies <paramref name="held"/>. The handlers of one id are asked in registration order.</summary>
  /// <param name="id">The control id.</param>
  /// <param name="held">Takes the active slot's stack, null for an empty hand; null takes any held item.</param>
  /// <param name="handler">Answers the click; its <see cref="StructureClick.Id"/> is <paramref name="id"/>.
  /// <see cref="ClickAnswer.Pass"/> ends the routing: no later handler and no body is asked.</param>
  /// <returns>This router.</returns>
  public ControlRouter Verb(
    string id,
    System.Func<ItemStack?, bool>? held,
    System.Func<StructureClick, ClickAnswer> handler
  ) {
    _entries.Add(new Entry(id, held, handler));
    return this;
  }

  /// <summary>Sets the handler of a click that hit no control, or a box no handler is registered for:
  /// machine-wide verbs only. It replaces an earlier one.</summary>
  /// <param name="handler">Answers the click; its <see cref="StructureClick.Id"/> is null.</param>
  /// <returns>This router.</returns>
  public ControlRouter Body(System.Func<StructureClick, ClickAnswer> handler) {
    _body = handler;
    return this;
  }

  /// <summary>
  /// Routes a click to the first handler that matches it: the hit id's, then each alsoIds id's, in registration
  /// order, among handlers whose held predicate accepts the held item.
  /// </summary>
  /// <remarks>
  /// A hit on no control, or on an id whose state is Hidden, goes to the body handler; a control none of whose
  /// handlers takes the held item returns false. Ends the player's <see cref="ControlPress"/> first. A
  /// <see cref="ClickAnswer.Refused"/> sends its line from the server.
  /// </remarks>
  /// <param name="world">The world of the click.</param>
  /// <param name="player">The clicking player.</param>
  /// <param name="principalSel">The selection at the principal's cell, as the filler forwards it.</param>
  /// <param name="clickedCell">The footprint cell clicked, or null for the principal's own cell.</param>
  /// <returns>True when a handler took or refused the click, which on the server and on a control latches the
  /// hold on its box id for <see cref="ControlHold"/>; false lets the machine-wide verbs and construction run,
  /// also for a moving control hit over <see cref="ControlHold.ClickToleranceVoxels"/> off its box.</returns>
  public bool Route(
    IWorldAccessor world,
    IPlayer player,
    BlockSelection principalSel,
    BlockPos? clickedCell
  ) {
    EntityControls? keys = player.Entity?.Controls;
    var click = new StructureClick(
      world,
      player,
      principalSel,
      clickedCell ?? principalSel.Position,
      null,
      player.InventoryManager?.ActiveHotbarSlot?.Itemstack,
      keys?.ShiftKey == true,
      keys?.CtrlKey == true
    );
    ClickAnswer answer = Answer(click);
    answer.Tell(world, player);
    return answer.Handled;
  }

  // Route without sending a refusal's line.
  internal ClickAnswer Answer(StructureClick click) {
    ControlPress.End(click.Player);
    BlockSelection principalSel = click.PrincipalSelection;
    IBlockAccessor accessor = click.World.BlockAccessor;
    ControlHit hit = ControlHit.Of(
      accessor.GetBlock(principalSel.Position),
      accessor.GetBlockEntity(principalSel.Position),
      principalSel
    );
    if (
      hit.Id != null
      && !ControlHold.Admits(
        accessor.GetBlock(principalSel.Position),
        accessor.GetBlockEntity(principalSel.Position),
        principalSel,
        click.ClickedCell
      )
    )
      return ClickAnswer.Pass;
    if (GoesToBody(hit.Ids))
      return _body?.Invoke(click) ?? ClickAnswer.Pass;
    foreach (string id in hit.Ids)
      foreach (Entry entry in _entries)
        if (entry.Id == id && (entry.Held?.Invoke(click.Held) ?? true)) {
          ClickAnswer answer = entry.Handler(click with { Id = id });
          if (answer.Handled)
            ControlHold.Latch(
              click.World,
              click.Player,
              principalSel,
              click.ClickedCell,
              hit.Id!
            );
          return answer;
        }
    return ClickAnswer.Pass;
  }

  internal bool HasBody => _body != null;

  internal bool Answers(IReadOnlyList<string> ids) =>
    ids.Any(id => _entries.Any(e => e.Id == id));

  // Whether a hit on a box of these ids is routed to the body; empty ids are a body hit.
  internal bool GoesToBody(IReadOnlyList<string> ids) => !Answers(ids);
}
