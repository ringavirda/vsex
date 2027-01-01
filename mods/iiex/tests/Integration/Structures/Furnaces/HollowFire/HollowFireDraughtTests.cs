using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using ExpandedLib.Blocks;
using ExpandedLib.Industry.Helpers;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.Furnaces.Brickwork;
using IronIndustryExpanded.Structures.Furnaces.Flue;
using IronIndustryExpanded.Structures.Furnaces.HollowFire;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;
using static IronIndustryExpanded.Structures.Furnaces.HollowFire.HollowFireLayout;
using static IronIndustryExpanded.Tests.SmokeStackSite;

namespace IronIndustryExpanded.Tests;

/// <summary>The hollow fire on a smoke stack: the air the stack and the blast give it by its cleaning opening, and where
/// its smoke goes.</summary>
[Collection(ItemViewsCollection.Name)]
public class HollowFireDraughtTests : IClassFixture<SmokeStackSite.Loaded> {
  private const string Eight = "bbbbbbbb";

  private sealed record Plant(Stack Stack, HollowFireSite Site) {
    public BlockEntityHollowFire Fire => Site.Rig.Fire;

    public Plant Light() {
      Fire.ToggleWest();
      var heap = new DummySlot(Site.Of("game:coke", CokeCapacity));
      for (int i = 0; i < CokeCapacity; i++)
        Assert.Equal(Refusal.None, Fire.TryAddFuel(heap));
      Assert.Equal(Refusal.None, Fire.TryLight());
      Fire.ToggleWest();
      return Settle();
    }

    /// <summary>Opens the cleaning door, so the fire warms the stack.</summary>
    public Plant Open() {
      Fire.ToggleStopping();
      Assert.True(Fire.StoppingOut);
      return Settle();
    }

    // The stack finds itself whole, works out its draught and is asked by the fire, each on a tick of its own.
    public Plant Settle() {
      for (int i = 0; i < 3; i++)
        World.AdvanceBlockEntityTime(Stack.Entity.CompletionTickMs * 2);
      return this;
    }

    public string Info() {
      using IDisposable lang = RealLang.Use("en");
      var text = new StringBuilder();
      Fire.GetBlockInfo(Site.Rig.Player.Player, text);
      return text.ToString();
    }
  }

  // The fire's back against the last but one block of a flue out of the stack's left side.
  private static Plant Built(
    string shaft = Eight,
    string side = "n",
    int stages = 3,
    int length = 6
  ) {
    Stack stack = Closed(shaft, side);
    for (int x = 1; x <= length; x++)
      Set(
        stack.At(-x, 2, 1),
        $"iiex:flue-straight-red-{(side is "n" or "s" ? "we" : "ns")}"
      );
    // The tee behind the hood is open to it before the hood stands.
    BlockPos behind = stack.At(1 - length, 2, 1);
    char back = BlockFacing
      .FromNormal(stack.At(1 - length, 2, 2).SubCopy(behind).AsVec3i)
      .Code[0];
    string along = side is "n" or "s" ? "we" : "ns";
    Set(
      behind,
      "iiex:flue-junction-red-"
        + BrickFlueDefinitions.Junctions.Single(t =>
          t.Length == 3 && (along + back).All(t.Contains)
        )
    );
    Set(stack.At(-length - 1, 2, 1), Red);
    var site = new HollowFireSite(
      HollowFireBlockTests.Stand(
        World,
        stack.At(1 - length, 0, 2),
        BlockFacing.FromNormal(
          stack.At(0, 0, 1).SubCopy(stack.At(0, 0, 0)).AsVec3i
        )
      )
    );
    site.Pay(stages);
    return new Plant(stack, site).Settle();
  }

