using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using ExpandedLib.Blocks;
using Vintagestory.API.Common;

namespace ExpandedLib.Testing;

/// <summary>Rules on how a mod's machines take a right click: who answers it, which held rules come
/// before construction, and whether the two sides of the game agree.</summary>
internal static class ClickLaw {
  private const BindingFlags Own =
    BindingFlags.Instance
    | BindingFlags.Public
    | BindingFlags.NonPublic
    | BindingFlags.DeclaredOnly;

  private static readonly Regex Before = new(
    """\.Before\(\s*(?:"(?<name>[^"]*)"|(?<other>[^,)]*))"""
  );

  private static readonly Regex Start = new(
    """override\s+bool\s+OnBlockInteractStart\s*\((?![^)]*\bEnumHandling\b)[^)]*\)(?!\s*=>\s*_?[Cc]licks\s*\.Run\(\s*world,\s*byPlayer,\s*blockSel,\s*null\s*\)\s*;)"""
  );

  private static readonly Regex Answered = new(
    @"\| client (?<client>[^|]*?) \| server (?<server>[^|]*?) \| hand .*?\| held (?<held>[^|]*?)(?: \||$)"
  );

  /// <summary>The blocks of <paramref name="types"/> that declare a click answer of their own,
  /// <c>OnBlockInteractStart</c> or <c>OnFillerInteractStart</c>, and are no
  /// <c>IClickPipelineHost</c>: their type names, in ordinal order.</summary>
  public static List<string> Unhosted(IEnumerable<Type> types) =>
    [
      .. types
        .Where(t =>
          typeof(Block).IsAssignableFrom(t)
          && t.GetInterfaces().All(i => i.Name != "IClickPipelineHost")
          && t.GetMethods(Own)
            .Any(m =>
              m.Name.EndsWith("OnBlockInteractStart", StringComparison.Ordinal)
              || m.Name.EndsWith(
                "OnFillerInteractStart",
                StringComparison.Ordinal
              )
            )
        )
        .Select(t => t.Name)
        .Order(StringComparer.Ordinal),
    ];

  /// <summary>The blocks of <paramref name="types"/> that declare <c>OnBlockInteractStep</c>,
  /// <c>OnBlockInteractStop</c> or <c>OnBlockInteractCancel</c>: their type names, in ordinal
  /// order.</summary>
  public static List<string> Holding(IEnumerable<Type> types) =>
    [
      .. types
        .Where(t =>
          typeof(Block).IsAssignableFrom(t)
          && t.GetMethods(Own)
            .Any(m =>
              m.Name
                is "OnBlockInteractStep"
                  or "OnBlockInteractStop"
                  or "OnBlockInteractCancel"
            )
        )
        .Select(t => t.Name)
        .Order(StringComparer.Ordinal),
    ];

  /// <summary><paramref name="file"/> alone when <paramref name="source"/> overrides a block's
  /// <c>OnBlockInteractStart</c> with anything but the expression body
  /// <c>Clicks.Run(world, byPlayer, blockSel, null)</c>, the field spelt <c>Clicks</c>,
  /// <c>clicks</c> or <c>_clicks</c>; else empty. A block behaviour's override, which takes an
  /// <c>EnumHandling</c>, is not one.</summary>
  public static List<string> OwnStarts(string file, string source) =>
    Start.IsMatch(source) ? [file] : [];

  /// <summary>The <c>Before</c> registrations of one source file whose name is not one of
  /// <paramref name="names"/>, one line each. A name that is no string literal is a finding.</summary>
  public static List<string> StrayBefore(
    string file,
    string source,
    IReadOnlySet<string> names
  ) =>
    [
      .. Before
        .Matches(source)
        .Where(m =>
          !m.Groups["name"].Success || !names.Contains(m.Groups["name"].Value)
        )
        .Select(m =>
          $"{file}: Before({(m.Groups["name"].Success ? m.Groups["name"].Value : m.Groups["other"].Value.Trim())})"
        ),
    ];

  /// <summary>The controls of one machine whose click is lost: nothing answers the box and it is not routed to the
  /// body, each as <c>machine id</c>. A part's box is a body hit and is not asked.</summary>
  /// <param name="machine">The name the findings carry.</param>
  /// <param name="controls">The machine's control table.</param>
  /// <param name="answers">Whether a handler is registered for any of a box's ids.</param>
  /// <param name="goesToBody">Whether a click on a box of these ids reaches the body.</param>
  public static List<string> LostControls(
    string machine,
    IEnumerable<BlockControl> controls,
    System.Func<IReadOnlyList<string>, bool> answers,
    System.Func<IReadOnlyList<string>, bool> goesToBody
  ) =>
    [
      .. controls
        .Where(c => c.Kind != BlockControls.PartKind)
        .Where(c =>
        {
          string[] ids = [c.Id, .. c.AlsoIds];
          return !answers(ids) && !goesToBody(ids);
        })
        .Select(c => $"{machine} {c.Id}"),
    ];

  /// <summary>The rows of one machine's click dump on which the two sides disagree, each as
  /// <c>machine, rule: row</c>. The rules are <c>line unsent</c>, where the server has a refusal line
  /// while the client passes the click and no held item takes it, so the line reaches nobody, and
  /// <c>swallowed</c>, where the client takes a click the server passes, so neither the block nor the
  /// held item acts on it. A row that records no answer is skipped.</summary>
  public static List<string> Disagreements(
    string machine,
    IEnumerable<string> rows
  ) {
    var found = new List<string>();
    foreach (string row in rows) {
      Match match = Answered.Match(row);
      if (!match.Success)
        continue;
      string client = match.Groups["client"].Value;
      string server = match.Groups["server"].Value;
      if (
        client.StartsWith("passes", StringComparison.Ordinal)
        && server.Contains('[')
        && match.Groups["held"].Value != "took"
      )
        found.Add($"{machine}, line unsent: {row}");
      if (
        client.StartsWith("takes", StringComparison.Ordinal)
        && server.StartsWith("passes", StringComparison.Ordinal)
      )
        found.Add($"{machine}, swallowed: {row}");
    }
    return found;
  }
}
