using Vintagestory.API.Datastructures;

namespace ExpandedLib.Networks;

/// <summary>A node's loaded save entry, held by its host until the run takes it. The host writes it back with <see cref="Save"/> while the run holds no such node.</summary>
/// <typeparam name="T">What is saved for one node.</typeparam>
/// <param name="codec">The entry's format.</param>
/// <param name="slot">The node's slot in its host.</param>
internal sealed class SavedNode<T>(INodeSaveCodec<T> codec, byte slot) {
  private bool _held;
  private T? _value;

  /// <summary>Holds the entry of <paramref name="host"/> in place of any held one; holds nothing when the codec reads none.</summary>
  public void Load(ITreeAttribute host) =>
    _held = codec.TryRead(host, slot, out _value);

  /// <summary>Writes the held entry into <paramref name="host"/>; nothing when none is held.</summary>
  public void Save(ITreeAttribute host) {
    if (_held)
      codec.Write(host, slot, _value!);
  }

  /// <summary>Gives up the held entry to the run that builds the node; false when none is held.</summary>
  public bool TryTake(out T value) {
    value = _value!;
    bool held = _held;
    _held = false;
    return held;
  }

  /// <summary>Drops the held entry, for a node the run already holds.</summary>
  public void Forget() => _held = false;
}
