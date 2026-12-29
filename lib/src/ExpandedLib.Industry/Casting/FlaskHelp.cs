using System;
using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Client;
using Vintagestory.API.Common;

namespace ExpandedLib.Industry.Casting;

/// <summary>
/// The right-click lines of a sand flask block: one per action the flask would take now, each with the items
/// that do it. Holds the item lists it builds, so one instance belongs to one block class and its station.
/// </summary>
/// <param name="family">The lang keys before <c>-help-</c>, with their domain, such as <c>iiex:floorflask</c>.</param>
public sealed class FlaskHelp(string family) {
  private ItemStack[]? _sand;
  private (ItemStack Stack, MoldSpec Spec)[]? _patterns;

  /// <summary>A right-click line of the flask's lang family.</summary>
  /// <param name="verb">The lang key's last part, after <c>-help-</c>.</param>
  /// <param name="held">The items that do it; null for an empty hand.</param>
  public WorldInteraction Line(string verb, ItemStack[]? held) =>
    new() {
      ActionLangCode = $"{family}-help-{verb}",
      MouseButton = EnumMouseButton.Right,
      Itemstacks = held,
    };

  /// <summary>The station's moulding sands.</summary>
  public ItemStack[] Sand(IWorldAccessor world, CastingStationKind kind) =>
    _sand ??= [
      .. world
        .Collectibles.Where(c => kind.Matches(c.Code?.ToString()))
        .Select(c => new ItemStack(c)),
    ];

  /// <summary>The mold patterns the station takes.</summary>
  /// <param name="mould">Only patterns of this mould; null for either.</param>
  /// <param name="shape">Only patterns of this shape; null for any.</param>
  public ItemStack[] Patterns(
    IWorldAccessor world,
    CastingStationKind kind,
    MouldKind? mould = null,
    string? shape = null
  ) =>
    [
      .. (_patterns ??= PatternsOf(world, kind))
        .Where(p =>
          (mould == null || p.Spec.Mould == mould)
          && (shape == null || p.Spec.Shape == shape)
        )
        .Select(p => p.Stack),
    ];

  private static (ItemStack, MoldSpec)[] PatternsOf(
    IWorldAccessor world,
    CastingStationKind kind
  ) =>
    [
      .. world
        .Collectibles.Where(c => CastingPatterns.IsPattern(c))
        .Select(c => new ItemStack(c))
        .Select(p => (Stack: p, Spec: CastingWork.For(p.Collectible, kind)))
        .Where(p => p.Spec != null)
        .Select(p => (p.Stack, p.Spec!)),
    ];

  /// <summary>The line that sets the dry core a bedded piece waits for; null while none waits.</summary>
  public WorldInteraction? Core(
    IWorldAccessor world,
    BlockEntitySandStation cell
  ) =>
    cell.CoreWanted is { } code
    && world.GetItem(new AssetLocation(code)) is { } core
      ? Line("core", [new ItemStack(core)])
      : null;

  /// <summary>The lines of a flask whose only verbs are ramming, imprinting or pressing, setting a core and
  /// shaking out: the small and the floor flask.</summary>
  /// <param name="cell">The flask's block entity.</param>
  /// <returns>The lines the next click could do, in the order ram, imprint or press, core, shake out; empty when the flask has no station.</returns>
  public WorldInteraction[] Drag(
    IWorldAccessor world,
    BlockEntitySandStation cell
  ) {
    if (cell.Kind is not { } kind)
      return [];
    var help = new List<WorldInteraction>();
    if (cell.ActionFor(true, false) == SandStationAction.RamSand)
      help.Add(Line("ram", Sand(world, kind)));

    SandStationAction withPattern = cell.ActionFor(false, true);
    if (withPattern == SandStationAction.Imprint)
      help.Add(Line("imprint", Patterns(world, kind)));
    if (
      withPattern == SandStationAction.Press
      && cell.Spec is { } spec
      && cell.Pressed < spec.Pieces
    )
      help.Add(Line("press", Patterns(world, kind, shape: spec.Shape)));

    if (Core(world, cell) is { } core)
      help.Add(core);

    if (cell.ActionFor(false, false) == SandStationAction.Harvest)
      help.Add(Line("shakeout", null));
    return [.. help];
  }
}
