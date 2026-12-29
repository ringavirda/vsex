using System.Collections.Generic;
using System.Runtime.CompilerServices;
using ExpandedLib.DevTools;
using ExpandedLib.Testing;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.Server;
using Xunit;

namespace ExpandedLib.Tests.Scenarios.Live;

/// <summary>What the scenario player's <c>CurrentBlockSelection</c> is while it uses a held item.</summary>
public class ScenarioPlayerCrosshairTests {
  /// <summary>Reads the player's selection as each call of its use begins.</summary>
  private sealed class Looker : Item {
    public readonly List<BlockSelection?> Seen = [];

    public override void OnHeldInteractStart(
      ItemSlot slot,
      EntityAgent byEntity,
      BlockSelection blockSel,
      EntitySelection entitySel,
      bool firstEvent,
      ref EnumHandHandling handling
    ) {
      Seen.Add(((EntityPlayer)byEntity).BlockSelection);
      handling = EnumHandHandling.PreventDefault;
    }

    public override bool OnHeldInteractStep(
      float secondsUsed,
      ItemSlot slot,
      EntityAgent byEntity,
      BlockSelection blockSel,
      EntitySelection entitySel
    ) {
      Seen.Add(((EntityPlayer)byEntity).BlockSelection);
      return true;
    }
  }

  private static T Unbuilt<T>() =>
    (T)RuntimeHelpers.GetUninitializedObject(typeof(T));

  // A player with a hotbar and a body and no server: enough for a held item's own calls.
  private static (ScenarioPlayer, EntityPlayer) Standing() {
    var world = new TestWorld();
    world.Api.ModLoader.Returns(Substitute.For<IModLoader>());
    var body = new EntityPlayer { World = world.World, Api = world.Api };
    var data = Unbuilt<ServerWorldPlayerData>();
    data.EntityPlayer = body;
    ReflectionHelpers.SetField(data, "PlayerUID", "p");
    var server = Unbuilt<ServerPlayer>();
    ReflectionHelpers.SetField(server, "worlddata", data);
    var manager = Unbuilt<ServerPlayerInventoryManager>();
    manager.player = server;
    manager.Inventories = new Vintagestory.API.Datastructures.OrderedDictionary<
      string,
      InventoryBase
    > {
      ["hotbar-p"] = new InventoryGeneric(12, "hotbar-p", null),
    };
    ReflectionHelpers.SetField(server, "inventoryMgr", manager);
    var player = Unbuilt<ScenarioPlayer>();
    ReflectionHelpers.SetField(player, "_data", data);
    ReflectionHelpers.SetField(player, "_kept", Unbuilt<KeptOffHand>());
    ReflectionHelpers.SetField(player, "<Player>k__BackingField", server);
    return (player, body);
  }

  /// <summary>Fails when a held use leaves the selection of the step before it, at the start (mutant: the
  /// assignment in <c>HeldStart</c> removed) or at a later tick (mutant: the one in <c>HeldStep</c>
  /// removed).</summary>
  [Fact]
  public void A_held_use_is_looked_at_where_it_is_aimed() {
    var (player, body) = Standing();
    var item = new Looker { Code = new AssetLocation("test:looker") };
    var aimed = new BlockSelection {
      Position = new BlockPos(3, 4, 5),
      Face = BlockFacing.EAST,
      HitPosition = new Vec3d(1, 0.5, 0.5),
    };
    body.BlockSelection = null;

    try {
      player.HeldStart(aimed.Position, aimed, new ItemStack(item), []);
    } catch (System.Exception e) {
      Assert.Fail(e.ToString().Replace("\n", " ~ "));
    }
    body.BlockSelection = null;
    player.HeldStep(aimed, 0.5);

    Assert.Equal([aimed, aimed], item.Seen);
  }
}
