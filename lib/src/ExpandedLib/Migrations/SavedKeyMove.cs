using System.Collections.Generic;

namespace ExpandedLib.Migrations;

/// <summary>
/// One block-entity tree key that is no longer written under its old name. A declaration only: the
/// block entity's own <c>FromTreeAttributes</c> reads the old key.
/// </summary>
/// <param name="Owner">The saved block-entity class key, or <c>*</c> for a key that a shared
/// behaviour writes in many classes.</param>
/// <param name="OldKey">The key's name without its attribute type; a key of a nested tree is
/// "parent/child".</param>
/// <param name="NewKey">The name the value is written under now, or <c>null</c> when it has gone
/// into another key, which the doc comment of the declaring <see cref="ISavedKeyMoves"/>
/// names.</param>
public record SavedKeyMove(string Owner, string OldKey, string? NewKey);

/// <summary>
/// Declares the tree keys a mod has moved or dropped since a release. Implementations need a public
/// parameterless constructor and are discovered as <see cref="IBlockCodeMigration"/> ones are.
/// </summary>
public interface ISavedKeyMoves {
  /// <summary>The moved keys; none is an empty sequence.</summary>
  IEnumerable<SavedKeyMove> Moves { get; }
}
