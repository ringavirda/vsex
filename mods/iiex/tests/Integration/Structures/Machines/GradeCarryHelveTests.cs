using System.Linq;
using ExpandedLib.Industry.Metals;
using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.Furnaces.Puddling;
using IronIndustryExpanded.Structures.Machines.BellyHelve;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The grade through the belly helve's pad: a welded bloom pile one grade up, a bloom shingled from a ball
/// none.</summary>
[Collection(IiexWorldCollection.Name)]
public class GradeCarryHelveTests(IiexWorld shared) : IClassFixture<IiexWorld> {
  private readonly TestWorld _world = shared.World;

  private Item Ready(string code) {
    Item item = _world.World.GetItem(new AssetLocation(code))!;
    ReflectionHelpers.SetField(item, "api", _world.Api);
    return item;
  }

  private BellyHelvePad NewPad() {
    Ready(Shingling.WorkItemCode);
    return new BellyHelvePad(_world.World);
  }

  private ItemStack Hot(string code, int grade = 1) {
    var stack = new ItemStack(Ready(code));
    Grades.Set(stack, grade);
    stack.Collectible.SetTemperature(_world.World, stack, 1400f);
    return stack;
  }

  private BellyHelvePad PadOfBlooms(int blooms, int grade = 1) {
    BellyHelvePad pad = NewPad();
    Assert.True(pad.TryLay(Hot(Shingling.BloomPileCode(blooms), grade)));
    return pad;
  }

  private static void Finish(BellyHelvePad pad) {
    for (int blows = 0; !pad.Finished && blows < 500; blows++)
      pad.Strike(Shingling.StepsPerBlow);
    Assert.True(pad.Finished);
  }

  // Fails when a welded pile of blooms comes off no better than its blooms (mutant: the raise in TakeOff removed).
  [Theory]
  [InlineData(2, Shingling.IngotCode)]
  [InlineData(4, Shingling.PlateCode)]
  public void Bloom_pile_output_is_no_2(int blooms, string output) {
    BellyHelvePad pad = PadOfBlooms(blooms);
    Finish(pad);

    ItemStack taken = pad.TakeOff().Single();

    Assert.Equal(output, taken.Collectible.Code.ToString());
    Assert.Equal(2, Grades.Of(taken));
  }

  // Fails when the rod is handed out at the pile's own grade (mutant: the raise in TakeOff removed).
  [Fact]
  public void Rod_pile_output_is_no_2() {
    BellyHelvePad pad = NewPad();
    Assert.True(pad.TryLay(Hot(Shingling.BloomPileRodCode)));
    Finish(pad);

    ItemStack taken = pad.TakeOff().Single();

    Assert.Equal(Shingling.RodCode, taken.Collectible.Code.ToString());
    Assert.Equal(2, Grades.Of(taken));
  }

  // Fails when the pad forgets the grade of the pile laid on it (mutant: the pile's grade not read in LayBloomPile).
  [Fact]
  public void A_graded_pile_welds_one_grade_up() {
    BellyHelvePad pad = PadOfBlooms(2, grade: 2);
    Finish(pad);

    Assert.Equal(3, Grades.Of(pad.TakeOff().Single()));
  }

  // Fails when a pile taken off before it is welded gives back another grade than it was laid with (mutant: the
  // unworked pile handed back at grade 1).
  [Fact]
  public void An_unworked_pile_comes_back_at_its_grade() {
    BellyHelvePad pad = PadOfBlooms(4, grade: 2);

    ItemStack taken = pad.TakeOff().Single();

    Assert.Equal(Shingling.BloomPile4Code, taken.Collectible.Code.ToString());
    Assert.Equal(2, Grades.Of(taken));
  }

  // Fails when the pad's saved state loses the pile's grade (mutant: the grade not written in Save).
  [Fact]
  public void The_pile_grade_survives_a_save() {
    BellyHelvePad pad = PadOfBlooms(2, grade: 2);
    var tree = new TreeAttribute();
    pad.Save(tree);
    BellyHelvePad loaded = NewPad();

    loaded.Load(tree);
    Finish(loaded);

    Assert.Equal(3, Grades.Of(loaded.TakeOff().Single()));
  }

  // Fails when a bloom shingled from a ball is handed out graded (mutant: the raise in TakeOff made on every output, with
  // the bloom a ladder member).
  [Fact]
  public void Shingled_bloom_has_no_grade() {
    BellyHelvePad pad = NewPad();
    Assert.True(pad.TryLay(Hot($"iiex:{WroughtBallItemDefinitions.Code}")));
    Finish(pad);

    ItemStack bloom = pad.TakeOff().Single();

    Assert.Equal(Shingling.BloomCode, bloom.Collectible.Code.ToString());
    Assert.False(bloom.Attributes.HasAttribute(Grades.Attribute));
  }
}
