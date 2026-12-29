using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Common;

namespace ExpandedLib.Networks;

/// <summary>Finds what plays a part in a network on a node: its block entity, or a behaviour on it.</summary>
public static class NetworkRoles {
  /// <summary>The block entity itself when it is a <typeparamref name="T"/>, else its first behaviour that is one.</summary>
  /// <param name="be">The node's block entity, or null.</param>
  /// <returns>Null when <paramref name="be"/> is null or neither is a <typeparamref name="T"/>.</returns>
  public static T? Of<T>(BlockEntity? be)
    where T : class => be as T ?? be?.Behaviors.OfType<T>().FirstOrDefault();

  /// <summary>Every <typeparamref name="T"/> on a block entity: the entity itself first, then its behaviours in their order.</summary>
  /// <param name="be">The node's block entity, or null.</param>
  /// <returns>Empty when <paramref name="be"/> is null. Enumerated lazily over the entity's behaviour list.</returns>
  public static IEnumerable<T> All<T>(BlockEntity? be)
    where T : class {
    if (be is T own)
      yield return own;
    foreach (T role in be?.Behaviors.OfType<T>() ?? [])
      yield return role;
  }
}
