using System.Linq;
using System.Text;
using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.Furnaces;
using IronIndustryExpanded.Structures.Furnaces.Firebox;
using IronIndustryExpanded.Structures.Furnaces.Lining;
using IronIndustryExpanded.Structures.Furnaces.Puddling;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.GameContent;
using Xunit;
using static IronIndustryExpanded.Tests.FurnaceLayoutRig;

namespace IronIndustryExpanded.Tests;

/// <summary>A flame held at the puddling firebox part, or at a filler cell of it, lights the furnace it feeds.</summary>
public class PuddlingFireboxIgnitionTests {
  private sealed record Stood(
    StructureRig Rig,
    BlockEntityPuddlingFurnace Furnace,
    BlockPos Part,
    EntityAgent Flame
  );

  // Uncased, the stack foot is laid in plain brick unless footLaid is false.
  private static Stood Stand(bool cased = true, bool footLaid = true) {
    var furnace = new BlockEntityPuddlingFurnace();
    StructureRig rig = FurnaceLayoutRig.Stand(
      furnace,
      BlockPuddlingHearth.Definitions("iiex").Single(),
      new BlockPos(0, 16, 0),
      "iiex:furnace-puddlinghearth",
      "north"
    );
    LoadFireboxes(rig, furnace, 9, lit: false, cased: cased);
    if (!cased && footLaid)
      CasingRig.SeatFoot(rig.World, furnace, false);
    BlockPos part = rig
      .Cells.Single(c => c.Wanted.StartsWith("iiex:furnace-puddlingfirebox"))
      .Pos;
    rig.World.Place(
      part,
      TestBlocks.Configure(
        new BlockPuddlingFirebox(),
        "iiex:furnace-puddlingfirebox-n",
        900,
        ("type", "puddlingfirebox"),
        ("side", "north")
      ),
      rig.World.World.BlockAccessor.GetBlockEntity(part)
    );
    return new Stood(rig, furnace, part, rig.World.Player().Entity);
  }

  private static EnumIgniteState Hold(
    Stood s,
    BlockPos at,
    float seconds,
    out EnumHandling handling
  ) {
    handling = EnumHandling.PassThrough;
    IIgnitable ignitable = s
      .Rig.World.World.BlockAccessor.GetBlock(at)
      .GetInterface<IIgnitable>(s.Rig.World.World, at);
    EnumIgniteState answer = ignitable.OnTryIgniteBlock(s.Flame, at, seconds);
    if (answer == EnumIgniteState.IgniteNow)
      ignitable.OnTryIgniteBlockOver(s.Flame, at, seconds, ref handling);
    return answer;
  }

  // Mutants: the IIgnitable interface dropped, OnTryIgniteBlock always NotIgnitablePreventDefault,
  // OnTryIgniteBlockOver without TryIgnite.
  [Fact]
  public void A_flame_held_at_the_firebox_part_lights_a_cased_furnace() {
    Stood s = Stand();

    Assert.Equal(EnumIgniteState.Ignitable, Hold(s, s.Part, 2.9f, out _));
    Assert.False(s.Furnace.Lit);
    Assert.Equal(
      EnumIgniteState.IgniteNow,
      Hold(s, s.Part, 3f, out EnumHandling handling)
    );

    Assert.True(s.Furnace.Lit);
    Assert.Equal(EnumHandling.PreventDefault, handling);
  }

  // Fails when the part answers a flame without asking the furnace: it takes the hold while a casing cell is unfinished.
  [Fact]
  public void A_flame_does_not_light_a_furnace_with_its_casing_incomplete() {
    Stood s = Stand(cased: false);

    Assert.Equal(
      EnumIgniteState.NotIgnitablePreventDefault,
      Hold(s, s.Part, 2f, out _)
    );
    Assert.False(s.Furnace.Lit);
  }

  // Fails when the flame is read at the cell held rather than at the part (mutant: the part's own cell only).
  [Theory]
  [InlineData(0)]
  [InlineData(1)]
  public void A_flame_held_at_a_filler_cell_of_the_part_lights_the_furnace(
    int index
  ) {
    Stood s = Stand();
    BlockPos cell = s.Furnace.FireboxCells[index];
    Assert.NotEqual(s.Part, cell);

    Assert.Equal(EnumIgniteState.IgniteNow, Hold(s, cell, 3f, out _));

    Assert.True(s.Furnace.Lit);
  }

  // Fails when a refused flame goes unanswered at the firebox (mutant: the Say call in FireboxIgnition.Try removed)
  // or the casing gate names another reason (mutant: IgniteRefusal returns Unbuilt).
  [Fact]
  public void A_refused_torch_says_the_casing_is_owed() {
    Stood s = Stand(cased: false);
    TestPlayer player = s.Rig.World.Player();

    player.UseHeld(
      s.Part,
      BlowInRig.LitTorch(s.Rig.World),
      null,
      BlockFacing.NORTH,
      sneak: true,
      ctrl: false,
      3.2f
    );

    player
      .ServerPlayer!.Received()
      .SendIngameError(
        IgniteRefusals.Casing,
        Arg.Any<string>(),
        Arg.Any<object[]>()
      );
  }

