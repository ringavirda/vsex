using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Testing;
using IronIndustryExpanded.Items.Materials;
using IronIndustryExpanded.Structures.Furnaces.Puddling;
using IronIndustryExpanded.Structures.Machines.BellyHelve;
using IronIndustryExpanded.Structures.Machines.Stock;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.GameContent;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The belly helve's pad: the loose ball pile, the form it reads at the first blow, the blows each job
/// takes at the helve's steps a blow.</summary>
[Collection(IiexWorldCollection.Name)]
public class BellyHelvePadTests(IiexWorld shared) : IClassFixture<IiexWorld> {
  private const int StepsPerBlow = Shingling.StepsPerBlow;
  private readonly TestWorld _world = shared.World;

  #region Harness

  private Item Ready(string code) {
    Item item = _world.World.GetItem(new AssetLocation(code))!;
    ReflectionHelpers.SetField(item, "api", _world.Api);
    return item;
  }

  private BellyHelvePad NewPad() {
    Ready(Shingling.WorkItemCode);
    Ready(PigBreaking.WorkItemCode);
    Ready(BlisterBreaking.WorkItemCode);
    return new BellyHelvePad(_world.World);
  }

  private ItemStack Hot(string code, float temperature = 1400f) {
    var stack = new ItemStack(Ready(code));
    stack.Collectible.SetTemperature(_world.World, stack, temperature);
    return stack;
  }

  private ItemStack Ball(float temperature = 1400f) =>
    Hot($"iiex:{WroughtBallItemDefinitions.Code}", temperature);

  private ItemStack Bloom(float temperature = 1400f) =>
    Hot(Shingling.BloomCode, temperature);

  private ItemStack Pig() => Hot($"iiex:{ItemPig.Code}", 20f);

  private static ItemStack BlisterIngot() =>
    new(new Item { Code = new AssetLocation(BlisterBreaking.IngotCode) });

  private BellyHelvePad PadOfBalls(int balls) {
    BellyHelvePad pad = NewPad();
    for (int i = 0; i < balls; i++)
      Assert.True(pad.TryLay(Ball()));
    return pad;
  }

  private ItemStack BloomPile(int blooms, float temperature = 1400f) =>
    Hot(Shingling.BloomPileCode(blooms), temperature);

  private BellyHelvePad PadOfBlooms(int blooms) {
    BellyHelvePad pad = NewPad();
    Assert.True(pad.TryLay(BloomPile(blooms)));
    return pad;
  }

  private static int Blows(BellyHelvePad pad, int limit) {
    int blows = 0;
    while (!pad.Finished && blows < limit) {
      pad.Strike(StepsPerBlow);
      blows++;
    }
    return blows;
  }

  private static int Count(byte[,,] voxels, EnumVoxelMaterial material) =>
    voxels.Cast<byte>().Count(v => v == (byte)material);

  #endregion

  #region The loose pile

  // Fails when a lump is laid in the recipe's own voxels: a laid ball then finishes at its first blow.
  [Fact]
  public void A_laid_ball_does_not_finish_without_blows() {
    BellyHelvePad pad = PadOfBalls(1);

    Assert.False(pad.Finished);
    Assert.Equal(StepsPerBlow, pad.Strike(StepsPerBlow));
    Assert.False(pad.Finished);
    Assert.Equal(
      Shingling.CrustVoxels - StepsPerBlow,
      Count(pad.Voxels, EnumVoxelMaterial.Slag)
    );
  }

  // Fails when two blooms lie at the old corner slots: metal lies off x 4..5 and 10..11, z 5..9, y 0..1.
  [Fact]
  public void Two_blooms_lie_either_side_of_the_ingot_form() {
    BellyHelvePad pad = PadOfBlooms(2);

    Assert.Equal(40, Count(pad.Voxels, EnumVoxelMaterial.Metal));
    for (int x = 0; x < 16; x++)
      for (int y = 0; y < 6; y++)
        for (int z = 0; z < 16; z++) {
          bool lit = pad.Voxels[x, y, z] == (byte)EnumVoxelMaterial.Metal;
          bool slot = (x is 4 or 5 or 10 or 11) && y < 2 && z >= 5 && z <= 9;
          Assert.Equal(slot, lit);
          Assert.False(lit && Shingling.IngotBox.Contains(x, y, z));
        }
  }

