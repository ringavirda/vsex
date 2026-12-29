using ExpandedLib;
using ExpandedLib.Catalogues;
using Vintagestory.API.Common;

namespace IronIndustryExpanded.Structures.Machines.RollingMill;

/// <summary>The one way the mill's notice, its hover and an item's tooltip line name what a stop gives.</summary>
public static class MillWords {
  /// <summary>A product with its count, as <c>&lt;domain&gt;:itemcount-&lt;path&gt;</c> words it when the language
  /// has that key, else <c>N x name</c> for several and the name alone for one.</summary>
  /// <param name="words">The words to print in.</param>
  /// <param name="code">Full item code of the product.</param>
  /// <param name="count">How many; at least one.</param>
  public static string Product(ProcessWords words, string code, int count) {
    var location = new AssetLocation(code);
    string? keyed = words.SayIf?.Invoke(
      location.Domain + ":itemcount-" + location.Path,
      [count]
    );
    if (keyed != null)
      return keyed;
    string name = words.ItemName(code);
    return count <= 1
      ? name
      : words.Say(ExlibLang.ProcesstextTimes, [count, name]);
  }
}
