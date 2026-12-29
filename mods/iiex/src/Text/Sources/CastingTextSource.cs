using System.Collections.Generic;
using ExpandedLib.Catalogues;
using ExpandedLib.Industry.Casting;
using Vintagestory.API.Common;

namespace IronIndustryExpanded.Text.Sources;

/// <summary>
/// The moulds of the casting stations: one edge per flask a casting job presses a pattern at, from the pattern
/// to the casting it moulds, in the order of <see cref="CastingWork.SpecsOf"/>. Only the first has process text, so the handbook list and the
/// wiki export name one flask; the tooltip prints every flask.
/// </summary>
public sealed class CastingTextSource : IProcessTextSource {
  /// <summary>The source's <see cref="Id"/>.</summary>
  public const string SourceId = "iiex:castings";

  /// <inheritdoc />
  public string Id => SourceId;

  /// <summary>The lang key of the flask a station entry is worked in.</summary>
  /// <param name="size">The station's <see cref="MoldSpec.Station"/> code.</param>
  /// <param name="closed">Whether the mould of a long flask is closed under the cope.</param>
  /// <returns>The key, or null for a size no flask has.</returns>
  public static string? FlaskKey(string? size, bool closed) =>
    size switch {
      "iiex:smallflask" => IiexLang.ProcesstextFlaskSmall,
      "iiex:floorflask" => IiexLang.ProcesstextFlaskFloor,
      "iiex:pitflask" => IiexLang.ProcesstextFlaskPit,
      "iiex:longflask" when closed => IiexLang.ProcesstextFlaskLongclosed,
      "iiex:longflask" => IiexLang.ProcesstextFlaskLongopen,
      _ => null,
    };

  /// <summary>The lang key of the action of moulding in a flask.</summary>
  /// <param name="size">The station's <see cref="MoldSpec.Station"/> code.</param>
  /// <param name="closed">Whether the mould of a long flask is closed under the cope.</param>
  /// <returns>The key, or null for a size no flask has.</returns>
  public static string? ActionKey(string? size, bool closed) =>
    size switch {
      "iiex:smallflask" => IiexLang.ProcesstextActionMouldSmall,
      "iiex:floorflask" => IiexLang.ProcesstextActionMouldFloor,
      "iiex:pitflask" => IiexLang.ProcesstextActionMouldPit,
      "iiex:longflask" when closed => IiexLang.ProcesstextActionMouldLongclosed,
      "iiex:longflask" => IiexLang.ProcesstextActionMouldLongopen,
      _ => null,
    };

  /// <inheritdoc />
  public IEnumerable<ProcessEdge> Edges(IWorldAccessor world) {
    foreach (CollectibleObject collectible in world.Collectibles) {
      IReadOnlyList<MoldSpec> specs = CastingWork.SpecsOf(collectible);
      if (specs.Count == 0)
        continue;
      var pieces = new Dictionary<string, int>();
      var actions = new Dictionary<string, string>();
      var order = new List<string>();
      foreach (MoldSpec spec in specs) {
        bool closed = spec.Mould == MouldKind.Closed;
        if (
          FlaskKey(spec.Station, closed) is { } key
          && pieces.TryAdd(key, spec.Pieces)
        ) {
          order.Add(key);
          actions[key] = ActionKey(spec.Station, closed)!;
        }
      }
      foreach (string key in order)
        yield return new ProcessEdge(
          collectible.Code.ToString(),
          1,
          specs[0].Output.Code.ToString(),
          pieces[key],
          SourceId,
          key == order[0] ? IiexLang.ProcesstextMoulded : "",
          null,
          false,
          [new ProcessDetail(key)],
          Action: actions[key],
          FullName: true
        );
    }
  }
}