  // Fails when the third and fourth blooms lie at y 0: the stack is two high and 40 voxels lie in the plate's layer.
  [Fact]
  public void Four_blooms_stand_four_high_with_20_voxels_at_the_pad() {
    BellyHelvePad pad = PadOfBlooms(4);
    int[] perLayer = new int[6];
    for (int x = 0; x < 16; x++)
      for (int y = 0; y < 6; y++)
        for (int z = 0; z < 16; z++)
          if (pad.Voxels[x, y, z] == (byte)EnumVoxelMaterial.Metal)
            perLayer[y]++;

    Assert.Equal([20, 20, 20, 20, 0, 0], perLayer);
    Assert.Equal(4, BlockEntityBellyHelve.WorkLayersUnderFace(pad));
  }

  // Fails when a step of the helve leaves a voxel with no face path to layer 0: slag is cleared before metal moves,
  // and the metal moved lands on layer 0 or on a full layer below.
  [Fact]
  public void Every_voxel_stays_joined_to_layer_zero_after_each_step() {
    for (int seed = 0; seed < 200; seed++) {
      BellyHelvePad pad = PadOfBalls(1);
      Assert.True(
        PuddlingYieldTests.AllJoinedToLayerZero(pad.Voxels),
        $"lay {seed}"
      );
      int steps = 0;
      while (!pad.Finished && steps < 200) {
        Assert.Equal(1, pad.Strike(1));
        steps++;
        Assert.True(
          PuddlingYieldTests.AllJoinedToLayerZero(pad.Voxels),
          $"lay {seed} step {steps}"
        );
      }
      Assert.True(pad.Finished);
    }
  }

  // Fails when a ball is laid outside the envelope or off the head's face: a voxel lies outside x 5..10, y 0..3, z 6..9
  // or the face reads no layers.
  [Fact]
  public void A_laid_ball_lies_in_the_envelope_under_the_face() {
    BellyHelvePad pad = PadOfBalls(1);

    for (int x = 0; x < 16; x++)
      for (int y = 0; y < 6; y++)
        for (int z = 0; z < 16; z++)
          if (pad.Voxels[x, y, z] != 0)
            Assert.True(InEnvelope(x, y, z), $"voxel {x},{y},{z}");
    int layers = BlockEntityBellyHelve.WorkLayersUnderFace(pad);
    Assert.InRange(layers, 1, Shingling.EnvelopeY);
  }

  // Fails when the lay ignores the random source it is given (the lump is then the same for every seed), or the
  // pad lays from a fixed seed of its own.
  [Fact]
  public void Two_lays_with_different_seeds_differ_and_each_holds_the_metal() {
    var first = new byte[16, 6, 16];
    var second = new byte[16, 6, 16];
    Shingling.LayBall(first, new Random(1));
    Shingling.LayBall(second, new Random(2));

    Assert.NotEqual(first.Cast<byte>(), second.Cast<byte>());
    foreach (byte[,,] voxels in new[] { first, second }) {
      Assert.True(
        Count(voxels, EnumVoxelMaterial.Metal) >= Shingling.BallVoxels
      );
      float sumX = 0f;
      float sumZ = 0f;
      for (int x = 0; x < 16; x++)
        for (int y = 0; y < 6; y++)
          for (int z = 0; z < 16; z++) {
            if (voxels[x, y, z] == 0)
              continue;
            Assert.True(InEnvelope(x, y, z), $"voxel {x},{y},{z}");
            if (voxels[x, y, z] == (byte)EnumVoxelMaterial.Metal) {
              sumX += x;
              sumZ += z;
            }
          }
      int metal = Count(voxels, EnumVoxelMaterial.Metal);
      Assert.InRange(sumX / metal, 6.5f, 8.5f);
      Assert.InRange(sumZ / metal, 6.5f, 8.5f);
    }
  }