  // Fails when the shut door lets the stack's air through, blast and stack add, the open one keeps the whole
  // blast, or the heat, the damping or the burn goes by the blast alone.
  [Theory]
  [InlineData(true, 0f, false, 0.1875f, 950f)]
  [InlineData(false, 0f, false, 0f, 600f)]
  [InlineData(false, 0f, true, 0f, 800f)]
  [InlineData(false, MaxBlast, false, MaxBlast, 1314.3f)]
  [InlineData(true, MaxBlast, false, MaxBlast / 2f, 1057.1f)]
  [InlineData(true, 0.2f, false, 0.1875f, 950f)]
  public void The_opening_chooses_between_stack_and_blast(
    bool opened,
    float blast,
    bool leafUp,
    float x,
    float fireC
  ) {
    BlockEntityHollowFire fire = Built().Light().Open().Fire;
    Assert.Equal(1f, fire.StackShare);
    if (!opened)
      fire.ToggleStopping();
    if (leafUp)
      fire.ToggleEast();
    fire.MainBlast = blast;

    Assert.Equal(x, fire.X, 1e-4f);
    Assert.Equal(fireC, fire.FireC, 0.5f);
    float before = fire.Coke;
    fire.Advance(0.1);
    Assert.Equal(
      0.1f * CokePerHour * (x == 0f && !leafUp ? DampedBurnShare : 1f + x),
      before - fire.Coke,
      1e-3f
    );
  }

  // Fails when the stack's air at full draught is not 0.1875, or does not go with the share.
  [Theory]
  [InlineData(1f, 1340f, 950f)]
  [InlineData(2f / 3f, 1340f, 900f)]
  [InlineData(0.66f, 1340f, 899f)]
  [InlineData(1f, 1200f, 850.7f)]
  public void Rolling_heat_takes_two_thirds_of_the_draught_on_coke(
    float share,
    float burnTempC,
    float fireC
  ) =>
    Assert.Equal(
      fireC,
      FireTempC(AirOf(0f, share, true), true, burnTempC),
      0.1f
    );

  // Fails when the opening or the asking does not turn with the fire.
  [Theory]
  [InlineData("n")]
  [InlineData("e")]
  [InlineData("s")]
  [InlineData("w")]
  public void The_flue_joins_at_the_back_alone(string side) {
    Plant plant = Built(side: side).Light().Open();
    BlockPos hood = plant.Fire.Pos.UpCopy(2);
    Vec3i to = plant.Stack.At(0, 0, 0).SubCopy(plant.Stack.At(0, 0, 1)).AsVec3i;

    FlueOpening? opening = Assert.Single(
      from face in BlockFacing.HORIZONTALS
      from cell in new[] { hood, hood.DownCopy(), plant.Stack.At(-4, 2, 2) }
      let found = FlueOpenings.At(World.Accessor, cell, face)
      where found is not null
      select found
    );
    Assert.Equal(
      (FlueOpeningKind.Fire, true, true),
      (opening.Kind, opening.Lit, opening.PassesAir)
    );
    Assert.Equal(hood, opening.Cell);
    Assert.Equal(BlockFacing.FromNormal(to), opening.Face);
    Assert.Equal(1f, plant.Fire.StackShare);
  }

  // Fails when a flue half put on joins.
  [Fact]
  public void A_flue_begun_draws_nothing_until_its_irons_are_on() {
    Plant plant = Built(stages: 2);
    BlockEntityHollowFire fire = plant.Fire;

    Assert.False(fire.HasFlue || fire.OnStack);
    Assert.False(plant.Stack.Entity.Draught!.HasJoined);

    plant.Site.Click(HollowFireSite.Tools[2], false);
    plant.Settle();
    Assert.True(fire.HasFlue && fire.OnStack);
    Assert.False(fire.StoppingOut);
    Assert.Equal(
      ControlState.Shown,
      fire.StateOf(BlockEntityHollowFire.StoppingControl)
    );
  }

