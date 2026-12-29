using System.Collections.Concurrent;
using System.Reflection;
using System.Runtime.ExceptionServices;

namespace IronIndustryExpanded.Tests;

/// <summary>Stands in front of a substitute and keeps the first value of each property read, so a page composed
/// over every stack does not go through the substitute at each read. Every other call goes on to it.</summary>
/// <remarks>A property configured on the substitute after its first read here is not seen, and the substitute
/// records only that first read.</remarks>
public class FixedReads : DispatchProxy {
  private readonly ConcurrentDictionary<MethodInfo, object?> _read = new();
  private object _inner = null!;

  /// <summary>Wraps <paramref name="inner"/>.</summary>
  /// <typeparam name="T">The interface the caller reads through.</typeparam>
  /// <param name="inner">The substitute, configured already.</param>
  internal static T Over<T>(T inner)
    where T : class {
    T made = Create<T, FixedReads>();
    ((FixedReads)(object)made)._inner = inner;
    return made;
  }

  protected override object? Invoke(MethodInfo? method, object?[]? args) {
    if (
      args is { Length: > 0 }
      || !method!.IsSpecialName
      || method.ReturnType == typeof(void)
    )
      return Call(method!, args);
    if (!_read.TryGetValue(method, out object? value))
      _read[method] = value = Call(method, args);
    return value;
  }

  private object? Call(MethodInfo method, object?[]? args) {
    try {
      return method.Invoke(_inner, args);
    } catch (TargetInvocationException e) when (e.InnerException != null) {
      ExceptionDispatchInfo.Capture(e.InnerException).Throw();
      throw;
    }
  }
}