  // Fails when the pad lays every ball from the same draw: the second pad's lump then equals the first's.
  [Fact]
  public void Balls_laid_in_turn_lie_differently() {
    var seen = new HashSet<string>();
    for (int i = 0; i < 4; i++)
      seen.Add(
        Convert.ToBase64String(PadOfBalls(1).Voxels.Cast<byte>().ToArray())
      );

    Assert.True(seen.Count > 1);
  }

  private static bool InEnvelope(int x, int y, int z) =>
    x >= Shingling.EnvelopeMinX
    && x < Shingling.EnvelopeMinX + Shingling.EnvelopeX
    && y < Shingling.EnvelopeY
    && z >= Shingling.EnvelopeMinZ
    && z < Shingling.EnvelopeMinZ + Shingling.EnvelopeZ;

  private static int StepsToBloom(byte[,,] voxels) {
    int steps = 0;
    for (int x = 0; x < 16; x++)
      for (int y = 0; y < 6; y++)
        for (int z = 0; z < 16; z++)
          if (
            voxels[x, y, z] == (byte)EnumVoxelMaterial.Slag
            || (
              voxels[x, y, z] == (byte)EnumVoxelMaterial.Metal
              && !Shingling.BloomBox.Contains(x, y, z)
            )
          )
            steps++;
    return steps;
  }

  // Fails with no crust laid over the lump (CrustVoxels 0), or a lump of another size.
  [Fact]
  public void One_ball_lays_20_metal_and_10_crust_voxels() {
    BellyHelvePad pad = PadOfBalls(1);

    Assert.Equal(20, Count(pad.Voxels, EnumVoxelMaterial.Metal));
    Assert.Equal(10, Count(pad.Voxels, EnumVoxelMaterial.Slag));
  }

  // Fails when the form is read as the ball is laid.
  [Fact]
  public void One_ball_reads_as_a_bloom_at_the_first_blow() {
    BellyHelvePad pad = PadOfBalls(1);
    Assert.Equal(PadForm.None, pad.Form);
    Assert.Null(pad.PileOutput);

    pad.Strike(StepsPerBlow);
    Blows(pad, 100);

    Assert.Equal(PadForm.Bloom, pad.Form);
    Assert.Equal(Shingling.BloomCode, pad.PileOutput);
  }

  // Fails with one step a blow: the ball then takes twice the blows its steps need.
  [Fact]
  public void A_ball_takes_a_blow_for_each_two_steps_to_a_bloom() {
    BellyHelvePad pad = PadOfBalls(1);
    int steps = StepsToBloom(pad.Voxels);

    Assert.InRange(steps, 10, 30);
    Assert.Equal((steps + StepsPerBlow - 1) / StepsPerBlow, Blows(pad, 500));
    Assert.True(pad.Finished);
  }

  // Fails when the pad takes a second ball.
  [Fact]
  public void The_pad_refuses_a_second_ball() {
    BellyHelvePad pad = PadOfBalls(1);

    Assert.False(pad.TryLay(Ball()));
    Assert.Equal(1, pad.Balls);
  }

  // Fails when a ball too cold to work is laid.
  [Fact]
  public void A_cold_ball_is_not_laid() {
    BellyHelvePad pad = NewPad();

    Assert.False(pad.TryLay(Ball(temperature: 300f)));
    Assert.Equal(PadWork.None, pad.Kind);
  }

  // Fails when a pig is laid on a pile.
  [Fact]
  public void A_pig_is_not_laid_on_a_pile() {
    BellyHelvePad pad = PadOfBalls(1);

    Assert.False(pad.TryLay(Pig()));
    Assert.Equal(PadWork.Pile, pad.Kind);
  }

