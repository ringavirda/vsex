using System;
using System.Linq;
using ExpandedLib.Definitions;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>A machine placed by one click is refused while a player or an animal stands in its footprint.</summary>
[Collection(HarmonyCollection.Name)]
public class FootprintEntityTests {
  public static TheoryData<string, bool> Machines() {
    var rows = new TheoryData<string, bool>();
    foreach (
      string def in new[]
      {
        "forming/shear",
        "forming/rollingmill",
        "forming/nailcutter",
        "forming/boltcutter",
        "forming/riveter",
        "forming/steamhammer",
        "furnace/twintubblower",
        "manualfluidpump",
      }
    ) {
      rows.Add(def, false);
      rows.Add(def, true);
    }
    return rows;
  }

  // Fails when a machine's CanPlaceBlock stops asking for an entity in its footprint.
  [Theory]
  [MemberData(nameof(Machines))]
  public void A_machine_is_not_placed_over_an_entity(string def, bool animal) {
    using TestWorld world = BlockLaws.Stand(
      BlockLawGuards
        .Defs.Value.OfType<ExBlockDef>()
        .Where(d =>
          new[]
          {
            $"blocktypes/{def}.json",
            $"blocktypes/{def}mirror.json",
          }.Any(file =>
            DefinitionGoldens
              .RelativePath(d)
              .EndsWith(file, StringComparison.Ordinal)
          )
        ),
      BlockLawGuards.Assemblies,
      BlockLawGuards.Prepare
    );
    Block held = Assert
      .Single(
        BlockLaws.Blocktypes(world, "iiex"),
        t => !t.Key.Contains("mirror")
      )
      .First();
    Block ground = BlockLaws.Solid(world);
    TestPlayer player = world.Player("placer");
    player.GameMode = EnumGameMode.Survival;
    player.Entity.LocalEyePos.Returns(new Vec3d());
    var sites = new BlockLaws.Sites();
    var stack = new ItemStack(held);
    string failure = "";

    BlockPos[] Volume(BlockPos at) =>
      [
        .. from x in Enumerable.Range(-8, 17)
        from y in Enumerable.Range(0, 9)
        from z in Enumerable.Range(-8, 17)
        select at.AddCopy(x, y, z),
      ];

    BlockPos Site() {
      BlockPos at = sites.Next();
      foreach (BlockPos cell in Volume(at).Where(p => p.Y == at.Y))
        world.Accessor.SetBlock(ground.BlockId, cell.DownCopy());
      player.Entity.Pos.SetPos(at.X + 0.5, at.Y + 0.5, at.Z - 3.5);
      return at;
    }

    bool Place(BlockPos at) {
      failure = "";
      return held.TryPlaceBlock(
        world.World,
        player.Player,
        stack,
        new BlockSelection {
          Position = at.Copy(),
          Face = BlockFacing.UP,
          HitPosition = new Vec3d(0.5, 1, 0.5),
          DidOffset = true,
        },
        ref failure
      );
    }

    BlockPos first = Site();
    Assert.True(Place(first), failure);
    BlockPos filled = Volume(first)
      .First(p =>
        !p.Equals(first)
        && world.GetBlock(p) is BlockStructureFiller filler
        && filler.GetCollisionBoxes(world.Accessor, p) is { Length: > 0 }
      );
    BlockPos at = Site();
    BlockPos stood = at.AddCopy(
      filled.X - first.X,
      filled.Y - first.Y,
      filled.Z - first.Z
    );
    Action leave = StandingEntity.In(world, stood, animal);

    Assert.False(Place(at));

    Assert.Equal("entityintersecting", failure);
    Assert.All(Volume(at), p => Assert.Equal(0, world.GetBlock(p).Id));
    Assert.Equal(1, stack.StackSize);

    leave();
    Assert.True(Place(at), failure);
    Assert.IsType<BlockStructureFiller>(world.GetBlock(stood));
  }
}
