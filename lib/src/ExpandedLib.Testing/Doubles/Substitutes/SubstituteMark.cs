using System;
using System.Collections;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NSubstitute.Core;

namespace ExpandedLib.Testing;

/// <summary>A substitute's record that can be put back to an earlier state.</summary>
internal interface IMarked {
  /// <summary>Keeps the present entries.</summary>
  /// <returns>Puts the record back to them; may run any number of times.</returns>
  Action Mark();

  /// <summary>The values the entries answer with, a function's result left out.</summary>
  IEnumerable<object?> Values { get; }
}

/// <summary>What a substitute was configured to do at one moment, with every substitute NSubstitute had
/// made up for its calls by then.</summary>
/// <remarks>Rules of <c>CallBase</c> and custom call handlers are not kept. Values
/// configured for a whole type (<c>ReturnsForAll</c>) are dropped by <see cref="Restore"/>.</remarks>
internal sealed class SubstituteMark {
  private readonly ISubstituteState _state;
  private readonly List<Action> _back = [];
  private readonly List<SubstituteMark> _madeUp = [];
  private readonly int? _newest;

  private SubstituteMark(object substitute, HashSet<object> seen) {
    ICallRouter router = SubstitutionContext.Current.GetCallRouterFor(
      substitute
    );
    _state = (ISubstituteState)
      BoundedCallCollection.FieldOf<ISubstituteState>(router).GetValue(router)!;
    _newest = (_state.ReceivedCalls as BoundedCallCollection)?.Newest;
    _back.Add(Kept(_state.CallResults));
    _back.Add(Kept(_state.CallActions));
    _back.Add(Kept(_state.AutoValuesCallResults));
    _back.Add(Handlers(_state.EventHandlerRegistry));
    foreach (object? made in ValuesOf(_state.AutoValuesCallResults))
      if (made is ICallRouterProvider && seen.Add(made))
        _madeUp.Add(new SubstituteMark(made, seen));
  }

  /// <summary>Marks each of <paramref name="substitutes"/> as it is configured now.</summary>
  internal static List<SubstituteMark> Of(IEnumerable<object> substitutes) {
    object[] all = [.. substitutes];
    var seen = new HashSet<object>(all, ReferenceEqualityComparer.Instance);
    return [.. all.Select(s => new SubstituteMark(s, seen))];
  }

  /// <summary>Puts the configured returns, actions, event handlers and made-up values back, and empties the
  /// record of received calls.</summary>
  internal void Restore() {
    foreach (Action back in _back)
      back();
    _state.ResultsForType.Clear();
    _state.ReceivedCalls.Clear();
    if (_newest is { } newest)
      ((BoundedCallCollection)_state.ReceivedCalls).Newest = newest;
    foreach (SubstituteMark made in _madeUp)
      made.Restore();
  }

  private static Action Kept(object record) {
    if (record is IMarked marked)
      return marked.Mark();
    (FieldInfo field, Array entries) = Entries(record);
    // A stack takes its elements in pushing order and lists them newest first.
    if (field.FieldType.GetGenericTypeDefinition() == typeof(ConcurrentStack<>))
      Array.Reverse(entries);
    return () =>
      field.SetValue(
        record,
        Activator.CreateInstance(field.FieldType, [entries])
      );
  }

  /// <exception cref="InvalidOperationException">NSubstitute's record no longer holds its entries in one
  /// concurrent stack or queue.</exception>
  private static (FieldInfo Field, Array Entries) Entries(object record) {
    FieldInfo field =
      record
        .GetType()
        .GetFields(BindingFlags.Instance | BindingFlags.NonPublic)
        .SingleOrDefault(f =>
          f.FieldType.IsGenericType
          && (
            f.FieldType.GetGenericTypeDefinition() == typeof(ConcurrentStack<>)
            || f.FieldType.GetGenericTypeDefinition()
              == typeof(ConcurrentQueue<>)
          )
        )
      ?? throw new InvalidOperationException(
        $"{record.GetType().FullName} holds no one stack or queue of entries."
      );
    var held = (ICollection)field.GetValue(record)!;
    Array entries = Array.CreateInstance(
      field.FieldType.GetGenericArguments()[0],
      held.Count
    );
    held.CopyTo(entries, 0);
    return (field, entries);
  }

  private static IEnumerable<object?> ValuesOf(ICallResults record) {
    if (record is IMarked marked)
      return marked.Values;
    return Entries(record)
      .Entries.Cast<object>()
      .Select(e =>
        (
          e.GetType()
            .GetFields(BindingFlags.Instance | BindingFlags.NonPublic)
            .Single(f => f.FieldType == typeof(IReturn))
            .GetValue(e) as ReturnValue
        )?.GetReturnValue()
      );
  }

  private static Action Handlers(IEventHandlerRegistry registry) {
    var held =
      (List<Tuple<string, List<object>>>)
        BoundedCallCollection
          .FieldOf<List<Tuple<string, List<object>>>>(registry)
          .GetValue(registry)!;
    (string Event, object[] Handlers)[] kept =
    [
      .. held.Select(e => (e.Item1, e.Item2.ToArray())),
    ];
    return () => {
      held.Clear();
      held.AddRange(
        kept.Select(e => Tuple.Create(e.Event, e.Handlers.ToList()))
      );
    };
  }
}