  // Fails when the blister branch lays an ingot without checking that the world has the blister work item.
  [Fact]
  public void A_blister_ingot_is_refused_where_its_work_item_is_not_registered() {
    Ready(Shingling.WorkItemCode);
    IWorldAccessor world = Substitute.For<IWorldAccessor>();
    world
      .GetItem(
        Arg.Is<AssetLocation>(l => l.ToString() == BlisterBreaking.WorkItemCode)
      )
      .Returns((Item?)null);
    var pad = new BellyHelvePad(world);

    Assert.False(pad.TryLay(BlisterIngot()));
    Assert.Equal(PadWork.None, pad.Kind);
  }

  // Fails when a hot bloom pile is laid on a pig or a blister: the guard on Kind is the only one that turns it away.
  [Fact]
  public void A_bloom_pile_is_not_laid_on_a_pig_or_a_blister() {
    BellyHelvePad pig = NewPad();
    Assert.True(pig.TryLay(Pig()));
    int pigMetal = Count(pig.Voxels, EnumVoxelMaterial.Metal);

    Assert.False(pig.TryLay(BloomPile(2)));
    Assert.Equal(pigMetal, Count(pig.Voxels, EnumVoxelMaterial.Metal));
    Assert.Equal(0, pig.Blooms);

    BellyHelvePad blister = NewPad();
    Assert.True(blister.TryLay(BlisterIngot()));
    int blisterMetal = Count(blister.Voxels, EnumVoxelMaterial.Metal);

    Assert.False(blister.TryLay(BloomPile(2)));
    Assert.Equal(blisterMetal, Count(blister.Voxels, EnumVoxelMaterial.Metal));
    Assert.Equal(0, blister.Blooms);
  }

  // Fails when a pile that has cooled still takes steps: CanWork skipped in Strike.
  [Fact]
  public void A_cold_pile_is_struck_and_does_not_change() {
    BellyHelvePad pad = PadOfBalls(1);
    pad.Work!.Collectible.SetTemperature(_world.World, pad.Work, 100f);
    byte[,,] before = (byte[,,])pad.Voxels.Clone();

    Assert.Equal(0, pad.Strike(StepsPerBlow));

    Assert.Equal(before.Cast<byte>(), pad.Voxels.Cast<byte>());
    Assert.Equal(PadForm.None, pad.Form);
  }

  // Fails when a step deletes the metal it moves, as FullyWorkable does on a loose pile.
  [Fact]
  public void Steps_never_change_the_metal_count() {
    BellyHelvePad pad = PadOfBalls(1);

    for (int blow = 0; blow < 500 && !pad.Finished; blow++) {
      pad.Strike(StepsPerBlow);
      Assert.Equal(
        Shingling.BallVoxels,
        Count(pad.Voxels, EnumVoxelMaterial.Metal)
      );
    }
    Assert.True(pad.Finished);
    Assert.Equal(0, Count(pad.Voxels, EnumVoxelMaterial.Slag));
  }

  // Fails when the pad keeps a ball count or a form from the work it had before.
  [Fact]
  public void A_cleared_pad_takes_a_new_pile() {
    BellyHelvePad pad = PadOfBalls(1);
    Blows(pad, 200);

    pad.Clear();

    Assert.Equal(PadWork.None, pad.Kind);
    Assert.Equal(0, pad.Balls);
    Assert.Equal(PadForm.None, pad.Form);
    Assert.False(pad.Finished);
    Assert.True(pad.TryLay(Ball()));
    Assert.Equal(1, pad.Balls);
  }

  #endregion