  // Fails when the last stage, paid or taken back, does not tell the flue laid behind the hood.
  [Fact]
  public void The_irons_join_a_run_laid_before_them_and_part_it_again() {
    Plant plant = Built(stages: 2);
    string Behind() => World.GetBlock(plant.Stack.At(-5, 2, 1)).Code.Path;
    Assert.Equal("flue-junction-red-esw", Behind());
    Assert.False(plant.Fire.OnStack);

    plant.Site.Click(HollowFireSite.Tools[2], false);
    Assert.Equal("flue-junction-red-esw", Behind());
    plant.Settle();
    Assert.True(plant.Fire.OnStack);

    plant.Site.Click(HollowFireSite.Tools[2], true);
    Assert.Equal("flue-junction-red-esw", Behind());
    plant.Settle();
    Assert.False(plant.Fire.OnStack);
    Assert.False(plant.Stack.Entity.Draught!.HasJoined);
  }

  // Fails when a stack short of a course gives a share, or one that loses or gets its last iron is not asked again.
  [Fact]
  public void The_stack_draws_from_its_eighth_course() {
    Plant plant = Built("bbbbbbb.").Light();
    plant.Fire.ToggleStopping();
    Assert.False(plant.Fire.OnStack);
    Assert.True(plant.Fire.SmokesHere);
    Assert.Equal(0f, plant.Fire.X);
    Assert.Contains("No draught: no finished stack on the flue", plant.Info());

    BlockPos eighth = plant.Stack.Course(7)[0];
    Assert.Equal((true, 1), Spend('b', eighth));
    plant.Settle();
    Assert.False(plant.Fire.SmokesHere);
    Assert.Equal(0.1875f, plant.Fire.X, 1e-4f);
    Assert.Contains("The stack gives 100% of its full draught", plant.Info());

    Assert.True(TakeIron(eighth));
    plant.Settle();
    Assert.True(plant.Fire.SmokesHere);
    Assert.Equal(0f, plant.Fire.X);
  }

  // Fails when a tongue ends over the mouth of the flue (mutants: a door's life or gravity on a fire on a stack).
  // Fails when a fire on a stack smokes at its doors or not at the stack, whatever the opening, leaves and blast do.
  [Theory]
  [InlineData(false, false, 0f)]
  [InlineData(false, true, 0f)]
  [InlineData(true, false, 0f)]
  [InlineData(true, true, MaxBlast)]
  [InlineData(false, false, MaxBlast)]
  public void The_smoke_goes_up_the_stack(
    bool opened,
    bool leavesUp,
    float blast
  ) {
    Plant plant = Built().Light();
    BlockEntityHollowFire fire = plant.Fire;
    if (opened)
      fire.ToggleStopping();
    if (leavesUp) {
      fire.ToggleWest();
      fire.ToggleEast();
    }
    plant.Settle();
    fire.MainBlast = blast;

    Assert.NotNull(Smoke(plant.Stack));
    List<SimpleParticleProperties> puffs = HollowFireFireTests.Puffed(
      plant.Site.Rig
    );
    Assert.DoesNotContain(puffs, p => p.Color == ExParticles.CoalSmoke);
    List<SimpleParticleProperties> tongues =
    [
      .. puffs.Where(p => p.Color == ExParticles.GlowSpark),
    ];
    Assert.NotEmpty(tongues);
    Vec3d centre = HollowFireMesh.WorldAt(
      fire.Pos,
      HollowFireMesh.FireCentre,
      0
    );
    Assert.All(
      tongues,
      p => {
        Assert.InRange(p.MinPos.X, centre.X - 0.3, centre.X + 0.3);
        Assert.InRange(p.MinPos.Z, centre.Z - 0.3, centre.Z + 0.3);
        Assert.True(p.MinVelocity.Y > Math.Abs(p.MinVelocity.Z));
        // The client's life of a quad is 5 times the given one, its gravity 40 times the particle constant.
        double life = p.LifeLength * 5.0;
        double lift =
          -p.GravityEffect * GlobalConstants.GravityStrengthParticle * 40.0;
        double highest =
          p.MinPos.Y
          + p.AddPos.Y
          + ((p.MinVelocity.Y + p.AddVelocity.Y) * life)
          + (lift * life * life / 2.0);
        Assert.True(
          highest
            <= HollowFireMesh.WorldAt(fire.Pos, HollowFireMesh.FlueMouth, 0).Y
              + 1e-3,
          $"a tongue ends {highest - fire.Pos.Y} blocks up"
        );
      }
    );
  }

