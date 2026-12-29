using ExpandedLib.Structures;
using IronIndustryExpanded.Structures.Furnaces.Charging;
using IronIndustryExpanded.Structures.Furnaces.Cupola;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.Structures.Furnaces.Brickwork.Courses;

/// <summary>The iron a course of a furnace part is strapped with.</summary>
public enum CourseIron {
  /// <summary>Bare brick.</summary>
  None,

  /// <summary>The wide band.</summary>
  Band,

  /// <summary>The small band.</summary>
  SmallBand,

  /// <summary>The wide hoop.</summary>
  Hoop,

  /// <summary>The thin hoop.</summary>
  ThinHoop,
}

/// <summary>The course irons as items, and the parts that carry them.</summary>
public static class CourseIrons {
  /// <summary>The full item code of <paramref name="iron"/>.</summary>
  /// <returns>The code with its domain; null for <see cref="CourseIron.None"/>.</returns>
  public static string? ItemCode(CourseIron iron) =>
    iron switch {
      CourseIron.Band => $"iiex:{BandItemDefinitions.BandCode}",
      CourseIron.SmallBand => $"iiex:{BandItemDefinitions.SmallCode}",
      CourseIron.Hoop => $"iiex:{HoopItemDefinitions.HoopCode}",
      CourseIron.ThinHoop => $"iiex:{HoopItemDefinitions.ThinCode}",
      _ => null,
    };

  /// <summary>The iron <paramref name="item"/> puts on a course, the inverse of <see cref="ItemCode"/>.</summary>
  /// <returns><see cref="CourseIron.None"/> for any other item.</returns>
  public static CourseIron Of(CollectibleObject item) {
    string code = item.Code.ToString();
    for (CourseIron iron = CourseIron.Band; iron <= CourseIron.ThinHoop; iron++)
      if (ItemCode(iron) == code)
        return iron;
    return CourseIron.None;
  }

  /// <summary>The part carrying course iron that holds the cell at <paramref name="cell"/>.</summary>
  /// <returns>The block entity at the cell, or that of the principal of the filler there; null when neither is an <see cref="ICourseIron"/> that <see cref="ICourseIron.Carries"/> the cell.</returns>
  public static ICourseIron? At(IBlockAccessor blocks, BlockPos cell) {
    ICourseIron? part = blocks.GetBlockEntity(cell) switch {
      ICourseIron direct => direct,
      BlockEntityStructureFiller { Principal: { } principal } =>
        blocks.GetBlockEntity(principal) as ICourseIron,
      _ => null,
    };
    return part?.Carries(cell) == true ? part : null;
  }

  /// <summary>Whether the cell at <paramref name="cell"/> is a part cell with course iron that a course of the bricks beside it runs through. A shaft top and the cupola's hearth part keep their courses to themselves, so their cells are not.</summary>
  internal static bool JoinsBricks(IBlockAccessor blocks, BlockPos cell) =>
    At(blocks, cell)
      is not (null or BlockEntityTunnelDoor or BlockEntityCupolaFurnace);
}