  // Fails when a blow lands on a ball under working heat, or the pad does not report it too cold.
  [Fact]
  public void A_ball_cooled_under_working_heat_takes_no_blow_and_reads_too_cold() {
    BellyHelvePad pad = PadOfBalls(1);
    pad.Work!.Collectible.SetTemperature(_world.World, pad.Work, 808f);
    Assert.False(pad.TooCold);
    int slag = Count(pad.Voxels, EnumVoxelMaterial.Slag);

    while (!pad.TooCold)
      _world.AdvanceHours(TestWorld.GameHoursPerSecond);

    Assert.True(pad.WorkTemperature < 750f);
    Assert.Equal(0, pad.Strike(StepsPerBlow));
    Assert.Equal(slag, Count(pad.Voxels, EnumVoxelMaterial.Slag));
    Assert.False(pad.Finished);
  }

  #region Blooms welded and flattened

  // Fails when two blooms read as anything but the ingot, or the ingot is not vanilla's 100 u.
  [Fact]
  public void Two_blooms_weld_to_one_ingot_of_100_u() {
    BellyHelvePad pad = PadOfBlooms(2);

    Blows(pad, 500);

    Assert.True(pad.Finished);
    Assert.Equal(PadForm.Ingot, pad.Form);
    Assert.Equal("game:ingot-iron", pad.PileOutput);
    Assert.Equal(100, pad.PileUnits);
    Assert.Equal(
      pad.PileUnits,
      Count(pad.Voxels, EnumVoxelMaterial.Metal) * PigBreaking.UnitsPerVoxel
    );
  }

  // Fails when four blooms read as anything but the plate, or the plate is not vanilla's 200 u.
  [Fact]
  public void Four_blooms_flatten_to_one_plate_of_200_u() {
    BellyHelvePad pad = PadOfBlooms(4);

    Blows(pad, 500);

    Assert.True(pad.Finished);
    Assert.Equal(PadForm.Plate, pad.Form);
    Assert.Equal("game:metalplate-iron", pad.PileOutput);
    Assert.Equal(200, pad.PileUnits);
    Assert.Equal(
      pad.PileUnits,
      Count(pad.Voxels, EnumVoxelMaterial.Metal) * PigBreaking.UnitsPerVoxel
    );
  }

  // Fails when a form's box is smaller than its blooms' metal or a bloom slot lies inside it, or the third and fourth
  // blooms lie in the gap between the first two (x 6..9, 20 blows): the voxels that move set the blows.
  [Fact]
  public void The_ingot_takes_20_blows_and_the_plate_30() {
    BellyHelvePad ingot = PadOfBlooms(2);
    BellyHelvePad plate = PadOfBlooms(4);

    Assert.Equal(20, Blows(ingot, 500));
    Assert.Equal(30, Blows(plate, 500));
  }

  // Fails when the form is read from the count of blooms: both two-bloom piles hold 2, and the rod pile makes an ingot.
  [Fact]
  public void The_rod_pile_welds_to_one_rod_of_100_u_in_20_blows() {
    BellyHelvePad pad = NewPad();
    Assert.True(pad.TryLay(Hot(Shingling.BloomPileRodCode)));
    Assert.Equal(40, Count(pad.Voxels, EnumVoxelMaterial.Metal));

    Assert.Equal(20, Blows(pad, 500));

    Assert.Equal(PadForm.Rod, pad.Form);
    Assert.Equal("game:rod-iron", pad.PileOutput);
    Assert.Equal(100, pad.PileUnits);
  }

  // Fails when the pile's code is not saved, or TakeOff names the pile from its count: the rod pile comes back as the
  // ingot pile after a reload, struck or not.
  [Theory]
  [InlineData(0)]
  [InlineData(5)]
  public void An_unfinished_rod_pile_comes_off_as_itself_after_a_reload(
    int blows
  ) {
    BellyHelvePad pad = NewPad();
    Assert.True(pad.TryLay(Hot(Shingling.BloomPileRodCode)));
    Blows(pad, blows);
    var tree = new Vintagestory.API.Datastructures.TreeAttribute();
    pad.Save(tree);
    BellyHelvePad loaded = NewPad();
    loaded.Load(tree);

    Assert.Equal(
      [Shingling.BloomPileRodCode],
      loaded.TakeOff().Select(s => s.Collectible.Code.ToString())
    );
  }

