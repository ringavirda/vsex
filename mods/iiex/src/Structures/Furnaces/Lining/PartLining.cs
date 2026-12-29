using System.Linq;
using ExpandedLib.Blocks;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.Structures.Furnaces.Lining;

/// <summary>Which lining courses of a hearth part are lined, as its block entity saves them.</summary>
/// <param name="courses">The part's lining courses as a mask, bit <c>y</c> for the course at the level <c>y</c> cells
/// above the principal.</param>
/// <param name="key">The key the mask is saved under, one the part saves nothing else by.</param>
internal sealed class PartLining(int courses, string key = "lined") {
  private int _lined;

  // Set by a save older than the lining of the hearth, whose build paid it.
  private bool _byBuild;

  /// <summary>The lined courses, a mask as the part's courses.</summary>
  public int Lined => _lined;

  /// <summary>The course a click on <paramref name="cell"/> asks of a built part: that of its level for a cell the
  /// part's <see cref="LiningFurnace.Asked"/> names.</summary>
  /// <param name="part">The part.</param>
  /// <param name="principal">The part's principal cell.</param>
  /// <param name="cell">A world cell.</param>
  /// <returns>Null for a cell the part does not name.</returns>
  public static int? CourseAt(
    ILinedPart part,
    BlockPos principal,
    BlockPos cell
  ) => part.Lining.CourseAt(cell.SubCopy(principal));

  /// <summary>The course a level of the part asks; the floor's level asks the first course.</summary>
  /// <param name="level">The cell's height above the principal, in cells.</param>
  /// <returns>Null for a level of no course.</returns>
  public static int? CourseAt(int level) =>
    level switch {
      0 or 1 => 1,
      2 => 2,
      _ => null,
    };

  /// <summary>Whether <paramref name="course"/> is lined; false for a level of no course.</summary>
  public bool IsLined(int course) => (_lined & Bit(course)) != 0;

  /// <summary>Lines <paramref name="course"/>.</summary>
  /// <returns>False for a level of no course and for a course already lined.</returns>
  public bool Line(int course) {
    if (Bit(course) == 0 || IsLined(course))
      return false;
    _lined |= Bit(course);
    return true;
  }

  private int Bit(int course) =>
    course is >= 0 and < 31 ? courses & 1 << course : 0;

  /// <summary>Whether <paramref name="at"/> is a cell of an unlined course of <paramref name="part"/>.</summary>
  /// <param name="part">The part.</param>
  /// <param name="principal">The part's principal cell.</param>
  /// <param name="at">A world cell.</param>
  public static bool IsBare(ILinedPart part, BlockPos principal, BlockPos at) =>
    part.Lining.Levels.Any(y =>
      !part.IsLined(y)
      && part.Lining.CellsOf(y)
        .Any(c => principal.AddCopy(c.Pos.X, c.Pos.Y, c.Pos.Z).Equals(at))
    );

  /// <summary>Declares the saved mask on <paramref name="state"/>.</summary>
  public void Declare(ExBlockState state) =>
    state.Int(key, () => _lined, v => _lined = v & courses);

  /// <summary>Notes whether <paramref name="tree"/> was saved before the hearth took a lining; the next
  /// <see cref="LineOldBuild"/> acts on it.</summary>
  public void Read(ITreeAttribute tree) => _byBuild = !tree.HasAttribute(key);

  /// <summary>Lines every course of a finished part noted by <see cref="Read"/>, once; an unfinished one stays
  /// bare.</summary>
  /// <param name="built">Whether every stage of the part is built, with its construction already read.</param>
  public void LineOldBuild(bool built) {
    if (_byBuild && built)
      _lined = courses;
    _byBuild = false;
  }
}
