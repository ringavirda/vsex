using System;
using ExpandedLib.Testing;
using HarmonyLib;
using IronIndustryExpanded.Patches.Forge;
using IronIndustryExpanded.Structures.Furnaces.Puddling;
using NSubstitute;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.GameContent;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>A puddled ball laid into a lit vanilla forge in the loaded game, on the client and on the server, through
/// the forge block's own interaction with iiex's forge patches applied.</summary>
[Collection(IiexWorldCollection.Name)]
public class ForgeBallWalkTests(IiexWorld shared) : IClassFixture<IiexWorld> {
  private const string HarmonyId = "iiextest.forgeballwalk";

  private const string Ball = "iiex:" + WroughtBallItemDefinitions.Code;

  private readonly TestWorld _world = shared.World;
  private readonly BlockPos _pos = shared.Cell();

  private ItemStack Of(string code, int size) {
    Item item = _world.World.GetItem(new AssetLocation(code))!;
    ReflectionHelpers.SetField(item, "api", _world.Api);
    return new ItemStack(item, size);
  }

  private BlockEntityForge LitForge() {
    Block block = _world.World.GetBlock(new AssetLocation("game:forge"));
    var forge = new BlockEntityForge();
    _world.Place(_pos, block, forge);
    _world.Initialize(forge);
    forge.FuelSlot.Itemstack = Of("game:charcoal", 4);
    forge.TryIgnite();
    return forge;
  }

  private bool SneakClick(IWorldAccessor world, TestPlayer player) {
    player.Entity.Controls.ShiftKey = true;
    player.Entity.Controls.ShiftKey = true;
    return world
      .BlockAccessor.GetBlock(_pos)
      .OnBlockInteractStart(
        world,
        player.Player,
        new BlockSelection {
          Position = _pos.Copy(),
          Face = BlockFacing.UP,
          HitPosition = new Vec3d(0.5, 1, 0.5),
        }
      );
  }

  private static float[] Extents(MeshData mesh) {
    float[] extents = new float[3];
    for (int axis = 0; axis < 3; axis++) {
      float min = float.MaxValue,
        max = float.MinValue;
      for (int v = 0; v < mesh.VerticesCount; v++) {
        min = Math.Min(min, mesh.xyz[v * 3 + axis]);
        max = Math.Max(max, mesh.xyz[v * 3 + axis]);
      }
      extents[axis] = max - min;
    }
    return extents;
  }

  // Fails when the forge draws the ball from another shape or scaled (mutant: an inForgeTransform of scale 0.75 on the ball).
  [Fact]
  public void A_ball_in_the_forge_is_the_lump_at_its_own_size() {
    bool tesselates = _world.ClientTesselates;
    try {
      _world.ClientTesselates = true;
      ICoreClientAPI capi = _world.ClientApi;
      ItemStack ball = Of(Ball, 1);
      capi.Tesselator.TesselateItem(ball.Item, out MeshData own);

      MeshData? forge = ForgeStagePatch.StageMesh(capi, ball, new Vec3f());

      Assert.NotNull(forge);
      Assert.Equal(own.VerticesCount, forge.VerticesCount);
      // The hand's yaw widens the box a little along x and z, never its height.
      float[] drawn = Extents(forge);
      Assert.Equal(WroughtBallItemDefinitions.Height / 16f, drawn[1], 4);
      Assert.InRange(drawn[0] * 16f, 4.9f, 5.2f);
      Assert.InRange(drawn[2] * 16f, 3.4f, 3.7f);
    } finally {
      _world.ClientTesselates = tesselates;
    }
  }

  private ItemStack Hot(float temperature) {
    ItemStack stack = Of(Ball, 1);
    stack.Collectible.SetTemperature(_world.World, stack, temperature);
    return stack;
  }

  private float Heat(ItemStack stack) =>
    stack.Collectible.GetTemperature(_world.World, stack);

  private bool Lay(TestPlayer player, ItemStack held) {
    player.Hold(held);
    return SneakClick(_world.World, player);
  }

  private bool Take(TestPlayer player) {
    player.Entity.Controls.ShiftKey = false;
    return _world
      .World.BlockAccessor.GetBlock(_pos)
      .OnBlockInteractStart(
        _world.World,
        player.Player,
        new BlockSelection {
          Position = _pos.Copy(),
          Face = BlockFacing.UP,
          HitPosition = new Vec3d(0.5, 1, 0.5),
        }
      );
  }

  private void Patched(Action test) {
    var harmony = new Harmony(HarmonyId);
    try {
      harmony.CreateClassProcessor(typeof(ForgeAdmissionPatch)).Patch();
      test();
    } finally {
      harmony.UnpatchAll(HarmonyId);
    }
  }

  private static void Refused(TestPlayer player, string code) =>
    player
      .ServerPlayer!.Received()
      .SendIngameError(code, Arg.Any<string>(), Arg.Any<object[]>());

  // Fails when the forge holds other than four (mutant: no size row for the ball) or a ball taken off the pile loses
  // its heat.
  [Fact]
  public void Four_balls_go_in_a_fifth_is_refused_and_one_comes_back_hot() =>
    Patched(() => {
      BlockEntityForge forge = LitForge();
      TestPlayer player = _world.Player("layer", "Layer");
      for (int i = 0; i < 4; i++)
        Assert.True(Lay(player, Hot(150f)));

      Assert.False(Lay(player, Hot(150f)));
      Refused(player, ForgePile.FullError);
      Assert.Equal(4, forge.WorkItemStack!.StackSize);

      player.Hold(null);
      Assert.True(Take(player));
      ItemStack taken = player.ActiveSlot.Itemstack!;
      Assert.Equal(1, taken.StackSize);
      Assert.Equal(150f, Heat(taken), 0);
      Assert.Equal(3, forge.WorkItemStack.StackSize);
    });

  // Fails when the held ball takes the sneak click before the forge, or when the click on either side declines it:
  // the client then sends the server no block use.
  [Fact]
  public void A_cold_ball_is_laid_in_a_lit_forge_on_both_sides() {
    var harmony = new Harmony(HarmonyId);
    bool tesselates = _world.ClientTesselates;
    try {
      harmony.CreateClassProcessor(typeof(ForgeAdmissionPatch)).Patch();
      harmony.CreateClassProcessor(typeof(ForgeStagePatch)).Patch();
      _world.ClientTesselates = true;
      BlockEntityForge server = LitForge();
      var twin = (BlockEntityForge)ClientTwin.Stand(_world, server)[0].Twin;

      TestPlayer client = _world.Player("client", "Client");
      Assert.Equal(
        EnumHandHandling.NotHandled,
        client.UseHeld(
          _pos,
          Of(Ball, 2),
          new Vec3d(0.5, 1, 0.5),
          BlockFacing.UP,
          true,
          false,
          0f
        )
      );
      Assert.True(SneakClick(_world.ClientApi.World, client));
      Assert.Equal(Ball, twin.WorkItemStack?.Collectible.Code.ToString());

      TestPlayer player = _world.Player("server", "Server");
      player.Hold(Of(Ball, 2));
      Assert.True(SneakClick(_world.World, player));
      Assert.Equal(Ball, server.WorkItemStack?.Collectible.Code.ToString());
      Assert.Equal(1, server.WorkItemStack!.StackSize);
      Assert.Equal(1, player.ActiveSlot.StackSize);
    } finally {
      _world.ClientTesselates = tesselates;
      harmony.UnpatchAll(HarmonyId);
    }
  }
}
