using System;
using System.IO;
using ExpandedLib.Assembling;
using ExpandedLib.Industry.MechanicalPower;
using ExpandedLib.Testing;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>A player's saved plant, a breast wheel line driving a rolling mill through an L11 above an L21: the pair
/// refitted while the line turns couples the mill, the L21 fitted first.</summary>
[Collection(IiexWorldCollection.Name)]
public class SavedLineGearMeshL21FirstTests(IiexWorld shared)
  : SavedLineGearMesh(shared, l21First: true),
    IClassFixture<IiexWorld>;

/// <summary>The saved plant of <see cref="SavedLineGearMeshL21FirstTests"/>, the L11 fitted first.</summary>
[Collection(IiexWorldCollection.Name)]
public class SavedLineGearMeshL11FirstTests(IiexWorld shared)
  : SavedLineGearMesh(shared, l21First: false),
    IClassFixture<IiexWorld>;

public abstract class SavedLineGearMesh(IiexWorld shared, bool l21First) {
  private readonly TestWorld _world = shared.World;
  private static readonly BlockPos Origin = new(511979, 1, 511997);

  private static BlockPos At(int x, int y, int z) => Origin.AddCopy(x, y, z);

  private static readonly BlockPos L21 = At(14, 16, 15);
  private static readonly BlockPos L11 = At(14, 17, 15);
  private static readonly BlockPos Mill = At(14, 16, 12);

  private object NewPacket(
    string type,
    params (string Name, object Value)[] set
  ) {
    object packet = System.Activator.CreateInstance(
      typeof(HandAssemblySpec).Assembly.GetType(
        "ExpandedLib.Assembling." + type
      )!
    )!;
    foreach ((string name, object value) in set)
      packet.GetType().GetField(name)!.SetValue(packet, value);
    return packet;
  }

  private string? Call(string method, TestPlayer player, object packet) {
    object? result = typeof(HandAssemblySpec)
      .Assembly.GetType("ExpandedLib.Assembling.HandAssemblyServer")!
      .GetMethod(method)!
      .Invoke(null, [_world.World, player.Player, packet]);
    return result?.GetType().GetField("Code")!.GetValue(result) as string;
  }

  private TestPlayer Player(BlockPos cell) {
    TestPlayer player = _world.Player();
    player.GameMode = EnumGameMode.Survival;
    player.Entity.Pos.SetPos(cell.X + 3.5, cell.Y + 0.5, cell.Z + 0.5);
    player.OffHandSlot.Itemstack = new ItemStack(
      _world.World.GetItem(new AssetLocation("game:hammer-iron"))
    );
    player.Hotbar[1].Itemstack = new ItemStack(
      _world.World.GetItem(new AssetLocation("iiex:shaftkey")),
      10
    );
    return player;
  }

  private string? Fit(BlockPos cell, int wheel) {
    TestPlayer player = Player(cell);
    string code = "iiex:linegear-" + wheel + "-main";
    player.Hold(new ItemStack(_world.World.GetItem(new AssetLocation(code))));
    return Call(
      "Fit",
      player,
      NewPacket(
        "AssemblyFit",
        ("X", cell.X),
        ("Y", cell.Y),
        ("Z", cell.Z),
        ("HitX", 0.5),
        ("HitY", 0.5),
        ("HitZ", 0.5),
        ("Slot", player.ActiveNumber),
        ("ItemCode", code)
      )
    );
  }

  private string? TakeOff(BlockPos cell) {
    TestPlayer player = Player(cell);
    player.Sneaking = true;
    player.Hold(CrowbarTool.In(_world));
    return Call(
      "TakeOff",
      player,
      NewPacket(
        "AssemblyTakeOff",
        ("X", cell.X),
        ("Y", cell.Y),
        ("Z", cell.Z),
        ("HitX", 0.5),
        ("HitY", 0.5),
        ("HitZ", 0.5)
      )
    );
  }

  private float Speed(BlockPos pos) =>
    (_world.NetworkAt(pos) as MpShaftNetwork)?.NodeSpeedRadS(pos) ?? 0f;

  private void Run(int seconds) {
    _world.Tick(seconds);
    _world.FireBlockEntityTicks(0.2f, seconds * 5);
  }

  // Fails when a catch onto a side held by standing torque never meets it, so the mill stands at the mesh's catch (mutant: MpShaftNetwork.MeetPasses 0).
  [Fact]
  public void The_pair_refitted_on_the_turning_line_turns_the_mill_at_half_its_speed() {
    SavedBuild.Lay(
      _world,
      Path.Combine(
        RepoPaths.Mod("iiex"),
        "tests",
        "Data",
        "playerbuilds",
        "linegear-mill.json"
      ),
      Origin
    );
    Run(10);
    Assert.Null(TakeOff(L11));
    Assert.Null(TakeOff(L21));
    Run(5);
    Assert.Equal(0f, Speed(Mill));
    if (l21First) {
      _world.World.BlockAccessor.SetBlock(0, L11);
      Assert.Null(Fit(L21, 21));
      Block shaft = _world.World.GetBlock(
        new AssetLocation("iiex:mpenergy-shaft-main-ns")
      );
      _world.World.BlockAccessor.SetBlock(shaft.BlockId, L11);
      Run(5);
      Assert.Null(Fit(L11, 11));
    } else {
      Assert.Null(Fit(L11, 11));
      Run(5);
      Assert.Null(Fit(L21, 21));
    }
    Run(30);

    float line = Speed(L11);
    Assert.True(Math.Abs(line) > 3f);
    Assert.Equal(-line / 2f, Speed(Mill), 0.05f);
    Assert.Same(_world.NetworkAt(L11), _world.NetworkAt(Mill));
  }
}