  // Fails when the casing is named while a brick of the foot is missing (mutant: the FootLaid gate moved below the
  // casing's).
  [Fact]
  public void A_furnace_lacking_foot_and_casing_names_the_foot_first() {
    Stood s = Stand(cased: false, footLaid: false);

    Assert.Equal(IgniteRefusals.FootBrick, s.Furnace.IgniteRefusal);

    CasingRig.SeatFoot(s.Rig.World, s.Furnace, false);

    Assert.Equal(IgniteRefusals.Casing, s.Furnace.IgniteRefusal);
  }

  // Fails when the refusal repeats at every step of the hold (mutant: FlameRefusal.Mark answers true).
  [Fact]
  public void A_refused_flame_held_on_does_not_repeat_the_error() {
    Stood s = Stand(cased: false);

    foreach (float seconds in new[] { 0f, 0.1f, 1.5f })
      Hold(s, s.Part, seconds, out _);

    ((IServerPlayer)((EntityPlayer)s.Flame).Player)
      .Received(1)
      .SendIngameError(
        Arg.Any<string>(),
        Arg.Any<string>(),
        Arg.Any<object[]>()
      );
  }

  // Fails when a cased furnace still names a casing gate (mutant: IgniteRefusal ignores CasingComplete).
  [Fact]
  public void A_cased_furnace_names_no_ignition_gate() {
    Assert.Null(Stand().Furnace.IgniteRefusal);
    Assert.Equal(
      IgniteRefusals.Casing,
      Stand(cased: false).Furnace.IgniteRefusal
    );
  }

  // Fails when the firebox info says nothing of why it will not light (mutant: the refusal line removed).
  [Fact]
  public void The_firebox_info_gives_the_reason_the_flame_is_refused() {
    Stood s = Stand(cased: false);
    var info = new StringBuilder();
    s.Rig.World.World.BlockAccessor.GetBlockEntity(s.Part)!
      .GetBlockInfo(s.Rig.World.Player().Player, info);

    Assert.Contains(
      IgniteRefusals.Info(IgniteRefusals.Casing),
      info.ToString()
    );
  }

  /// <summary>The gate the lining of the two built parts holds; it sets the language text the forms' tests set too.</summary>
  [Collection(ItemViewsCollection.Name)]
  public class PartLiningGate {
    // Fails when a furnace with a bare course lights or names another reason (mutants: CasingComplete does not ask
    // PartsToLine; LinedParts leaves out the fire end).
    [Theory]
    [InlineData(true, 0b000, 2)]
    [InlineData(true, 0b010, 1)]
    [InlineData(true, 0b100, 1)]
    [InlineData(false, 0b000, 2)]
    [InlineData(false, 0b010, 1)]
    [InlineData(false, 0b100, 1)]
    public void A_bare_course_of_either_part_refuses_the_flame_until_it_is_lined(
      bool hearth,
      int lined,
      int bare
    ) {
      Stood s = Stand();
      var part = (ILinedPart)(hearth ? s.Furnace : s.Furnace.FirePart!);
      ReflectionHelpers.SetField(
        ReflectionHelpers.GetField(part, "_lining")!,
        "_lined",
        lined
      );

      Assert.Equal(
        EnumIgniteState.NotIgnitablePreventDefault,
        Hold(s, s.Part, 3f, out _)
      );
      Assert.False(s.Furnace.Lit);
      Assert.Equal(IgniteRefusals.PartsUnlined, s.Furnace.IgniteRefusal);
      Assert.Contains($"toline {bare}/4", Info(s));

      CasingRig.Line(s.Furnace, s.Furnace.FirePart);
      // The info text is rebuilt at most once a second.
      s.Rig.World.World.ElapsedMilliseconds.Returns(60_000L);

      Assert.DoesNotContain("toline ", Info(s));
      Assert.Equal(EnumIgniteState.IgniteNow, Hold(s, s.Part, 3f, out _));
      Assert.True(s.Furnace.Lit);
    }

    private static string Info(Stood s) {
      var info = new StringBuilder();
      TestLang
        .Service.Get("iiex:bf-info-toline", Arg.Any<object[]>())
        .Returns(ci => "toline " + string.Join('/', ci.Arg<object[]>()));
      try {
        s.Furnace.GetBlockInfo(s.Rig.World.Player().Player, info);
      } finally {
        TestLang
          .Service.Get("iiex:bf-info-toline", Arg.Any<object[]>())
          .Returns("iiex:bf-info-toline");
      }
      return info.ToString();
    }
  }
}
