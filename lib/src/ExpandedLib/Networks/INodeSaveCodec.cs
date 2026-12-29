using Vintagestory.API.Datastructures;

namespace ExpandedLib.Networks;

/// <summary>The save format of what one node of a run holds, as an entry of its host block entity's tree.</summary>
/// <typeparam name="T">What is saved for one node.</typeparam>
internal interface INodeSaveCodec<T> {
  /// <summary>The key of the entry of the node at <paramref name="slot"/>.</summary>
  string Key(byte slot);

  /// <summary>Writes <paramref name="value"/> into <paramref name="host"/> under <see cref="Key"/>, replacing an earlier entry.</summary>
  void Write(ITreeAttribute host, byte slot, T value);

  /// <summary>Reads the entry under <see cref="Key"/>; false when there is none or its format version is not the codec's, and <paramref name="value"/> is then not to be used.</summary>
  bool TryRead(ITreeAttribute host, byte slot, out T value);
}