  // Fails when a tree without the pile's code reads as no pile (the count's fallback dropped).
  [Theory]
  [InlineData(2, Shingling.IngotCode)]
  [InlineData(4, Shingling.PlateCode)]
  public void A_pad_saved_without_the_pile_code_reads_its_count(
    int blooms,
    string output
  ) {
    var tree = new Vintagestory.API.Datastructures.TreeAttribute();
    PadOfBlooms(blooms).Save(tree);
    tree.RemoveAttribute("pileCode");
    BellyHelvePad loaded = NewPad();
    loaded.Load(tree);

    Blows(loaded, 500);

    Assert.Equal(output, loaded.PileOutput);
  }

  // Fails when an unfinished ball is handed back with a bloom pile beside it.
  [Fact]
  public void An_unfinished_ball_comes_off_as_the_ball_alone() {
    ItemStack taken = Assert.Single(PadOfBalls(1).TakeOff());

    Assert.Equal(
      $"iiex:{WroughtBallItemDefinitions.Code}",
      taken.Collectible.Code.ToString()
    );
  }

  // Fails when a step makes or sheds metal on a pile of blooms.
  [Fact]
  public void Bloom_steps_never_change_the_metal_count() {
    BellyHelvePad pad = PadOfBlooms(4);

    for (int blow = 0; blow < 500 && !pad.Finished; blow++) {
      pad.Strike(StepsPerBlow);
      Assert.Equal(80, Count(pad.Voxels, EnumVoxelMaterial.Metal));
    }
    Assert.True(pad.Finished);
  }

  // Fails when a pile is laid a bloom at a time: one lay of the pile leaves fewer than its blooms on the pad.
  [Theory]
  [InlineData(2)]
  [InlineData(4)]
  public void A_bloom_pile_is_laid_whole_in_one_lay(int blooms) {
    BellyHelvePad pad = NewPad();

    Assert.True(pad.TryLay(BloomPile(blooms)));

    Assert.Equal(blooms, pad.Blooms);
    Assert.Equal(20 * blooms, Count(pad.Voxels, EnumVoxelMaterial.Metal));
  }

  // Fails when a bloom pile is taken off as its blooms or as nothing: the unstruck pad gives the pile it was laid as.
  [Theory]
  [InlineData(2, Shingling.BloomPile2Code)]
  [InlineData(4, Shingling.BloomPile4Code)]
  public void An_unstruck_bloom_pile_comes_off_as_the_pile(
    int blooms,
    string code
  ) {
    BellyHelvePad pad = PadOfBlooms(blooms);

    IReadOnlyList<ItemStack> taken = pad.TakeOff();

    ItemStack stack = Assert.Single(taken);
    Assert.Equal(code, stack.Collectible.Code.ToString());
    Assert.Equal(1, stack.StackSize);
    Assert.Equal(0, pad.Blooms);
  }

  // Fails when a pile code reads another count, or a lone bloom, an unrelated code or null reads as a pile.
  [Theory]
  [InlineData("iiex:stock-bloompile2", 2)]
  [InlineData("iiex:stock-bloompilerod", 2)]
  [InlineData("iiex:stock-bloompile4", 4)]
  [InlineData("iiex:stock-bloom", 0)]
  [InlineData("iiex:stock-pile4", 0)]
  [InlineData(null, 0)]
  public void BloomsIn_counts_the_blooms_of_a_pile_code(
    string? code,
    int blooms
  ) => Assert.Equal(blooms, Shingling.BloomsIn(code));

  // Fails when BloomsIn reads the stock bloom as a pile: the lone bloom is laid.
  [Fact]
  public void A_lone_bloom_is_not_laid() {
    BellyHelvePad pad = NewPad();

    Assert.False(pad.TryLay(Bloom()));

    Assert.Equal(PadWork.None, pad.Kind);
    Assert.Equal(0, pad.Blooms);
  }

