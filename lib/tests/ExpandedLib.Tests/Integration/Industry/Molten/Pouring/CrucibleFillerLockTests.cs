using System;
using System.Collections.Generic;
using ExpandedLib.Industry.Molten;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.API.Util;
using Vintagestory.GameContent;
using Xunit;

namespace ExpandedLib.Tests;

/// <summary>A crucible held by a sneaking player over a padlocked sink, whose use goes past the block's own
/// click.</summary>
[Collection(ExHarmonyCollection.Name)]
public sealed class CrucibleFillerLockTests : IDisposable {
  private static readonly BlockPos Principal = new(3, 4, 5);

  private readonly HarmonyFixture _patches = new(
    "exlibtest.cruciblelock",
    typeof(CrucibleFillerPourPatch).Assembly
  );
  private readonly TestWorld _world = new();
  private readonly Sink _sink = new();

  public CrucibleFillerLockTests() {
    _world.StartModSystem<ModSystemBlockReinforcement>();
    _world.RegisterItem("game:ingot-iron", 1500f);
    var block = TestBlocks.Configure(new Block(), "exlibtest:sink", 40);
    block.BlockBehaviors = [new BlockBehaviorLockable(block)];
    _world.Place(Principal, block, _sink);
    _world.Attach(_sink);
    var filler = new BlockEntityStructureFiller {
      Principal = Principal.Copy(),
    };
    _world.Place(
      Principal.EastCopy(),
      TestBlocks.Configure(
        new BlockStructureFiller(),
        "exlib:structurefiller",
        41
      ),
      filler
    );
    _world.Attach(filler);
  }

  public void Dispose() => _patches.Dispose();

  // Red while the crucible's lookup of a sink asks no padlock.
  [Theory]
  [InlineData(0, "stranger", false)]
  [InlineData(1, "stranger", false)]
  [InlineData(0, "owner", true)]
  [InlineData(1, "owner", true)]
  public void A_padlocked_sink_takes_a_crucible_from_its_owner_only(
    int east,
    string who,
    bool pours
  ) {
    Padlock();
    IPlayer player = _world.Player(who).Player;
    player.GetGroup(Arg.Any<int>()).Returns((PlayerGroupMembership)null!);
    var crucible = TestBlocks.Configure(
      new BlockSmeltedContainer(),
      "game:crucible-blue-smelted",
      42
    );
    var stack = new ItemStack(crucible);
    crucible.SetContents(
      stack,
      MoltenMetal.CreateStack(_world.World, "game:ingot-iron", 1700f)!,
      100
    );
    crucible.SetTemperature(_world.World, stack, 1700f);

    crucible.OnHeldInteractStep(
      1f,
      new DummySlot(stack),
      player.Entity,
      new BlockSelection {
        Position = Principal.AddCopy(east, 0, 0),
        Face = BlockFacing.UP,
        HitPosition = new Vec3d(0.5, 1, 0.5),
      },
      null
    );

    Assert.Equal(pours ? 2 : 0, _sink.Units);
  }

  private void Padlock() {
    byte[] data = SerializerUtil.Serialize(
      new Dictionary<int, BlockReinforcement> {
        [(Principal.Y << 16) | (Principal.Z << 8) | Principal.X] = new() {
          PlayerUID = _world.Player("owner").Player.PlayerUID,
          Strength = 1,
          Locked = true,
        },
      }
    );
    _world
      .Accessor.GetChunkAtBlockPos(Principal)
      .GetModdata("reinforcements")
      .Returns(data);
  }

  private sealed class Sink : BlockEntity, ILiquidMetalSink {
    public int Units { get; private set; }
    public bool CanReceiveAny => true;

    public bool CanReceive(ItemStack metal) => true;

    public void BeginFill(Vec3d hitPosition) { }

    public void ReceiveLiquidMetal(
      ItemStack metal,
      ref int amount,
      float temperature
    ) {
      Units += amount;
      amount = 0;
    }

    public void OnPourOver() { }
  }
}