  // Fails when sparks fly from a shut cleaning door or without a blast.
  [Theory]
  [InlineData(true, MaxBlast, true)]
  [InlineData(true, 0f, false)]
  [InlineData(false, MaxBlast, false)]
  public void Half_the_blast_blows_sparks_out_of_the_clear_opening(
    bool opened,
    float blast,
    bool sparks
  ) {
    Plant plant = Built().Light();
    if (opened)
      plant.Fire.ToggleStopping();
    plant.Fire.MainBlast = blast;

    SimpleParticleProperties[] found =
    [
      .. HollowFireFireTests
        .Puffed(plant.Site.Rig)
        .Where(p => p.Color == ExParticles.Ember),
    ];
    Assert.Equal(sparks ? 1 : 0, found.Length);
    if (sparks)
      Assert.Equal(
        HollowFireMesh.WorldAt(plant.Fire.Pos, HollowFireMesh.OpeningLow, 0).Y,
        found[0].MinPos.Y,
        3
      );
  }

  // Fails when a full hand works the cleaning door, the door shuts by itself with the irons off, or a shut door is written.
  [Fact]
  public void A_cleaning_door_stands_as_left_over_the_flue_irons() {
    Plant plant = Built();
    BlockEntityHollowFire fire = plant.Fire;
    HollowFireBlockTests.Rig rig = plant.Site.Rig;
    Assert.False(plant.Site.Saved().HasAttribute("stoppingOut"));
    Assert.Contains("the cleaning door is shut", plant.Info());
    Assert.Contains(
      "iiex:blockhelp-hollowfire-unstop",
      HollowFireBlockTests.LeafHelp(rig, "stopping")
    );

    HollowFireBlockTests.Click(rig, "stopping", holding: true);
    Assert.False(fire.StoppingOut);
    HollowFireBlockTests.Click(rig, "stopping");
    Assert.True(fire.StoppingOut);
    Assert.True(plant.Site.Saved().GetBool("stoppingOut"));
    Assert.Contains(
      "iiex:blockhelp-hollowfire-stop",
      HollowFireBlockTests.LeafHelp(rig, "stopping")
    );
    HollowFireBlockTests.Click(rig, "cleanleaf");
    Assert.False(fire.StoppingOut);

    fire.ToggleStopping();
    plant.Site.Click(HollowFireSite.Tools[2], true);
    plant.Settle();
    Assert.False(fire.HasFlue);
    Assert.True(fire.StoppingOut);
    plant.Site.Click(HollowFireSite.Tools[2], false);
    Assert.True(fire.HasFlue && fire.StoppingOut);
  }

  // Fails when the fire loses its draught with the stack unloaded, or over a reload while it is.
  [Fact]
  public void The_share_stands_while_the_stack_is_not_loaded() {
    Plant plant = Built(length: 21).Light().Open();
    Assert.Equal(1f, plant.Fire.StackShare);
    World.UnloadChunkAt(plant.Stack.Intake);
    try {
      World.AdvanceBlockEntityTime(2000);
      Assert.Equal(1f, plant.Fire.StackShare);

      TreeAttribute saved = plant.Site.Saved();
      plant.Fire.ToggleStopping();
      plant.Site.Load(saved);
      World.AdvanceBlockEntityTime(2000);
      Assert.Equal(0.1875f, plant.Fire.X, 1e-4f);
    } finally {
      World.LoadChunkAt(plant.Stack.Intake);
    }
    Set(plant.Stack.At(-3, 2, 1), null);
    plant.Settle();
    Assert.False(plant.Fire.OnStack);
  }
}
