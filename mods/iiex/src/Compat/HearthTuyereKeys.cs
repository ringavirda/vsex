using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Migrations;
using IronIndustryExpanded.BlockStructures.Furnaces;
using Vintagestory.API.Datastructures;

namespace IronIndustryExpanded.Compat;

/// <summary>
/// The tuyere keys a cupola or cold blast furnace hearth of an older save keeps beside its construction:
/// <c>tuyereN</c>, <c>tuyereS</c> and their <c>...Code</c> keys. Each side's value goes into the construction's
/// <c>wildcards/tuyereNorth</c> or <c>wildcards/tuyereSouth</c>, as the tuyere item of the saved kind.
/// </summary>
public class HearthTuyereKeys : ISavedKeyMoves {
  private static readonly string[] Owners =
  [
    "iiex.BlockEntityBlastFurnaceCold",
    "iiex.BlockEntityCupolaFurnace",
  ];

  private static readonly string[] Keys =
  [
    "tuyereN",
    "tuyereNCode",
    "tuyereS",
    "tuyereSCode",
  ];

  /// <inheritdoc/>
  public IEnumerable<SavedKeyMove> Moves =>
    from owner in Owners
    from key in Keys
    select new SavedKeyMove(owner, key, null);

  /// <summary>Stores the tuyeres <paramref name="tree"/> keeps under the old keys in
  /// <paramref name="construction"/>; a side the construction already holds one for is left.</summary>
  /// <param name="tree">The tree being loaded, after the construction has read it.</param>
  /// <param name="construction">The hearth's construction; null stores nothing.</param>
  internal static void Read(
    ITreeAttribute tree,
    ExRightClickConstructable? construction
  ) {
    if (construction is null)
      return;
    Read(tree, "tuyereN", construction, HearthPartStages.TuyereNorthKey);
    Read(tree, "tuyereS", construction, HearthPartStages.TuyereSouthKey);
  }

  private static void Read(
    ITreeAttribute tree,
    string oldKey,
    ExRightClickConstructable construction,
    string key
  ) {
    if (
      PlatedToRiveted.Kind(tree.GetString(oldKey)) is not { } kind
      || construction.StoredVariant(key) is not null
    )
      return;
    string path =
      kind == HearthPartStages.Riveted
        ? HearthPartStages.RivetedTuyereCode
        : HearthPartStages.CastTuyereCode;
    construction.StoreVariant(key, $"iiex:{path}");
  }
}