  // Fails when a second pile is laid on a pad that holds one.
  [Fact]
  public void The_pad_refuses_a_second_pile() {
    BellyHelvePad pad = PadOfBlooms(2);

    Assert.False(pad.TryLay(BloomPile(2)));
    Assert.Equal(2, pad.Blooms);
    Assert.Equal(40, Count(pad.Voxels, EnumVoxelMaterial.Metal));
  }

  // Fails when a pile is laid after the first blow has read the pad.
  [Fact]
  public void A_pile_after_the_first_blow_is_refused() {
    BellyHelvePad pad = PadOfBlooms(2);
    pad.Strike(StepsPerBlow);

    Assert.False(pad.TryLay(BloomPile(4)));
    Assert.Equal(2, pad.Blooms);
  }

  // Fails when a bloom pile is laid beside a ball.
  [Fact]
  public void A_bloom_pile_is_not_laid_beside_a_ball() {
    BellyHelvePad pad = PadOfBalls(1);

    Assert.False(pad.TryLay(BloomPile(2)));
    Assert.Equal(0, pad.Blooms);
  }

  // Fails when a ball is laid beside a bloom pile.
  [Fact]
  public void A_ball_is_not_laid_beside_a_bloom_pile() {
    BellyHelvePad pad = PadOfBlooms(2);

    Assert.False(pad.TryLay(Ball()));
    Assert.Equal(0, pad.Balls);
  }

  // Fails when a cold ball is reported as anything but too cold: the refusal reads the pad's state before the heat.
  [Fact]
  public void A_cold_ball_on_a_free_pad_is_refused_as_too_cold() {
    BellyHelvePad pad = NewPad();

    Assert.False(pad.TryLay(Ball(temperature: 300f), out PadRefusal refusal));

    Assert.Equal(PadRefusal.Cold, refusal);
  }

  // Fails when a cold bloom pile is reported as the wrong piece or the pad as full.
  [Fact]
  public void A_cold_bloom_pile_on_a_free_pad_is_refused_as_too_cold() {
    BellyHelvePad pad = NewPad();

    Assert.False(
      pad.TryLay(BloomPile(2, temperature: 300f), out PadRefusal refusal)
    );

    Assert.Equal(PadRefusal.Cold, refusal);
  }

  // Fails when a hot piece offered to a used pad is reported as cold or as the wrong piece.
  [Fact]
  public void A_hot_ball_on_a_used_pad_is_refused_as_full() {
    BellyHelvePad pad = PadOfBalls(1);

    Assert.False(pad.TryLay(Ball(), out PadRefusal refusal));

    Assert.Equal(PadRefusal.Full, refusal);
  }

  // Fails when the used pad is checked after the heat: a cold ball on a used pad would read as too cold.
  [Fact]
  public void A_cold_ball_on_a_used_pad_is_refused_as_full() {
    BellyHelvePad pad = PadOfBalls(1);

    Assert.False(pad.TryLay(Ball(temperature: 300f), out PadRefusal refusal));

    Assert.Equal(PadRefusal.Full, refusal);
  }

  // Fails when a lone bloom is reported as too cold or as a full pad.
  [Fact]
  public void A_lone_bloom_is_refused_as_the_wrong_piece() {
    BellyHelvePad pad = NewPad();

    Assert.False(pad.TryLay(Bloom(), out PadRefusal refusal));

    Assert.Equal(PadRefusal.Wrong, refusal);
  }

  // Fails when a piece the pad never takes is reported as full once the pad is used.
  [Fact]
  public void A_lone_bloom_on_a_used_pad_is_still_the_wrong_piece() {
    BellyHelvePad pad = PadOfBalls(1);

    Assert.False(pad.TryLay(Bloom(), out PadRefusal refusal));

    Assert.Equal(PadRefusal.Wrong, refusal);
  }

