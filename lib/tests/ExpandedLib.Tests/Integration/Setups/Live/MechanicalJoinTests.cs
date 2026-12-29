using ExpandedLib.Testing;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;
using Vintagestory.GameContent.Mechanics;
using Xunit;

namespace ExpandedLib.Tests.Scenarios.Live;

/// <summary>Mechanical blocks placed by the live runner over a started
/// <see cref="MechanicalPowerMod"/>.</summary>
[Collection(ExHarmonyCollection.Name)]
public class MechanicalJoinTests {
  // Fails when the runner places a mechanical block with a null face, which an angled gear ignores.
  [Fact]
  public void An_axle_over_an_angled_gear_set_by_the_runner_turns_with_the_wheel() {
    var fixture = new LiveFixture();
    TestWorld world = fixture.Test;
    world.RegisterVanillaClasses();
    var power = new MechanicalPowerMod();
    world.Mods.Register(power);
    power.Start(world.Api);
    world.LoadVanilla(
      ["water", "rapidwater", "waterwheel", "axle", "angledgears"],
      []
    );
    var hub = new BlockPos(10, 5, 10);
    BlockPos axle = hub.NorthCopy();
    BlockPos gear = axle.NorthCopy();
    BlockPos upright = gear.UpCopy();
    for (int dx = -2; dx <= 2; dx++)
      world.Place(
        fixture.Context.Setup.Absolute(hub.AddCopy(dx, -1, 0)),
        Get("rapidwater-e-7")
      );

    fixture.Context.SetBlock(Get("waterwheel-3m-north"), hub);
    var construction = world
      .GetBlockEntity(fixture.Context.Setup.Absolute(hub))!
      .GetBehavior<BEBehaviorRightClickConstructable>();
    var tree = new TreeAttribute();
    tree.SetInt("currentStage", construction.Stages);
    construction.FromTreeAttributes(tree, world.World);
    fixture.Context.SetBlock(Get("woodenaxle-ns"), axle);
    fixture.Context.SetBlock(Get("angledgears-su"), gear);
    fixture.Context.SetBlock(Get("woodenaxle-ud"), upright);
    for (int i = 0; i < 20 * 50; i++)
      world.AdvanceBlockEntityTime(20);

    BEBehaviorMPBase turned = world
      .GetBlockEntity(fixture.Context.Setup.Absolute(upright))!
      .GetBehavior<BEBehaviorMPBase>();
    Assert.NotNull(turned.Network);
    Assert.InRange(turned.Network.Speed, 0.05f, 1f);

    Block Get(string code) =>
      world.World.GetBlock(new AssetLocation("game", code));
  }
}
