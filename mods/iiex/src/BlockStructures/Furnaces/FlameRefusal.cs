using System.Linq;
using System.Runtime.CompilerServices;
using Vintagestory.API.Common;
using Vintagestory.API.Server;

namespace IronIndustryExpanded.BlockStructures.Furnaces;

/// <summary>What a flame held at a furnace is refused with, told to the player once a hold. A lit torch asks no
/// <c>IIgnitable</c> as its use starts, only at its steps, and the client starts a refused use again every 250 ms
/// while the button is down.</summary>
internal static class FlameRefusal {
  /// <summary>Milliseconds without a refusal after which the same one is told again.</summary>
  internal const long HoldGapMs = 1000;

  private sealed class Told {
    public string Text = "";
    public long AtMs;
  }

  private static readonly ConditionalWeakTable<EntityAgent, Told> _told = new();

  /// <summary>Sends the refusal to the player holding the flame, on the server only; nothing while the same one,
  /// arguments included, was given to that player within <see cref="HoldGapMs"/>, which each call extends.</summary>
  /// <param name="byEntity">The entity holding the flame; anything but a player is ignored.</param>
  /// <param name="code">The in-game error code; null sends nothing.</param>
  /// <param name="args">The arguments of the error's text.</param>
  internal static void Say(
    EntityAgent byEntity,
    string? code,
    params object[] args
  ) {
    if (
      code != null
      && byEntity.World.Side == EnumAppSide.Server
      && (byEntity as EntityPlayer)?.Player is IServerPlayer player
      && Mark(byEntity, code, args)
    )
      player.SendIngameError(code, null, args);
  }

  /// <summary>Counts <paramref name="code"/> as told, so the hold that brought it about does not hear it.</summary>
  /// <param name="byEntity">The entity holding the flame.</param>
  /// <param name="code">The in-game error code.</param>
  internal static void Skip(EntityAgent byEntity, string code) =>
    Mark(byEntity, code, []);

  private static bool Mark(EntityAgent byEntity, string code, object[] args) {
    string text = string.Join(' ', args.Prepend(code));
    long now = byEntity.World.ElapsedMilliseconds;
    bool known = _told.TryGetValue(byEntity, out Told? told);
    told ??= _told.GetOrCreateValue(byEntity);
    bool fresh = !known || told.Text != text || now - told.AtMs >= HoldGapMs;
    told.Text = text;
    told.AtMs = now;
    return fresh;
  }
}