  // Fails when a pile too cold to weld is laid.
  [Fact]
  public void A_cold_bloom_pile_is_not_laid() {
    BellyHelvePad pad = NewPad();

    Assert.False(pad.TryLay(BloomPile(2, temperature: 300f)));
    Assert.Equal(PadWork.None, pad.Kind);
  }

  // Fails when stock without a melting point of its own reads as melting at 0, which lets a cold piece be worked and a
  // fire heat it past melting (mutant: MeltingPoint returns the item's own value alone).
  [Theory]
  [InlineData("iiex:stock-bloom")]
  [InlineData("iiex:stock-bloompile4")]
  [InlineData("iiex:stock-rodpile")]
  public void Stock_melts_as_wrought_iron(string code) {
    var stack = new ItemStack(Ready(code));

    Assert.Equal(
      StockHeat.IronMeltingPoint,
      StockHeat.MeltingPoint(_world.World, stack)
    );
  }

  // Fails when Clear keeps the bloom count.
  [Fact]
  public void A_cleared_pad_forgets_its_blooms() {
    BellyHelvePad pad = PadOfBlooms(4);

    pad.Clear();

    Assert.Equal(0, pad.Blooms);
    Assert.True(pad.TryLay(BloomPile(2)));
    Assert.Equal(2, pad.Blooms);
  }

  #endregion

  #region Pigs and blisters

  // Fails when the pad pays what a blow sheds as pig bits: a pig breaks to three chunks and nothing smaller.
  [Fact]
  public void Pig_on_the_pad_breaks_to_three_chunks() {
    BellyHelvePad pad = NewPad();
    Assert.True(pad.TryLay(Pig()));

    int blows = Blows(pad, 100);
    var drops = pad.TakeDrops();

    Assert.Equal(10, blows);
    Assert.True(pad.Finished);
    Assert.All(
      drops,
      drop => Assert.Equal("iiex:metalchunk-pigiron", drop.Code)
    );
    Assert.Equal(3, drops.Sum(drop => drop.Count));
  }

  // Fails when the chunks a hot pig sheds are made at the default 20 (the heat taken in Drop removed or DropStack not
  // setting it).
  [Fact]
  public void The_chunks_of_a_hot_pig_are_hot() {
    BellyHelvePad pad = NewPad();
    Assert.True(pad.TryLay(Hot($"iiex:{ItemPig.Code}", 1000f)));

    Blows(pad, 100);
    var drop = pad.TakeDrops()[0];
    ItemStack chunk = pad.DropStack(Ready(drop.Code), drop.Count);

    Assert.Equal(
      1000f,
      chunk.Collectible.GetTemperature(_world.World, chunk),
      1
    );
  }

  // Fails when a cold pig's chunks are given a temperature attribute.
  [Fact]
  public void The_chunks_of_a_cold_pig_have_no_temperature() {
    BellyHelvePad pad = NewPad();
    Assert.True(pad.TryLay(Pig()));

    Blows(pad, 100);
    var drop = pad.TakeDrops()[0];

    Assert.Null(
      pad.DropStack(Ready(drop.Code), drop.Count).Attributes["temperature"]
    );
  }

  // Fails when a blow lands 30 steps: the crush then finishes in the first blow.
  [Fact]
  public void Blister_on_the_pad_crushes_in_15() {
    BellyHelvePad pad = NewPad();
    Assert.True(pad.TryLay(BlisterIngot()));

    for (int blow = 1; blow < 15; blow++) {
      pad.Strike(StepsPerBlow);
      Assert.False(pad.Finished);
    }
    pad.Strike(StepsPerBlow);

    Assert.True(pad.Finished);
    var drops = pad.TakeDrops();
    Assert.Equal(
      3,
      drops.Where(d => d.Code == BlisterBreaking.ChunkCode).Sum(d => d.Count)
    );
    Assert.Equal(
      BlisterBreaking.ChunkUnits / BlisterBreaking.BitUnits,
      drops.Where(d => d.Code == BlisterBreaking.BitCode).Sum(d => d.Count)
    );
  }

  #endregion
}
