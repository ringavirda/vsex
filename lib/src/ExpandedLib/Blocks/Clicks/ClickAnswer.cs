using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.Server;

namespace ExpandedLib.Blocks;

/// <summary>What a click handler answers: <see cref="Pass"/>, <see cref="Taken"/> or <see cref="Refused"/>. The
/// default value is <see cref="Pass"/>.</summary>
/// <remarks>A handler gives the same answer on the client and the server: a click the client passes on is never
/// sent to the server.</remarks>
public readonly struct ClickAnswer {
  private readonly object[]? _args;

  private ClickAnswer(bool handled, string? code, object[]? args) {
    Handled = handled;
    Code = code;
    _args = args;
  }

  /// <summary>The click is not the handler's; the next one is asked, and the held item last.</summary>
  public static ClickAnswer Pass => default;

  /// <summary>The click is done: nothing else is asked and no line is shown.</summary>
  public static ClickAnswer Taken { get; } = new(true, null, null);

  /// <summary>The click is swallowed and the player is told why.</summary>
  /// <param name="code">The error code, resolved by the game as <c>ingameerror-{code}</c>; sent as
  /// given.</param>
  /// <param name="args">The arguments of the line's placeholders; an <see cref="ExRefit"/> is sent as its name
  /// in the player's language, a <see cref="Block"/> array as their names.</param>
  public static ClickAnswer Refused(string code, params object[] args) =>
    new(true, code, args);

  /// <summary>Whether the click ends here: true for <see cref="Taken"/> and <see cref="Refused"/>.</summary>
  public bool Handled { get; }

  /// <summary>The refusal's error code; null unless the answer is <see cref="Refused"/>.</summary>
  public string? Code { get; }

  /// <summary>The refusal's arguments; empty unless <see cref="Refused"/> was given some.</summary>
  public object[] Args => _args ?? [];

  // Sends a refusal's line, from the server only.
  internal void Tell(IWorldAccessor world, IPlayer player) {
    if (
      Code is { } code
      && world.Side == EnumAppSide.Server
      && player is IServerPlayer server
    )
      server.SendIngameError(
        code,
        null,
        [
          .. Args.Select(a =>
            a is ExRefit refit ? Lang.GetL(server.LanguageCode, refit.NameKey)
            : a is Block[] machines
              ? RefitCatalogue.Names(machines, server.LanguageCode)
            : a
          ),
        ]
      );
  }
}
