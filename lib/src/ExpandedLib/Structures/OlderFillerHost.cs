using System;
using System.Collections.Concurrent;
using System.Linq;
using System.Linq.Expressions;
using System.Reflection;
using ExpandedLib.FastForwarding;
using Vintagestory.API.Common;
using TurnReader = System.Func<Vintagestory.API.Common.Block, int>;

namespace ExpandedLib.Structures;

/// <summary>The <see cref="IFillerHost"/> blocks of a mod compiled against an exlib older than 0.9.0, whose interface
/// had no <see cref="IFillerHost.StructureAngle"/>: they lay their fillers at a turn of their own.</summary>
internal static class OlderFillerHost {
  private const BindingFlags Declared =
    BindingFlags.Instance
    | BindingFlags.Public
    | BindingFlags.NonPublic
    | BindingFlags.DeclaredOnly;

  // The names ppex and smex give the turn of their fillers. Angle is not among them: on the engines it is the
  // turn of the side alone.
  private static readonly string[] TurnNames = ["StructureAngle", "BodyAngle"];

  private static readonly ConcurrentDictionary<Type, TurnReader?> Turns = [];

  /// <summary>Whether <paramref name="block"/> is a filler host of such a mod.</summary>
  internal static bool Is(Block block) =>
    block is IFillerHost && FastForwardModes.PredatesReplay(block.GetType());

  /// <summary>The turn in degrees, 0 to 359, <paramref name="block"/> lays its fillers at, read from its own member
  /// of any access.</summary>
  /// <returns>Null for a host of a newer mod, one that implements <see cref="IFillerHost.StructureAngle"/>, and one
  /// with no such member.</returns>
  internal static int? TurnOf(Block block) =>
    Turns.GetOrAdd(block.GetType(), Reader) is { } read
      ? (read(block) % 360 + 360) % 360
      : null;

  private static TurnReader? Reader(Type type) {
    if (!FastForwardModes.PredatesReplay(type) || !LeavesDefault(type))
      return null;
    foreach (string name in TurnNames)
      for (Type? at = type; at != null && at != typeof(Block); at = at.BaseType)
        if (
          at.GetProperty(name, Declared) is { GetMethod: not null } property
          && property.PropertyType == typeof(int)
        ) {
          ParameterExpression block = Expression.Parameter(typeof(Block));
          return Expression
            .Lambda<TurnReader>(
              Expression.Property(Expression.Convert(block, at), property),
              block
            )
            .Compile();
        }
    return null;
  }

  private static bool LeavesDefault(Type type) {
    if (!typeof(IFillerHost).IsAssignableFrom(type))
      return false;
    InterfaceMapping map = type.GetInterfaceMap(typeof(IFillerHost));
    int turn = Array.FindIndex(
      map.InterfaceMethods,
      m => m.Name == "get_" + nameof(IFillerHost.StructureAngle)
    );
    return map.TargetMethods.ElementAtOrDefault(turn)?.DeclaringType
      is null
        or { IsInterface: true };
  }
}
