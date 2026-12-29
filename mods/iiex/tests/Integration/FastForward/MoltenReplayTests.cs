using System.Linq;
using ExpandedLib.FastForwarding;
using ExpandedLib.Industry.Molten;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockNetworkMolten.BlockEntities;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>A member that carries hot metal into a canal cell as a stack on every replay step and records the units taken, the temperature the cell stood at after its first push and whether it was solid at any tick.</summary>
internal sealed class StackPourer : BlockEntity {
  private readonly BlockEntityMoltenCanal _into;

  public int Accepted;
  public bool SawSolid;
  public const float PourTemperature = 1700f;

  public float FirstPush;

  public StackPourer(BlockEntityMoltenCanal into) {
    _into = into;
    Behaviors.Add(new BEBehaviorFastForward(this, Pour, 1000));
  }

  private void Pour(float dt) {
    if (!FastForward.Replaying)
      return;
    SawSolid |= _into.Solidified;
    Accepted += _into.PushMetal(
      5,
      MoltenMetal.CreateStack(Api.World, MoldYard.Steel, PourTemperature)!,
      Api.World
    );
    if (FirstPush == 0f)
      FirstPush = _into.CellTemperature;
  }
}

/// <summary>A molten run replayed over a calendar gap: metal that came in stays liquid, and a full mould cools by the time it stood.</summary>
public class MoltenReplayTests {
  private const int Offered = 600;
  private const float SteelPour = 1700f;
  private const float SteelMelts = 1502f;

  private static MoldYard Yard() {
    var yard = new MoldYard(
      (0, 0, "start"),
      (0, 1, "canal-nswe"),
      (-1, 1, "tap-e"),
      (1, 1, "tap-w"),
      (0, 2, "tap-n")
    );
    var world = yard.Scene.World.World;
    int poured = yard.Start.PushMetal(
      Offered,
      MoltenMetal.CreateStack(world, MoldYard.Steel, SteelPour)!,
      world
    );
    foreach (var tap in yard.Taps)
      tap.AddMold(yard.Mold(poured / 4));
    yard.Scene.Step(1);
    return yard;
  }

  private static void Replay(MoldYard yard, double hours) {
    yard.Scene.World.AdvanceHours(hours);
    yard.Scene.World.Tick();
  }

  // Fails when the canal reads a pushed stack's temperature on the calendar, so metal carried in during a replay arrives cooled by the whole gap and plugs the cell.
  [Fact]
  public void A_running_canal_stays_liquid_through_a_replay() {
    var yard = new MoldYard((0, 0, "start"));
    var pourer = new StackPourer(yard.Start) { Pos = new BlockPos(5, 0, 0) };
    yard.Scene.World.Place(
      pourer.Pos,
      TestBlocks.Configure(new Block(), "test:stackpourer", 90),
      pourer
    );
    yard.Scene.World.Initialize(pourer);
    yard.Scene.World.FireBlockEntityTicks();

    Replay(yard, 1);

    Assert.True(pourer.Accepted > 50);
    Assert.False(pourer.SawSolid);
    Assert.Equal(StackPourer.PourTemperature, pourer.FirstPush, 1);
    Assert.All(yard.Cells, c => Assert.False(c.Solidified));
  }

  // Fails when a tap stamps its mould's metal on the calendar, so the pour is not cooled for the time it stood.
  [Fact]
  public void A_full_mould_solidifies_in_the_replay() {
    var yard = Yard();

    Replay(yard, 1);

    var world = yard.Scene.World.World;
    Assert.All(
      yard.Taps,
      p => {
        Assert.Equal(p.MoldMaxUnits, p.MoldCurrentUnits);
        Assert.Equal(
          MoltenState.Hardened,
          MoltenMetal.Classify(
            MoltenMetal.GetTemperature(world, p.MoldMetalContent!),
            SteelMelts,
            new AssetLocation(MoldYard.Steel)
          )
        );
      }
    );
  }
}
