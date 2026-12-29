using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Helpers;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Furnaces;
using IronIndustryExpanded.BlockStructures.Furnaces.BlockEntities;
using IronIndustryExpanded.BlockStructures.Furnaces.Blocks;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The cupola fixture: <see cref="CupolaScenes.StandCupola"/> stands each part at the stage it is
/// given, turned as asked, with the laid courses between them.</summary>
[Collection(FurnaceConfigCollection.Name)]
public class CupolaScenesTests {
  private static StoodCupola Stand(int turn, int hearthStage, int topStage) =>
    CupolaScenes.StandCupola(
      new CupolaRig(charge: -1).World,
      new BlockPos(20, 16, 20),
      turn,
      hearthStage,
      topStage
    );

  private static int? Completed(BlockEntity part) =>
    part.GetBehavior<ExRightClickConstructable>()?.CurrentCompletedStage;

  // Fails when the helper ignores the hearth's stage (mutant: skip the Stage call for the hearth).
  [Fact]
  public void The_hearth_stands_at_the_stage_it_is_given() {
    StoodCupola stood = Stand(
      0,
      3,
      DefinitionStages.Last(BlockCupolaTop.Definitions)
    );

    Assert.Equal(3, Completed(stood.Furnace));
  }

  // Fails when a finished hearth is left under construction (mutant: always stage the hearth).
  [Fact]
  public void A_finished_hearth_carries_no_construction() {
    StoodCupola stood = Stand(
      0,
      DefinitionStages.Last(BlockCupolaHearth.Definitions),
      DefinitionStages.Last(BlockCupolaTop.Definitions)
    );

    Assert.Null(Completed(stood.Furnace));
  }

  // Fails when the helper ignores the top's stage (mutant: skip the Stage call for the top).
  [Fact]
  public void The_top_stands_at_the_stage_it_is_given() {
    StoodCupola stood = Stand(
      0,
      DefinitionStages.Last(BlockCupolaHearth.Definitions),
      2
    );

    Assert.NotNull(stood.Top);
    Assert.Equal(2, Completed(stood.Top!));
  }

  // Fails when a negative top stage still places the top (mutant: place the top whatever topStage is).
  [Fact]
  public void A_negative_top_stage_leaves_the_top_unplaced() {
    StoodCupola stood = Stand(
      0,
      DefinitionStages.Last(BlockCupolaHearth.Definitions),
      -1
    );

    Assert.Null(stood.Top);
  }

  // Fails when the top is placed off the layout's cell or the turn is dropped (mutant: pass turn 0 to Around).
  [Theory]
  [InlineData(0)]
  [InlineData(90)]
  [InlineData(180)]
  [InlineData(270)]
  public void The_top_stands_on_the_turned_cell(int turn) {
    var at = new BlockPos(20, 16, 20);
    StoodCupola stood = Stand(
      turn,
      DefinitionStages.Last(BlockCupolaHearth.Definitions),
      DefinitionStages.Last(BlockCupolaTop.Definitions)
    );

    Vec3i local = ExOrientation.RotateOffset(1, 5, 0, turn);
    Assert.Equal(
      new BlockPos(at.X + local.X, at.Y + local.Y, at.Z + local.Z),
      stood.Top!.Pos
    );
  }

  // Fails when the courses between hearth and top are not laid (mutant: skip LayCourses).
  [Fact]
  public void The_laid_courses_are_the_hooped_brick() {
    StoodCupola stood = Stand(
      0,
      DefinitionStages.Last(BlockCupolaHearth.Definitions),
      DefinitionStages.Last(BlockCupolaTop.Definitions)
    );

    var hooped = stood.Structure.Cells.Where(c =>
      c.Wanted is IiexCodes.CupolaLining or IiexCodes.Hooped
    );
    Assert.NotEmpty(hooped);
    Assert.All(
      hooped,
      c => {
        string path = stood.Structure.World.GetBlock(c.Pos).Code.Path;
        Assert.StartsWith("hoopedbrick-", path);
        Assert.Contains("-red-", path);
      }
    );
  }
}
