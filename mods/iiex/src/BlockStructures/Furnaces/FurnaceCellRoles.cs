using ExpandedLib.Structures;

namespace IronIndustryExpanded.BlockStructures.Furnaces;

/// <summary>
/// The cell roles a furnace multiblock layout may mark, read back through
/// <see cref="ExpandedLib.Structures.BlockEntityMultiblockStructure.CellsWithRole"/>. Key spelling
/// is pinned: it is emitted into saved <c>attributes.multiblockRoles</c> JSON.
/// </summary>
public static class FurnaceCellRoles {
  /// <summary>A cell of the burden column, where a charge pile may stand: the shaft furnace's
  /// volume. The bounding box is not the volume; a consumer wanting cells reads the role.</summary>
  public static readonly CellRole Chargeable = CellRole.Of("Chargeable");

  /// <summary>A cell of a fuel bed, such as the reverberatory hearth's firebox. A layout carries
  /// this or <see cref="Chargeable"/>, never both.</summary>
  public static readonly CellRole Firebox = CellRole.Of("Firebox");

  /// <summary>A blast intake cell: where a tuyere stands and where air enters the furnace.</summary>
  public static readonly CellRole Tuyere = CellRole.Of("Tuyere");

  /// <summary>A cell where combustion gas leaves the structure into a pipe or a stove.</summary>
  public static readonly CellRole GasOutlet = CellRole.Of("GasOutlet");

  /// <summary>The cell the metal tap occupies, where liquid iron leaves the hearth. One cell.</summary>
  public static readonly CellRole MetalTap = CellRole.Of(
    "MetalTap",
    single: true
  );

  /// <summary>
  /// The cell the slag tap occupies, where slag is skimmed off above the metal tap. One cell.
  /// </summary>
  public static readonly CellRole SlagTap = CellRole.Of(
    "SlagTap",
    single: true
  );

  /// <summary>A cell holding a liquid pool: the hearth bath, where metal freezes when not tapped.
  /// A layout may mark a pool cell <see cref="Chargeable"/> as well, as the hot blast furnace's
  /// crucible floor does: charge stands there until the melt replaces a pile holding only charge with
  /// the pool block.</summary>
  public static readonly CellRole Pool = CellRole.Of("Pool");

  /// <summary>A cell of the stack column, the draught path out of the structure. The player-built
  /// chimney starts at the highest flue cell.</summary>
  public static readonly CellRole Flue = CellRole.Of("Flue");

  /// <summary>A cell that throttles the flue. A layout may carry a damper at both ends of the
  /// stack.</summary>
  public static readonly CellRole Damper = CellRole.Of("Damper");

  /// <summary>The cell of a shaft furnace's tunnel-head charging door. One cell.</summary>
  public static readonly CellRole ChargeDoor = CellRole.Of(
    "ChargeDoor",
    single: true
  );
}
