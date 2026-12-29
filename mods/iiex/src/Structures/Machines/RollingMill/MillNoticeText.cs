using System.Collections.Generic;
using ExpandedLib.Catalogues;
using ExpandedLib.Industry.Benches;
using Vintagestory.API.Common;
using Vintagestory.API.Config;

namespace IronIndustryExpanded.Structures.Machines.RollingMill;

/// <summary>The words of the rolling mill's notices and hover lines about where a piece stands.</summary>
/// <param name="world">The world that resolves item codes to names.</param>
/// <param name="lang">The language code to word them in; null for the language the running game is set to.</param>
internal sealed class MillNoticeText(IWorldAccessor world, string? lang) {
  private ProcessWords? _words;

  private string Say(string key, params object[] args) =>
    lang == null ? Lang.Get(key, args) : Lang.GetL(lang, key, args);

  private string? SayIf(string key, object[] args) =>
    lang == null ? Lang.GetIfExists(key, args)
    : Lang.AvailableLanguages.TryGetValue(lang, out ITranslationService? svc)
      ? svc.GetIfExists(key, args)
    : null;

  private ProcessWords Words =>
    _words ??= new ProcessWords(
      (key, args) => Say(key, args),
      NameOf,
      stack => stack.GetName(),
      SayIf
    );

  /// <summary>A product and its count in the words of <see cref="MillWords.Product"/>.</summary>
  public string Product(string code, int count) =>
    MillWords.Product(Words, code, count);

  /// <summary>The name of the item <paramref name="code"/> names; the code itself when it resolves to none.</summary>
  public string NameOf(string code) {
    var loc = new AssetLocation(code);
    if (world.GetItem(loc) is { } item)
      return new ItemStack(item).GetName();
    if (world.GetBlock(loc) is { } block)
      return new ItemStack(block).GetName();
    return code;
  }

  /// <summary>The line for a pass that claimed <paramref name="finishedName"/>.</summary>
  public string Finished(string finishedName) =>
    Say("iiex:rollingmill-notice-finished", finishedName);

  /// <summary>The feeds left to <paramref name="stop"/> and what it gives; the last stop of the fitted set when given
  /// <see cref="MillStops.Last"/>.</summary>
  public string Passes(MillStop stop) =>
    stop.Kind == MillStopKind.Shear
      ? Say(
        "iiex:rollingmill-notice-passesshear",
        stop.Feeds,
        Product(stop.Code, stop.Count)
      )
      : Say(
        "iiex:rollingmill-notice-passes",
        stop.Feeds,
        Product(stop.Code, stop.Count)
      );

  /// <summary>What the shear cuts from a piece at the gauge <paramref name="job"/> is declared for.</summary>
  public string AtShear(StrokeJob job) =>
    Say("iiex:rollingmill-notice-shear", Product(job.Output, job.Count));

  /// <summary>Where a piece stands after a pass: the shear's cut when it lies at a shear stop, then the feeds to the
  /// last stop. Each entry is one sentence without its full stop; empty when there is nothing to say.</summary>
  /// <param name="job">The shear's job for the piece where it lies, or null.</param>
  /// <param name="next">The last stop on the fitted set.</param>
  public IReadOnlyList<string> Standing(StrokeJob? job, MillStop next) {
    var parts = new List<string>();
    if (job != null)
      parts.Add(AtShear(job));
    if (next.Kind != MillStopKind.None)
      parts.Add(Passes(next));
    return parts;
  }

  /// <summary>The line for an item that enters the mill again as stock.</summary>
  /// <param name="itemName">The item fed.</param>
  /// <param name="next">What rolling it on leads to.</param>
  public string Refed(string itemName, MillStop next) =>
    Say("iiex:rollingmill-notice-refed", itemName, Passes(next));
}
